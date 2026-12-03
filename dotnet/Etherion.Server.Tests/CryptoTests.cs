using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using Etherion.Core.Meta;
using Etherion.Server.Crypto;
using Newtonsoft.Json.Linq;
using Xunit;

namespace Etherion.Server.Tests
{
    // Task 2: scrypt · 암호 해시 · 이메일 HMAC · AES-GCM · 가리기 · 토큰 — Node가 만든 시험 벡터(Fixtures/node_vectors.json)와 같음
    public class CryptoTests
    {
        static readonly Lazy<JObject> _v = new Lazy<JObject>(() => (JObject)JsJson.Parse(File.ReadAllText(TestKit.Fixture("node_vectors.json"))));
        static JObject V { get { return _v.Value; } }
        static EmailCrypto Ec() { return new EmailCrypto((string)V["secret"], (string)V["emailEncKey"]); }

        static string Hex(byte[] b) { return Convert.ToHexStringLower(b); }

        [Fact]
        public void Scrypt_Rfc7914Vectors()
        {
            // RFC 7914 12장 (네 번째 N=1048576은 1GB라 뺀다)
            Assert.Equal("77d6576238657b203b19ca42c18a0497f16b4844e3074ae8dfdffa3fede21442fcd0069ded0948f8326a753a0fc81f17e8d3e0fb2e0d3628cf35e20c38d18906",
                Hex(Scrypt.Derive(new byte[0], new byte[0], 16, 1, 1, 64)));
            Assert.Equal("fdbabe1c9d3472007856e7190d01e9fe7c6ad7cbc8237830e77376634b3731622eaf30d92e22a3886ff109279d9830dac727afb94a83ee6d8360cbdfa2cc0640",
                Hex(Scrypt.Derive(Encoding.ASCII.GetBytes("password"), Encoding.ASCII.GetBytes("NaCl"), 1024, 8, 16, 64)));
            Assert.Equal("7023bdcb3afd7348461c06cd81fd38ebfda8fbba904f8e3ea9b543f6545da1f2d5432955613f0fcf62d49705242a9af9e61e85dc0d651e40dfcf017b45575887",
                Hex(Scrypt.Derive(Encoding.ASCII.GetBytes("pleaseletmein"), Encoding.ASCII.GetBytes("SodiumChloride"), 16384, 8, 1, 64)));
        }

        [Fact]
        public void Scrypt_MatchesNodeVectors()
        {
            var list = (JArray)V["scrypt"];
            Assert.Equal(20, list.Count);
            foreach (var x in list)
            {
                string pw = (string)x["pw"], salt = (string)x["salt"], stored = (string)x["stored"];
                Assert.Equal(stored, Passwords.HashWith(pw, salt));
                Assert.True(Passwords.CheckPw(pw, stored));
                Assert.False(Passwords.CheckPw(pw + "x", stored));
            }
        }

        [Fact]
        public void HashPw_Shape_AndRoundTrip()
        {
            var h = Passwords.HashPw("test-password");
            Assert.Matches("^scrypt\\$[0-9a-f]{32}\\$[0-9a-f]{64}$", h);   // server.js adminPwProblem의 adminHash 검사와 같은 모양
            Assert.True(Passwords.CheckPw("test-password", h));
            Assert.NotEqual(h, Passwords.HashPw("test-password"));       // 소금이 매번 다름
        }

        [Fact]
        public void CheckPw_RejectsBadShape()
        {
            var good = (string)V["scrypt"][0]["stored"];
            string pw = (string)V["scrypt"][0]["pw"];
            var p = good.Split('$');
            Assert.False(Passwords.CheckPw(pw, null));
            Assert.False(Passwords.CheckPw(pw, ""));
            Assert.False(Passwords.CheckPw(pw, "bcrypt$" + p[1] + "$" + p[2]));            // 접두
            Assert.False(Passwords.CheckPw(pw, "SCRYPT$" + p[1] + "$" + p[2]));
            Assert.False(Passwords.CheckPw(pw, "scrypt$" + p[1] + "$" + p[2].Substring(2)));   // 길이
            Assert.False(Passwords.CheckPw(pw, "scrypt$" + p[1] + "$zz" + p[2].Substring(2)));  // hex 아님 → Buffer.from이 0바이트
            Assert.False(Passwords.CheckPw(pw, "scrypt$" + p[1] + "$" + p[2].Substring(0, 62) + "zz"));
            Assert.False(Passwords.CheckPw(pw, "scrypt$" + p[1]));                            // hex 없음 (Node는 예외 — QUIRKS)
            Assert.False(Passwords.CheckPw(pw, "scrypt$" + p[1] + "0$" + p[2]));             // 다른 소금
            // Node Buffer.from(hex)는 hex가 아닌 꼬리를 버린다 → 64자 뒤에 쓰레기가 붙어도 맞음 (같게)
            Assert.True(Passwords.CheckPw(pw, good + "zz"));
            Assert.True(Passwords.CheckPw(pw, "scrypt$" + p[1] + "$" + p[2].ToUpperInvariant()));
        }

        [Fact]
        public void EmailKey_MatchesNode()
        {
            var ec = Ec();
            var list = (JArray)V["hmac"];
            Assert.Equal(10, list.Count);
            foreach (var x in list)
            {
                string e = (string)x["email"];
                Assert.Equal(x["norm"].Type == JTokenType.Null ? null : (string)x["norm"], EmailCrypto.NormEmail(e));
                Assert.Equal((string)x["key"], ec.EmailKey(EmailCrypto.NormEmail(e) ?? e));
            }
        }

        [Fact]
        public void EmailCrypto_DecryptsNodeCiphertext()
        {
            var ec = Ec();
            foreach (var x in (JArray)V["enc"]) Assert.Equal((string)x["email"], ec.DecEmail((string)x["enc"]));
            foreach (var x in (JArray)V["encBad"]) Assert.Null(ec.DecEmail((string)x["enc"]));
            Assert.Null(ec.DecEmail(null));
            Assert.Null(new EmailCrypto((string)V["secret"], new string('1', 64)).DecEmail((string)V["enc"][0]["enc"]));   // 다른 열쇠
        }

        [Fact]
        public void EmailCrypto_SameIv_SameCiphertextAsNode()
        {
            // 같은 iv면 Node와 같은 글 (iv는 암호문 안에 있다)
            var ec = Ec();
            foreach (var x in (JArray)V["enc"])
            {
                string enc = (string)x["enc"];
                var iv = Tokens.FromBase64Loose(enc.Split('.')[1]);
                Assert.Equal(enc, ec.EncWith((string)x["email"], iv));
            }
            var mine = ec.EncEmail("test@example.com");
            Assert.Matches("^v1\\.[A-Za-z0-9_-]{16}\\.[A-Za-z0-9_-]{22}\\.[A-Za-z0-9_-]+$", mine);
            Assert.Equal("test@example.com", ec.DecEmail(mine));
        }

        [Fact]
        public void EmailCrypto_NodeDecryptsOurs()
        {
            // node가 없으면 건너뜀 (그 자리에서 성공으로 끝낸다)
            string node = FindNode();
            if (node == null) return;
            var ec = Ec();
            var emails = new[] { "test@example.com", "한글@example.test", "o'neil@example.test" };
            var encs = emails.Select(e => ec.EncEmail(e)).ToArray();
            var auth = Path.Combine(TestKit.Root, "server", "auth.js").Replace("\\", "/");
            string script = "const { makeAuth } = require(" + JsJson.Quote(auth) + ");"
                + "const A = makeAuth({ db: {}, CFG: { secret: " + JsJson.Quote((string)V["secret"]) + ", emailEncKey: " + JsJson.Quote((string)V["emailEncKey"]) + " }, markDirty(){}, log(){}, limited: () => false, hit(){}, mailer: { mask: x => x, real: false }, hashPw: () => '', checkPw: () => false });"
                + "process.stdout.write(JSON.stringify(" + JsJson.Stringify(new JArray(encs)) + ".map(A.decEmail)));";
            var psi = new ProcessStartInfo(node) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, StandardOutputEncoding = Encoding.UTF8 };
            psi.ArgumentList.Add("-e");
            psi.ArgumentList.Add(script);
            using var p = Process.Start(psi);
            string outp = p.StandardOutput.ReadToEnd();
            string err = p.StandardError.ReadToEnd();
            p.WaitForExit();
            Assert.True(p.ExitCode == 0, err);
            Assert.Equal(JsJson.Stringify(new JArray(emails)), outp);
        }

        static string FindNode()
        {
            foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator).Concat(new[] { "/opt/homebrew/bin", "/usr/local/bin", "/usr/bin" }))
            {
                var f = Path.Combine(dir, OperatingSystem.IsWindows() ? "node.exe" : "node");
                if (File.Exists(f)) return f;
            }
            return null;
        }

        [Fact]
        public void NormEmail_SameAsNode()
        {
            var list = (JArray)V["norm"];
            Assert.True(list.Count >= 20);
            foreach (var x in list)
                Assert.True((x["norm"].Type == JTokenType.Null ? null : (string)x["norm"]) == EmailCrypto.NormEmail((string)x["email"]), "normEmail(" + JsJson.Quote((string)x["email"]) + ")");
            Assert.Null(EmailCrypto.NormEmail(null));
        }

        [Fact]
        public void Mask_SameAsNode()
        {
            foreach (var x in (JArray)V["masks"]) Assert.Equal((string)x["mask"], EmailCrypto.Mask((string)x["email"]));
        }

        [Fact]
        public void TokenKey_MatchesNode_AndNewTokenShape()
        {
            foreach (var x in (JArray)V["tokenKey"]) Assert.Equal((string)x["key"], Tokens.TokenKey((string)x["token"]));
            var t = Tokens.NewToken();
            Assert.Matches("^[A-Za-z0-9_-]{32}$", t);
            Assert.NotEqual(t, Tokens.NewToken());
            Assert.True(Tokens.SameText("가나", "가나"));
            Assert.False(Tokens.SameText("가나", "가다"));
            Assert.False(Tokens.SameText("a", "ab"));
        }

        [Fact]
        public void HexAndBase64_LooseLikeNodeBuffer()
        {
            Assert.Equal("abcd", Hex(Tokens.FromHexLoose("abcdz0ef")));
            Assert.Equal("ab", Hex(Tokens.FromHexLoose("abc")));
            Assert.Equal("", Hex(Tokens.FromHexLoose("zz")));
            Assert.Equal(Encoding.ASCII.GetBytes("hello"), Tokens.FromBase64Loose("aGVs bG8="));
            Assert.Equal(new byte[] { 0xfb, 0xff }, Tokens.FromBase64Loose("-_8"));
            Assert.Equal(new byte[] { 0xfb, 0xff }, Tokens.FromBase64Loose("+/8="));
        }
    }
}
