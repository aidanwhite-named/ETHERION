using System;
using System.Security.Cryptography;

namespace Etherion.Server.Crypto
{
    // scrypt (RFC 7914) — 바깥 꾸러미 없이 직접 (서버 계획 S3).
    //   B = PBKDF2-HMAC-SHA256(P, S, 1, p·128·r) → 덩이마다 ROMix(Salsa20/8 BlockMix) → PBKDF2-HMAC-SHA256(P, B, 1, dkLen)
    //   Node crypto.scryptSync(pw, salt, 32)의 기본값 N=16384 · r=8 · p=1과 같게 쓴다(Passwords).
    public static class Scrypt
    {
        public static byte[] Derive(byte[] password, byte[] salt, int N, int r, int p, int dkLen)
        {
            if (N < 2 || (N & (N - 1)) != 0) throw new ArgumentException("N must be a power of 2 > 1");
            if (r < 1 || p < 1 || dkLen < 1) throw new ArgumentException("bad scrypt parameters");
            int blockLen = 128 * r;
            byte[] B = Rfc2898DeriveBytes.Pbkdf2(password, salt, 1, HashAlgorithmName.SHA256, p * blockLen);
            var X = new uint[32 * r];
            var V = new uint[32 * r * N];
            var T = new uint[32 * r];
            var Y = new uint[32 * r];
            for (int i = 0; i < p; i++)
            {
                int off = i * blockLen;
                for (int k = 0; k < 32 * r; k++) X[k] = ReadLe(B, off + k * 4);
                RoMix(X, V, T, Y, N, r);
                for (int k = 0; k < 32 * r; k++) WriteLe(B, off + k * 4, X[k]);
            }
            var outb = Rfc2898DeriveBytes.Pbkdf2(password, B, 1, HashAlgorithmName.SHA256, dkLen);
            Array.Clear(V, 0, V.Length);
            Array.Clear(B, 0, B.Length);
            return outb;
        }

        static uint ReadLe(byte[] b, int o) { return b[o] | ((uint)b[o + 1] << 8) | ((uint)b[o + 2] << 16) | ((uint)b[o + 3] << 24); }
        static void WriteLe(byte[] b, int o, uint v) { b[o] = unchecked((byte)v); b[o + 1] = unchecked((byte)(v >> 8)); b[o + 2] = unchecked((byte)(v >> 16)); b[o + 3] = unchecked((byte)(v >> 24)); }

        // scryptROMix: X ← … (X는 32r 낱말)
        static void RoMix(uint[] X, uint[] V, uint[] T, uint[] Y, int N, int r)
        {
            int len = 32 * r;
            for (int i = 0; i < N; i++)
            {
                Array.Copy(X, 0, V, i * len, len);
                BlockMix(X, Y, T, r);
            }
            for (int i = 0; i < N; i++)
            {
                // Integerify: 마지막 64바이트 덩이의 첫 낱말 mod N
                int j = unchecked((int)(X[(2 * r - 1) * 16] & (uint)(N - 1)));
                int vo = j * len;
                for (int k = 0; k < len; k++) X[k] ^= V[vo + k];
                BlockMix(X, Y, T, r);
            }
        }

        // scryptBlockMix: B(2r 덩이) → Y = (B'0, B'2, …, B'1, B'3, …)
        static void BlockMix(uint[] B, uint[] Y, uint[] X16, int r)
        {
            Array.Copy(B, (2 * r - 1) * 16, X16, 0, 16);
            for (int i = 0; i < 2 * r; i++)
            {
                for (int k = 0; k < 16; k++) X16[k] ^= B[i * 16 + k];
                Salsa208(X16);
                int dst = (i % 2 == 0 ? i / 2 : r + i / 2) * 16;
                Array.Copy(X16, 0, Y, dst, 16);
            }
            Array.Copy(Y, 0, B, 0, 32 * r);
        }

        static uint R(uint a, int b) { return (a << b) | (a >> (32 - b)); }

        // Salsa20/8 코어 (앞 16낱말만 씀)
        static void Salsa208(uint[] B)
        {
            uint x0 = B[0], x1 = B[1], x2 = B[2], x3 = B[3], x4 = B[4], x5 = B[5], x6 = B[6], x7 = B[7],
                 x8 = B[8], x9 = B[9], x10 = B[10], x11 = B[11], x12 = B[12], x13 = B[13], x14 = B[14], x15 = B[15];
            unchecked
            {
                for (int i = 0; i < 8; i += 2)
                {
                    x4 ^= R(x0 + x12, 7); x8 ^= R(x4 + x0, 9); x12 ^= R(x8 + x4, 13); x0 ^= R(x12 + x8, 18);
                    x9 ^= R(x5 + x1, 7); x13 ^= R(x9 + x5, 9); x1 ^= R(x13 + x9, 13); x5 ^= R(x1 + x13, 18);
                    x14 ^= R(x10 + x6, 7); x2 ^= R(x14 + x10, 9); x6 ^= R(x2 + x14, 13); x10 ^= R(x6 + x2, 18);
                    x3 ^= R(x15 + x11, 7); x7 ^= R(x3 + x15, 9); x11 ^= R(x7 + x3, 13); x15 ^= R(x11 + x7, 18);
                    x1 ^= R(x0 + x3, 7); x2 ^= R(x1 + x0, 9); x3 ^= R(x2 + x1, 13); x0 ^= R(x3 + x2, 18);
                    x6 ^= R(x5 + x4, 7); x7 ^= R(x6 + x5, 9); x4 ^= R(x7 + x6, 13); x5 ^= R(x4 + x7, 18);
                    x11 ^= R(x10 + x9, 7); x8 ^= R(x11 + x10, 9); x9 ^= R(x8 + x11, 13); x10 ^= R(x9 + x8, 18);
                    x12 ^= R(x15 + x14, 7); x13 ^= R(x12 + x15, 9); x14 ^= R(x13 + x12, 13); x15 ^= R(x14 + x13, 18);
                }
                B[0] += x0; B[1] += x1; B[2] += x2; B[3] += x3; B[4] += x4; B[5] += x5; B[6] += x6; B[7] += x7;
                B[8] += x8; B[9] += x9; B[10] += x10; B[11] += x11; B[12] += x12; B[13] += x13; B[14] += x14; B[15] += x15;
            }
        }
    }
}
