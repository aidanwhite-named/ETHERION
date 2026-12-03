using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Etherion.Server.Crypto;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;

namespace Etherion.Server.Features
{
    // 정적 파일 — 전환 기간 어댑터 (서버 계획 S6, server.js 575–702). 전환이 끝나면(Unity 클라이언트) 지운다.
    //   --web <폴더>(기본 저장소 뿌리)에서 Node와 같은 목록만 내준다: index.html · privacy.html · terms.html, css · js · img · audio · fonts (건너뛸 폴더 같음).
    //   ETag(크기-고친 때 36진) · Last-Modified · 304, index.html에 js · css 꼬리표(?v=) 넣기, 그 꼬리표로 온 요청은 1년 고정,
    //   그림 · 소리 · 글꼴 10분, 글 파일(1KB 이상) br · gzip (줄인 것은 메모리에 64MB까지).
    public sealed class StaticFiles
    {
        public static readonly string[] WebPages = { "index.html", "privacy.html", "terms.html" };
        public static readonly string[] WebDirs = { "css", "js", "img", "audio", "fonts" };
        public static readonly string[] WebSkip = { "audio/inbox", "audio/sfx_gpt_preview", "audio/sfx/preview_v395", "img/ui/src" };
        static readonly Dictionary<string, string> Mime = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [".html"] = "text/html; charset=utf-8", [".js"] = "text/javascript; charset=utf-8", [".css"] = "text/css; charset=utf-8", [".json"] = "application/json; charset=utf-8",
            [".png"] = "image/png", [".jpg"] = "image/jpeg", [".jpeg"] = "image/jpeg", [".webp"] = "image/webp", [".gif"] = "image/gif", [".svg"] = "image/svg+xml", [".ico"] = "image/x-icon",
            [".ogg"] = "audio/ogg", [".mp3"] = "audio/mpeg", [".wav"] = "audio/wav", [".m4a"] = "audio/mp4", [".woff2"] = "font/woff2", [".woff"] = "font/woff", [".ttf"] = "font/ttf", [".otf"] = "font/otf"
        };
        static readonly HashSet<string> ZipExt = new HashSet<string>(StringComparer.Ordinal) { ".html", ".js", ".css", ".json", ".svg", ".ttf", ".otf" };
        public const int ZipMin = 1024;
        public const long ZipKeep = 64L * 1024 * 1024;
        public const string CacheAsk = "no-cache", CacheFixed = "public, max-age=31536000, immutable", CacheMedia = "public, max-age=600, stale-while-revalidate=604800";

        readonly string _root;
        readonly Func<long> _now;
        readonly Action<Exception> _err;
        readonly object _zipLock = new object();
        readonly Dictionary<string, (string tag, byte[] buf)> _zip = new Dictionary<string, (string, byte[])>(StringComparer.Ordinal);
        long _zipBytes;

        sealed class Index { public long At; public byte[] Buf; public string Tag; public ConcurrentDictionary<string, byte[]> Zip = new ConcurrentDictionary<string, byte[]>(); }
        Index _index;

        public StaticFiles(string root, Func<long> now, Action<Exception> err)
        {
            _root = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar);
            _now = now; _err = err;
        }

        // fileTag(st) = 크기(36진) + "-" + 고친 때 ms 내림(36진)
        public static string FileTag(FileInfo st)
        {
            long ms = (long)Math.Floor((st.LastWriteTimeUtc - DateTime.UnixEpoch).TotalMilliseconds);
            return ToBase36(st.Length) + "-" + ToBase36(ms);
        }

        static string ToBase36(long v)
        {
            if (v == 0) return "0";
            bool neg = v < 0; ulong u = neg ? (ulong)(-v) : (ulong)v;
            var sb = new StringBuilder();
            while (u > 0) { int d = (int)(u % 36); sb.Insert(0, (char)(d < 10 ? '0' + d : 'a' + d - 10)); u /= 36; }
            return (neg ? "-" : "") + sb.ToString();
        }

        static string EncOf(HttpRequest req)
        {
            string ae = req.Headers["Accept-Encoding"].ToString();
            return Regex.IsMatch(ae, "\\bbr\\b") ? "br" : Regex.IsMatch(ae, "\\bgzip\\b") ? "gzip" : "";
        }

        public static byte[] Compress(byte[] raw, string enc)
        {
            var ms = new MemoryStream();
            if (enc == "br")
            {
                using (var b = new BrotliEncoder(6, 22))
                {
                    var outBuf = new byte[BrotliEncoder.GetMaxCompressedLength(raw.Length) + 64];
                    b.Compress(raw, outBuf, out int read, out int written, true);
                    ms.Write(outBuf, 0, written);
                }
            }
            else
                using (var g = new GZipStream(ms, new ZLibCompressionOptions { CompressionLevel = 7 }, true)) g.Write(raw, 0, raw.Length);
            return ms.ToArray();
        }

        byte[] Zipped(string full, string tag, string enc)
        {
            string key = enc + ":" + full;
            lock (_zipLock)
                if (_zip.TryGetValue(key, out var hit) && hit.tag == tag) return hit.buf;
            var buf = Compress(File.ReadAllBytes(full), enc);
            lock (_zipLock)
            {
                if (_zip.TryGetValue(key, out var old)) _zipBytes -= old.buf.Length;
                if (_zipBytes + buf.Length > ZipKeep) { _zip.Clear(); _zipBytes = 0; }
                _zip[key] = (tag, buf); _zipBytes += buf.Length;
            }
            return buf;
        }

        static readonly Regex IndexRef = new Regex("\\b(src|href)=\"((?:js|css|audio|img)/[^\"?#]+\\.(?:js|css))(?:\\?[^\"#]*)?\"");

        // index.html: js · css 주소에 파일 꼬리표를 넣은 판 (1초 동안은 만든 것을 다시 쓴다)
        Index StampedIndex()
        {
            var made = _index;
            if (made != null && _now() - made.At < 1000) return made;
            string html = File.ReadAllText(Path.Combine(_root, "index.html"), new UTF8Encoding(false));
            html = IndexRef.Replace(html, m =>
            {
                try
                {
                    var fi = new FileInfo(Path.Combine(_root, m.Groups[2].Value));
                    if (!fi.Exists) return m.Value;
                    return m.Groups[1].Value + "=\"" + m.Groups[2].Value + "?v=" + FileTag(fi) + "\"";
                }
                catch (Exception) { return m.Value; }
            });
            var buf = new UTF8Encoding(false).GetBytes(html);
            string tag = Tokens.Base64Url(SHA1.HashData(buf)).Substring(0, 16);
            return _index = new Index { At = _now(), Buf = buf, Tag = tag };
        }

        static bool NotChanged(HttpRequest req, string etag, double? mtimeMs)
        {
            string inm = req.Headers["If-None-Match"].ToString(), ims = req.Headers["If-Modified-Since"].ToString();
            if (inm.Length > 0) return inm.Split(',').Any(t => Regex.Replace(Json.JsValue.Trim(t), "^W/", "") == etag);
            if (ims.Length == 0 || mtimeMs == null) return false;
            DateTimeOffset d;
            if (!DateTimeOffset.TryParse(ims, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out d)) return false;
            return d.ToUnixTimeMilliseconds() >= Math.Floor(mtimeMs.Value / 1000) * 1000;
        }

        static async Task End(HttpContext ctx, int code, string text = null)
        {
            ctx.Response.StatusCode = code;
            if (text == null) { ctx.Response.ContentLength = 0; return; }
            var b = Encoding.UTF8.GetBytes(text);
            ctx.Response.ContentLength = b.Length;
            await ctx.Response.Body.WriteAsync(b, 0, b.Length);
        }

        static async Task SendBuf(HttpContext ctx, IDictionary<string, string> head, byte[] buf)
        {
            foreach (var kv in head) ctx.Response.Headers[kv.Key] = kv.Value;
            ctx.Response.ContentLength = buf.Length;
            ctx.Response.StatusCode = 200;
            if (ctx.Request.Method != "HEAD") await ctx.Response.Body.WriteAsync(buf, 0, buf.Length);
        }

        static async Task Send304(HttpContext ctx, IDictionary<string, string> head)
        {
            foreach (var kv in head) ctx.Response.Headers[kv.Key] = kv.Value;
            ctx.Response.StatusCode = 304;
            await Task.CompletedTask;
        }

        async Task ServeIndex(HttpContext ctx)
        {
            Index made;
            try { made = StampedIndex(); } catch (Exception) { await End(ctx, 404, "Not found"); return; }
            string enc = EncOf(ctx.Request), etag = "\"" + made.Tag + (enc.Length > 0 ? "-" + enc : "") + "\"";
            var head = new Dictionary<string, string> { ["Content-Type"] = Mime[".html"], ["Cache-Control"] = CacheAsk, ["ETag"] = etag, ["Vary"] = "Accept-Encoding" };
            if (NotChanged(ctx.Request, etag, null)) { await Send304(ctx, head); return; }
            if (enc.Length == 0) { await SendBuf(ctx, head, made.Buf); return; }
            head["Content-Encoding"] = enc;
            byte[] z;
            try { z = made.Zip.GetOrAdd(enc, e => Compress(made.Buf, e)); }
            catch (Exception) { head.Remove("Content-Encoding"); await SendBuf(ctx, head, made.Buf); return; }
            await SendBuf(ctx, head, z);
        }

        // path.normalize (posix) — 앞 "/"가 있는 주소만 온다
        public static string NormalizePosix(string p)
        {
            bool abs = p.StartsWith("/", StringComparison.Ordinal);
            bool trail = p.EndsWith("/", StringComparison.Ordinal);
            var st = new List<string>();
            foreach (var seg in p.Split('/'))
            {
                if (seg.Length == 0 || seg == ".") continue;
                if (seg == "..") { if (st.Count > 0 && st[st.Count - 1] != "..") st.RemoveAt(st.Count - 1); else if (!abs) st.Add(".."); continue; }
                st.Add(seg);
            }
            string r = string.Join("/", st);
            if (r.Length == 0) return abs ? "/" : (trail ? "./" : ".");
            if (trail) r += "/";
            return abs ? "/" + r : r;
        }

        // serveFile(req, res, req.url)
        public async Task Serve(HttpContext ctx, string urlPath)
        {
            int qi = urlPath.IndexOf('?');
            string query = qi < 0 ? "" : urlPath.Substring(qi + 1);
            string rel;
            try { rel = JsUri.DecodeURIComponent(qi < 0 ? urlPath : urlPath.Substring(0, qi)); }
            catch (FormatException) { await End(ctx, 400, "Bad request"); return; }   // 깨진 % 주소
            if (rel == "/" || rel == "") rel = "/index.html";
            string norm = Regex.Replace(NormalizePosix(rel), "^[/\\\\]+", "");
            string top = Regex.Split(norm, "[/\\\\]")[0];
            if (!WebPages.Contains(norm) && !WebDirs.Contains(top)) { await End(ctx, 404, "Not found"); return; }
            {
                string low = Etherion.Server.Crypto.EmailCrypto.JsLower(norm);   // 맥 · 윈도는 대소문자를 가리지 않는다 — /audio/INBOX/… 로 돌아 들어오던 길
                char sep = Path.DirectorySeparatorChar;
                foreach (var d0 in WebSkip)
                {
                    string d = d0.Replace('/', sep);
                    if (low == d || low.StartsWith(d + sep, StringComparison.Ordinal)) { await End(ctx, 404, "Not found"); return; }
                }
            }
            if (norm == "index.html") { await ServeIndex(ctx); return; }
            string full = Path.Combine(_root, norm);
            if (!full.StartsWith(_root + Path.DirectorySeparatorChar, StringComparison.Ordinal)) { await End(ctx, 403); return; }
            if (full.IndexOf('\0') >= 0) throw new ArgumentException("path contains null byte");
            var st = new FileInfo(full);
            if (!st.Exists) { await End(ctx, 404, "Not found"); return; }
            string ext = Etherion.Server.Crypto.EmailCrypto.JsLower(ExtName(full)), tag = FileTag(st);
            double mtimeMs = (st.LastWriteTimeUtc - DateTime.UnixEpoch).TotalMilliseconds;
            string lm = st.LastWriteTimeUtc.ToString("ddd, dd MMM yyyy HH:mm:ss 'GMT'", CultureInfo.InvariantCulture);
            string enc = ZipExt.Contains(ext) && st.Length >= ZipMin ? EncOf(ctx.Request) : "";
            string etag = "\"" + tag + (enc.Length > 0 ? "-" + enc : "") + "\"";
            var fixedM = Regex.Match(query, "(?:^|&)v=([^&]*)");
            string cache = fixedM.Success && fixedM.Groups[1].Value == tag ? CacheFixed : Regex.IsMatch(ext, "^\\.(?:js|css|json|html)\\z") ? CacheAsk : CacheMedia;
            var head = new Dictionary<string, string> { ["Content-Type"] = Mime.TryGetValue(ext, out var mt) ? mt : "application/octet-stream", ["Cache-Control"] = cache, ["ETag"] = etag, ["Last-Modified"] = lm };
            if (ZipExt.Contains(ext)) head["Vary"] = "Accept-Encoding";
            if (NotChanged(ctx.Request, etag, mtimeMs)) { await Send304(ctx, head); return; }
            if (enc.Length > 0)
            {
                byte[] z;
                try { z = Zipped(full, tag, enc); }
                catch (Exception e) { _err(e); await End(ctx, 500); return; }
                head["Content-Encoding"] = enc;
                await SendBuf(ctx, head, z);
                return;
            }
            foreach (var kv in head) ctx.Response.Headers[kv.Key] = kv.Value;
            ctx.Response.ContentLength = st.Length;
            ctx.Response.StatusCode = 200;
            if (ctx.Request.Method == "HEAD") return;
            using (var fs = new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 65536, true))
                await fs.CopyToAsync(ctx.Response.Body);
        }

        // path.extname: 마지막 이름의 마지막 "." 부터 (이름이 "."로 시작하고 다른 "."가 없으면 "")
        static string ExtName(string full)
        {
            string name = Path.GetFileName(full);
            int i = name.LastIndexOf('.');
            return i <= 0 ? "" : name.Substring(i);
        }
    }
}
