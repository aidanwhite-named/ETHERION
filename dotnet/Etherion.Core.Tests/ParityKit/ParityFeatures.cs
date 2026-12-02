using System;
using System.Collections.Generic;

namespace Etherion.Core.Tests.ParityKit
{
    // C#으로 옮긴 기능 열쇠(fights 줄의 tags — golden-formats.md "기능 열쇠"). Task 8~12가 늘렸다 — Task 12 끝에 정답 묶음의 열쇠 전부.
    // 열쇠 꼴: gift · item 능력 열쇠, 마법 op 이름, u:<유니크>, aura, pin, amp · lifeEquip(evName 능력), flag:<깃발>, vanilla(능력 없는 전투).
    // fights 한 줄은 tags가 모두 여기 들어 있을 때만 돈다(ParityRun) — 하나라도 없으면 건너뜀으로 센다.
    public static class ParityFeatures
    {
        // Task 9 마법 등록부(engine.js 864–1343)가 옮긴 op 열쇠 — Fights_SpellOps는 이 가운데 하나라도 든 전투만 돈다.
        //   chain · pin은 Task 8에서 이미 Ported(op pin 본체는 Task 9가 옮겼다).
        //   같은 절의 paidSteal · confuse · phantom · tithe · paidHit · rebirth(심연)는 Task 11이 옮겼다(FlagsA). d0Swap(발톱 · 뿔)은 Task 12(FlagsB).
        public static readonly HashSet<string> SpellOps = new HashSet<string>(StringComparer.Ordinal)
        {
            "multi", "echo", "conjure", "summon", "swapPos", "guard", "perAlly", "steal", "mirror", "blast", "sumDef", "rally", "hp2a", "duel",
            "dsumA", "rot", "swapSt", "selfHit", "xchg", "matchA", "move", "drain", "levelA", "avg", "mimic", "fate", "negate",
        };

        // Task 10 유니크 강화 능력(engine.js 1344–1663)이 옮긴 열쇠 — keywords.json UNIQUE_ABIL의 이름 전부(기록기 fightTags: gift.u → "u:" + 이름).
        //   Fights_Uniques는 이 가운데 하나라도 든 전투만 돈다. jam([자기장 교란])의 규칙은 바탕(attackOne · clashCoins)에 있다.
        public static readonly HashSet<string> Uniques = new HashSet<string>(StringComparer.Ordinal)
        {
            "u:timebomb", "u:ember", "u:scrap", "u:link", "u:charge", "u:jam", "u:wolves", "u:loot", "u:root", "u:seed", "u:tide", "u:siren",
            "u:brand", "u:soul", "u:wings", "u:dawn", "u:eye", "u:absorb",
        };

        // Task 11 깃발 갈래 ①(engine.js 1664–2230)이 옮긴 열쇠 — 심연 · 인어 · 레어 오라 · 엘프 · 고블린 · 새 능력.
        //   Fights_FlagsA는 이 가운데 하나라도 든 전투만 돈다. arcane([마력 공격] mrArc)은 바탕(attackOne)이 이미 불렀다.
        //   flag:G3은 물의 몸(mrWet — gbScorch가 G3 유닛의 화상 −1). bash · taunt는 Task 8에서 이미 Ported.
        //   같은 절 864–1343의 심연 op(paidSteal · confuse · phantom · tithe · paidHit · rebirth)도 여기서 옮겼다.
        public static readonly HashSet<string> FlagsA = new HashSet<string>(StringComparer.Ordinal)
        {
            "pact", "rob", "leech", "veil", "bleed", "paidSteal", "confuse", "phantom", "tithe", "paidHit", "rebirth",
            "arcane", "heal", "calm", "mesmer", "randSwap", "mindCapture", "mrPurge", "mrVeil", "sortFoe", "flag:G3",
            "aura", "auraG",
            "retreat", "volley",
            "ignite", "farmor", "scorch", "detonate", "gbKegs", "gbBlast", "scorchMod",
            "regen", "firm", "purify",
        };

        // Task 12 깃발 갈래 ②(engine.js 2231–3048)가 옮긴 열쇠 — 트롤 · 천족 · 스페셜 아이템 · 발톱 · 뿔 · 오크 맹세 · 엘프 활 · v3.95(천족 · 엘프 · 마족) ·
        //   케라운 · 인어 너울, 그리고 같은 절 864–1343의 d0Swap(1183). Fights_FlagsB는 이 가운데 하나라도 든 전투만 돈다.
        //   flag:A2 = 천족 유닛(a2Holy — 출혈) · [새벽빛] 플레이어(p.light), flag:B2 = 드워프 유닛([공포]의 방어 −1 더 — A1_DWARF).
        //   lifeEquip([생명 +N] — 장착하는 순간 한 번, game.js)은 전투 엔진에 코드가 없다. special(스페셜 아이템 표시)은 기록기가 열쇠로 내지 않고(ITEM_SKIP),
        //   mrTideNow(물때의 노래 SG3-08)는 정답 묶음에 든 전투가 없다 — 둘 다 옮긴 갈래라 넣는다(mrTideNow는 짠 전투가 돈다).
        //   이것까지 더하면 Ported = 정답 묶음(큰 묶음 · smoke · 짠 전투)에 나온 열쇠 전부다(Fights_All_MatchGolden 건너뜀 0).
        public static readonly HashSet<string> FlagsB = new HashSet<string>(StringComparer.Ordinal)
        {
            "armorCrush", "hpGather", "hpSlam",
            "a2Hush", "a2Redeem", "a2Scale", "a2Retrib", "a2Dawn", "a2Martyr", "a2Judge", "a2Wound", "flag:A2",
            "judge", "sentry", "mark", "huntfire", "riposte", "overload", "devour", "flow", "special",
            "g1Crouch", "g1Victory", "g1Ram", "g2Weight", "negBuff", "d0Swap",
            "g1Oath", "g1Grudge",
            "a3Arm", "a3Volley", "a3Confuse",
            "curse", "a1Hellfire", "a1Possess", "a1Dominate", "flag:B2",
            "conduct", "shock",
            "tidal", "swell", "mrTideNow",
            "lifeEquip",
        };

        public static readonly HashSet<string> Ported = new HashSet<string>(StringComparer.Ordinal)
        {
            // Task 8 바탕(engine.js 1–863)
            "vanilla", "ranged", "throw", "every", "crit", "chain", "shred", "magic", "thorns", "shield", "ward", "lock", "pin", "amp",
            "evName", "evText", "ev",
            // Task 8이 더함: 코드가 모두 1–863 안에 있는 열쇠(castSpellCore 효과 switch · attackOne [방패 반격] · 아이템 to · abOrder · gift [수호]).
            //   d2a는 addStat(899)를 부른다 — Engine.SpellOps.cs에 전부 옮겼다.
            "strip", "atk0", "clean", "swap", "rest", "def0", "rage", "d2a", "endure", "taunt", "to", "abOrder", "bash",
            // Task 9가 더함(R27): op "pin"(표시 열쇠 "pin"과 같은 이름 — SPELL_OPS.pin 1190)을 옮긴 뒤 mod 전투가 큰 묶음에서 모두 같다. task-9-report 참고.
            "mod",
            // Task 11이 더함(R27): 열쇠 없는 뒤 절 코드 — 마법 cost.life → [제물](abPaid · abOfferOpen · abMark · abOfferClose · abOffer) ·
            //   grant가 걸어 주는 heal · regen · farmor(mrHeal · nwRegenTick · gbArmor) — 를 옮긴 뒤 이 열쇠의 전투가 큰 묶음에서 모두 같다. task-11-report 참고.
            "dmg", "destroy", "grant",
        };

        static ParityFeatures()
        {
            Ported.UnionWith(SpellOps);   // Task 9
            Ported.UnionWith(Uniques);    // Task 10
            Ported.UnionWith(FlagsA);     // Task 11
            Ported.UnionWith(FlagsB);     // Task 12
        }

        public static bool Covers(IEnumerable<string> tags, ISet<string> ported)
        {
            foreach (var t in tags) if (!ported.Contains(t)) return false;
            return true;
        }
    }
}
