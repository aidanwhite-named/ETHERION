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
    //   코인 걸음(fx.coin · fx.spellCoin)은 판을 바꿔 그린 뒤 멈추고 Clash · SpellCoin을 부른다(Task 10 — 웹 runCombat GJ:521-534).
    //   창이 닫히면 Resume(): 맞붙음이면 (다시 던져 바뀐) 새 Steps에서 같은 맞붙음 걸음 다음부터 잇는다. 듣는 쪽이 없으면 멈추지 않는다.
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
        int spellRun;

        public Match View { get; private set; }     // 재생 중 그리는 판(아니면 null)
        public bool Playing { get; private set; }
        public bool WaitingCoin { get; private set; }
        public int StepsPlayed { get; private set; }
        public Step LastStep { get; private set; }
        public event Action<CombatRun, FxCoin> Clash;
        public event Action<FxSpellCoin> SpellCoin;
        public Func<CoinAsk, bool> Script;   // 6단계 Task 8 다시보기: 남은 내 물음을 기록대로 답한다(없으면 "아니요")
        FxCoin waitClash;
        public event Action Finished;

        // render: 지금 판(View 또는 session.M)을 다시 그리는 일 — 화면은 PrepInput.Refresh
        public CombatPlayer(MatchSession session, BoardView board, Action render)
        {
            this.session = session; this.board = board; this.render = render;
            mo = new Motions(board, tw);
        }

        public void Play(CombatRun r)
        {
            run = r; idx = 0; wait = 0; casting = false; spellRun = 0; StepsPlayed = 0; LastStep = null; waitClash = null;
            View = session.M.CloneLive(() => .5);
            Playing = true; WaitingCoin = false;
            tw.Clear(); mo.Clear();
            render();
        }

        // 코인 창이 닫힌 뒤: 맞붙음이면 다시 돈 기록에서 그 걸음 다음부터
        public void Resume()
        {
            if (!WaitingCoin) return;
            WaitingCoin = false; wait = 0;
            if (waitClash != null && run != null)
            {
                int n = waitClash.n;
                int j = -1; for (int i = 0; i < run.Steps.Count; i++) if (run.Steps[i].fx != null && run.Steps[i].fx.coin != null && run.Steps[i].fx.coin.n == n) { j = i; break; }
                if (j >= 0) idx = j + 1;
            }
            waitClash = null;
        }

        public void Stop()
        {
            Playing = false; WaitingCoin = false; View = null; tw.Clear(); mo.Clear();
        }

        public void Tick(float dt)
        {
            // 4단계: 히트 스톱 동안은 재생 시계(트윈 · 걸음)가 멈춘다 — 입자는 판(TickFx)이 계속 흘린다
            if (board.Fx != null && board.Fx.Frozen(ref dt)) { mo.Apply(); return; }
            tw.Tick(dt);
            mo.Apply();
            if (!Playing || WaitingCoin) return;
            wait -= dt;
            // 한 Tick에 여러 걸음(큰 dt · 빠른 속도)
            int guard = 0;
            while (Playing && !WaitingCoin && wait <= 0 && guard++ < 1000)
            {
                var steps = run.Steps;
                if (idx >= steps.Count) { End(); return; }
                var st = steps[idx];
                double w = PlayStep(st);
                idx++; StepsPlayed++;
                wait += w;
                var fx = st.fx;
                if (fx != null && fx.spellCoin != null && SpellCoin != null && fx.spellCoin.sets != null && fx.spellCoin.sets.Count > 0)
                {
                    WaitingCoin = true; waitClash = null; SpellCoin(fx.spellCoin); return;
                }
                if (fx != null && fx.coin != null && Clash != null)
                {
                    WaitingCoin = true; waitClash = fx.coin; Clash(run, fx.coin); return;
                }
            }
        }

        void End()
        {
            // 남은 내 물음(창 없이 재생한 경우)은 "아니요" — 판은 묻지 않은 것과 같다
            while (run.Pending != null && run.PendingPlayer == session.Me) session.AnswerCoin(Script != null && Script(run.Pending));
            Playing = false;
            tw.Clear(); mo.Clear();
            View = null;
            session.CombatDone();
            render();
            if (Finished != null) Finished();
        }

        string Id(int uid) { CardInst it; return View != null && View.reg.TryGetValue(uid, out it) && it != null ? it.id : null; }

        // 걸음 소리(웹 GJ:4482-4483 공격/반격 · spellfx 453 마법 공개 · floatSfx · 부서짐 2178). 플레이 중이 아니면 Sfx가 조용하다
        void Sounds(Fx fx, StepSchedule sch, float dur)
        {
            if (fx.reveal != null) { Sfx.Card(Id(fx.reveal.Value), "cast", 1, "sp_reveal", SfxPicker.ChainRate(spellRun)); spellRun++; }
            else if (SpellBreak(fx)) spellRun = 0;
            if (fx.counter != null && fx.act != null)
            {
                float at = dur * (float)StepSchedule.CounterAt;
                Sfx.Card(Id(fx.counter.Value), "atk", .85f, "hit", 1, at);
                Sfx.Card(Id(fx.act.Value), "def", .65f, null, 1, at + .07f);
            }
            else if (fx.act != null && fx.tgt != null && fx.hit != null)
            {
                float at = dur * (float)StepSchedule.StrikeAt;
                var key = fx.tgt.Value.ToString();
                bool life = key.StartsWith("life", StringComparison.Ordinal);
                Sfx.Card(Id(fx.act.Value), "atk", life ? 1.1f : 1, "hit", 1, at);
                int tu;
                if (life) { Sfx.At(at, "hitBig", .7f); tw.At(at, () => Bgm.Duck()); }
                else if (int.TryParse(key, out tu)) Sfx.Card(Id(tu), "def", .75f, null, 1, at + .07f);
            }
            foreach (var (f, at) in sch.floats)
            {
                var k = SfxPicker.ForFloat(f.target, f.text, f.cls);
                if (k != null) Sfx.At((float)at, k, .8f);
            }
            if (fx.shatter != null && fx.shatter.Count > 0) Sfx.At(dur * .3f, "shatter");
        }

        // 4단계 Task 4: 친 카드의 세기 · 색
        Motions.Blow BlowOf(int act, string target, Dictionary<string, int> dmg, Func<string, bool> killed)
        {
            CardInst it; Etherion.Core.Data.CardDef c = null;
            if (View.reg.TryGetValue(act, out it) && it != null) View.D.CARDS.TryGetValue(it.id ?? "", out c);
            string grade = c != null ? Etherion.Core.Ai.Grades.GradeOf(View.D, c) : null;
            int amt; dmg.TryGetValue(target, out amt);
            return new Motions.Blow
            {
                rank = GradeFx.Rank(grade), tint = GradeFx.Tint(grade, c != null ? c.group : null), ec = Theme.Element(c != null ? c.el : null),
                amount = amt, big = killed(target) || amt >= 5,
            };
        }

        Sprite ItemArt(int unit)
        {
            CardInst it;
            if (View.reg.TryGetValue(unit, out it) && it != null && it.item.HasValue && it.item.Value != null) return ArtLib.CardArt(it.item.Value.id);
            return null;
        }

        // 4단계 Task 3: 부서짐 — 카드 그림 조각 · 등급 세기
        void ShatterCard(int uid, Rect r, float at, bool gray, string id = null)
        {
            CardInst it; Etherion.Core.Data.CardDef c = null;
            if (View != null && View.reg.TryGetValue(uid, out it) && it != null) id = it.id;
            if (View != null && id != null) View.D.CARDS.TryGetValue(id, out c);
            var art = c != null ? ArtLib.CardArt(c.id) : null;
            string grade = c != null ? Etherion.Core.Ai.Grades.GradeOf(View.D, c) : null;
            CardFx.Shatter(board.Fx, r, art, grade, c != null ? c.el : null, c != null ? c.group : null, at, gray);
            if (!board.Fx.On) mo.Shatter(r, at, gray);
        }

        static bool SpellBreak(Fx f) { return f.act != null || f.counter != null || f.coin != null; }

        // 걸음 하나: 판 바꾸기 · 붙잡기 · 연출 예약. 돌려주는 값 = 다음 걸음까지(초)
        double PlayStep(Step s)
        {
            LastStep = s;
            var fx = s.fx ?? new Fx();
            if (fx.reveal != null) casting = true;
            else if (SpellBreak(fx)) casting = false;
            double speed = Pace.Speed / (board.Fx.On ? 1 : FxTier.OffPace);   // 연출 끔 = 걸음 × 0.55(웹 FX_OFF_PACE)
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
            if (fx.reveal != null)
            {
                CardInst ci; Etherion.Core.Data.CardDef cd = null;
                if (View.reg.TryGetValue(fx.reveal.Value, out ci) && ci != null) View.D.CARDS.TryGetValue(ci.id ?? "", out cd);
                mo.Cast(fx.reveal.Value, cd != null ? cd.el : null, GradeFx.Rank(cd != null ? Etherion.Core.Ai.Grades.GradeOf(View.D, cd) : null), dur);
            }
            else if (!casting) mo.EndCast();
            bool spellCast = StepSchedule.IsSpellCast(fx, casting);
            var struck = new HashSet<string>();
            if (!mo.Rich)
            {
                if (fx.counter != null && fx.act != null) mo.Lunge(fx.counter.Value, fx.act.Value.ToString(), dur, (float)StepSchedule.CounterAt);
                else if (fx.act != null && fx.tgt != null) mo.Lunge(fx.act.Value, fx.tgt.Value.ToString(), dur, (float)StepSchedule.StrikeAt);
            }
            else
            {
                // 4단계 Task 4: 공격 · 반격 · 투척 · 사격 · 연쇄 · 꿰뚫기
                var dmg = new Dictionary<string, int>();
                foreach (var (f, at) in sch.floats) if (FloatText.KindOf(f) == FloatKind.Damage) { int v; dmg.TryGetValue(f.target, out v); dmg[f.target] = v + FloatText.Amount(f.text); }
                Func<string, bool> killed = key => { int u; return fx.shatter != null && int.TryParse(key, out u) && fx.shatter.Contains(u); };
                if (fx.counter != null && fx.act != null)
                {
                    string key = fx.act.Value.ToString();
                    var b = BlowOf(fx.counter.Value, key, dmg, killed); b.counter = true;
                    mo.Attack(fx.counter.Value, key, dur, (float)StepSchedule.CounterAt, Motions.BlowKind.Melee, b);
                    struck.Add(key);
                }
                if (fx.act != null && fx.tgt != null)
                {
                    string key = fx.tgt.Value.ToString();
                    var kind = fx.thr != null ? Motions.BlowKind.Throw : fx.sn != null ? Motions.BlowKind.Shoot : Motions.BlowKind.Melee;
                    var b = BlowOf(fx.act.Value, key, dmg, killed); b.guard = fx.dg != null;
                    if (kind == Motions.BlowKind.Throw) b.item = ItemArt(fx.thr.Value);
                    mo.Attack(fx.act.Value, key, dur, (float)StepSchedule.StrikeAt, kind, b);
                    struck.Add(key);
                    var ec = b.ec;
                    if (fx.chain != null) { string ck = fx.chain.Value.ToString(); mo.Chain(key, ck, ec, dur * (float)StepSchedule.ChainAt); int v; dmg.TryGetValue(ck, out v); mo.Hit(ck, dur * (float)StepSchedule.ChainAt, v); struck.Add(ck); }
                    if (fx.pierce != null) { string pk = fx.pierce.Value.ToString(); mo.Pierce(key, pk, ec, dur * (float)StepSchedule.PierceAt); int v; dmg.TryGetValue(pk, out v); mo.Hit(pk, dur * (float)StepSchedule.PierceAt, v); struck.Add(pk); }
                }
            }
            if (fx.shatter != null)
                foreach (var u in fx.shatter) { Rect r; if (rectsBefore.TryGetValue(u, out r)) ShatterCard(u, r, dur * .3f, false); }
            if (fx.fizzle != null)
            {
                var L = board.Layout; var row = fx.fizzle.p == board.Viewer ? L.slotsBot : L.slotsTop;
                var fr = row[row.Length - 1];
                ShatterCard(-1, new Rect(fr.x, fr.y - fr.height * .9f, fr.width, fr.height), dur * .2f, true, fx.fizzle.id);
            }
            foreach (var (f, at) in sch.floats)
            {
                mo.Float(f, (float)at);
                if (spellCast) mo.SpellOn(f.target, SpellFx.KindOf(f.cls, f.text), (float)sch.HitAt(f.target) > 0 && FloatText.KindOf(f) == FloatKind.Damage ? (float)sch.HitAt(f.target) : (float)at, FloatText.Amount(f.text));
                if (FloatText.KindOf(f) == FloatKind.Damage && struck.Add(f.target)) mo.Hit(f.target, (float)sch.HitAt(f.target), FloatText.Amount(f.text));
            }
            Sounds(fx, sch, dur);
            double w = sch.wait;
            if ((fx.coin != null && Clash == null) || (fx.spellCoin != null && SpellCoin == null)) w += 1.2 / Math.Max(.1, speed);   // 창이 없으면 결과를 읽을 틈
            return w;
        }
    }
}
