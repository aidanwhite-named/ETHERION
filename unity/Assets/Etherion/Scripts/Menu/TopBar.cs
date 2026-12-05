using System.Linq;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Etherion.Client
{
    // 6단계 Task 3: 메뉴 화면 위 띠(웹 headerHTML) — 왼쪽 주 메뉴 · 가운데 문장 ETHERION + 화면 이름 · 오른쪽 소리 · 조각 · 내 이름표 · 나가기.
    //   누르면 그 열쇠(lobby · shop · trade · journal · tutorial · admin · map · chronicle · settings · sound · gold · exit)를 돌려준다.
    public sealed class TopBar
    {
        public const float Height = 64;
        readonly RectTransform root;
        readonly Image band, line;
        readonly TMP_Text crest, crestSub, gold, sealName, sealRec, sealMark;
        readonly Image goldBox, seal, crestArt;
        readonly List<(string key, FlatButton b)> left = new List<(string, FlatButton)>();
        readonly FlatButton sound, exit, settings;
        readonly Image settingsIcon, soundIcon;
        Rect goldRect, crestRect;
        public string Current;
        public int TradeUnread;   // 교역소 안 읽은 소식(단추 옆 숫자)
        public bool TutNew;       // 6단계 Task 11: 튜토리얼을 연 적 없음 — 단추에 "!" 점(js/manual.js tutBadgeHTML)
        public int JournalReady;  // 6단계 Task 8: 수첩에서 받을 것의 수(questReady)

        static readonly (string key, string label)[] Nav =
        {
            ("lobby", "대기실"), ("shop", "상점"), ("trade", "교역소"), ("journal", "퀘스트"), ("tutorial", "튜토리얼"), ("admin", "보관소"), ("map", "지도"), ("chronicle", "연대기"),
        };

        public TopBar(RectTransform parent)
        {
            root = Gfx.Node(parent, "TopBar");
            band = Gfx.Image(root, "Band", null, new Color(.035f, .04f, .065f, .94f)); Gfx.Fill(band.rectTransform);
            line = Gfx.Image(root, "Line", null, Theme.LineGold);
            foreach (var n in Nav) left.Add((n.key, new FlatButton(root, "Nav_" + n.key, n.label, 15)));
            crestArt = Gfx.Image(root, "CrestArt", ArtLib.Ui("crest/crest_logo"), Color.white, true);
            crest = Gfx.Text(root, "Crest", Theme.Title, 26, Theme.GoldHi, TextAlignmentOptions.Center); crest.text = "ETHERION";
            crestSub = Gfx.Text(root, "CrestSub", Theme.Body, 12, Theme.Gold, TextAlignmentOptions.Center);
            sound = new FlatButton(root, "Sound", "", 14);
            settings = new FlatButton(root, "Settings", "", 14);   // 6단계 Task 12: 설정 창(연출 · 소리 · 계정 관리 · 관리자 설정)
            // 설정 · 소리는 글 단추 대신 작은 그림표 단추(옅은 판) — 위 띠를 가볍게
            settingsIcon = Gfx.Image(settings.bg.rectTransform, "Icon", Gfx.Gear(), Theme.Gold, true); settingsIcon.raycastTarget = false;
            soundIcon = Gfx.Image(sound.bg.rectTransform, "Icon", Gfx.Speaker(true), Theme.Gold, true); soundIcon.raycastTarget = false;
            goldBox = Gfx.Image(root, "Gold", Gfx.Rounded(), new Color(.08f, .07f, .05f, .95f)); Gfx.Outline(goldBox.rectTransform, Theme.Gold);
            gold = Gfx.Text(goldBox.rectTransform, "T", Theme.Body, 16, Theme.GoldHi, TextAlignmentOptions.Center); Gfx.Fill(gold.rectTransform, 8, 0, 8, 0);
            seal = Gfx.Image(root, "Seal", Gfx.Rounded(), new Color(.06f, .065f, .1f, .95f)); Gfx.Outline(seal.rectTransform, Theme.LineGold);
            sealMark = Gfx.Text(seal.rectTransform, "Mark", Theme.Body, 20, Theme.GoldHi, TextAlignmentOptions.Center); sealMark.fontStyle = FontStyles.Bold;
            sealName = Gfx.Text(seal.rectTransform, "Name", Theme.Body, 15, Theme.Ink, TextAlignmentOptions.MidlineLeft);
            sealRec = Gfx.Text(seal.rectTransform, "Rec", Theme.Body, 12, Theme.Muted, TextAlignmentOptions.MidlineLeft);
            exit = new FlatButton(root, "Exit", "나가기", 15);
            root.gameObject.SetActive(false);
        }

        public bool Open { get { return root.gameObject.activeSelf; } }
        public void Hide() { root.gameObject.SetActive(false); }

        public void Show(Vector2 size, JObject me, string title, bool soundOn)
        {
            root.gameObject.SetActive(true); root.SetAsLastSibling();
            TutNew = !TutorialScreen.SeenMenu;
            float W = size.x, H = Height;
            Gfx.Place(root, new Rect(0, 0, W, H));
            Gfx.Place(line.rectTransform, new Rect(0, H - 1, W, 1));
            bool admin = me != null && me.Value<bool?>("admin") == true;
            float x = 14;
            foreach (var (key, b) in left)
            {
                bool on = key == Current, vis = key != "admin" || admin;
                b.bg.gameObject.SetActive(vis);
                if (!vis) continue;
                if (key == "journal") b.label.text = JournalReady > 0 ? "퀘스트 <size=80%><color=" + (on ? "#a3200f" : "#ff8a70") + "><b>" + (JournalReady > 99 ? "99+" : JournalReady.ToString()) + "</b></color></size>" : "퀘스트";
                if (key == "trade") b.label.text = TradeUnread > 0 ? "교역소 <size=80%><color=" + (on ? "#a3200f" : "#ff8a70") + "><b>" + (TradeUnread > 99 ? "99+" : TradeUnread.ToString()) + "</b></color></size>" : "교역소";
                if (key == "tutorial") b.label.text = TutNew ? "튜토리얼 <size=80%><color=" + (on ? "#a3200f" : "#ff8a70") + "><b>!</b></color></size>" : "튜토리얼";
                float w = b.label.Pref(b.label.text).x + 26;
                b.Place(new Rect(x, 12, w, 40)); b.Style(on);
                x += w + 6;
            }
            float r = W - 14;
            exit.Place(new Rect(r - 92, 12, 92, 40)); exit.Style(false); r -= 100;
            string id = me != null ? (string)me["id"] : "";
            var st = me == null ? null : me["stats"] as JObject;
            int w0 = st != null ? st.Value<int?>("w") ?? 0 : 0, l0 = st != null ? st.Value<int?>("l") ?? 0 : 0;
            sealMark.text = id.Length > 0 ? char.ToUpperInvariant(id[0]).ToString() : "?";
            sealName.text = (admin ? "<color=#f0b44c><size=75%>ADMIN</size></color> " : "") + id;
            sealRec.text = w0 + "승 " + l0 + "패 · 승률 " + (w0 + l0 > 0 ? Mathf.RoundToInt(100f * w0 / (w0 + l0)) + "%" : "—");
            float sw = Mathf.Clamp(Mathf.Max(sealName.Pref(sealName.text).x, sealRec.Pref(sealRec.text).x) + 64, 150, 260);
            Gfx.Place(seal.rectTransform, new Rect(r - sw, 8, sw, 48)); r -= sw + 8;
            Gfx.Place(sealMark.rectTransform, new Rect(6, 6, 36, 36));
            Gfx.Place(sealName.rectTransform, new Rect(48, 4, sw - 52, 22)); Gfx.Place(sealRec.rectTransform, new Rect(48, 25, sw - 52, 18));
            long g = me != null ? me.Value<long?>("gold") ?? 0 : 0;
            gold.text = admin ? "무제한 <size=75%>조각</size>" : g.ToString("N0") + " <size=75%>조각</size>";
            float gw = Mathf.Max(96, gold.Pref(gold.text).x + 24);
            goldRect = new Rect(r - gw, 12, gw, 40); Gfx.Place(goldBox.rectTransform, goldRect); r -= gw + 8;
            soundIcon.sprite = Gfx.Speaker(soundOn); soundIcon.color = soundOn ? Theme.Gold : Theme.Muted;
            sound.Place(new Rect(r - 38, 14, 38, 36)); sound.Ghost(); r -= 44;
            settings.Place(new Rect(r - 38, 14, 38, 36)); settings.Ghost(); r -= 38;
            Gfx.Place(soundIcon.rectTransform, new Rect(8, 7, 22, 22));
            Gfx.Place(settingsIcon.rectTransform, new Rect(8, 7, 22, 22));
            // 문장은 화면 가운데 — 왼쪽 단추 · 오른쪽 묶음과 겹치면 둘 사이 가운데로 옮기고 폭을 줄인다
            // 문장 그림이 있으면 그림만(crest.css .has-art — 글자 ETHERION은 숨김), 대기실에서는 화면 이름도 숨김
            bool art = crestArt.sprite != null;
            float ch = H * .84f, cw = art ? Mathf.Min(300, ch * crestArt.sprite.rect.width / crestArt.sprite.rect.height) : 220;
            float gapL = x + 8, gapR = r - 8;
            cw = Mathf.Min(cw, Mathf.Max(80, gapR - gapL));
            float cx = W / 2;
            if (cx - cw / 2 < gapL || cx + cw / 2 > gapR) cx = (gapL + gapR) / 2;
            if (art) ch = Mathf.Min(ch, cw * crestArt.sprite.rect.height / crestArt.sprite.rect.width);
            crestRect = new Rect(cx - cw / 2, 0, cw, H);
            crestArt.gameObject.SetActive(art); crest.gameObject.SetActive(!art);
            Gfx.Place(crestArt.rectTransform, new Rect(cx - cw / 2, (H - ch) / 2, cw, ch));
            Gfx.Place(crest.rectTransform, new Rect(cx - 100, 6, 200, 32));
            crestSub.text = Current == "lobby" && art ? "" : title ?? "";
            Gfx.Place(crestSub.rectTransform, new Rect(cx - 100, art ? H - 16 : 38, 200, 18));
        }

        // 6단계 Task 11: 대기실 둘러보기 · 소리 창이 짚는 칸(화면 좌표)
        static Rect R(RectTransform t) { return new Rect(t.anchoredPosition.x, -t.anchoredPosition.y, t.sizeDelta.x, t.sizeDelta.y); }
        static Rect U(IEnumerable<Rect> rs) { var l = rs.ToList(); return Rect.MinMaxRect(l.Min(r => r.xMin), l.Min(r => r.yMin), l.Max(r => r.xMax), l.Max(r => r.yMax)); }
        public Rect SoundRect { get { return R(sound.bg.rectTransform); } }
        public Rect? Spot(string k)
        {
            if (!Open) return null;
            switch (k)
            {
                case "left": return U(left.Where(x => x.b.bg.gameObject.activeSelf).Select(x => R(x.b.bg.rectTransform)));
                case "right": return U(new[] { R(settings.bg.rectTransform), R(sound.bg.rectTransform), goldRect, R(seal.rectTransform), R(exit.bg.rectTransform) });
                case "seal": return R(seal.rectTransform);
                case "shard": return goldRect;
            }
            if (k.StartsWith("nav:")) { var n = left.FirstOrDefault(x => x.key == k.Substring(4)); if (n.b != null && n.b.bg.gameObject.activeSelf) return R(n.b.bg.rectTransform); }
            return null;
        }

        public string Tap(Vector2 p)
        {
            if (!Open || p.y > Height) return null;
            foreach (var (key, b) in left) if (b.Hit(p, Vector2.zero)) return key;
            if (crestRect.Contains(p)) return "lobby";
            if (sound.Hit(p, Vector2.zero)) return "sound";
            if (settings.Hit(p, Vector2.zero)) return "settings";
            if (goldRect.Contains(p)) return "shop";
            if (exit.Hit(p, Vector2.zero)) return "exit";
            return null;
        }
    }
}
