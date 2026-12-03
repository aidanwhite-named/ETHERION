using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Etherion.Core.State;

namespace Etherion.Core.Combat
{
    // engine.js 1344–1663 (기준 커밋 b7deed93): v3.31 강화 특수능력(유니크, UNIQUE_ABIL — gift.u)
    //   uK · uHas · uSideOf · uLive · uTokName · uSpawn · [날개 그늘] · [강철 사슬] · [폭풍의 눈] · uOnCast · uFellDrop · uOnHit ·
    //   uPreSweep · uBury · uPostSweep · uBombs · uCombatStart · uCombatEnd · uUpkeepOf.
    //   이 절이 부르는 뒤 절 함수: abBleedOn · abOffer · abRob([강탈] 1737) · gbKegNew(2098 — Task 10이 앞당겨 Engine.Goblin.cs로) ·
    //   gbKegBurst(2103) · spOnKill · spOverload(2503) — 옮기지 않은 것은 Engine.Stubs.cs의 자리가 일할 것이 있으면 던진다.
    public static partial class Engine
    {
        // ---------- X.died(쓰러져 소각장으로 간 카드)을 고치는 도우미(JS 함수가 아님) ----------

        // X.died = X.died || {}; (X.died[i] = X.died[i] || []).push(id) — 1548 · 1553
        static void DiedAdd(CombatCtx X, int i, string id)
        {
            X.died = X.died ?? new OrderedMap<int, List<string>>();
            List<string> dl; if (!X.died.TryGetValue(i, out dl) || dl == null) { dl = new List<string>(); X.died[i] = dl; }
            dl.Add(id);
        }

        // if (X.died && X.died[i]) { const d = X.died[i].lastIndexOf(id); if (d >= 0) X.died[i].splice(d, 1); } — 1453 · 1564
        static void DiedDrop(CombatCtx X, int i, string id)
        {
            List<string> dl;
            if (X.died == null || !X.died.TryGetValue(i, out dl) || dl == null) return;
            int d = dl.LastIndexOf(id); if (d >= 0) dl.RemoveAt(d);
        }

        // ---------- 1344–1663 ----------

        // 1350 uK(u): u.t.keep = u.t.keep || {}
        public static Keep UK(CardInst u) { return u.t.keep ?? (u.t.keep = new Keep()); }

        // 1351 uHas(u, key)
        public static bool UHas(CombatCtx X, CardInst u, string key)
        {
            return u != null && IsUnit(X.D, u) && u.t != null && u.t.alive && AbilOf(X.D, u).u == key;
        }

        // 1352 uSideOf(X, u)
        public static Player USideOf(CombatCtx X, CardInst u)
        {
            foreach (var p in X.P) if (p.field.Contains(u)) return p;
            return null;
        }

        // 1353 uLive(p, key)
        public static List<CardInst> ULive(CombatCtx X, Player p, string key)
        {
            var o = new List<CardInst>();
            foreach (var u in LiveUnits(X.D, p)) if (AbilOf(X.D, u).u == key) o.Add(u);
            return o;
        }

        // 1354 uTokName(id)
        public static string UTokName(GameData D, string id)
        {
            CardDef c;
            return D.CARDS.TryGetValue(id, out c) && c != null ? c.name : id;
        }

        // 1356–1366 uSpawn(X, p, id, after, keep, why, src): 소환물(또는 되살린 카드)을 p의 빈 칸에 — after가 있으면 그 유닛 바로 다음 칸.
        //   빈 칸이 없으면 부서짐(null). src "burn": 소각장에서 꺼낸 카드(연출만 소각장에서 — fx.pyre)
        public static CardInst USpawn(CombatCtx X, Player p, string id, CardInst after, Keep keep, string why, string src = null)
        {
            int at = LandSlot(p, after);
            if (at < 0) { Fizzle(X, p, id, after, 1, 1); return null; }
            var u = new CardInst { uid = TokUid(X), id = id, item = JsNullable<ItemInst>.Null, summoned = X.turn };
            ResetTurn(X.D, u, false, X.CRULES); u.t.keep = keep ?? new Keep();
            LandAt(p, at, u); SetTok(X, u.uid, id);
            Fl(X, u.uid, !string.IsNullOrEmpty(why) ? why : "소환", "buff");
            var c = C(X.D, u);
            Lg(X, (!string.IsNullOrEmpty(why) ? "[" + why + "] " : "") + c.name + "(" + c.a + "/" + c.d + "/" + c.h + ") — " + p.name + "의 " + (at + 1) + "번 칸", "good");
            Step(X, src == "burn" ? new Fx { conjure = u.uid, pyre = p.idx } : new Fx { conjure = u.uid }, src == "burn" ? 800 : 650);
            return u;
        }

        // 1370 WING_MAX
        public const int WING_MAX = 2;

        // 1371–1383 uWingBlock(X, D, tg, tag): [날개 그늘] — 이 유닛 뒤의 내 유닛을 겨눈 상대의 [사격] · [투척]을 막는다(턴에 두 번까지). 막았으면 true
        public static bool UWingBlock(CombatCtx X, Player D, CardInst tg, string tag)
        {
            if (tg == null || !tg.t.alive) return false;
            var L = LiveUnits(X.D, D); int at = L.IndexOf(tg);
            CardInst w = null;
            for (int i = 0; i < L.Count; i++) if (i < at && AbilOf(X.D, L[i]).u == "wings") { w = L[i]; break; }
            if (w == null) return false;
            var k = UK(w);
            if (k.wingT != X.turn) { k.wingT = X.turn; k.wingN = 0; }
            if (k.wingN >= WING_MAX) return false;
            k.wingN++;
            Fl(X, tg.uid, "날개 그늘", "shield block");
            Lg(X, "[날개 그늘] " + C(X.D, w).name + "이(가) " + C(X.D, tg).name + "을(를) 겨눈 [" + tag + "]을(를) 막았다 (이번 턴 " + k.wingN + "/" + WING_MAX + ")", "good");
            return true;
        }

        // 1387 LINK_NODEF: [강철 사슬] 몫을 사슬 유닛의 방어로 줄이지 않는(방어를 무시하는) 피해
        static readonly HashSet<string> LINK_NODEF = new HashSet<string>(StringComparer.Ordinal) { "사격", "가시", "축전", "불씨", "화상", "화약", "되받기", "뿌리 흡수", "경계의 화살" };

        // 1388–1391 linkSoloOp(op): 한 대상만 치는 효과인가([강철 사슬] 나눔)
        public static bool LinkSoloOp(OpDef op)
        {
            var a = op.area;
            return a != null ? ((a.Has("n") && a.n == 1) || a.t == "behind") : (op.op == "duel" || op.op == "confuse" || op.op == "a1Hellfire");
        }

        // 1392–1411 uLinkSplit(X, u, x, tag, nd): [강철 사슬] — 바로 앞의 내 유닛이 받는 단일 피해의 절반(올림)을 사슬 유닛이 나눠 받는다.
        //   짝에게 준 몫을 뺀 피해를 돌려준다
        public static int ULinkSplit(CombatCtx X, CardInst u, int x, string tag, bool nd)
        {
            if (x < 2) return x;
            if (X.casting != 0 && !X.linkSolo) return x;
            var p = USideOf(X, u); if (p == null) return x;
            var L = LiveUnits(X.D, p); int at = L.IndexOf(u);
            CardInst chain = null, mate = null;
            if (at >= 0 && UHas(X, at + 1 < L.Count ? L[at + 1] : null, "link")) { chain = L[at + 1]; mate = u; }
            if (chain == null || mate == null) return x;
            int cs = JsMath.ToInt32(Math.Ceiling(x / 2.0)), ms = x - cs; var other = chain;
            bool raw = X.casting != 0 ? !(tag == "물리" || tag == "환각") : (nd || (tag != null && LINK_NODEF.Contains(tag)));   // ko-key: 피해 출처 이름(tag) · LINK_NODEF — 한국어 식별자(정답 판 기록의 출처 이름과 같음)
            int give = raw ? cs : Hit(cs, chain.t.d);
            if (give > 0)
            {
                other.t.dmg += give;
                Fl(X, other.uid, "사슬 −" + give, "dmg");
                if (HpLeft(other) <= 0) { other.t.alive = false; LgDeath(X, other); }
            }
            else Fl(X, other.uid, "사슬 막음", "shield block");
            Lg(X, "[강철 사슬] 피해 " + x + "를 " + C(X.D, chain).name + " " + cs + " · " + C(X.D, mate).name + " " + ms + "로 나눔", "sys");
            if (give < cs) Lg(X, "[강철 사슬] " + C(X.D, chain).name + "의 방어가 " + (cs - give) + "를 막았다", "good");
            return x - cs;
        }

        // 1414–1420 uEyeTry(X, u): [폭풍의 눈] — 이번 턴 코인이 앞면이면 처음 하나만 빗나간다
        public static bool UEyeTry(CombatCtx X, CardInst u)
        {
            if (!UHas(X, u, "eye")) return false;
            var k = UK(u);
            if (k.eyeT != X.turn || k.eyeH != true) return false;
            k.eyeH = false;
            return true;
        }

        // 1422–1434 uEyeFilter(X, P, L): 상대 마법(castSpell 안, X.eyeCast)이 겨눈 내 유닛 — [마력 흡수]는 맞지 않고, [폭풍의 눈] 유닛은 위 코인
        public static List<CardInst> UEyeFilter(CombatCtx X, Player P, List<CardInst> L)
        {
            if (X.eyeCast == null || L.Count == 0) return L;
            var M = new List<CardInst>();
            foreach (var u in L)
            {
                if (!UHas(X, u, "absorb")) { M.Add(u); continue; }
                string ak = "a" + u.uid.ToString(CultureInfo.InvariantCulture);
                JsNumBool av;
                if (!(X.eyeCast.TryGetValue(ak, out av) && av.Truthy)) { X.eyeCast[ak] = JsNumBool.FromNumber(1); Fl(X, u.uid, "흡수", "miss"); }
            }
            var o = new List<CardInst>();
            foreach (var u in M)
            {
                if (!UHas(X, u, "eye")) { o.Add(u); continue; }
                string ek = u.uid.ToString(CultureInfo.InvariantCulture);
                if (!X.eyeCast.ContainsKey(ek))
                {
                    X.eyeCast[ek] = JsNumBool.FromBool(UEyeTry(X, u));
                    if (X.eyeCast[ek].Truthy) { Fl(X, u.uid, "빗나감", "miss"); Lg(X, "[폭풍의 눈] 마법이 " + C(X.D, u).name + "을(를) 빗나갔다", "good"); }
                }
                if (!X.eyeCast[ek].Truthy) o.Add(u);
            }
            return o;
        }

        // 1436–1440 uEyeDodge(X, P, u): 상대의 사격 · 투척이 겨눈 유닛 — [폭풍의 눈] 유닛이면 위 코인
        public static bool UEyeDodge(CombatCtx X, Player P, CardInst u)
        {
            if (!UEyeTry(X, u)) return false;
            Fl(X, u.uid, "빗나감", "miss"); Lg(X, "[폭풍의 눈] " + C(X.D, u).name + "을(를) 겨눈 화살이 바람에 빗나갔다", "good");
            return true;
        }

        // 1442–1458 uOnCast(X, caster, it): 마법이 발동할 때 — [과부하] · 내 [축전] 충전 +1 · 상대 [마력 흡수] 마력 +1 · [돌아오는 물결]
        public static void UOnCast(CombatCtx X, int caster, CardInst it)
        {
            SpOverload(X, caster);
            foreach (var u in ULive(X, X.P[caster], "charge"))
            {
                var k = UK(u); k.charge = Math.Min(2, (k.charge ?? 0) + 1);
                Fl(X, u.uid, "플라즈마 " + k.charge, "buff plasma" + (it != null ? " from-" + it.uid : ""));
            }
            foreach (var u in ULive(X, X.P[1 - caster], "absorb")) { var k = UK(u); k.mana = Math.Min(4, (k.mana ?? 0) + 1); Fl(X, u.uid, "마력 " + k.mana, "buff"); }
            // [돌아오는 물결]: 턴에 한 번, 소각장에서 가장 최근에 쓰러진 내 유닛 1장을 핸드로(전투 뒤 game.js runCombat이 p.back을 핸드에 넣는다)
            foreach (var u in ULive(X, X.P[caster], "tide"))
            {
                var p = X.P[caster]; var k = UK(u); if (k.tideT == X.turn) continue;
                var f = p.fell ?? new List<string>();
                int j = -1;
                for (int i = f.Count - 1; i >= 0; i--) if (p.burn.LastIndexOf(f[i]) >= 0) { j = i; break; }
                if (j < 0) break;
                var id = f[j]; f.RemoveAt(j); p.burn.RemoveAt(p.burn.LastIndexOf(id)); k.tideT = X.turn;
                DiedDrop(X, p.idx, id);
                (p.back = p.back ?? new List<string>()).Add(id);
                Fl(X, u.uid, "돌아오는 물결", "heal");
                Lg(X, "[돌아오는 물결] " + X.D.CARDS[id].name + " 카드가 소각장에서 " + p.name + "의 핸드로 돌아갔다", "good");
            }
        }

        // 1460 uFellDrop(p, id): 쓰러진 유닛 기록(p.fell)에서 하나를 뺀다 — 소각장에서 꺼낼 때
        public static void UFellDrop(Player p, string id)
        {
            int j = p.fell != null ? p.fell.LastIndexOf(id) : -1;
            if (j >= 0) p.fell.RemoveAt(j);
        }

        // 1462–1470 uOnHit(X, src, tgt, got, ctr): 맞붙어 피해를 준 뒤(공격 · 반격) — 불씨 · 출혈 · 낙인, 쓰러뜨렸으면 누가 쓰러뜨렸는지
        public static void UOnHit(CombatCtx X, CardInst src, CardInst tgt, int got, bool ctr)
        {
            if (src == null || tgt == null) return;
            if (got > 0 && tgt.t.alive && !C(X.D, tgt).tok)
            {
                if (UHas(X, src, "ember") && UK(tgt).ember.IsNullish && UK(src).emberT != X.turn)
                {
                    UK(src).emberT = X.turn; UK(tgt).ember = X.turn;   // v3.92 한 턴에 한 번만
                    Fl(X, tgt.uid, "불씨", "debuff"); Lg(X, "[불씨 전염] " + C(X.D, tgt).name + "에 불씨가 붙었다 — 다음 전투부터 매 턴 피해 2", "sys");
                }
                AbBleedOn(X, src, tgt);
                if (UHas(X, src, "brand") && UK(tgt).brand != true)
                {
                    UK(tgt).brand = true;
                    Fl(X, tgt.uid, "낙인 · 유지비 +1", "debuff"); Lg(X, "[계약의 낙인] " + C(X.D, tgt).name + "의 유지비가 판이 끝날 때까지 1 늘었다", "sys");
                }
            }
            if (!tgt.t.alive && src.t.alive) { tgt.t.killer = src.uid; tgt.t.killCtr = ctr; }
        }

        // 1472–1534 uPreSweep(X): 쓰러진 유닛을 치우기 전에 — 세이렌의 노래 · 제물 · 강탈 · 심판/포식 · 전리품 · 영혼 강탈 · 늑대 · 시한 화약 · 새벽 · 뿌리 · 고철
        public static void UPreSweep(CombatCtx X)
        {
            var D = X.D;
            X.uAfter = X.uAfter ?? new List<UAfter>();
            foreach (var p in X.P)
            {
                var F = p.field;   // for…of: 처음 배열을 끝까지 돈다(세이렌의 노래가 p.field를 새 배열로 바꿔도)
                for (int s = 0; s < F.Count; s++)
                {
                    var v = F[s];
                    if (!IsUnit(D, v) || v.t.alive || v.t.uDone == true) continue;
                    v.t.uDone = true;
                    if (v.phantom == true) continue;   // v3.65 거울 환영은 어느 쪽 카드도 아니다
                    Player o = null; foreach (var q in X.P) if (q != p) { o = q; break; }
                    CardInst killer = null;
                    if (v.t.killer.HasValue)
                    {
                        foreach (var x in o.field) if (x != null && x.uid == v.t.killer.Value) { killer = x; break; }
                        CardInst bs;
                        if (killer == null && v.t.bledOut == true && X.bleedSrc != null && X.bleedSrc.TryGetValue(v.t.killer.Value, out bs)) killer = bs;
                    }
                    // [세이렌의 노래]: 판에 한 번, 쓰러지지 않고 넘어온다
                    if (killer != null && UHas(X, killer, "siren") && (UK(killer).sang ?? 0) < 1 && o.field.Contains(null) && !C(D, v).tok && !NwFirm(D, v))
                    {
                        UK(killer).sang = (UK(killer).sang ?? 0) + 1;
                        v.t.alive = true; v.t.dmg = v.t.h - 1; v.t.killer = JsNullable<int>.Null; v.t.uDone = false; v.tokTemp = false;
                        if (v.from.IsNullish) v.from = p.idx;
                        p.field[p.field.IndexOf(v)] = null;
                        var xs = o.field.Where(c => c != null).ToList(); xs.Add(v);
                        while (xs.Count < D.RULES.slots) xs.Add(null);
                        o.field = xs;
                        PackField(D, p);
                        Fl(X, v.uid, "세이렌의 노래", "debuff");
                        Lg(X, "[세이렌의 노래] " + C(D, v).name + "이(가) 쓰러지지 않고 " + o.name + "의 편으로 넘어왔다 (체력 1, 판이 끝날 때까지)", "good");
                        Step(X, new Fx(), 600);
                        continue;
                    }
                    AbOffer(X, o, v);   // [제물]
                    // v3.65 [강탈] → 다음 턴 에테르. 연쇄 · 꿰뚫기로 쓰러뜨린 것은 세지 않는다
                    if (killer != null && AbilOf(D, killer).rob && string.IsNullOrEmpty(v.t.killVia)) AbRob(X, o, killer, v);
                    SpOnKill(X, o, killer, v);   // v3.81 [심판] · [포식]
                    if (killer != null && killer.t.alive)
                    {
                        bool vItem = v.item.HasValue && v.item.Value != null;
                        // [전리품]
                        if (UHas(X, killer, "loot") && !vItem && !C(D, v).tok)
                        {
                            var k = UK(killer); k.grow = k.grow ?? new OrderedMap<string, int>();
                            int ga; k.grow.TryGetValue("a", out ga);
                            if (ga < 3)
                            {
                                k.grow["a"] = ga + 1; killer.t.a += 1;
                                Fl(X, killer.uid, "전리품 ⚔+1", "buff"); Lg(X, "[전리품] " + C(D, killer).name + "의 공격이 판이 끝날 때까지 +1 (지금 +" + k.grow["a"] + ")", "good");
                            }
                        }
                        if (UHas(X, killer, "loot") && vItem)
                        {
                            var it = v.item.Value; v.item = JsNullable<ItemInst>.Null;
                            if (!it.from.HasValue) it.from = OwnerOf(X, v, p).idx;
                            var old = killer.item.HasValue ? killer.item.Value : null;
                            if (old == null || D.CARDS[it.id].lv > D.CARDS[old.id].lv)
                            {
                                if (old != null)
                                {
                                    Player op = null;
                                    if (old.from.HasValue) { foreach (var q in X.P) if (q.idx == old.from.Value) { op = q; break; } if (op == null) op = o; }
                                    else op = OwnerOf(X, killer, o);
                                    op.burn.Add(old.id); BrokeCard(X, op, old.id, "item");
                                }
                                var b0 = BaseStats(D, killer, true, X.CRULES); killer.item = it; var b1 = BaseStats(D, killer, true, X.CRULES);
                                foreach (var sk in StatKeys) if (St(b1, sk) != St(b0, sk)) { SetSt(killer.t, sk, St(killer.t, sk) + St(b1, sk) - St(b0, sk)); SetSt(killer.t.rb, sk, St(b1, sk)); }
                                killer.t.floor = FloorOf(D, killer); ApplyFloor(killer);
                                Fl(X, killer.uid, "전리품 · " + D.CARDS[it.id].name, "buff");
                                Lg(X, "[전리품] " + C(D, killer).name + "이(가) " + C(D, v).name + "의 「" + D.CARDS[it.id].name + "」을(를) 빼앗아 장착했다", "good");
                            }
                            else
                            {
                                Player ip = null; foreach (var q in X.P) if (it.from.HasValue && q.idx == it.from.Value) { ip = q; break; } if (ip == null) ip = p;
                                ip.burn.Add(it.id); BrokeCard(X, ip, it.id, "item");
                                Lg(X, "[전리품] " + C(D, killer).name + "은(는) 「" + D.CARDS[it.id].name + "」보다 지금 아이템이 높아 그대로 둔다", "sys");
                            }
                        }
                        // [영혼 강탈]: 반격으로 쓰러뜨린 카드만, 턴에 한 번
                        if (UHas(X, killer, "soul") && v.t.killCtr == true && !C(D, v).tok && UK(killer).soulT != X.turn)
                        {
                            UK(killer).soulT = X.turn; v.t.soul = OwnerOf(X, killer, o).idx;
                            Fl(X, v.uid, "영혼 강탈", "debuff");
                        }
                        // [늑대 무리]: 쓰러뜨릴 때마다
                        if (UHas(X, killer, "wolves")) X.uAfter.Add(new UAfter { p = o, id = "TK-U-WOLF", after = killer, keep = new Keep { expire = X.turn + 1 }, why = "먼지 짐승 무리" });
                    }
                    // [시한 화약] · [다시 자라는 뿌리]: 자기가 쓰러질 때
                    var ab = AbilOf(D, v).u;
                    if (ab == "timebomb") { v.t.bombAt = true; X.uAfter.Add(new UAfter { p = p, kegs = true, why = "시한 화약" }); }   // 제 자리(sweep) + 아군 빈 칸마다(uPostSweep) 화약통
                    if (ab == "dawn") X.uAfter.Add(new UAfter { p = OwnerOf(X, v, p), dawn = v.id, why = "새벽의 부활" });   // 치운 뒤 소각장에서 가장 높은 레벨 유닛을 되살림(uPostSweep)
                    if (ab == "root" && UK(v).rooted != true && !v.t.soul.HasValue)
                    {
                        v.t.rootNow = true;   // 카드는 뿌리에 남는다(소각장 아님), 뿌리가 부서지면 그때 소각장
                        X.uAfter.Add(new UAfter { p = p, id = "TK-U-ROOT", keep = new Keep { born = X.turn, rev = v.id }, why = "다시 자라는 뿌리" });
                    }
                    // [고철 골렘]: 내 유닛(소환물 빼고)이 쓰러질 때마다
                    if (!C(D, v).tok) foreach (var sc in ULive(X, p, "scrap")) { var k = UK(sc); k.scrap = (k.scrap ?? 0) + 1; Fl(X, sc.uid, "고철 " + k.scrap, "buff"); }
                }
            }
        }

        // 1536–1554 uBury(X, v, p, bp): 쓰러진 카드를 보낸다 — 영혼 강탈 → 빼앗은 쪽 핸드, 뿌리 → 남김, 제물 → 바친 쪽 소각장, 그 밖 → 주인 소각장
        public static void UBury(CombatCtx X, CardInst v, Player p, Player bp)
        {
            if (v.t.soul.HasValue)
            {
                Player q = null; foreach (var z in X.P) if (z.idx == v.t.soul.Value) { q = z; break; } if (q == null) q = bp;
                (q.gain = q.gain ?? new List<string>()).Add(v.id);
                Lg(X, "[영혼 강탈] " + C(X.D, v).name + " 카드가 " + q.name + "의 핸드로 갔다", "good");
                BrokeCard(X, bp, v.id, "unit");
                return;
            }
            if (v.t.rootNow == true) return;   // [다시 자라는 뿌리]: 카드는 뿌리에 남는다
            if (v.t.sacTo.HasValue)   // [제물]이 된 상대 유닛은 제물을 바친 쪽의 소각장으로
            {
                Player q = null; foreach (var z in X.P) if (z.idx == v.t.sacTo.Value) { q = z; break; } if (q == null) q = bp;
                q.burn.Add(v.id); BrokeCard(X, bp, v.id, "unit");
                DiedAdd(X, q.idx, v.id);
                Lg(X, "[제물] " + C(X.D, v).name + " 카드가 " + q.name + "의 소각장으로 갔다", "sys");
                return;
            }
            bp.burn.Add(v.id); (bp.fell = bp.fell ?? new List<string>()).Add(v.id); BrokeCard(X, bp, v.id, "unit");
            DiedAdd(X, bp.idx, v.id);
        }

        // 1556–1580 uPostSweep(X): 치운 뒤 — 모아 둔 소환(늑대 · 화약통 · 뿌리 · 새벽의 부활). 모아 둔 것이 있었으면 true
        public static bool UPostSweep(CombatCtx X)
        {
            var D = X.D;
            var L = X.uAfter ?? new List<UAfter>(); X.uAfter = new List<UAfter>();
            foreach (var q in L)
            {
                if (!string.IsNullOrEmpty(q.dawn))
                {   // [새벽의 부활]: 쓰러져 소각장에 간 내 유닛(p.fell) 가운데 레벨이 가장 높은 것(같으면 나중에 쓰러진 것), 사제 자신은 빼고
                    var p = q.p;
                    var ids = (p.fell ?? new List<string>()).Where(x => x != q.dawn && D.CARDS.ContainsKey(x) && p.burn.Contains(x)).ToList();
                    if (ids.Count == 0) continue;
                    var id = ids[0];
                    for (int i = 1; i < ids.Count; i++) if (D.CARDS[ids[i]].lv >= D.CARDS[id].lv) id = ids[i];   // reduce — 같으면 뒤의 것
                    p.burn.RemoveAt(p.burn.LastIndexOf(id)); UFellDrop(p, id);
                    DiedDrop(X, p.idx, id);
                    USpawn(X, p, id, null, new Keep(), q.why, "burn");
                    continue;
                }
                var after = q.after != null && q.p.field.Contains(q.after) && q.after.t.alive ? q.after : null;
                if (q.kegs == true)
                {   // [시한 화약]: 쓰러진 자리의 화약통(sweep이 놓음)에 더해 아군 빈 칸마다
                    var K = q.p.field.Where(x => x != null && x.id == "TK-U-BOMB" && x.summoned == X.turn && x.t.keep.tb == true).ToList();
                    for (int s = 0; s < q.p.field.Count; s++) if (q.p.field[s] == null) { q.p.field[s] = GbKegNew(X); K.Add(q.p.field[s]); }
                    foreach (var u in K) Fl(X, u.uid, "화약통", "buff");
                    Lg(X, "[시한 화약] 불붙은 화약통 " + K.Count + "개 — 다음 턴 첫 공격 전에 터져 같은 칸 번호의 상대 유닛에게 [화상 3]", "good");
                    if (K.Count > 0) Step(X, new Fx { conjure = K[0].uid }, 650);
                    continue;
                }
                USpawn(X, q.p, q.id, after, q.keep, q.why);
            }
            return L.Count > 0;
        }

        // 1582–1596 uBombs(X, sweep): 불붙은 화약통 — 놓인 다음 턴, 전투 시작 때 발동하는 마법이 모두 발동한 뒤 · 첫 공격 전에 터진다
        public static bool UBombs(CombatCtx X, Action sweep)
        {
            bool any = false;
            foreach (var p in X.P)
            {
                foreach (var u in p.field.ToList())
                {
                    if (!IsUnit(X.D, u) || !u.t.alive || u.id != "TK-U-BOMB") continue;
                    var k = UK(u);
                    if (k.fuse == null || k.fuse >= X.turn) continue;
                    Step(X, new Fx { act = u.uid }, 400);
                    GbKegBurst(X, p, u); any = true;   // 화약통 깔기로 놓인 것: 같은 칸 번호의 상대에게 화상
                }
            }
            if (any) sweep();
            return any;
        }

        // 1598–1640 uCombatStart(X, sweep): 전투가 시작될 때 — 뿌리 되살림 · [축전] · 불씨
        public static void UCombatStart(CombatCtx X, Action sweep)
        {
            var D = X.D;
            bool any = false;
            foreach (var p in X.P)
            {
                Player o = null; foreach (var q in X.P) if (q != p) { o = q; break; }
                foreach (var u in p.field.ToList())
                {
                    if (!IsUnit(D, u) || !u.t.alive) continue;
                    var k = UK(u);
                    // 뿌리: 다음 턴에 되살아남
                    if (u.id == "TK-U-ROOT" && k.born.HasValue && k.born.Value < X.turn && !string.IsNullOrEmpty(k.rev) && D.CARDS.ContainsKey(k.rev))
                    {
                        int s = p.field.IndexOf(u);
                        var nu = new CardInst { uid = TokUid(X), id = k.rev, item = JsNullable<ItemInst>.Null, summoned = X.turn };
                        ResetTurn(D, nu, false, X.CRULES); nu.t.keep = new Keep { rooted = true };
                        p.field[s] = nu; SetTok(X, nu.uid, k.rev);
                        Fl(X, nu.uid, "다시 자람", "heal");
                        Lg(X, "[다시 자라는 뿌리] " + C(D, nu).name + "이(가) 뿌리에서 되살아났다", "good");
                        Step(X, new Fx { conjure = nu.uid }, 650);
                    }
                    // [축전]: 플라즈마 2
                    if (AbilOf(D, u).u == "charge" && (k.charge ?? 0) >= 2)
                    {
                        k.charge = 0;
                        var tg = LiveUnits(D, o);
                        Step(X, new Fx { act = u.uid }, 380);
                        Lg(X, "[축전] " + C(D, u).name + "이(가) 모은 플라즈마를 풀었다 → 상대 유닛 모두 피해 2", "spell");
                        foreach (var x in tg) Hurt(X, x, 2, "축전");
                        Step(X, new Fx { act = u.uid, hit = true }, 520); any = true;
                    }
                }
                // 불씨: 붙은 다음 턴에 탐
                foreach (var u in p.field.ToList())
                {
                    if (!IsUnit(D, u) || !u.t.alive) continue;
                    var k = UK(u);
                    if (k.ember.HasValue && k.ember.Value < X.turn)
                    {
                        Lg(X, "[불씨 전염] " + C(D, u).name + "의 불씨가 탄다 — 피해 2", "bad");
                        Hurt(X, u, 2, "불씨"); any = true;
                        if (!u.t.alive)
                        {
                            CardInst nx = null;
                            foreach (var x in QueueOf(D, p)) if (x != u && !C(D, x).tok && UK(x).ember.IsNullish) { nx = x; break; }
                            if (nx != null) { UK(nx).ember = X.turn; Fl(X, nx.uid, "불씨 옮겨붙음", "debuff"); Lg(X, "[불씨 전염] 불씨가 " + C(D, nx).name + "에 옮겨 붙었다", "sys"); }
                        }
                    }
                }
            }
            if (any) sweep();
        }

        // 1642–1660 uCombatEnd(X, sweep): 전투가 끝날 때 — 잿빛 늑대 흩어짐 · [고철 골렘] · [씨앗]
        public static void UCombatEnd(CombatCtx X, Action sweep)
        {
            var D = X.D;
            bool any = false;
            foreach (var p in X.P)
            {
                // 잿빛 늑대: 부른 다음 턴 전투가 끝나면 흩어짐
                foreach (var u in p.field)
                    if (IsUnit(D, u) && u.t.alive && u.id == "TK-U-WOLF" && (UK(u).expire ?? 0) <= X.turn) { u.t.alive = false; Lg(X, "잿빛 먼지 짐승이 흙먼지로 흩어졌다", "sys"); any = true; }
                // [고철 골렘]
                foreach (var s in ULive(X, p, "scrap"))
                {
                    var k = UK(s);
                    while ((k.scrap ?? 0) >= 3) { k.scrap -= 3; if (USpawn(X, p, "TK-U-SCRAP", s, new Keep(), "고철 골렘") == null) break; }
                }
                // [씨앗]: 자라기 → 심기
                foreach (var s in ULive(X, p, "seed"))
                {
                    foreach (var u in p.field.ToList())
                        if (IsUnit(D, u) && u.t.alive && u.id == "TK-U-SAPLING" && UK(u).seed == s.uid && UK(u).born < X.turn)
                        {
                            int i = p.field.IndexOf(u); var nu = new CardInst { uid = TokUid(X), id = "TK-U-TREE", item = JsNullable<ItemInst>.Null, summoned = X.turn };
                            ResetTurn(D, nu, false, X.CRULES); p.field[i] = nu; SetTok(X, nu.uid, nu.id);
                            Fl(X, nu.uid, "자람", "buff"); Lg(X, "[씨앗] 묘목이 어린 고목으로 자랐다", "good"); Step(X, new Fx { conjure = nu.uid }, 600);
                        }
                    USpawn(X, p, "TK-U-SAPLING", s, new Keep { seed = s.uid, born = X.turn }, "씨앗");
                }
            }
            if (any) sweep();
        }

        // 1662 uUpkeepOf(it): game.js가 쓰는 것 — 낙인으로 늘어난 유지비
        public static int UUpkeepOf(GameData D, CardInst it)
        {
            return C(D, it).up + (it.t != null && it.t.keep != null && it.t.keep.brand == true ? 1 : 0);
        }
    }
}
