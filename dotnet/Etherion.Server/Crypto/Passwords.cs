using System;
using System.Security.Cryptography;
using System.Text;

namespace Etherion.Server.Crypto
{
    // server.js 201–210 hashPw · checkPw (server/admin.js도 같은 모양): "scrypt$" + 소금(16바이트 hex 32자) + "$" + scrypt(pw, 소금, 32) hex
    //   소금은 hex 글자 그대로의 UTF-8 바이트를 scrypt에 넣는다(Node가 글자열 소금을 풀지 않음 — S3).
    public static class Passwords
    {
        public const int N = 16384, R = 8, P = 1, KeyLen = 32;   // Node scryptSync 기본값

        public static byte[] ScryptNode(string pw, string salt)
        {
            return Scrypt.Derive(Encoding.UTF8.GetBytes(pw), Encoding.UTF8.GetBytes(salt), N, R, P, KeyLen);
        }

        public static string HashPw(string pw)
        {
            string salt = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
            return HashWith(pw, salt);
        }

        public static string HashWith(string pw, string salt) { return "scrypt$" + salt + "$" + Convert.ToHexStringLower(ScryptNode(pw, salt)); }

        // checkPw: "scrypt$"로 시작하지 않으면 false. split("$")의 [1] 소금 · [2] hex.
        //   hex는 Buffer.from(hex, "hex")처럼 읽는다(hex가 아닌 짝에서 멈춤) → 길이가 다르면 false.
        //   Node는 "$"가 모자란 글(hex 없음)에서 예외를 던져 500이 된다 — C#은 false (QUIRKS 서버 절).
        public static bool CheckPw(string pw, string stored)
        {
            if (string.IsNullOrEmpty(stored) || !stored.StartsWith("scrypt$", StringComparison.Ordinal)) return false;
            var parts = stored.Split('$');
            if (parts.Length < 3) return false;
            byte[] b = Tokens.FromHexLoose(parts[2]);
            if (b.Length != KeyLen) return false;
            byte[] a = ScryptNode(pw, parts[1]);
            return CryptographicOperations.FixedTimeEquals(a, b);
        }
    }
}
