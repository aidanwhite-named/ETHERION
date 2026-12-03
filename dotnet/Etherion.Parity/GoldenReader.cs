using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using Newtonsoft.Json;

namespace Etherion.Parity
{
    // 정답 묶음 한 줄: 원문 JSON 그대로 + 읽은 머리(id · set · tags)
    public sealed class GoldenLine
    {
        public string json;                  // 원문 한 줄(canon)
        public string id, set;
        public IReadOnlyList<string> tags;   // fights만 — matches 줄에는 없다(null)
        public string file;
        public int line;                     // 파일 안의 줄 번호(1부터)

        public override string ToString() { return id + " (" + Path.GetFileName(file) + ":" + line + ")"; }
    }

    // 정답 묶음(.jsonl.gz · .jsonl)을 한 줄씩 읽는다 — 파일 하나를 통째로 읽지 않는다(큰 matches는 풀면 수 GB).
    // 돌려주는 IEnumerable은 게으르다: 돌기 시작할 때 파일을 열고, 다 돌거나 멈추면 닫는다.
    public static class GoldenReader
    {
        public const string EnvVar = "ETHERION_GOLDEN";

        static readonly Lazy<(string dir, string source)> _dir =
            new Lazy<(string dir, string source)>(() => Resolve(Environment.GetEnvironmentVariable(EnvVar), RepoPaths.Root));

        // 시험이 쓰는 정답 묶음 폴더와 어디서 정했는가("ETHERION_GOLDEN" · "smoke")
        public static string Dir { get { return _dir.Value.dir; } }
        public static string Source { get { return _dir.Value.source; } }
        public static string PathOf(string name) { return Path.Combine(Dir, name); }

        // R36: 환경 변수 ETHERION_GOLDEN(있으면 — 상대 길은 저장소 뿌리에서, 없는 폴더면 던진다) → 없으면 <repo>/tools/oracle/golden/smoke.
        //   큰 묶음(tools/oracle/golden)이 있어도 저절로 쓰지 않는다 — 큰 묶음 판 시험은 한 시간을 넘는다.
        //   큰 묶음은 ETHERION_GOLDEN=tools/oracle/golden 또는 dotnet run --project dotnet/Etherion.Tools -- parity로 돈다(tools/oracle/README.md)
        public static (string dir, string source) Resolve(string env, string repoRoot)
        {
            if (!string.IsNullOrEmpty(env))
            {
                var d = Path.GetFullPath(Path.Combine(repoRoot, env));   // env가 절대 길이면 그것
                if (!Directory.Exists(d)) throw new DirectoryNotFoundException(EnvVar + " points to a missing folder: " + d);
                return (d, EnvVar);
            }
            return (Path.Combine(repoRoot, "tools", "oracle", "golden", "smoke"), "smoke");
        }

        // fights 줄: id · set · tags 모두 있어야 한다
        public static IEnumerable<GoldenLine> Fights(string file) { return Read(file, true); }

        // matches 줄: id · set(tags 없음)
        public static IEnumerable<GoldenLine> Matches(string file) { return Read(file, false); }

        // 원문 줄(빈 줄은 건너뛴다). .gz면 GZipStream으로 풀며 읽는다
        public static IEnumerable<(int line, string text)> Lines(string file)
        {
            using (var fs = File.OpenRead(file))
            using (var src = file.EndsWith(".gz", StringComparison.OrdinalIgnoreCase) ? (Stream)new GZipStream(fs, CompressionMode.Decompress) : fs)
            using (var sr = new StreamReader(src, new UTF8Encoding(false)))
            {
                string text;
                int n = 0;
                while ((text = sr.ReadLine()) != null)
                {
                    n++;
                    if (text.Length > 0) yield return (n, text);
                }
            }
        }

        static IEnumerable<GoldenLine> Read(string file, bool fight)
        {
            foreach (var (n, text) in Lines(file)) yield return Head(text, file, n, fight);
        }

        // 맨 위 열쇠 가운데 id · set · tags만 읽고 나머지 값은 건너뛴다(steps · timeline을 객체로 만들지 않는다)
        static GoldenLine Head(string text, string file, int n, bool fight)
        {
            var g = new GoldenLine { json = text, file = file, line = n };
            bool hasTags = false;
            try
            {
                using (var jr = new JsonTextReader(new StringReader(text)) { DateParseHandling = DateParseHandling.None, FloatParseHandling = FloatParseHandling.Double })
                {
                    if (!jr.Read() || jr.TokenType != JsonToken.StartObject) throw Bad(file, n, "line is not a JSON object");
                    while (jr.Read() && jr.TokenType == JsonToken.PropertyName)
                    {
                        var key = (string)jr.Value;
                        if (!jr.Read()) throw Bad(file, n, "truncated line");
                        switch (key)
                        {
                            case "id": g.id = Str(jr, file, n, "id"); break;
                            case "set": g.set = Str(jr, file, n, "set"); break;
                            case "tags":
                                if (jr.TokenType != JsonToken.StartArray) throw Bad(file, n, "'tags' must be an array of strings");
                                var tags = new List<string>();
                                while (jr.Read() && jr.TokenType != JsonToken.EndArray)
                                {
                                    if (jr.TokenType != JsonToken.String) throw Bad(file, n, "'tags[" + tags.Count + "]' must be a string");
                                    tags.Add((string)jr.Value);
                                }
                                g.tags = tags; hasTags = true;
                                break;
                            default: jr.Skip(); break;
                        }
                    }
                }
            }
            catch (JsonException e) { throw Bad(file, n, "invalid JSON — " + e.Message); }
            if (g.id == null) throw Bad(file, n, "missing 'id'");
            if (g.set == null) throw Bad(file, n, "missing 'set'");
            if (fight && !hasTags) throw Bad(file, n, "missing 'tags'");
            return g;
        }

        static string Str(JsonTextReader jr, string file, int n, string key)
        {
            if (jr.TokenType != JsonToken.String) throw Bad(file, n, "'" + key + "' must be a string (got " + jr.TokenType + ")");
            return (string)jr.Value;
        }

        static InvalidDataException Bad(string file, int n, string why) { return new InvalidDataException(file + ":" + n + ": " + why); }
    }
}
