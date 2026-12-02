using System;
using System.Collections.Generic;

namespace Etherion.Core.Tests.ParityKit
{
    // 지금까지 C#으로 옮긴 기능 열쇠(fights 줄의 tags — golden-formats.md "기능 열쇠"). Task 8~12가 늘린다.
    // 열쇠 꼴: gift · item 능력 열쇠, 마법 op 이름, u:<유니크>, aura, pin, amp · lifeEquip(evName 능력), flag:<깃발>, vanilla(능력 없는 전투).
    // fights 한 줄은 tags가 모두 여기 들어 있을 때만 돈다(ParityRun) — 하나라도 없으면 건너뜀으로 센다.
    public static class ParityFeatures
    {
        public static readonly HashSet<string> Ported = new HashSet<string>(StringComparer.Ordinal)
        {
        };

        public static bool Covers(IEnumerable<string> tags, ISet<string> ported)
        {
            foreach (var t in tags) if (!ported.Contains(t)) return false;
            return true;
        }
    }
}
