using System.Collections.Generic;
using Etherion.Core.Combat;
using Etherion.Core.State;

namespace Etherion.Core.Flow
{
    // game.js 2271–2273 · 4692–4727 · 4995–5008 (기준 커밋 b7deed93): spellHidden · eyeOpen · handReorder(판 부분) · surrender(판 부분).
    //   JS가 화면 상태(G.viewer · G.me · G.control)에서 읽는 값은 매개변수로 받는다.
    public static partial class MatchFlow
    {
        // 2271 spellHidden(it, p): 상대가 뒷면으로 놓은 마법은 준비 단계에서만 가린다(viewer = 보는 사람 번호)
        public static bool SpellHidden(Match m, CardInst it, Player p, int viewer)
        {
            return Engine.IsSpell(m.D, it) && p != null && p.idx != viewer && m.phase != "combat" && !EyeOpen(m, viewer);
        }

        // 2273 eyeOpen(vi): [폭풍의 눈] — 내 전장에 이 유닛이 있으면 상대 뒷면 마법이 보인다
        public static bool EyeOpen(Match m, int vi)
        {
            var me = m != null && vi >= 0 && vi < m.players.Length ? m.players[vi] : null;
            if (me == null) return false;
            foreach (var it in me.field)
            {
                if (!Engine.IsUnit(m.D, it)) continue;
                var g = Engine.C(m.D, it).gift;
                if (g != null && g.u == "eye") return true;
            }
            return false;
        }

        // 4692–4727 handReorder(d)의 판 부분: 핸드를 handUids 차례로 다시 늘어놓는다(끌어 놓은 자리 계산 · 화면은 옮기지 않는다).
        //   handUids가 핸드의 순열이 아니면 아무것도 하지 않는다(server/matchwork.js 41–44의 order 검사와 같다).
        //   바뀌었으면 vlog에 { t: "act", p, fn: "order", a: [uids] } — JS는 온라인일 때만 보낸다(4725 Online.send).
        //   C#은 모든 판에서 남긴다: 맨 왼쪽 카드를 겨냥하는 마법이 있어 핸드 차례가 판에 영향 — 다시 두기가 같아야 한다(QUIRKS 의도한 차이).
        public static void Reorder(Match m, Player p, IReadOnlyList<int> handUids)
        {
            if (!ReorderRaw(m, p, handUids)) return;
            if (m.vlog != null && (p.isAI != true || m.cfg.vlogAI == true))
                m.vlog.Add(new VlogEntry { t = "act", p = p.idx, fn = "order", a = new List<object> { new List<int>(handUids) } });
        }

        // 핸드를 uids 차례로(같은 배열을 다시 늘어놓는다 — record.js applyOrder). 차례가 바뀌었으면 true
        static bool ReorderRaw(Match m, Player p, IReadOnlyList<int> uids)
        {
            if (uids == null) return false;
            var by = new Dictionary<int, CardInst>();
            foreach (var x in p.hand) by[x.uid] = x;
            var nh = new List<CardInst>();
            var seen = new HashSet<CardInst>();
            foreach (var u in uids)
            {
                CardInst it;
                if (!by.TryGetValue(u, out it)) continue;   // .map(u => by.get(u)).filter(Boolean)
                if (!seen.Add(it)) return false;           // 같은 카드 두 번
                nh.Add(it);
            }
            if (nh.Count != p.hand.Count) return false;
            bool moved = false;
            for (int i = 0; i < nh.Count; i++) if (!ReferenceEquals(nh[i], p.hand[i])) moved = true;
            if (!moved) return false;
            p.hand.Clear(); p.hand.AddRange(nh);
            return true;
        }

        // 4995–5008 surrender(): 나간 쪽(loser)이 진다 — 묻는 창 · 온라인 알림 · 연출은 화면 쪽. JS는 loser를 화면 상태(G.control · G.viewer · G.me)에서 고른다.
        //   판이 이미 끝났으면 아무것도 하지 않는다(JS는 판에서 나가기만).
        public static void Surrender(Match m, int loser)
        {
            if (m.phase == "over") return;
            m.winner = 1 - loser; m.reason = m.players[loser].name + "이(가) 나갔습니다."; m.phase = "over";
        }
    }
}
