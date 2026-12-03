using System.Collections.Generic;
using Etherion.Core.Canonical;
using Etherion.Core.Combat;
using Etherion.Core.Js;
using Etherion.Core.State;

namespace Etherion.Core.Online
{
    // server/matchwork.js (기준 커밋 b7deed93)가 받고 돌려주는 모양 — 열쇠 이름 = JS 그대로. 규칙은 ServerMatch.

    // 받는 수 하나(log의 줄 — 9행 머리 주석):
    //   { t: "mull", p, u: [uid…] } · { t: "act", p, fn, a } · { t: "ready", p } · { t: "coin", p, turn, n, uid, idx } · { t: "cdone" }
    //   없는 열쇠는 null. matchwork.js는 이 값들을 늘 ===(엄격한 같음)로 견주므로, 정수가 아닌 JS 값(글 · 소수 · 참거짓)은 어느 열쇠에서도 null과 같은 결과다
    //   (u는 정수가 아닌 원소를 빼고 — 29의 filter가 어느 uid와도 같지 않아 거른다). a는 행동 인자(정수 · null, order는 [uid 목록]) —
    //   정수 · null이 아닌 인자는 둘 수 없는 수로 본다(MatchFlow.ReplayAct · QUIRKS). 줄 번호 i는 받지 않는다(111이 log 차례로 붙인다)
    public sealed class ServerMove : ICanon
    {
        public string t, fn;
        public int? p, turn, n, uid, idx;
        public List<int> u;          // null = 배열이 아님(28 !Array.isArray → bad)
        public List<object> a;       // null = 배열이 아님(40 → bad)

        public void WriteCanon(CanonWriter w)
        {
            w.BeginObject();
            w.Prop("a", a); w.Prop("fn", fn); w.Prop("idx", idx); w.Prop("n", n); w.Prop("p", p); w.Prop("t", t); w.Prop("turn", turn);
            w.Prop("u", u); w.Prop("uid", uid);
            w.EndObject();
        }

        // cfg.replay · cfg.replayAll의 줄(MatchFlow.RunCombat의 replayCoins가 읽는다) — 같은 열쇠 그대로.
        //   JS 116의 두 log.slice()도 같은 줄 객체를 나눠 갖는다(아무도 고치지 않는다) — a · u도 복사하지 않는다
        internal VlogEntry ToVlog() { return new VlogEntry { t = t, fn = fn, a = a, u = u, turn = turn, n = n, p = p, uid = uid, idx = idx }; }
    }

    // 135 out.result: 끝난 판의 { winner, reason, turn, broken, kills }
    public sealed class MatchResult : ICanon
    {
        public int? winner;
        public string reason;
        public int turn;
        public List<string> broken;   // (G.broken || []).slice()
        public int[] kills;           // (G.kills || [0, 0]).slice()

        public void WriteCanon(CanonWriter w)
        {
            w.BeginObject();
            w.Prop("broken", broken); w.Prop("kills", kills); w.Prop("reason", reason); w.Prop("turn", turn);
            w.Key("winner"); w.Value(winner);
            w.EndObject();
        }
    }

    // 63–74 mView(i): i번 사람에게 보일 판 { turn, phase, attacker, winner, reason, uid, rules, kills, leave, players }
    public sealed class ServerView : ICanon
    {
        public int turn, attacker, uid;
        public string phase, reason;
        public int? winner;
        public MatchRules rules;                  // g.rules || {}
        public int[] kills;
        public OrderedMap<int, string> leave;     // g.leave || {}
        public List<ServerPlayerView> players;

        public void WriteCanon(CanonWriter w)
        {
            w.BeginObject();
            w.Prop("attacker", attacker); w.Prop("kills", kills); w.Prop("leave", leave); w.Prop("phase", phase); w.Prop("players", players);
            w.Prop("reason", reason); w.Prop("rules", rules); w.Prop("turn", turn); w.Prop("uid", uid);
            w.Key("winner"); w.Value(winner);
            w.EndObject();
        }
    }

    // 66–72 한 플레이어: cp(p)에서 deck을 빼고 deckN(덱 장수) · ether를 더하고, hand · field는 보는 사람에 따라 가린다
    public sealed class ServerPlayerView : ICanon
    {
        public Player o;              // cp(p) — deck · hand · field는 비워 둔다(아래 칸이 쓴다)
        public int deckN, ether;
        public List<ICanon> hand;     // 내 손패는 카드(CardInst) 그대로 · 상대 손패는 { uid }(HiddenCard)
        public List<ICanon> field;    // 칸마다 null · 카드 · 상대 뒷면 마법 { uid, hid: 1 }

        public void WriteCanon(CanonWriter w)
        {
            w.BeginObject();
            o.WriteProps(w);
            w.Prop("deckN", deckN); w.Prop("ether", ether); w.Prop("field", field); w.Prop("hand", hand);
            w.EndObject();
        }
    }

    // 가린 카드: 상대 손패 { uid } · 상대 뒷면 마법 { uid, hid: 1 }
    public sealed class HiddenCard : ICanon
    {
        public int uid;
        public int? hid;

        public void WriteCanon(CanonWriter w) { w.BeginObject(); w.Prop("hid", hid); w.Prop("uid", uid); w.EndObject(); }
    }

    // 77–97 mCombat(): 전투를 기다리는 자리 { seed, start, over, coins, attacker, turn, rules, end }
    public sealed class ServerCombat : ICanon
    {
        public long seed;                         // (GRand() * 2^32) >>> 0
        public Player[] start;                    // G.players.map(cloneForCombat)
        public OrderedMap<string, bool> over;     // "교전:uid:동전" → 앞면?
        public List<ServerCoin> coins;            // 기다리는 동안 받은 코인 다시 던지기, 줄 차례
        public int attacker, turn;
        public MatchRules rules;                  // G.rules || {}
        public Snap end;                          // 마지막 걸음의 판 그림(걸음이 없으면 null)

        public void WriteCanon(CanonWriter w)
        {
            w.BeginObject();
            w.Prop("attacker", attacker); w.Prop("coins", coins);
            w.Key("end"); w.Value(end);
            w.Prop("over", over); w.Prop("rules", rules); w.Key("seed"); w.Value(seed); w.Prop("start", start); w.Prop("turn", turn);
            w.EndObject();
        }
    }

    // 94 코인 줄 하나의 판정 { i: 줄 번호, ok: 받았나, heads: 다시 던진 면(받지 않았으면 null) }
    public sealed class ServerCoin : ICanon
    {
        public int i;
        public bool ok;
        public bool? heads;

        public void WriteCanon(CanonWriter w)
        {
            w.BeginObject();
            w.Key("heads"); w.Value(heads);
            w.Prop("i", i); w.Prop("ok", ok);
            w.EndObject();
        }
    }
}
