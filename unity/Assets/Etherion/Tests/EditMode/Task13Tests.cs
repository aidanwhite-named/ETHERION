using System.Collections.Generic;
using System.Linq;
using Etherion.Core.Ai;
using Etherion.Core.Data;
using Etherion.Core.Flow;
using Etherion.Core.Js;
using Etherion.Core.State;
using NUnit.Framework;
using UnityEngine;

namespace Etherion.Client.Tests
{
    // 6단계 Task 13: 웹판과 견준 판 도구 칸 — [규칙](game.js showRules) · 이모티콘(emote.js) · [설정] 단추가 도구 칸 안에 겹치지 않고 들어감
    public class Task13Tests
    {
        static GameData D { get { return DataBundle.Shared; } }
        GameObject host;
        [TearDown] public void Down() { if (host != null) Object.DestroyImmediate(host); }
        RectTransform Root() { host = new GameObject("Host", typeof(RectTransform)); var r = (RectTransform)host.transform; r.sizeDelta = new Vector2(1600, 720); return r; }

        static Match Snap()
        {
            var g = D.Manifest.groups; Match got = null;
            SideCfg S(string name, string grp) => new SideCfg { name = name, group = grp, cards = JsonCopy.IntMap(D.STARTER_DECKS[grp]), isAI = true, ai = JsNullable<string>.Of("normal") };
            var cfg = new MatchCfg { mode = "ai", speed = 0, headless = true, seed = 13, verify = true, p0 = S("A", g[1]), p1 = S("B", g[2]) };
            Headless.Play(D, cfg, new AiNormal(), new AiNormal(), (m, ev) => { if (got == null && ev.t == "ai" && m.turn >= 3) got = m.CloneLive(() => .5); });
            return got;
        }

        [Test]
        public void Rules_Summary_From_Game_Js()
        {
            var r = ShopMeta.Shared.rules; Assert.IsNotNull(r, "shopmeta rules");
            Assert.AreEqual("전투 규칙 요약", (string)r["title"]);
            var items = r["items"].Select(x => (string)x).ToList();
            Assert.AreEqual(16, items.Count, "game.js showRules 항목 16");
            StringAssert.Contains("<b>보충</b>", items[0]);
            StringAssert.Contains("최대 " + D.RULES.maxCrystals + "개", items[1], "숫자는 게임 상수로");
            Assert.IsFalse(items.Any(t => t.Contains("🔒") || t.Contains("${") || t.Contains("<li")), "글꼴에 없는 글자 · 남은 꼬리표 없음");

            var p = new RulesPanel(Root());
            p.Show(new Vector2(1600, 720));
            Assert.IsTrue(p.Open); StringAssert.Contains("16.", p.Text); StringAssert.Contains("셔플", p.Text);
            p.Wheel(-99999); Assert.AreEqual(p.MaxScroll, p.Scroll, 0.01f, "끝까지 굴림"); p.Wheel(99999); Assert.AreEqual(0, p.Scroll, 0.01f);
            p.Tap(new Vector2(800, 360)); Assert.IsTrue(p.Open, "글 위를 눌러도 그대로");
            p.Tap(new Vector2(5, 5)); Assert.IsFalse(p.Open, "바깥을 누르면 닫힘");
        }

        [Test]
        public void Emote_Pick_Pop_Cooldown_Recv()
        {
            var m = ShopMeta.Shared.emote; Assert.IsNotNull(m);
            Assert.AreEqual(12, m["list"].Count()); Assert.AreEqual(2500, (int)m["cool"]); Assert.AreEqual(2800, (int)m["show"]);
            for (int i = 0; i < 12; i++) Assert.IsNotNull(ArtLib.Emote(i), "이모티콘 그림 " + (i + 1) + " (sync.py webp → png)");

            var root = Root();
            var L = BoardLayout.Compute(new Vector2(1600, 720));
            var box = new EmoteBox(root); var sent = new List<int>();
            box.Send = i => sent.Add(i);
            var btn = new Rect(L.toolBar.x + 150, L.toolBar.y + 6, 42, 36);
            box.Toggle(btn, L.canvas, 10); Assert.IsTrue(box.PickOpen);
            Assert.IsTrue(box.Tap(new Vector2(btn.center.x + 30, btn.y - 60), 0, L, 10), "판 안 누르기");
            Assert.IsFalse(box.PickOpen, "고르면 닫힘"); Assert.AreEqual(1, sent.Count);
            Assert.AreEqual(1, box.Shown.Count()); StringAssert.StartsWith("0:", box.Shown.First());
            Assert.IsFalse(box.Choose(3, 0, L, 11), "2.5초 안에는 다시 못 보냄"); Assert.IsTrue(box.Choose(3, 0, L, 12.6f));
            Assert.AreEqual(1, box.Shown.Count(), "같은 사람의 앞 것은 바꿈"); Assert.AreEqual("0:" + (string)m["list"][3], box.Shown.First());
            Assert.IsTrue(box.Recv(9, 1, L, 13)); Assert.IsFalse(box.Recv(2, 1, L, 13.5f), "상대 것이 1초보다 잦으면 버림"); Assert.IsFalse(box.Recv(40, 1, L, 20), "없는 번호");
            Assert.AreEqual(2, box.Shown.Count());
            box.Tick(13 + 2.81f); Assert.AreEqual(0, box.Shown.Count(), "2.8초 뒤 사라짐");
            box.Toggle(btn, L.canvas, 30); Assert.IsFalse(box.Tap(new Vector2(5, 5), 0, L, 30)); Assert.IsFalse(box.PickOpen, "바깥을 누르면 닫힘");
        }

        [Test]
        public void Toolbar_Buttons_Fit_Like_Web()
        {
            var root = Root();
            var b = BoardView.Create(root); b.Render(Snap(), 0);
            var L = b.Layout;
            var names = new[] { "Shuffle", "Rules", "Emote", "Speed", "Settings", "Exit" };
            var rects = new List<Rect>();
            foreach (var n in names)
            {
                var t = b.GetComponentsInChildren<RectTransform>(true).FirstOrDefault(x => x.name == n); Assert.IsNotNull(t, n);
                var r = new Rect(t.anchoredPosition.x, -t.anchoredPosition.y, t.sizeDelta.x, t.sizeDelta.y);
                Assert.IsTrue(L.toolBar.Contains(r.min) && L.toolBar.Contains(r.max - Vector2.one), n + " 도구 칸 안");
                foreach (var o in rects) Assert.IsFalse(o.Overlaps(r), n + " 겹침");
                rects.Add(r);
            }
            Assert.IsFalse(b.GetComponentsInChildren<RectTransform>(true).Any(x => x.name == "FxLevel"), "연출 단계는 설정 창 · F 키로");
            Assert.IsTrue(b.OnRules(rects[1].center)); Assert.IsTrue(b.OnEmote(rects[2].center)); Assert.IsTrue(b.OnSettings(rects[4].center));
            Assert.AreEqual(rects[2], b.EmoteButton);
        }
    }
}
