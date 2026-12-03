using System;
using System.Security.Cryptography;
using System.Text;

namespace Etherion.Server.Crypto
{
    // server.js 211 tokenKey · 216 새 토큰 · 196 sameText
    public static class Tokens
    {
        // crypto.createHash("sha256").update(String(t)).digest("hex")
        public static string TokenKey(string t) { return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(t ?? "null"))); }

        // crypto.randomBytes(24).toString("base64url") — 32자
        public static string NewToken() { return Base64Url(RandomNumberGenerator.GetBytes(24)); }

        // Buffer.toString("base64url"): = 채움 없음
        public static string Base64Url(byte[] b)
        {
            return Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }

        // Buffer.from(s, "base64url") · "base64": 두 글자판을 다 받고, 모르는 글자는 건너뛰고, = 에서 멈춘다(Node처럼 너그럽게)
        public static byte[] FromBase64Loose(string s)
        {
            var outb = new System.Collections.Generic.List<byte>(s.Length * 3 / 4 + 3);
            int acc = 0, bits = 0;
            foreach (char c in s)
            {
                int v;
                if (c >= 'A' && c <= 'Z') v = c - 'A';
                else if (c >= 'a' && c <= 'z') v = c - 'a' + 26;
                else if (c >= '0' && c <= '9') v = c - '0' + 52;
                else if (c == '+' || c == '-') v = 62;
                else if (c == '/' || c == '_') v = 63;
                else if (c == '=') break;
                else continue;
                acc = (acc << 6) | v; bits += 6;
                if (bits >= 8) { bits -= 8; outb.Add(unchecked((byte)(acc >> bits))); acc &= (1 << bits) - 1; }
            }
            return outb.ToArray();
        }

        // Buffer.from(s, "hex"): 두 글자씩 읽다가 hex가 아닌 짝을 만나면 거기서 멈춘다(홀수 끝 글자는 버림)
        public static byte[] FromHexLoose(string s)
        {
            var outb = new System.Collections.Generic.List<byte>(s.Length / 2);
            for (int i = 0; i + 1 < s.Length; i += 2)
            {
                int a = HexVal(s[i]), b = HexVal(s[i + 1]);
                if (a < 0 || b < 0) break;
                outb.Add(unchecked((byte)(a * 16 + b)));
            }
            return outb.ToArray();
        }

        static int HexVal(char c)
        {
            if (c >= '0' && c <= '9') return c - '0';
            if (c >= 'a' && c <= 'f') return c - 'a' + 10;
            if (c >= 'A' && c <= 'F') return c - 'A' + 10;
            return -1;
        }

        // sameText(a, b): UTF-8 바이트 길이가 같고 timing-safe로 같음
        public static bool SameText(string a, string b)
        {
            byte[] x = Encoding.UTF8.GetBytes(a ?? ""), y = Encoding.UTF8.GetBytes(b ?? "");
            return x.Length == y.Length && CryptographicOperations.FixedTimeEquals(x, y);
        }
    }
}
