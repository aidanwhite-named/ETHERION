using System;
using System.Collections.Generic;
using System.Linq;
using Etherion.Core.Combat;

namespace Etherion.Client
{
    // 3단계 Task 9: 전투 한 걸음의 박자(순수, 초 단위) — WEB_BATTLE.md 6절 3 · 9 · 11 · 13 · 17.
    //   길이 = round(dur × PACE 1.75) ÷ 속도. 맞는 때: 반격당한 유닛 0.45 · 연쇄 0.5 · 관통 0.4 · 그 밖은 바로(0).
    //   마법 걸음(공개 · 코인 · 부서짐 · 소환 · 불발이 아닌 시전)은 해로운 글을 280ms 간격으로 차례 공개.
    //   공개가 걸음을 넘기면 (마지막 + 180ms − 길이)만큼 더 기다린다.
    public sealed class StepSchedule
    {
        public const double Pace = 1.75, CounterAt = .45, ChainAt = .5, PierceAt = .4, RowGap = .12, Tail = .18;
        // 4단계 Task 4: 공격이 박히는 때(움츠림 → 돌진 뒤). 웹은 0(걸음 시작)이었다 — 수치 · 글은 박히는 순간에 바뀐다
        public const double StrikeAt = .16;
        // 4단계 Task 5: 마법 시전 걸음은 발사체가 날아갈 틈(초, 속도로 나눔) 뒤에 맞는다. 웹은 0
        public const double SpellLead = .22;

        public double dur;                                  // 걸음 길이(초)
        public double wait;                                 // 다음 걸음까지(길이 + 넘친 공개)
        public List<(FloatItem f, double at)> floats = new List<(FloatItem, double)>();
        public Dictionary<string, double> hit = new Dictionary<string, double>();   // 대상 → 맞는 때(수치가 바뀌는 때)

        public static bool IsSpellCast(Fx fx, bool casting)
        {
            return casting && fx.reveal == null && fx.coin == null && fx.spellCoin == null && fx.shatter == null && fx.conjure == null && fx.fizzle == null;
        }

        public static StepSchedule Of(Step s, double speed, bool casting = false)
        {
            if (speed <= 0) speed = 1;
            var r = new StepSchedule();
            var fx = s.fx ?? new Fx();
            r.dur = Math.Round(s.dur * Pace) / 1000.0 / speed;
            double k = 1 / speed;
            Func<string, double> hitAt = key =>
            {
                double d = s.dur * Pace / 1000.0 * k;
                if (fx.counter != null && fx.act != null && key == fx.act.Value.ToString()) return d * CounterAt;
                if (fx.chain != null && key == fx.chain.Value.ToString()) return d * ChainAt;
                if (fx.pierce != null && key == fx.pierce.Value.ToString()) return d * PierceAt;
                if (fx.act != null && fx.tgt != null && key == fx.tgt.Value.ToString()) return d * StrikeAt;
                return 0;
            };
            var raw = (s.floats ?? new List<(Etherion.Core.Js.JsIntStr, string, string)>()).Select(f => new FloatItem(Key(f.Item1), f.Item2, f.Item3, null));
            var norm = FloatText.Norm(raw);
            bool spell = IsSpellCast(fx, casting);
            var list = spell ? FloatText.HarmStages(norm) : norm;
            double maxAt = 0;
            foreach (var f in list)
            {
                double at = hitAt(f.target) + (spell ? SpellLead * k : 0) + (spell && f.row.HasValue ? f.row.Value * FloatText.HarmGap / 1000.0 * k : 0);
                double show = at + (!spell && f.row.HasValue ? f.row.Value * RowGap * k : 0);
                r.floats.Add((f, show));
                double h; if (!r.hit.TryGetValue(f.target, out h) || at > h) r.hit[f.target] = at;
                maxAt = Math.Max(maxAt, at);
            }
            foreach (var key in new[] { fx.act, fx.chain, fx.pierce })
                if (key != null && !r.hit.ContainsKey(key.Value.ToString())) r.hit[key.Value.ToString()] = hitAt(key.Value.ToString());
            r.wait = r.dur;
            if (maxAt > 0 && maxAt + Tail > r.dur) r.wait = maxAt + Tail;
            return r;
        }

        public double HitAt(string key) { double h; return hit.TryGetValue(key, out h) ? h : 0; }

        public static string Key(Etherion.Core.Js.JsIntStr t) { return t.ToString(); }
    }
}
