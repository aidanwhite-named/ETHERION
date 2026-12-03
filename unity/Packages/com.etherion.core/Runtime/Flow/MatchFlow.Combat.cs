using System;
using System.Collections.Generic;
using Etherion.Core.Combat;
using Etherion.Core.Js;
using Etherion.Core.State;

namespace Etherion.Core.Flow
{
    // game.js 383–404 · 424–437 · 443–565 · 681–701 (기준 커밋 b7deed93): beginTurn · checkEnd · cloneForCombat · runCombat(규칙 부분) ·
    // compactFields · applySnap.
    //   runCombat의 연출 재생(466–543)은 옮기지 않는다 — 헤드리스 길(544–547)처럼 마지막 기록의 판 그림만 입힌다.
    //   bloodRiseFx(403)는 기록 글(408)만, BLog · econBreak(555 금화 — 헤드리스 판은 G.econ이 없어 0)는 화면 · 경제 쪽이라 옮기지 않는다.
    //   기록 글(log)은 판 기록을 받는 곳(m.mlog)이 있을 때만.
    public static partial class MatchFlow
    {
        // 383–404 beginTurn(): 턴 시작 — 에테르 값 초기화 · 유닛 턴 값 다시 셈(+ 오라) · 보충 · 이번 턴 유지비
        public static void BeginTurn(Match m)
        {
            var R = m.D.RULES; var rules = m.rules ?? new MatchRules();
            foreach (var p in m.players)
            {
                p.made = 0; p.crysBank = CrysLeft(p) + R.crystalsPerTurn; p.spent = 0; p.shuffled = false; p.committed = false;
                p.reloadNow = p.reload; p.reload = 0; p.upkeepNow = 0; p.bonusNow = p.bonus; p.bonus = 0;
                foreach (var it in p.field)
                {
                    if (!Engine.IsUnit(m.D, it)) continue;
                    int dmg = it.t != null ? it.t.dmg : 0;
                    Engine.ResetTurn(m.D, it, p.idx == m.attacker, Crules(m));
                    if (rules.noHeal == true && dmg != 0) it.t.dmg = Math.Min(dmg, it.t.h - 1);
                }
                PrepAura(m);   // 턴이 시작되면 레어 오라를 바로 다시 센다(플레이어마다 — 뒤 플레이어는 아직 resetTurn 전)
                if (rules.lifeTide != null && rules.lifeTide != 0 && m.turn > 1) p.life = Math.Min(R.lifeCap, p.life + rules.lifeTide.Value);
                // [마력 흡수]: 모은 마력이 이번 턴 에테르가 된다
                foreach (var it in p.field)
                    if (Engine.IsUnit(m.D, it) && it.t != null && it.t.keep != null && it.t.keep.mana != null && it.t.keep.mana != 0)
                    {
                        int mana = it.t.keep.mana.Value;
                        p.bonusNow = P0(p.bonusNow) + mana;
                        if (m.mlog != null) Log(m, p.name + ": [마력 흡수] " + Engine.C(m.D, it).name + "이(가) 모은 마력 " + mana + " → 이번 턴 에테르 +" + mana, "good");
                        it.t.keep.mana = 0;
                    }
            }
            var A = m.players[m.attacker]; var Dp = Opp(m, A);
            if (m.mlog != null) Log(m, "── 라운드 " + (m.turn + 1) / 2 + " · 턴 " + m.turn + " · " + A.name + "의 공격 ──", "turn");   // roundOf = ceil(turn / 2)
            if (m.turn > 1) { Refill(m, A); Refill(m, Dp); }
            foreach (var p in m.players)
            {
                int up = UpkeepOf(m, p); p.upkeepNow = up;   // 이번 턴 유지비를 여기서 정한다(그 턴 동안 줄지 않음)
                if (m.mlog != null && (up != 0 || P0(p.reloadNow) != 0 || P0(p.bonusNow) != 0))
                    Log(m, p.name + ": 이번 턴 에테르 " + EtherTotal(m, p) + (P0(p.bonusNow) != 0 ? " (보너스 +" + p.bonusNow + " 포함 · 직접 공격 · 강탈)" : "")
                        + (up != 0 ? " − 유지비 " + up : "") + (P0(p.reloadNow) != 0 ? " − 장전 " + p.reloadNow : ""), "sys");
            }
            if (CheckEnd(m)) return;
            m.phase = "atkPrep";
            if (m.mlog != null)   // 406–408 bloodRiseFx의 기록 글: 지난 턴 받은 피가 이번 턴 공격이 된다(값은 resetTurn이 이미 더함)
                foreach (var p in m.players)
                    foreach (var it in p.field)
                    {
                        var b = Engine.IsUnit(m.D, it) && it.t != null && it.t.keep != null ? it.t.keep.blood : null;
                        if (b != null && b.turn == m.turn && b.v != null && b.v.Count > 0)
                            Log(m, p.name + ": [피의 맹세] " + Engine.C(m.D, it).name + "이(가) 머금은 피 " + b.v.Count + "개 → 이번 턴 공격 +" + Engine.G1BloodSum(it), "good");
                    }
        }

        // 424–437 checkEnd(): 생명이 0 아래 · 덱이 바닥나면 진다. 양쪽이 같이 다하면 다음 턴 공격자(지금의 방어자)가 진다
        public static bool CheckEnd(Match m)
        {
            if (m.phase == "over") return true;
            bool l0 = Lost(m.players[0]), l1 = Lost(m.players[1]);
            if (!l0 && !l1) return false;
            int loser = l0 && l1 ? 1 - m.attacker : (l0 ? 0 : 1);
            var L = m.players[loser];
            m.reason = L.life < 0 ? L.name + "의 생명이 다했습니다." : L.name + "의 덱이 바닥났습니다.";
            if (l0 && l1) m.reason += " (동시 소진 — 다음 턴 공격자가 패배)";
            m.winner = 1 - loser; m.phase = "over";
            if (m.mlog != null) Log(m, "◆ " + m.players[m.winner.Value].name + " 승리 — " + m.reason, "turn");
            return true;
        }

        static bool Lost(Player p) { return p.life < 0 || p.deck.Count == 0; }

        // 443–445 cloneForCombat(p): 전투 복제본 — JSON 왕복({ idx, name, life, crystals, burn, fell: fell || [], reload, bonus: bonus || 0, light, field })
        public static Player CloneForCombat(Player p)
        {
            var f = new List<CardInst>(p.field.Count);
            foreach (var it in p.field) f.Add(it == null ? null : it.Clone());
            return new Player
            {
                idx = p.idx, name = p.name, life = p.life, crystals = new List<string>(p.crystals), burn = new List<string>(p.burn),
                fell = p.fell != null ? new List<string>(p.fell) : new List<string>(), reload = p.reload, bonus = p.bonus, light = p.light, field = f,
            };
        }

        // 446–565 runCombat() — 헤드리스 길(speed 0 · headless):
        //   전투 시드 = (GRand() × 2^32) >>> 0 · 시작 상태를 떠 두고(start) 매번 그것을 다시 복제해 엔진을 돌린다(run).
        //   기록된 코인 다시 던지기(cfg.replay — 검산 · 다시 두기)는 replayCoins로, 아니면 코인 주인(s0 · s1)에게 묻는다(AskCoins).
        //   그 뒤: 마지막 판 그림 입히기 → 핸드로 온 카드 → 부서진 카드 · 쓰러뜨린 수 → 전장 정렬 → 승패 → 다음 턴.
        //   s0 · s1이 null인 쪽은 묻지 않는다(JS 헤드리스 판은 coinClash를 부르지 않아 컴퓨터가 다시 굴리지 않는다).
        public static CombatResult RunCombat(Match m, IMoveSource s0, IMoveSource s1)
        {
            if (m.mlog != null)
            {   // 449–450
                Log(m, "⚔ 전투 개시", "sys");
                bool anySpell = false;
                foreach (var p in m.players) foreach (var it in p.field) if (Engine.IsSpell(m.D, it)) anySpell = true;
                if (anySpell) Log(m, "뒷면 마법 공개: 전투가 시작되어 양쪽 전장의 마법이 모두 앞면으로 드러났다", "sys");
            }
            long seed = JsMath.ToUint32(m.GRand() * 4294967296.0);
            var over = new OrderedMap<string, bool>();
            var start = new Player[m.players.Length];
            for (int i = 0; i < start.Length; i++) start[i] = CloneForCombat(m.players[i]);
            Func<(List<Step> rec, CombatCtx X)> run = () =>
            {
                var rec0 = new List<Step>();
                var P = new Player[start.Length];
                for (int i = 0; i < P.Length; i++) P[i] = CloneForCombat(start[i]);
                var X0 = Engine.Ctx(m.D, P, m.attacker, m.turn, rec0, new CtxOpts { seed = seed, over = over, rules = m.rules, crules = Crules(m), gameRand = m.GRand });
                Engine.RunCombatCore(X0);
                Engine.ResetRng(X0);
                return (rec0, X0);
            };
            var (rec, X) = run();
            if (m.cfg.replay != null) (rec, X) = ReplayCoins(m, m.cfg.replayAll, rec, X, run, over);
            else (rec, X) = AskCoins(m, rec, X, run, over, s0, s1);
            if (m.mlog != null) foreach (var st in rec) if (st.logs != null) foreach (var l in st.logs) Log(m, l.text, l.cls);   // 545 헤드리스 길: 걸음마다 엔진이 남긴 글
            if (rec.Count > 0) ApplySnap(m, rec[rec.Count - 1].snap);
            // [영혼 강탈] 빼앗은 카드 · [돌아오는 물결] 소각장에서 꺼낸 카드는 핸드로(전투 복제본에 모아 둔 것)
            for (int i = 0; i < X.P.Length; i++)
            {
                var q = X.P[i]; var p = m.players[i];
                if (q.gain != null) foreach (var id in q.gain) { p.hand.Add(MkInst(m, id)); if (m.mlog != null) Log(m, p.name + ": [영혼 강탈] 「" + m.D.CARDS[id].name + "」을(를) 핸드에 넣었다", "good"); }
                if (q.back != null) foreach (var id in q.back) { p.hand.Add(MkInst(m, id)); if (m.mlog != null) Log(m, p.name + ": [돌아오는 물결] 「" + m.D.CARDS[id].name + "」을(를) 핸드에 넣었다", "good"); }
            }
            if (m.broken != null) foreach (var b in X.broken) m.broken.Add(b.id);
            if (m.kills != null) foreach (var b in X.broken) if (b.how == "unit" && (b.p == 0 || b.p == 1)) m.kills[1 - b.p]++;
            var res = new CombatResult { steps = rec, seed = seed, start = start };
            if (CompactFields(m) && m.mlog != null) Log(m, "전장 정렬: 남은 카드를 좌측부터 채움", "sys");   // 턴이 끝나면 전장을 항상 좌측부터 정렬한다
            if (CheckEnd(m)) return res;
            m.turn++; m.attacker = 1 - m.attacker;
            BeginTurn(m);
            return res;
        }

        // 681–690 compactFields(): 양쪽 전장을 왼쪽부터 빈틈없이(움직였으면 true)
        public static bool CompactFields(Match m)
        {
            bool moved = false;
            foreach (var p in m.players)
            {
                var nf = p.field.FindAll(x => x != null);
                while (nf.Count < m.D.RULES.slots) nf.Add(null);
                // nf.some((x, i) => x !== p.field[i]) — 칸 밖의 p.field[i]는 undefined라 null과도 다르다
                for (int i = 0; i < nf.Count; i++) if (i >= p.field.Count || !ReferenceEquals(nf[i], p.field[i])) moved = true;
                p.field = nf;
            }
            return moved;
        }

        // 691–701 applySnap(sn): 전투 기록 한 걸음의 판 그림을 실제 판에 입힌다.
        //   전투가 부른 토큰은 여기서 실제 카드가 된다 { uid, id, item: null, summoned: G.turn }.
        //   유닛은 턴 값(t)만 깊은 복사로 받는다 — 전투 복제본에서 바뀐 item · from · tokTemp는 옮기지 않는다(QUIRKS).
        public static void ApplySnap(Match m, Snap sn)
        {
            if (sn.toks != null)
            {
                var keys = new List<(int uid, string key)>();
                foreach (var kv in sn.toks) keys.Add((JsV.Int(JsV.StrToNum(kv.Key), "applySnap toks uid"), kv.Key));
                JsSort.Stable(keys, (x, y) => x.uid.CompareTo(y.uid));   // for…in: 정수 꼴 열쇠는 수 오름차순
                foreach (var (uid, key) in keys)
                {
                    CardInst had;
                    if (!m.reg.TryGetValue(uid, out had) || had == null)
                        m.reg[uid] = new CardInst { uid = uid, id = sn.toks[key], item = JsNullable<ItemInst>.Null, summoned = m.turn };
                }
            }
            for (int i = 0; i < sn.players.Count; i++)
            {
                var s = sn.players[i]; var p = m.players[i];
                var f = new List<CardInst>(s.field.Count);
                foreach (var uid in s.field) { CardInst it = null; if (uid != null && uid != 0) m.reg.TryGetValue(uid.Value, out it); f.Add(it); }
                p.field = f;
                p.life = s.life; p.crystals = new List<string>(s.crystals); p.burn = new List<string>(s.burn);
                p.fell = s.fell != null ? new List<string>(s.fell) : new List<string>(); p.reload = s.reload; p.bonus = s.bonus;
                if (s.light != null) p.light = s.light;   // 천족 [새벽빛] (판 내내 남음)
            }
            foreach (var kv in sn.units)
            {
                CardInst it;
                if (m.reg.TryGetValue(JsV.Int(JsV.StrToNum(kv.Key), "applySnap units uid"), out it) && it != null) it.t = kv.Value.Clone();
            }
        }
    }
}
