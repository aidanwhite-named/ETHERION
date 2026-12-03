using System;
using System.Collections.Generic;
using System.Linq;
using Etherion.Core.Ai;
using Etherion.Core.Canonical;
using Etherion.Core.Data;
using Etherion.Core.Js;

namespace Etherion.Parity
{
    // aideck.jsonl(record.js deckScoreLine · aideckLine)을 C#으로 견준다 — 입력만 C#에 주고(R29) 답을 견준다
    public static class GoldenAideck
    {
        static OrderedMap<string, string> Raw(string json)
        {
            var d = new OrderedMap<string, string>();
            foreach (var (key, s, e) in RawJson.Members(json, 0)) d[key] = json.Substring(s, e - s);
            return d;
        }

        // 첫 줄 { kind: "deckScore", scores }: 깃발마다 deckScore(STARTER_DECKS[g]) · "g:elite" = deckScore(HARD_DECKS[g]) — { total, grade, lv, n } 모두.
        //   열쇠가 아홉 깃발 × (기본 · 정예)와 꼭 같아야 한다(canon 열쇠 차례). 같으면 null
        public static Divergence DeckScores(GameData D, string head)
        {
            var top = Raw(head);
            if (!top.ContainsKey("kind") || top["kind"] != "\"deckScore\"") return new Divergence { step = 0, path = "kind", expected = "\"deckScore\"", actual = top.ContainsKey("kind") ? top["kind"] : StepDiff.Absent };
            var scores = Raw(top["scores"]);
            var want = new List<string>();
            foreach (var g in D.Manifest.groups) { want.Add(g); want.Add(g + ":elite"); }
            JsSort.Stable(want, string.CompareOrdinal);
            var keys = scores.Select(kv => kv.Key).ToList();
            if (!want.SequenceEqual(keys)) return new Divergence { step = 0, path = "scores (keys)", expected = string.Join(",", want), actual = string.Join(",", keys) };
            foreach (var g in D.Manifest.groups)
            {
                foreach (var (k, deck) in new[] { (g, D.STARTER_DECKS[g]), (g + ":elite", D.HARD_DECKS[g]) })
                {
                    var got = Canon.WriteValue(Grades.DeckScore(D, deck));
                    if (!string.Equals(got, scores[k], StringComparison.Ordinal)) return new Divergence { step = 0, path = "scores." + k, expected = scores[k], actual = got };
                }
            }
            return null;
        }

        // 나머지 줄: aiDeckFor(group, myGroup, player, { scale, seed }) → out · score · target · ratio · base. 같으면 null
        public static Divergence Line(GameData D, string text)
        {
            var x = Raw(text);
            var player = new OrderedMap<string, int>();   // record.js Object.fromEntries(x.player) — 쌍 차례 그대로
            foreach (List<object> pr in (List<object>)StrictJson.Parse(x["player"])) player[(string)pr[0]] = JsMath.ToInt32((double)pr[1]);
            var r = AiDeck.AiDeckFor(D, (string)StrictJson.Parse(x["group"]), (string)StrictJson.Parse(x["myGroup"]), player,
                (double)StrictJson.Parse(x["scale"]), (double)StrictJson.Parse(x["seed"]));
            var outPairs = new List<object>();
            foreach (var kv in r.cards) outPairs.Add(new List<object> { kv.Key, kv.Value });
            var got = new OrderedMap<string, string>
            {
                ["out"] = Canon.WriteValue(outPairs), ["score"] = Canon.WriteValue(r.score), ["target"] = Canon.WriteValue(r.target),
                ["ratio"] = Canon.WriteValue(r.ratio), ["base"] = Canon.WriteValue(r.@base),
            };
            foreach (var kv in got)
                if (!string.Equals(kv.Value, x[kv.Key], StringComparison.Ordinal))
                    return new Divergence { step = 0, path = kv.Key + " (" + x["group"] + " ← " + x["myGroup"] + ", seed " + x["seed"] + ")", expected = x[kv.Key], actual = kv.Value };
            return null;
        }

        // 파일 전체: 머리 줄(덱 점수) 하나 + 줄마다 하나 — total은 둘을 함께 센다. 실패 id는 "line n"
        public static Report Run(GameData D, string file, int threads)
        {
            var r = new Report { file = file, golden = GoldenReader.Dir + " (" + GoldenReader.Source + ")" };
            Par.Ordered(GoldenReader.Lines(file), threads, l =>
            {
                Divergence d;
                try { d = l.line == 1 ? DeckScores(D, l.text) : Line(D, l.text); }
                catch (Exception ex) { d = new Divergence { step = -1, path = "exception", expected = "", actual = ex.GetType().Name + ": " + ex.Message }; }
                return (id: "line " + l.line, d);
            }, x =>
            {
                r.total++;
                if (x.d == null) { r.passed++; return; }
                r.failedCount++;
                if (r.failed.Count < Report.Keep) r.failed.Add((x.id, x.d));
            });
            return r;
        }
    }
}
