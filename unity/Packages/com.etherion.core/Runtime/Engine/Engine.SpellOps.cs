using System;
using System.Collections.Generic;
using System.Linq;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Etherion.Core.State;

namespace Etherion.Core.Combat
{
    // 마법 효과 하나: function (X, 시전자 번호, 마법 카드, 놓인 칸 번호 k, op)
    public delegate void SpellOp(CombatCtx X, int caster, CardInst it, int k, OpDef op);

    // engine.js 864–1343 (기준 커밋 b7deed93): 마법 효과 등록부 — sideUnits · addStat · setStats · statNow · SPELL_OPS(923–1066) ·
    //   stealCard(1068–1088) · SPELL_OPS_2(1089–1340, 1341에서 SPELL_OPS에 합침). 소환 규칙(870–898)은 Engine.Summon.cs.
    //   등록부에는 뒤 절이 Object.assign으로 더하는 이름까지 74개가 모두 있다: castSpellCore가 SPELL_OPS[op.op]를 먼저 보고
    //   (있으면 switch로 가지 않는다), 마법 코인을 미리 던질 때도 SPELL_OPS의 op는 건너뛰기 때문이다.
    //   이 절의 심연 op(paidSteal · confuse · phantom · tithe · paidHit · rebirth)는 Task 11이, d0Swap은 Task 12가 옮겼다.
    public static partial class Engine
    {
        public static readonly IReadOnlyDictionary<string, SpellOp> SPELL_OPS = BuildSpellOps();

        static IReadOnlyDictionary<string, SpellOp> BuildSpellOps()
        {
            var m = new Dictionary<string, SpellOp>(StringComparer.Ordinal);
            // Object.keys(SPELL_OPS) 차례: SPELL_OPS(923) → SPELL_OPS_2(1089) → 뒤 절의 Object.assign
            m["multi"] = Multi; m["chain"] = Chain; m["echo"] = Echo; m["conjure"] = Conjure; m["summon"] = Summon; m["swapPos"] = SwapPos;
            m["guard"] = Guard; m["perAlly"] = PerAlly; m["steal"] = Steal; m["paidSteal"] = PaidSteal; m["confuse"] = Confuse; m["phantom"] = Phantom;
            m["mirror"] = Mirror; m["blast"] = Blast; m["sumDef"] = SumDef; m["rally"] = Rally; m["hp2a"] = Hp2a; m["duel"] = Duel; m["dsumA"] = DsumA;
            m["rot"] = Rot; m["swapSt"] = SwapSt; m["d0Swap"] = D0Swap; m["pin"] = Pin; m["selfHit"] = SelfHit; m["xchg"] = Xchg;
            m["matchA"] = MatchA; m["move"] = Move; m["drain"] = Drain; m["levelA"] = LevelA; m["avg"] = Avg; m["mimic"] = Mimic; m["fate"] = Fate;
            m["tithe"] = Tithe; m["paidHit"] = PaidHit; m["rebirth"] = Rebirth;
            m["negate"] = Negate;
            // 뒤 절이 Object.assign으로 더하는 이름(Task 11: 1846 인어 · 1992 엘프 · 2113 고블린 — 본체는 Engine.Mermaid.cs · Engine.Elf.cs · Engine.Goblin.cs)
            m["randSwap"] = RandSwap; m["mindCapture"] = MindCapture; m["mrPurge"] = MrPurge; m["mrVeil"] = MrVeil; m["sortFoe"] = SortFoe;
            m["retreat"] = Retreat; m["volley"] = Volley;
            m["scorch"] = Scorch; m["detonate"] = Detonate; m["gbKegs"] = GbKegs; m["gbBlast"] = GbBlast; m["scorchMod"] = ScorchMod;
            // Task 12: 2235 · 2264 트롤(Engine.Troll.cs) · 2342 · 2445 천족(Engine.Celestial.cs) · 2570 · 2622 발톱 · 뿔(Engine.Claws.cs) ·
            //   2675 오크 맹세(Engine.OrcOath.cs) · 2704 엘프 활(Engine.ElfBow.cs) · 2744 · 2784 · 2926 v3.95(Engine.V395.cs) · 3040 인어 너울(Engine.MermaidSwell.cs)
            m["armorCrush"] = ArmorCrush; m["hpGather"] = HpGather; m["hpSlam"] = HpSlam;
            m["a2Hush"] = A2Hush; m["a2Redeem"] = A2Redeem; m["a2Scale"] = A2Scale; m["a2Retrib"] = A2Retrib; m["a2Dawn"] = A2Dawn; m["a2Martyr"] = A2Martyr;
            m["g1Crouch"] = G1Crouch; m["g1Victory"] = G1Victory; m["g1Ram"] = G1Ram; m["g2Weight"] = G2Weight; m["negBuff"] = NegBuff;
            m["g1Oath"] = G1Oath; m["g1Grudge"] = G1Grudge; m["a3Arm"] = A3Arm; m["a3Volley"] = A3Volley;
            m["a2Judge"] = A2Judge; m["a2Wound"] = A2Wound; m["a3Confuse"] = A3Confuse;
            m["curse"] = Curse; m["a1Hellfire"] = A1Hellfire; m["a1Possess"] = A1Possess; m["a1Dominate"] = A1Dominate; m["mrTideNow"] = MrTideNow;
            return m;
        }

        // ---------- op 열쇠를 읽는 도우미(JS 함수가 아님) ----------

        // op.side || d · op.st || d 같은 글 열쇠
        static string Or(string s, string d) { return string.IsNullOrEmpty(s) ? d : s; }

        // op.area || { t } · { t, n } — 코드가 만드는 범위(n이 있으면 Has("n"): pickTargets가 slice(0, n)으로 자른다)
        static AreaDef Area(string t) { var a = new AreaDef { t = t }; a.Seen("t"); return a; }
        static AreaDef Area(string t, int n) { var a = new AreaDef { t = t, n = n }; a.Seen("t"); a.Seen("n"); return a; }

        // 수로 쓰는 op.x — 없으면 NaN(JS undefined가 셈에 들어간 값). 글이면 JS가 글로 셈하므로 던진다(line: op.x를 읽는 JS 줄).
        //   아래 셋이 던지는 꼴은 모두 카드 데이터에 없는 꼴이다 — 데이터가 바뀌어 들어오면 조용히 다르게 셈하지 않고 드러낸다
        static double OpXNum(OpDef op, int line, string name)
        {
            if (!op.Has("x")) return double.NaN;
            if (op.x.IsString) throw new InvalidOperationException("engine.js:" + line + " SPELL_OPS." + name + " — string op.x: data shape not in card data");
            return op.x.Number;
        }

        // 스탯 열쇠로 쓰는 op.x("a" · "d" · "h")
        static string OpXKey(OpDef op, int line, string name)
        {
            if (!op.Has("x") || !op.x.IsString) throw new InvalidOperationException("engine.js:" + line + " SPELL_OPS." + name + " — op.x is not a stat key: data shape not in card data");
            return op.x.Str;
        }

        // 스탯 열쇠 하나로 쓰는 op.st || d(글 하나만 — 목록이면 JS가 목록을 열쇠 글로 바꾸므로 던진다)
        static string StKey(OpDef op, string d, int line, string name)
        {
            if (op.st == null) return d;
            if (op.st.IsList) throw new InvalidOperationException("engine.js:" + line + " SPELL_OPS." + name + " — op.st is a list: data shape not in card data");
            return Or(op.st.Str, d);
        }

        // slice(0, n)
        static List<T> Head<T>(List<T> L, int n)
        {
            if (n < 0) n = Math.Max(0, L.Count + n);
            return L.GetRange(0, Math.Min(n, L.Count));
        }

        // slice(start)
        static List<T> Tail<T>(List<T> L, int start)
        {
            if (start < 0) start = Math.Max(0, L.Count + start);
            return start >= L.Count ? new List<T>() : L.GetRange(start, L.Count - start);
        }

        // STAT_KO[s][0]
        static string Ko1(GameData D, string s) { return D.T.STAT_KO[s].Substring(0, 1); }

        static CardInst First(List<CardInst> L) { return L.Count > 0 ? L[0] : null; }

        // ---------- 864–922 ----------

        // 869 sideUnits(X, caster, side)
        public static List<CardInst> SideUnits(CombatCtx X, int caster, string side)
        {
            if (side == "ally") return LiveUnits(X.D, X.P[caster]);
            if (side == "both") { var L = LiveUnits(X.D, X.P[0]); L.AddRange(LiveUnits(X.D, X.P[1])); return L; }
            return LiveUnits(X.D, X.P[1 - caster]);
        }

        // 899–908 addStat(X, u, k, v): 스탯 하나에 v를 더하고 표시를 지킨다. 실제로 바뀐 값을 띄우고 돌려준다
        public static int AddStat(CombatCtx X, CardInst u, string k, int v)
        {
            int b = St(u.t, k);
            if (k == "d" && LockBlocks(X, u) && v < 0) { Fl(X, u.uid, "저주 면역", "miss"); return 0; }
            SetSt(u.t, k, b + v);
            ApplyFloor(u);
            int r = St(u.t, k) - b;
            var fk = u.t.floor != null ? FloorAt(u.t.floor, k) : null;
            if (r != 0) Fl(X, u.uid, X.D.T.STAT_ICON[k] + CardFns.SgnNum(r), r > 0 ? "buff" : "debuff");
            else if (v != 0 && fk != null) Fl(X, u.uid, X.D.T.PIN_KO[fk.m] + " " + X.D.T.STAT_KO[k], "miss");
            return r;
        }

        // setStats의 nv — { a?, d?, h? } (없는 열쇠 = null). h는 "남은 체력"
        public sealed class StatNv
        {
            public int? a, d, h;

            public int? this[string k]
            {
                get { switch (k) { case "a": return a; case "d": return d; case "h": return h; } throw new ArgumentException("stat " + k); }
                set { switch (k) { case "a": a = value; return; case "d": d = value; return; case "h": h = value; return; } throw new ArgumentException("stat " + k); }
            }

            // Object.keys(nv).length > 0
            public bool Any { get { return a.HasValue || d.HasValue || h.HasValue; } }
        }

        // 911–921 setStats(X, u, nv, tag): 공 · 방 · 체를 한꺼번에 새 값으로. nv.h는 "남은 체력" — 받은 피해를 지우고 체력이 그 값이 된다.
        //   그 뒤 표시를 지키고, 체력이 0 이하면 쓰러진다([불굴]은 통하지 않는다). 바뀐 몫 { a, d, h }를 돌려준다
        public static Stats SetStats(CombatCtx X, CardInst u, StatNv nv, string tag)
        {
            var b = new Stats { a = u.t.a, d = u.t.d, h = HpLeft(u) };
            if (nv.a != null) u.t.a = Math.Max(0, nv.a.Value);
            if (nv.d != null && !(LockBlocks(X, u) && nv.d.Value < u.t.d)) u.t.d = nv.d.Value;
            if (nv.h != null) { u.t.h = nv.h.Value; u.t.dmg = 0; }
            ApplyFloor(u);
            int hl = HpLeft(u);
            if (u.t.alive && hl <= 0)
            {
                u.t.alive = false; Fl(X, u.uid, (tag ?? "") + " 체력 0", "dmg big");
                Lg(X, C(X.D, u).name + "의 체력이 0이 되어 쓰러졌다", "bad"); LgDeath(X, u);
            }
            else Fl(X, u.uid, (!string.IsNullOrEmpty(tag) ? tag + " " : "") + u.t.a + "/" + u.t.d + "/" + Math.Max(0, hl), (u.t.a < b.a || hl < b.h) ? "debuff" : "buff");
            return new Stats { a = u.t.a - b.a, d = u.t.d - b.d, h = hl - b.h };
        }

        // 922 statNow(u, k): 체력은 남은 체력
        public static int StatNow(CardInst u, string k) { return k == "h" ? HpLeft(u) : St(u.t, k); }

        // ---------- SPELL_OPS (923–1066) ----------

        // 925–934 multi { side, n, x, phys }: 무작위 대상에게 n번. [증폭]은 상대를 칠 때 한 번 맞을 때마다
        static void Multi(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            var D = X.D;
            int amp = AmpKind(C(D, it)) && Or(op.side, "foe") == "foe" ? Amplify(D, X.P[caster]) : 0;
            for (int i = 0; i < op.n; i++)
            {
                var L = SideUnits(X, caster, Or(op.side, "foe")); if (L.Count == 0) break;
                var u = L[JsMath.FloorInt(X.RNG() * L.Count)];
                int r = SpellDmg(X, u, JsV.Int(OpXNum(op, 930, "multi"), "SPELL_OPS.multi op.x"), amp, op.phys);
                if (r > 0) Hurt(X, u, r, op.phys ? "물리" : "", src: op.phys ? HitSrc.Phys : HitSrc.Normal); else Fl(X, u.uid, "막음", "miss");
                Step(X, new Fx(), 260);
            }
        }

        // 936–939 chain { xs: [3, 2, 1], phys }: 상대 대기열 맨 앞부터 차례로. [증폭]은 맞는 유닛마다
        static void Chain(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            var Q = QueueOf(X.D, X.P[1 - caster]);
            int amp = AmpKind(C(X.D, it)) ? Amplify(X.D, X.P[caster]) : 0;
            for (int i = 0; i < op.xs.Count; i++)
            {
                int v = op.xs[i];
                var u = i < Q.Count ? Q[i] : null;
                if (u == null || !u.t.alive) continue;
                int r = SpellDmg(X, u, v, amp, op.phys);
                if (r > 0) Hurt(X, u, r, "연쇄");
                Step(X, new Fx(), 240);
            }
        }

        // 941–947 echo { id: 작은 마법 카드 ID, k }: 이 마법이 작은 마법 k장을 불러 바로 발동(전장에 오르지 않는다)
        static void Echo(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            for (int i = 0; i < op.k; i++)
            {
                Lg(X, "↳ " + X.D.CARDS[op.id].name + " (" + (i + 1) + "/" + op.k + ")", "spell");
                CastSpell(X, caster, new CardInst { uid = it.uid, id = op.id, echo = true }, k);
                Step(X, new Fx { spell = op.id, shown = it.uid }, 420);
            }
        }

        // 950–965 conjure { id, k }: 작은 마법 k장을 한 장씩 소환한다 — 빈 칸이 있으면 이 마법 바로 다음 칸에 내려앉아 발동하고 부서짐, 없으면 그대로 부서짐
        static void Conjure(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            var p = X.P[caster];
            for (int i = 1; i <= op.k; i++)
            {
                int at = LandSlot(p, it);
                if (at < 0) { Fizzle(X, p, op.id, it, i, op.k); continue; }
                var card = new CardInst { uid = TokUid(X), id = op.id, conj = true };
                LandAt(p, at, card); SetTok(X, card.uid, op.id);
                Lg(X, "↳ " + C(X.D, card).name + " 소환" + (op.k > 1 ? " (" + i + "/" + op.k + ")" : "") + " → " + (p.field.IndexOf(card) + 1) + "번 칸", "spell");
                Step(X, new Fx { conjure = card.uid, shown = card.uid }, 700);
                CastSpell(X, caster, card, p.field.IndexOf(card) + 1);
                Step(X, new Fx { spell = op.id, shown = card.uid }, 650);
                int s = p.field.IndexOf(card); if (s >= 0) p.field[s] = null;
                PackField(X.D, p);
                Step(X, new Fx { shatter = new List<int> { card.uid } }, 520);
            }
        }

        // 967–991 summon { tok: 소환물 카드 ID, stay: 남는지, free }: free면 빈 칸이 있어야 하고 이 마법 바로 다음 칸에, 아니면 이 마법이 부서진 그 자리에
        static void Summon(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            var D = X.D; var p = X.P[caster];
            CardInst u;
            if (op.free)
            {
                int at = LandSlot(p, it.echo == true ? null : it);
                if (at < 0) { Fizzle(X, p, op.tok, it, 1, 1); return; }
                u = new CardInst { uid = TokUid(X), id = op.tok, item = JsNullable<ItemInst>.Null, summoned = X.turn, tokTemp = !op.stay };
                ResetTurn(D, u, false, X.CRULES);
                LandAt(p, at, u); SetTok(X, u.uid, op.tok);
                Step(X, new Fx { conjure = u.uid }, 650);
            }
            else
            {
                int s = it.echo == true ? -1 : p.field.IndexOf(it);
                if (s < 0) s = p.field.IndexOf(null);
                if (s < 0) { Fizzle(X, p, op.tok, it, 1, 1); return; }
                u = new CardInst { uid = TokUid(X), id = op.tok, item = JsNullable<ItemInst>.Null, summoned = X.turn, tokTemp = !op.stay };
                ResetTurn(D, u, false, X.CRULES);
                if (it.echo != true && p.field[s] == it) X.tokFrom = it.uid;
                p.field[s] = u; SetTok(X, u.uid, op.tok);
            }
            int uid = u.uid;
            Fl(X, uid, op.stay ? "소환" : "소환 · 이번 턴", "buff");
            var c = C(D, u);
            Lg(X, c.name + "(" + c.a + (c.@lock != null && c.@lock.a != 0 ? "*" : "") + "/" + c.d + "/" + c.h + ") 소환" + (op.stay ? "" : " — 이번 턴이 끝나면 사라진다"), "good");
        }

        // 993–1000 swapPos: 상대 맨 앞 유닛과 맨 뒤 유닛의 자리를 바꾼다([굳건] 유닛은 자리를 지킨다)
        static void SwapPos(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            var D = X.D; var o = X.P[1 - caster];
            var L = new List<int>();
            for (int i = 0; i < o.field.Count; i++) { var u = o.field[i]; if (IsUnit(D, u) && u.t.alive && !NwFirm(D, u)) L.Add(i); }
            if (L.Count < 2) return;
            int a = L[0], b = L[L.Count - 1];
            var t = o.field[a]; o.field[a] = o.field[b]; o.field[b] = t;
            Fl(X, o.field[a].uid, "앞으로", "debuff"); Lg(X, C(D, o.field[a]).name + " ↔ " + C(D, o.field[b]).name + " 자리 바꿈", "sys");
        }

        // 1002–1007 guard { d }: 아군 중 가장 단단한 유닛이 [수호]로 맨 앞에, 방어 +d
        static void Guard(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            var L = LiveUnits(X.D, X.P[caster]);
            JsSort.Stable(L, (x, y) => (y.t.d * 3 + HpLeft(y)) - (x.t.d * 3 + HpLeft(x)));
            var u = First(L); if (u == null) return;
            u.t.taunt = true; if (op.d != 0 && !(u.t.@lock && op.d < 0)) u.t.d += op.d;
            Fl(X, u.uid, "수호" + (op.d != 0 ? " ⛨+" + op.d : ""), "shield");
        }

        // 1009–1016 perAlly { per, side, front }: 아군 유닛 수 × per 만큼 상대 유닛 전체(front: 맨 앞부터 아군 유닛 수만큼)에게 피해
        static void PerAlly(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            var D = X.D;
            int n = LiveUnits(D, X.P[caster]).Count, x = n * (op.per != 0 ? op.per : 1), amp = AmpKind(C(D, it)) ? Amplify(D, X.P[caster]) : 0;
            Lg(X, "아군 유닛 " + n + "기 × " + (op.per != 0 ? op.per : 1) + " → 피해 " + x + (amp != 0 ? " +증폭 " + amp : ""), "sys");
            if (x == 0 && amp == 0) return;
            var L = op.front ? PickTargets(X, caster, "foe", Area("front", n), k) : SideUnits(X, caster, Or(op.side, "foe"));
            foreach (var u in L) Hurt(X, u, SpellDmg(X, u, x, amp, false), null);
        }

        // 1021–1028 steal: 이 마법과 같은 칸 번호에 놓인 상대 카드를 빼앗아 내 전장 맨 뒤에(유닛이면 이번 턴 내 유닛 — 살아남으면 a1MindEnd가 돌려보낸다)
        static void Steal(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            var D = X.D; var p = X.P[caster]; var o = X.P[1 - caster];
            int mine = it.echo == true ? -1 : p.field.IndexOf(it);
            int col = mine >= 0 ? mine : k - 1;
            var tg = col >= 0 && col < o.field.Count ? o.field[col] : null;
            if (tg == null || (IsUnit(D, tg) && !(tg.t != null && tg.t.alive))) { Lg(X, "상대 " + (col + 1) + "번 칸이 비어 빼앗을 카드가 없다", "sys"); return; }
            StealCard(X, caster, it, tg);
            if (IsUnit(D, tg) && !o.field.Contains(tg)) tg.t.mind = JsBoolStr.FromString("그림자 강탈");   // a1MindEnd가 돌려보낸다(글 = 기록에 쓸 이름)
        }

        // 1030–1036 paidSteal { plus }: 그림자 손아귀 — 상대 유닛 가운데 레벨이 (이번 턴 낸 생명 + plus) 이하인 것 중 레벨이 가장 높은 1기
        //   (같으면 공격이 높은 · 앞의 유닛)를 빼앗는다([굳건] · 이미 빼앗긴 유닛은 빼고)
        static void PaidSteal(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            var D = X.D; var o = X.P[1 - caster];
            int cap = (X.paid != null ? X.paid[caster] : 0) + op.plus;
            var L = QueueOf(D, o).FindAll(u => u.t.stolen != true && !NwFirm(D, u) && C(D, u).lv <= cap);
            if (L.Count == 0) { Lg(X, "레벨 " + cap + " 이하 상대 유닛이 없어 그림자가 허공을 쥐었다", "sys"); Fl(X, it.uid, "빼앗을 유닛 없음", "miss"); return; }
            var tg = L[0]; foreach (var u in L) if (C(D, u).lv > C(D, tg).lv || (C(D, u).lv == C(D, tg).lv && u.t.a > tg.t.a)) tg = u;
            StealCard(X, caster, it, tg);
        }

        // 1038–1049 confuse: 환각 — 상대 맨 앞 유닛이 바로 뒤 제 편 유닛을 제 공격으로 친다(물리, 맞는 유닛의 방어만큼 준다)
        static void Confuse(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            var D = X.D; var Q = QueueOf(D, X.P[1 - caster]); var u = First(Q);
            if (u == null) { Lg(X, "환각에 빠뜨릴 상대 유닛이 없다", "sys"); return; }
            Fl(X, u.uid, "환각", "debuff");
            var v = Q.Count > 1 ? Q[1] : null;
            if (v == null) { Lg(X, C(D, u).name + "이(가) 환각에 빠졌지만 곁에 칠 아군이 없다", "sys"); return; }
            Step(X, new Fx { act = u.uid, tgt = v.uid }, 380);
            int x = Hit(u.t.a, v.t.d);
            Lg(X, "[환각] " + C(D, u).name + "(공 " + u.t.a + ")이(가) 제 편 " + C(D, v).name + "(방 " + v.t.d + ")을(를) 쳤다", "spell");
            if (x > 0) Hurt(X, v, x, "환각", src: HitSrc.Phys); else Fl(X, v.uid, "막음", "miss");
            Step(X, new Fx { act = u.uid, tgt = v.uid, hit = true }, 420);
        }

        // 1052–1065 phantom: 거울 환영 — 상대 유닛 중 공격이 가장 높은 1기와 같은 카드(카드 그대로)를 이 칸에 이번 턴 부른다(소각장에 가지 않는다)
        static void Phantom(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            var D = X.D; var p = X.P[caster]; var src = First(PickTargets(X, caster, "foe", Area("maxA", 1), k));
            if (src == null) { Lg(X, "비출 상대 유닛이 없다", "sys"); Fl(X, it.uid, "비출 유닛 없음", "miss"); return; }
            int s = it.echo == true ? -1 : p.field.IndexOf(it);
            if (s < 0) s = p.field.IndexOf(null);
            if (s < 0) { Fizzle(X, p, src.id, it, 1, 1); return; }
            var u = new CardInst { uid = TokUid(X), id = src.id, item = JsNullable<ItemInst>.Null, summoned = X.turn, tokTemp = true, phantom = true };
            ResetTurn(D, u, false, X.CRULES);
            if (it.echo != true && p.field[s] == it) X.tokFrom = it.uid;
            p.field[s] = u; SetTok(X, u.uid, src.id);
            Fl(X, u.uid, "환영 · 이번 턴", "buff");
            var cs = C(D, src); var cu = C(D, u);
            Lg(X, "[거울 환영] " + cs.name + "의 환영(" + cu.a + "/" + cu.d + "/" + cu.h + ")이 " + p.name + "의 " + (s + 1) + "번 칸에 나타났다 — 이번 턴이 끝나면 사라진다", "good");
            Step(X, new Fx { conjure = u.uid }, 650);
        }

        // 1068–1088 stealCard(X, caster, it, tg): tg를 내 전장 맨 뒤로. it는 이 마법(칸에서 빠진다)
        public static void StealCard(CombatCtx X, int caster, CardInst it, CardInst tg)
        {
            var D = X.D; var p = X.P[caster]; var o = X.P[1 - caster]; int col = o.field.IndexOf(tg);
            if (NwFirm(D, tg)) { Fl(X, tg.uid, "굳건", "shield block"); Lg(X, "[굳건] " + C(D, tg).name + "은(는) 빼앗기지 않는다", "good"); return; }
            var xs = p.field.FindAll(u => u != null && u != it);
            if (xs.Count >= D.RULES.slots) { Lg(X, "내 전장에 놓을 칸이 없어 빼앗지 못했다", "bad"); return; }
            if (col >= 0) o.field[col] = null;   // JS o.field[-1] = null은 칸을 건드리지 않는다
            xs.Add(tg);
            var nf = new List<CardInst>(xs); while (nf.Count < D.RULES.slots) nf.Add(null);
            p.field = nf;
            if (tg.from.IsNullish) tg.from = o.idx;   // 원래 주인(이미 빼앗긴 카드면 처음 주인을 그대로)
            if (IsUnit(D, tg)) { tg.tokTemp = true; if (tg.t != null) tg.t.stolen = true; }
            if (X.pend != null)
            {
                var q = IsSpell(D, tg) ? X.pend.Find(z => z.it == tg) : null;
                if (q != null) { q.p = p; q.who = p == X.A ? "atk" : "def"; }
                foreach (var z in X.pend) if (z.p == p) z.k = p.field.IndexOf(z.it) + 1;   // 당겨진 내 마법들의 칸 번호
            }
            Fl(X, tg.uid, "빼앗김", "debuff");
            Lg(X, p.name + "이(가) 상대 " + (col + 1) + "번 칸의 " + (IsSpell(D, tg) ? "마법 " : "") + C(D, tg).name + "을(를) 빼앗아 내 전장 맨 뒤(" + xs.Count + "번 칸)에 놓았다", "good");
            Step(X, new Fx { act = tg.uid }, 520);
        }

        // ---------- SPELL_OPS_2 (1089–1340) ----------

        // 1091–1102 mirror: 상대 전장의 카드 배치를 좌우로 뒤집는다([굳건] 유닛은 제자리). 대기 중인 마법의 칸도 함께 바뀐다
        static void Mirror(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            var D = X.D; var o = X.P[1 - caster];
            var xs = o.field.FindAll(c => c != null);
            if (xs.Count < 2) { Lg(X, "상대 전장에 카드가 둘보다 적어 바뀌지 않았다", "sys"); return; }
            var old = new List<CardInst>(o.field);
            xs.Reverse();
            var want = new List<CardInst>(xs); while (want.Count < D.RULES.slots) want.Add(null);
            o.field = NwFirmArrange(D, old, want);
            if (X.pend != null) foreach (var q in X.pend) q.k = q.p.field.IndexOf(q.it) + 1;
            foreach (var u in xs) if (IsUnit(D, u)) Fl(X, u.uid, "⇄", "debuff");
            Lg(X, o.name + "의 전장 배치가 거꾸로 뒤집혔다", "sys");
            Step(X, new Fx(), 520);
        }

        // 1104–1112 blast { x, splash }: 상대 맨 앞 유닛에게 피해 x. 그 유닛이 쓰러지면 남은 상대 유닛 전체에게 피해 splash
        static void Blast(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            var D = X.D;
            int amp = AmpKind(C(D, it)) ? Amplify(D, X.P[caster]) : 0;
            var u = First(QueueOf(D, X.P[1 - caster])); if (u == null) return;
            Hurt(X, u, SpellDmg(X, u, JsV.Int(OpXNum(op, 1107, "blast"), "SPELL_OPS.blast op.x"), amp, false), null);
            if (u.t.alive) return;
            Step(X, new Fx(), 260);
            Lg(X, "↳ 유폭 — 상대 유닛 전체에게 피해 " + op.splash + (amp != 0 ? " +증폭 " + amp : ""), "spell");
            foreach (var v in LiveUnits(D, X.P[1 - caster])) Hurt(X, v, SpellDmg(X, v, op.splash, amp, false), "유폭");
        }

        // 1114–1126 sumDef { mul }: 아군 유닛 방어의 합만큼 상대 맨 앞 유닛에게 피해. 쓰러뜨리고 남은 피해는 대기열의 다음 유닛에게.
        //   [증폭]은 처음 맞는 유닛에 한 번(ampHit) — 남으면 피해와 함께 넘어간다. 보호막(절반)이 막은 몫은 넘어가지 않는다
        static void SumDef(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            var D = X.D;
            int sum = 0; foreach (var u in LiveUnits(D, X.P[caster])) sum += Math.Max(0, u.t.d);
            int x = sum * (op.mul != 0 ? op.mul : 1), amp = AmpKind(C(D, it)) ? Amplify(D, X.P[caster]) : 0;
            Lg(X, "아군 방어의 합 → 피해 " + x + (amp != 0 ? " +증폭 " + amp : ""), "sys");
            foreach (var u in QueueOf(D, X.P[1 - caster]))
            {
                if (amp != 0) { x += AmpHit(X, u, amp); amp = 0; }
                if (x <= 0) break;
                int need = HpLeft(u) + (u.t.ward != 0 && !u.t.wardUsed ? u.t.ward : 0) + (ShieldOn(u.t.shield) ? JsMath.ToInt32(Math.Ceiling(x / 2.0)) : 0);
                Hurt(X, u, x, "강철");
                if (u.t.alive) break;   // 버티면 거기서 멈춘다
                x -= need; Step(X, new Fx(), 240);
            }
        }

        // 1128–1133 rally { side, area, a }: 대상마다 공격 +(아군 유닛 수 × a)
        static void Rally(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            int n = LiveUnits(X.D, X.P[caster]).Count, x = n * (op.a != 0 ? op.a : 1);
            Lg(X, "아군 유닛 " + n + "기 → 공격 +" + x, "sys");
            if (x == 0) return;
            foreach (var u in PickTargets(X, caster, Or(op.side, "ally"), op.area ?? Area("all"), k)) AddStat(X, u, "a", x);
        }

        // 1135–1140 hp2a { side, area, div }: 대상마다 공격 +(자기 남은 체력 ÷ div, 올림)
        static void Hp2a(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            foreach (var u in PickTargets(X, caster, Or(op.side, "ally"), op.area ?? Area("all"), k))
            {
                int x = JsMath.ToInt32(Math.Ceiling(Math.Max(0, HpLeft(u)) / (double)(op.div != 0 ? op.div : 2)));
                if (x > 0) AddStat(X, u, "a", x);
            }
        }

        // 1142–1155 duel { a }: 아군 맨 앞 유닛 공격 +a. 그 유닛이 상대 유닛 중 공격이 가장 높은 1기를 먼저 치고(물리), 살아남으면 그 유닛이 되친다
        static void Duel(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            var D = X.D;
            var me = First(LiveUnits(D, X.P[caster])); var foe = First(PickTargets(X, caster, "foe", Area("maxA", 1), k));
            if (me == null) { Lg(X, "아군 유닛이 없어 결투가 열리지 않았다", "sys"); return; }
            if (op.a != 0) AddStat(X, me, "a", op.a);
            if (foe == null) return;
            Step(X, new Fx { act = me.uid, tgt = foe.uid }, 380);
            Lg(X, "결투: " + C(D, me).name + "(공 " + me.t.a + ") → " + C(D, foe).name + "(공 " + foe.t.a + ")", "spell");
            int x1 = Hit(me.t.a, foe.t.d);
            if (x1 > 0) Hurt(X, foe, x1, "결투"); else Fl(X, foe.uid, "막음", "miss");
            Step(X, new Fx { act = me.uid, tgt = foe.uid, hit = true }, 420);
            if (!foe.t.alive || foe.t.rest) return;
            int x2 = Hit(foe.t.a, me.t.d);
            if (x2 > 0) Hurt(X, me, x2, "결투"); else Fl(X, me.uid, "막음", "miss");
        }

        // 1161–1164 dsumA { step }: 아군 방어의 합 S를 아군 맨 앞(칸 순서)부터 S, S−step, … 공격에 더한다(0 이하가 되면 거기서 멈춤)
        static void DsumA(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            var Q = LiveUnits(X.D, X.P[caster]);
            int S = 0; foreach (var u in Q) S += Math.Max(0, u.t.d);
            int st = op.step != 0 ? op.step : 1;
            for (int i = 0; i < Q.Count; i++) { int v = S - i * st; if (v > 0) AddStat(X, Q[i], "a", v); }
        }

        // 1166–1171 rot { dir }: 순환 — dir 1: 공격 → 방어 → 체력 → 공격 / dir −1: 공격 → 체력 → 방어 → 공격
        static void Rot(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            foreach (var u in PickTargets(X, caster, Or(op.side, "foe"), op.area ?? Area("front", 1), k))
            {
                int a = u.t.a, d = u.t.d, h = HpLeft(u);
                SetStats(X, u, op.dir == -1 ? new StatNv { a = Math.Max(0, d), d = h, h = a } : new StatNv { a = h, d = a, h = d }, op.dir == -1 ? "역순환" : "순환");
            }
        }

        // 1173–1180 swapSt { x: "a", y: "h", gt }: 두 스탯 맞바꾸기(gt: x가 y보다 클 때만)
        static void SwapSt(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            string sx = OpXKey(op, 1175, "swapSt"), sy = op.y;
            foreach (var u in PickTargets(X, caster, Or(op.side, "foe"), op.area ?? Area("front", 1), k))
            {
                if (op.gt && !(StatNow(u, sx) > StatNow(u, sy))) continue;
                var nv = new StatNv(); nv[sx] = StatNow(u, sy); nv[sy] = StatNow(u, sx);
                // JS: if (nv.d != null) nv.d = nv.d — 아무 일도 하지 않는 줄
                if (nv.a != null) nv.a = Math.Max(0, nv.a.Value);
                SetStats(X, u, nv, Ko1(X.D, sx) + Ko1(X.D, sy) + " 교환");
            }
        }

        // 1183–1187 d0Swap { n }: 뼈 부수기 — 방어가 0 이하인 상대 유닛 가운데 공격이 가장 높은 n기의 방어와 남은 체력을 맞바꾼다(체력이 0이 되어 쓰러진다)
        static void D0Swap(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            var L = Head(PickTargets(X, caster, "foe", Area("maxA", 99), k).FindAll(u => u.t.d <= 0), op.n != 0 ? op.n : 1);
            if (L.Count == 0) { Lg(X, "방어가 0인 상대 유닛이 없어 효과가 없다", "sys"); return; }
            foreach (var u in L) SetStats(X, u, new StatNv { d = HpLeft(u), h = Math.Max(0, u.t.d) }, "방체 교환");
        }

        // 1190–1204 pin { st: ["a"], m: "L"|"U"|"D", v }: 이번 턴 표시를 건다 — v가 있으면 그 값으로 바꾼 뒤(카드 · 아이템 표시가 막으면 거기까지) 지금 값에 건다.
        //   카드 · 아이템 표시와 겹치면 두 경계를 함께 지킨다(카드의 고정은 그대로 고정). 체력의 고정은 버팀으로
        static void Pin(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            var D = X.D;
            foreach (var u in PickTargets(X, caster, Or(op.side, "ally"), op.area ?? Area("front", 1), k))
            {
                // [].concat(op.st || ["a"]) — 빈 글도 ["a"](StKey와 같이), 빈 목록은 참이라 그대로
                var sts = op.st == null || (!op.st.IsList && string.IsNullOrEmpty(op.st.Str)) ? new List<string> { "a" } : op.st.IsList ? new List<string>(op.st.Items) : new List<string> { op.st.Str };
                var f0 = u.t.floor;
                u.t.floor = f0 == null ? new Floor() : new Floor { a = f0.a, d = f0.d, h = f0.h };   // Object.assign({}, u.t.floor) — 얕은 복사
                foreach (var s in sts)
                {
                    string m = s == "h" && op.m == "L" ? "U" : op.m;
                    if (op.Has("v") && s != "h" && !(s == "d" && LockBlocks(X, u))) { SetSt(u.t, s, op.v); ApplyFloor(u); }
                    var nb = PinBound(m, St(u.t, s)); var ob = FloorAt(u.t.floor, s);
                    if (ob != null)
                    {
                        var lo = !ob.lo.IsNullish ? (!nb.lo.IsNullish ? JsNullable<int>.Of(Math.Max(ob.lo.Value, nb.lo.Value)) : ob.lo) : nb.lo;
                        var hi = !ob.hi.IsNullish ? (!nb.hi.IsNullish ? JsNullable<int>.Of(Math.Min(ob.hi.Value, nb.hi.Value)) : ob.hi) : nb.hi;
                        nb.lo = lo; nb.hi = hi;
                        nb.m = !lo.IsNullish && !hi.IsNullish && lo.Value == hi.Value ? "L" : hi.IsNullish ? "U" : lo.IsNullish ? "D" : m;
                    }
                    nb.tmp = true; SetFloorAt(u.t.floor, s, nb);
                }
                Fl(X, u.uid, D.T.PIN_KO[op.m] + " " + string.Concat(sts.Select(s => Ko1(D, s))) + (op.Has("v") ? " " + op.v : ""), op.side == "foe" ? "debuff" : "shield");
            }
        }

        // 1206–1212 selfHit { phys }: 역화 — 대상이 자기 공격만큼 자기에게 피해
        static void SelfHit(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            foreach (var u in PickTargets(X, caster, Or(op.side, "foe"), op.area ?? Area("maxA", 1), k))
            {
                int x = Math.Max(0, u.t.a), r = op.phys ? Hit(x, u.t.d) : x;
                Lg(X, C(X.D, u).name + "이(가) 제 공격 " + x + "에 맞는다", "spell");
                if (r > 0) Hurt(X, u, r, "역화"); else Fl(X, u.uid, "막음", "miss");
            }
        }

        // 1214–1221 xchg { st: "a", mine, area }: 아군 맨 앞 유닛(mine이 있으면 그 범위의 첫 유닛)과 상대 유닛 하나(area, 기본 맨 앞)의 스탯 맞바꾸기
        static void Xchg(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            var D = X.D;
            var me = op.mine != null ? First(PickTargets(X, caster, "ally", op.mine, k)) : First(LiveUnits(D, X.P[caster]));
            var foe = First(PickTargets(X, caster, "foe", op.area ?? Area("front", 1), k));
            string s = StKey(op, "a", 1215, "xchg");
            if (me == null || foe == null) { Lg(X, "맞바꿀 유닛이 없다", "sys"); return; }
            int vm = StatNow(me, s), vf = StatNow(foe, s);
            Lg(X, C(D, me).name + "의 " + D.T.STAT_KO[s] + " " + vm + " ↔ " + C(D, foe).name + "의 " + D.T.STAT_KO[s] + " " + vf, "spell");
            var a = new StatNv(); var b = new StatNv(); a[s] = vf; b[s] = vm;
            SetStats(X, me, a, "교환"); SetStats(X, foe, b, "교환");
        }

        // 1223–1226 matchA { area }: 무리의 분노 — 대상 아군의 공격이 아군 가운데 가장 높은 공격보다 낮으면 그 값이 된다
        static void MatchA(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            var L = LiveUnits(X.D, X.P[caster]);
            JsSort.Stable(L, (x, y) => y.t.a - x.t.a);
            var lead = First(L); if (lead == null) return;
            foreach (var u in PickTargets(X, caster, "ally", op.area ?? Area("back", 2), k)) if (u != lead && u.t.a < lead.t.a) AddStat(X, u, "a", lead.t.a - u.t.a);
        }

        // 1228–1235 move { from: "a", to: "h" }: from의 값(0 아래는 0)을 to에 더하고 from은 0
        static void Move(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            foreach (var u in PickTargets(X, caster, Or(op.side, "ally"), op.area ?? Area("front", 1), k))
            {
                int v = Math.Max(0, StatNow(u, op.@from)); if (v == 0) continue;
                var nv = new StatNv(); nv[op.@from] = 0; nv[op.to] = StatNow(u, op.to) + v;
                if (op.to == "h") { u.t.h += v; nv.h = null; }   // 체력으로 옮길 때는 받은 피해를 지우지 않고 체력만 늘린다(delete nv.h)
                SetStats(X, u, nv, Ko1(X.D, op.@from) + "→" + Ko1(X.D, op.to));
            }
        }

        // 1237–1243 drain { x, area }: 착취 — 상대 대상의 공격을 x 깎고(0까지만), 실제로 깎인 만큼 아군 맨 앞 유닛 공격 +
        static void Drain(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            var me = First(LiveUnits(X.D, X.P[caster]));
            int got = 0;
            foreach (var u in PickTargets(X, caster, "foe", op.area ?? Area("front", 1), k))
            {
                double cut = Math.Min(OpXNum(op, 1241, "drain"), Math.Max(0, u.t.a));
                if (cut > 0) got += -AddStat(X, u, "a", -JsV.Int(cut, "SPELL_OPS.drain cut"));
            }
            if (me != null && got > 0) { Step(X, new Fx(), 240); AddStat(X, me, "a", got); }
        }

        // 1245–1250 levelA { side, area }: 질서 — 대상들의 공격이 그 가운데 가장 낮은 공격과 같아진다
        static void LevelA(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            var T = PickTargets(X, caster, Or(op.side, "foe"), op.area ?? Area("all"), k); if (T.Count < 2) return;
            int lo = T.Min(u => u.t.a);
            Lg(X, "가장 낮은 공격 " + lo + "에 맞춘다", "spell");
            foreach (var u in T) if (u.t.a > lo) AddStat(X, u, "a", lo - u.t.a);
        }

        // 1252–1257 avg { side, area }: 공 · 방(0 아래는 0) · 남은 체력의 평균(내림)으로 셋 다
        static void Avg(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            foreach (var u in PickTargets(X, caster, Or(op.side, "foe"), op.area ?? Area("front", 1), k))
            {
                int v = JsMath.FloorInt((u.t.a + Math.Max(0, u.t.d) + Math.Max(0, HpLeft(u))) / 3.0);
                SetStats(X, u, new StatNv { a = v, d = v, h = v }, "평균");
            }
        }

        // 1259–1269 mimic { n, area }: 본뜨기 — 아군 맨 앞 n기의 공 · 방 · 체 가운데 상대 대상보다 낮은 것은 그 값이 된다
        static void Mimic(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            var D = X.D;
            var src = First(PickTargets(X, caster, "foe", op.area ?? Area("maxA", 1), k));
            var mine = Head(LiveUnits(D, X.P[caster]), op.n != 0 ? op.n : 1);
            if (mine.Count == 0 || src == null) { Lg(X, "본뜰 유닛이 없다", "sys"); return; }
            foreach (var me in mine)
            {
                var nv = new StatNv();
                foreach (var s in StatKeys) if (StatNow(src, s) > StatNow(me, s)) nv[s] = StatNow(src, s);
                Lg(X, C(D, me).name + "이(가) " + C(D, src).name + "을(를) 본뜬다", "spell");
                if (nv.Any) SetStats(X, me, nv, "본뜨기"); else Fl(X, me.uid, "그대로", "miss");
            }
        }

        // 1271–1273 fate: [운명] 이번 턴 아군 코인 — + 코인은 앞면, − 코인은 뒷면(이미 던져 정해진 코인은 그대로 — applyCoins가 읽는다)
        static void Fate(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            foreach (var u in LiveUnits(X.D, X.P[caster])) { u.t.fate = true; Fl(X, u.uid, "운명", "buff"); }
        }

        // 1276–1294 tithe { per, mul }: 피의 제물 — 아군 유닛마다 체력 −per(방어 · 보호막 무시). 깎인 체력 합 × mul만큼 상대 맨 앞 유닛부터 체력을 깎고,
        //   쓰러뜨리고 남은 몫은 다음 유닛에게. [증폭]은 처음 맞는 유닛에 한 번(ampHit)
        static void Tithe(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            var D = X.D; var p = X.P[caster]; int sum = 0;
            int per = op.per != 0 ? op.per : 1;
            foreach (var u in LiveUnits(D, p))
            {
                int cut = Math.Min(per, Math.Max(0, HpLeft(u))); if (cut == 0) continue;
                u.t.dmg += cut; sum += cut; Fl(X, u.uid, "제물 ♥−" + cut, "dmg");
                if (HpLeft(u) <= 0) { u.t.alive = false; LgDeath(X, u); }
            }
            int x = sum * (op.mul != 0 ? op.mul : 2), amp = sum != 0 && AmpKind(C(D, it)) ? Amplify(D, p) : 0;
            Lg(X, "[피의 제물] 아군이 체력 " + sum + "을 바쳤다 → 피해 " + x + (amp != 0 ? " +증폭 " + amp : ""), "spell");
            if (sum != 0) Step(X, new Fx(), 300);
            foreach (var u in QueueOf(D, X.P[1 - caster]))
            {
                if (amp != 0) { x += AmpHit(X, u, amp); amp = 0; }
                if (x <= 0) break;
                int need = HpLeft(u) + (u.t.ward != 0 && !u.t.wardUsed ? u.t.ward : 0) + (ShieldOn(u.t.shield) ? JsV.Int(Math.Ceiling(x / 2.0), "tithe shield half") : 0);
                Hurt(X, u, x, "제물");
                if (u.t.alive) break;
                x -= need; Step(X, new Fx(), 240);
            }
        }

        // 1296–1300 paidHit { area, mul, plus }: 피의 공명 — 대상에게 피해(이번 턴 낸 생명 × mul + plus)
        static void PaidHit(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            var D = X.D;
            int paid = X.paid != null ? X.paid[caster] : 0, x = paid * (op.mul != 0 ? op.mul : 1) + op.plus, amp = AmpKind(C(D, it)) ? Amplify(D, X.P[caster]) : 0;
            Lg(X, "이번 턴 바친 제물 " + paid + " → 피해 " + x + (amp != 0 ? " +증폭 " + amp : ""), "sys");
            if (x > 0 || amp > 0) foreach (var u in PickTargets(X, caster, "foe", op.area ?? Area("maxA", 1), k)) Hurt(X, u, SpellDmg(X, u, x, amp, false), "공명");
        }

        // 1302–1319 rebirth: 심연의 부름 — 내 소각장의 유닛 가운데 레벨이 이번 턴 낸 생명 이하인 것 중 레벨이 가장 높은 1장을 이 칸에 되살린다(남음)
        static void Rebirth(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            var D = X.D; var p = X.P[caster]; int cap = X.paid != null ? X.paid[caster] : 0;
            Func<string, CardDef> card = cid => { CardDef c; return D.CARDS.TryGetValue(cid, out c) ? c : null; };
            var pool = (p.burn ?? new List<string>()).FindAll(cid => card(cid) != null && card(cid).type == "unit" && !card(cid).tok && card(cid).lv <= cap);
            if (pool.Count == 0) { Lg(X, "소각장에 레벨 " + cap + " 이하 유닛이 없어 아무도 일어서지 않았다", "sys"); Fl(X, it.uid, "되살릴 유닛 없음", "miss"); return; }
            var id = pool[0]; foreach (var x in pool) if (card(x).lv > card(id).lv) id = x;
            int s = it.echo == true ? -1 : p.field.IndexOf(it);
            if (s < 0) s = p.field.IndexOf(null);
            if (s < 0) { Fizzle(X, p, id, it, 1, 1); return; }
            p.burn.RemoveAt(p.burn.LastIndexOf(id)); UFellDrop(p, id);
            DiedDrop(X, p.idx, id);
            var u = new CardInst { uid = TokUid(X), id = id, item = JsNullable<ItemInst>.Null, summoned = X.turn };
            ResetTurn(D, u, false, X.CRULES);
            if (it.echo != true && p.field[s] == it) X.tokFrom = it.uid;
            p.field[s] = u; SetTok(X, u.uid, id);
            Fl(X, u.uid, "심연의 부름", "buff");
            var cu = C(D, u);
            Lg(X, "[심연의 부름] " + cu.name + "(" + cu.a + "/" + cu.d + "/" + cu.h + ")이(가) 소각장에서 일어섰다 — " + p.name + "의 " + (s + 1) + "번 칸", "good");
            Step(X, new Fx { conjure = u.uid, pyre = p.idx }, 800);
        }

        // 1324–1339 negate { n }: [무효] — 상대 전장에서 아직 발동하지 않은 마법 중 맨 앞 n장이 발동하지 않고 부서진다(원래 주인의 소각장으로).
        //   칸은 이 마법이 끝난 뒤 sweep이 당긴다
        static void Negate(CombatCtx X, int caster, CardInst it, int k, OpDef op)
        {
            var D = X.D; var o = X.P[1 - caster];
            var L = (X.pend ?? new List<PendSpell>()).FindAll(q => q.p == o && q.it != it);
            JsSort.Stable(L, (a, b) => a.k - b.k);
            L = Head(L, op.n != 0 ? op.n : 1);
            if (L.Count == 0) { Lg(X, "상대 전장에 무효로 할 마법이 없다", "sys"); Fl(X, it.uid, "무효 — 대상 없음", "miss"); return; }
            foreach (var q in L)
            {
                X.pend.RemoveAt(X.pend.IndexOf(q));
                Step(X, new Fx { tgt = q.it.uid, shown = q.it.uid }, 620);   // 무효로 할 마법을 앞면으로 보이고 겨눔 표시
                Fl(X, q.it.uid, "무효", "debuff");
                Lg(X, C(D, it).name + ": 상대 " + q.k + "번 칸의 마법 " + C(D, q.it).name + "을(를) 무효로 했다 — 발동하지 않고 부서진다", "bad");
                int s = q.p.field.IndexOf(q.it); if (s >= 0) q.p.field[s] = null;
                var bp = OwnerOf(X, q.it, q.p); bp.burn.Add(q.it.id); BrokeCard(X, bp, q.it.id, "spell");
                Step(X, new Fx { shatter = new List<int> { q.it.uid }, shown = q.it.uid }, 560);
                X.negated = X.negated + 1;
                X.negBy = X.negBy ?? new OrderedMap<int, int>();
                int nb; X.negBy.TryGetValue(it.uid, out nb); X.negBy[it.uid] = nb + 1;   // v3.85 이 마법이 무효로 한 장수(negBuff가 본다)
            }
        }
    }
}
