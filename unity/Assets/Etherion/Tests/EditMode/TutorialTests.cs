using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using Etherion.Core.Ai;
using Etherion.Core.Flow;
using Etherion.Core.Js;
using Etherion.Core.State;
using System.Linq;
using Etherion.Core.Data;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Etherion.Client.Tests
{
    // 6단계 Task 11: 튜토리얼(장 목록 · 전투 배우기 열한 쪽 · 1분 만에 알기 · 대기실 둘러보기 — 실제 대기실 · 위 띠 칸) · 소리 창(켜짐/꺼짐 · 음량 슬라이더 · 다시 켜면 그 음량)
    public class TutorialTests
    {
        static GameData D { get { return DataBundle.Shared; } }
        static readonly Vector2 Size = new Vector2(1600, 720);
        static readonly string[] Keys = { FirstGuide.PrefDone, FirstGuide.PrefOff, FirstGuide.PrefTips, FirstGuide.PrefTeach, TutorialScreen.PrefTut, TutorialScreen.PrefSeen, TutorialScreen.PrefIntro, "etherion.pref.bgm", "etherion.pref.sfx", SoundPrefs.BgmVolKey, SoundPrefs.SfxVolKey, SoundPrefs.BgmKeepKey, SoundPrefs.SfxKeepKey };
        readonly Dictionary<string, (bool has, string s, int i)> saved = new Dictionary<string, (bool, string, int)>();
        GameObject host;

        [SetUp]
        public void Up()
        {
            foreach (var k in Keys) { saved[k] = (PlayerPrefs.HasKey(k), PlayerPrefs.GetString(k, null), PlayerPrefs.GetInt(k, int.MinValue)); PlayerPrefs.DeleteKey(k); }
            host = new GameObject("Host", typeof(RectTransform)); ((RectTransform)host.transform).sizeDelta = Size;
        }
        [TearDown]
        public void Down()
        {
            if (host != null) UnityEngine.Object.DestroyImmediate(host);
            foreach (var kv in saved)
            {
                PlayerPrefs.DeleteKey(kv.Key); if (!kv.Value.has) continue;
                if (kv.Value.i != int.MinValue && (kv.Value.s == null || kv.Value.s == "")) PlayerPrefs.SetInt(kv.Key, kv.Value.i); else PlayerPrefs.SetString(kv.Key, kv.Value.s);
            }
        }
        RectTransform Root { get { return (RectTransform)host.transform; } }
        TutorialScreen Make() { return new TutorialScreen(Root, D); }

        [Test]
        public void Menu_Chapters_Progress()
        {
            var t = Make(); bool seen = false; string act = null; t.Seen = () => seen = true; t.Act = a => act = a;
            Assert.IsFalse(TutorialScreen.SeenMenu);
            t.ShowMenu(Size);
            Assert.IsTrue(seen && TutorialScreen.SeenMenu, "처음 열면 tutSeen(위 띠 점 지우기)");
            foreach (var k in new[] { "intro", "tour", "lesson", "practice" }) Assert.IsTrue(t.Has("ch:" + k), k);
            StringAssert.Contains("1분 만에 알기", t.PageText); StringAssert.Contains("연습 대전", t.PageText);
            StringAssert.DoesNotContain("◆ 마침", t.PageText);
            TutorialScreen.Mark("lesson"); t.Draw();
            StringAssert.Contains("◆ 마침", t.PageText); StringAssert.Contains("다시 보기", t.PageText);
            Assert.IsTrue(t.Press("manual")); Assert.AreEqual("manual", act);
            Assert.IsTrue(t.Press("ch:practice")); Assert.AreEqual("practice", act); Assert.IsFalse(t.Open);
            Assert.IsTrue(TutorialScreen.Done("practice"));
            t.ShowMenu(Size); Assert.IsTrue(t.Press("ch:tour")); Assert.AreEqual("tour", act);
            t.ShowMenu(Size); Assert.IsTrue(t.Press("close")); Assert.IsFalse(t.Open);
        }

        [Test]
        public void Lesson_Every_Page()
        {
            var t = Make(); string act = null; t.Act = a => act = a;
            t.ShowMenu(Size); Assert.IsTrue(t.Press("ch:lesson")); Assert.AreEqual("lesson", t.Mode);
            var pages = Reading.Shared.Tutorial["lesson"];
            Assert.AreEqual(11, TutorialScreen.Pages);
            Assert.IsTrue(t.Has("menu") && !t.Has("prev"), "첫 쪽: 목록으로");
            for (int i = 0; i < TutorialScreen.Pages; i++)
            {
                Assert.AreEqual(i, t.Index);
                StringAssert.Contains((string)pages[i]["t"], t.PageText);
                Assert.Greater(t.LessonHeight, 80, "쪽 " + i);
                Assert.AreEqual(TutorialScreen.Pages, t.HotKeys.Count(k => k.StartsWith("pg:")));
                if (i < TutorialScreen.Pages - 1) { Assert.IsFalse(TutorialScreen.Done("lesson")); Assert.IsTrue(t.Press("next")); }
            }
            Assert.IsTrue(TutorialScreen.Done("lesson"), "마지막 쪽을 보면 마침");
            StringAssert.Contains("생명 " + D.RULES.startLife, Reading.Plain((string)pages[0]["blocks"][1]["p"]), "숫자는 게임 상수에서");
            Assert.IsFalse(t.Has("next")); Assert.IsTrue(t.Has("practice") && t.Has("manual"));
            Assert.IsTrue(t.Press("pg:3")); Assert.AreEqual(3, t.Index);
            Assert.IsTrue(t.Press("prev")); Assert.AreEqual(2, t.Index);
            t.ShowLesson(Size, 10); Assert.IsTrue(t.Press("practice")); Assert.AreEqual("practice", act); Assert.IsFalse(t.Open);
        }

        [Test]
        public void Intro_Scenes_Timeline_Close()
        {
            var t = Make(); int started = 0;
            Assert.IsTrue(TutorialScreen.NeedIntro);
            t.ShowIntro(Size, () => started++);
            Assert.AreEqual("intro", t.Mode); Assert.AreEqual(5, TutorialScreen.Scenes);
            StringAssert.Contains("건너뛰고 시작", t.PageText);
            var sc = Reading.Shared.Tutorial["intro"];
            for (int i = 0; i < TutorialScreen.Scenes; i++)
            {
                Assert.AreEqual(i, t.Index);
                StringAssert.Contains((string)sc[i]["t"], t.PageText);
                // 시간표의 모든 단계에서 그려진다 · 자막은 그때 밝아진다
                foreach (JArray st in (JArray)sc[i]["steps"]) { t.SeekIntro((int)st[0] + 1); StringAssert.Contains((string)sc[i]["cap"][0], t.PageText); }
                if (i < TutorialScreen.Scenes - 1) t.Tick(((int)sc[i]["dur"] + 1000) / 1000f);
            }
            Assert.AreEqual(4, t.Index);
            StringAssert.Contains("부서짐", t.PageText); StringAssert.Contains("전투 시작", t.PageText);
            Assert.IsTrue(t.Press("prev")); Assert.AreEqual(3, t.Index);
            Assert.IsTrue(t.Press("sc:4")); Assert.AreEqual(4, t.Index);
            Assert.IsTrue(t.Press("next"));
            Assert.IsFalse(t.Open); Assert.AreEqual(1, started, "마지막 장면에서 전투 시작");
            Assert.IsFalse(TutorialScreen.NeedIntro); Assert.IsTrue(TutorialScreen.Done("intro"));
            // 건너뛰기도 시작으로
            t.ShowIntro(Size, () => started++); Assert.IsTrue(t.Press("skip")); Assert.AreEqual(2, started);
            // 생명 장면: 단계마다 숫자가 줄어 0 · 승리
            t.ShowIntro(Size); Assert.IsTrue(t.Press("sc:2")); t.SeekIntro(6000);
            StringAssert.Contains("승리", t.PageText); StringAssert.Contains((D.RULES.startLife - 10).ToString(), t.PageText);
        }

        [Test]
        public void Intro_Auto_Advances()
        {
            var t = Make(); t.ShowIntro(Size);
            var dur = (int)Reading.Shared.Tutorial["intro"][0]["dur"];
            for (int k = 0; k < 10; k++) t.Tick((dur + 900) / 10000f - 1e-4f);
            Assert.AreEqual(0, t.Index);
            t.Tick(.01f); Assert.AreEqual(1, t.Index, "장면 시간 + 0.9초 뒤 다음 장면");
            t.Press("sc:4");
            t.Tick(60); Assert.AreEqual(4, t.Index, "마지막 장면은 머문다");
        }

        // 실제 대기실 · 위 띠의 칸을 짚는다
        [Test]
        public void Tour_Points_At_Real_Lobby()
        {
            var g = D.Manifest.groups;
            var me = new JObject
            {
                ["id"] = "가람", ["gold"] = 500, ["group"] = g[1], ["owned"] = new JObject { [g[1]] = true },
                ["decks"] = new JObject { [g[1]] = new JObject { ["name"] = "덱", ["cards"] = JObject.FromObject(D.STARTER_DECKS[g[1]].ToDictionary(kv => kv.Key, kv => kv.Value)) } },
                ["stats"] = new JObject { ["w"] = 1, ["l"] = 0 },
            };
            var lobby = new LobbyScreen(Root, D); var bar = new TopBar(Root);
            lobby.Show(Size, me); bar.Show(Size, me, "대기실", true);
            Assert.IsTrue(bar.TutNew, "튜토리얼을 연 적 없으면 점");
            var t = Make();
            t.SpotOf = sel =>
            {
                if (sel == ".tbw-left") return bar.Spot("left");
                if (sel == ".tbw-right") return bar.Spot("right");
                if (sel == ".user-chip.seal") return bar.Spot("seal");
                if (sel == ".tb-shard") return bar.Spot("shard");
                if (sel.StartsWith(".tb-nav[data-nav=")) return bar.Spot("nav:" + sel.Split('"')[1]);
                return lobby.Spot(sel);
            };
            Assert.IsTrue(t.StartTour(Size));
            var tour = Reading.Shared.Tutorial["tour"];
            Assert.AreEqual(((JArray)tour).Count, t.TourCount, "대기실 · 위 띠의 칸이 모두 있다");
            var screen = new Rect(0, 0, Size.x, Size.y);
            for (int i = 0; i < t.TourCount; i++)
            {
                var spot = t.SpotOf(t.TourSel).Value;
                Assert.Greater(spot.width, 20, t.TourSel); Assert.Greater(spot.height, 20, t.TourSel);
                Assert.IsTrue(screen.Contains(spot.center), t.TourSel + " 화면 안");
                Assert.IsTrue(t.HoleRect.Contains(spot.center), t.TourSel + " 구멍");
                Assert.IsFalse(t.TipRect.Overlaps(new Rect(spot.x + 2, spot.y + 2, spot.width - 4, spot.height - 4)) && spot.width < Size.x * .6f, t.TourSel + " 말풍선이 칸을 가리지 않는다");
                Assert.IsTrue(screen.Contains(t.TipRect.min) && screen.Contains(t.TipRect.max), "말풍선 화면 안");
                StringAssert.Contains((string)tour[i]["t"], t.PageText);
                StringAssert.Contains((i + 1) + " / " + t.TourCount, t.PageText);
                if (i == t.TourCount - 1) StringAssert.Contains("다 봤어요", t.PageText);
                Assert.IsTrue(t.Press("next"));
            }
            Assert.IsTrue(TutorialScreen.Done("tour")); Assert.AreEqual("menu", t.Mode, "다 보면 목록으로");
            bar.Show(Size, me, "대기실", true); Assert.IsFalse(bar.TutNew);
            // 칸이 없으면 건너뛴다
            t.SpotOf = sel => sel == ".chat" ? lobby.Spot(sel) : null;
            Assert.IsTrue(t.StartTour(Size)); Assert.AreEqual(1, t.TourCount);
            Assert.IsTrue(t.Press("end")); Assert.IsFalse(t.Open);
        }

        // 판의 첫 판 안내 차례(js/game.js Guide.steps) — 첫 준비: 에테르 → (처음 안내) → 핸드 → … → 준비 완료, 다음 준비엔 본 것 빼고, 끝나면 처음 안내만
        sealed class FakeMain
        {
            readonly BlockingCollection<Action> q = new BlockingCollection<Action>();
            public void Post(Action a) { q.Add(a); }
            public bool PumpOne(int ms = 30000) { Action a; if (!q.TryTake(out a, ms)) return false; a(); return true; }
        }
        [Test]
        public void FirstGuide_Steps_Order()
        {
            FirstGuide.ResetForPractice();
            var g = D.Manifest.groups;
            SideCfg Sd(string name, string grp, bool ai) => new SideCfg { name = name, group = grp, cards = JsonCopy.IntMap(D.STARTER_DECKS[grp]), isAI = ai, ai = ai ? JsNullable<string>.Of("normal") : JsNullable<string>.Null };
            var fm = new FakeMain();
            var s = new MatchSession(D, new MatchCfg { mode = "ai", speed = 1, seed = 11, verify = true, p0 = Sd("나", g[0], false), p1 = Sd("상대", g[2], true) }, 0, who => new AiNormal(), fm.Post);
            s.Start();
            void ToMyPrep()
            {
                for (int i = 0; i < 4000; i++)
                {
                    var n = s.Need;
                    if (n.kind == NeedKind.Prep && n.who == 0 && s.Combat == null && !s.AiThinking && s.PendingAiActs == null) return;
                    if (n.kind == NeedKind.Mulligan && n.who == 0) { s.Mulligan(new List<int>()); continue; }
                    if (s.Combat != null) { s.CombatDone(); continue; }
                    if (s.PendingAiActs != null) { s.ApplyNextAiAct(); continue; }
                    Assert.IsTrue(fm.PumpOne(), "판이 멈췄다 " + n.kind);
                }
                Assert.Fail("내 준비가 오지 않았다");
            }
            var gd = FirstGuide.Shared;
            List<string> Run()
            {
                var m = s.M; var keys = new List<string>();
                gd.Maybe(m, m.players[0], false);
                while (gd.Cur != null) { keys.Add(gd.Cur.key); Assert.IsFalse(string.IsNullOrEmpty(gd.Cur.text)); gd.Next(m); }
                return keys;
            }
            ToMyPrep();
            var first = Run(); var phase1 = s.M.phase;
            Assert.AreEqual("ether", first[0], string.Join(",", first));
            Assert.IsTrue(first.Contains("hand")); Assert.AreEqual("ready", first.Last());
            if (phase1 == "defPrep") Assert.IsTrue(first.Contains("tDef")); else Assert.IsTrue(first.Contains("tAtk"));
            Assert.IsTrue(FirstGuide.TipSeen(phase1 == "defPrep" ? "tDef" : "tAtk"), "처음 안내는 본 것으로 남는다");
            s.Ready();
            ToMyPrep();
            var second = Run();
            Assert.IsFalse(second.Contains("ether") || second.Contains("hand") || second.Contains("ready"), string.Join(",", second));
            Assert.IsFalse(second.Contains(phase1 == "defPrep" ? "tDef" : "tAtk"), "같은 처음 안내는 두 번 없음");
            Assert.IsTrue(!FirstGuide.On || phase1 == s.M.phase, "방어 턴까지 보면 첫 판 안내 끝(guideDone)");
            // 안내 끄기: 첫 판 안내 · 처음 안내 · 손짓 모두
            gd.Off(); Assert.IsFalse(FirstGuide.On); Assert.IsFalse(FirstGuide.TipsOn); Assert.IsFalse(FirstGuide.HintOn);
            s.Ready(); ToMyPrep(); Assert.AreEqual(0, Run().Count);
            FirstGuide.ResetForPractice(); Assert.IsTrue(FirstGuide.On && FirstGuide.HintOn);
        }

        [Test]
        public void SoundPanel_Toggle_Volume()
        {
            var bar = new TopBar(Root); bar.Show(Size, null, "대기실", true);
            var p = new SoundPanel(Root, D); int changed = 0; p.Changed = () => changed++;
            p.Show(Size, bar.SoundRect);
            Assert.IsTrue(p.BoxRect.y > bar.SoundRect.yMax, "단추 아래");
            Assert.AreEqual("mid", Bgm.Level); Assert.AreEqual(63, SoundPrefs.BgmSlider(), "mid .5 / 최대 .8"); Assert.AreEqual(100, SoundPrefs.SfxSlider());
            StringAssert.Contains("배경음", p.PanelText); StringAssert.Contains("효과음", p.PanelText); StringAssert.Contains("63", p.PanelText);
            // 슬라이더 끌기
            var tr = p.Track("bgm");
            p.Pointer(new PointerFrame { any = true, down = true, held = true, at = new Vector2(tr.x + tr.width * .3f, tr.center.y) });
            Assert.IsTrue(p.Dragging); Assert.AreEqual("user", Bgm.Level); Assert.AreEqual(30, SoundPrefs.BgmVol);
            p.Pointer(new PointerFrame { any = true, held = true, at = new Vector2(tr.x + tr.width * .45f, tr.center.y) });
            p.Pointer(new PointerFrame { any = true, up = true, at = new Vector2(tr.x + tr.width * .45f, tr.center.y) });
            Assert.IsFalse(p.Dragging); Assert.AreEqual(45, SoundPrefs.BgmVol); Assert.AreEqual(45, SoundPrefs.BgmSlider());
            Assert.AreEqual(.45f * BgmPicker.MaxV, SoundPrefs.BgmUser, 1e-4);
            // 0이면 끔 → 켜면 그 음량
            p.SetVolume("bgm", 0); Assert.AreEqual("off", Bgm.Level); StringAssert.Contains("꺼짐", p.PanelText);
            Assert.IsTrue(p.Press("tog:bgm")); Assert.AreEqual("user", Bgm.Level); Assert.AreEqual(45, SoundPrefs.BgmSlider());
            // 효과음: 끄기 · 켜기 · 음량 → 크기
            Assert.IsTrue(p.Press("tog:sfx")); Assert.AreEqual("off", Sfx.Level); Assert.AreEqual(0, SfxPicker.Volume(Sfx.Level, 1));
            Assert.IsTrue(p.Press("tog:sfx")); Assert.AreEqual("mid", Sfx.Level);
            p.SetVolume("sfx", 50); Assert.AreEqual("user", Sfx.Level); Assert.AreEqual(.5f * SfxPicker.Master, SfxPicker.Volume(Sfx.Level, 1), 1e-4);
            Assert.IsFalse(SoundPrefs.AllOff);
            Bgm.Toggle(); Sfx.Toggle(); Assert.IsTrue(SoundPrefs.AllOff, "M · N 키도 같은 길");
            Bgm.Toggle(); Assert.AreEqual("user", Bgm.Level, "다시 켜면 슬라이더 음량");
            Assert.Greater(changed, 3);
            p.Hide(); Assert.IsFalse(p.Open);
        }
    }
}
