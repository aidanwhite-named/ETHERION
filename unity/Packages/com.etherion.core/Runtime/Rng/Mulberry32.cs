using Etherion.Core.Js;

namespace Etherion.Core.Rng
{
    // game.js / engine.js:100 의 mulberry32 와 비트 단위로 같음
    public sealed class Mulberry32
    {
        int _a;
        public Mulberry32(int seed) { _a = seed; }

        // 같은 상태에서 이어 뽑는 복제본(Unity MatchDriver.Snapshot — 컴퓨터가 판의 복제본에서 생각할 때). 규칙과 무관
        public Mulberry32 Clone() { return new Mulberry32(_a); }

        public double Next()
        {
            unchecked
            {
                _a = _a + 0x6D2B79F5;
                int a = _a;
                int t = JsMath.Imul(a ^ JsMath.UshrBits(a, 15), 1 | a);
                t = (t + JsMath.Imul(t ^ JsMath.UshrBits(t, 7), 61 | t)) ^ t;
                return (uint)(t ^ JsMath.UshrBits(t, 14)) / 4294967296.0;
            }
        }
    }
}
