using Etherion.Core.Ai;
using Etherion.Core.Data;
using Etherion.Core.Flow;
using Etherion.Core.Js;
using Etherion.Core.State;
using UnityEngine;

namespace Etherion.Client
{
    // 3단계 Task 6: Match.unity 화면. 지금은 컴퓨터끼리 두는 판을 BoardView로 그린다(0번이 아래).
    //   사람 입력(Task 7) · 전투 연출(Task 8~9)이 붙으면 me를 사람 쪽으로 바꾼다. 전투는 아직 연출 없이 잠깐 멈췄다 끝낸다.
    public sealed class MatchScreen : MonoBehaviour
    {
        public const float RefW = 1600, RefH = 720;
        const float ActGap = .35f, CombatHold = 1.2f, OverHold = 5f;

        BoardView board;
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
            SideCfg S(string name, string grp) => new SideCfg { name = name, group = grp, cards = JsonCopy.IntMap(D.STARTER_DECKS[grp]), isAI = true, ai = JsNullable<string>.Of("normal") };
            var cfg = new MatchCfg { mode = "ai", speed = 0, seed = seed, verify = true, p0 = S("나", g0), p1 = S("상대", g1) };
            session = new MatchSession(D, cfg, -1, i => new AiNormal(), MainThread.Post);
            session.Changed += () => board.Render(session.M, 0);
            session.AiReady += () => { wait = Wait.AiActs; nextAt = Time.time + ActGap; };
            session.CombatStarted += c => { wait = Wait.Combat; nextAt = Time.time + CombatHold; };
            session.Over += () => { wait = Wait.Over; nextAt = Time.time + OverHold; };
            session.Failed += e => Debug.LogException(e);
            wait = Wait.None;
            session.Start();
            board.Render(session.M, 0);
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
