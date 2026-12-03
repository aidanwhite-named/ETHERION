using System;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Etherion.Server.Features;
using Xunit;

namespace Etherion.Server.Tests
{
    // Task 20: 정적 파일 (전환 기간 어댑터, S6 — server.js 575–702)
    public class StaticTests
    {
        // 작은 웹 폴더: index.html · privacy.html · js/a.js(큰 글) · css/b.css · img/c.png · audio/inbox/x.ogg · server/config.json
        static string Web()
        {
            var d = TestKit.TempDir();
            foreach (var sub in new[] { "js", "css", "img", "audio/inbox", "server" }) Directory.CreateDirectory(Path.Combine(d, sub));
            File.WriteAllText(Path.Combine(d, "index.html"), "<html><script src=\"js/a.js?v=old\"></script><link href=\"css/b.css\"><script src=\"js/none.js\"></script></html>");
            File.WriteAllText(Path.Combine(d, "privacy.html"), "privacy");
            File.WriteAllText(Path.Combine(d, "js", "a.js"), new string('x', 5000));
            File.WriteAllText(Path.Combine(d, "css", "b.css"), "body{}");
            File.WriteAllBytes(Path.Combine(d, "img", "c.png"), new byte[] { 1, 2, 3 });
            File.WriteAllText(Path.Combine(d, "audio", "inbox", "x.ogg"), "x");
            File.WriteAllText(Path.Combine(d, "server", "config.json"), "{}");
            File.WriteAllText(Path.Combine(d, "AGENTS.md"), "x");
            return d;
        }

        static async Task<HttpResponseMessage> Get(HttpClient c, string path, string ae = null, string inm = null, string ims = null, string method = "GET")
        {
            var req = new HttpRequestMessage(new HttpMethod(method), path);
            if (ae != null) req.Headers.TryAddWithoutValidation("Accept-Encoding", ae);
            if (inm != null) req.Headers.TryAddWithoutValidation("If-None-Match", inm);
            if (ims != null) req.Headers.TryAddWithoutValidation("If-Modified-Since", ims);
            return await c.SendAsync(req);
        }

        static string H(HttpResponseMessage r, string k)
        {
            if (r.Headers.TryGetValues(k, out var v)) return string.Join(",", v);
            if (r.Content.Headers.TryGetValues(k, out var w)) return string.Join(",", w);
            return null;
        }

        [Fact]
        public async Task Static_ListOnly_Skip_BadPercent()
        {
            var web = Web();
            await using var s = await TestKit.Start(TestKit.TempDir(), null, null, "--web", web);
            using var c = new HttpClient(new HttpClientHandler { AutomaticDecompression = DecompressionMethods.None }) { BaseAddress = new Uri(s.BaseUrl) };
            Assert.Equal(200, (int)(await Get(c, "/privacy.html")).StatusCode);
            Assert.Equal(200, (int)(await Get(c, "/css/b.css")).StatusCode);
            foreach (var p in new[] { "/server/config.json", "/AGENTS.md", "/audio/inbox/x.ogg", "/audio/INBOX/x.ogg", "/js/nope.js", "/js/", "/terms.html" })
            {
                var r = await Get(c, p);
                Assert.True(404 == (int)r.StatusCode, p);
                Assert.Equal("Not found", await r.Content.ReadAsStringAsync());
            }
            // .. 는 뿌리 밖으로 못 나간다 (normalize 뒤 server/…)
            Assert.Equal(404, (int)(await Get(c, "/js/../server/config.json")).StatusCode);
            Assert.Equal(404, (int)(await Get(c, "/%2e%2e/server/config.json")).StatusCode);
            var bad = await Get(c, "/js/%E0%A4%A");
            Assert.Equal(400, (int)bad.StatusCode);
            Assert.Equal("Bad request", await bad.Content.ReadAsStringAsync());
            Assert.Equal("nosniff", H(await Get(c, "/css/b.css"), "X-Content-Type-Options"));
        }

        [Fact]
        public async Task Static_ETag_304_FixedCache_Media_Zip()
        {
            var web = Web();
            await using var s = await TestKit.Start(TestKit.TempDir(), null, null, "--web", web);
            using var c = new HttpClient(new HttpClientHandler { AutomaticDecompression = DecompressionMethods.None }) { BaseAddress = new Uri(s.BaseUrl) };
            var fi = new FileInfo(Path.Combine(web, "css", "b.css"));
            string tag = StaticFiles.FileTag(fi);
            var r = await Get(c, "/css/b.css");
            Assert.Equal("\"" + tag + "\"", H(r, "ETag"));
            Assert.Equal("no-cache", H(r, "Cache-Control"));
            Assert.Equal("text/css; charset=utf-8", H(r, "Content-Type"));
            Assert.Equal("Accept-Encoding", H(r, "Vary"));
            Assert.Equal(304, (int)(await Get(c, "/css/b.css", inm: "W/\"" + tag + "\", \"zz\"")).StatusCode);
            Assert.Equal(304, (int)(await Get(c, "/css/b.css", ims: fi.LastWriteTimeUtc.AddSeconds(1).ToString("R"))).StatusCode);
            Assert.Equal(200, (int)(await Get(c, "/css/b.css", ims: fi.LastWriteTimeUtc.AddSeconds(-5).ToString("R"))).StatusCode);
            Assert.Equal(StaticFiles.CacheFixed, H(await Get(c, "/css/b.css?x=1&v=" + tag), "Cache-Control"));
            Assert.Equal("no-cache", H(await Get(c, "/css/b.css?v=other"), "Cache-Control"));
            var img = await Get(c, "/img/c.png");
            Assert.Equal(StaticFiles.CacheMedia, H(img, "Cache-Control"));
            Assert.Equal("image/png", H(img, "Content-Type"));
            Assert.Null(H(img, "Vary"));
            // 큰 글 파일: br · gzip (작은 것은 줄이지 않음)
            var br = await Get(c, "/js/a.js", "gzip, deflate, br");
            Assert.Equal("br", H(br, "Content-Encoding"));
            Assert.EndsWith("-br\"", H(br, "ETag"));
            var raw = new MemoryStream();
            using (var d = new BrotliStream(await br.Content.ReadAsStreamAsync(), CompressionMode.Decompress)) d.CopyTo(raw);
            Assert.Equal(5000, raw.Length);
            var gz = await Get(c, "/js/a.js", "gzip");
            Assert.Equal("gzip", H(gz, "Content-Encoding"));
            var raw2 = new MemoryStream();
            using (var d = new GZipStream(await gz.Content.ReadAsStreamAsync(), CompressionMode.Decompress)) d.CopyTo(raw2);
            Assert.Equal(5000, raw2.Length);
            Assert.Null(H(await Get(c, "/css/b.css", "br"), "Content-Encoding"));
            var head = await Get(c, "/js/a.js", method: "HEAD");
            Assert.Equal(5000, head.Content.Headers.ContentLength);
        }

        [Fact]
        public async Task Static_Index_StampsTags()
        {
            var web = Web();
            await using var s = await TestKit.Start(TestKit.TempDir(), null, null, "--web", web);
            using var c = new HttpClient(new HttpClientHandler { AutomaticDecompression = DecompressionMethods.None }) { BaseAddress = new Uri(s.BaseUrl) };
            var r = await Get(c, "/");
            string html = await r.Content.ReadAsStringAsync();
            string ta = StaticFiles.FileTag(new FileInfo(Path.Combine(web, "js", "a.js"))), tb = StaticFiles.FileTag(new FileInfo(Path.Combine(web, "css", "b.css")));
            Assert.Equal("<html><script src=\"js/a.js?v=" + ta + "\"></script><link href=\"css/b.css?v=" + tb + "\"><script src=\"js/none.js\"></script></html>", html);
            Assert.Equal("no-cache", H(r, "Cache-Control"));
            Assert.Matches("^\"[A-Za-z0-9_-]{16}\"$", H(r, "ETag"));
            Assert.Equal(304, (int)(await Get(c, "/index.html", inm: H(r, "ETag"))).StatusCode);
            var gz = await Get(c, "/index.html", "gzip");
            Assert.Equal("gzip", H(gz, "Content-Encoding"));
            Assert.EndsWith("-gzip\"", H(gz, "ETag"));
        }

        [Fact]
        public void NormalizePosix_SameAsNode()
        {
            Assert.Equal("/a/c", StaticFiles.NormalizePosix("/a/b/../c"));
            Assert.Equal("/server/x", StaticFiles.NormalizePosix("/../../server/x"));
            Assert.Equal("/js/", StaticFiles.NormalizePosix("/js//./"));
            Assert.Equal("/", StaticFiles.NormalizePosix("/.."));
        }
    }
}
