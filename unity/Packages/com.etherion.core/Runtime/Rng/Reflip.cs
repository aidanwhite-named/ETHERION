using Etherion.Core.Js;

namespace Etherion.Core.Rng
{
    // game.js:65-69 reflipRand 의 식. seed는 JS의 ^ 처럼 32비트로 본다.
    public static class Reflip
    {
        public static double Rand(int seed, int turn, int n, int uid, int idx)
        {
            unchecked
            {
                int h = seed
                    ^ JsMath.Imul(turn + 1, JsMath.ToInt32(2654435761.0))   // Math.imul은 2654435761을 ToInt32로 본다
                    ^ JsMath.Imul(n + 7, 40503)
                    ^ JsMath.Imul(uid + 13, 69069)
                    ^ JsMath.Imul(idx + 3, 1103515245);
                return new Mulberry32(h).Next();
            }
        }
    }
}
