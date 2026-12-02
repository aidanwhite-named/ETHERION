using System;
using System.Collections.Generic;
using Etherion.Core.Combat;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Etherion.Core.State;

namespace Etherion.Core.Flow
{
    // game.js 62–83 · 839–889 (기준 커밋 b7deed93): GRand · vrec · shuffleG · mkInst · mkPlayer · startMatch · actMulligan
    //   + 1122–1125 replayMull(검산 · 다시 두기 — 기록한 멀리건).
    //   화면 · 연출 · 기록 글(log · toast · FX · BLog)은 옮기지 않는다. JS 전역 G · UID는 Match 필드(m.uid · m.reg …).
    public static partial class MatchFlow
    {
        // 70 vrec(e): 검산 기록이 켜진 판(m.vlog)에만 남긴다
        static void Vrec(Match m, VlogEntry e) { if (m.vlog != null) m.vlog.Add(e); }

        // 71 shuffleG(a): 판 난수(GRand)로 피셔–예이츠
        public static List<T> ShuffleG<T>(Match m, List<T> a)
        {
            for (int i = a.Count - 1; i > 0; i--)
            {
                int j = JsMath.FloorInt(m.GRand() * (i + 1));
                var t = a[i]; a[i] = a[j]; a[j] = t;
            }
            return a;
        }

        // 75 mkInst(id): uid = ++UID, reg에 넣는다(핸드 카드 꼴 { uid, id })
        public static CardInst MkInst(Match m, string id)
        {
            var it = new CardInst { uid = ++m.uid, id = id };
            if (m.reg != null) m.reg[it.uid] = it;
            return it;
        }

        // 78 mkPlayer의 앞부분 — 섞기 전 덱: for (const id in cfg.cards) 준 차례 그대로 장수만큼.
        //   JS for…in은 정수 꼴 열쇠를 먼저 수 차례로 돌지만 카드 id("B1-36" 꼴)는 정수 꼴이 아니라 넣은 차례 그대로다(R8).
        public static List<string> BuildDeck(SideCfg s)
        {
            var deck = new List<string>();
            if (s.cards != null) foreach (var kv in s.cards) for (int i = 0; i < kv.Value; i++) deck.Add(kv.Key);
            return deck;
        }

        // 76–83 mkPlayer(idx, cfg)
        //   faction: group이 없으면 cfg.faction(SideCfg에 없다 — null = 열쇠 없음). rec: recOf(cfg.rec) — SideCfg에 rec이 없어 늘 null.
        public static Player MkPlayer(Match m, int idx, SideCfg cfg)
        {
            var R = m.D.RULES;
            var deck = BuildDeck(cfg);
            ShuffleG(m, deck);
            var group = string.IsNullOrEmpty(cfg.group) ? null : cfg.group;
            bool isAI = cfg.isAI == true;
            var field = new List<CardInst>();
            for (int i = 0; i < R.slots; i++) field.Add(null);
            var p = new Player
            {
                idx = idx, name = cfg.name, group = group, faction = group != null ? m.D.T.GROUPS[group].faction : null,
                isAI = isAI, ai = isAI ? JsNullable<string>.Of(cfg.ai.HasValue && !string.IsNullOrEmpty(cfg.ai.Value) ? cfg.ai.Value : "normal") : JsNullable<string>.Null,
                deck = deck, hand = new List<CardInst>(), field = field,
                burn = new List<string>(), fell = new List<string>(), crystals = new List<string>(), life = R.startLife, made = 0,
                crysBank = R.crystalsPerTurn, spent = 0, reload = 0, reloadNow = 0, bonus = 0, bonusNow = 0, rec = JsNullable<PlayerRec>.Null,
            };
            if (group == "A2") p.light = 0;   // 천족(솔란테의 새벽) 깃발은 판 처음부터 [새벽빛]이 모인다
            return p;
        }

        // 839–877 startMatch(cfg) — 헤드리스 부분(cfg.headless면 여기서 G를 돌려준다).
        //   rand: JS cfg.rand(서버가 갖는 판의 난수). 없으면 mulberry32(cfg.seed). 둘 다 없으면 JS는 Math.random — C#에는 없어 던진다.
        //   vlog: (verify || keepLog) && !replay ? [] : null — cfg.resume(이어하기)은 옮기지 않는다.
        public static Match Start(GameData D, MatchCfg cfg) { return Start(D, cfg, null); }

        public static Match Start(GameData D, MatchCfg cfg, Func<double> rand)
        {
            rand = rand ?? (cfg.seed != null ? Engine.Mulberry32Of(cfg.seed.Value) : null);
            if (rand == null) throw new ArgumentException("MatchFlow.Start: cfg.seed or rand is required (JS would fall back to Math.random)");
            var m = new Match
            {
                D = D, mode = cfg.mode, turn = 1, rand = rand, phase = "setup", reg = new OrderedMap<int, CardInst>(), cfg = cfg,
                winner = null, reason = "", leave = new OrderedMap<int, string>(), rules = cfg.rules ?? new MatchRules(),
                broken = new List<string>(), kills = new[] { 0, 0 }, uid = 0,
            };
            m.attacker = rand() < 0.5 ? 0 : 1;   // G 글자 안에서 mkPlayer보다 먼저 뽑는다
            m.vlog = (cfg.verify == true || cfg.keepLog == true) && cfg.replay == null ? new List<VlogEntry>() : null;
            // setCombatRules(G.rules): C#은 전역 대신 m.rules를 Crules(m)로 넘긴다
            m.players = new[] { MkPlayer(m, 0, cfg.p0), MkPlayer(m, 1, cfg.p1) };
            foreach (var p in m.players) Draw(m, p, D.RULES.handSize, false);
            m.phase = "atkPrep";
            return m;
        }

        // JS 전역 CRULES = setCombatRules(G.rules) — resetTurn · 전투가 읽는 판 규칙
        static MatchRules Crules(Match m) { return Engine.SetCombatRules(m.rules); }

        // 879–889 actMulligan(p, uids): 고른 카드를 덱에 되돌려 섞고 같은 장수를 뽑는다(생명 그대로)
        //   vlog: JS는 0번 사람 쪽만 { t: "mull", u } — C#은 사람 쪽 모두 p를 붙여 남긴다(QUIRKS 의도한 차이: 두 사람의 수를 한 기록으로 다시 둔다)
        public static void Mulligan(Match m, Player p, IReadOnlyList<int> uids)
        {
            var pick = new HashSet<int>(uids);
            var back = p.hand.FindAll(it => pick.Contains(it.uid));
            if (back.Count == 0) return;
            if (m.vlog != null && (p.isAI != true || m.cfg.vlogAI == true))
                m.vlog.Add(new VlogEntry { t = "mull", p = p.idx, u = back.ConvertAll(it => it.uid) });
            p.hand = p.hand.FindAll(it => !pick.Contains(it.uid));
            foreach (var it in back) { p.deck.Add(it.id); if (m.leave != null) m.leave[it.uid] = "deck" + p.idx; }
            ShuffleG(m, p.deck);
            Draw(m, p, back.Count, true);
        }

        // 1122–1125 replayMull(p): 기록의 맨 앞이 멀리건이면 그대로(핸드에 있는 uid만)
        //   C#은 그 줄의 p가 이 플레이어일 때만(두 사람 기록 — JS 기록은 0번뿐이라 p가 없다)
        public static void ReplayMull(Match m, Player p)
        {
            var L = m.cfg.replay;
            if (L == null || L.Count == 0) return;
            var e = L[0];
            if (e != null && e.t == "mull" && (e.p == null || e.p == p.idx))
            {
                L.RemoveAt(0);
                if (e.u != null && e.u.Count > 0) Mulligan(m, p, e.u.FindAll(x => p.hand.Exists(it => it.uid == x)));
            }
        }
    }
}
