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
    }
}
