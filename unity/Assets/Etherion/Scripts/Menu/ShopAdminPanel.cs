using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Etherion.Core.Data;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Etherion.Client
{
    // 6단계 Task 12: 관리자 상점 설정 창(웹 js/shop.js shopAdminEdit — v3.37). 카드 하나 또는 여럿(여럿이면 첫 카드 값을 보여 주고 모두에 같은 값).
    //   상점에 내놓기/내리기 · 판매 시작 · 판매 끝(비우면 바로 · 계속, "2026-12-05 18:00" 꼴 — 이 기기 시각) · 값(1 ~ 10,000,000, 비우면 기본) · 재고 최대(비우면 등급 기본) · 지금 재고(비우면 그대로 · 0이면 품절).
    //   저장 = 서버 op shopSet(ids, { off, pub, from, until, max, price }) · 지금 재고가 있으면 shopStock(ids, n) — 서버가 정본(스냅샷 shop · stock).
    public sealed class ShopAdminPanel : HotPanel
    {
        public const string DateFmt = "yyyy-MM-dd HH:mm";
        readonly RectTransform root, draw, boxes;
        readonly List<Hot> hots = new List<Hot>();
        readonly List<Scroller> scr = new List<Scroller>();
        readonly TextBox inFrom, inUntil, inPrice, inMax, inNow;
        Vector2 canvas;
        public List<string> Ids = new List<string>();
        public bool On = true;
        public ShopData S; public Net Net;
        public Action<string> Toast;
        public Action Saved;
        bool busy;

        public bool Open { get { return root.gameObject.activeSelf; } }
        public bool Typing { get { return Open && new[] { inFrom, inUntil, inPrice, inMax, inNow }.Any(t => t.Focused); } }

        public ShopAdminPanel(RectTransform parent, GameData d) : base(d)
        {
            root = Gfx.Fill(Gfx.Node(parent, "ShopAdmin"));
            draw = Gfx.Fill(Gfx.Node(root, "Draw")); boxes = Gfx.Fill(Gfx.Node(root, "Boxes"));
            inFrom = new TextBox(boxes, "SaFrom", "판매 시작", "비우면 바로", false, 16);
            inUntil = new TextBox(boxes, "SaUntil", "판매 끝", "비우면 계속", false, 16);
            inPrice = new TextBox(boxes, "SaPrice", "값 (환석 조각)", "", false, 8);
            inMax = new TextBox(boxes, "SaMax", "재고 최대", "", false, 4);
            inNow = new TextBox(boxes, "SaNow", "지금 재고", "그대로", false, 4);
            foreach (var t in new[] { inPrice, inMax, inNow }) t.field.contentType = TMP_InputField.ContentType.IntegerNumber;
            root.gameObject.SetActive(false);
        }

        static string Dt(long ms) { return ms == 0 ? "" : DateTimeOffset.FromUnixTimeMilliseconds(ms).ToLocalTime().ToString(DateFmt, CultureInfo.InvariantCulture); }
        JObject C(string id) { var c = S?.Cfg?["c"] as JObject; return c?[id] as JObject; }
        static long L(JObject o, string k) { return o != null && o[k] != null && o[k].Type == JTokenType.Integer ? (long)o[k] : 0; }

        public void Show(Vector2 size, ShopData s, Net net, List<string> ids)
        {
            canvas = size; S = s; Net = net; Ids = ids.Where(id => D.CARDS.ContainsKey(id) && string.IsNullOrEmpty(D.CARDS[id].@base)).ToList();
            if (Ids.Count == 0) return;
            var o = C(Ids[0]);
            On = !(o != null && o["off"] != null && o["off"].Type != JTokenType.Null && o["off"].ToString() != "0" && o["off"].ToString() != "False");
            inFrom.Value = Dt(L(o, "from")); inUntil.Value = Dt(L(o, "until"));
            inPrice.Value = o?["price"] != null && o["price"].Type != JTokenType.Null ? o["price"].ToString() : "";
            inMax.Value = o?["max"] != null && o["max"].Type != JTokenType.Null ? o["max"].ToString() : "";
            inNow.Value = "";
            root.gameObject.SetActive(true); root.SetAsLastSibling();
            Draw();
        }
        public void Hide() { root.gameObject.SetActive(false); }

        public void Draw()
        {
            if (!Open) return;
            Kill(draw); hots.Clear(); scr.Clear(); cur = hots; curScr = scr;
            float W = canvas.x, H = canvas.y;
            Box(draw, new Rect(0, 0, W, H), new Color(0, 0, 0, .7f));
            HotAdd("dim", new Rect(0, 0, W, H), Hide);
            float w = 620, h = 476; var b = new Rect((W - w) / 2, (H - h) / 2, w, h);
            Box(draw, b, Theme.PanelSolid, Theme.LineGold); HotAdd("box", b, () => { });
            var id0 = Ids[0]; var c0 = D.CARDS[id0];
            float x = b.x + 26, y = b.y + 18;
            Txt(draw, new Rect(x, y, w - 52, 30), "상점 설정  <size=70%><color=#8a8577>" + (Ids.Count > 1 ? Ids.Count + "종" : Esc(c0.name)) + "</color></size>", 22, Theme.GoldHi);
            y += 34;
            string st = S.State(id0, ShopData.NowMs);
            Txt(draw, new Rect(x, y, w - 52, 20), "지금: " + StateName(st) + " · 재고 " + S.StockLeft(id0) + " / " + S.StockMax(id0) + (Ids.Count > 1 ? "  (첫 카드 기준 — 저장하면 모든 카드에 같은 값)" : ""), 13, Theme.Muted);
            y += 36;
            Txt(draw, new Rect(x, y, 90, 30), "상점에", 15, Theme.Ink);
            float cx = x + 100;
            cx += Chip(draw, cx, y, "내놓기 (공개 · 판매)", On, Theme.Good, "on", () => { On = true; Draw(); }) + 8;
            Chip(draw, cx, y, "내리기", !On, Theme.Bad, "off", () => { On = false; Draw(); });
            y += 66;
            float fw = (w - 52 - 16) / 2;
            inFrom.Place(new Rect(x, y, fw, 36)); inUntil.Place(new Rect(x + fw + 16, y, fw, 36));
            Txt(draw, new Rect(x, y + 38, w - 52, 18), "\"" + DateTime.Now.ToString(DateFmt, CultureInfo.InvariantCulture) + "\" 꼴 · 이 기기 시각 · 비우면 제한 없음", 11, Theme.Muted);
            y += 86;
            inPrice.Place(new Rect(x, y, fw, 36)); inMax.Place(new Rect(x + fw + 16, y, fw, 36));
            Txt(draw, new Rect(x, y + 38, fw, 18), "비우면 기본 값 " + ShopData.Fmt(S.M.cards.ContainsKey(id0) ? S.M.cards[id0].price : 0), 11, Theme.Muted);
            Txt(draw, new Rect(x + fw + 16, y + 38, fw, 18), "비우면 등급 기본 " + (S.M.cards.ContainsKey(id0) ? S.M.cards[id0].max : 0), 11, Theme.Muted);
            y += 86;
            inNow.Place(new Rect(x, y, fw, 36));
            Txt(draw, new Rect(x, y + 38, fw, 18), "비우면 그대로 · 0이면 품절", 11, Theme.Muted);
            Btn(draw, new Rect(b.xMax - 26 - 120 - 10 - 100, b.yMax - 20 - 40, 100, 40), "취소", false, true, "cancel", Hide, null, 14);
            Btn(draw, new Rect(b.xMax - 26 - 120, b.yMax - 20 - 40, 120, 40), "저장", true, !busy, "save", () => _ = Save(), null, 14);
        }
        public static string StateName(string st) { return st == "on" ? "판매 중" : st == "off" ? "내림" : st == "new" ? "새 카드 · 비공개" : st == "soon" ? "판매 예정" : st == "ended" ? "기간 끝" : st; }

        static bool ParseDt(string s, out long ms)
        {
            ms = 0; s = (s ?? "").Trim(); if (s == "") return true;
            DateTime t;
            if (!DateTime.TryParseExact(s, new[] { DateFmt, "yyyy-MM-dd H:mm", "yyyy-MM-dd", "yyyy-M-d HH:mm", "yyyy-M-d H:mm", "yyyy-M-d" }, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out t)) return false;
            ms = new DateTimeOffset(t).ToUnixTimeMilliseconds(); return true;
        }
        static bool ParseN(string s, out long? n) { n = null; s = (s ?? "").Trim(); if (s == "") return true; long v; if (!long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v)) return false; n = v; return true; }

        // 고른 값 → shopSet 패치 · 지금 재고. 틀리면 글을 돌려준다(웹 read와 같은 알림)
        public string Read(out JObject patch, out long? now)
        {
            patch = null; now = null; long from, until; long? price, max;
            if (!ParseDt(inFrom.Value, out from) || !ParseDt(inUntil.Value, out until)) return "날짜는 \"" + DateFmt + "\" 꼴로 적어 주세요.";
            if (!ParseN(inPrice.Value, out price) || !ParseN(inMax.Value, out max) || !ParseN(inNow.Value, out now)) return "값 · 재고는 숫자로 적어 주세요.";
            if (price != null && !(price >= 1 && price <= 10000000)) return "값은 1 이상 10,000,000 이하로 적어 주세요.";
            if (from != 0 && until != 0 && until <= from) return "판매 끝이 시작보다 뒤여야 합니다.";
            patch = new JObject
            {
                ["off"] = On ? null : (JToken)1, ["pub"] = On ? (JToken)1 : null,
                ["from"] = from != 0 ? (JToken)from : null, ["until"] = until != 0 ? (JToken)until : null,
                ["max"] = max != null ? (JToken)max.Value : null, ["price"] = price != null ? (JToken)price.Value : null,
            };
            return null;
        }

        public async Task Save()
        {
            if (busy) return;
            var why = Read(out var patch, out var now);
            if (why != null) { Toast?.Invoke(why); return; }
            if (Net == null) { Toast?.Invoke("서버에 연결되어 있지 않습니다."); return; }
            busy = true; Draw();
            try
            {
                var ids = new JArray(Ids.ToArray());
                var a = await Net.RunFor(null, "shopSet", ids, patch);
                if (a is JObject ao && ao.Value<bool?>("ok") == false) { Toast?.Invoke((string)ao["msg"] ?? "저장하지 못했습니다."); return; }
                if (now != null) await Net.RunFor(null, "shopStock", ids, now.Value);
            }
            finally { busy = false; }
            Toast?.Invoke((Ids.Count > 1 ? Ids.Count + "종" : "“" + D.CARDS[Ids[0]].name + "”") + " 상점 설정을 저장했습니다.");
            Hide(); Saved?.Invoke();
        }

        public void Fill(string which, string v) { var t = which == "from" ? inFrom : which == "until" ? inUntil : which == "price" ? inPrice : which == "max" ? inMax : inNow; t.Value = v; }
        public void Tap(Vector2 p) { if (!Open) return; for (int i = hots.Count - 1; i >= 0; i--) if (In(hots[i], p)) { hots[i].a(); return; } }
        public bool Keys(Keyboard kbd) { if (kbd == null || !Open) return false; if (kbd.escapeKey.wasPressedThisFrame) { Hide(); return true; } return false; }
        public bool Has(string key) { return hots.Any(h => h.key == key); }
        public bool Press(string key) { var h = hots.LastOrDefault(x => x.key == key); if (h == null) return false; Tap(h.r.center); return true; }
        public string PageText { get { return string.Join("\n", root.GetComponentsInChildren<TMP_Text>(false).Select(t => t.text)); } }
    }
}
