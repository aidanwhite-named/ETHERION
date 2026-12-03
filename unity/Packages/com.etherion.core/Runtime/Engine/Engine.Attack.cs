using System;
using System.Collections.Generic;
using System.Linq;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Etherion.Core.State;

namespace Etherion.Core.Combat
{
    // engine.js 566–726 (기준 커밋 b7deed93): snipeOne([사격]) · attackOne(직접 공격 · 맞붙음 · 반격)
    public static partial class Engine
    {
        // 566–582 snipeOne(X, u): 자기 차례에, 맞붙기 바로 전에 상대 유닛 하나에게 방어 무시 피해(칸마다 한 발)
        public static void SnipeOne(CombatCtx X, CardInst u)
        {
            var A = X.P[X.ai]; var D = X.P[1 - X.ai];
            int sn = AbilOf(X.D, u).snipe; if (sn == 0 || u.t.rest || !u.t.alive) return;
            var ps = AbilPieces(X.D, u, "snipe", sn);
            for (int i = 0; i < ps.Count; i++)
            {
                int n = ps[i];
                var foes = LiveUnits(X.D, D); if (foes.Count == 0 || !u.t.alive) continue;
                var tg = SnipeTarget(X.D, D, foes);
                Fl(X, tg.uid, "◎ " + C(X.D, tg).name, "aim");
                Step(X, new Fx { act = u.uid, tgt = tg.uid, sn = 1 }, i != 0 ? 300 : 380);
                Lg(X, C(X.D, u).name + "의 [사격 " + n + "] → " + C(X.D, tg).name);
                if (!UWingBlock(X, D, tg, "사격") && !UEyeDodge(X, D, tg)) { Hurt(X, tg, n, "사격", src: HitSrc.NoDef); SpMark(X, u, tg); }
                if (!tg.t.alive) tg.t.killer = u.uid;
                Step(X, new Fx { act = u.uid, tgt = tg.uid, hit = true, sn = 1 }, i < ps.Count - 1 ? PIECE_MS : 520);
            }
        }

        static Fx HitFx(CardInst Au, CardInst Du, CardInst thr)
        {
            return thr != null ? new Fx { act = Au.uid, tgt = Du.uid, hit = true, thr = thr.uid } : new Fx { act = Au.uid, tgt = Du.uid, hit = true };
        }

        // Object.assign(fx, xfx) — xfx: dg · chain · pierce
        static Fx WithX(Fx f, Fx xfx)
        {
            if (xfx.dg != null) f.dg = xfx.dg;
            if (xfx.chain != null) f.chain = xfx.chain;
            if (xfx.pierce != null) f.pierce = xfx.pierce;
            return f;
        }

        // 584–726 attackOne(X, Au)
        public static void AttackOne(CombatCtx X, CardInst Au)
        {
            var Dd = X.D;
            var A = X.P[X.ai]; var D = X.P[1 - X.ai];
            var q0 = QueueOf(Dd, D); var Du = q0.Count > 0 ? q0[0] : null;
            var ca = C(Dd, Au);
            if (Du == null)
            {
                int dmg = ca.lv;
                Step(X, new Fx { act = Au.uid, tgt = "life" + D.idx }, 380);
                D.life -= dmg; X.direct += dmg;
                Fl(X, "life" + D.idx, "−" + dmg, "dmg big");
                X.dhit = X.dhit ?? new[] { 0, 0 };
                bool first = X.dhit[D.idx] == 0;
                if (first) { X.dhit[D.idx] = 1; D.bonus = D.bonus + 1; }
                if (first) Fl(X, "crys" + D.idx, "다음 턴 에테르 +1", "heal");
                Lg(X, ca.name + "의 직접 공격 " + dmg + " → " + D.name + " 생명 −" + dmg + (first ? " · " + D.name + "의 다음 턴 에테르 +1" : ""), "bad");
                Step(X, new Fx { act = Au.uid, tgt = "life" + D.idx, hit = true }, 560);
                return;
            }
            var cd = C(Dd, Du); var im = ItemKept(Dd, Au); var ab = AbilOf(Dd, Au);
            CardInst behind = null;
            if (Au.t.pierce == true) foreach (var f in QueueOf(Dd, D)) if (f != Du) { behind = f; break; }
            X.clashN++;
            Au.t.jam = AbilOf(Dd, Du).u == "jam"; Du.t.jam = AbilOf(Dd, Au).u == "jam";
            if (Au.t.jam == true || Du.t.jam == true) Lg(X, "[자기장 교란] " + C(Dd, Au.t.jam == true ? Au : Du).name + "의 코인은 손해 보는 면으로 정해진다", "sys");
            var ca_ = ClashCoins(X, Au, false); var cd_ = ClashCoins(X, Du, true);
            bool keptD = cd_.Count > 0 && cd_[0].kept == true;
            if (ca_.Count > 0 || (cd_.Count > 0 && !keptD))
            {
                Step(X, new Fx { coin = new FxCoin { n = X.clashN, a = Au.uid, d = Du.uid, coinsA = ca_, coinsD = cd_, keptD = keptD, pa = A.idx, pd = D.idx } }, 0);
                foreach (var (u, cs) in new[] { (Au, ca_), (Du, cd_) })
                {
                    if (cs.Count == 0 || (u == Du && keptD)) continue;
                    var dl = ApplyCoins(X, u, cs);
                    int hn = cs.Count(k => k.heads);
                    bool any = false;
                    foreach (var st in new[] { "a", "d", "h" })
                    {
                        int v = St(dl, st);
                        if (v != 0) { any = true; Fl(X, u.uid, (st == "a" ? "⚔" : st == "d" ? "⛨" : "♥") + CardFns.SgnNum(v), "cpop " + (v > 0 ? "up" : "down")); }
                    }
                    if (!any) Fl(X, u.uid, hn != 0 ? "코인 그대로" : "코인 뒷면", "miss");
                }
                foreach (var u in new[] { Au, Du }) if (!u.t.alive && u.t.coinDeath == true) { Fl(X, u.uid, "코인에 쓰러짐", "dmg big"); Lg(X, C(Dd, u).name + "이(가) 코인 때문에 쓰러짐", "bad"); }
                Lg(X, "코인: " + ca.name + " " + CoinLogText(X, ca_) + " · " + cd.name + " " + CoinLogText(X, cd_) + (keptD ? " (방어 코인 고정)" : ""), "sys");
                Step(X, new Fx { coinRes = true }, 440);
                if (!Au.t.alive) return;
                if (!Du.t.alive) { AttackOne(X, Au); return; }
            }
            if (!Au.t.alive) { Step(X, new Fx(), 420); return; }
            if (!Du.t.alive) { Step(X, new Fx(), 420); AttackOne(X, Au); return; }
            CardInst thr = null;
            if (im != null && JsV.Truthy(im["throw"]) && !JsV.Truthy(im["every"]) && !Au.t.thrown)
            {
                thr = ThrowTarget(Dd, D, Du);
                if (thr != null) Au.t.thrown = true;
            }
            Step(X, thr != null ? new Fx { act = Au.uid, tgt = Du.uid, thr = thr.uid } : new Fx { act = Au.uid, tgt = Du.uid }, 380);
            if (thr != null)
            {
                int imThrow = JsV.Int(JsV.Num(im["throw"]), "item.throw");
                int td = Hit(imThrow, thr.t.d);
                Lg(X, ca.name + "의 [투척 " + imThrow + "] → " + C(Dd, thr).name + "(방 " + thr.t.d + "): 피해 " + td);
                if (td > 0 && UWingBlock(X, D, thr, "투척")) { }
                else if (UEyeDodge(X, D, thr)) { }
                else if (td > 0) { Hurt(X, thr, td, "투척"); if (!thr.t.alive) thr.t.killer = Au.uid; }
                else Fl(X, thr.uid, "투척 막음", "miss");
            }
            int mesA = ab.mesmer ? MrMesmer(X, Au, Du) : 0, aA = Au.t.a;
            int dd = Du.t.d;
            if (ab.magic) dd = 0;
            var arc = MrArc(aA, ab.arcane > 0 ? Du.t.d : dd, ab.arcane);
            int dealt = arc.dmg + mesA + SpHunt(X, Au, Du) + KzConduct(X, Au, Du), got = 0;
            bool crit = false;
            int blocked = ab.arcane > 0 && aA > 0 ? 0 : Math.Min(Math.Max(0, aA), Math.Max(0, dd));
            X.clash = new[] { Au, Du };
            if (dealt > 0 && Du.t.alive && UEyeTry(X, Du)) { dealt = 0; Fl(X, Du.uid, "빗나감", "miss"); Lg(X, "[폭풍의 눈] " + ca.name + "의 공격이 바람에 빗나갔다", "good"); }
            dealt = AbVeil(X, Au, Du, dealt);
            bool thSplit = false; var xfx = new Fx();
            if (!Du.t.alive) Lg(X, cd.name + "이(가) 투척에 쓰러져 공격은 빗나갔다", "sys");
            else
            {
                int hpBefore = HpLeft(Du);
                if (dealt > 0) got = Hurt(X, Du, dealt, null, ab.magic);
                else { Fl(X, Du.uid, "0", "miss"); got = 0; }
                if (blocked > 0 && got > 0) xfx.dg = 1;
                AbLeech(X, Au, got, hpBefore);
                if (ab.crit && got > 0 && Du.t.alive && HpLeft(Du) > 1) { int cut = HpLeft(Du) - 1; Du.t.dmg += cut; got += cut; crit = true; Fl(X, Du.uid, "치명 ♥1", "dmg big"); }
                if (ab.shred && Du.t.d > 0 && aA > 0) { int red = Math.Min(aA, Du.t.d); Du.t.d -= red; ApplyFloor(Du); if (red != 0) Fl(X, Du.uid, "관통 ⛨−" + red, "debuff"); }
                Lg(X, ca.name + "(공 " + aA + ") → " + cd.name + "(방 " + dd + "): 피해 " + got + (crit ? " (치명)" : "") + (mesA != 0 ? " [매혹 +" + mesA + "]" : "") + (arc.bonus != 0 ? " [방어 이용 +" + arc.bonus + "]" : ""));
                if (ab.chain && !Du.t.alive && got > hpBefore)
                {
                    var q1 = QueueOf(Dd, D); var nx = q1.Count > 0 ? q1[0] : null;
                    if (nx != null)
                    {
                        int nd = nx.t.d;
                        if (ab.magic) nd = 0;
                        int left = got - hpBefore, ch = Hit(left, nd);
                        Lg(X, "[연쇄] " + ca.name + "의 남은 피해 " + left + " → " + C(Dd, nx).name + "(방 " + nd + ")"); xfx.chain = nx.uid;
                        if (ch > 0) { Hurt(X, nx, ch, "연쇄", ab.magic); if (!nx.t.alive) { nx.t.killer = Au.uid; nx.t.killVia = "chain"; } }
                        else Fl(X, nx.uid, "연쇄 막음", "miss");
                    }
                }
                if (behind != null && behind.t.alive)
                {
                    int pr = Hit(aA, behind.t.d);
                    Lg(X, "[꿰뚫기] " + ca.name + "의 공격이 " + C(Dd, behind).name + "까지 꿰뚫었다 (공 " + aA + " → 방 " + behind.t.d + ")"); xfx.pierce = behind.uid;
                    if (pr > 0) { Hurt(X, behind, pr, "꿰뚫기"); if (!behind.t.alive) { behind.t.killer = Au.uid; behind.t.killVia = "pierce"; } }
                    else Fl(X, behind.uid, "막음", "miss");
                }
                UOnHit(X, Au, Du, got, false);
                if (Du.t.thorns != 0 && Au.t.alive && got > 0)
                {
                    var ps = FitPieces(Du.t.thornsP ?? new List<int>(), Du.t.thorns);
                    if (ps.Count > 1) { thSplit = true; Step(X, WithX(HitFx(Au, Du, thr), xfx), 520); }
                    for (int i = 0; i < ps.Count; i++)
                    {
                        int n = ps[i];
                        if (!Au.t.alive) continue;
                        if (i != 0) Step(X, new Fx { tgt = Au.uid }, PIECE_MS);
                        int t = Hurt(X, Au, n, "가시", src: HitSrc.NoDef);
                        if (t != 0) Lg(X, "[가시" + (ps.Count > 1 ? " " + n : "") + "] " + ca.name + " 피해 " + t);
                    }
                }
                SpRiposte(X, Au, Du, blocked); SpDrain(X, Au, Du);
                if (got > 0) SpMark(X, Au, Du);
                GbIgnite(X, Au, Du);
                GbArmor(X, Au, Du);
                KzShock(X, Au, Du);
            }
            if (thSplit) Step(X, new Fx { tgt = Au.uid }, PIECE_MS);
            else Step(X, WithX(HitFx(Au, Du, thr), xfx), 520);
            if (Du.t.alive && Au.t.alive && !Du.t.rest && !C(Dd, Du).still)   // && !Du.t.noCounter — 거는 곳 없음(UnitTurn에 없는 열쇠)
            {
                if (ab.ranged) { Lg(X, "[원거리] " + ca.name + "은(는) 반격을 받지 않는다", "sys"); return; }
                var abD = AbilOf(Dd, Du);
                int mesD = abD.mesmer ? MrMesmer(X, Du, Au) : 0;
                int bash = AbilOf(Dd, Du).bash ? Math.Max(0, Du.t.d) : 0;
                if (bash != 0) Lg(X, "[방패 반격] " + cd.name + "의 반격에 방어 " + bash + "를 더한다", "sys");
                bool cMagic = AbilOf(Dd, Du).magic;
                int back = AbVeil(X, Du, Au, Hit(Du.t.a + bash, cMagic ? 0 : Au.t.d) + mesD + SpHunt(X, Du, Au) + KzConduct(X, Du, Au));
                int auHp = HpLeft(Au);
                int g;
                if (back > 0) g = Hurt(X, Au, back, "반격", cMagic);
                else { Fl(X, Au.uid, "반격 0", "miss"); g = 0; }
                AbLeech(X, Du, g, auHp);
                if (g > 0) SpMark(X, Du, Au);
                int gc = g; bool ccrit = false;
                if (AbilOf(Dd, Du).crit && g > 0 && Au.t.alive && HpLeft(Au) > 1) { int cut = HpLeft(Au) - 1; Au.t.dmg += cut; gc += cut; ccrit = true; Fl(X, Au.uid, "치명 ♥1", "dmg big"); }
                Lg(X, "↺ " + cd.name + "의 반격 → " + ca.name + ": 피해 " + gc + (ccrit ? " (치명)" : "") + (cMagic && Au.t.d > 0 ? " [방어무시]" : ""));
                UOnHit(X, Du, Au, gc, true);
                var cst = g > 0 && !cMagic && Au.t.d > 0 ? new Fx { act = Au.uid, counter = Du.uid, dg = 1 } : new Fx { act = Au.uid, counter = Du.uid };
                if (Au.t.thorns != 0 && Du.t.alive && g > 0)
                {
                    var ps = FitPieces(Au.t.thornsP ?? new List<int>(), Au.t.thorns);
                    if (ps.Count > 0) Step(X, cst, 460);
                    for (int i = 0; i < ps.Count; i++)
                    {
                        int n = ps[i];
                        if (!Du.t.alive) continue;
                        if (i != 0) Step(X, new Fx { tgt = Du.uid }, PIECE_MS);
                        int t = Hurt(X, Du, n, "가시", src: HitSrc.NoDef);
                        if (t != 0) Lg(X, "[가시" + (ps.Count > 1 ? " " + n : "") + "] 반격한 " + cd.name + " 피해 " + t);
                    }
                    if (ps.Count > 0) { Step(X, new Fx { tgt = Du.uid }, PIECE_MS); return; }
                }
                Step(X, cst, 460);
            }
        }
    }
}
