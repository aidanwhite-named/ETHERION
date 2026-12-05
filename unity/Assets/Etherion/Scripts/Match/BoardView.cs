using System.Collections.Generic;
using System.Linq;
using Etherion.Core.Ai;
using Etherion.Core.Data;
using Etherion.Core.Flow;
using Etherion.Core.State;
using UnityEngine;
using UnityEngine.UI;

namespace Etherion.Client
{
    // 3단계 Task 6: 판(Match)을 한 장면으로 그린다 — 보는 사람(viewer)이 아래쪽.
    //   Render는 몇 번 불러도 같은 나무가 된다: 카드는 uid마다 CardView 하나를 다시 쓰고(크기가 바뀌면 새로), 사라진 카드만 지운다.
    //   누르기 · 끌기 · 연출은 Task 7 이후. 여기는 "지금 판이 어떻게 보이는가"만.
    // 화면 상태(판 밖): 고른 것 · 끄는 카드 · 빛낼 곳 · 내 입력 차례인가 — PrepInput이 채운다
    public sealed class BoardUi
    {
        public bool ctrl;
        public Sel sel;
        public int dragUid = -1;
        public InputRules.Targets? glow;
        public bool shuffleOk;
        public string clockText;       // 내 준비의 남은 시간(없으면 숨김)
        public bool clockLow;
        public bool thinking;          // 컴퓨터가 생각 중
        public string speedLabel = "×1";
        public string fxLabel = "화려함";   // 4단계 Task 9: 연출 단계 단추(끔 · 낮음 · 보통 · 화려함, F)
        public bool tools = true;      // 속도 · 규칙 · 이모티콘 · 설정 · 나가기 단추
        public HashSet<int> later;     // 컴퓨터 수 중 아직 보이지 않은 것의 카드(판은 이미 그 차례 끝 상태) — 핸드에 있는 것처럼 그린다
    }

    public sealed class BoardView : MonoBehaviour
    {
        public const float RaiseSel = 18;          // 고른 핸드 카드가 올라오는 높이
        RectTransform root, slotLayer, cardLayer, backLayer, overLayer;
        Image selMark, glowAltar, glowPyre, shuffleBtn;
        TMPro.TMP_Text shuffleT;
        FlatButton speedBtn, exitBtn, rulesBtn, emoteBtn, setBtn;   // 6단계 Task 13: 웹 도구 칸(규칙 · 이모티콘 · 설정) — 연출 단계는 설정 창 · F 키로
        // 드로우: 덱에서 핸드로 날아오는 카드(uid → 남은 지연 · 흐른 시간)
        sealed class Fly { public float delay, t, dur; public Rect from; }
        readonly Dictionary<int, Fly> flies = new Dictionary<int, Fly>();
        // 4단계 Task 2: 전장에 새로 오른 카드의 착지 · 바뀜 알아채기(앞 그림과 견줌)
        sealed class Drop { public float delay, t, dur; }
        readonly Dictionary<int, Drop> drops = new Dictionary<int, Drop>();
        readonly HashSet<int> prevField = new HashSet<int>();
        readonly Dictionary<int, string> prevEquip = new Dictionary<int, string>();
        readonly int[] prevCrys = { -1, -1 }, prevBurn = { -1, -1 };
        bool primed;
        public const float DropT = .5f, DropContact = .56f;
        public bool Dropping { get { return drops.Count > 0; } }
        readonly Dictionary<int, Rect> homes = new Dictionary<int, Rect>();
        readonly Dictionary<int, Zone> where = new Dictionary<int, Zone>();
        readonly List<int> handOrder = new List<int>();
        int viewerNow;
        Image bg;
        readonly Image[] slotTop = new Image[5], slotBot = new Image[5];
        readonly Dictionary<int, CardView> cards = new Dictionary<int, CardView>();
        readonly List<Image> backs = new List<Image>();
        public Nameplate PlateMe, PlateOpp;
        public EtherAltar AltarMe, AltarOpp;
        public PyreView PyreMe, PyreOpp;
        public DeckView DeckMe, DeckOpp;
        public LifeGem LifeMe, LifeOpp;
        public MidBar Mid;
        public BoardRects Layout { get; private set; }
        public int Viewer { get { return viewerNow; } }

        // 화면에 보이는 카드(uid → CardView)와 상대 핸드 뒷면 수 — 시험이 센다
        public IReadOnlyDictionary<int, CardView> Cards { get { return cards; } }
        public int OppHandBacks { get; private set; }

        public static BoardView Create(RectTransform parent)
        {
            var r = Gfx.Node(parent, "Board");
            Gfx.Fill(r);
            var v = r.gameObject.AddComponent<BoardView>();
            v.Build(r);
            return v;
        }

        void Build(RectTransform r)
        {
            root = r;
            bg = Gfx.Image(root, "Bg", ArtLib.BattleBg(false), new Color(1, 1, 1, .9f));
            bg.preserveAspect = false;
            slotLayer = Gfx.Fill(Gfx.Node(root, "Slots"));
            for (int i = 0; i < 5; i++)
            {
                slotTop[i] = SlotFrame("Top" + i, i);
                slotBot[i] = SlotFrame("Bot" + i, i);
            }
            var parts = Gfx.Fill(Gfx.Node(root, "Parts"));
            Mid = new MidBar(parts, "Mid");
            PlateOpp = new Nameplate(parts, "PlateOpp"); PlateMe = new Nameplate(parts, "PlateMe");
            AltarOpp = new EtherAltar(parts, "AltarOpp"); AltarMe = new EtherAltar(parts, "AltarMe");
            PyreOpp = new PyreView(parts, "PyreOpp"); PyreMe = new PyreView(parts, "PyreMe");
            DeckOpp = new DeckView(parts, "DeckOpp"); DeckMe = new DeckView(parts, "DeckMe");
            LifeOpp = new LifeGem(parts, "LifeOpp"); LifeMe = new LifeGem(parts, "LifeMe");
            glowAltar = Glow(parts, "GlowAltar"); glowPyre = Glow(parts, "GlowPyre");
            shuffleBtn = Gfx.Image(parts, "Shuffle", Gfx.Rounded(), new Color(.12f, .1f, .08f, .95f));
            Gfx.Outline(shuffleBtn.rectTransform, Theme.LineGold);
            shuffleT = Gfx.Text(shuffleBtn.rectTransform, "T", Theme.Body, 14, Theme.GoldHi, TMPro.TextAlignmentOptions.Center);
            shuffleT.text = "셔플 <size=10><color=#b9b2a0>S</color></size>"; Gfx.Fill(shuffleT.rectTransform);
            speedBtn = new FlatButton(parts, "Speed", "×1", 15);
            exitBtn = new FlatButton(parts, "Exit", "나가기", 15);
            rulesBtn = new FlatButton(parts, "Rules", "규칙", 14);
            emoteBtn = new FlatButton(parts, "Emote", "", 14);
            var emo = Gfx.Image(emoteBtn.bg.rectTransform, "Art", ArtLib.Emote(0), Color.white, true); Gfx.Fill(emo.rectTransform, 6, 9, 6, 4);
            setBtn = new FlatButton(parts, "Settings", "설정", 14);
            backLayer = Gfx.Fill(Gfx.Node(root, "OppHand"));
            var ground = Gfx.Fill(Gfx.Node(root, "FxGround"));   // 4단계: 카드 밑 연출(바닥 고리 · 빛기둥 뿌리)
            cardLayer = Gfx.Fill(Gfx.Node(root, "Cards"));
            overLayer = Gfx.Fill(Gfx.Node(root, "Over"));
            Fx = new FxKit(ground, overLayer);
            selMark = Gfx.Image(overLayer, "SelMark", Gfx.RoundedLine(), Theme.GoldHi);
            selMark.pixelsPerUnitMultiplier = .4f;   // 테두리 두께 ×2.5
            selMark.gameObject.SetActive(false);
        }

        // 위에 덮을 것(크게 보기 · 알림 · 확인 창)을 놓는 층
        public RectTransform OverLayer { get { return overLayer; } }
        // 4단계: 판 위 연출 도구(입자는 TickFx가 흘린다)
        public FxKit Fx { get; private set; }

        static Image Glow(RectTransform parent, string name)
        {
            var g = Gfx.Image(parent, name, Gfx.RoundedLine(), CardView.OkRing);
            g.pixelsPerUnitMultiplier = .5f; g.gameObject.SetActive(false);
            return g;
        }

        Image SlotFrame(string name, int i)
        {
            var im = Gfx.Image(slotLayer, name, Gfx.Rounded(), new Color(.03f, .04f, .07f, .55f));
            Gfx.Outline(im.rectTransform, new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, .22f));
            var n = Gfx.Text(im.rectTransform, "N", Theme.Number, 22, new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, .3f), TMPro.TextAlignmentOptions.Center);
            n.text = Gfx.N(i + 1); Gfx.Fill(n.rectTransform);
            return im;
        }

        Vector2 CanvasSize()
        {
            var s = root.rect.size;
            return s.x < 10 || s.y < 10 ? new Vector2(1600, BoardLayout.RefH) : s;
        }

        public void Render(Match m, int viewer, BoardUi ui = null)
        {
            ui = ui ?? new BoardUi();
            viewerNow = viewer;
            homes.Clear(); where.Clear(); handOrder.Clear();
            var L = BoardLayout.Compute(CanvasSize());
            Layout = L;
            var D = m.D;
            var me = m.players[viewer]; var op = m.players[1 - viewer];
            CoverBg(L.canvas);

            for (int i = 0; i < 5; i++)
            {
                Gfx.Place(slotTop[i].rectTransform, L.slotsTop[i]); Gfx.Place(slotBot[i].rectTransform, L.slotsBot[i]);
                slotTop[i].gameObject.SetActive(i < D.RULES.slots); slotBot[i].gameObject.SetActive(i < D.RULES.slots);
                bool lit = ui.glow.HasValue && ui.glow.Value.slots.Contains(i);
                var line = slotBot[i].transform.Find("Line").GetComponent<Image>();
                line.color = lit ? CardView.OkRing : new Color(Theme.Gold.r, Theme.Gold.g, Theme.Gold.b, .22f);
                line.pixelsPerUnitMultiplier = lit ? .5f : 1;
            }

            PlateOpp.Set(L.plateOpp, op.name, GroupName(D, op.group), op.isAI == true, m.attacker == op.idx, ArtLib.Ui("banner/" + op.group));
            PlateMe.Set(L.plateMe, me.name, GroupName(D, me.group), me.isAI == true, m.attacker == me.idx, ArtLib.Ui("banner/" + me.group));
            AltarOpp.Set(L.altarOpp, MatchFlow.Ether(m, op), MatchFlow.EtherTotal(m, op));
            AltarMe.Set(L.altarMe, MatchFlow.Ether(m, me), MatchFlow.EtherTotal(m, me));
            PyreOpp.Set(L.pyreOpp, op.burn.Count, false);
            PyreMe.Set(L.pyreMe, me.burn.Count, true);
            DeckOpp.Set(L.deckOpp, op.deck.Count);
            DeckMe.Set(L.deckMe, me.deck.Count);
            int heldN = 0; if (ui.later != null) foreach (var u in ui.later) if (!op.hand.Exists(h => h != null && h.uid == u)) heldN++;
            LifeOpp.Set(L.lifeOpp, op.life, D.RULES.lifeCap, op.hand.Count + heldN, true);
            LifeMe.Set(L.lifeMe, me.life, D.RULES.lifeCap, me.hand.Count, false);
            string phase, ready; bool hot;
            PhaseLine(m, viewer, out phase, out ready, out hot);
            if (ui.thinking && !hot) ready += " …";
            Mid.Set(L, m.turn, phase, ready, hot && ui.ctrl, ui.clockText, ui.clockLow);
            var tb = L.toolBar;
            Gfx.Place(shuffleBtn.rectTransform, new Rect(tb.x + 6, tb.y + 6, 78, tb.height - 12));
            shuffleBtn.gameObject.SetActive(ui.ctrl);
            speedBtn.bg.gameObject.SetActive(ui.tools); exitBtn.bg.gameObject.SetActive(ui.tools);
            speedBtn.label.text = ui.speedLabel;
            // 오른쪽부터: 나가기 62 · 설정 46 · 속도 48 · 이모티콘 42 · 규칙 42 (사이 5)
            float bh = tb.height - 12, bx = tb.xMax - 6 - 62;
            exitBtn.Place(new Rect(bx, tb.y + 6, 62, bh)); exitBtn.Style(false);
            bx -= 5 + 46; setBtn.Place(new Rect(bx, tb.y + 6, 46, bh)); setBtn.Style(false);
            bx -= 5 + 48; speedBtn.Place(new Rect(bx, tb.y + 6, 48, bh)); speedBtn.Style(false);
            bx -= 5 + 42; emoteBtn.Place(new Rect(bx, tb.y + 6, 42, bh)); emoteBtn.Style(false);
            bx -= 5 + 42; rulesBtn.Place(new Rect(bx, tb.y + 6, 42, bh)); rulesBtn.Style(false);
            foreach (var b in new[] { rulesBtn, emoteBtn, setBtn }) b.bg.gameObject.SetActive(ui.tools);
            shuffleT.alpha = ui.shuffleOk ? 1 : .4f;
            GlowAt(glowAltar, L.altarMe, ui.glow.HasValue && ui.glow.Value.altar);
            GlowAt(glowPyre, L.pyreMe, ui.glow.HasValue && ui.glow.Value.pyre);

            // 카드: 전장(상대 위 · 나 아래) → 내 핸드. 쓰인 uid를 모아 나머지를 지운다
            var seen = new HashSet<int>();
            laterNow = ui.later;
            int heldBack = 0;   // 아직 안 보인 컴퓨터 수의 카드 중 핸드를 떠난 것 — 상대 핸드 뒷면에 더한다
            if (laterNow != null) foreach (var u in laterNow) if (!op.hand.Exists(h => h != null && h.uid == u)) heldBack++;
            PlaceField(m, op, L.slotsTop, viewer, seen, ui);
            PlaceField(m, me, L.slotsBot, viewer, seen, ui);
            PlaceHand(m, me, L.handMe, viewer, seen, ui);
            var gone = new List<int>();
            foreach (var kv in cards) if (!seen.Contains(kv.Key)) gone.Add(kv.Key);
            foreach (var u in gone) { Kill(cards[u].gameObject); cards.Remove(u); }
            PlaceOppHand(op.hand.Count + heldBack, L.handOpp);
            NoticeChanges(m, viewer);
            ApplyDrops();
            // 고른 카드 테두리
            int su = ui.sel.IsHand ? ui.sel.uid : ui.sel.IsField && ui.sel.slot < me.field.Count && me.field[ui.sel.slot] != null ? me.field[ui.sel.slot].uid : -1;
            Rect sr;
            bool showSel = su >= 0 && su != ui.dragUid && homes.TryGetValue(su, out sr);
            selMark.gameObject.SetActive(showSel);
            if (showSel) { homes.TryGetValue(su, out sr); Gfx.Place(selMark.rectTransform, new Rect(sr.x - 4, sr.y - 4, sr.width + 8, sr.height + 8)); }
        }

        static void GlowAt(Image g, Rect a, bool on)
        {
            g.gameObject.SetActive(on);
            if (on) Gfx.Place(g.rectTransform, new Rect(a.x - 6, a.y - 6, a.width + 12, a.height + 12));
        }

        // ── 누른 자리 찾기(Canvas 왼쪽 위 기준 좌표) ──
        static bool In(Rect r, Vector2 p) { return p.x >= r.xMin && p.x <= r.xMax && p.y >= r.yMin && p.y <= r.yMax; }

        // 맨 위 카드: 내 핸드(오른쪽 것이 위) → 전장
        public bool CardAt(Vector2 p, out int uid, out Zone at)
        {
            for (int i = handOrder.Count - 1; i >= 0; i--)
                if (In(homes[handOrder[i]], p)) { uid = handOrder[i]; at = where[uid]; return true; }
            foreach (var kv in where)
                if (kv.Value.kind == ZoneKind.Slot && In(homes[kv.Key], p)) { uid = kv.Key; at = kv.Value; return true; }
            uid = -1; at = Zone.None; return false;
        }

        public Zone ZoneAt(Vector2 p)
        {
            var L = Layout; int op = 1 - viewerNow;
            for (int i = 0; i < L.slotsBot.Length; i++)
            {
                if (In(Grow(L.slotsBot[i], 4), p)) return Zone.Slot(viewerNow, i);
                if (In(Grow(L.slotsTop[i], 4), p)) return Zone.Slot(op, i);
            }
            if (In(Grow(L.altarMe, 8), p)) return Zone.Altar(viewerNow);
            if (In(Grow(L.altarOpp, 8), p)) return Zone.Altar(op);
            if (In(Grow(L.pyreMe, 8), p)) return Zone.Pyre(viewerNow);
            if (In(Grow(L.pyreOpp, 8), p)) return Zone.Pyre(op);
            if (In(L.handMe, p)) return Zone.Hand(viewerNow);
            return Zone.None;
        }

        public bool OnReady(Vector2 p) { return In(Layout.readyBox, p); }
        public bool OnShuffle(Vector2 p) { return shuffleBtn.gameObject.activeSelf && In(Rect(shuffleBtn.rectTransform), p); }
        public bool OnSpeed(Vector2 p) { return speedBtn.Hit(p, Vector2.zero); }
        public bool OnExit(Vector2 p) { return exitBtn.Hit(p, Vector2.zero); }
        public bool OnRules(Vector2 p) { return rulesBtn.bg.gameObject.activeSelf && rulesBtn.Hit(p, Vector2.zero); }
        public bool OnEmote(Vector2 p) { return emoteBtn.bg.gameObject.activeSelf && emoteBtn.Hit(p, Vector2.zero); }
        public bool OnSettings(Vector2 p) { return setBtn.bg.gameObject.activeSelf && setBtn.Hit(p, Vector2.zero); }
        public Rect EmoteButton { get { var r = emoteBtn.bg.rectTransform; return new Rect(r.anchoredPosition.x, -r.anchoredPosition.y, r.sizeDelta.x, r.sizeDelta.y); } }

        // ── 드로우 날기(drawFly GJ:3732): 덱 자리에서 핸드 자리로, 왼쪽 카드부터 gap 간격 ──
        public float FlyIn(IList<int> uids, float baseDelay = 0)
        {
            var from = Layout.deckMe;
            var order = uids.Where(u => homes.ContainsKey(u)).OrderBy(u => homes[u].x).ToList();
            float end = 0;
            for (int i = 0; i < order.Count; i++)
            {
                float d = baseDelay + Pace.T(Pace.DrawGap * i), dur = Pace.T(Pace.DrawFly);
                flies[order[i]] = new Fly { delay = d, t = 0, dur = dur, from = from };
                end = Mathf.Max(end, d + dur);
                MoveCard(order[i], from.position, from.width / Mathf.Max(1, homes[order[i]].width));
            }
            return end;
        }
        public bool Flying { get { return flies.Count > 0; } }

        // 새 판: 앞 그림 기억을 지운다(다음 그림은 연출 없이 기억만)
        public void ResetFx() { primed = false; drops.Clear(); prevField.Clear(); prevEquip.Clear(); prevCrys[0] = prevCrys[1] = prevBurn[0] = prevBurn[1] = -1; if (Fx != null) Fx.Clear(); }

        HashSet<int> laterNow;
        void NoticeChanges(Match m, int viewer)
        {
            var D = m.D;
            var nowField = new HashSet<int>();
            var nowEquip = new Dictionary<int, string>();
            foreach (var p in m.players)
                foreach (var it in p.field)
                {
                    if (it == null || (laterNow != null && laterNow.Contains(it.uid))) continue;   // 아직 안 보인 컴퓨터 카드는 나타날 때 내려앉는 연출
                    nowField.Add(it.uid);
                    if (it.item.HasValue && it.item.Value != null) nowEquip[it.uid] = it.item.Value.id;
                }
            if (primed)
            {
                float speed = Mathf.Max(.25f, Pace.Speed);
                foreach (var u in nowField)
                {
                    Rect home; CardInst it;
                    if (!homes.TryGetValue(u, out home) || !m.reg.TryGetValue(u, out it) || it == null) continue;
                    CardDef c; D.CARDS.TryGetValue(it.id ?? "", out c);
                    string grade = c != null ? Grades.GradeOf(D, c) : null;
                    if (!prevField.Contains(u))
                    {
                        float dur = DropT / speed;
                        if (FxTier.On) drops[u] = new Drop { dur = dur };
                        CardFx.Land(Fx, home, grade, c != null ? c.el : null, c != null ? c.group : null, dur * DropContact);
                        continue;
                    }
                    string eq, was;
                    nowEquip.TryGetValue(u, out eq); prevEquip.TryGetValue(u, out was);
                    if (eq != null && eq != was)
                    {
                        CardDef ic; D.CARDS.TryGetValue(eq, out ic);
                        CardFx.Equip(Fx, home, ic != null ? Grades.GradeOf(D, ic) : null, ic != null ? ic.group : null);
                    }
                }
                for (int i = 0; i < m.players.Length && i < 2; i++)
                {
                    var p = m.players[i]; bool mine = i == viewer;
                    int cr = p.crystals != null ? p.crystals.Count : 0, bu = p.burn != null ? p.burn.Count : 0;
                    if (prevCrys[i] >= 0 && cr > prevCrys[i]) CardFx.Crystal(Fx, mine ? Layout.altarMe : Layout.altarOpp);
                    if (prevBurn[i] >= 0 && bu > prevBurn[i]) CardFx.Burn(Fx, mine ? Layout.pyreMe : Layout.pyreOpp);
                }
            }
            prevField.Clear(); foreach (var u in nowField) prevField.Add(u);
            prevEquip.Clear(); foreach (var kv in nowEquip) prevEquip[kv.Key] = kv.Value;
            for (int i = 0; i < m.players.Length && i < 2; i++) { prevCrys[i] = m.players[i].crystals != null ? m.players[i].crystals.Count : 0; prevBurn[i] = m.players[i].burn != null ? m.players[i].burn.Count : 0; }
            primed = true;
        }

        // 착지 모습(2.8): 위(카드 높이 .9)에서 1.12배로 가속하며 내려와 56%에 닿고, 가로 1.07 · 세로 .9로 눌렸다 .97 · 1.035로 튀고 멈춘다(바닥 기준)
        public static void DropPose(float k, float h, out float lift, out float sx, out float sy)
        {
            if (k < DropContact) { float e = k / DropContact; e *= e; lift = h * .9f * (1 - e); sx = sy = 1.12f - .12f * e; return; }
            lift = 0;
            if (k < .74f) { float b = Mathf.Sin((k - DropContact) / (.74f - DropContact) * Mathf.PI); sx = 1 + .07f * b; sy = 1 - .1f * b; return; }
            float q = Mathf.Sin((k - .74f) / .26f * Mathf.PI); sx = 1 - .03f * q; sy = 1 + .035f * q;
        }

        void ApplyDrops()
        {
            foreach (var kv in drops)
            {
                Rect home; CardView v;
                if (!homes.TryGetValue(kv.Key, out home) || !cards.TryGetValue(kv.Key, out v)) continue;
                var d = kv.Value; float k = Mathf.Clamp01(d.t / d.dur);
                float lift, sx, sy; DropPose(k, home.height, out lift, out sx, out sy);
                var r = (RectTransform)v.transform;
                r.anchoredPosition = new Vector2(home.center.x - home.width * sx / 2, -(home.yMax - home.height * sy - lift));
                r.localScale = new Vector3(sx, sy, 1);
                v.transform.SetAsLastSibling();
            }
        }

        void TickDrops(float dt)
        {
            if (drops.Count == 0) return;
            var done = new List<int>();
            foreach (var kv in drops) { kv.Value.t += dt; if (kv.Value.t >= kv.Value.dur) done.Add(kv.Key); }
            ApplyDrops();
            foreach (var u in done)
            {
                drops.Remove(u);
                Rect home; CardView v;
                if (homes.TryGetValue(u, out home) && cards.TryGetValue(u, out v)) { var r = (RectTransform)v.transform; r.localScale = Vector3.one; r.anchoredPosition = new Vector2(home.x, -home.y); }
            }
        }

        public void TickFx(float dt)
        {
            if (Fx != null) Fx.Tick(dt);
            TickDrops(dt);
            if (flies.Count == 0) return;
            var done = new List<int>();
            foreach (var kv in flies)
            {
                var f = kv.Value; Rect home;
                if (!homes.TryGetValue(kv.Key, out home) || !cards.ContainsKey(kv.Key)) { done.Add(kv.Key); continue; }
                if (f.delay > 0) { f.delay -= dt; MoveCard(kv.Key, f.from.position, f.from.width / home.width); continue; }
                f.t += dt;
                float k = Mathf.Clamp01(f.t / f.dur), e = 1 - (1 - k) * (1 - k) * (1 - k);
                var pos = Vector2.Lerp(f.from.position, home.position, e);
                MoveCard(kv.Key, pos, Mathf.Lerp(f.from.width / home.width, 1, e));
                if (k >= 1) done.Add(kv.Key);
            }
            foreach (var u in done) { flies.Remove(u); CardView v; if (cards.TryGetValue(u, out v)) ((RectTransform)v.transform).localScale = Vector3.one; }
        }

        // 핸드에서 x 자리에 놓으면 몇 번째가 되나(끄는 카드 빼고)
        public int HandIndexAt(float x, int dragUid)
        {
            int k = 0;
            foreach (var u in handOrder) if (u != dragUid && homes[u].center.x < x) k++;
            return k;
        }

        public IReadOnlyList<int> HandOrder { get { return handOrder; } }
        public bool HomeOf(int uid, out Rect r) { return homes.TryGetValue(uid, out r); }

        static Rect Grow(Rect r, float d) { return new Rect(r.x - d, r.y - d, r.width + 2 * d, r.height + 2 * d); }
        static Rect Rect(RectTransform t) { var a = t.anchoredPosition; var s = t.sizeDelta; return new Rect(a.x, -a.y, s.x, s.y); }

        // 카드를 왼쪽 위 기준 (x, y)에 — 끄는 카드 · 돌아가는 카드
        public void MoveCard(int uid, Vector2 topLeft, float scale = 1)
        {
            CardView v;
            if (!cards.TryGetValue(uid, out v)) return;
            var r = (RectTransform)v.transform;
            r.anchoredPosition = new Vector2(topLeft.x, -topLeft.y);
            r.localScale = new Vector3(scale, scale, 1);
            v.transform.SetAsLastSibling();
        }

        static string GroupName(GameData D, string g)
        {
            if (g == null || D.T.GROUPS == null || !D.T.GROUPS.ContainsKey(g)) return g ?? "";
            var gd = D.T.GROUPS[g];
            return string.IsNullOrEmpty(gd.@short) ? gd.name : gd.@short;
        }

        // 가운데 띠 글(phaseText GJ:2778): AI 대전에서 상대가 준비 중이면 "상대 차례"
        static void PhaseLine(Match m, int viewer, out string phase, out string ready, out bool hot)
        {
            var A = m.players[m.attacker]; var Df = m.players[1 - m.attacker];
            int pi = m.phase == "atkPrep" ? m.attacker : m.phase == "defPrep" ? 1 - m.attacker : -1;
            hot = false;
            if (pi >= 0 && pi != viewer) { phase = "상대 차례"; ready = m.players[pi].name + " 준비 중"; return; }
            if (m.phase == "atkPrep") { phase = "내 공격 준비"; ready = "준비 완료"; hot = true; return; }
            if (m.phase == "defPrep") { phase = "내 방어 준비"; ready = "준비 완료"; hot = true; return; }
            if (m.phase == "combat") { phase = "전투"; ready = A.name + " → " + Df.name; return; }
            if (m.phase == "over") { phase = "경기 종료"; ready = m.winner.HasValue ? m.players[m.winner.Value].name + " 승리" : ""; return; }
            phase = ""; ready = "";
        }

        void CoverBg(Vector2 canvas)
        {
            // 배경: 화면을 덮게(cover) 늘리고 세로 60% 자리를 맞춘다(웹 .board background-position 50% 60%)
            var s = bg.sprite;
            if (s == null) { Gfx.Fill(bg.rectTransform); bg.color = Theme.Night; return; }
            float ar = s.rect.width / s.rect.height, w = canvas.x, h = w / ar;
            if (h < canvas.y) { h = canvas.y; w = h * ar; }
            Gfx.Place(bg.rectTransform, new Rect((canvas.x - w) / 2, (canvas.y - h) * .6f, w, h));
        }

        CardView Card(CardInst it, CardSize size)
        {
            CardView v;
            if (cards.TryGetValue(it.uid, out v) && v.Size != size) { Kill(v.gameObject); cards.Remove(it.uid); v = null; }
            if (v == null) { v = CardView.Create(cardLayer, size); v.name = "Card" + it.uid; cards[it.uid] = v; }
            return v;
        }

        void PlaceField(Match m, Player p, Rect[] slots, int viewer, HashSet<int> seen, BoardUi ui)
        {
            for (int i = 0; i < p.field.Count && i < slots.Length; i++)
            {
                var it = p.field[i];
                if (it == null || (ui.later != null && ui.later.Contains(it.uid))) continue;
                var v = Card(it, CardSize.Field);
                v.Bind(CardFace.Of(m, it, viewer, CardSize.Field));
                if (it.uid != ui.dragUid) PutAt(v, slots[i]);
                homes[it.uid] = slots[i]; where[it.uid] = Zone.Slot(p.idx, i);
                seen.Add(it.uid);
            }
        }

        // 내 핸드: 카드 폭 = 높이 맞춤(최대 130), 넘치면 겹친다
        void PlaceHand(Match m, Player p, Rect a, int viewer, HashSet<int> seen, BoardUi ui)
        {
            int n = p.hand.Count;
            if (n == 0) return;
            float w = Mathf.Min(130, (a.height - 4) / 1.4f), gap = 8;
            float step = n == 1 ? 0 : Mathf.Min(w + gap, (a.width - w) / (n - 1));
            float total = w + step * (n - 1), x0 = a.x + (a.width - total) / 2;
            for (int i = 0; i < n; i++)
            {
                var it = p.hand[i];
                var v = Card(it, CardSize.Hand);
                v.Bind(CardFace.Of(m, it, viewer, CardSize.Hand));
                bool raised = ui.sel.IsHand && ui.sel.uid == it.uid;
                var home = new Rect(x0 + step * i, a.y + 4 - (raised ? RaiseSel : 0), w, w * 1.4f);
                if (it.uid != ui.dragUid && !flies.ContainsKey(it.uid)) { PutAt(v, home); v.transform.SetAsLastSibling(); }
                else if (flies.ContainsKey(it.uid)) v.SetWidth(w);
                homes[it.uid] = home; where[it.uid] = Zone.Hand(p.idx); handOrder.Add(it.uid);
                seen.Add(it.uid);
            }
        }

        void PlaceOppHand(int n, Rect a)
        {
            OppHandBacks = n;
            float h = a.height - 4, w = h / 1.4f;
            float step = n <= 1 ? 0 : Mathf.Min(w + 4, (a.width - w) / (n - 1));
            float total = w + step * Mathf.Max(0, n - 1), x0 = a.x + (a.width - total) / 2;
            var back = ArtLib.CardBack(false);
            while (backs.Count < n) backs.Add(Gfx.Image(backLayer, "Back" + backs.Count, back, Color.white));
            for (int i = 0; i < backs.Count; i++)
            {
                backs[i].gameObject.SetActive(i < n);
                if (i < n) Gfx.Place(backs[i].rectTransform, new Rect(x0 + step * i, a.y + 2, w, h));
            }
        }

        static void PutAt(CardView v, Rect a)
        {
            var r = (RectTransform)v.transform;
            v.SetWidth(a.width);
            r.localScale = Vector3.one;
            r.anchorMin = r.anchorMax = new Vector2(0, 1); r.pivot = new Vector2(0, 1);
            r.anchoredPosition = new Vector2(a.x, -a.y);
        }

        static void Kill(GameObject g) { if (Application.isPlaying) Destroy(g); else DestroyImmediate(g); }
    }
}
