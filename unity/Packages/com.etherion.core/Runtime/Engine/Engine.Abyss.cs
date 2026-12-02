using System;
using System.Collections.Generic;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Etherion.Core.State;

namespace Etherion.Core.Combat
{
    // engine.js 1664–1785 (기준 커밋 b7deed93): v3.65 심연 마족 — abOn · abCfg · abPaid([피의 계약]) · abLeech([흡혈]) ·
    //   A2_HOLY_CUT · a2Holy(빛의 몸) · abBleedOn · abBleedTick([출혈]) · abVeil([그림자 걸음]) · abRob([강탈]) ·
    //   abOfferOpen · abMark · abOfferClose · abOwed · abOffer([제물] 증표).
    //   수치는 ABYSS(tables.json — 게임에서는 늘 있다).
    public static partial class Engine
    {
        // 1667 abOn(k): ABYSS.off[k]로 끈 능력(도구 전용, 게임 데이터에는 off가 없다 — AbyssDef)
        public static bool AbOn(GameData D, string k) { return true; }

        // 1668 abCfg(): ABYSS(없으면 기본값 — tables.json에 ABYSS가 늘 있어 쓰이지 않는다)
        public static AbyssDef AbCfg(GameData D)
        {
            return D.T.ABYSS ?? new AbyssDef { robCond = "any", robGain = "lv", leech = 0.5, leechOver = true };
        }

        // 1670–1673 abPaid(X, caster, n): 마법이 생명을 냈다 — 이번 턴 낸 대가(X.paid)에 더하고, [피의 계약 N] 유닛마다 공격 +N(이번 턴)
        public static void AbPaid(CombatCtx X, int caster, int n)
        {
            X.paid = X.paid ?? new[] { 0, 0 }; X.paid[caster] += n;
            foreach (var u in LiveUnits(X.D, X.P[caster]))
            {
                int v = AbilOf(X.D, u).pact;
                if (v != 0) { int r = AddStat(X, u, "a", v); if (r != 0) Lg(X, "[피의 계약] " + C(X.D, u).name + " 공격 +" + r + " (이번 턴 바친 제물 " + X.paid[caster] + ")", "good"); }
            }
        }

        // 1676–1684 abLeech(X, u, got, foeHp): [흡혈] — 맞붙어 준 피해의 절반(올림)만큼 체력을 채운다(맞선 상대가 맞기 전 남은 체력까지).
        //   다 찬 뒤 남는 몫은 이번 턴 체력 +. 체력에 눌림(▼)이 있으면 차지 않는다. foeHp는 부르는 두 곳(attackOne) 모두 수
        public static void AbLeech(CombatCtx X, CardInst u, int got, int foeHp)
        {
            if (!(got > 0) || !u.t.alive || !AbilOf(X.D, u).leech) return;
            if (u.t.floor != null && u.t.floor.h != null && !u.t.floor.h.hi.IsNullish) { Fl(X, u.uid, "눌림 체력", "miss"); return; }
            var A = AbCfg(X.D);
            int amt = Math.Min(JsV.Int(Math.Ceiling(got * A.leech), "abLeech amt"), Math.Max(0, foeHp)), heal = Math.Min(amt, u.t.dmg);
            u.t.dmg -= heal;
            int over = A.leechOver ? amt - heal : 0;
            if (over > 0) u.t.h += over;
            if (heal + over > 0) { Fl(X, u.uid, "흡혈 ♥+" + (heal + over), "heal"); Lg(X, "[흡혈] " + C(X.D, u).name + " 체력 +" + (heal + over), "good"); }
        }

        // 1688 A2_HOLY_CUT: v3.90 빛의 몸 — 천족 유닛이 받는 출혈 −1
        public const int A2_HOLY_CUT = 1;

        // 1689 a2Holy(u): 천족 유닛 — C(u).g는 카드 데이터에 없는 열쇠(CardDef에 g가 없다)라 늘 거짓, 실제로는 id 꼴(/(^|-)A2(-|$)/)로 본다
        public static bool A2Holy(GameData D, CardInst u) { return u != null && IsUnit(D, u) && C(D, u) != null && IdHasFlag(u.id, "A2"); }

        // /(^|-)<깃발>(-|$)/.test(id) — a2Holy · mrWet의 id 꼴(JS 함수가 아님)
        static bool IdHasFlag(string id, string flag)
        {
            int from = 0;
            for (;;)
            {
                int i = id.IndexOf(flag, from, StringComparison.Ordinal); if (i < 0) return false;
                int end = i + flag.Length;
                if ((i == 0 || id[i - 1] == '-') && (end == id.Length || id[end] == '-')) return true;
                from = i + 1;
            }
        }

        // 1690–1707 abBleedOn(X, src, tgt): [출혈 N] — 맞붙어 피해를 준 상대가 살아남으면 출혈 +N(쌓인다, 이번 턴만)
        public static void AbBleedOn(CombatCtx X, CardInst src, CardInst tgt)
        {
            var D = X.D;
            int n = AbilOf(D, src).bleed;
            if (!(n > 0) || !tgt.t.alive) return;
            if (tgt.t.noBleed == true) { Fl(X, tgt.uid, "정화 · 출혈 없음", "shield block"); return; }
            if (A2Holy(D, tgt))
            {
                int m = n - A2_HOLY_CUT;
                if (!(m > 0)) { Fl(X, tgt.uid, "빛의 몸 · 출혈 없음", "shield block"); Lg(X, "[출혈] " + C(D, tgt).name + "은(는) 빛의 몸이라 출혈이 붙지 않았다", "sys"); return; }
                tgt.t.bleed = (tgt.t.bleed ?? 0) + m; tgt.t.bleedBy = src.uid;
                X.bleedSrc = X.bleedSrc ?? new OrderedMap<int, CardInst>(); X.bleedSrc[src.uid] = src;
                Fl(X, tgt.uid, "출혈 " + tgt.t.bleed, "debuff");
                Lg(X, "[출혈 " + n + "] " + C(D, tgt).name + "에 출혈 " + m + "이 걸렸다(빛의 몸 −" + A2_HOLY_CUT + ") — 맞붙음이 끝날 때마다 체력 −" + tgt.t.bleed, "sys");
                return;
            }
            tgt.t.bleed = (tgt.t.bleed ?? 0) + n; tgt.t.bleedBy = src.uid;
            X.bleedSrc = X.bleedSrc ?? new OrderedMap<int, CardInst>(); X.bleedSrc[src.uid] = src;
            Fl(X, tgt.uid, "출혈 " + tgt.t.bleed, "debuff");
            Lg(X, "[출혈 " + n + "] " + C(D, tgt).name + "에 출혈이 걸렸다 — 맞붙음이 끝날 때마다 체력 −" + tgt.t.bleed, "sys");
        }

        // 1709–1724 abBleedTick(X): 맞붙음이 끝난 뒤 출혈 유닛마다 체력 −출혈([가호 N]만 틱마다 N 줄인다). 쓰러진 유닛이 있으면 true(부른 곳이 치운다)
        public static bool AbBleedTick(CombatCtx X)
        {
            var D = X.D;
            bool any = false, died = false;
            foreach (var p in X.P)
                foreach (var u in LiveUnits(D, p))
                {
                    int b = u.t.bleed ?? 0; if (!(b > 0)) continue;
                    any = true;
                    int w = Math.Min(b, Math.Max(0, u.t.ward)), n = b - w;
                    if (n == 0) { Fl(X, u.uid, "가호 · 출혈 막음", "shield block"); Lg(X, "[가호] " + C(D, u).name + "이(가) 출혈 " + b + "를 막았다", "good"); continue; }
                    u.t.dmg += n; Fl(X, u.uid, "출혈 −" + n, "dmg");
                    Lg(X, "[출혈] " + C(D, u).name + " 체력 −" + n + (w != 0 ? " (가호 −" + w + ")" : ""), "bad");
                    if (HpLeft(u) <= 0 && u.t.endure == true) { u.t.endure = false; u.t.dmg = u.t.h - 1; Fl(X, u.uid, "불굴 ♥1", "shield"); Lg(X, "[불굴] " + C(D, u).name + "이(가) 체력 1로 버텼다", "good"); continue; }
                    if (HpLeft(u) <= 0)
                    {
                        u.t.alive = false;
                        u.t.killer = u.t.bleedBy.HasValue ? JsNullable<int>.Of(u.t.bleedBy.Value) : JsNullable<int>.Undefined;   // u.t.killer = u.t.bleedBy
                        u.t.bledOut = true; LgDeath(X, u); died = true;
                    }
                }
            if (any) Step(X, new Fx(), 420);
            return died;
        }

        // 1726–1734 abVeil(X, src, tgt, x): [그림자 걸음] — 맞붙어 받는 피해가 상대와의 레벨 차이만큼 바뀐다
        public static int AbVeil(CombatCtx X, CardInst src, CardInst tgt, int x)
        {
            var D = X.D;
            if (!(x > 0) || !tgt.t.alive || !AbilOf(D, tgt).veil) return x;
            int gap = C(D, src).lv - C(D, tgt).lv;
            if (gap == 0) return x;
            int y = Math.Max(0, x - gap);
            Fl(X, tgt.uid, gap > 0 ? "그림자 걸음 −" + (x - y) : "그림자 걸음 +" + (y - x), gap > 0 ? "miss" : "debuff");
            Lg(X, "[그림자 걸음] " + C(D, tgt).name + "이(가) " + C(D, src).name + "에게 받는 피해 " + x + " → " + y + " (레벨 차이 " + Math.Abs(gap) + ")", gap > 0 ? "good" : "bad");
            return y;
        }

        // 1737–1745 abRob(X, o, killer, v): [강탈] — 쓰러뜨린 유닛 레벨에 따라 내 다음 턴 에테르 +(p.bonus, ABYSS.robCond · robGain)
        public static void AbRob(CombatCtx X, Player o, CardInst killer, CardInst v)
        {
            var D = X.D;
            var A = AbCfg(D); int lk = C(D, killer).lv, lv = C(D, v).lv;
            if ((A.robCond == "ge" && lv < lk) || (A.robCond == "le" && lv > lk)) return;
            double g = A.robGain == "lv" ? lv : A.robGain == "half" ? Math.Ceiling(lv / 2.0) : JsV.NumOr0(A.robGain);
            if (!(g > 0)) return;
            int gi = JsV.Int(g, "abRob gain");
            o.bonus = o.bonus + gi;
            Fl(X, "crys" + o.idx, "강탈 · 다음 턴 에테르 +" + gi, "heal");
            Lg(X, "[강탈] " + C(D, killer).name + "이(가) " + C(D, v).name + "을(를) 쓰러뜨려 " + o.name + "의 다음 턴 에테르 +" + gi, "good");
        }

        // 1751–1755 abOfferOpen(X, caster, n, name): 생명을 낸 마법의 [제물] 증표를 연다
        public static void AbOfferOpen(CombatCtx X, int caster, int n, string name)
        {
            X.offers = X.offers ?? new List<Offer>();
            X.offerNow = new Offer { id = X.offers.Count, p = caster, n = n, name = name, uids = new List<int>(), done = false };
            X.offers.Add(X.offerNow);
        }

        // 1756–1762 abMark(X, u): [제물 증표] — 지금 마법이 겨눈 상대 유닛에 붙인다(t.sac = 제물 번호들)
        public static void AbMark(CombatCtx X, CardInst u)
        {
            var off = X.offerNow; if (off == null || u == null || u.t == null || !u.t.alive || off.uids.Contains(u.uid)) return;
            off.uids.Add(u.uid);
            var sac = u.t.sac != null ? new List<int>(u.t.sac) : new List<int>(); sac.Add(off.id); u.t.sac = sac;   // (u.t.sac || []).concat(off.id)
            Fl(X, u.uid, "제물 증표", "debuff");
            Lg(X, "[제물 증표] " + C(X.D, u).name + " — 쓰러지면 바친 생명을 되찾는다 (+" + off.n + ")", "sys");
        }

        // 1763–1767 abOfferClose(X, caster): 상대 유닛을 겨누지 않은 마법이면 상대 맨 앞 유닛에 증표를 붙이고 닫는다
        public static void AbOfferClose(CombatCtx X, int caster)
        {
            var off = X.offerNow; if (off == null || off.p != caster) return;
            if (off.uids.Count == 0) { var Q = QueueOf(X.D, X.P[1 - caster]); var u = Q.Count > 0 ? Q[0] : null; if (u != null) AbMark(X, u); }
            X.offerNow = null;
        }

        // 1768–1772 abOwed(X, i): 아직 돌아올 수 있는 제물 생명(증표 유닛이 살아 있는 제물)
        public static int AbOwed(CombatCtx X, int i)
        {
            int n = 0;
            if (X.offers == null) return 0;
            foreach (var off in X.offers)
            {
                if (off.p != i || off.done) continue;
                bool live = false;
                foreach (var u in X.P[1 - i].field) if (IsUnit(X.D, u) && u.t.alive && off.uids.Contains(u.uid)) { live = true; break; }
                if (live) n += off.n;
            }
            return n;
        }

        // 1773–1784 abOffer(X, o, v): 증표 유닛 v가 쓰러졌다 — 그 마법에 바친 생명이 o에게 돌아오고, 같은 마법의 다른 증표는 힘을 잃는다
        public static void AbOffer(CombatCtx X, Player o, CardInst v)
        {
            var ids = v.t.sac; if (ids == null || ids.Count == 0) return;
            int back = 0; int? to = null;
            var doneIds = new List<int>();
            foreach (var id in ids)
            {
                var off = X.offers != null && id >= 0 && id < X.offers.Count ? X.offers[id] : null;
                if (off == null || off.done || off.p != o.idx) continue;
                off.done = true; back += off.n; to = off.p; doneIds.Add(id);
            }
            if (to == null) return;
            foreach (var q in X.P)
                foreach (var u in q.field)
                    if (IsUnit(X.D, u) && u != v && u.t != null && u.t.sac != null)
                    {
                        u.t.sac = u.t.sac.FindAll(id => !doneIds.Contains(id));
                        if (u.t.sac.Count == 0) u.t.sac = null;   // delete u.t.sac
                    }
            v.t.sacTo = to;
            int b = o.life; o.life = Math.Min(X.D.RULES.lifeCap, o.life + back);
            Fl(X, "life" + o.idx, "제물 +" + (o.life - b), "heal");
            Lg(X, "[제물] " + C(X.D, v).name + " 쓰러짐 — 제물이 받아들여졌다. " + o.name + "의 생명 +" + (o.life - b), "good");
        }
    }
}
