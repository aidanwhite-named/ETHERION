using System;
using System.Collections.Generic;
using Etherion.Core.Data;
using Etherion.Core.Js;

namespace Etherion.Core.Tests.Basics
{
    // Task 19(설계 6.2) 이전에 Runtime이 한국어 글을 읽어 하던 셈 — 지금은 **시험에만** 남는다.
    // 내보낸 필드(slotKeys · evKind · evN)가 이 옛 셈과 모든 카드에서 같은지를 RuleFieldsTests가 지키고,
    // AbilcapTests는 화면 글(raw)이 필요할 때 이것을 쓴다. Runtime은 이 글 읽기를 다시 들이지 않는다(SourceRulesTests.Core_RulesDoNotReadKoreanText).
    public static class OldTextRules
    {
        public const string OnEquipPrefix = "[생명 +";

        public sealed class Slot { public string k; public object v; public string raw; }

        // 옛 CardFns.AbilSlotsOf: 열쇠마다 itemAbilities가 만든 글(raw)을 얻고, 장착 한 번 칸을 빼고, 전체 글 목록 안의 자리로 안정 정렬한다
        public static List<Slot> AbilSlots(GameData D, AbSrc src)
        {
            var r = new List<Slot>();
            if (src == null) return r;
            var order = CardFns.ItemAbilities(D, src);
            foreach (var k in D.T.ABIL_SLOT_KEYS)
            {
                var v = src[k];
                if (!JsV.Truthy(v)) continue;
                var one = new OrderedMap<string, object>();
                if (k == "throw") { one["throw"] = src["throw"]; one["every"] = src["every"]; }
                else if (k == "aura") { one["aura"] = src["aura"]; one["auraG"] = src["auraG"]; }
                else one[k] = v;
                string raw = null;
                foreach (var x in CardFns.ItemAbilities(D, AbSrc.Of(one))) if (!CardFns.IsPinAb(D, x)) { raw = x; break; }
                if (raw == null || raw.StartsWith(OnEquipPrefix, StringComparison.Ordinal)) continue;
                r.Add(new Slot { k = k, v = v, raw = raw });
            }
            JsSort.Stable(r, (a, b) => order.IndexOf(a.raw) - order.IndexOf(b.raw));
            return r;
        }

        // 옛 Engine.AbilRaw의 amp(evName): /^증폭/이면 숫자를 모두 이어 붙인 값(parseInt || 0), 아니면 0
        public static double Amp(string evName)
        {
            if (string.IsNullOrEmpty(evName) || !evName.StartsWith("증폭", StringComparison.Ordinal)) return 0;
            return Digits(evName);
        }

        // 옛 MatchFlow.ActEquipRaw: /^생명 \+/이면 숫자를 모두 이어 붙인 값, 아니면 null(생명을 얻지 않음)
        public static int? LifeOnEquip(string evName)
        {
            if (string.IsNullOrEmpty(evName) || !evName.StartsWith("생명 +", StringComparison.Ordinal)) return null;
            return (int)Digits(evName);
        }

        static double Digits(string s)
        {
            double v = 0;
            foreach (var ch in s) if (ch >= '0' && ch <= '9') v = v * 10 + (ch - '0');
            return v;
        }
    }
}
