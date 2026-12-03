using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Etherion.Parity
{
    // 정답 줄을 여럿이 함께 돌리되 결과는 늘 줄 차례로 넘긴다 — 몇 갈래로 돌든 같은 Report(같은 글)가 나온다.
    //   Core에는 판 · 전투끼리 나누는 가변 상태가 없다(static 가변 필드 금지 — SourceRulesTests). GameData는 읽기만 한다.
    public static class Par
    {
        // src를 차례로 꺼내(한 번에 하나 — 큰 줄을 쌓아 두지 않는다) f를 threads 갈래로 부르고, 끝난 뒤 sink를 src 차례로 부른다
        public static void Ordered<T, R>(IEnumerable<T> src, int threads, Func<T, R> f, Action<R> sink)
        {
            if (threads <= 1)
            {
                foreach (var x in src) sink(f(x));
                return;
            }
            var done = new ConcurrentDictionary<long, R>();
            var indexed = src.Select((x, i) => (x, i: (long)i));
            var part = Partitioner.Create(indexed, EnumerablePartitionerOptions.NoBuffering);
            Parallel.ForEach(part, new ParallelOptions { MaxDegreeOfParallelism = threads }, p => { done[p.i] = f(p.x); });
            for (long i = 0; i < done.Count; i++) sink(done[i]);
        }
    }
}
