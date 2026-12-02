using System.Security.Cryptography;
using System.Text;

namespace Etherion.Core.Rng
{
    // server/matchwork.js stream(): 32바이트 블록마다 HMAC-SHA256(key, "r"+i), 큰 쪽 먼저 uint32 / 2^32
    public sealed class HmacStream
    {
        readonly HMACSHA256 _hmac;
        byte[] _buf;
        int _o = 32;
        int _i;

        public HmacStream(byte[] key) { _hmac = new HMACSHA256(key); }

        public double Next()
        {
            if (_o >= 32)
            {
                _buf = _hmac.ComputeHash(Encoding.ASCII.GetBytes("r" + (_i++)));
                _o = 0;
            }
            uint v = ((uint)_buf[_o] << 24) | ((uint)_buf[_o + 1] << 16) | ((uint)_buf[_o + 2] << 8) | _buf[_o + 3];
            _o += 4;
            return v / 4294967296.0;
        }
    }
}
