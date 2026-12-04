using System;
using System.Collections.Generic;
using System.Linq;
using Etherion.Core.Ai;
using Etherion.Core.Data;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Etherion.Client
{
    // 6단계 Task 6: 합성소(웹 Forge.open · PC 배치) — 상점 · 덱 조정실 위에 뜨는 창.
    //   머리: ETHER FORGE · 순례의 인장 · 운명의 구슬 · 강화/승화 탭 · 닫기. 왼쪽 합성대: 재료 세 칸 → 결과(강화 카드 · 승화는 “?”) · 인장 칸 · 구슬 넣기 · 확률 보기 · 글 · [합성].
    //   오른쪽: 깃발 칩 · 지금 합칠 수 있는 것만 · 고를 카드 격자(재료 n/3 · 합칠 수 있음 표식 · 다 됨 ✓). 합성은 서버(upgradeCard · fuseRare) → 연출(ForgeFx) → 다시 그림.
    public sealed class ForgeScreen
    {
        const float TileW = 104, CardW = 96, CardH = 134, TileH = 160, Gap = 10, SlotW = 140, SlotH = 196;
        readonly GameData D;
        readonly RectTransform root, clip, content;
        readonly Image panel, seals, orbs, gridBox; readonly TMP_Text eyebrow, title, sealsT, orbsT, msg, resCap, sealNeed, empty;
        readonly FlatButton tabUp, tabRare, close, go, orbBtn, oddsBtn;
        readonly Image[] slot = new Image[3]; readonly CardView[] slotCard = new CardView[3]; readonly TMP_Text[] slotT = new TMP_Text[3];
        readonly Image resBox; readonly CardView resCard; readonly TMP_Text resT, arrow;
        readonly List<FilterChip> groupChips = new List<FilterChip>(); readonly CheckBox readyOnly;
        readonly List<Tile> pool = new List<Tile>();
        readonly RectTransform oddsRoot; readonly Image oddsPanel; readonly TMP_Text oddsHead, oddsBody; readonly FlatButton oddsClose; readonly List<(TMP_Text t, Image bg, Image bar)> oddsRows = new List<(TMP_Text, Image, Image)>();
        public readonly ForgeFx Fx;
        Vector2 canvas; Rect panelR, clipR, oddsR; float scroll, contentH; int cols = 1;
        List<ForgeData.Cand> all = new List<ForgeData.Cand>(), shown = new List<ForgeData.Cand>();
        Vector2 downAt; float downScroll; bool downIn, moved, busy;
        sealed class Tile { public RectTransform node; public CardView card; public Image cnt, rdy, ring; public TMP_Text cntT, rdyT; public string id; public Rect content; }

        public ForgeData F { get; private set; }
        public string Mode = "up", Group = "", Pick;
        public bool Orb, Ready;
        public readonly HashSet<string> Changed = new HashSet<string>();
        public Net Net;
        public Action<string> Toast;
        public Action<HashSet<string>> Closed;   // 닫힘 — 바뀐 카드(없으면 빈 모음)
        public bool Open { get { return root.gameObject.activeSelf; } }
        public bool OddsOpen { get { return oddsRoot.gameObject.activeSelf; } }
        public bool Busy { get { return busy || Fx.Open; } }

        public ForgeScreen(RectTransform parent, GameData d)
        {
            D = d;
            root = Gfx.Fill(Gfx.Node(parent, "Forge"));
            var dim = Gfx.Image(root, "Dim", null, new Color(0, 0, 0, .74f)); Gfx.Fill(dim.rectTransform);
            panel = Gfx.Image(root, "Panel", Gfx.Rounded(), new Color(.05f, .055f, .085f, .98f)); Gfx.Outline(panel.rectTransform, Theme.Gold);
            eyebrow = Gfx.Text(root, "Eyebrow", Theme.Number, 12, Theme.Gold, TextAlignmentOptions.MidlineLeft); eyebrow.characterSpacing = 3; eyebrow.text = "ETHER FORGE";
            title = Gfx.Text(root, "Title", Theme.Body, 28, Theme.GoldHi, TextAlignmentOptions.MidlineLeft); title.text = "합성소";
            seals = Gfx.Image(root, "Seals", Gfx.Rounded(), new Color(.16f, .07f, .04f, .94f)); Gfx.Outline(seals.rectTransform, new Color(.85f, .45f, .3f, .7f));
            sealsT = Gfx.Text(seals.rectTransform, "T", Theme.Body, 14, new Color(1f, .78f, .66f), TextAlignmentOptions.Center); Gfx.Fill(sealsT.rectTransform);
            orbs = Gfx.Image(root, "Orbs", Gfx.Rounded(), new Color(.05f, .08f, .18f, .94f)); Gfx.Outline(orbs.rectTransform, new Color(.42f, .66f, 1f, .7f));
            orbsT = Gfx.Text(orbs.rectTransform, "T", Theme.Body, 14, new Color(.75f, .86f, 1f), TextAlignmentOptions.Center); Gfx.Fill(orbsT.rectTransform);
            tabUp = new FlatButton(root, "TabUp", "", 15); tabRare = new FlatButton(root, "TabRare", "", 15);
            close = new FlatButton(root, "Close", "닫기", 15);
            for (int k = 0; k < 3; k++)
            {
                slot[k] = Gfx.Image(root, "Slot" + k, Gfx.Rounded(), new Color(1, 1, 1, .05f)); Gfx.Outline(slot[k].rectTransform, Theme.LineGold);
                slotCard[k] = CardView.Create(slot[k].rectTransform, CardSize.Hand); slotCard[k].SetWidth(SlotW - 8);
                Gfx.Place((RectTransform)slotCard[k].transform, new Rect(4, 4, SlotW - 8, (SlotW - 8) * CardView.Ratio));
                slotT[k] = Gfx.Text(slot[k].rectTransform, "T", Theme.Body, 15, Theme.Muted, TextAlignmentOptions.Center); Gfx.Fill(slotT[k].rectTransform, 6, 0, 6, 0); slotT[k].textWrappingMode = TextWrappingModes.Normal;
            }
            arrow = Gfx.Text(root, "Arrow", Theme.Body, 34, Theme.Gold, TextAlignmentOptions.Center); arrow.text = "→";
            resBox = Gfx.Image(root, "Res", Gfx.Rounded(), new Color(.1f, .16f, .2f, .9f)); Gfx.Outline(resBox.rectTransform, Theme.Ether);
            resCard = CardView.Create(resBox.rectTransform, CardSize.Hand); resCard.SetWidth(SlotW - 8);
            Gfx.Place((RectTransform)resCard.transform, new Rect(4, 4, SlotW - 8, (SlotW - 8) * CardView.Ratio));
            resT = Gfx.Text(resBox.rectTransform, "T", Theme.Body, 15, Theme.Ink, TextAlignmentOptions.Center); Gfx.Fill(resT.rectTransform, 6, 0, 6, 0); resT.textWrappingMode = TextWrappingModes.Normal;
            resCap = Gfx.Text(root, "ResCap", Theme.Body, 13, Theme.Ink2, TextAlignmentOptions.TopLeft); resCap.textWrappingMode = TextWrappingModes.Normal;
            sealNeed = Gfx.Text(root, "SealNeed", Theme.Body, 13, new Color(1f, .78f, .66f), TextAlignmentOptions.MidlineLeft);
            orbBtn = new FlatButton(root, "OrbBtn", "", 14); oddsBtn = new FlatButton(root, "OddsBtn", "확률 보기", 14);
            msg = Gfx.Text(root, "Msg", Theme.Body, 15, Theme.Ink, TextAlignmentOptions.TopLeft); msg.textWrappingMode = TextWrappingModes.Normal;
            go = new FlatButton(root, "Go", "합성", 18);
            gridBox = Gfx.Image(root, "GridBox", Gfx.Rounded(), new Color(0, 0, 0, .25f));
            readyOnly = new CheckBox(root, "ReadyOnly", "지금 합칠 수 있는 것만");
            foreach (var g in D.Manifest.groups) groupChips.Add(new FilterChip(root, "G_" + g, 12) { key = g });
            groupChips.Insert(0, new FilterChip(root, "G_all", 12) { key = "" });
            clip = Gfx.Node(root, "Clip"); clip.gameObject.AddComponent<RectMask2D>();
            content = Gfx.Node(clip, "Grid"); Gfx.Place(content, new Rect(0, 0, 10, 10));
            empty = Gfx.Text(clip, "Empty", Theme.Body, 15, Theme.Muted, TextAlignmentOptions.Center); empty.textWrappingMode = TextWrappingModes.Normal;

            oddsRoot = Gfx.Fill(Gfx.Node(root, "Odds"));
            var od = Gfx.Image(oddsRoot, "Dim", null, new Color(0, 0, 0, .6f)); Gfx.Fill(od.rectTransform);
            oddsPanel = Gfx.Image(oddsRoot, "Panel", Gfx.Rounded(), new Color(.04f, .06f, .12f, .99f)); Gfx.Outline(oddsPanel.rectTransform, new Color(.42f, .66f, 1f, .9f));
            oddsHead = Gfx.Text(oddsRoot, "Head", Theme.Body, 22, Theme.GoldHi, TextAlignmentOptions.MidlineLeft);
            oddsBody = Gfx.Text(oddsRoot, "Body", Theme.Body, 14, Theme.Ink, TextAlignmentOptions.TopLeft); oddsBody.textWrappingMode = TextWrappingModes.Normal; oddsBody.lineSpacing = 4;
            oddsClose = new FlatButton(oddsRoot, "Close", "닫기", 15);
            oddsRoot.gameObject.SetActive(false);
            Fx = new ForgeFx(root, D);
            root.gameObject.SetActive(false);
        }

        public void Show(Vector2 size, JObject me, Net net, string pick = null, string mode = null, string group = null)
        {
            canvas = size; Net = net;
            F = new ForgeData(D, ShopMeta.Shared, me);
            Changed.Clear(); Orb = false; Ready = false; scroll = 0;
            Pick = pick != null && D.CARDS.ContainsKey(pick) ? F.BaseOf(pick) : null;
            Mode = (Pick != null ? F.KindOf(Pick) : null) ?? mode ?? "up";
            Group = group ?? (Pick != null ? D.CARDS[Pick].group : "");
            root.gameObject.SetActive(true); root.SetAsLastSibling();
            oddsRoot.gameObject.SetActive(false); Fx.Hide();
            Sfx.Play("forge_open", .6f);
            Layout(); Draw();
        }
        public void Refresh(JObject me) { if (F == null) return; F.Me = me; if (Open && !Fx.Open) Draw(); }
        public void Hide() { root.gameObject.SetActive(false); Fx.Hide(); downIn = false; }
        public void Close()
        {
            if (!Open) return;
            Hide();
            Closed?.Invoke(new HashSet<string>(Changed));
        }

        void Layout()
        {
            float W = canvas.x, H = canvas.y, top = TopBar.Height + 8;
            panelR = new Rect(24, top, W - 48, H - top - 12);
            Gfx.Place(panel.rectTransform, panelR);
            float x = panelR.x + 24, y = panelR.y + 12;
            Gfx.Place(eyebrow.rectTransform, new Rect(x, y, 200, 16));
            Gfx.Place(title.rectTransform, new Rect(x, y + 16, 160, 36));
            Gfx.Place(seals.rectTransform, new Rect(x + 150, y + 14, 150, 34));
            Gfx.Place(orbs.rectTransform, new Rect(x + 310, y + 14, 150, 34));
            tabUp.Place(new Rect(panelR.center.x - 70 - 220 + 220, y + 8, 260, 46));
            tabRare.Place(new Rect(panelR.center.x + 200, y + 8, 260, 46));
            close.Place(new Rect(panelR.xMax - 24 - 100, y + 10, 100, 40)); close.Style(false);
            // 합성대(왼쪽)
            float bx = panelR.x + 24, by = panelR.y + 80, bw = 660;
            for (int k = 0; k < 3; k++) Gfx.Place(slot[k].rectTransform, new Rect(bx + k * (SlotW + 12), by, SlotW, SlotH));
            Gfx.Place(arrow.rectTransform, new Rect(bx + 3 * (SlotW + 12), by + SlotH / 2 - 24, 50, 48));
            Gfx.Place(resBox.rectTransform, new Rect(bx + 3 * (SlotW + 12) + 54, by, SlotW, SlotH));
            float rx = bx + 3 * (SlotW + 12) + 54 + SlotW + 14;
            Gfx.Place(resCap.rectTransform, new Rect(bx, by + SlotH + 10, bw, 40));
            Gfx.Place(sealNeed.rectTransform, new Rect(bx, by + SlotH + 52, 300, 24));
            orbBtn.Place(new Rect(bx, by + SlotH + 50, 170, 36));
            oddsBtn.Place(new Rect(bx + 180, by + SlotH + 50, 120, 36));
            Gfx.Place(msg.rectTransform, new Rect(bx, by + SlotH + 96, bw, 70));
            go.Place(new Rect(bx, panelR.yMax - 70, 220, 52));
            // 고를 카드(오른쪽)
            float gx = panelR.x + 24 + bw + 24, gw = panelR.xMax - 24 - gx;
            Gfx.Place(gridBox.rectTransform, new Rect(gx - 8, panelR.y + 72, gw + 16, panelR.yMax - panelR.y - 84));
            clipR = new Rect(gx, panelR.y + 152, gw, panelR.yMax - (panelR.y + 152) - 18);
            Gfx.Place(clip, clipR);
            Gfx.Place(empty.rectTransform, new Rect(20, 30, clipR.width - 40, 60));
            cols = Mathf.Max(1, (int)((clipR.width + Gap) / (TileW + Gap)));
            float ow = Mathf.Min(620, W - 120), oh = Mathf.Min(560, H - TopBar.Height - 40);
            oddsR = new Rect((W - ow) / 2, TopBar.Height + 16, ow, oh);
        }

        static readonly Color UpC = new Color32(0x5f, 0xd6, 0xc4, 0xff), RareC = new Color32(0x6a, 0xa8, 0xff, 0xff);
        public static Color KindColor(string mode) { return mode == "rare" ? RareC : UpC; }

        public void Draw()
        {
            if (!Open || F == null) return;
            var fu = F.F; int N = F.Cost;
            sealsT.text = "인장 <b>" + F.Seals + "</b> <size=80%>순례의 인장</size>";
            orbsT.text = "구슬 <b>" + F.Orbs + "</b> <size=80%>" + fu.orbName + "</size>";
            tabUp.label.text = "<b>강화</b>  <size=80%>일반 3장 → 강화 카드</size>"; tabUp.Style(Mode == "up");
            tabRare.label.text = "<b>승화</b>  <size=80%>고급 3장 → 레어 뽑기</size>"; tabRare.Style(Mode == "rare");
            all = F.Candidates(Mode);
            var groups = all.Select(x => x.c.group).Distinct().ToList();
            if (Group != "" && !groups.Contains(Group)) Group = "";
            shown = all.Where(x => (Group == "" || x.c.group == Group) && (!Ready || x.ch.ok)).ToList();
            if (Pick != null && (F.KindOf(Pick) != Mode || F.Have(Pick) <= 0)) Pick = null;
            var P = Pick != null ? all.Find(x => x.c.id == Pick) : null;
            ForgeData.Check ch = P == null ? null : Mode == "rare" && Orb ? F.FuseCheck(P.c.id, true) : P.ch;
            var b = P != null ? P.c : null;
            // 세 칸
            for (int k = 0; k < 3; k++)
            {
                bool fill = P != null && k < P.free;
                slotCard[k].gameObject.SetActive(fill); if (fill) slotCard[k].Bind(CardFace.Of(D, b));
                slotT[k].gameObject.SetActive(!fill);
                slotT[k].text = P != null ? "<size=160%>부족</size>\n<size=80%>재료 없음</size>" : "<size=200%>+</size>\n<size=80%>카드를 고르세요</size>";
                slot[k].transform.Find("Line").GetComponent<Image>().color = fill ? KindColor(Mode) : P != null ? new Color(.94f, .42f, .36f, .6f) : Theme.LineGold;
            }
            // 결과
            Color kc = KindColor(Mode);
            resBox.transform.Find("Line").GetComponent<Image>().color = kc;
            orbBtn.bg.gameObject.SetActive(Mode == "rare"); oddsBtn.bg.gameObject.SetActive(Mode == "rare");
            sealNeed.gameObject.SetActive(Mode == "up");
            if (Mode == "up")
            {
                var up = b != null ? F.UpOf(b.id) : null;
                resCard.gameObject.SetActive(up != null); resT.gameObject.SetActive(up == null);
                if (up != null) { var u = D.CARDS[up]; resCard.Bind(CardFace.Of(D, u)); resCap.text = "강화 · Lv " + b.lv + " → " + u.lv + " · 유지비 " + b.up + " → " + u.up + " · 어떤 아이템이든 장착"; }
                else { resT.text = "<color=#5fd6c4><size=160%>◆</size></color>\n강화 카드"; resCap.text = "일반 카드 3장 + 순례의 인장 " + fu.seals + "개로 그 카드의 강화판이 됩니다."; }
                int have = F.Seals; var sb = new System.Text.StringBuilder();
                for (int k = 0; k < fu.seals; k++) sb.Append(k < have ? "<color=#ffb98f>●</color> " : "<color=#5a4a40>●</color> ");
                sealNeed.text = sb + " 인장 <b>" + Mathf.Min(have, fu.seals) + "</b>/" + fu.seals;
            }
            else
            {
                resCard.gameObject.SetActive(false); resT.gameObject.SetActive(true);
                string gname = b != null ? D.T.GROUPS[b.group].name + "\n" : "";
                resT.text = "<color=#6aa8ff><size=200%>?</size></color>\n" + gname + (Orb ? "좋은 레어\n<size=80%>· 유니크</size>" : "레어 1장");
                resCap.text = Orb ? fu.orbName + ": 센 레어만 나오고, " + Mathf.RoundToInt((float)(fu.orbUnique * 100)) + "% 확률로 유니크." : b != null ? "같은 깃발 레어 가운데 하나 — 센 카드일수록 드뭅니다." : "고급 카드 3장이 같은 깃발 레어 1장이 됩니다.";
                orbBtn.label.text = (Orb ? "구슬 넣음" : "구슬 넣기") + "  <b>" + F.Orbs + "</b>"; orbBtn.Enabled = F.Orbs > 0 || Orb; orbBtn.Style(Orb);
                oddsBtn.Enabled = b != null; oddsBtn.Style(false);
            }
            // 글 · 합성
            if (b == null) msg.text = "아래에서 " + (Mode == "up" ? "일반" : "고급") + " 카드를 고르세요.\n<size=88%><color=#8a8577>재료는 저장한 덱 · 덱 초안에 들지 않은 장수에서만 씁니다.</color></size>";
            else if (ch.ok) msg.text = "“" + b.name + "” " + N + "장" + (Mode == "up" ? " · 순례의 인장 " + fu.seals + "개" : Orb ? " · " + fu.orbName + " 1개" : "") + "이 사라지고 " + (Mode == "up" ? "강화 카드 “" + D.CARDS[F.UpOf(b.id)].name + "” 1장" : D.T.GROUPS[b.group].name + " " + (Orb ? "좋은 레어 또는 유니크" : "레어") + " 1장") + "이 됩니다. 되돌릴 수 없습니다.";
            else msg.text = "<color=#ef6a5c>" + ch.msg + "</color>";
            go.Enabled = ch != null && ch.ok && !busy; go.Style(true);
            go.label.text = (Mode == "up" ? "◆ " : "◇ ") + "합성";
            // 거르기
            float cx = clipR.x, cy = panelR.y + 84;
            foreach (var c in groupChips)
            {
                bool vis = c.key == "" || groups.Contains(c.key);
                if (!vis) { c.Hide(); continue; }
                float w = c.Want(c.key == "" ? "모든 깃발" : D.T.GROUPS[c.key].name);
                if (cx + w > clipR.xMax) { cx = clipR.x; cy += 30; }
                c.Place(new Rect(cx, cy, w, 26)); c.Style(Group == c.key, Theme.Gold); cx += w + 5;
            }
            readyOnly.On = Ready; readyOnly.Refresh();
            readyOnly.label.text = "지금 합칠 수 있는 것만  <b>" + all.Count(x => x.ch.ok) + "</b>";
            readyOnly.Place(new Rect(clipR.x, panelR.y + 120, 300, 26));
            empty.gameObject.SetActive(shown.Count == 0);
            string from = Mode == "up" ? "일반" : "고급", name = Mode == "up" ? "강화" : "승화";
            empty.text = all.Count > 0 ? "이 조건의 카드가 없습니다." : "가진 " + from + " 카드 가운데 " + name + " 합성에 쓸 카드가 없습니다.\n<size=85%>상점에서 카드를 사거나 대전 보상으로 모으세요.</size>";
            contentH = ((shown.Count + cols - 1) / cols) * (TileH + Gap);
            Clamp();
            foreach (var t in pool) t.id = null;
            Fill();
        }

        void Fill()
        {
            content.anchoredPosition = new Vector2(0, scroll);
            int r0 = Mathf.Max(0, (int)(scroll / (TileH + Gap)) - 1), r1 = (int)((scroll + clipR.height) / (TileH + Gap)) + 1;
            int i0 = r0 * cols, i1 = Mathf.Min(shown.Count, (r1 + 1) * cols);
            var want = new HashSet<string>(); for (int i = i0; i < i1; i++) want.Add(shown[i].c.id);
            foreach (var t in pool) if (t.id != null && !want.Contains(t.id)) t.id = null;
            for (int i = i0; i < i1; i++)
            {
                var x = shown[i];
                var t = pool.Find(p => p.id == x.c.id) ?? pool.Find(p => p.id == null) ?? NewTile();
                bool rebind = t.id != x.c.id; t.id = x.c.id;
                t.content = new Rect((i % cols) * (TileW + Gap), (i / cols) * (TileH + Gap), TileW, TileH);
                Gfx.Place(t.node, t.content); t.node.gameObject.SetActive(true);
                if (rebind) t.card.Bind(CardFace.Of(D, x.c));
                t.cntT.text = x.done ? "✓" : x.free + "<size=75%>/" + F.Cost + "</size>";
                t.cnt.color = x.ch.ok ? KindColor(Mode) * new Color(1, 1, 1, .95f) : new Color(0, 0, 0, .78f);
                t.cntT.color = x.ch.ok ? new Color(.05f, .08f, .1f) : x.done ? Theme.Good : Theme.Ink;
                t.rdy.gameObject.SetActive(x.ch.ok);
                t.ring.gameObject.SetActive(Pick == x.c.id); t.ring.color = KindColor(Mode);
                t.card.GetComponent<CanvasGroup>().alpha = x.ch.ok ? 1 : x.done ? .45f : .78f;
            }
            foreach (var t in pool) if (t.id == null) t.node.gameObject.SetActive(false);
        }

        Tile NewTile()
        {
            var t = new Tile();
            t.node = Gfx.Node(content, "Tile" + pool.Count);
            t.ring = Gfx.Image(t.node, "Ring", Gfx.Rounded(), Color.white); Gfx.Place(t.ring.rectTransform, new Rect(0, 0, TileW, CardH + 8));
            t.card = CardView.Create(t.node, CardSize.Hand); t.card.SetWidth(CardW);
            Gfx.Place((RectTransform)t.card.transform, new Rect((TileW - CardW) / 2, 4, CardW, CardH));
            t.cnt = Gfx.Image(t.node, "Cnt", Gfx.Rounded(), Color.black); Gfx.Place(t.cnt.rectTransform, new Rect(TileW / 2 - 26, CardH - 4, 52, 22));
            t.cntT = Gfx.Text(t.cnt.rectTransform, "T", Theme.Number, 13, Theme.Ink, TextAlignmentOptions.Center); Gfx.Fill(t.cntT.rectTransform);
            t.rdy = Gfx.Image(t.node, "Rdy", Gfx.Circle(), new Color(1f, .85f, .4f)); Gfx.Place(t.rdy.rectTransform, new Rect(TileW - 24, 0, 22, 22));
            t.rdyT = Gfx.Text(t.rdy.rectTransform, "T", Theme.Body, 13, new Color(.2f, .12f, .02f), TextAlignmentOptions.Center); Gfx.Fill(t.rdyT.rectTransform); t.rdyT.text = "◆";
            pool.Add(t);
            return t;
        }

        void Clamp() { scroll = Mathf.Clamp(scroll, 0, Mathf.Max(0, contentH - clipR.height)); }

        // ── 확률 ──
        public void ShowOdds()
        {
            if (Pick == null || Mode != "rare") return;
            var b = D.CARDS[Pick]; var fu = F.F; var odds = F.Odds(Pick, Orb);
            oddsRoot.gameObject.SetActive(true); oddsRoot.SetAsLastSibling();
            Gfx.Place(oddsPanel.rectTransform, oddsR);
            Gfx.Place(oddsHead.rectTransform, new Rect(oddsR.x + 24, oddsR.y + 12, oddsR.width - 48, 34));
            oddsHead.text = D.T.GROUPS[b.group].name + " 승화 확률" + (Orb ? " <size=70%>· " + fu.orbName + "</size>" : "");
            var sb = new System.Text.StringBuilder();
            sb.Append("<size=88%><color=#8a8577>").Append(Orb ? "“" + b.name + "” " + F.Cost + "장 + " + fu.orbName + " 1개 → 아래 가운데 1장. 이 깃발 레어 가운데 센 쪽만 같은 확률로 나오고, " + Mathf.RoundToInt((float)(fu.orbUnique * 100)) + "%는 이 깃발 유니크입니다." : "“" + b.name + "” " + F.Cost + "장 → 아래 가운데 1장. 센 카드(카드 점수 = 등급 + 레벨이 높은 카드)일수록 드뭅니다.").Append(" 이미 다 가진 카드는 빠지고 나머지가 나눠 갖습니다. 뽑기는 서버가 합니다.</color></size>\n\n");
            oddsBody.text = sb.ToString();
            float iw = oddsR.width - 48;
            float ih = oddsBody.GetPreferredValues(oddsBody.text, iw, 0).y;
            Gfx.Place(oddsBody.rectTransform, new Rect(oddsR.x + 24, oddsR.y + 54, iw, ih));
            float ry = oddsR.y + 54 + ih + 6, rh = 26, bx0 = oddsR.x + 24 + iw * .58f, bw = iw * .26f;
            while (oddsRows.Count < odds.Count)
            {
                var t = Gfx.Text(oddsRoot, "Row" + oddsRows.Count, Theme.Body, 14, Theme.Ink, TextAlignmentOptions.MidlineLeft);
                var bg = Gfx.Image(oddsRoot, "BarBg" + oddsRows.Count, Gfx.Rounded(), new Color(1, 1, 1, .06f));
                var bar = Gfx.Image(oddsRoot, "Bar" + oddsRows.Count, Gfx.Rounded(), Color.white);
                oddsRows.Add((t, bg, bar));
            }
            for (int i = 0; i < oddsRows.Count; i++)
            {
                var row = oddsRows[i]; bool on = i < odds.Count && ry + i * rh + rh < oddsR.yMax - 64;
                row.t.gameObject.SetActive(on); row.bg.gameObject.SetActive(on); row.bar.gameObject.SetActive(on);
                if (!on) continue;
                var o = odds[i]; var c = D.CARDS[o.id]; float y = ry + i * rh;
                Color col = o.full ? new Color(.35f, .34f, .31f) : o.grade == "unique" ? new Color32(0xff, 0x9a, 0x3c, 0xff) : RareC;
                row.t.text = "<color=#b9b2a0>" + (o.grade == "unique" ? "유니크" : "Lv " + c.lv) + "</color><pos=12%>" + (o.full ? "<color=#5a5650>" + c.name + "</color>" : c.name) + " <size=80%><color=#8a8577>" + ForgeData.KindWord(c) + "</color></size><pos=86%><b>" + (o.full ? "다 가짐" : (o.p * 100).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "%") + "</b>";
                Gfx.Place(row.t.rectTransform, new Rect(oddsR.x + 24, y, iw, rh));
                Gfx.Place(row.bg.rectTransform, new Rect(bx0, y + 8, bw, 10));
                float pw = o.full ? 0 : Mathf.Max(3, bw * (float)o.p / (float)Math.Max(.0001, odds.Max(x => x.p)));
                row.bar.color = col; row.bar.gameObject.SetActive(pw > 0); Gfx.Place(row.bar.rectTransform, new Rect(bx0, y + 8, pw, 10));
            }
            oddsClose.Place(new Rect(oddsR.xMax - 24 - 120, oddsR.yMax - 58, 120, 42)); oddsClose.Style(true);
        }
        public void CloseOdds() { oddsRoot.gameObject.SetActive(false); }
        public string OddsText { get { return oddsBody.text + "\n" + string.Join("\n", oddsRows.Where(r => r.t.gameObject.activeSelf).Select(r => r.t.text)); } }

        // ── 합성 ──
        public async void Fuse()
        {
            if (busy || Pick == null || F == null) return;
            var ch = Mode == "rare" ? F.FuseCheck(Pick, Orb) : F.UpgradeCheck(F.UpOf(Pick));
            if (!ch.ok) { Toast?.Invoke(ch.msg); return; }
            string baseId = Pick, mode = Mode; bool orb = Orb;
            busy = true; Draw();
            JToken r;
            try { r = Net != null ? (mode == "up" ? await Net.Run("upgradeCard", F.UpOf(baseId)) : await Net.Run("fuseRare", baseId, orb)) : null; }
            finally { busy = false; }
            var o = r as JObject;
            if (o == null || o.Value<bool?>("ok") != true) { Toast?.Invoke(o != null ? o.Value<string>("msg") ?? "합성하지 못했습니다." : "서버가 답하지 않습니다."); Draw(); return; }
            string outId = mode == "up" ? o.Value<string>("up") : o.Value<string>("got");
            if (outId == null || !D.CARDS.ContainsKey(outId)) { Toast?.Invoke("합성 결과를 읽지 못했습니다."); Draw(); return; }
            Changed.Add(baseId); Changed.Add(outId);
            if (Net != null) F.Me = Net.Me;
            if (Orb && F.Orbs < 1) Orb = false;
            Fx.Play(canvas, baseId, outId, mode, o.Value<double?>("p") ?? 0, F.Cost, () =>
            {
                if (!Open) return;
                Toast?.Invoke("“" + D.CARDS[outId].name + "”을(를) 얻었습니다.");
                Draw();
            });
        }

        public void Tick(float dt) { if (Open) Fx.Tick(dt); }

        // ── 누르기 ──
        public void Pointer(PointerFrame f)
        {
            if (!Open || !f.any) return;
            if (Fx.Open || OddsOpen) { if (f.up) Tap(f.at); return; }
            var m = Mouse.current; float wheel = m != null ? m.scroll.ReadValue().y : 0;
            if (wheel != 0 && clipR.Contains(f.at)) { scroll -= wheel * .5f; Clamp(); Fill(); }
            if (f.down) { downIn = true; moved = false; downAt = f.at; downScroll = scroll; return; }
            if (!downIn) return;
            var d = f.at - downAt;
            if (f.held && !f.up)
            {
                if (!moved && d.magnitude > 10 && clipR.Contains(downAt)) moved = true;
                if (moved) { scroll = downScroll - d.y; Clamp(); Fill(); }
                return;
            }
            if (!f.up) return;
            downIn = false;
            if (!moved) Tap(f.at);
            moved = false;
        }

        public void Tap(Vector2 p)
        {
            if (!Open) return;
            if (Fx.Open) { Fx.Tap(); return; }
            if (busy) return;
            if (OddsOpen) { if (oddsClose.Hit(p, Vector2.zero) || !oddsR.Contains(p)) CloseOdds(); return; }
            if (close.Hit(p, Vector2.zero) || !panelR.Contains(p)) { Close(); return; }
            if (tabUp.Hit(p, Vector2.zero) && Mode != "up") { Mode = "up"; Pick = null; Group = ""; scroll = 0; Sfx.Play("ui_click", .5f); Draw(); return; }
            if (tabRare.Hit(p, Vector2.zero) && Mode != "rare") { Mode = "rare"; Pick = null; Group = ""; scroll = 0; Sfx.Play("ui_click", .5f); Draw(); return; }
            if (Mode == "rare" && orbBtn.Hit(p, Vector2.zero)) { Orb = !Orb; Sfx.Play(Orb ? "orb_insert" : "unselect", .6f); Draw(); return; }
            if (Mode == "rare" && oddsBtn.Hit(p, Vector2.zero)) { ShowOdds(); return; }
            if (go.Hit(p, Vector2.zero)) { Fuse(); return; }
            for (int k = 0; k < 3; k++) { var a = slot[k].rectTransform; if (Pick != null && new Rect(a.anchoredPosition.x, -a.anchoredPosition.y, a.sizeDelta.x, a.sizeDelta.y).Contains(p)) { Pick = null; Sfx.Play("unselect", .5f); Draw(); return; } }
            foreach (var c in groupChips) if (c.Hit(p)) { Group = c.key; scroll = 0; Draw(); return; }
            if (readyOnly.Hit(p)) { Ready = !Ready; scroll = 0; Draw(); return; }
            if (!clipR.Contains(p)) return;
            var q = new Vector2(p.x - clipR.x, p.y - clipR.y + scroll);
            foreach (var t in pool)
            {
                if (t.id == null || !t.content.Contains(q)) continue;
                Pick = Pick == t.id ? null : t.id;
                Sfx.Play(Pick != null ? "select" : "unselect", .5f);
                Draw(); return;
            }
        }

        public bool Keys(Keyboard kbd)
        {
            if (kbd == null || !Open) return false;
            bool esc = kbd.escapeKey.wasPressedThisFrame, enter = kbd.enterKey.wasPressedThisFrame || kbd.spaceKey.wasPressedThisFrame;
            if (Fx.Open) { if (esc || enter) Fx.Tap(); return true; }
            if (busy) return true;
            if (esc) { if (OddsOpen) CloseOdds(); else Close(); }
            return true;
        }

        // 시험 · 그림 찍기
        public List<string> Ids { get { return shown.Select(x => x.c.id).ToList(); } }
        public List<ForgeData.Cand> Shown { get { return shown; } }
        public void ScrollTo(string id) { int i = shown.FindIndex(x => x.c.id == id); if (i < 0) return; scroll = (i / cols) * (TileH + Gap); Clamp(); Fill(); }
        public Vector2 TileAt(string id) { var t = pool.Find(x => x.id == id); return new Vector2(clipR.x + t.content.x + TileW / 2, clipR.y + t.content.y - scroll + CardH / 2); }
        static Rect R(FlatButton b) { var a = b.bg.rectTransform; return new Rect(a.anchoredPosition.x, -a.anchoredPosition.y, a.sizeDelta.x, a.sizeDelta.y); }
        public Rect GoRect { get { return R(go); } }
        public Rect TabRect(string m) { return R(m == "rare" ? tabRare : tabUp); }
        public Rect OrbRect { get { return R(orbBtn); } }
        public Rect OddsRect { get { return R(oddsBtn); } }
        public Rect CloseRect { get { return R(close); } }
        public Rect ChipRect(string g) { var c = groupChips.Find(x => x.key == g); return c == null ? Rect.zero : c.at; }
        public bool GoEnabled { get { return go.Enabled; } }
        public string MsgText { get { return msg.text; } }
    }

    // 합치기 연출(웹 fuseFX): ① 재료 셋이 떠오름 → ② 가운데로 모여 흔들리며 빛이 참 → ③ 섬광 · 고리 · 파편 → ④ 새 카드가 떠오름(승화는 뒷면 → ⑤ 뒤집힘).
    //   누르면 건너뜀(바로 결과), 다 나온 뒤 누르면 끝.
    public sealed class ForgeFx
    {
        readonly GameData D;
        readonly RectTransform root; readonly Image dim, core, ring, flash, back; readonly CardView[] src = new CardView[3]; readonly CardView outCard;
        readonly List<(Image img, Vector2 dir, float spin)> shards = new List<(Image, Vector2, float)>();
        readonly TMP_Text eye, name, sub, skip; readonly FlatButton ok;
        Vector2 canvas, center; float t, cw; string kind; bool rare, done, hammered, merged, opened, succeeded; Action after;
        public bool Open { get { return root.gameObject.activeSelf; } }
        public bool Finished { get { return done; } }

        public ForgeFx(RectTransform parent, GameData d)
        {
            D = d;
            root = Gfx.Fill(Gfx.Node(parent, "ForgeFx"));
            dim = Gfx.Image(root, "Dim", null, new Color(.01f, .01f, .03f, .9f)); Gfx.Fill(dim.rectTransform);
            core = Gfx.Image(root, "Core", Gfx.Circle(), Color.white);
            ring = Gfx.Image(root, "Ring", Gfx.Circle(), Color.white);
            for (int k = 0; k < 3; k++) src[k] = CardView.Create(root, CardSize.Hand);
            for (int k = 0; k < 24; k++)
            {
                float a = k / 24f * Mathf.PI * 2 + (k * 37 % 10) * .03f, dd = 160 + (k * 53 % 220);
                var img = Gfx.Image(root, "Shard" + k, Gfx.Rounded(), Color.white);
                shards.Add((img, new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * dd, (k * 97 % 720) - 360));
            }
            back = Gfx.Image(root, "Back", ArtLib.CardBack(false), Color.white, true);
            outCard = CardView.Create(root, CardSize.Zoom);
            flash = Gfx.Image(root, "Flash", null, Color.white); Gfx.Fill(flash.rectTransform);
            eye = Gfx.Text(root, "Eye", Theme.Number, 14, Theme.Gold, TextAlignmentOptions.Center); eye.characterSpacing = 4;
            name = Gfx.Text(root, "Name", Theme.Body, 28, Theme.GoldHi, TextAlignmentOptions.Center);
            sub = Gfx.Text(root, "Sub", Theme.Body, 15, Theme.Ink2, TextAlignmentOptions.Center);
            ok = new FlatButton(root, "Ok", "확인", 17);
            skip = Gfx.Text(root, "Skip", Theme.Body, 14, Theme.Muted, TextAlignmentOptions.MidlineRight); skip.text = "누르면 건너뛰기 ›";
            root.gameObject.SetActive(false);
        }

        public void Hide() { root.gameObject.SetActive(false); }

        public void Play(Vector2 size, string baseId, string outId, string k, double p, int n, Action then)
        {
            canvas = size; kind = k; rare = k == "rare"; after = then; t = 0; done = hammered = merged = opened = succeeded = false;
            center = new Vector2(size.x / 2, size.y / 2 - 30);
            root.gameObject.SetActive(true); root.SetAsLastSibling();
            var b = D.CARDS[baseId]; var c = D.CARDS[outId];
            cw = Mathf.Min(150, size.x / 8);
            for (int i = 0; i < 3; i++) { src[i].Bind(CardFace.Of(D, b)); src[i].SetWidth(cw); }
            outCard.Bind(CardFace.Of(D, c));
            var g = Grades.GradeOf(D, c); bool uq = rare && g == "unique";
            var GD = D.T.GRADES.ContainsKey(g) ? D.T.GRADES[g] : null;
            Color kc = uq ? new Color32(0xff, 0x9a, 0x3c, 0xff) : ForgeScreen.KindColor(k);
            core.color = new Color(kc.r, kc.g, kc.b, 0); ring.color = new Color(kc.r, kc.g, kc.b, 0);
            foreach (var s in shards) s.img.color = new Color(Mathf.Lerp(kc.r, 1, .4f), Mathf.Lerp(kc.g, 1, .4f), Mathf.Lerp(kc.b, 1, .4f), 0);
            eye.text = (uq ? "UNIQUE" : rare ? "RARE" : "UPGRADE"); eye.color = kc;
            name.text = "“" + c.name + "”";
            sub.text = rare ? "“" + b.name + "” × " + n + " → <color=" + (GD != null ? GD.color : "#6aa8ff") + "><b>" + (GD != null ? GD.name : g) + "</b></color> · Lv " + c.lv + " · " + ForgeData.KindWord(c) + (p > 0 ? " · 확률 " + (p * 100).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "%" : "")
                : "“" + b.name + "” × " + n + " → 강화 · Lv " + c.lv + " · 유지비 " + c.up + " · 어떤 아이템이든 장착";
            Sfx.Play("ui_open", .5f);
            Apply();
        }

        float End { get { return rare ? 2.95f : 2.15f; } }
        public void Tap()
        {
            if (!Open) return;
            if (!done) { t = End + .6f; Apply(); return; }
            Hide(); var a = after; after = null; a?.Invoke();
        }
        public void Tick(float dt) { if (!Open || done && t > End + 1) return; t += dt; Apply(); }
        public void Seek(float s) { if (!Open) return; t = s; if (t < End) done = succeeded = false; Apply(); }   // 그림 찍기 · 시험

        static float E(float x) { x = Mathf.Clamp01(x); return 1 - (1 - x) * (1 - x) * (1 - x); }
        void Place(RectTransform r, Vector2 c, float w, float h, float rot = 0, float sc = 1) { Gfx.Place(r, new Rect(c.x - w * sc / 2, c.y - h * sc / 2, w * sc, h * sc)); r.localEulerAngles = new Vector3(0, 0, rot); }

        void Apply()
        {
            float ch = cw * CardView.Ratio;
            // ① 셋이 떠오름(0 – .75) ② 모임 · 흔들림(.75 – 1.65)
            float rise = E(t / .6f), gather = E((t - .75f) / .9f);
            bool srcOn = t < 1.65f;
            for (int i = 0; i < 3; i++)
            {
                src[i].gameObject.SetActive(srcOn);
                if (!srcOn) continue;
                float off = (i - 1) * (cw + 30) * (1 - gather), shake = t > .75f ? Mathf.Sin(t * 60 + i) * 4 * gather : 0;
                var pos = new Vector2(center.x + off + shake, center.y + 60 * (1 - rise));
                Place((RectTransform)src[i].transform, pos, cw, ch, (i - 1) * 8 * gather, 1 - .25f * gather);
                src[i].GetComponent<CanvasGroup>().alpha = rise;
            }
            if (!merged && t >= .75f) { merged = true; if (t < End) Sfx.Play("forge_merge", .7f); }
            float glow = Mathf.Clamp01((t - .75f) / .9f);
            var cc = core.color; cc.a = t < 1.65f ? glow * .8f : Mathf.Max(0, .8f - (t - 1.65f) * 1.6f); core.color = cc;
            Place(core.rectTransform, center, 60 + 220 * glow, 60 + 220 * glow);
            // ③ 섬광 · 고리 · 파편(1.65 –)
            float burst = t - 1.65f;
            if (!hammered && burst >= 0) { hammered = true; if (t < End) { Sfx.Play("forge_hammer", .8f); Sfx.Play("sp_boom", .5f); } }
            flash.color = new Color(1, 1, 1, burst >= 0 && burst < .5f ? (1 - burst / .5f) * .6f : 0);
            float rr = burst >= 0 ? E(burst / .7f) : 0;
            var rc = ring.color; rc.a = burst >= 0 && burst < .8f ? (1 - burst / .8f) * .7f : 0; ring.color = rc;
            Place(ring.rectTransform, center, 40 + 700 * rr, 40 + 700 * rr);
            foreach (var s in shards)
            {
                bool on = burst >= 0 && burst < 1.1f; s.img.gameObject.SetActive(on);
                if (!on) continue;
                float q = E(burst / 1.1f); var col = s.img.color; col.a = 1 - q; s.img.color = col;
                Place(s.img.rectTransform, center + s.dir * q, 10, 16, s.spin * q);
            }
            // ④ 새 카드(2.15 –) ⑤ 승화는 뒤집힘(2.95)
            float up = t - 2.15f;
            float zw = Mathf.Min(280, (canvas.y - 260) / CardView.Ratio), zh = zw * CardView.Ratio;
            var cpos = new Vector2(center.x, center.y - 30 + 80 * (1 - E(up / .6f)));
            bool newOn = up >= 0;
            if (newOn && !opened) { opened = true; }
            float flip = rare ? Mathf.Clamp01((t - 2.95f) / .4f) : 1;
            bool front = !rare || flip >= .5f;
            float sx = rare ? Mathf.Abs(Mathf.Cos(flip * Mathf.PI)) : 1;
            outCard.gameObject.SetActive(newOn && front); back.gameObject.SetActive(newOn && !front);
            if (newOn)
            {
                outCard.SetWidth(zw);
                var tr = front ? (RectTransform)outCard.transform : back.rectTransform;
                Place(tr, cpos, zw, zh); tr.localScale = new Vector3(Mathf.Max(.02f, sx), 1, 1);
                if (front) outCard.GetComponent<CanvasGroup>().alpha = E(up / .4f); else back.color = new Color(1, 1, 1, E(up / .4f));
            }
            bool fin = t >= End;
            if (fin && !succeeded) { succeeded = true; done = true; Sfx.Play("forge_success", .8f); }
            foreach (var x in new Component[] { eye, name, sub }) x.gameObject.SetActive(fin);
            ok.bg.gameObject.SetActive(fin); skip.gameObject.SetActive(!fin);
            float capY = cpos.y + zh / 2 + 12;
            Gfx.Place(eye.rectTransform, new Rect(0, capY, canvas.x, 20));
            Gfx.Place(name.rectTransform, new Rect(0, capY + 20, canvas.x, 36));
            Gfx.Place(sub.rectTransform, new Rect(0, capY + 58, canvas.x, 24));
            ok.Place(new Rect(canvas.x / 2 + Mathf.Max(zw / 2, 200) + 30, capY + 18, 140, 46)); ok.Style(true);
            Gfx.Place(skip.rectTransform, new Rect(canvas.x - 260, canvas.y - 44, 230, 30));
        }
    }
}
