using System;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Etherion.Server.Json;

namespace Etherion.Server.Crypto
{
    // server/auth.js 이메일: normEmail · emailKey(HMAC(secret, "email:" + 주소)) · encEmail · decEmail(AES-256-GCM "v1.iv.tag.ct" base64url),
    // server/mailer.js mask. 열쇠: secret은 hex 글자 그대로를 HMAC 열쇠로(createHmac("sha256", CFG.secret)), emailEncKey는 hex를 풀어 32바이트.
    public sealed class EmailCrypto
    {
        readonly byte[] _hmacKey, _encKey;

        public EmailCrypto(string secret, string emailEncKey)
        {
            _hmacKey = Encoding.UTF8.GetBytes(secret ?? "");
            _encKey = Tokens.FromHexLoose(emailEncKey ?? "");
        }

        // hmac(s) — 코드 해시(code:…)에도 쓴다
        public string Hmac(string s) { return Convert.ToHexStringLower(HMACSHA256.HashData(_hmacKey, Encoding.UTF8.GetBytes(s))); }

        public string EmailKey(string e) { return Hmac("email:" + e); }

        // JS 정규식 \s (WhiteSpace + LineTerminator) 대신 쓰는 글자 묶음 — .NET \s와 다르다(\u0085 · \ufeff)
        const string JsWs = "\\t\\n\\v\\f\\r \\u00a0\\u1680\\u2000-\\u200a\\u2028\\u2029\\u202f\\u205f\\u3000\\ufeff";
        static readonly Regex EmailRe = new Regex("^[^" + JsWs + "@<>\"'\\\\,;:]+@[^" + JsWs + "@<>\"'\\\\,;:]+\\.[a-z0-9-]{2,}\\z", RegexOptions.CultureInvariant);

        // normEmail(s): String(s ?? "").trim().toLowerCase() — 6~254자 · 모양 · 앞부분 64자 이하가 아니면 null
        public static string NormEmail(string s)
        {
            string e = JsLower(JsValue.Trim(s ?? ""));
            if (e.Length < 6 || e.Length > 254 || !EmailRe.IsMatch(e) || e.Split('@')[0].Length > 64) return null;
            return e;
        }

        // JS String.prototype.toLowerCase (로캘 없음): 글자마다 소문자, İ → "i\u0307", 낱말 끝 Σ → ς
        public static string JsLower(string s)
        {
            var sb = new StringBuilder(s.Length);
            int i = 0;
            while (i < s.Length)
            {
                Rune r;
                if (Rune.DecodeFromUtf16(s.AsSpan(i), out r, out int n) != System.Buffers.OperationStatus.Done) { sb.Append(s[i]); i++; continue; }
                if (r.Value == 0x130) sb.Append("i\u0307");
                else if (r.Value == 0x3A3) sb.Append(FinalSigma(s, i) ? '\u03C2' : '\u03C3');
                else sb.Append(Rune.ToLowerInvariant(r).ToString());
                i += n;
            }
            return sb.ToString();
        }

        static bool Cased(char c) { return char.IsUpper(c) || char.IsLower(c) || char.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.TitlecaseLetter; }
        static bool CaseIgnorable(char c)
        {
            var k = char.GetUnicodeCategory(c);
            return c == '\'' || c == '.' || c == ':' || c == '\u00b7' || c == '\u2019' || k == System.Globalization.UnicodeCategory.NonSpacingMark
                || k == System.Globalization.UnicodeCategory.EnclosingMark || k == System.Globalization.UnicodeCategory.Format
                || k == System.Globalization.UnicodeCategory.ModifierLetter || k == System.Globalization.UnicodeCategory.ModifierSymbol;
        }

        // Unicode Final_Sigma: 앞에 (무시 글자들 뒤) 대소문자 글자가 있고, 뒤에 (무시 글자들 뒤) 대소문자 글자가 없음
        static bool FinalSigma(string s, int at)
        {
            int k = at - 1;
            while (k >= 0 && CaseIgnorable(s[k])) k--;
            if (k < 0 || !Cased(s[k])) return false;
            k = at + 1;
            while (k < s.Length && CaseIgnorable(s[k])) k++;
            return k >= s.Length || !Cased(s[k]);
        }

        public string EncEmail(string e) { return EncWith(e, RandomNumberGenerator.GetBytes(12)); }

        public string EncWith(string e, byte[] iv)
        {
            var pt = Encoding.UTF8.GetBytes(e);
            var ct = new byte[pt.Length];
            var tag = new byte[16];
            using (var g = new AesGcm(_encKey, 16)) g.Encrypt(iv, pt, ct, tag);
            return "v1." + Tokens.Base64Url(iv) + "." + Tokens.Base64Url(tag) + "." + Tokens.Base64Url(ct);
        }

        // decEmail: 무엇이든 잘못이면 null
        public string DecEmail(string enc)
        {
            try
            {
                var parts = (enc ?? "null").Split('.');
                if (parts[0] != "v1" || parts.Length < 4) return null;
                byte[] iv = Tokens.FromBase64Loose(parts[1]), tag = Tokens.FromBase64Loose(parts[2]), ct = Tokens.FromBase64Loose(parts[3]);
                if (iv.Length != 12 || tag.Length < 12 || tag.Length > 16) return null;
                var pt = new byte[ct.Length];
                using (var g = new AesGcm(_encKey, tag.Length)) g.Decrypt(iv, ct, tag, pt);
                return new UTF8Encoding(false, false).GetString(pt);
            }
            catch (Exception) { return null; }
        }

        // mailer.js mask(email)
        public static string Mask(string email)
        {
            var parts = (email ?? "null").Split('@');
            string a = parts[0], d = parts.Length > 1 ? parts[1] : null;
            if (string.IsNullOrEmpty(d)) return "***";
            int dot = d.LastIndexOf('.');
            return Slice(a, 0, 2) + "***@" + Slice(d, 0, 2) + "***" + (dot > 0 ? d.Substring(dot) : "");
        }

        static string Slice(string s, int a, int b) { b = Math.Min(b, s.Length); return a >= b ? "" : s.Substring(a, b - a); }
    }
}
