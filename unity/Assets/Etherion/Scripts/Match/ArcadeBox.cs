using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Etherion.Core.Data;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Etherion.Client
{
    // 6단계 Task 12: 전장의 작은 게임 상자(js/minigames.js Arcade · Slot · Crystal) — PC만, 내 덱 왼쪽 자리.
    //   위 = 문양 맞추기: 릴 셋(아홉 단체 문장 + 세 진영 문장), 라운드(공격 턴 + 방어 턴)마다 한 번. 결과는 서버가 뽑는다(matchArcade "slot" — 단체 문양 셋 · 진영 문장 셋 · 세 진영이 모두 다르면 카드 · 운명의 구슬),
    //       릴은 그 결과에 맞춰 멈춘다(Pachinko.targetsFor · 릴마다 3 + i 바퀴 · 1150 + 420i ms · 90ms 엇갈림).
    //   아래 = 결정 키우기: 라운드마다 한 번 물(matchArcade "water"), 다섯 라운드 이어지면 서버가 조각을 준다. 한 라운드라도 거르면 처음부터.
    //   보상 · 상한은 모두 서버(js/rewards.js matchArcade — 몰아 부르기 막기 · 하루 상한). 서버 판 번호(mid)가 있는 컴퓨터 · 원정 판에서만 보인다.
    public sealed class ArcadeBox : HotPanel
    {
        sealed class Sym { public string key, kind; public Sprite art; public Color color; }
        sealed class Reel { public Image img; public List<Sym> order; public int pos; public float t0, dur; public int from, steps, last = -1; public bool done = true; }

        readonly RectTransform root, draw;
        readonly List<Hot> hots = new List<Hot>();
        readonly List<Sym> syms = new List<Sym>();
        readonly Reel[] reels = new Reel[3];
        readonly System.Random rnd = new System.Random();
        Rect at;
        public Func<int> Round;                         // 지금 라운드(roundOf)
        public Func<bool> Over;                         // 판이 끝남
        public Func<string, int, Task<JToken>> Call;    // (slot|water, 라운드) → 서버 답
        public Action<string> Say;                      // 알림(구슬 · 거절 글)
        public bool Spinning { get; private set; }
        public bool Busy { get; private set; }
        int slotRound, holdRound = -1; JObject pendingRes;
        public string SlotMsg { get; private set; } = "";
        public string SeedMsg { get; private set; } = "";
        // 결정 키우기(웹 G.econ.seed { last, streak, wilted })
        public int Streak { get; private set; }
        int last, wilted, seedHold = -1; float bloomUntil;
        float clock;   // Tick이 받은 판 시계(릴 · 꽃 시간은 모두 이 시계로)

        public bool Open { get { return root.gameObject.activeSelf; } }
        // 2026-12-01 놀이 상자 접기(웹 arcToggleMount · Prefs arcOpen — 기본은 접힘): 접히면 "놀이 상자 »" 단추 하나(돌릴 수 있거나 물 줄 차례면 금빛 점), 펴면 오른쪽 위 ✕
        public const string PrefOpen = "etherion.pref.arcOpen";
        public bool Folded { get { return PlayerPrefs.GetString(PrefOpen, "0") != "1"; } }
        public void Fold(bool fold) { PlayerPrefs.SetString(PrefOpen, fold ? "0" : "1"); PlayerPrefs.Save(); Draw(); }
        Rect togRect;
        public static bool Supported { get { return !Application.isMobilePlatform; } }   // PC만(웹 미니게임 상자는 넓은 배치)

        public ArcadeBox(RectTransform parent, GameData d) : base(d)
        {
            root = Gfx.Fill(Gfx.Node(parent, "Arcade")); draw = Gfx.Fill(Gfx.Node(root, "Draw"));
            foreach (var g in D.Manifest.groups) syms.Add(new Sym { key = g, kind = "group", art = ArtLib.Emblem(g), color = Theme.Group(g) });
            foreach (var f in D.T.FACTIONS.Select(kv => kv.Key)) syms.Add(new Sym { key = f, kind = "faction", art = ArtLib.Ui("emblem/faction_" + f), color = Theme.Faction(f) });
            for (int i = 0; i < 3; i++) { var o = syms.OrderBy(_ => rnd.Next()).ToList(); reels[i] = new Reel { order = o, pos = rnd.Next(o.Count) }; }
            root.gameObject.SetActive(false);
        }

        // 자리: 내 덱 왼쪽(내 전장 칸 오른쪽 끝과 겹치지 않게) · 핸드 위
        public static Rect Spot(BoardRects L)
        {
            float w = 132, x = L.deckMe.x - 14 - w, right = L.slotsBot.Max(r => r.xMax) + 8;
            x = Mathf.Max(x, right);
            return new Rect(x, L.deckMe.y, Mathf.Max(90, Mathf.Min(w, L.deckMe.x - 8 - x)), Mathf.Min(172, L.handMe.y - 8 - L.deckMe.y));
        }

        // 새 판마다
        public void Show(Rect r)
        {
            at = r; slotRound = 0; holdRound = -1; Spinning = false; Busy = false; pendingRes = null;
            Streak = 0; last = 0; wilted = 0; seedHold = -1; bloomUntil = 0;
            root.gameObject.SetActive(true); root.SetAsLastSibling();
            Draw();
        }
        public void Place(Rect r) { if (r == at) return; at = r; Draw(); }
        public void Hide() { root.gameObject.SetActive(false); Spinning = false; }
        public bool Contains(Vector2 p) { return Open && (Folded ? togRect.Contains(p) : at.Contains(p) || togRect.Contains(p)); }

        int R { get { return Round != null ? Round() : 1; } }
        bool IsOver { get { return Over != null && Over(); } }
        public bool CanSpin { get { return Open && !IsOver && !Spinning && !Busy && slotRound != R; } }
        public bool CanWater { get { return Open && !IsOver && !Busy && last != R; } }

        // ── 매 프레임: 릴 움직임 · 글 ──
        public void Tick(float now)
        {
            if (!Open) return;
            clock = now;
            bool redraw = false;
            if (Spinning)
            {
                bool all = true;
                for (int i = 0; i < 3; i++)
                {
                    var rl = reels[i]; if (rl.done) continue;
                    float t = Mathf.Clamp01((now - rl.t0) / rl.dur);
                    float e = 1 - Mathf.Pow(1 - t, 3.2f);
                    int k = Mathf.FloorToInt(rl.steps * e);
                    if (k != rl.last) { rl.last = k; if (t > .6f) Sfx.Play("pach_tick", .45f); if (rl.img != null) Bind(rl.img, rl.order[(rl.from + k) % rl.order.Count]); }
                    if (t >= 1) { rl.done = true; rl.pos = (rl.from + rl.steps) % rl.order.Count; Sfx.Play("pach_stop", .8f); }
                    else all = false;
                }
                if (all) { Spinning = false; Finish(pendingRes); redraw = true; }
            }
            if (bloomUntil > 0 && now >= bloomUntil) { bloomUntil = 0; redraw = true; }
            // 라운드가 바뀌면 단추 · 글
            string sm = SlotText(), dm = SeedText();
            if (sm != SlotMsg || dm != SeedMsg) redraw = true;
            if (Folded && Ready != readyDot) redraw = true;
            if (redraw) Draw();
        }

        string SlotText()
        {
            if (Spinning || Busy) return "…";
            if (holdRound == R && heldSlot != null) return heldSlot;
            return IsOver ? "경기 종료" : CanSpin ? "라운드 " + R + " · 돌릴 수 있음" : "다음 라운드에";
        }
        string heldSlot, heldSeed;
        string SeedText()
        {
            Check();
            if (seedHold == R && heldSeed != null) return heldSeed;
            if (IsOver) return "경기 종료";
            bool ok = CanWater;
            if (wilted == R && Streak == 0 && ok) return "시들었다 · 다시";
            if (ok) return Streak > 0 ? "물 줄 차례" : "씨앗에 물을";
            return "다음 라운드에";
        }
        // 거른 라운드가 있으면 처음부터(Crystal.check)
        void Check() { int r = R; if (Streak > 0 && last < r - 1) { Streak = 0; wilted = r; Sfx.Play("grow_reset"); } }

        public void Draw()
        {
            Kill(draw); hots.Clear(); cur = hots; curScr = new List<Scroller>();
            if (!Open) return;
            SlotMsg = SlotText(); SeedMsg = SeedText();
            var r = at; float w = r.width;
            if (Folded)
            {
                readyDot = Ready;
                float bw = Mathf.Min(w, 112), bh = 34;
                togRect = new Rect(r.xMax - bw, Mathf.Min(r.yMax, r.y + 143) - bh, bw, bh);
                Box(draw, togRect, new Color(.07f, .07f, .11f, .95f), new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, .45f));
                if (readyDot) { var dot = Gfx.Image(draw, "Dot", Gfx.Circle(), Theme.GoldHi); Gfx.Place(dot.rectTransform, new Rect(togRect.x + 10, togRect.center.y - 4, 8, 8)); }
                Txt(draw, new Rect(togRect.x + (readyDot ? 22 : 8), togRect.y, togRect.width - (readyDot ? 26 : 12), bh), "놀이 상자 <color=#a99a6e>»</color>", 14, Theme.GoldHi, TextAlignmentOptions.Center);
                HotAdd("toggle", togRect, () => Fold(false));
                return;
            }
            togRect = new Rect(r.xMax - 18, r.y - 8, 26, 26);
            // 문양 맞추기
            var top = new Rect(r.x, r.y, w, r.height * .58f);
            Box(draw, top, new Color(.07f, .06f, .1f, .95f), CanSpin ? Theme.Gold : new Color(1, 1, 1, .16f));
            float rw = (w - 16 - 8) / 3, rh = Mathf.Min(rw, top.height - 52);
            for (int i = 0; i < 3; i++)
            {
                var cell = new Rect(top.x + 8 + i * (rw + 4), top.y + 8, rw, rh);
                Box(draw, cell, new Color(.02f, .02f, .04f, .95f), new Color(1, 1, 1, .12f));
                var rl = reels[i];
                rl.img = Gfx.Image(draw, "R" + i, null, Color.white, true);
                Gfx.Place(rl.img.rectTransform, new Rect(cell.x + 3, cell.y + 3, cell.width - 6, cell.height - 6));
                Bind(rl.img, rl.order[Spinning && !rl.done ? (rl.from + Mathf.Max(0, rl.last)) % rl.order.Count : rl.pos]);
            }
            Box(draw, new Rect(top.x + 6, top.y + 8 + rh / 2 - 1, w - 12, 2), new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, .35f));
            var tm = Txt(draw, new Rect(top.x + 4, top.y + 10 + rh, w - 8, 18), SlotMsg, 11, holdRound == R && heldWin ? Theme.GoldHi : Theme.Muted, TextAlignmentOptions.Center);
            Btn(draw, new Rect(top.x + 8, top.yMax - 30, w - 16, 24), "돌리기", CanSpin, CanSpin, "spin", () => _ = Spin(), null, 12);
            // 결정 키우기(서랍)
            var bot = new Rect(r.x, top.yMax + 4, w, r.height - top.height - 4);
            bool ok = CanWater;
            Box(draw, bot, new Color(.05f, .08f, .1f, .95f), ok ? Theme.Ether : new Color(1, 1, 1, .14f));
            float ps = Mathf.Min(bot.height - 34, 40);
            DrawPlant(new Rect(bot.x + 6, bot.y + 4, ps, ps), bloomUntil > 0 ? ShopCrystalTurns : Streak);
            float dx = bot.x + 12 + ps;
            int turns = ShopCrystalTurns;
            for (int i = 0; i < turns; i++) { var dot = Gfx.Image(draw, "D" + i, Gfx.Circle(), i < (bloomUntil > 0 ? turns : Streak) ? Theme.Ether : new Color(1, 1, 1, .15f)); Gfx.Place(dot.rectTransform, new Rect(dx + i * 11, bot.y + 8, 8, 8)); }
            Txt(draw, new Rect(dx, bot.y + 18, bot.xMax - dx - 4, 18), SeedMsg, 10, seedHold == R && heldSeedWin ? Theme.GoldHi : Theme.Muted);
            Btn(draw, new Rect(bot.x + 8, bot.yMax - 28, w - 16, 22), "물 주기", false, ok, "water", () => _ = Water(), null, 12);
            var x = Gfx.Image(draw, "Fold", Gfx.Circle(), new Color(.06f, .06f, .1f, .96f)); Gfx.Place(x.rectTransform, togRect);
            var xr = Gfx.Image(draw, "FoldRing", Gfx.Circle(), new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, .5f)); Gfx.Place(xr.rectTransform, new Rect(togRect.x - 1, togRect.y - 1, togRect.width + 2, togRect.height + 2)); xr.transform.SetSiblingIndex(x.transform.GetSiblingIndex());
            Txt(draw, togRect, "×", 17, Theme.GoldHi, TextAlignmentOptions.Center);
            HotAdd("toggle", togRect, () => Fold(true));
        }
        bool heldWin, heldSeedWin, readyDot;
        bool Ready { get { return CanSpin || CanWater; } }
        static int ShopCrystalTurns { get { var a = ShopMeta.Shared.arcade; return a != null && a["crystalTurns"] != null ? (int)a["crystalTurns"] : 5; } }
        static int ShopCrystal { get { var a = ShopMeta.Shared.arcade; return a != null && a["crystal"] != null ? (int)a["crystal"] : 300; } }

        static void Bind(Image img, Sym s) { img.sprite = s.art; img.color = s.art != null ? Color.white : s.color; img.preserveAspect = true; }

        // 단계 그림: 0 씨앗 → 1 싹 → 2 줄기 → 3 봉오리 → 4 작은 결정 → 5 여문 결정(웹 plantSVG를 단순한 조각으로)
        void DrawPlant(Rect r, int n)
        {
            Box(draw, new Rect(r.x + 2, r.yMax - 8, r.width - 4, 7), new Color(.16f, .14f, .09f, 1));
            float cx = r.center.x;
            if (n <= 0) { var s = Gfx.Image(draw, "Seed", Gfx.Circle(), new Color(.79f, .7f, .48f)); Gfx.Place(s.rectTransform, new Rect(cx - 4, r.yMax - 12, 8, 6)); return; }
            float h = n == 1 ? r.height * .25f : n == 2 ? r.height * .45f : r.height * .55f;
            Box(draw, new Rect(cx - 1.5f, r.yMax - 8 - h, 3, h), new Color(.35f, .72f, .37f));
            void Leaf(float y, int dir) { var l = Gfx.Image(draw, "Leaf", Gfx.Circle(), new Color(.44f, .68f, .33f)); Gfx.Place(l.rectTransform, new Rect(dir > 0 ? cx + 1 : cx - 11, y, 10, 5)); }
            Leaf(r.yMax - 8 - h * .45f, 1); if (n >= 2) Leaf(r.yMax - 8 - h * .75f, -1);
            if (n == 3) { var b = Gfx.Image(draw, "Bud", Gfx.Circle(), new Color(.56f, .86f, 1f, .9f)); Gfx.Place(b.rectTransform, new Rect(cx - 4, r.yMax - 12 - h, 8, 8)); }
            if (n >= 4)
            {
                float s = n >= 5 ? 14 : 9;
                if (n >= 5) { var gl = Gfx.Image(draw, "Glow", Gfx.Circle(), new Color(.56f, .86f, 1f, .25f)); Gfx.Place(gl.rectTransform, new Rect(cx - s, r.yMax - 8 - h - s * 1.6f, s * 2, s * 2)); }
                var c = Gfx.Image(draw, "Crystal", null, new Color(.42f, .79f, .95f));
                Gfx.Place(c.rectTransform, new Rect(cx - s / 2, r.yMax - 8 - h - s, s, s)); c.rectTransform.localRotation = Quaternion.Euler(0, 0, 45);
            }
        }

        // ── 문양 맞추기 ──
        public async Task Spin()
        {
            if (!CanSpin || Call == null) return;
            int round = R; slotRound = round; Busy = true; holdRound = round; heldSlot = null; heldWin = false;
            Sfx.Play("pach_spin", .8f); Draw();
            JToken res = null;
            try { res = await Call("slot", round); } catch (Exception) { }
            Busy = false;
            var o = res as JObject;
            if (o == null || o.Value<bool?>("ok") == false) { if (o != null && o["msg"] != null) Say?.Invoke((string)o["msg"]); o = new JObject { ["kind"] = "miss", ["gold"] = 0 }; }
            pendingRes = o;
            var targets = TargetsFor(o);
            float now = clock; int N = syms.Count;
            for (int i = 0; i < 3; i++)
            {
                var rl = reels[i];
                int idx = rl.order.FindIndex(s => s.key == targets[i]); if (idx < 0) idx = 0;
                rl.from = rl.pos; rl.steps = (3 + i) * N + ((idx - rl.pos + N) % N);
                rl.t0 = now + i * .09f; rl.dur = 1.15f + i * .42f; rl.last = -1; rl.done = false;
            }
            Spinning = true; Draw();
            if (o.Value<int?>("orb") == 1) _ = OrbLater();
        }
        async Task OrbLater() { await Task.Delay(2600); var F = ShopMeta.Shared.fuse; Say?.Invoke((F != null ? F.orbName : "운명의 구슬") + "을 얻었습니다! 합성소의 승화에 쓰면 좋은 레어 · 낮은 확률로 유니크"); }

        // Pachinko.targetsFor: 단체 · 진영 셋은 그 문양, 카드는 세 진영 문장을 섞어서, 꽝은 셋이 같지도 세 진영이 다 다르지도 않게
        List<string> TargetsFor(JObject res)
        {
            string kind = (string)res["kind"], id = (string)res["id"];
            var fac = D.T.FACTIONS.Select(kv => kv.Key).ToList();
            if ((kind == "group" || kind == "faction") && id != null) return new List<string> { id, id, id };
            if (kind == "card") return fac.OrderBy(_ => rnd.Next()).ToList();
            for (;;)
            {
                var t = Enumerable.Range(0, 3).Select(_ => syms[rnd.Next(syms.Count)].key).ToList();
                bool same = t[0] == t[1] && t[1] == t[2], rainbow = t.All(k => fac.Contains(k)) && t.Distinct().Count() == 3;
                if (!same && !rainbow) return t;
            }
        }

        void Finish(JObject res)
        {
            if (res == null) return;
            string kind = (string)res["kind"]; int gold = res.Value<int?>("gold") ?? 0;
            heldWin = kind != "miss";
            if (kind == "group") { heldSlot = "+" + ShopData.Fmt(gold); Sfx.Play("pach_win1"); }
            else if (kind == "faction") { heldSlot = "대박! +" + ShopData.Fmt(gold); Sfx.Play("pach_win2"); }
            else if (kind == "card") { var c = (string)res["card"]; heldSlot = "카드! " + (c != null && D.CARDS.ContainsKey(c) ? D.CARDS[c].name : ""); Sfx.Play("pach_win3"); }
            else { heldSlot = "꽝 · 다음 라운드에"; Sfx.Play("pach_miss", .6f); }
            holdRound = slotRound;
        }

        // ── 결정 키우기 ──
        public async Task Water()
        {
            if (!CanWater || Call == null) return;
            Check();
            int round = R; Busy = true; Draw();
            JToken res = null;
            try { res = await Call("water", round); } catch (Exception) { }
            Busy = false;
            var o = res as JObject;
            if (o == null || o.Value<bool?>("ok") == false) { if (o != null && o["msg"] != null) Say?.Invoke((string)o["msg"]); Draw(); return; }
            last = round; wilted = 0; seedHold = round; Sfx.Play("grow_water");
            int gold = o.Value<int?>("gold") ?? 0;
            Streak = o.Value<int?>("streak") ?? (Streak + 1);
            if (gold > 0) { heldSeed = "여물었다! +" + ShopData.Fmt(gold); heldSeedWin = true; bloomUntil = clock + 1.5f; Sfx.Play("grow_ripe"); }
            else { heldSeed = "물을 주었다"; heldSeedWin = false; Sfx.Play("grow_up", .8f); }
            Draw();
        }

        public bool Tap(Vector2 p) { if (!Open) return false; for (int i = hots.Count - 1; i >= 0; i--) if (In(hots[i], p)) { hots[i].a(); return true; } return at.Contains(p); }
        public bool Has(string key) { return hots.Any(h => h.key == key); }
        public bool Press(string key) { var h = hots.LastOrDefault(x => x.key == key); if (h == null) return false; h.a(); return true; }
        public string Text { get { return string.Join("\n", root.GetComponentsInChildren<TMP_Text>(false).Select(t => t.text)); } }
        public List<string> Shown { get { return reels.Select(rl => rl.order[rl.pos].key).ToList(); } }
    }
}
