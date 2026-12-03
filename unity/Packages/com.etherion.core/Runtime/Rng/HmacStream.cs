using System.Security.Cryptography;
using System.Text;

namespace Etherion.Core.Rng
{
    // server/matchwork.js stream(): 32바이트 블록마다 HMAC-SHA256(key, "r"+i), 큰 쪽 먼저 uint32 / 2^32
    //   HMACSHA256은 블록을 만들 때마다 만들고 바로 dispose한다(RULINGS 넘김 "HmacStream dispose" — 흐름이 Func<double>로 넘겨져
    //   언제 끝나는지 모르므로 오래 붙잡지 않는다). 열쇠는 복사해 둔다.
    public sealed class HmacStream
    {
        readonly byte[] _key;
        byte[] _buf;
        int _o = 32;
        int _i;

        public HmacStream(byte[] key) { _key = (byte[])key.Clone(); }

        public double Next()
        {
            if (_o >= 32)
            {
                using (var h = new HMACSHA256(_key)) _buf = h.ComputeHash(Encoding.ASCII.GetBytes("r" + (_i++)));
                _o = 0;
            }
            uint v = ((uint)_buf[_o] << 24) | ((uint)_buf[_o + 1] << 16) | ((uint)_buf[_o + 2] << 8) | _buf[_o + 3];
            _o += 4;
            return v / 4294967296.0;
        }
    }
}
