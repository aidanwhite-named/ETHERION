using System.Collections.Generic;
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
    public sealed class BoardView : MonoBehaviour
    {
        RectTransform root, slotLayer, cardLayer, backLayer;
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
            backLayer = Gfx.Fill(Gfx.Node(root, "OppHand"));
            cardLayer = Gfx.Fill(Gfx.Node(root, "Cards"));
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

        public void Render(Match m, int viewer)
        {
            var L = BoardLayout.Compute(CanvasSize());
            Layout = L;
            var D = m.D;
            var me = m.players[viewer]; var op = m.players[1 - viewer];
            CoverBg(L.canvas);

            for (int i = 0; i < 5; i++)
            {
                Gfx.Place(slotTop[i].rectTransform, L.slotsTop[i]); Gfx.Place(slotBot[i].rectTransform, L.slotsBot[i]);
                slotTop[i].gameObject.SetActive(i < D.RULES.slots); slotBot[i].gameObject.SetActive(i < D.RULES.slots);
            }

            PlateOpp.Set(L.plateOpp, op.name, GroupName(D, op.group), op.isAI == true, m.attacker == op.idx, ArtLib.Ui("banner/" + op.group));
            PlateMe.Set(L.plateMe, me.name, GroupName(D, me.group), me.isAI == true, m.attacker == me.idx, ArtLib.Ui("banner/" + me.group));
            AltarOpp.Set(L.altarOpp, MatchFlow.Ether(m, op), MatchFlow.EtherTotal(m, op));
            AltarMe.Set(L.altarMe, MatchFlow.Ether(m, me), MatchFlow.EtherTotal(m, me));
            PyreOpp.Set(L.pyreOpp, op.burn.Count, false);
            PyreMe.Set(L.pyreMe, me.burn.Count, true);
            DeckOpp.Set(L.deckOpp, op.deck.Count);
            DeckMe.Set(L.deckMe, me.deck.Count);
            LifeOpp.Set(L.lifeOpp, op.life, D.RULES.lifeCap, op.hand.Count, true);
            LifeMe.Set(L.lifeMe, me.life, D.RULES.lifeCap, me.hand.Count, false);
            string phase, ready; bool hot;
            PhaseLine(m, viewer, out phase, out ready, out hot);
            Mid.Set(L, m.turn, phase, ready, hot);

            // 카드: 전장(상대 위 · 나 아래) → 내 핸드. 쓰인 uid를 모아 나머지를 지운다
            var seen = new HashSet<int>();
            PlaceField(m, op, L.slotsTop, viewer, seen);
            PlaceField(m, me, L.slotsBot, viewer, seen);
            PlaceHand(m, me, L.handMe, viewer, seen);
            var gone = new List<int>();
            foreach (var kv in cards) if (!seen.Contains(kv.Key)) gone.Add(kv.Key);
            foreach (var u in gone) { Kill(cards[u].gameObject); cards.Remove(u); }
            PlaceOppHand(op.hand.Count, L.handOpp);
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

        void PlaceField(Match m, Player p, Rect[] slots, int viewer, HashSet<int> seen)
        {
            for (int i = 0; i < p.field.Count && i < slots.Length; i++)
            {
                var it = p.field[i];
                if (it == null) continue;
                var v = Card(it, CardSize.Field);
                v.Bind(CardFace.Of(m, it, viewer, CardSize.Field));
                PutAt(v, slots[i]);
                seen.Add(it.uid);
            }
        }

        // 내 핸드: 카드 폭 = 높이 맞춤(최대 130), 넘치면 겹친다
        void PlaceHand(Match m, Player p, Rect a, int viewer, HashSet<int> seen)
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
                PutAt(v, new Rect(x0 + step * i, a.y + 4, w, w * 1.4f));
                v.transform.SetAsLastSibling();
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
            r.anchorMin = r.anchorMax = new Vector2(0, 1); r.pivot = new Vector2(0, 1);
            r.anchoredPosition = new Vector2(a.x, -a.y);
        }

        static void Kill(GameObject g) { if (Application.isPlaying) Destroy(g); else DestroyImmediate(g); }
    }
}
