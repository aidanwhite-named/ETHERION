using System;
using System.Collections.Generic;
using Etherion.Core.Data;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Etherion.Client
{
    // 6단계 Task 3: 컴퓨터와 대전 창(웹 startVsAI의 창) — 난이도(보통 · 어려움, 마지막 것을 기억) · 상대 깃발(무작위 + 9) · 취소 / 전투 시작.
    public sealed class AiSetupPanel
    {
        public const string PrefDiff = "etherion.pref.aiDiff";
        readonly GameData D;
        readonly RectTransform root; readonly Image panel;
        readonly TMP_Text title, note;
        readonly FlatButton normal, hard, cancel, go;
        readonly TMP_Text normalSub, hardSub;
        readonly List<(string g, Image box, Image emb, TMP_Text name)> tiles = new List<(string, Image, Image, TMP_Text)>();
        Vector2 at;

        public string Diff { get; private set; }
        public string Opp { get; private set; }   // null = 무작위
        public bool Open { get { return root.gameObject.activeSelf; } }
        Action<bool> done;

        public AiSetupPanel(RectTransform parent, GameData d)
        {
            D = d;
            root = Gfx.Fill(Gfx.Node(parent, "AiSetup"));
            var dim = Gfx.Image(root, "Dim", null, new Color(0, 0, 0, .6f)); Gfx.Fill(dim.rectTransform);
            panel = Gfx.Image(root, "Panel", Gfx.Rounded(), new Color(.06f, .065f, .1f, .98f)); Gfx.Outline(panel.rectTransform, Theme.Gold);
            title = Gfx.Text(panel.rectTransform, "Title", Theme.Body, 24, Theme.GoldHi, TextAlignmentOptions.Center); title.text = "컴퓨터와 대전"; title.fontStyle = FontStyles.Bold;
            normal = new FlatButton(panel.rectTransform, "Normal", "보통", 18); hard = new FlatButton(panel.rectTransform, "Hard", "어려움", 18);
            normalSub = Gfx.Text(normal.bg.rectTransform, "Sub", Theme.Body, 12, Theme.Ink2, TextAlignmentOptions.Bottom); normalSub.text = "가끔 실수하는 상대";
            hardSub = Gfx.Text(hard.bg.rectTransform, "Sub", Theme.Body, 12, Theme.Ink2, TextAlignmentOptions.Bottom); hardSub.text = "모든 수를 미리 굴려 보고 둔다";
            note = Gfx.Text(panel.rectTransform, "Note", Theme.Body, 14, Theme.Ink2, TextAlignmentOptions.Center); note.textWrappingMode = TextWrappingModes.Normal;
            note.text = "상대 단체를 고르세요. 컴퓨터의 덱은 그 단체 카드로 <b>내 덱과 같은 세기(덱 점수 100%)</b>에 맞춰 꾸밉니다. 어려움은 수를 더 깊이 읽습니다.";
            tiles.Add(Tile(null));
            foreach (var g in D.Manifest.groups) tiles.Add(Tile(g));
            cancel = new FlatButton(panel.rectTransform, "Cancel", "취소", 17); go = new FlatButton(panel.rectTransform, "Go", "전투 시작", 18);
            root.gameObject.SetActive(false);
        }

        (string, Image, Image, TMP_Text) Tile(string g)
        {
            var box = Gfx.Image(panel.rectTransform, "Opp" + (g ?? "Rand"), Gfx.Rounded(), new Color(.06f, .07f, .11f, .92f));
            Gfx.Outline(box.rectTransform, Theme.LineGold);
            var emb = Gfx.Image(box.rectTransform, "Emb", g != null ? ArtLib.Emblem(g) : null, Color.white, true);
            var t = Gfx.Text(box.rectTransform, "Name", Theme.Body, 12, Theme.Ink, TextAlignmentOptions.Center); t.textWrappingMode = TextWrappingModes.Normal;
            t.text = g == null ? "<size=150%>?</size>\n무작위" : D.T.GROUPS[g].name;
            emb.gameObject.SetActive(g != null);
            return (g, box, emb, t);
        }

        public void Show(Vector2 canvas, Action<bool> onDone)
        {
            done = onDone;
            Diff = PlayerPrefs.GetString(PrefDiff, "normal") == "hard" ? "hard" : "normal";
            Opp = null;
            root.gameObject.SetActive(true); root.SetAsLastSibling();
            float w = 1080, h = 470;
            at = new Vector2((canvas.x - w) / 2, (canvas.y - h) / 2);
            Gfx.Place(panel.rectTransform, new Rect(at.x, at.y, w, h));
            Gfx.Place(title.rectTransform, new Rect(0, 18, w, 34));
            normal.Place(new Rect(w / 2 - 250, 66, 240, 64)); hard.Place(new Rect(w / 2 + 10, 66, 240, 64));
            // 단추 몸통(아래 그림자 몫을 뺀 59) 안에 이름 · 설명 두 줄을 가운데로 모은다(설명이 단추 아래 끝에 붙어 보이던 것)
            Gfx.Place(normal.label.rectTransform, new Rect(0, 9, 240, 26)); Gfx.Place(hard.label.rectTransform, new Rect(0, 9, 240, 26));
            Gfx.Place(normalSub.rectTransform, new Rect(0, 34, 240, 18)); Gfx.Place(hardSub.rectTransform, new Rect(0, 34, 240, 18));
            normalSub.alignment = hardSub.alignment = TextAlignmentOptions.Top;
            Gfx.Place(note.rectTransform, new Rect(60, 142, w - 120, 44));
            float tw = 96, gap = 8, x0 = (w - (10 * tw + 9 * gap)) / 2;
            for (int i = 0; i < tiles.Count; i++)
            {
                var t = tiles[i]; var a = new Rect(x0 + i * (tw + gap), 200, tw, 140);
                Gfx.Place(t.box.rectTransform, a);
                Gfx.Place(t.emb.rectTransform, new Rect(10, 8, tw - 20, tw - 20));
                Gfx.Place(t.name.rectTransform, t.g == null ? new Rect(4, 0, tw - 8, a.height) : new Rect(4, tw - 10, tw - 8, a.height - tw + 6));
            }
            cancel.Place(new Rect(w / 2 - 230, h - 82, 210, 52)); go.Place(new Rect(w / 2 + 20, h - 82, 210, 52));
            Restyle();
        }

        public void Hide() { root.gameObject.SetActive(false); done = null; }

        void Restyle()
        {
            normal.Style(Diff == "normal"); hard.Style(Diff == "hard");
            normalSub.color = Diff == "normal" ? new Color32(0x3a, 0x2a, 0x10, 0xff) : Theme.Ink2;
            hardSub.color = Diff == "hard" ? new Color32(0x3a, 0x2a, 0x10, 0xff) : Theme.Ink2;
            foreach (var t in tiles)
            {
                bool on = t.g == Opp;
                var line = t.box.transform.Find("Line").GetComponent<Image>();
                var gc = t.g != null ? Theme.Group(t.g) : Theme.GoldHi;
                line.color = on ? gc : Theme.LineGold;
                line.pixelsPerUnitMultiplier = 1;   // 고른 것도 가는 테(두꺼운 둥근 테가 타원처럼 보이던 것) — 판 색 · 깃발 크기로 고른 것을 보인다
                t.box.color = on ? Color.Lerp(new Color(.1f, .1f, .12f, .96f), new Color(gc.r, gc.g, gc.b, .96f), .2f) : new Color(.06f, .07f, .11f, .92f);
                t.emb.rectTransform.localScale = on ? new Vector3(1.08f, 1.08f, 1) : Vector3.one;
                t.name.color = on ? Theme.GoldHi : Theme.Ink;
            }
            cancel.Style(false); go.Style(true);
        }

        public void Choose(bool ok)
        {
            if (!Open) return;
            if (ok) PlayerPrefs.SetString(PrefDiff, Diff);
            var d = done; Hide();
            d?.Invoke(ok);
        }

        public void Pick(string opp, string diff) { Opp = opp; if (diff != null) Diff = diff; Restyle(); }

        public void Tap(Vector2 p)
        {
            if (!Open) return;
            if (normal.Hit(p, at)) { Diff = "normal"; Restyle(); return; }
            if (hard.Hit(p, at)) { Diff = "hard"; Restyle(); return; }
            foreach (var t in tiles)
            {
                var a = t.box.rectTransform; var r = new Rect(at.x + a.anchoredPosition.x, at.y - a.anchoredPosition.y, a.sizeDelta.x, a.sizeDelta.y);
                if (r.Contains(p)) { Opp = t.g; Sfx.Play("ui_deck", .6f); Restyle(); return; }
            }
            if (cancel.Hit(p, at)) { Choose(false); return; }
            if (go.Hit(p, at)) { Choose(true); return; }
        }
    }
}
