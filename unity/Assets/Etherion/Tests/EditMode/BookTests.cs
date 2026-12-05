using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Etherion.Core.Data;
using NUnit.Framework;
using UnityEngine;

namespace Etherion.Client.Tests
{
    // 6단계 Task 11: 읽을거리 — reading.json이 js와 같은지(export_read --check) · 매뉴얼 · 룰북 · 연대기의 모든 장을 그림 · 찾기 · 앞뒤 장 · 연대기 읽은 장 · 여덟 번째 자리 문단 · 봉인된 부
    public class BookTests
    {
        static GameData D { get { return DataBundle.Shared; } }
        GameObject host; string cr0, ka0;
        static readonly Vector2 Size = new Vector2(1600, 720);
        [SetUp] public void Up() { cr0 = PlayerPrefs.GetString("etherion.chronicle", null); ka0 = PlayerPrefs.GetString("etherion.kailan", null); PlayerPrefs.DeleteKey("etherion.chronicle"); PlayerPrefs.DeleteKey("etherion.kailan"); }
        [TearDown]
        public void Down()
        {
            if (host != null) UnityEngine.Object.DestroyImmediate(host);
            foreach (var (k, v) in new[] { ("etherion.chronicle", cr0), ("etherion.kailan", ka0) }) { if (v == null) PlayerPrefs.DeleteKey(k); else PlayerPrefs.SetString(k, v); }
        }
        BookScreen Make()
        {
            host = new GameObject("Host", typeof(RectTransform)); ((RectTransform)host.transform).sizeDelta = Size;
            return new BookScreen((RectTransform)host.transform, D);
        }

        [Test]
        public void ReadingJson_Matches_Js()
        {
            string root = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            string node = new[] { "/opt/homebrew/bin/node", "/usr/local/bin/node", "/usr/bin/node" }.FirstOrDefault(File.Exists) ?? "node";
            var p = Process.Start(new ProcessStartInfo(node, "\"" + Path.Combine(root, "tools", "unity", "export_read.js") + "\" --check") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true, WorkingDirectory = root });
            string o = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd(); p.WaitForExit();
            Assert.AreEqual(0, p.ExitCode, o);
            var r = Reading.Shared;
            Assert.Greater(r.manual.Count, 10); Assert.Greater(r.rulebook.Count, 5);
            Assert.AreEqual(3, r.chronicle.Count(c => c.sealedPart)); Assert.Greater(r.chronicle.Count(c => !c.sealedPart), 5);
            // 숫자는 게임 상수에서: 매뉴얼 첫 장에 덱 장수 · 시작 생명
            StringAssert.Contains(D.RULES.deckSize + "장", r.manual[0].plain);
            StringAssert.Contains("생명 " + D.RULES.startLife, r.manual[0].plain);
        }

        [Test]
        public void Every_Chapter_Draws()
        {
            var b = Make(); b.Show(Size, "manual");
            foreach (var kind in new[] { "manual", "rulebook", "chronicle" })
                foreach (var c in Reading.Shared.Book(kind))
                {
                    b.Go(kind, c.id);
                    Assert.AreEqual(c.id, b.At);
                    StringAssert.Contains(c.sealedPart ? c.n : c.t, b.PageText, kind + " " + c.id);
                    Assert.Greater(b.BodyHeight, c.sealedPart ? 300 : 200, kind + " " + c.id + " 본문 높이");
                }
        }

        [Test]
        public void Find_Toc_Pager_Tabs()
        {
            var b = Make(); b.Show(Size, "manual");
            Assert.AreEqual(Reading.Shared.manual[0].id, b.At);
            Assert.IsTrue(b.Has("book:rulebook") && b.Has("book:chronicle"));
            int all = b.HotKeys.Count(k => k.StartsWith("ch:"));
            Assert.AreEqual(Reading.Shared.manual.Count, all);
            b.SetFind("유지비");
            int some = b.HotKeys.Count(k => k.StartsWith("ch:"));
            Assert.Greater(some, 0); Assert.Less(some, all);
            Assert.IsTrue(b.Has("ch:ether"), "에테르 장에 유지비");
            b.SetFind("없는말zzz");
            StringAssert.Contains("찾는 말이 없습니다", b.PageText);
            b.SetFind("");
            Assert.IsTrue(b.Press("ch:combat")); Assert.AreEqual("combat", b.At);
            StringAssert.Contains("피해 = 공격 − 방어", b.PageText);
            Assert.IsTrue(b.Press("next")); Assert.AreNotEqual("combat", b.At);
            Assert.IsTrue(b.Press("prev")); Assert.AreEqual("combat", b.At);
            Assert.IsTrue(b.Press("book:rulebook")); Assert.AreEqual("rulebook", b.Kind); Assert.AreEqual(Reading.Shared.rulebook[0].id, b.At);
        }

        [Test]
        public void Chronicle_Read_Eighth_Sealed()
        {
            var b = Make(); string toast = null; b.Toast = m => toast = m;
            b.Show(Size, "chronicle");
            Assert.AreEqual("pro", b.At, "처음은 서문");
            Assert.IsTrue(ReadState.Read().Contains("pro"));
            Assert.IsFalse(b.HotKeys.Any(k => k == "prev"));
            // 여덟 번째 자리 문단은 지도에서 찾은 뒤에만
            var c5 = Reading.Shared.chronicle.First(c => c.id == "c5");
            var extra = c5.blocks.First(x => x.Value<bool?>("eighth") == true);
            string bit = Reading.Plain((string)(extra["p"] ?? extra["quote"] ?? extra["h"])).Substring(0, 12);
            b.Go("chronicle", "c5");
            StringAssert.DoesNotContain(bit, Reading.Plain(b.PageText));
            ReadState.FindEighth(); b.Go("chronicle", "c5");
            StringAssert.Contains(bit, Reading.Plain(b.PageText));
            // 다시 열면 마지막으로 읽던 장 · 읽은 장 ✓
            b.Hide(); b.Show(Size, "chronicle");
            Assert.AreEqual("c5", b.At);
            Assert.IsTrue(ReadState.Read().SetEquals(new[] { "pro", "c5" }));
            // 마지막 장 → 다음 부(봉인)
            var last = Reading.Shared.chronicle.Last(c => !c.sealedPart);
            b.Go("chronicle", last.id);
            StringAssert.Contains("봉인됨", b.PageText);
            Assert.IsTrue(b.Press("next"));
            Assert.AreEqual("p2", b.At);
            StringAssert.Contains("아직 봉인되어", b.PageText);
            Assert.IsFalse(ReadState.Read().Contains("p2"), "봉인된 부는 읽은 장이 아니다");
            Assert.IsTrue(b.Press("lock")); StringAssert.Contains("봉인", toast);
            Assert.IsTrue(b.Press("back")); Assert.AreEqual(last.id, b.At);
        }

        // 카일란 대륙 전도: 지점 누르기 · 설정 칸 · 확대(누른 자리 고정) · 그림 지도 · 진영 칩 · 이름이 새겨진 카드 · 여덟 번째 자리
        [Test]
        public void Map_Places_Zoom_Eighth()
        {
            host = new GameObject("Host", typeof(RectTransform)); ((RectTransform)host.transform).sizeDelta = Size;
            var m = new MapScreen((RectTransform)host.transform, D); string toast = null, chron = "-"; m.Toast = t => toast = t; m.Chronicle = at => chron = at;
            m.Show(Size);
            Assert.AreEqual("world", m.Tab);
            var places = Reading.Shared.Places;
            Assert.Greater(places.Count, 50);
            StringAssert.Contains("코그하번", m.MapText); StringAssert.Contains("거골 연합", m.MapText);
            StringAssert.DoesNotContain("여덟 번째 자리", m.MapText, "빈 자리는 이름이 없다");
            StringAssert.Contains("칠룡의 고리", m.PageText);
            StringAssert.DoesNotContain("아직 답이 없는 물음", m.PageText);
            // 지점 누르기
            var cogh = places.First(p => (string)p["id"] == "cogh");
            var at = m.ToScreen((float)cogh["x"], (float)cogh["y"]);
            Assert.AreEqual("cogh", m.PlaceAt(at));
            m.Tap(at);
            Assert.AreEqual("cogh", m.Sel); Assert.AreEqual("place", m.Tab);
            StringAssert.Contains((string)cogh["d"], m.PageText);
            // 확대: 누른 자리가 그대로
            float z0 = m.Zoom; m.ZoomBy(1.6f, at);
            Assert.Greater(m.Zoom, z0);
            var at2 = m.ToScreen((float)cogh["x"], (float)cogh["y"]);
            Assert.Less((at2 - at).magnitude, 1f, "확대해도 누른 자리는 제자리");
            for (int i = 0; i < 20; i++) m.ZoomBy(.5f);
            Assert.AreEqual(1f, m.Zoom, 1e-3, "전체보다 작게는 줄지 않는다");
            Assert.IsTrue(m.Press("zoom:in")); Assert.Greater(m.Zoom, 1f);
            // 진영 칩 → 그 단체 근거지
            m.Select("brass");
            var chip = m.HotKeys.First(k => k.StartsWith("go:"));
            Assert.IsTrue(m.Press(chip)); Assert.AreEqual(chip.Substring(3), m.Sel);
            // 이름이 새겨진 카드(그 이름이 카드 이름에 든 것)
            var withCards = places.FirstOrDefault(p => p["kw"] is Newtonsoft.Json.Linq.JArray kw && D.CARD_LIST.Any(c => kw.Any(k => c.name.Contains((string)k))));
            Assert.IsNotNull(withCards, "카드에 새겨진 지명이 하나는 있다");
            m.Select((string)withCards["id"]);
            StringAssert.Contains("이 이름이 새겨진 카드", m.PageText);
            // 그림 지도: 지점 · 이름 없음
            m.SetView("pic");
            Assert.IsNull(m.PlaceAt(at)); Assert.AreEqual("", m.MapText);
            m.SetView("map");
            // 여덟 번째 자리: 고리의 빈 자리를 누르면 찾음 → 세계 VI장 · 연대기 5장 문단
            var e8 = places.First(p => (string)p["id"] == "eighth");
            m.Fit();
            var pe = m.ToScreen((float)e8["x"], (float)e8["y"]);
            Assert.AreEqual("eighth", m.PlaceAt(pe));
            Assert.IsFalse(ReadState.EighthFound);
            m.Tap(pe);
            Assert.IsTrue(ReadState.EighthFound); Assert.IsTrue(m.JustFound); StringAssert.Contains("지워진 장", toast);
            StringAssert.Contains("여덟 번째 자리", m.MapText);
            Assert.IsTrue(m.Press("read6")); Assert.AreEqual("world", m.Tab);
            StringAssert.Contains("아직 답이 없는 물음", m.PageText);
            StringAssert.DoesNotContain("이 장은 지워져 있다", m.PageText);
            Assert.IsTrue(m.Press("chronicle")); Assert.IsNull(chron);
        }
    }
}
