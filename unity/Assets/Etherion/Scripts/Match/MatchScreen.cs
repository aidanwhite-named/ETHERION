using Etherion.Core.Ai;
using Etherion.Core.Data;
using Etherion.Core.Flow;
using Etherion.Core.Js;
using Etherion.Core.State;
using UnityEngine;

namespace Etherion.Client
{
    // 3단계 Task 6~7: Match.unity 화면 — 사람(0번, 아래) 대 컴퓨터. 준비 단계 입력은 PrepInput.
    //   아직 없는 것(Task 8~9): 멀리건 화면(지금은 그대로 가져감) · 전투 연출(잠깐 멈췄다 끝냄) · 코인 다시 던지기 물음(지금은 늘 "아니요").
    public sealed class MatchScreen : MonoBehaviour
    {
        public const float RefW = 1600, RefH = 720;
        const float ActGap = .35f, CombatHold = 1.2f, OverHold = 5f;
        const int Human = 0;

        BoardView board;
        PrepInput input;
        MatchSession session;
        float nextAt = -1;
        enum Wait { None, AiActs, Combat, Over }
        Wait wait;

        void Start()
        {
            var canvas = Ui.Canvas("MatchCanvas", RefW, RefH);
            board = BoardView.Create((RectTransform)canvas.transform);
            NewGame();
        }

        void NewGame()
        {
            var D = DataBundle.Shared;
            var g = D.Manifest.groups;
            var seed = (long)Random.Range(1, int.MaxValue);   // 화면용 무작위 — 판에는 시드로만 들어간다
            string g0 = g[Random.Range(0, g.Count)], g1 = g[Random.Range(0, g.Count)];
            SideCfg S(string name, string grp, bool ai) => new SideCfg { name = name, group = grp, cards = JsonCopy.IntMap(D.STARTER_DECKS[grp]), isAI = ai, ai = ai ? JsNullable<string>.Of("normal") : JsNullable<string>.Null };
            var cfg = new MatchCfg { mode = "ai", speed = 0, seed = seed, verify = true, p0 = S("나", g0, false), p1 = S("상대", g1, true) };
            session = new MatchSession(D, cfg, Human, i => new AiNormal(), MainThread.Post);
            if (input == null) input = PrepInput.Attach(board, session); else input.Rebind(session);
            session.Changed += () => { input.Refresh(); AutoAnswer(); };
            session.AiReady += () => { wait = Wait.AiActs; nextAt = Time.time + ActGap; };
            session.CombatStarted += c => { AutoAnswer(); wait = Wait.Combat; nextAt = Time.time + CombatHold; };
            session.Over += () => { wait = Wait.Over; nextAt = Time.time + OverHold; };
            session.Failed += e => Debug.LogException(e);
            wait = Wait.None;
            session.Start();
            AutoAnswer();
            input.Refresh();
        }

        // 아직 화면이 없는 물음에 대신 답한다: 멀리건은 그대로, 코인 다시 던지기는 하지 않음
        void AutoAnswer()
        {
            var n = session.Need;
            if (n.kind == NeedKind.Mulligan && n.who == Human) { session.Mulligan(new int[0]); return; }
            var c = session.Combat;
            while (c != null && c.Pending != null && c.PendingPlayer == Human) session.AnswerCoin(false);
        }

        void Update()
        {
            if (wait == Wait.None || Time.time < nextAt) return;
            var w = wait; wait = Wait.None;
            switch (w)
            {
                case Wait.AiActs:
                    if (session.ApplyNextAiAct() && session.PendingAiActs != null && session.PendingAiActs.Count > 0) { wait = Wait.AiActs; nextAt = Time.time + ActGap; }
                    break;
                case Wait.Combat: session.CombatDone(); break;
                case Wait.Over: NewGame(); break;
            }
        }

        void OnApplicationPause(bool paused) { if (session == null) return; if (paused) session.Pause(); else session.Resume(); }
    }
}
