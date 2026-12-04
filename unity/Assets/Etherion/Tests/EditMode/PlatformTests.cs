using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Etherion.Core.Ai;
using Etherion.Core.Canonical;
using Etherion.Core.Data;
using Etherion.Core.Flow;
using Etherion.Core.State;
using NUnit.Framework;
using UnityEngine;

namespace Etherion.Client.Tests
{
    // 3단계 Task 12: 화면비 · 안전 영역 · 뒤로 차례 · 이어하기
    public class PlatformTests
    {
        static GameData D { get { return DataBundle.Shared; } }

        static List<(string name, Rect r)> Zones(BoardRects L)
        {
            var z = new List<(string, Rect)>();
            for (int i = 0; i < 5; i++) { z.Add(("slotTop" + i, L.slotsTop[i])); z.Add(("slotBot" + i, L.slotsBot[i])); }
            z.Add(("handOpp", L.handOpp)); z.Add(("handMe", L.handMe)); z.Add(("pyreOpp", L.pyreOpp)); z.Add(("pyreMe", L.pyreMe));
            z.Add(("plateOpp", L.plateOpp)); z.Add(("plateMe", L.plateMe)); z.Add(("altarOpp", L.altarOpp)); z.Add(("altarMe", L.altarMe));
            z.Add(("deckOpp", L.deckOpp)); z.Add(("deckMe", L.deckMe)); z.Add(("lifeOpp", L.lifeOpp)); z.Add(("lifeMe", L.lifeMe)); z.Add(("midbar", L.midbar));
            return z;
        }

        // 깃발 명판은 제단 밑으로 들어가게 그린 것(웹 배치 그대로) — 겹쳐도 된다
        static bool Allowed(string a, string b)
        {
            var p = new[] { a, b }.OrderBy(x => x).ToArray();
            return (p[0] == "altarMe" && p[1] == "plateMe") || (p[0] == "altarOpp" && p[1] == "plateOpp");
        }

        static void CheckLayout(Vector2 screen, Rect safe, string tag)
        {
            var fit = ScreenFit.Compute(screen, safe);
            var f = fit.frame;
            Assert.AreEqual(720, f.height, .01, tag);
            Assert.GreaterOrEqual(f.width, ScreenFit.MinW - .01f, tag);
            Assert.GreaterOrEqual(f.x, -.01f, tag); Assert.GreaterOrEqual(f.y, -.01f, tag);
            Assert.LessOrEqual(f.xMax, fit.canvas.x + .01f, tag); Assert.LessOrEqual(f.yMax, fit.canvas.y + .01f, tag);
            // 안전 영역 안(Canvas 단위 · 왼쪽 위 기준)
            float s = fit.scale, sTop = (screen.y - safe.yMax) / s;
            Assert.GreaterOrEqual(f.x, safe.x / s - .01f, tag); Assert.LessOrEqual(f.xMax, safe.xMax / s + .01f, tag);
            Assert.GreaterOrEqual(f.y, sTop - .01f, tag); Assert.LessOrEqual(f.yMax, sTop + safe.height / s + .01f, tag);
            var L = BoardLayout.Compute(f.size);
            var z = Zones(L);
            foreach (var (n, r) in z)
                Assert.IsTrue(r.xMin >= -.5f && r.yMin >= -.5f && r.xMax <= f.width + .5f && r.yMax <= 720.5f, tag + ": " + n + " " + r + " inside " + f.size);
            for (int i = 0; i < z.Count; i++) for (int j = i + 1; j < z.Count; j++)
            {
                if (Allowed(z[i].name, z[j].name)) continue;
                var a = z[i].r; var b = z[j].r;
                bool hit = a.xMin < b.xMax - .5f && b.xMin < a.xMax - .5f && a.yMin < b.yMax - .5f && b.yMin < a.yMax - .5f;
                Assert.IsFalse(hit, tag + ": " + z[i].name + " " + a + " overlaps " + z[j].name + " " + b);
            }
            Assert.IsTrue(L.midbar.Contains(L.readyBox.min) && L.midbar.Contains(L.readyBox.max - Vector2.one), tag + ": ready box in the bar");
            Assert.IsTrue(L.midbar.Contains(L.toolBar.min) && L.midbar.Contains(L.toolBar.max - Vector2.one), tag + ": tools in the bar");
            Assert.IsFalse(L.readyBox.Overlaps(L.toolBar), tag);
        }

        // Review Focus 5: 16:9 · 20:9 · 21:9 · 4:3 · 1:1 — 모든 구역이 화면 안 · 서로 겹치지 않는다
        [Test]
        public void Layout_AspectRatios_NoClip()
        {
            foreach (var (w, h) in new[] { (16, 9), (20, 9), (21, 9), (4, 3), (1, 1), (16, 10), (32, 9) })
                foreach (var px in new[] { 720f, 1080f, 1440f })
                {
                    var scr = new Vector2(px * w / h, px);
                    CheckLayout(scr, new Rect(Vector2.zero, scr), w + ":" + h + "@" + px);
                }
            // 노치(가로 폰 왼쪽 96px · 아래 막대 40px)
            var phone = new Vector2(2400, 1080);
            CheckLayout(phone, new Rect(96, 40, 2400 - 96 * 2, 1080 - 40), "notch");
            var tall = ScreenFit.Compute(new Vector2(1080, 1080), new Rect(0, 0, 1080, 1080));
            Assert.AreEqual(1280, tall.canvas.x, .01); Assert.AreEqual(280, tall.frame.y, .01, "square: board centered with space above and below");
        }

        [Test]
        public void RotateOverlay_ShowsOnPortrait()
        {
            Assert.IsTrue(RotateOverlay.ShouldShow(720, 1600));
            Assert.IsFalse(RotateOverlay.ShouldShow(1600, 720));
            Assert.IsFalse(RotateOverlay.ShouldShow(1000, 1000));
        }

        [Test]
        public void RotateOverlay_DesktopCanDismiss_PhoneCannot()
        {
            PlayerPrefs.DeleteKey(RotateOverlay.PrefOk);
            var go = new GameObject("c", typeof(RectTransform));
            try
            {
                var pc = new RotateOverlay(go.transform, true);
                Assert.IsFalse(pc.Dismissed);
                Assert.IsNotNull(go.transform.Find("Rotate/Ok"), "PC: 세로로 계속하기 단추");
                pc.Dismiss();
                Assert.IsTrue(pc.Dismissed); Assert.IsFalse(pc.Visible);
                Assert.IsTrue(new RotateOverlay(go.transform, true).Dismissed, "PC: 넘긴 것은 다음에도 기억");
                var phone = new RotateOverlay(go.transform, false);
                Assert.IsFalse(phone.Dismissed, "폰: 넘길 수 없다");
            }
            finally { PlayerPrefs.DeleteKey(RotateOverlay.PrefOk); UnityEngine.Object.DestroyImmediate(go); }
        }

        [Test]
        public void WindowSize_FitsMonitor()
        {
            Assert.AreEqual(new Vector2Int(1600, 900), AppBoot.WindowSize(2560, 1440), "넓은 모니터: 1600×900");
            var p = AppBoot.WindowSize(1080, 1920);   // 세로 모니터
            Assert.LessOrEqual(p.x, 1080 * .85f + 1); Assert.Greater(p.x, p.y, "세로 모니터에서도 창은 가로(16:9)");
            var w = AppBoot.WindowSize(1920, 1080);
            Assert.LessOrEqual(w.y, 1080 * .85f + 1);
        }

        [Test]
        public void BackButton_Order()
        {
            var b = new BackButton();
            Assert.AreEqual(BackAct.CloseTop, b.Press(true, true, true, 0), "a window on top closes first");
            Assert.AreEqual(BackAct.Ignore, b.Press(false, true, false, 0), "result screen: ignore");
            Assert.AreEqual(BackAct.AskSurrender, b.Press(false, false, true, 0), "in a match: ask to surrender");
            Assert.AreEqual(BackAct.QuitHint, b.Press(false, false, false, 1000), "start screen: hint first");
            Assert.AreEqual(BackAct.Quit, b.Press(false, false, false, 3400), "again within 2.5s: quit");
            Assert.AreEqual(BackAct.QuitHint, b.Press(false, false, false, 4000));
            Assert.AreEqual(BackAct.QuitHint, b.Press(false, false, false, 6600), "too late: hint again");
        }

        sealed class FakeMain
        {
            readonly BlockingCollection<Action> q = new BlockingCollection<Action>();
            public void Post(Action a) { q.Add(a); }
            public bool PumpOne(int ms = 30000) { Action a; if (!q.TryTake(out a, ms)) return false; a(); return true; }
        }

        static void HumanPrep(MatchSession s, System.Random rnd)
        {
            s.Act((m, p) => { foreach (var it in p.hand.ToList()) if (MatchFlow.ActCrystal(m, p, it.uid)) return true; return false; });
            for (int guard = 0; guard < 12; guard++)
            {
                bool any = false;
                s.Act((m, p) => { foreach (var it in p.hand.ToList()) if (MatchFlow.ActPlace(m, p, it.uid, null)) { any = true; return true; } return false; });
                if (!any) break;
            }
            if (rnd.NextDouble() < .3) s.Act((m, p) => { var h = p.hand.Select(x => x.uid).Reverse().ToList(); MatchFlow.Reorder(m, p, h); return true; });
            s.Ready();
        }

        // 몇 턴 둔 판을 저장(JSON 왕복) → 같은 cfg로 새 판을 열어 기록을 다시 두면 판이 같다
        [Test]
        public void Resume_RebuildsSameState()
        {
            int checkedGames = 0;
            for (long seed = 3; seed <= 6; seed++)
            {
                var g = D.Manifest.groups;
                var meta = new ResumeData { seed = seed, g0 = g[(int)(seed % g.Count)], g1 = g[(int)((seed * 5 + 1) % g.Count)], level = "normal" };
                var fm = new FakeMain(); var rnd = new System.Random((int)seed);
                var s = new MatchSession(D, ResumeStore.Cfg(D, meta), 0, who => new AiNormal(), fm.Post);
                s.Start();
                int stopTurn = 5 + (int)(seed % 4);
                var sw = Stopwatch.StartNew();
                while (true)
                {
                    Assert.Less(sw.ElapsedMilliseconds, 120000);
                    var n = s.Need;
                    if (n.kind == NeedKind.Over) break;
                    if (s.Combat != null)
                    {
                        while (s.Combat.Pending != null && s.Combat.PendingPlayer == 0) s.AnswerCoin(rnd.NextDouble() < .5);
                        s.CombatDone(); continue;
                    }
                    if (s.PendingAiActs != null) { while (s.ApplyNextAiAct()) { } continue; }
                    if (s.AiThinking || s.Paused) { Assert.IsTrue(fm.PumpOne()); continue; }
                    if (n.kind == NeedKind.Mulligan && n.who == 0) { var h = s.M.players[0].hand; s.Mulligan(new List<int> { h[0].uid, h[2].uid }); continue; }
                    if (n.kind == NeedKind.Prep && n.who == 0) { if (s.M.turn >= stopTurn) break; HumanPrep(s, rnd); continue; }
                    Assert.Fail("stuck " + n);
                }
                if (s.Need.kind == NeedKind.Over) continue;
                var data = ResumeStore.From(s.M.cfg, "normal", s.M.vlog, 1000, s.M.turn, s.Need.kind.ToString());
                var back = ResumeStore.FromJson(ResumeStore.ToJson(data), 2000);
                Assert.IsNotNull(back);
                Assert.IsTrue(back.log.Any(e => e.t == "mull") && back.log.Any(e => e.t == "act") && back.log.Any(e => e.t == "ready"));

                var fm2 = new FakeMain();
                var s2 = new MatchSession(D, ResumeStore.Cfg(D, back), 0, who => new AiNormal(), fm2.Post);
                s2.Start();
                var run = new ResumeRunner(s2, ResumeStore.Entries(back), back.turn, back.need);
                sw.Restart();
                while (true)
                {
                    Assert.Less(sw.ElapsedMilliseconds, 120000);
                    if (run.Step()) { if (s2.AiThinking && s2.PendingAiActs == null) Assert.IsTrue(fm2.PumpOne()); continue; }
                    break;
                }
                Assert.IsTrue(run.Live);
                Assert.AreEqual(s.Need, s2.Need, "same seat");
                Assert.AreEqual(Canon.WriteValue(s.M.players), Canon.WriteValue(s2.M.players), "same board (seed " + seed + ")");
                Assert.AreEqual(Canon.Write(s.M), Canon.Write(s2.M), "same match state (seed " + seed + ")");
                Assert.AreEqual(s.M.turn, s2.M.turn);
                Assert.AreEqual(Canon.WriteValue(s.M.vlog), Canon.WriteValue(s2.M.vlog), "the rebuilt record is the same record");
                checkedGames++;
            }
            Assert.Greater(checkedGames, 1);
        }

        [Test]
        public void Resume_ExpiresAfter12h_AndRejectsJunk()
        {
            var d = new ResumeData { seed = 1, g0 = "a", g1 = "b", level = "normal", savedAt = 1000 };
            var js = ResumeStore.ToJson(d);
            Assert.IsNotNull(ResumeStore.FromJson(js, 1000 + (long)ResumeStore.MaxMs));
            Assert.IsNull(ResumeStore.FromJson(js, 1000 + (long)ResumeStore.MaxMs + 1), "older than 12 hours");
            Assert.IsNull(ResumeStore.FromJson("{not json", 2000));
            Assert.IsNull(ResumeStore.FromJson("{}", 2000));
        }
    }
}
