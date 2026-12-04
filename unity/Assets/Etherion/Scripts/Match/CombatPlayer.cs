using System;
using System.Collections.Generic;
using System.Linq;
using Etherion.Core.Canonical;
using Etherion.Core.Combat;
using Etherion.Core.Flow;
using Etherion.Core.State;
using UnityEngine;

namespace Etherion.Client
{
    // 3단계 Task 9: 전투 재생(runCombat GJ:470-542의 화면 쪽). 재생용 판 복사본(View)에 걸음마다 ApplySnap하고 그린다.
    //   바뀐 수치(유닛 t · 생명)는 맞는 순간까지 앞 값으로 붙잡았다가 바꾼다(holdStats · revealStat).
    //   run.Pending이 있으면 PendingStepIndex 걸음 앞에서 멈추고 CoinAsked를 부른다 — 답한 뒤 Resume()하면 새 Steps의 같은 걸음부터.
    //   다 끝나면 session.CombatDone() 뒤 Finished. 시간은 Tick(dt)이 쥔다(시험은 큰 dt로).
    public sealed class CombatPlayer
    {
        readonly MatchSession session;
        readonly BoardView board;
        readonly Tweens tw = new Tweens();
        readonly Motions mo;
        readonly Action render;

        CombatRun run;
        int idx;
        double wait;
        bool casting;

        public Match View { get; private set; }     // 재생 중 그리는 판(아니면 null)
        public bool Playing { get; private set; }
        public bool WaitingCoin { get; private set; }
        public int StepsPlayed { get; private set; }
        public Step LastStep { get; private set; }
        public event Action<CombatRun> CoinAsked;
        public event Action Finished;

        // render: 지금 판(View 또는 session.M)을 다시 그리는 일 — 화면은 PrepInput.Refresh
        public CombatPlayer(MatchSession session, BoardView board, Action render)
        {
            this.session = session; this.board = board; this.render = render;
            mo = new Motions(board, tw);
        }

        public void Play(CombatRun r)
        {
            run = r; idx = 0; wait = 0; casting = false; StepsPlayed = 0; LastStep = null;
            View = session.M.CloneLive(() => .5);
            Playing = true; WaitingCoin = false;
            tw.Clear(); mo.Clear();
            render();
        }

        // 코인 물음에 답한 뒤(Task 10): 같은 걸음부터 이어 간다
        public void Resume() { WaitingCoin = false; }

        public void Stop()
        {
            Playing = false; WaitingCoin = false; View = null; tw.Clear(); mo.Clear();
        }

        public void Tick(float dt)
        {
            tw.Tick(dt);
            mo.Apply();
            if (!Playing || WaitingCoin) return;
            wait -= dt;
            // 한 Tick에 여러 걸음(큰 dt · 빠른 속도)
            int guard = 0;
            while (Playing && !WaitingCoin && wait <= 0 && guard++ < 1000)
            {
                var steps = run.Steps;
                if (run.Pending != null && idx >= run.PendingStepIndex && run.PendingStepIndex >= 0)
                {
                    WaitingCoin = true;
                    if (CoinAsked != null) CoinAsked(run);
                    return;
                }
                if (idx >= steps.Count) { End(); return; }
                double w = PlayStep(steps[idx]);
                idx++; StepsPlayed++;
                wait += w;
            }
        }

        void End()
        {
            Playing = false;
            tw.Clear(); mo.Clear();
            View = null;
            session.CombatDone();
            render();
            if (Finished != null) Finished();
        }

        static bool SpellBreak(Fx f) { return f.act != null || f.counter != null || f.coin != null; }

        // 걸음 하나: 판 바꾸기 · 붙잡기 · 연출 예약. 돌려주는 값 = 다음 걸음까지(초)
        double PlayStep(Step s)
        {
            LastStep = s;
            var fx = s.fx ?? new Fx();
            if (fx.reveal != null) casting = true;
            else if (SpellBreak(fx)) casting = false;
            double speed = Pace.Speed;
            var sch = StepSchedule.Of(s, speed, casting);

            // 사라질 카드의 지금 자리(부서짐 연출용)
            var rectsBefore = new Dictionary<int, Rect>();
            foreach (var p in View.players) foreach (var it in p.field) { Rect r; if (it != null && board.HomeOf(it.uid, out r)) rectsBefore[it.uid] = r; }

            // 붙잡기: 바뀐 유닛 t · 생명을 앞 값으로
            var lifeBefore = View.players.Select(p => p.life).ToArray();
            var tBefore = new Dictionary<int, UnitTurn>();
            foreach (var kv in View.reg) if (kv.Value != null && kv.Value.t != null) tBefore[kv.Key] = kv.Value.t.Clone();
            MatchFlow.ApplySnap(View, s.snap);
            var held = new List<(string key, Action reveal)>();
            foreach (var kv in s.snap.units)
            {
                int uid = int.Parse(kv.Key);
                UnitTurn was;
                CardInst it;
                if (!tBefore.TryGetValue(uid, out was) || !View.reg.TryGetValue(uid, out it) || it == null) continue;
                if (Canon.Write(was) == Canon.Write(kv.Value)) continue;
                var now = kv.Value.Clone();
                it.t = was;
                held.Add((kv.Key, () => it.t = now));
            }
            for (int i = 0; i < View.players.Length; i++)
            {
                int pi = i, nowLife = View.players[i].life;
                if (lifeBefore[i] == nowLife) continue;
                View.players[i].life = lifeBefore[i];
                held.Add(("life" + i, () => View.players[pi].life = nowLife));
            }
            foreach (var h in held)
            {
                var reveal = h.reveal; double at = sch.HitAt(h.key);
                if (at <= 0) reveal();
                else tw.At((float)at, () => { if (View != null) { reveal(); render(); } });
            }
            render();

            // 연출
            float dur = (float)sch.dur;
            if (fx.reveal != null) mo.Reveal(fx.reveal.Value, dur);
            if (fx.conjure != null) mo.Conjure(fx.conjure.Value, dur);
            if (fx.counter != null && fx.act != null) mo.Lunge(fx.counter.Value, fx.act.Value.ToString(), dur, (float)StepSchedule.CounterAt);
            else if (fx.act != null && fx.tgt != null) mo.Lunge(fx.act.Value, fx.tgt.Value.ToString(), dur, .12f);
            if (fx.shatter != null)
                foreach (var u in fx.shatter) { Rect r; if (rectsBefore.TryGetValue(u, out r)) mo.Shatter(r, dur * .3f, false); }
            if (fx.fizzle != null)
            {
                var L = board.Layout; var row = fx.fizzle.p == board.Viewer ? L.slotsBot : L.slotsTop;
                mo.Shatter(row[row.Length - 1], dur * .2f, true);
            }
            var struck = new HashSet<string>();
            foreach (var (f, at) in sch.floats)
            {
                mo.Float(f, (float)at);
                if (FloatText.KindOf(f) == FloatKind.Damage && struck.Add(f.target)) mo.Hit(f.target, (float)sch.HitAt(f.target), FloatText.Amount(f.text));
            }
            double w = sch.wait;
            if (fx.coin != null || fx.spellCoin != null) w += 1.2 / Math.Max(.1, speed);   // 코인 맞붙음 화면은 Task 10 — 그동안 결과를 읽을 틈
            return w;
        }
    }
}
