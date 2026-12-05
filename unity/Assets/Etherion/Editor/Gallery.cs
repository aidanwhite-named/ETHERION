using System.Collections.Generic;
using System.IO;
using System.Linq;
using Etherion.Client;
using Etherion.Core.Ai;
using Etherion.Core.Combat;
using Etherion.Core.Data;
using Etherion.Core.Flow;
using Etherion.Core.Js;
using Etherion.Core.State;
using UnityEditor;
using UnityEditor.SceneManagement;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Etherion.EditorTools
{
    // 카드 견본 그림(3단계 Task 5 확인용): 깃발마다 유닛 · 마법 · 아이템, 판 위 전장 유닛(수치 상태) · 숨은 상대 마법 · 낼 수 있는 핸드 · 크게 보기를
    //   1600×720 한 장에 그려 PNG로. 쓰는 법(그래픽이 있는 배치 모드 — -nographics 빼고):
    //   Unity -batchmode -projectPath unity -executeMethod Etherion.EditorTools.Gallery.Capture -etherionOut <png> -quit
    public static class Gallery
    {
        public static void Capture()
        {
            var args = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(args, "-etherionOut");
            string outPath = i >= 0 && i + 1 < args.Length ? args[i + 1] : Path.Combine(Application.dataPath, "..", "Builds", "gallery.png");
            Render(outPath);
        }

        [MenuItem("Etherion/카드 견본 그림")]
        public static void Menu() { Render(Path.Combine(Application.dataPath, "..", "Builds", "gallery.png")); }

        static void Render(string outPath)
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            const int W = 1600, H = 720;
            var camGo = new GameObject("Cam");
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Theme.Night; cam.orthographic = true;
            var rtex = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rtex;

            var canvasGo = new GameObject("Canvas", typeof(Canvas), typeof(CanvasScaler));
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = cam; canvas.planeDistance = 5;
            var sc = canvasGo.GetComponent<CanvasScaler>();
            sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; sc.referenceResolution = new Vector2(W, H); sc.matchWidthOrHeight = 1;
            var root = (RectTransform)canvasGo.transform;

            var D = DataBundle.Shared;
            var views = new List<(CardView v, Vector2 pos)>();
            CardView Put(CardFace f, CardSize size, float w, float x, float y)
            {
                var v = CardView.Create(root, size);
                var r = (RectTransform)v.transform;
                r.anchorMin = r.anchorMax = new Vector2(0, 1); r.pivot = new Vector2(0, 1);
                v.Bind(f); v.SetWidth(w);
                r.anchoredPosition = new Vector2(x, -y);
                return v;
            }

            // 1줄: 깃발마다 유닛 하나(그림 있는 것, 레벨 높은 것)
            float x = 12;
            foreach (var g in D.Manifest.groups)
            {
                var c = D.CARD_LIST.Where(z => z.group == g && z.type == "unit" && ArtLib.CardArt(z.id) != null).OrderByDescending(z => z.lv).ThenBy(z => z.id).FirstOrDefault();
                if (c == null) continue;
                Put(CardFace.Of(D, c), CardSize.Hand, 112, x, 12); x += 120;
            }
            // 마법 셋 · 아이템 둘
            foreach (var t in new[] { "atk", "def", "any" })
            {
                var c = D.CARD_LIST.FirstOrDefault(z => z.type == t && ArtLib.CardArt(z.id) != null && D.KW.SPELL_BRIEF != null && D.KW.SPELL_BRIEF.ContainsKey(z.id));
                if (c != null) { Put(CardFace.Of(D, c), CardSize.Hand, 112, x, 12); x += 120; }
            }

            // 2줄: 판 위 — 컴퓨터끼리 몇 턴 돈 판의 전장(0번 기준으로 봄)
            Match snap = null; int turnSeen = 0;
            var cfg = Cfg(D, 3);
            Headless.Play(D, cfg, new AiNormal(), new AiNormal(), (m, ev) =>
            {
                if (ev.t != "ai" || snap != null || ev.who != 1) return;
                bool hurt = m.players.Any(p => p.field.Any(u => u != null && Engine.IsUnit(D, u) && u.t != null && Engine.HpLeft(u) < u.t.h));
                bool spell = m.players[1].field.Any(u => u != null && !Engine.IsUnit(D, u));
                if ((hurt && spell) || m.turn >= 9) { snap = m.CloneLive(() => 0.5); turnSeen = m.turn; }
            });
            if (snap != null)
            {
                x = 12;
                foreach (var pi in new[] { 1, 0 })
                {
                    foreach (var u in snap.players[pi].field)
                    {
                        if (u == null) continue;
                        Put(CardFace.Of(snap, u, 0, CardSize.Field), CardSize.Field, 104, x, 200 + (pi == 0 ? 0 : 0)); x += 110;
                        if (x > 1050) break;
                    }
                    x += 20;
                }
                // 핸드(0번): 낼 수 있음 고리
                x = 12;
                foreach (var it in snap.players[0].hand.Take(6))
                {
                    var f = CardFace.Of(snap, it, 0, CardSize.Hand);
                    f.playable = f.playable || it == snap.players[0].hand[0];   // 견본: 첫 장은 고리를 보이게
                    Put(f, CardSize.Hand, 112, x, 360); x += 122;
                }
            }
            // 크게 보기
            var zc = D.CARD_LIST.Where(z => z.type == "unit" && z.gift != null && ArtLib.CardArt(z.id) != null).OrderByDescending(z => z.lv).First();
            Put(CardFace.Of(D, zc), CardSize.Zoom, 300, 1280, 160);

            Canvas.ForceUpdateCanvases();
            cam.Render();
            Canvas.ForceUpdateCanvases();
            cam.Render();
            RenderTexture.active = rtex;
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply();
            RenderTexture.active = null;
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPath)));
            File.WriteAllBytes(outPath, tex.EncodeToPNG());
            Debug.Log("gallery: " + Path.GetFullPath(outPath) + " (turn " + turnSeen + ")");
        }

        // 전장 견본(Task 6): 컴퓨터끼리 몇 턴 돈 판을 BoardView로 — 폭 1600 · 1280(높이 720)
        //   Unity -batchmode -projectPath unity -executeMethod Etherion.EditorTools.Gallery.CaptureBoard -etherionOut <폴더> -quit
        public static void CaptureBoard()
        {
            var args = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(args, "-etherionOut");
            string dir = i >= 0 && i + 1 < args.Length ? args[i + 1] : Path.Combine(Application.dataPath, "..", "Builds");
            var D = DataBundle.Shared;
            Match snap = null;
            Headless.Play(D, Cfg(D, 5), new AiNormal(), new AiNormal(), (m, ev) =>
            {
                if (ev.t != "ai" || snap != null || ev.who != 1 || m.turn < 5) return;
                if (m.players.Sum(p => p.field.Count(u => u != null)) >= 4) snap = m.CloneLive(() => 0.5);
            });
            foreach (var w in new[] { 1600, 1280 })
                Shot(Path.Combine(dir, "board_" + w + ".png"), w, 720, root => BoardView.Create(root).Render(snap, 0));
        }

        // 입력 견본(Task 7): 사람 대 컴퓨터 판의 내 첫 준비 — 고르기 · 끄는 중 · 준비 완료 확인 창
        //   Unity -batchmode -projectPath unity -executeMethod Etherion.EditorTools.Gallery.CapturePrep -etherionOut <폴더> -quit
        public static void CapturePrep()
        {
            var args = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(args, "-etherionOut");
            string dir = i >= 0 && i + 1 < args.Length ? args[i + 1] : Path.Combine(Application.dataPath, "..", "Builds");
            var D = DataBundle.Shared;
            var q = new System.Collections.Concurrent.BlockingCollection<System.Action>();
            var cfg = Cfg(D, 4);
            cfg.p0.isAI = false; cfg.p0.ai = JsNullable<string>.Null; cfg.p0.name = "나"; cfg.p1.name = "상대";
            var s = new MatchSession(D, cfg, 0, w => new AiNormal(), q.Add);
            s.Start();
            while (!(s.Need.kind == NeedKind.Prep && s.Need.who == 0 && !s.AiThinking && s.PendingAiActs == null && s.Combat == null))
            {
                if (s.Need.kind == NeedKind.Mulligan && s.Need.who == 0) { s.Mulligan(new List<int>()); continue; }
                if (s.Combat != null) { while (s.Combat.Pending != null && s.Combat.PendingPlayer == 0) s.AnswerCoin(false); s.CombatDone(); continue; }
                if (s.PendingAiActs != null) { while (s.ApplyNextAiAct()) { } continue; }
                System.Action a; if (q.TryTake(out a, 30000)) a(); else throw new System.Exception("no think result");
            }
            var me = s.M.players[0];
            foreach (var step in new[] { "select", "drag", "ask" })
                Shot(Path.Combine(dir, "prep_" + step + ".png"), 1600, 720, root =>
                {
                    var b = BoardView.Create(root);
                    var pi = PrepInput.Attach(b, s);
                    pi.Refresh();
                    Rect home;
                    var c0 = me.hand[1];
                    b.HomeOf(c0.uid, out home);
                    if (step == "select") { pi.PointerDown(home.center, false); pi.PointerUp(home.center); }
                    if (step == "drag")
                    {
                        pi.ShowToast(InputRules.MsgNeedEmpty);
                        pi.PointerDown(home.center, false);
                        pi.PointerMove(home.center + new Vector2(10, -10));
                        pi.PointerMove(new Vector2(b.Layout.slotsBot[1].center.x + 30, b.Layout.slotsBot[1].center.y + 20));
                    }
                    if (step == "ask") { pi.Tick(1); pi.Key("enter"); }
                });
        }

        // 6단계 Task 11: 판의 첫 판 안내 — 에테르(빛나는 구슬 · 결정화 손짓) · 핸드 · 처음 안내 · 결정화 뒤 "Lv N"
        public static void CaptureGuide()
        {
            string dir = OutDir(); var D = DataBundle.Shared;
            var q = new System.Collections.Concurrent.BlockingCollection<System.Action>();
            var cfg = Cfg(D, 4);
            cfg.p0.isAI = false; cfg.p0.ai = JsNullable<string>.Null; cfg.p0.name = "나"; cfg.p1.name = "상대";
            var s = new MatchSession(D, cfg, 0, w => new AiNormal(), q.Add);
            s.Start();
            while (!(s.Need.kind == NeedKind.Prep && s.Need.who == 0 && !s.AiThinking && s.PendingAiActs == null && s.Combat == null))
            {
                if (s.Need.kind == NeedKind.Mulligan && s.Need.who == 0) { s.Mulligan(new List<int>()); continue; }
                if (s.Combat != null) { while (s.Combat.Pending != null && s.Combat.PendingPlayer == 0) s.AnswerCoin(false); s.CombatDone(); continue; }
                if (s.PendingAiActs != null) { while (s.ApplyNextAiAct()) { } continue; }
                System.Action a; if (q.TryTake(out a, 30000)) a(); else throw new System.Exception("no think result");
            }
            var keys = new[] { FirstGuide.PrefDone, FirstGuide.PrefOff, FirstGuide.PrefTips, FirstGuide.PrefTeach };
            var keep = keys.ToDictionary(k => k, k => PlayerPrefs.HasKey(k) ? (PlayerPrefs.GetString(k, null) ?? "") + "|" + PlayerPrefs.GetInt(k, int.MinValue) : null);
            Rect Target(BoardRects L, string t)
            {
                switch (t)
                {
                    case "crys": return L.altarMe; case "hand": return L.handMe; case "slot0": return L.slotsBot[0]; case "ready": return L.readyBox; case "lifeFoe": return L.lifeOpp;
                    case "slots": return Rect.MinMaxRect(L.slotsBot.Min(r => r.xMin), L.slotsBot.Min(r => r.yMin), L.slotsBot.Max(r => r.xMax), L.slotsBot.Max(r => r.yMax));
                }
                return L.midbar;
            }
            void Balloon(RectTransform root, int skip, bool level)
            {
                FirstGuide.ResetForPractice();
                var b = BoardView.Create(root); var pi = PrepInput.Attach(b, s); pi.Refresh();
                var m = s.M; var me = m.players[0];
                var g = FirstGuide.Shared; g.Maybe(m, me, false);
                for (int i = 0; i < skip && g.Cur != null; i++) g.Next(m);
                var v = new GuideView(b.OverLayer);
                if (g.Cur != null) v.Show(g.Cur, Target(b.Layout, g.Cur.target), b.Layout.canvas, g.Left > 0);
                if (skip == 0) { var h = b.Layout.handMe; v.Ghost(new Rect(h.x + 6, h.y, h.height * .72f, h.height), b.Layout.altarMe); v.Tick(.75f); }
                if (level) { v.Show(null, default, b.Layout.canvas, false); v.LevelUp(3, b.Layout.altarMe); v.Tick(.2f); }
                v.Tick(.05f);
            }
            try
            {
                Shot(Path.Combine(dir, "guide_ether.png"), 1600, 720, root => Balloon(root, 0, false));
                Shot(Path.Combine(dir, "guide_tip.png"), 1600, 720, root => Balloon(root, 1, false));
                Shot(Path.Combine(dir, "guide_hand.png"), 1600, 720, root => Balloon(root, 2, false));
                Shot(Path.Combine(dir, "guide_level.png"), 1600, 720, root => Balloon(root, 99, true));
            }
            finally
            {
                foreach (var kv in keep)
                {
                    PlayerPrefs.DeleteKey(kv.Key); if (kv.Value == null) continue;
                    var parts = kv.Value.Split('|'); int n = int.Parse(parts[1]);
                    if (parts[0] == "" && n != int.MinValue) PlayerPrefs.SetInt(kv.Key, n); else PlayerPrefs.SetString(kv.Key, parts[0]);
                }
            }
        }

        // 흐름 견본(Task 8): 시작 화면 · 멀리건 · 단계 띠 · 결과 창
        //   Unity -batchmode -projectPath unity -executeMethod Etherion.EditorTools.Gallery.CaptureFlow -etherionOut <폴더> -quit
        public static void CaptureFlow()
        {
            var args = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(args, "-etherionOut");
            string dir = i >= 0 && i + 1 < args.Length ? args[i + 1] : Path.Combine(Application.dataPath, "..", "Builds");
            var D = DataBundle.Shared;
            var size = GSize;
            Shot(Path.Combine(dir, "flow_start.png"), 1600, 720, root => new StartScreen(root, D).Show(size));
            var q = new System.Collections.Concurrent.BlockingCollection<System.Action>();
            var cfg = Cfg(D, 4);
            cfg.p0.isAI = false; cfg.p0.ai = JsNullable<string>.Null; cfg.p0.name = "나"; cfg.p1.name = "상대";
            var s = new MatchSession(D, cfg, 0, w => new AiNormal(), q.Add);
            s.Start();
            Shot(Path.Combine(dir, "flow_mulligan.png"), 1600, 720, root =>
            {
                var b = BoardView.Create(root); b.Render(s.M, 0);
                var mp = new MulliganPanel(root); mp.Show(s.M, s.M.players[0], size);
                mp.Toggle(s.M.players[0].hand[1].uid); mp.Tick(8, true);
            });
            s.Mulligan(new List<int>());
            Shot(Path.Combine(dir, "flow_banner.png"), 1600, 720, root =>
            {
                var b = BoardView.Create(root); b.Render(s.M, 0);
                var pb = new PhaseBanner(b.OverLayer);
                var m2 = s.M.CloneLive(() => .5); m2.turn = 3; m2.attacker = 0; m2.phase = "atkPrep";
                pb.Show(BannerText.For(m2, 0).Value, size, Pace.BannerBase); pb.Tick(.5f);
            });
            Shot(Path.Combine(dir, "flow_result.png"), 1600, 720, root =>
            {
                var b = BoardView.Create(root); b.Render(s.M, 0);
                var m2 = s.M.CloneLive(() => .5); m2.winner = 0; m2.reason = "상대의 생명이 0이 되었습니다.";
                new ResultPanel(root).Show(m2, 0, size);
            });
        }

        // 3단계 Task 9: 전투 재생 한가운데(공격이 맞는 순간) — 컴퓨터끼리 판을 턴 5 이후 첫 전투까지 돌린다
        //   Unity -batchmode -projectPath unity -executeMethod Etherion.EditorTools.Gallery.CaptureCombat -etherionOut <폴더> -quit
        public static void CaptureCombat()
        {
            var args = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(args, "-etherionOut");
            string dir = i >= 0 && i + 1 < args.Length ? args[i + 1] : Path.Combine(Application.dataPath, "..", "Builds");
            var D = DataBundle.Shared;
            var q = new System.Collections.Concurrent.BlockingCollection<System.Action>();
            var s = new MatchSession(D, Cfg(D, 4), -1, w => new AiNormal(), q.Add, aiReflips: false);
            s.Start();
            int shots = 0;
            while (s.Need.kind != NeedKind.Over && shots < 2)
            {
                if (s.Combat != null)
                {
                    if (s.M.turn < 5 || !s.Combat.Steps.Any(st => st.fx != null && st.fx.act != null && st.fx.tgt != null)) { s.CombatDone(); continue; }
                    var run = s.Combat; int n = shots;
                    Shot(Path.Combine(dir, "combat_" + n + ".png"), 1600, 720, root =>
                    {
                        var b = BoardView.Create(root);
                        CombatPlayer pl = null;
                        pl = new CombatPlayer(s, b, () => b.Render(pl.View ?? s.M, 0));
                        pl.Play(run);
                        int seen = 0, guard = 0;
                        // n번째 공격 걸음이 시작된 뒤 0.3초(돌진이 닿고 글이 떠오른 때)
                        while (pl.Playing && guard++ < 20000)
                        {
                            int before = pl.StepsPlayed;
                            pl.Tick(.02f);
                            if (pl.StepsPlayed != before && pl.LastStep.fx != null && pl.LastStep.fx.act != null && pl.LastStep.fx.tgt != null && seen++ == n)
                            {
                                for (int k = 0; k < 15; k++) pl.Tick(.02f);
                                break;
                            }
                        }
                    });
                    shots++;
                    s.CombatDone();
                    continue;
                }
                if (s.PendingAiActs != null) { while (s.ApplyNextAiAct()) { } continue; }
                if (s.AiThinking) { System.Action a; if (q.TryTake(out a, 30000)) a(); continue; }
                break;
            }
        }

        // 3단계 Task 10: 코인 창 견본 — 도는 중 · 고르기(내가 다시 굴릴 코인) · 다시 굴린 결과 · 마법 코인
        //   Unity -batchmode -projectPath unity -executeMethod Etherion.EditorTools.Gallery.CaptureCoin -etherionOut <폴더> -quit
        sealed class ShotHost : ICoinHost
        {
            public bool Reflip(int side, int gi) { return true; }
            public void Skip(int side) { }
            public int CpuPick(int side, out bool heads) { heads = true; return 0; }
        }

        public static void CaptureCoin()
        {
            var args = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(args, "-etherionOut");
            string dir = i >= 0 && i + 1 < args.Length ? args[i + 1] : Path.Combine(Application.dataPath, "..", "Builds");
            var D = DataBundle.Shared;
            var s = new MatchSession(D, Cfg(D, 4), -1, w => new AiNormal(), a => { }, aiReflips: false);
            s.Start();
            System.Func<CoinFlow> make = () =>
            {
                CoinGroup G(int g, bool h, string st, int v) { return new CoinGroup { g = g, heads = h, p = .5, parts = new List<CoinPart> { new CoinPart { st = st, v = v } } }; }
                var a = new CoinSideIn { who = "a", p = 0, human = true, name = "나", unit = "가시숲 맨드레이크", canReflip = true, ether = 2, groups = new List<CoinGroup> { G(0, false, "a", 2), G(1, true, "h", 1) } };
                var d = new CoinSideIn { who = "d", p = 1, human = false, name = "상대", unit = "고목 거목", canReflip = true, ether = 1, groups = new List<CoinGroup> { G(0, false, "d", 1) } };
                return new CoinFlow(a, d, 0, new ShotHost(), 1, rand: () => .3);
            };
            System.Action<string, System.Action<CoinFlow>> shot = (name, drive) => Shot(Path.Combine(dir, name), 1600, 720, root =>
            {
                var b = BoardView.Create(root); b.Render(s.M, 0);
                var p = new CoinClashPanel(root); var f = make(); p.Show(f, new Vector2(1600, 720));
                drive(f); p.Tick(.6f);
            });
            // 4단계 Task 6: 봉인 뒤 창을 0.02초씩 굴려 내려앉는 쿵 · 앞면 금빛 · 뒷면 연기 · 다시 던지기 줄기를 찍는다
            foreach (var (name, secs, reflip) in new[] { ("coin_fx_air", .35f, false), ("coin_fx_slam", .62f, false), ("coin_fx_after", .9f, false), ("coin_fx_reflip", .25f, true) })
            {
                Random.InitState(7);
                Shot(Path.Combine(dir, name + ".png"), 1600, 720, root =>
                {
                    var b = BoardView.Create(root); b.Render(s.M, 0);
                    var p = new CoinClashPanel(root); var f = make(); p.Show(f, new Vector2(1600, 720));
                    for (int q = 0; q < 23; q++) p.Tick(.02f);
                    f.KeySeal();
                    if (reflip) { for (int q = 0; q < 100; q++) p.Tick(.02f); f.KeyReflip(); }
                    for (float tt = 0; tt < secs; tt += .02f) p.Tick(.02f);
                });
            }
            shot("coin_spin.png", f => { f.Tick(230); });
            shot("coin_decide.png", f => { f.Tick(450); f.KeySeal(); f.Tick(900); });
            shot("coin_pick.png", f => { f.Tick(450); f.KeySeal(); f.Tick(2000); });
            shot("coin_result.png", f => { f.Tick(450); f.KeySeal(); f.Tick(2000); f.KeyReflip(); f.Tick(1300); });
            Shot(Path.Combine(dir, "coin_spell.png"), 1600, 720, root =>
            {
                var b = BoardView.Create(root); b.Render(s.M, 0);
                var sp = new SpellCoinPanel(root);
                sp.Show(new FxSpellCoin { uid = 0, id = null, sets = new List<FxSpellCoinSet> { new FxSpellCoinSet { label = "피해", v = 2, faces = new List<bool> { true, false, true } } } }, "불꽃 화살", 1, new Vector2(1600, 720));
                for (int k = 0; k < 40; k++) sp.Tick(.05f);
            });
        }

        // 4단계 Task 1: 연출 바탕 견본 — 빛 · 고리 · 룬 고리 · 육각 · 터짐 · 불꽃 줄기 · 파편 · 연기 · 베기
        public static void CaptureFxLab()
        {
            var args = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(args, "-etherionOut");
            string dir = i >= 0 && i + 1 < args.Length ? args[i + 1] : Path.Combine(Application.dataPath, "..", "Builds");
            Random.InitState(4);
            Shot(Path.Combine(dir, "fx_lab.png"), 1600, 720, root =>
            {
                var k = new FxKit(root) { Level = FxLevel.Rich };
                var fire = Theme.Element("fire"); var gold = Theme.GoldHi; var water = Theme.Element("water"); var dark = Theme.Element("dark");
                k.Glow(new Vector2(160, 180), fire, 60, 220, .6f); k.Glow(new Vector2(160, 180), Color.white, 30, 90, .4f, 0, FxShape.Core);
                k.Ring(new Vector2(400, 180), gold, 30, 110, .7f); k.Ring(new Vector2(400, 180), Color.white, 20, 70, .5f);
                k.Ring(new Vector2(640, 180), Theme.Element("lightning"), 120, 120, 1.2f, 0, FxShape.RuneRing, 40);
                k.Ring(new Vector2(880, 180), Theme.FxShield, 90, 100, 1f, 0, FxShape.Hex);
                k.Burst(new Vector2(1120, 180), fire, 60, 520, .8f, 14);
                k.Sparks(new Vector2(1360, 180), gold, 40, 900, .5f, 70);
                k.Debris(new Vector2(160, 500), new Color(.16f, .13f, .11f, 1), 30, 500, 1f, 16);
                k.Smoke(new Vector2(400, 500), new Color(.3f, .3f, .35f, .8f), 14, 50, 1.4f, 90);
                k.Streak(new Vector2(640, 500), gold, 360, 60, -14, .6f, 0, FxShape.Slash);
                k.Suck(new Vector2(880, 500), dark, 30, 160, .8f, 16);
                k.Burst(new Vector2(1120, 500), water, 40, 300, 1f, 20, 0, 600, -90, 90);
                k.Glow(new Vector2(1360, 500), Theme.Element("light"), 40, 120, .8f, 0, FxShape.Star);
                k.Tick(.18f);
            });
        }

        static string outOverride;   // CaptureLang: 말마다 하위 폴더
        // PC 화면 견본: 1920×1080 픽셀에 그린다(판 단위 1280×720 — 16:9 PC 창과 같은 배치 · 같은 선명도)
        //   Unity -batchmode -projectPath unity -executeMethod Etherion.EditorTools.Gallery.CapturePc -etherionOut <폴더> -quit
        static bool pcShot;
        static Vector2 GSize { get { return pcShot ? new Vector2(1600, 900) : new Vector2(1600, 720); } }
        public static void CapturePc()
        {
            pcShot = true;
            try
            {
                System.Action[] all = { CaptureLogin, CaptureLobby, CaptureEditor, CaptureShop, CaptureTools, CapturePrep, CaptureFlow };
                foreach (var a in all) { try { a(); } catch (System.Exception e) { Debug.LogException(e); } }
            }
            finally { pcShot = false; }
        }

        static string OutDir()
        {
            if (outOverride != null) return outOverride;
            var args = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(args, "-etherionOut");
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : Path.Combine(Application.dataPath, "..", "Builds");
        }

        // 등급마다 유닛 카드 하나(일반 · 고급 · 레어 · 강화 · 에픽 · 유니크 · 스페셜)
        public static readonly string[] GradeOrder = { "common", "uncommon", "rare", "upgrade", "epic", "unique", "special" };
        public static List<CardDef> UnitsByGrade(GameData D)
        {
            var r = new List<CardDef>();
            foreach (var g in GradeOrder)
            {
                CardDef pick = null;
                foreach (var c in D.CARDS.Select(kv => kv.Value)) if (c.type == "unit" && Grades.GradeOf(D, c) == g && ArtLib.CardArt(c.id) != null) { pick = c; break; }
                if (pick == null) foreach (var c in D.CARDS.Select(kv => kv.Value)) if (c.type == "unit" && Grades.GradeOf(D, c) == g) { pick = c; break; }
                if (pick != null) r.Add(pick);
            }
            return r;
        }

        // 4단계 Task 2: 등급 사다리 — 일곱 등급 카드가 같은 때 내려앉은 모습(닿고 0.08초 · 0.3초)
        public static void CaptureLand()
        {
            var D = DataBundle.Shared; string dir = OutDir();
            var cards = UnitsByGrade(D);
            foreach (var after in new[] { .08f, .3f })
            {
                Random.InitState(11);
                Shot(Path.Combine(dir, "fx_land_" + (int)(after * 100) + ".png"), 1600, 720, root =>
                {
                    var bg = Gfx.Image(root, "Bg", ArtLib.BattleBg(false), new Color(1, 1, 1, .9f)); Gfx.Fill(bg.rectTransform);
                    var fxg = Gfx.Fill(Gfx.Node(root, "G")); var layer = Gfx.Fill(Gfx.Node(root, "Cards")); var over = Gfx.Fill(Gfx.Node(root, "O"));
                    var k = new FxKit(fxg, over) { Level = FxLevel.Rich };
                    float w = 150, h = w * 1.4f, gap = 60, x0 = (1600 - (w * cards.Count + gap * (cards.Count - 1))) / 2;
                    float dur = BoardView.DropT, at = dur * BoardView.DropContact, t = at + after;
                    for (int i = 0; i < cards.Count; i++)
                    {
                        var r = new Rect(x0 + i * (w + gap), 300, w, h);
                        CardFx.Land(k, r, Grades.GradeOf(D, cards[i]), cards[i].el, cards[i].group, at);
                        var v = CardView.Create(layer, CardSize.Field); v.SetWidth(w); v.Bind(CardFace.Of(D, cards[i]));
                        float lift, sx, sy; BoardView.DropPose(Mathf.Clamp01(t / dur), h, out lift, out sx, out sy);
                        var rt = (RectTransform)v.transform;
                        rt.anchorMin = rt.anchorMax = new Vector2(0, 1); rt.pivot = new Vector2(0, 1);
                        rt.anchoredPosition = new Vector2(r.center.x - w * sx / 2, -(r.yMax - h * sy - lift)); rt.localScale = new Vector3(sx, sy, 1);
                        var lab = Gfx.Text(root, "L", Theme.Body, 18, Theme.Grade(Grades.GradeOf(D, cards[i])), TMPro.TextAlignmentOptions.Center);
                        lab.text = Grades.GradeOf(D, cards[i]); Gfx.Place(lab.rectTransform, new Rect(r.x - 20, r.yMax + 40, w + 40, 26));
                    }
                    for (float tt = 0; tt < t; tt += .02f) k.Tick(.02f);
                });
            }
        }

        // 4단계 Task 3: 부서짐 — 일곱 등급 카드가 깨지기 직전 · 0.15초 · 0.45초
        public static void CaptureShatter()
        {
            var D = DataBundle.Shared; string dir = OutDir();
            var cards = UnitsByGrade(D);
            foreach (var t in new[] { .26f, .45f, .75f })
            {
                Random.InitState(5);
                Shot(Path.Combine(dir, "fx_shatter_" + (int)(t * 100) + ".png"), 1600, 720, root =>
                {
                    var bg = Gfx.Image(root, "Bg", ArtLib.BattleBg(false), new Color(1, 1, 1, .9f)); Gfx.Fill(bg.rectTransform);
                    var fxg = Gfx.Fill(Gfx.Node(root, "G")); var over = Gfx.Fill(Gfx.Node(root, "O"));
                    var k = new FxKit(fxg, over) { Level = FxLevel.Rich };
                    float w = 150, h = w * 1.4f, gap = 60, x0 = (1600 - (w * cards.Count + gap * (cards.Count - 1))) / 2;
                    for (int i = 0; i < cards.Count; i++)
                    {
                        var r = new Rect(x0 + i * (w + gap), 260, w, h);
                        CardFx.Shatter(k, r, ArtLib.CardArt(cards[i].id), Grades.GradeOf(D, cards[i]), cards[i].el, cards[i].group, .3f, i == 0);
                    }
                    for (float tt = 0; tt < t; tt += .02f) k.Tick(.02f);
                });
            }
        }

        // 4단계 Task 4: 공격 걸음 하나를 때마다 — 움츠림 · 박힘 직후 · 박힘 0.15초 뒤(쓰러뜨림 걸음이 있으면 그것)
        public static void CaptureAttack()
        {
            string dir = OutDir();
            var D = DataBundle.Shared;
            var q = new System.Collections.Concurrent.BlockingCollection<System.Action>();
            var s = new MatchSession(D, Cfg(D, 4), -1, w => new AiNormal(), q.Add, aiReflips: false);
            s.Start();
            bool done = false;
            while (s.Need.kind != NeedKind.Over && !done)
            {
                if (s.Combat != null)
                {
                    var run = s.Combat;
                    var all = run.Steps.ToList();
                    int pick = all.FindIndex(st => { int tu; return st.fx != null && st.fx.act != null && st.fx.tgt != null && st.fx.thr == null && st.fx.shatter != null && int.TryParse(st.fx.tgt.Value.ToString(), out tu) && st.fx.shatter.Contains(tu); });
                    if (pick < 0 && s.M.turn >= 8) pick = all.FindIndex(st => st.fx != null && st.fx.act != null && st.fx.tgt != null);
                    if (s.M.turn < 3 || pick < 0) { s.CombatDone(); continue; }
                    foreach (var off in new[] { .05f, .2f, .32f })
                    {
                        Random.InitState(3);
                        Shot(Path.Combine(dir, "fx_attack_" + (int)(off * 100) + ".png"), 1600, 720, root =>
                        {
                            var b = BoardView.Create(root);
                            CombatPlayer pl = null;
                            pl = new CombatPlayer(s, b, () => b.Render(pl.View ?? s.M, 0));
                            pl.Play(run);
                            int guard = 0;
                            while (pl.Playing && pl.StepsPlayed <= pick && guard++ < 20000) { pl.Tick(.01f); b.TickFx(.01f); }
                            for (float t = 0; t < off; t += .01f) { pl.Tick(.01f); b.TickFx(.01f); }
                        });
                    }
                    done = true;
                    continue;
                }
                if (s.PendingAiActs != null) { while (s.ApplyNextAiAct()) { } continue; }
                if (s.AiThinking) { System.Action a; if (q.TryTake(out a, 30000)) a(); continue; }
                break;
            }
        }

        // 4단계 Task 5: 마법 — 원소 열 가지 발사체(날아가는 중 · 닿은 순간)와 공개 · 강화 · 약화 · 회복 · 보호막
        public static void CaptureSpell()
        {
            string dir = OutDir();
            string[] els = { "fire", "metal", "lightning", "earth", "forest", "water", "dark", "light", "wind", "steel" };
            System.Func<RectTransform, Rect, Image> card = (root, r) =>
            {
                var im = Gfx.Image(root, "Card", Gfx.Rounded(), new Color(.16f, .18f, .26f, 1));
                Gfx.Place(im.rectTransform, r); return im;
            };
            foreach (var (name, t) in new[] { ("fly", .2f), ("hit", .34f) })
            {
                Random.InitState(5);
                Shot(Path.Combine(dir, "fx_spell_" + name + ".png"), 1600, 720, root =>
                {
                    var under = Gfx.Fill(Gfx.Node(root, "Under")); var cards = Gfx.Fill(Gfx.Node(root, "Cards")); var over = Gfx.Fill(Gfx.Node(root, "Over"));
                    var k = new FxKit(under, over) { Level = FxLevel.Rich };
                    for (int i = 0; i < els.Length; i++)
                    {
                        float cx = 160 + (i % 5) * 320, cy = i < 5 ? 0 : 360;
                        var from = new Rect(cx - 130, cy + 230, 60, 84); var to = new Rect(cx + 40, cy + 60, 80, 112);
                        card(cards, from); card(cards, to);
                        var lab = Gfx.Text(root, "L", Theme.Body, 18, Theme.Element(els[i]), TMPro.TextAlignmentOptions.Center); lab.text = els[i]; Gfx.Place(lab.rectTransform, new Rect(cx - 140, cy + 320, 200, 28));
                        SpellFx.Bolt(k, from.center, to.center, els[i], .3f, to.width);
                        SpellFx.Burst(k, to.center, els[i], to.width, 3, .3f);
                    }
                    for (float tt = 0; tt < t; tt += .02f) k.Tick(.02f);
                });
            }
            Random.InitState(6);
            Shot(Path.Combine(dir, "fx_spell_kinds.png"), 1600, 720, root =>
            {
                var under = Gfx.Fill(Gfx.Node(root, "Under")); var cards = Gfx.Fill(Gfx.Node(root, "Cards")); var over = Gfx.Fill(Gfx.Node(root, "Over"));
                var k = new FxKit(under, over) { Level = FxLevel.Rich };
                string[] names = { "reveal", "buff", "debuff", "heal", "shield" };
                for (int i = 0; i < 5; i++)
                {
                    var r = new Rect(160 + i * 300 - 60, 260, 120, 168);
                    card(cards, r);
                    var lab = Gfx.Text(root, "L", Theme.Body, 20, Theme.GoldHi, TMPro.TextAlignmentOptions.Center); lab.text = names[i]; Gfx.Place(lab.rectTransform, new Rect(r.x, 520, 200, 30));
                    switch (i)
                    {
                        case 0: SpellFx.Reveal(k, r, "fire", 5, .7f); break;
                        case 1: SpellFx.Buff(k, r, "light", 0); break;
                        case 2: SpellFx.Debuff(k, r, 0); break;
                        case 3: SpellFx.Heal(k, r, 0); break;
                        case 4: SpellFx.Shield(k, r, 0); break;
                    }
                }
                for (float tt = 0; tt < .28f; tt += .02f) k.Tick(.02f);
            });
        }

        // 4단계 Task 7: 에테르 유리구슬 — 상대(91) · 나(123) 크기, 0 · 반 · 가득 · 두 자리, 출렁이는 순간
        public static void CaptureOrb()
        {
            string dir = OutDir();
            Shot(Path.Combine(dir, "fx_orb.png"), 1600, 720, root =>
            {
                var cases = new[] { (0, 6), (3, 6), (6, 6), (12, 15), (2, 9) };
                for (int i = 0; i < cases.Length; i++)
                {
                    var top = new EtherAltar(root, "A" + i); top.Set(new Rect(90 + i * 300, 60, 91, 91), cases[i].Item1, cases[i].Item2); top.Orb.Step(.4f);
                    var bot = new EtherAltar(root, "B" + i);
                    if (i == 4) { bot.Set(new Rect(80 + i * 300, 330, 123, 159), 7, 9); bot.Orb.Step(.2f); bot.Set(new Rect(80 + i * 300, 330, 123, 159), 2, 9); bot.Orb.Step(.18f); }
                    else { bot.Set(new Rect(80 + i * 300, 330, 123, 159), cases[i].Item1, cases[i].Item2); bot.Orb.Step(.4f); }
                }
            });
        }

        // 4단계 Task 8: 원소 시연 9 — 원소마다 등급 사다리 착지 · 센 타격 · 마법이 닿는 순간 · 강화/회복/보호막 · 부서짐
        public static readonly float[] DemoTimes = { 1.55f, 2.3f, 4.45f, 5.45f, 6.25f };
        public static void CaptureFxDemo()
        {
            string dir = OutDir(); var D = DataBundle.Shared;
            for (int e = 0; e < FxDemo.Elements.Length; e++)
                foreach (var at in DemoTimes)
                {
                    Random.InitState(9 + e);
                    Shot(Path.Combine(dir, "fx_demo_" + FxDemo.Elements[e] + "_" + (int)(at * 100) + ".png"), 1600, 720, root =>
                    {
                        var demo = new FxDemo(root, D); demo.Kit.Level = FxLevel.Rich;
                        demo.Show(new Vector2(1600, 720), e);
                        demo.RunTo(at);
                    });
                }
        }

        // 6단계 Task 2: 로그인 화면 — 로그인 · 메일 코드 · 새 모험가(깃발 이야기 판) · 서버 닿지 않음
        sealed class HelloOnly : ITransport
        {
            public System.Threading.Tasks.Task<(int, string)> Send(string method, string url, string body, string token)
            {
                return System.Threading.Tasks.Task.FromResult((200, "{\"ok\":true,\"etherion\":true,\"auth\":{\"code\":true,\"pwMin\":8,\"emailRequired\":false}}"));
            }
        }
        public static void CaptureLogin()
        {
            string dir = OutDir(); var D = DataBundle.Shared;
            var net = new Net(new HelloOnly(), "http://gallery");
            System.Threading.Tasks.Task.Run(() => net.Hello()).GetAwaiter().GetResult();
            var size = GSize;
            Shot(Path.Combine(dir, "login_login.png"), 1600, 720, root => { var l = new LoginScreen(root, D); l.Show(size, net); l.Field("liId").Value = "가람"; });
            Shot(Path.Combine(dir, "login_code.png"), 1600, 720, root => { var l = new LoginScreen(root, D); l.Show(size, net); l.Go(LoginScreen.Mode.Code); });
            Shot(Path.Combine(dir, "login_new.png"), 1600, 720, root =>
            {
                var l = new LoginScreen(root, D); l.Show(size, net); l.Go(LoginScreen.Mode.New);
                string a = null, b = null; int i = 0;
                foreach (var kv in D.T.FACTIONS) { if (i == 0) a = kv.Value.groups[0]; if (i == 1) b = kv.Value.groups[2]; i++; }
                l.Tap(l.TileRect(a).center); l.Picks.Toggle();
                l.Tap(l.TileRect(b).center);
                l.AgreeAll(); l.Field("nwId").Value = "새모험가"; l.Go(LoginScreen.Mode.New);
                l.Tap(l.TileRect(b).center);
            });
            Shot(Path.Combine(dir, "login_offline.png"), 1600, 720, root => { var l = new LoginScreen(root, D); l.ShowOffline(size, "https://example.invalid"); });
        }

        // 7단계 Task 1: 말 바꾸기 — en · ja · zh 하위 폴더에 카드 견본 · 대기실 · 덱 조정실 · 상점 · 판 도구 · 설정 그림
        //   Unity -batchmode -projectPath unity -executeMethod Etherion.EditorTools.Gallery.CaptureLang -etherionOut <폴더> -quit
        public static void CaptureLang()
        {
            string baseDir = OutDir();
            try
            {
                foreach (var l in new[] { "en", "ja", "zh" })
                {
                    Lang.Use(l); Theme.ResetFonts();
                    outOverride = Path.Combine(baseDir, l); Directory.CreateDirectory(outOverride);
                    Render(Path.Combine(outOverride, "cards.png"));
                    CaptureLobby(); CaptureEditor(); CaptureShop(); CaptureTools(); CaptureTask12();
                    Debug.Log("CaptureLang " + l + " 글꼴 " + Theme.LangFontName + " · 못 찾은 글 " + Lang.Miss.Count + "\n" + string.Join("\n", Lang.Miss.Take(80)));
                }
            }
            finally { outOverride = null; Lang.Use("ko"); Theme.ResetFonts(); }
        }

        // 7단계 Task 1: 영어로 모든 메뉴 · 판 견본을 그려 번역이 덜 된 글을 모음 → <폴더>/left.json (보충 사전 만들 때)
        //   Unity -batchmode -projectPath unity -executeMethod Etherion.EditorTools.Gallery.CaptureMiss -etherionOut <폴더> -quit
        public static void CaptureMiss()
        {
            string baseDir = OutDir();
            Lang.Use("en"); Theme.ResetFonts(); Lang.Left = new HashSet<string>();
            outOverride = Path.Combine(baseDir, "shots"); Directory.CreateDirectory(outOverride);
            try
            {
                System.Action[] all = { () => Render(Path.Combine(outOverride, "cards.png")), CapturePrep, CaptureGuide, CaptureFlow, CaptureCoin, CaptureLogin, CaptureLobby, CaptureEditor, CaptureShop, CaptureForge,
                    CaptureTrade, CaptureJournal, CaptureArcade, CaptureTools, CaptureReward, CaptureMap, CaptureTutorial, CaptureTask12, CaptureVault, CaptureBooks, CaptureRooms, CaptureTrial };
                foreach (var a in all) { try { a(); } catch (System.Exception e) { Debug.LogException(e); } }
                File.WriteAllText(Path.Combine(baseDir, "left.json"), new JArray(Lang.Left.OrderBy(x => x, System.StringComparer.Ordinal)).ToString());
                Debug.Log("CaptureMiss: 남은 글 " + Lang.Left.Count);
            }
            finally { outOverride = null; Lang.Left = null; Lang.Use("ko"); Theme.ResetFonts(); }
        }

        // 6단계 Task 3: 타이틀 · 대기실(덱 · 전적 탭 · 채팅 · 공지) · 컴퓨터와 대전 창
        public static void CaptureLobby()
        {
            string dir = OutDir(); var D = DataBundle.Shared;
            var g = D.Manifest.groups;
            var deck = new Newtonsoft.Json.Linq.JObject(); foreach (var kv in D.STARTER_DECKS[g[1]]) deck[kv.Key] = kv.Value;
            var me = Newtonsoft.Json.Linq.JObject.FromObject(new { id = "가람", gold = 12840, group = g[1], stats = new { w = 41, l = 23 } });
            me["owned"] = new Newtonsoft.Json.Linq.JObject { [g[0]] = true, [g[1]] = true, [g[5]] = true };
            me["decks"] = new Newtonsoft.Json.Linq.JObject { [g[1]] = new Newtonsoft.Json.Linq.JObject { ["name"] = "용숨 불꽃 덱", ["cards"] = deck }, [g[0]] = new Newtonsoft.Json.Linq.JObject { ["name"] = "고치는 중", ["cards"] = new Newtonsoft.Json.Linq.JObject() } };
            var chat = new LobbyChat(new Net(new HelloOnly(), "http://gallery"));
            chat.Take(Newtonsoft.Json.Linq.JObject.Parse("{msgs:[{n:1,from:'바람결',text:'오늘 첫 판 이겼어요!'},{n:2,from:'관리자',admin:true,text:'새 시즌이 열렸습니다. 모두 행운을.'},{n:3,from:'가람',text:'유니티판 대기실에서 인사합니다'},{n:4,from:'달빛',text:'어려움 상대 덱 너무 세요 ㅠ'}],n:4,nv:2,online:7,notices:[{id:'a',text:'12월 6일 새벽 2시~3시 서버 점검이 있습니다.'}]}"));
            var size = GSize;
            Shot(Path.Combine(dir, "menu_title.png"), 1600, 720, root => { var t = new TitleScreen(root); t.Show(size); });
            Shot(Path.Combine(dir, "menu_lobby.png"), 1600, 720, root =>
            {
                var l = new LobbyScreen(root, D); l.Chat = chat; l.Show(size, me);
                var b = new TopBar(root); b.Current = "lobby"; b.Show(size, me, "대기실", true);
            });
            Shot(Path.Combine(dir, "menu_lobby_stats.png"), 1600, 720, root =>
            {
                var l = new LobbyScreen(root, D); l.Chat = chat; l.Show(size, me);
                var r = (RectTransform)root.Find("Lobby/Tab_stats"); l.Tap(new Vector2(r.anchoredPosition.x + 10, -r.anchoredPosition.y + 10));
                var b = new TopBar(root); b.Current = "lobby"; b.Show(size, me, "대기실", true);
                PlayerPrefs.DeleteKey("etherion.pref.lobbyTab");
            });
            Shot(Path.Combine(dir, "menu_ai.png"), 1600, 720, root =>
            {
                var l = new LobbyScreen(root, D); l.Chat = chat; l.Show(size, me);
                var b = new TopBar(root); b.Show(size, me, "대기실", true);
                var a = new AiSetupPanel(root, D); a.Show(size, ok => { }); a.Pick(g[4], "hard");
            });
        }

        // 6단계 Task 4: 덱 조정실 — 보관함(가진 카드 · 덱 초안 47장) · 내 덱 거르기 · 크게 보기 · 덱 코드 창 · 넘침 경보
        public static void CaptureEditor()
        {
            string dir = OutDir(); var D = DataBundle.Shared;
            var g = D.Manifest.groups; var f = g[1];
            var size = GSize;
            Newtonsoft.Json.Linq.JObject Me()
            {
                var col = new Newtonsoft.Json.Linq.JObject(); var deck = new Newtonsoft.Json.Linq.JObject(); var draft = new Newtonsoft.Json.Linq.JObject();
                int i = 0;
                foreach (var c in CardFns.CardsOfGroup(D, f)) { if (c.retired) continue; if (i % 4 != 3) col[c.id] = 1 + i % 3; i++; }
                foreach (var kv in D.STARTER_DECKS[f]) { col[kv.Key] = System.Math.Max(kv.Value, (int?)col[kv.Key] ?? 0); deck[kv.Key] = kv.Value; draft[kv.Key] = kv.Value; }
                int cut = 0; foreach (var kv in D.STARTER_DECKS[f]) { if (cut >= 3) break; draft[kv.Key] = (int)draft[kv.Key] - 1; if ((int)draft[kv.Key] == 0) draft.Remove(kv.Key); cut++; }
                var me = Newtonsoft.Json.Linq.JObject.FromObject(new { id = "가람", gold = 12840, group = f, stats = new { w = 41, l = 23 } });
                me["owned"] = new Newtonsoft.Json.Linq.JObject { [g[0]] = true, [f] = true };
                me["collection"] = col;
                me["decks"] = new Newtonsoft.Json.Linq.JObject { [f] = new Newtonsoft.Json.Linq.JObject { ["name"] = "용숨 불꽃 덱", ["cards"] = deck } };
                me["drafts"] = new Newtonsoft.Json.Linq.JObject { [f] = new Newtonsoft.Json.Linq.JObject { ["name"] = "용숨 불꽃 덱", ["cards"] = draft } };
                string fr = null; foreach (var c in CardFns.CardsOfGroup(D, f)) if (c.type == "unit" && col[c.id] != null && deck[c.id] == null) { fr = c.id; break; }
                if (fr != null) me["fresh"] = new Newtonsoft.Json.Linq.JObject { [fr] = 1 };
                return me;
            }
            DeckEditor Make(RectTransform root)
            {
                var me = Me();
                var e = new DeckEditor(root, D); e.Show(size, me, f, null);
                var b = new TopBar(root); b.Show(size, me, "덱 조정실", true);
                return e;
            }
            Shot(Path.Combine(dir, "menu_editor.png"), 1600, 720, root => Make(root));
            Shot(Path.Combine(dir, "menu_editor_spell.png"), 1600, 720, root =>
            {
                var e = Make(root); e.E.PickKind(false, "spell", null); e.Draw(); e.E.PickGrade(false, ""); e.Draw();
            });
            Shot(Path.Combine(dir, "menu_editor_deck.png"), 1600, 720, root =>
            {
                var e = Make(root); e.Tap(e.ChipRect("scope", "deck").center);
            });
            Shot(Path.Combine(dir, "menu_editor_zoom.png"), 1600, 720, root =>
            {
                var e = Make(root); e.ShowZoom(e.VisibleIds[2]);
            });
            Shot(Path.Combine(dir, "menu_editor_code.png"), 1600, 720, root =>
            {
                var e = Make(root); e.ShowCode();
            });
            Shot(Path.Combine(dir, "menu_editor_full.png"), 1600, 720, root =>
            {
                var e = Make(root);
                foreach (var id in e.VisibleIds) e.FillCard(id);
                e.AddCard(e.VisibleIds[0]);
            });
        }

        // 6단계 Task 5: 상점(조직도 · 카드 칸 · 크게 보기 · 확률 창)
        public static void CaptureShop()
        {
            string dir = OutDir(); var D = DataBundle.Shared;
            var g = D.Manifest.groups; var f = g[1];
            var size = GSize;
            Newtonsoft.Json.Linq.JObject Me()
            {
                var col = new Newtonsoft.Json.Linq.JObject(); var deck = new Newtonsoft.Json.Linq.JObject();
                int i = 0;
                foreach (var c in CardFns.CardsOfGroup(D, f)) { if (c.retired || !string.IsNullOrEmpty(c.@base)) continue; if (i % 3 == 0) col[c.id] = 1 + i % 2; i++; }
                foreach (var kv in D.STARTER_DECKS[f]) { col[kv.Key] = System.Math.Max(kv.Value, (int?)col[kv.Key] ?? 0); deck[kv.Key] = kv.Value; }
                var me = Newtonsoft.Json.Linq.JObject.FromObject(new { id = "가람", gold = 12840, group = f });
                me["owned"] = new Newtonsoft.Json.Linq.JObject { [g[0]] = true, [f] = true };
                me["collection"] = col;
                me["decks"] = new Newtonsoft.Json.Linq.JObject { [f] = new Newtonsoft.Json.Linq.JObject { ["name"] = "용숨 불꽃 덱", ["cards"] = deck } };
                return me;
            }
            Newtonsoft.Json.Linq.JObject Stock()
            {
                var st = new Newtonsoft.Json.Linq.JObject(); int i = 0;
                foreach (var c in CardFns.CardsOfGroup(D, f)) { if (i % 7 == 2) st[c.id] = 0; else if (i % 5 == 1) st[c.id] = 1; i++; }
                return st;
            }
            ShopScreen Make(RectTransform root, string node)
            {
                var me = Me();
                var s = new ShopScreen(root, D); s.Show(size, me, Stock(), null, null, node);
                var b = new TopBar(root); b.Current = "shop"; b.Show(size, me, "린데어 상점", true);
                return s;
            }
            Shot(Path.Combine(dir, "menu_shop.png"), 1600, 720, root => Make(root, "root"));
            Shot(Path.Combine(dir, "menu_shop_group.png"), 1600, 720, root => Make(root, f));
            Shot(Path.Combine(dir, "menu_shop_zoom.png"), 1600, 720, root => { var s = Make(root, f); s.ShowZoom(s.Ids[3]); });
            Shot(Path.Combine(dir, "menu_shop_odds.png"), 1600, 720, root => { var s = Make(root, "root"); s.Odds.Show(size, null); });
        }

        // 6단계 Task 6: 합성소(강화 · 승화 · 확률 · 연출)
        public static void CaptureForge()
        {
            string dir = OutDir(); var D = DataBundle.Shared; var M = ShopMeta.Shared;
            var g = D.Manifest.groups; var f = g[1];
            var size = GSize;
            string upBase = null, unc = null;
            foreach (var c in CardFns.CardsOfGroup(D, f))
            {
                if (c.retired || !string.IsNullOrEmpty(c.@base)) continue;
                if (upBase == null && M.fuse.up.ContainsKey(c.id)) upBase = c.id;
                if (unc == null && Grades.GradeOf(D, c) == M.fuse.from) unc = c.id;
            }
            Newtonsoft.Json.Linq.JObject Me()
            {
                var col = new Newtonsoft.Json.Linq.JObject(); int i = 0;
                foreach (var c in CardFns.CardsOfGroup(D, f)) { if (c.retired || !string.IsNullOrEmpty(c.@base)) continue; if (i % 3 == 0) col[c.id] = 1 + i % 4; i++; }
                col[upBase] = 4; col[unc] = 3;
                var me = Newtonsoft.Json.Linq.JObject.FromObject(new { id = "가람", gold = 12840, group = f, seals = 3, orbs = 1 });
                me["owned"] = new Newtonsoft.Json.Linq.JObject { [f] = true };
                me["collection"] = col;
                me["decks"] = new Newtonsoft.Json.Linq.JObject();
                return me;
            }
            ForgeScreen Make(RectTransform root, string pick)
            {
                var me = Me();
                var b = new TopBar(root); b.Show(size, me, "린데어 상점", true);
                var s = new ForgeScreen(root, D); s.Show(size, me, null, pick);
                return s;
            }
            Shot(Path.Combine(dir, "menu_forge.png"), 1600, 720, root => Make(root, upBase));
            Shot(Path.Combine(dir, "menu_forge_rare.png"), 1600, 720, root => { var s = Make(root, unc); s.Orb = true; s.Draw(); });
            Shot(Path.Combine(dir, "menu_forge_odds.png"), 1600, 720, root => { var s = Make(root, unc); s.ShowOdds(); });
            var outRare = new ForgeData(D, M, Me()).Odds(unc, false)[0].id;
            Shot(Path.Combine(dir, "menu_forge_fx.png"), 1600, 720, root => { var s = Make(root, upBase); s.Fx.Play(size, upBase, M.fuse.up[upBase], "up", 0, 3, null); s.Fx.Seek(1.3f); });
            Shot(Path.Combine(dir, "menu_forge_fx_burst.png"), 1600, 720, root => { var s = Make(root, upBase); s.Fx.Play(size, upBase, M.fuse.up[upBase], "up", 0, 3, null); s.Fx.Seek(1.8f); });
            Shot(Path.Combine(dir, "menu_forge_fx_done.png"), 1600, 720, root => { var s = Make(root, unc); s.Fx.Play(size, unc, outRare, "rare", .21, 3, null); s.Fx.Seek(4f); });
        }

        // 6단계 Task 7: 교역소(게시판 · 거래 창 · 꾸리기 · 실시간 거래 · 내 거래 · 소식)
        public static void CaptureTrade()
        {
            string dir = OutDir(); var D = DataBundle.Shared;
            var g = D.Manifest.groups; var f = g[1];
            var size = GSize;
            long now = ShopData.NowMs;
            JObject P(string id, int k, int sh) { var a = TA.Blank(); if (id != null) TA.Add(a, id, k); a["shards"] = sh; return a; }
            string Pick(int gi, int skip) { return CardFns.CardsOfGroup(D, g[gi % g.Count]).Where(c => !c.retired && string.IsNullOrEmpty(c.@base)).OrderByDescending(c => c.lv).Skip(skip).First().id; }
            JObject Me()
            {
                var col = new JObject(); var deck = new JObject(); int i = 0;
                foreach (var c in CardFns.CardsOfGroup(D, f)) { if (c.retired || !string.IsNullOrEmpty(c.@base)) continue; if (i % 3 == 0) col[c.id] = 1 + i % 3; i++; }
                foreach (var kv in D.STARTER_DECKS[f]) { col[kv.Key] = System.Math.Max(kv.Value, (int?)col[kv.Key] ?? 0); deck[kv.Key] = kv.Value; }
                var me = JObject.FromObject(new { id = "가람", gold = 12840, group = f });
                me["created"] = now - 9L * 86400000; me["stats"] = new JObject { ["w"] = 14, ["l"] = 9 };
                me["owned"] = new JObject { [f] = true }; me["collection"] = col;
                me["decks"] = new JObject { [f] = new JObject { ["name"] = "용숨 불꽃 덱", ["cards"] = deck } };
                return me;
            }
            JObject L(string id, string owner, string kind, JObject give, JObject want, double endsIn, string note, bool mine = false, JArray offers = null, bool openWant = false)
            {
                offers = offers ?? new JArray();
                var open = offers.OfType<JObject>().Where(o => (string)o["state"] == "open").ToList();
                JObject best = kind == "auction" ? open.OrderByDescending(o => TA.Shards(o)).FirstOrDefault() : null;
                int minBid = best == null ? TA.Shards(want) : TA.Shards(best) + System.Math.Max(10, (int)System.Math.Ceiling(TA.Shards(best) * .05 / 10) * 10);
                return new JObject
                {
                    ["id"] = id, ["owner"] = owner, ["kind"] = kind, ["created"] = now - 3600000, ["ends"] = now + endsIn, ["note"] = note, ["give"] = give, ["want"] = want, ["openWant"] = openWant,
                    ["offers"] = offers, ["state"] = "open", ["mine"] = mine, ["open"] = open.Count, ["myOffer"] = null, ["joined"] = false, ["best"] = best, ["minBid"] = kind == "auction" ? minBid : (JToken)null, ["top"] = TA.TopGrade(D, give),
                };
            }
            JObject O(string id, string by, JObject a, double ago, string st = "open", bool meets = false) { var o = (JObject)a.DeepClone(); o["id"] = id; o["by"] = by; o["at"] = now - ago; o["state"] = st; o["meets"] = meets; return o; }
            var a1 = Pick(0, 0); var a2 = Pick(2, 1); var a3 = Pick(3, 0); var a4 = Pick(4, 2); var a5 = Pick(5, 0); var a6 = Pick(6, 1); var a7 = Pick(7, 0); var a8 = Pick(8, 3);
            var g1 = P(a1, 1, 0); TA.Add(g1, a2, 2);
            var board = new JArray(
                L("T12", "하늘빛", "offer", g1, P(a3, 1, 200), 2 * 3600e3 + 840e3, "비술 덱 짜는 중, 레어 마법 구해요"),
                L("T15", "모래바람", "auction", P(a4, 1, 0), P(null, 0, 300), 22 * 60e3, "급처", false, new JArray(O("T15-1", "새벽별", P(null, 0, 300), 600e3, "out"), O("T15-2", "가람", P(null, 0, 420), 120e3))),
                L("T16", "가람", "offer", P(a5, 2, 0), P(null, 0, 900), 3 * 86400e3, "", true),
                L("T18", "철새", "offer", P(a6, 1, 150), P(null, 0, 0), 5 * 3600e3, "아무 제안 받아요", false, null, true),
                L("T19", "은하수", "auction", P(a7, 1, 0), P(a8, 1, 50), 26 * 3600e3, ""));
            var held = P(a5, 2, 0);
            var notices = new JArray(
                new JObject { ["kind"] = "join", ["text"] = "교환 제안 #T16에 하늘빛님이 다른 제안으로 참여했습니다: “" + D.CARDS[a3].name + "” · 120 조각", ["at"] = now - 300e3, ["read"] = false, ["lid"] = "T16" },
                new JObject { ["kind"] = "done", ["text"] = "거래 성사 #T9 — 올린 사람이 골라 철새님과 맞바꿨습니다. 내줌: “" + D.CARDS[a6].name + "” / 받음: 400 조각", ["at"] = now - 7200e3, ["read"] = true, ["lid"] = "T9" },
                new JObject { ["kind"] = "out", ["text"] = "경매 #T7 — 더 높은 입찰(520 조각)이 들어와 맡긴 것을 돌려받았습니다: 480 조각", ["at"] = now - 86400e3 * 2, ["read"] = true, ["lid"] = "T7" });
            var closed = (JObject)board[3].DeepClone(); closed["id"] = "T9"; closed["owner"] = "가람"; closed["mine"] = true; closed["state"] = "done"; closed["closed"] = now - 7200e3; closed["result"] = new JObject { ["by"] = "철새" }; closed["give"] = P(a6, 1, 0);
            TradeScreen Make(RectTransform root, string tab)
            {
                var me = Me();
                var t = new TradeScreen(root, D); t.Show(size, me, null, tab);
                t.SetData(board, new JArray(board[2], board[1]), new JArray(closed), held, notices, now);
                var b = new TopBar(root); b.Current = "trade"; b.TradeUnread = t.Unread; b.Show(size, me, "린데어 교역소", true);
                return t;
            }
            Shot(Path.Combine(dir, "menu_trade.png"), 1600, 720, root => Make(root, "board"));
            Shot(Path.Combine(dir, "menu_trade_detail.png"), 1600, 720, root => { var t = Make(root, "board"); t.Press("tile:T15"); });
            Shot(Path.Combine(dir, "menu_trade_compose.png"), 1600, 720, root =>
            {
                var t = Make(root, "board"); t.Press("new");
                var mine = t.PickList("give", t.C.pg, "").Where(c => new TradeData(D, Me()).Tradeable(c.id) > 0).Take(2).ToList();
                foreach (var c in mine) t.PickAdd("give", c.id);
                t.PickAdd("want", a3); t.C.want["shards"] = 150; t.Draw();
            });
            Shot(Path.Combine(dir, "menu_trade_mine.png"), 1600, 720, root => Make(root, "mine"));
            Shot(Path.Combine(dir, "menu_trade_notices.png"), 1600, 720, root => Make(root, "notices"));
            Shot(Path.Combine(dir, "menu_trade_live.png"), 1600, 720, root =>
            {
                var t = Make(root, "live"); var lv = t.Live;
                var mine = t.PickList("live", t.LivePick, "").First().id;
                lv.State = "open"; lv.Role = "host"; lv.Code = "K7Q2M";
                lv.Receive(new JObject { ["t"] = "hi", ["name"] = "하늘빛", ["lv"] = 12, ["sig"] = TradeLive.Sig });
                lv.Put(P(mine, 1, 100));
                lv.Receive(new JObject { ["t"] = "put", ["cards"] = new JObject { [a3] = 1 }, ["shards"] = 0 });
                lv.Receive(new JObject { ["t"] = "lock", ["on"] = true, ["k"] = lv.PairKey() });
                t.Draw();
            });
        }

        // 6단계 Task 8: 퀘스트 수첩(일일 · 주간 / 업적 · 칭호 / 카드 도감 / 온라인 등급 / 다시보기) · 다시보기 띠
        public static void CaptureJournal()
        {
            string dir = OutDir(); var D = DataBundle.Shared;
            var g = D.Manifest.groups; string f = g[1], f2 = g[4 % g.Count];
            var size = GSize;
            long now = ShopData.NowMs;
            var J = JournalData.J;
            JObject Q(int k, string kind, int n, bool done, bool got, string flag = null)
            {
                var d = (JObject)J[kind][k]; int goal = (int)d["goal"];
                var q = new JObject { ["id"] = d["id"], ["n"] = done ? goal : System.Math.Min(n, goal - 1), ["goal"] = goal, ["gold"] = d["gold"], ["done"] = done, ["got"] = got };
                if (d.Value<bool?>("flag") == true) q["flag"] = flag ?? f;
                return q;
            }
            JObject Me()
            {
                var col = new JObject(); var jd = new JournalData(D, null); int i = 0;
                foreach (var id in jd.BookPool(f)) { col[id] = i % 5 == 0 ? 0 : i % 3 == 0 ? 1 : 3; i++; }
                i = 0; foreach (var id in jd.BookPool(f2)) { if (i++ % 3 == 0) col[id] = 1; }
                var me = JObject.FromObject(new { id = "가람", gold = 12840, group = f });
                me["xp"] = 4200000; me["owned"] = new JObject { [f] = true, [f2] = true }; me["collection"] = col;
                var daily = (J["daily"] as JArray).Count; var weekly = (J["weekly"] as JArray).Count;
                me["quests"] = new JObject
                {
                    ["daily"] = new JArray(Q(0, "daily", 1, true, true), Q(1 % daily, "daily", 1, true, false), Q(2 % daily, "daily", 1, false, false)),
                    ["weekly"] = new JArray(Q(0, "weekly", 3, false, false), Q(1 % weekly, "weekly", 1, false, false, f2), Q(2 % weekly, "weekly", 0, true, false)),
                    ["stars"] = 9, ["starGot"] = new JArray(0), ["reroll"] = 0,
                };
                me["ach"] = new JObject { ["c"] = new JObject { ["matches"] = 48, ["wins"] = 27, ["quests"] = 14, ["streak"] = 3 }, ["flags"] = new JObject { [f] = true, [f2] = true }, ["got"] = new JObject { ["m1"] = now - 9e8, ["w1"] = now - 9e8, ["m25"] = now - 3e8 } };
                me["titles"] = new JArray("flag:" + f, "starkeeper"); me["title"] = "flag:" + f;
                me["rank"] = new JObject { ["season"] = "2026-12", ["pts"] = 260, ["w"] = 11, ["l"] = 6, ["bestTier"] = 2, ["prev"] = new JObject { ["season"] = "2026-11", ["best"] = 3, ["got"] = false } };
                me["book"] = new JObject { ["got"] = new JArray(f + ":25") };
                return me;
            }
            List<ReplayRec> Reps()
            {
                ReplayRec R(int i, string g0, string g1, bool won, int turn, string lv) { return new ReplayRec { at = now - i * 5400000L, who = "가람", won = won, turn = turn, data = new ResumeData { g0 = g0, g1 = g1, level = lv } }; }
                return new List<ReplayRec> { R(0, f, g[2], true, 14, "normal"), R(1, f, g[5 % g.Count], false, 19, "hard"), R(3, f2, g[0], true, 11, "normal"), R(9, f, g[3], true, 16, "hard") };
            }
            JournalScreen Make(RectTransform root, string tab)
            {
                var me = Me();
                var s = new JournalScreen(root, D); s.Replays = Reps; s.Show(size, me, null, tab);
                var b = new TopBar(root); b.Current = "journal"; b.JournalReady = new JournalData(D, me).Ready; b.Show(size, me, "퀘스트 수첩", true);
                return s;
            }
            Shot(Path.Combine(dir, "menu_journal.png"), 1600, 720, root => Make(root, "quest"));
            Shot(Path.Combine(dir, "menu_journal_ach.png"), 1600, 720, root => Make(root, "ach"));
            Shot(Path.Combine(dir, "menu_journal_book.png"), 1600, 720, root => Make(root, "book"));
            Shot(Path.Combine(dir, "menu_journal_rank.png"), 1600, 720, root => Make(root, "rank"));
            Shot(Path.Combine(dir, "menu_journal_replay.png"), 1600, 720, root => Make(root, "replay"));
            Match snap = null;
            Headless.Play(D, Cfg(D, 5), new AiNormal(), new AiNormal(), (m, ev) =>
            {
                if (ev.t != "ai" || snap != null || ev.who != 1 || m.turn < 5) return;
                if (m.players.Sum(p => p.field.Count(u => u != null)) >= 4) snap = m.CloneLive(() => 0.5);
            });
            Shot(Path.Combine(dir, "menu_replay_bar.png"), 1600, 720, root =>
            {
                var bv = BoardView.Create(root); bv.Render(snap, 0); var L = bv.Layout;
                var bar = new ReplayBar(root, D); bar.Show(size, Reps()[0], 2, L.toolBar, L.midbar, L.readyBox);
            });
        }

        // 6단계 Task 12: 전장의 작은 게임(내 덱 왼쪽 상자 — 단체 문양 셋 맞춤 · 물 세 번) · 다시보기 막대의 라운드 고르기
        //   Unity -batchmode -projectPath unity -executeMethod Etherion.EditorTools.Gallery.CaptureArcade -etherionOut <폴더> -quit
        public static void CaptureArcade()
        {
            string dir = OutDir(); var D = DataBundle.Shared; var g = D.Manifest.groups;
            var size = GSize;
            Match snap = null;
            Headless.Play(D, Cfg(D, 5), new AiNormal(), new AiNormal(), (m, ev) =>
            {
                if (ev.t != "ai" || snap != null || ev.who != 1 || m.turn < 5) return;
                if (m.players.Sum(p => p.field.Count(u => u != null)) >= 4) snap = m.CloneLive(() => 0.5);
            });
            PlayerPrefs.DeleteKey(ArcadeBox.PrefOpen);
            Shot(Path.Combine(dir, "match-arcade-folded.png"), 1600, 720, root =>
            {
                var bv = BoardView.Create(root); bv.Render(snap, 0);
                var box = new ArcadeBox(root, D); box.Round = () => 3; box.Over = () => false; box.Show(ArcadeBox.Spot(bv.Layout));
            });
            PlayerPrefs.SetString(ArcadeBox.PrefOpen, "1");
            foreach (var w in new[] { 1600, 1280 })
                Shot(Path.Combine(dir, "match-arcade-" + w + ".png"), w, 720, root =>
                {
                    var bv = BoardView.Create(root); bv.Render(snap, 0);
                    var box = new ArcadeBox(root, D); int rd = 1; JToken ans = null;
                    box.Round = () => rd; box.Over = () => false; box.Call = (k, r) => System.Threading.Tasks.Task.FromResult(ans);
                    box.Show(ArcadeBox.Spot(bv.Layout));
                    float now = 1;
                    for (rd = 1; rd <= 3; rd++) { ans = new JObject { ["ok"] = true, ["gold"] = 0, ["streak"] = rd }; box.Tick(now); box.Press("water"); }
                    rd = 3; ans = new JObject { ["ok"] = true, ["kind"] = "group", ["id"] = g[2], ["gold"] = 50 };
                    box.Press("spin"); for (int i = 0; i < 60 && box.Spinning; i++) { now += .1f; box.Tick(now); }
                    box.Tick(now);
                });
            PlayerPrefs.DeleteKey(ArcadeBox.PrefOpen);
            var rec = new ReplayRec { at = ShopData.NowMs, who = "가람", won = true, turn = 14, data = new ResumeData { g0 = g[1], g1 = g[2], level = "normal" } };
            Shot(Path.Combine(dir, "match-replay-round.png"), 1600, 720, root =>
            {
                var bv = BoardView.Create(root); bv.Render(snap, 0); var L = bv.Layout;
                var bar = new ReplayBar(root, D); bar.Show(size, rec, 2, L.toolBar, L.midbar, L.readyBox, 3);
            });
        }

        // 6단계 Task 13: 판 도구 칸(규칙 · 이모티콘 · 속도 · 설정 · 나가기) · 규칙 요약 창 · 이모티콘 고르는 판과 두 사람의 말풍선
        //   Unity -batchmode -projectPath unity -executeMethod Etherion.EditorTools.Gallery.CaptureTools -etherionOut <폴더> -quit
        public static void CaptureTools()
        {
            string dir = OutDir(); var D = DataBundle.Shared;
            var size = GSize;
            Match snap = null;
            Headless.Play(D, Cfg(D, 5), new AiNormal(), new AiNormal(), (m, ev) =>
            {
                if (ev.t != "ai" || snap != null || ev.who != 1 || m.turn < 5) return;
                if (m.players.Sum(p => p.field.Count(u => u != null)) >= 4) snap = m.CloneLive(() => 0.5);
            });
            foreach (var w in new[] { 1600, 1280 })
                Shot(Path.Combine(dir, "match-emote-pick-" + w + ".png"), w, 720, root =>
                {
                    var bv = BoardView.Create(root); bv.Render(snap, 0); var L = bv.Layout;
                    var e = new EmoteBox((RectTransform)bv.transform); e.Toggle(bv.EmoteButton, L.canvas, 5); e.Tick(5);
                });
            Shot(Path.Combine(dir, "match-emote-pop.png"), 1600, 720, root =>
            {
                var bv = BoardView.Create(root); bv.Render(snap, 0); var L = bv.Layout;
                var e = new EmoteBox((RectTransform)bv.transform);
                e.Choose(2, 0, L, 1); e.Recv(5, 1, L, 1); e.Tick(2);
            });
            Shot(Path.Combine(dir, "match-rules.png"), 1600, 720, root =>
            {
                var bv = BoardView.Create(root); bv.Render(snap, 0);
                new RulesPanel(root).Show(size);
            });
        }

        // 6단계 Task 9: 결과 창의 서버 보상 줄(확인 중 · 확인 완료)
        public static void CaptureReward()
        {
            string dir = OutDir(); var D = DataBundle.Shared;
            Match fin = null;
            Headless.Play(D, Cfg(D, 5), new AiNormal(), new AiNormal(), (m, ev) => { if (m.phase == "over" && fin == null) fin = m.CloneLive(() => 0.5); });
            var size = GSize;
            foreach (var (name, line) in new[] { ("menu_result_checking.png", MatchRewards.Checking), ("menu_result_reward.png", "판 확인 완료 (" + (fin.winner == 0 ? "승리" : "패배") + ") · +1,240 조각 · 카드 “" + D.CARD_LIST.First(c => !c.retired).name + "”") })
                Shot(Path.Combine(dir, name), 1600, 720, root =>
                {
                    var bv = BoardView.Create(root); bv.Render(fin, 0);
                    var r = new ResultPanel(root); r.Show(fin, 0, size); r.Note = line;
                });
        }

        // 6단계 Task 11: 카일란 대륙 전도 — 세계 · 장소(코그하번) · 확대 · 그림 지도 · 여덟 번째 자리
        public static void CaptureMap()
        {
            string dir = OutDir(); var D = DataBundle.Shared;
            var me = JObject.FromObject(new { id = "가람", gold = 12840, group = D.Manifest.groups[1], stats = new { w = 41, l = 23 } });
            var size = GSize;
            string ka = PlayerPrefs.GetString("etherion.kailan", null), cr = PlayerPrefs.GetString("etherion.chronicle", null);
            PlayerPrefs.DeleteKey("etherion.kailan");
            MapScreen Make(RectTransform root, string sel = null)
            {
                var m = new MapScreen(root, D); m.Show(size, sel);
                var t = new TopBar(root); t.Current = "map"; t.Show(size, me, "카일란 대륙 전도", true);
                return m;
            }
            try
            {
                Shot(Path.Combine(dir, "menu_map.png"), 1600, 720, root => Make(root));
                Shot(Path.Combine(dir, "menu_map_place.png"), 1600, 720, root => Make(root, "cogh"));
                Shot(Path.Combine(dir, "menu_map_dragon.png"), 1600, 720, root => Make(root, "ignal"));
                Shot(Path.Combine(dir, "menu_map_pic.png"), 1600, 720, root => { var m = Make(root); m.SetView("pic"); });
                Shot(Path.Combine(dir, "menu_map_eighth.png"), 1600, 720, root => Make(root, "eighth"));
            }
            finally
            {
                if (ka == null) PlayerPrefs.DeleteKey("etherion.kailan"); else PlayerPrefs.SetString("etherion.kailan", ka);
                if (cr == null) PlayerPrefs.DeleteKey("etherion.chronicle"); else PlayerPrefs.SetString("etherion.chronicle", cr);
            }
        }

        // 6단계 Task 11: 튜토리얼 — 장 목록 · 전투 배우기 · 1분 만에 알기(세 장면) · 대기실 둘러보기(두 칸) · 소리 창
        public static void CaptureTutorial()
        {
            string dir = OutDir(); var D = DataBundle.Shared; var g = D.Manifest.groups;
            var size = GSize;
            var deck = new JObject(); foreach (var kv in D.STARTER_DECKS[g[1]]) deck[kv.Key] = kv.Value;
            var me = JObject.FromObject(new { id = "가람", gold = 12840, group = g[1], stats = new { w = 41, l = 23 } });
            me["owned"] = new JObject { [g[0]] = true, [g[1]] = true, [g[5]] = true };
            me["decks"] = new JObject { [g[1]] = new JObject { ["name"] = "용숨 불꽃 덱", ["cards"] = deck } };
            var keys = new[] { TutorialScreen.PrefTut, TutorialScreen.PrefSeen, "etherion.pref.bgm", "etherion.pref.sfx", SoundPrefs.BgmVolKey };
            var keep = keys.ToDictionary(k => k, k => PlayerPrefs.HasKey(k) ? (PlayerPrefs.GetString(k, null) ?? "") + "|" + PlayerPrefs.GetInt(k, int.MinValue) : null);
            PlayerPrefs.SetString(TutorialScreen.PrefTut, "{\"intro\":1}"); PlayerPrefs.SetInt(TutorialScreen.PrefSeen, 1);
            (LobbyScreen, TopBar, TutorialScreen) Make(RectTransform root)
            {
                var l = new LobbyScreen(root, D); l.Show(size, me);
                var t = new TopBar(root); t.Current = "lobby"; t.Show(size, me, "대기실", true);
                var u = new TutorialScreen(root, D); u.GroupOf = () => g[1];
                u.SpotOf = sel => sel == ".tbw-left" ? t.Spot("left") : sel == ".tbw-right" ? t.Spot("right") : sel == ".user-chip.seal" ? t.Spot("seal") : sel == ".tb-shard" ? t.Spot("shard") : sel.StartsWith(".tb-nav[data-nav=") ? t.Spot("nav:" + sel.Split('"')[1]) : l.Spot(sel);
                return (l, t, u);
            }
            void Intro(RectTransform root, int scene, float ms) { var (_, _, u) = Make(root); u.ShowIntro(size); u.Press("sc:" + scene); u.SeekIntro(ms); }
            try
            {
                Shot(Path.Combine(dir, "menu_tut.png"), 1600, 720, root => Make(root).Item3.ShowMenu(size));
                Shot(Path.Combine(dir, "menu_tut_lesson.png"), 1600, 720, root => Make(root).Item3.ShowLesson(size, 1));
                Shot(Path.Combine(dir, "menu_tut_lesson_guide.png"), 1600, 720, root => Make(root).Item3.ShowLesson(size, 7));
                Shot(Path.Combine(dir, "menu_tut_intro.png"), 1600, 720, root => Intro(root, 0, 3300));
                Shot(Path.Combine(dir, "menu_tut_intro_level.png"), 1600, 720, root => Intro(root, 1, 4000));
                Shot(Path.Combine(dir, "menu_tut_intro_break.png"), 1600, 720, root => Intro(root, 4, 5200));
                Shot(Path.Combine(dir, "menu_tut_tour.png"), 1600, 720, root => Make(root).Item3.StartTour(size));
                Shot(Path.Combine(dir, "menu_tut_tour_bar.png"), 1600, 720, root => { var u = Make(root).Item3; u.StartTour(size); for (int i = 0; i < 4; i++) u.Press("next"); });
                Shot(Path.Combine(dir, "menu_sound.png"), 1600, 720, root => { var (_, t, _) = Make(root); PlayerPrefs.SetString("etherion.pref.bgm", "user"); PlayerPrefs.SetString("etherion.pref.sfx", "mid"); SoundPrefs.BgmVol = 40; var p = new SoundPanel(root, D); p.Show(size, t.SoundRect); });
            }
            finally
            {
                foreach (var kv in keep)
                {
                    PlayerPrefs.DeleteKey(kv.Key); if (kv.Value == null) continue;
                    var parts = kv.Value.Split('|'); int i = int.Parse(parts[1]);
                    if (parts[0] == "" && i != int.MinValue) PlayerPrefs.SetInt(kv.Key, i); else PlayerPrefs.SetString(kv.Key, parts[0]);
                }
            }
        }

        // 6단계 Task 12: 원정 이어하기(용 자리 · 보상 고르기 · 덱 · 멈춤) · 대기실 "원정 계속" · 설정(보통 · 관리자) · 계정 관리
        public static void CaptureTask12()
        {
            string dir = OutDir(); var D = DataBundle.Shared; var g = D.Manifest.groups;
            var size = GSize; string G = g[1];
            JObject Me(bool admin = false)
            {
                var me = JObject.FromObject(new { id = "가람", gold = 12840, group = G, stats = new { w = 41, l = 23 } });
                me["owned"] = new JObject { [g[0]] = true, [G] = true };
                if (admin) me["admin"] = true;
                return me;
            }
            JObject Exp(int wins, bool pickLast)
            {
                var me = Me(); me["expedition"] = ExpData.Make(D, G, JsonCopy.IntMap(D.STARTER_DECKS[G]), 7);
                var x = new ExpData(D, me); var rnd = new System.Random(5);
                for (int i = 0; i < wins; i++) { x.OnEnd(true, rnd); if (i < wins - 1 || pickLast) x.Choose(x.Pending[0]); }
                return me;
            }
            ExpeditionScreen Scr(RectTransform root, JObject me)
            {
                var s = new ExpeditionScreen(root, D); s.Show(size, me);
                var t = new TopBar(root); t.Current = "lobby"; t.Show(size, me, "칠룡의 고리 원정", true); return s;
            }
            Net NetOf(JObject me) { var n = new Net(new HttpTransport(), "http://localhost:1"); n.Apply(new JObject { ["me"] = me, ["rev"] = 1 }, true); return n; }
            SettingsPanel Set(RectTransform root, JObject me)
            {
                var l = new LobbyScreen(root, D); l.Show(size, me);
                var t = new TopBar(root); t.Current = "lobby"; t.Show(size, me, "대기실", true);
                var p = new SettingsPanel(root, D); p.Show(size, NetOf(me)); return p;
            }
            Shot(Path.Combine(dir, "menu_exp.png"), 1600, 720, root => Scr(root, Exp(2, true)));
            Shot(Path.Combine(dir, "menu_exp_reward.png"), 1600, 720, root => Scr(root, Exp(1, false)));
            Shot(Path.Combine(dir, "menu_exp_deck.png"), 1600, 720, root => Scr(root, Exp(3, true)).Press("deck"));
            Shot(Path.Combine(dir, "menu_exp_lost.png"), 1600, 720, root => { var me = Exp(4, true); new ExpData(D, me).OnEnd(false, new System.Random(1)); Scr(root, me); });
            Shot(Path.Combine(dir, "menu_lobby_exp.png"), 1600, 720, root => { var me = Exp(2, true); var l = new LobbyScreen(root, D); l.Show(size, me); var t = new TopBar(root); t.Current = "lobby"; t.Show(size, me, "대기실", true); });
            Shot(Path.Combine(dir, "menu_settings.png"), 1600, 720, root => Set(root, Me()));
            Shot(Path.Combine(dir, "menu_settings_admin.png"), 1600, 720, root => Set(root, Me(true)));
            Shot(Path.Combine(dir, "menu_account.png"), 1600, 720, root =>
            {
                var p = Set(root, Me());
                p.ShowAccountWith(JObject.FromObject(new { uid = "u-1042", hasPw = true, email = "garam@example.com", devices = 2 }),
                    JArray.FromObject(new[] { new { at = 1764000000000L, title = "봉인 조각 1200", amount = 12000, state = "paid" } }));
            });
        }

        // 6단계 Task 12 (2): 관리자 보관소(단체 카드 · 모험가 관리 · 공지) · 관리자 상점(상태 줄 · 상점 설정 창)
        public static void CaptureVault()
        {
            string dir = OutDir(); var D = DataBundle.Shared; var g = D.Manifest.groups;
            var size = GSize;
            var me = JObject.FromObject(new { id = "관리자", gold = 0, group = g[0], admin = true, stats = new { w = 0, l = 0 } });
            JObject U(string id, string grp, int w, int l, long xp, params string[] own)
            {
                var o = JObject.FromObject(new { id, group = grp, stats = new { w, l }, xp });
                var ow = new JObject { [grp] = true }; foreach (var x in own) ow[x] = true; o["owned"] = ow;
                var col = new JObject(); foreach (var kv in D.STARTER_DECKS[grp]) col[kv.Key] = kv.Value; o["collection"] = col;
                return o;
            }
            var others = new JArray(U("가람", g[1], 41, 23, 5200, g[4]), U("하늘빛", g[3], 12, 15, 900), U("새벽별", g[6], 88, 40, 12000, g[0], g[7]), U("모래바람", g[8], 3, 2, 120));
            var now = ShopData.NowMs;
            var ids = D.CARD_LIST.Where(c => c.group == g[2] && string.IsNullOrEmpty(c.@base)).Select(c => c.id).ToList();
            var cfgC = new JObject { [ids[0]] = new JObject { ["off"] = 1 }, [ids[1]] = new JObject { ["until"] = now + 3 * 86400000L }, [ids[2]] = new JObject { ["from"] = now + 86400000L }, [ids[3]] = new JObject { ["price"] = 777 } };
            Net NetOf()
            {
                var n = new Net(new HttpTransport(), "http://localhost:1");
                n.Apply(new JObject { ["me"] = me.DeepClone(), ["rev"] = 1, ["others"] = others.DeepClone(), ["shop"] = new JObject { ["c"] = cfgC.DeepClone() } }, true);
                return n;
            }
            VaultScreen V(RectTransform root, string tab)
            {
                var v = new VaultScreen(root, D); v.Show(size, NetOf(), tab);
                var t = new TopBar(root); t.Current = "admin"; t.Show(size, me, "관리자 보관소", true); return v;
            }
            Shot(Path.Combine(dir, "menu-vault.png"), 1600, 720, root => V(root, g[1]));
            Shot(Path.Combine(dir, "menu-vault-users.png"), 1600, 720, root => V(root, "users"));
            Shot(Path.Combine(dir, "menu-vault-notice.png"), 1600, 720, root =>
            {
                var v = V(root, "notice");
                typeof(Net).GetProperty("Token").SetValue(v.Net, "x");   // 그림: 서버에 이어진 모습
                v.Rows = new List<string> { "주말 이벤트: 컴퓨터 대전 보상 두 배 (일요일 자정까지)", "점검 안내 — 12월 8일 새벽 4시부터 30분\n그동안 온라인 대전이 잠깁니다", "" };
                v.Draw();
            });
            ShopScreen Shop(RectTransform root)
            {
                var n = NetOf(); var s = new ShopScreen(root, D);
                s.Show(size, n.Me, n.Stock, n.Shop, n, g[2]);
                var t = new TopBar(root); t.Current = "shop"; t.Show(size, me, "린데어 상점", true); return s;
            }
            Shot(Path.Combine(dir, "menu-shop-admin.png"), 1600, 720, root => Shop(root));
            Shot(Path.Combine(dir, "menu-shop-admin-zoom.png"), 1600, 720, root => Shop(root).ShowZoom(ids[3]));
            Shot(Path.Combine(dir, "menu-shop-admin-edit.png"), 1600, 720, root => { var s = Shop(root); s.AdminPanel.Show(size, s.S, s.Net, new List<string> { ids[1] }); });
        }

        // 6단계 Task 11: 읽을거리 — 매뉴얼(전투와 코인) · 찾기 · 룰북(카드와 등급) · 연대기(I장 · 봉인된 부)
        public static void CaptureBooks()
        {
            string dir = OutDir(); var D = DataBundle.Shared;
            var me = JObject.FromObject(new { id = "가람", gold = 12840, group = D.Manifest.groups[1], stats = new { w = 41, l = 23 } });
            var size = GSize;
            string cr = PlayerPrefs.GetString("etherion.chronicle", null);
            PlayerPrefs.SetString("etherion.chronicle", "{\"read\":[\"pro\",\"c1\",\"c2\"],\"at\":\"c1\"}");
            BookScreen Make(RectTransform root, string kind, string at)
            {
                var b = new BookScreen(root, D); b.Show(size, kind, at);
                var t = new TopBar(root); t.Current = "chronicle"; t.Show(size, me, BookScreen.Title(kind), true);
                return b;
            }
            try
            {
                Shot(Path.Combine(dir, "menu_book_manual.png"), 1600, 720, root => Make(root, "manual", "combat"));
                Shot(Path.Combine(dir, "menu_book_find.png"), 1600, 720, root => { var b = Make(root, "manual", "ether"); b.SetFind("유지비"); });
                Shot(Path.Combine(dir, "menu_book_rulebook.png"), 1600, 720, root => Make(root, "rulebook", "cards"));
                Shot(Path.Combine(dir, "menu_book_chronicle.png"), 1600, 720, root => Make(root, "chronicle", "c1"));
                Shot(Path.Combine(dir, "menu_book_sealed.png"), 1600, 720, root => Make(root, "chronicle", "p2"));
            }
            finally { if (cr == null) PlayerPrefs.DeleteKey("etherion.chronicle"); else PlayerPrefs.SetString("etherion.chronicle", cr); }
        }

        // 6단계 Task 10: 온라인 대전 방 — 방 목록 · 방 만들기 창 · 방(두 자리 · 깃발 · 채팅) · 빠른 입장 창. 서버 대신 정해 둔 답을 주는 운반
        sealed class RoomCanned : ITransport
        {
            public JObject List, Room;
            public System.Threading.Tasks.Task<(int, string)> Send(string method, string url, string body, string token)
            {
                if (!url.EndsWith("/api/room")) return System.Threading.Tasks.Task.FromResult((200, "{\"ok\":true}"));
                var a = (string)JObject.Parse(body)["a"];
                if (a == "poll") return System.Threading.Tasks.Task.FromResult((200, "{\"ok\":false}"));   // 소식은 오지 않는다(찍은 뒤 나가면 멈춘다)
                if (a == "list") return System.Threading.Tasks.Task.FromResult((200, List.ToString()));
                if (a == "quick") return System.Threading.Tasks.Task.FromResult((200, "{\"ok\":true,\"none\":true}"));
                return System.Threading.Tasks.Task.FromResult((200, new JObject { ["ok"] = true, ["room"] = Room }.ToString()));
            }
        }
        public static void CaptureRooms()
        {
            string dir = OutDir(); var D = DataBundle.Shared;
            var g = D.Manifest.groups;
            var deck = new JObject(); foreach (var kv in D.STARTER_DECKS[g[1]]) deck[kv.Key] = kv.Value;
            var deck0 = new JObject(); foreach (var kv in D.STARTER_DECKS[g[0]]) deck0[kv.Key] = kv.Value;
            var me = JObject.FromObject(new { id = "가람", gold = 12840, group = g[1], stats = new { w = 41, l = 23 } });
            me["owned"] = new JObject { [g[0]] = true, [g[1]] = true, [g[5]] = true };
            me["decks"] = new JObject { [g[1]] = new JObject { ["name"] = "용숨 불꽃 덱", ["cards"] = deck }, [g[0]] = new JObject { ["name"] = "기본 덱", ["cards"] = deck0 } };
            long now = ShopData.NowMs;
            JObject R(string id, string title, string host, int n, string st, bool lk, bool sf, string flag) { return new JObject { ["id"] = id, ["title"] = title, ["host"] = new JObject { ["id"] = host, ["lv"] = 9 + title.Length % 7 * 3 }, ["n"] = n, ["max"] = 2, ["status"] = st, ["lock"] = lk, ["showFlag"] = sf, ["flag"] = sf ? flag : null }; }
            var list = new JObject { ["ok"] = true, ["total"] = 5, ["rooms"] = new JArray(
                R("r1", "아무나 한 판", "바람결", 1, "wait", false, true, g[2]),
                R("r2", "친구만 (비번)", "달빛", 1, "wait", true, true, g[3]),
                R("r3", "덱 점수 S 환영", "모래바람", 1, "wait", false, false, null),
                R("r4", "결승 연습", "새벽별", 2, "play", false, true, g[4]),
                R("r5", "초보 환영합니다", "은하수", 2, "wait", false, true, g[6])) };
            var room = new JObject
            {
                ["id"] = "r9", ["title"] = "유니티판 첫 방", ["lock"] = false, ["showFlag"] = true, ["status"] = "wait", ["host"] = "가람", ["ver"] = 7, ["max"] = 2, ["match"] = null,
                ["members"] = new JArray(
                    new JObject { ["id"] = "가람", ["lv"] = 14, ["w"] = 41, ["l"] = 23, ["admin"] = false, ["guest"] = false, ["ready"] = true, ["inGame"] = false, ["host"] = true, ["flag"] = g[1], ["score"] = Grades.DeckScore(D, D.STARTER_DECKS[g[1]]).total + 40 },
                    new JObject { ["id"] = "하늘빛", ["lv"] = 12, ["w"] = 30, ["l"] = 28, ["admin"] = false, ["guest"] = false, ["ready"] = false, ["inGame"] = false, ["host"] = false, ["flag"] = g[4], ["score"] = Grades.DeckScore(D, D.STARTER_DECKS[g[4]]).total - 30 }),
                ["chat"] = new JArray(
                    new JObject { ["n"] = 1, ["from"] = "", ["text"] = "하늘빛님이 들어왔습니다.", ["at"] = now - 90000 },
                    new JObject { ["n"] = 2, ["from"] = "하늘빛", ["text"] = "안녕하세요! 한 판 부탁드려요", ["at"] = now - 60000 },
                    new JObject { ["n"] = 3, ["from"] = "가람", ["text"] = "좋아요, 준비되면 눌러 주세요", ["at"] = now - 30000 }),
            };
            Net N() { var n = new Net(new RoomCanned { List = list, Room = room }, "http://gallery"); n.Apply(new JObject { ["me"] = me.DeepClone() }, true); return n; }
            var size = GSize;
            RoomScreen Make(RectTransform root)
            {
                var net = N();
                var t = new RoomScreen(root, D); t.Show(size, net, g[1]);
                var b = new TopBar(root); b.Current = "lobby"; b.Show(size, net.Me, "온라인 대전", true);
                return t;
            }
            Shot(Path.Combine(dir, "menu_rooms.png"), 1600, 720, root => Make(root));
            Shot(Path.Combine(dir, "menu_rooms_create.png"), 1600, 720, root => { var t = Make(root); t.Press("create"); t.SetText("title", "유니티판 첫 방"); t.Draw(); });
            Shot(Path.Combine(dir, "menu_rooms_none.png"), 1600, 720, root => { var t = Make(root); t.Press("quick"); });
            Shot(Path.Combine(dir, "menu_room.png"), 1600, 720, root => { var t = Make(root); t.Press("create"); t.SetText("title", "유니티판 첫 방"); t.Press("w:ok"); });
        }

        // 6단계 Task 13: 친구 초대 · 체험 덱 — 대기실 체험 띠 · 카드 보기 창 · 덱 코드 창의 초대 코드 · 방 목록의 체험 덱 깃발
        public static void CaptureTrial()
        {
            string dir = OutDir(); var D = DataBundle.Shared;
            var g = D.Manifest.groups; var size = GSize;
            var deck = new JObject(); foreach (var kv in D.STARTER_DECKS[g[1]]) deck[kv.Key] = kv.Value;
            var tdeck = new JObject(); foreach (var kv in D.STARTER_DECKS[g[3]]) tdeck[kv.Key] = kv.Value;
            var me = JObject.FromObject(new { id = "가람", gold = 1200, group = g[1], stats = new { w = 3, l = 2 } });
            me["owned"] = new JObject { [g[1]] = true };
            me["decks"] = new JObject { [g[1]] = new JObject { ["name"] = "용숨 불꽃 덱", ["cards"] = deck } };
            me["trial"] = new JObject { ["from"] = "하늘빛", ["group"] = g[3], ["name"] = "하늘빛의 바람 덱", ["cards"] = tdeck, ["until"] = ShopData.NowMs + 5 * 86400000L + 7 * 3600000L + 60000 };
            var chat = new LobbyChat(new Net(new HelloOnly(), "http://gallery"));
            Net N(JObject canned = null)
            {
                var n = new Net(new RoomCanned { List = new JObject { ["ok"] = true, ["total"] = 0, ["rooms"] = new JArray() }, Room = null }, "http://gallery");
                n.Apply(new JObject { ["me"] = me.DeepClone() }, true);
                typeof(Net).GetProperty("Token").SetValue(n, "gallery");
                return n;
            }
            Shot(Path.Combine(dir, "menu_lobby_trial.png"), 1600, 720, root =>
            {
                var l = new LobbyScreen(root, D); l.Chat = chat; l.Show(size, me);
                var b = new TopBar(root); b.Current = "lobby"; b.Show(size, me, "대기실", true);
            });
            Shot(Path.Combine(dir, "menu_trial_cards.png"), 1600, 720, root =>
            {
                var l = new LobbyScreen(root, D); l.Chat = chat; l.Show(size, me);
                var b = new TopBar(root); b.Current = "lobby"; b.Show(size, me, "대기실", true);
                new TrialPanel(root, D).Show(size, me);
            });
            Shot(Path.Combine(dir, "menu_editor_invite.png"), 1600, 720, root =>
            {
                var net = N(); var e = new DeckEditor(root, D); e.Show(size, net.Me, g[1], net);
                var b = new TopBar(root); b.Show(size, net.Me, "덱 조정실", true);
                e.ShowCode();
            });
            Shot(Path.Combine(dir, "menu_rooms_trial.png"), 1600, 720, root =>
            {
                var net = N(); var t = new RoomScreen(root, D); t.Show(size, net, g[3], true);
                var b = new TopBar(root); b.Current = "lobby"; b.Show(size, net.Me, "온라인 대전", true);
            });
        }

        static void Shot(string outPath, int W, int H, System.Action<RectTransform> fill)
        {
            if (pcShot && H == 720) { W = 1920; H = 1080; }
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var cam = new GameObject("Cam").AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Theme.Night; cam.orthographic = true;
            var rtex = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rtex;
            var canvasGo = new GameObject("Canvas", typeof(Canvas), typeof(CanvasScaler));
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = cam; canvas.planeDistance = 5;
            var sc = canvasGo.GetComponent<CanvasScaler>();
            sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; sc.referenceResolution = new Vector2(1600, 720); sc.matchWidthOrHeight = pcShot ? 0 : 1;
            Canvas.ForceUpdateCanvases();
            fill((RectTransform)canvasGo.transform);
            for (int k = 0; k < 2; k++) { Canvas.ForceUpdateCanvases(); cam.Render(); }
            RenderTexture.active = rtex;
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply();
            RenderTexture.active = null;
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPath)));
            File.WriteAllBytes(outPath, tex.EncodeToPNG());
            Debug.Log("board shot: " + Path.GetFullPath(outPath));
        }

        static MatchCfg Cfg(GameData D, long seed)
        {
            var g = D.Manifest.groups;
            string g0 = g[(int)(seed % g.Count)], g1 = g[(int)((seed * 7 + 3) % g.Count)];
            SideCfg S(string name, string grp) => new SideCfg { name = name, group = grp, cards = JsonCopy.IntMap(D.STARTER_DECKS[grp]), isAI = true, ai = JsNullable<string>.Of("normal") };
            return new MatchCfg { mode = "ai", speed = 0, headless = true, seed = seed, verify = true, p0 = S("A", g0), p1 = S("B", g1) };
        }
    }
}
