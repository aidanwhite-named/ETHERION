using System.Collections.Generic;
using Etherion.Core.Data;
using TMPro;
using UnityEngine;

namespace Etherion.Client
{
    // 색 · 글꼴 표(3단계 Task 4). 색 = WEB_BATTLE.md 9절(style.css:6-36 · cardtext.css · spellfx.css:3-10)의 CSS 변수 — 이름은 "--"를 뺀 PascalCase.
    //   데이터 색: 등급(tables GRADES) · 깃발(tables GROUPS.color) · 원소(js/cards.js:42-53 — 웹에만 있는 표를 옮김).
    //   글꼴: Imported/Resources/Fonts의 ttf에서 런타임에 동적 TMP 글꼴로. 고운바탕 · 본명조는 앱에 없어 그 자리에 함렛(7단계에서 더함).
    public static class Theme
    {
        static Color C(string hex) { Color c; ColorUtility.TryParseHtmlString(hex, out c); return c; }
        static Color Rgba(int r, int g, int b, float a) { return new Color(r / 255f, g / 255f, b / 255f, a); }

        public static readonly Color Night = C("#07080d"), Night2 = C("#0d1019"), Panel = Rgba(16, 19, 30, .86f), PanelSolid = C("#121522");
        public static readonly Color Line = C("#2b3047"), LineGold = Rgba(217, 180, 106, .38f);
        public static readonly Color Ink = C("#ece6d6"), Ink2 = C("#b9b2a0"), Muted = C("#8a8577");
        public static readonly Color Gold = C("#d9b46a"), GoldHi = C("#f6e2a8"), GoldDeep = C("#8a6a2a"), Ether = C("#8fdcff");
        public static readonly Color Good = C("#7fd49a"), Warn = C("#f0b44c"), Bad = C("#ef6a5c");
        public static readonly Color Brass = C("#d4893a"), BrassDeep = C("#3a2412"), Verdant = C("#6fae55"), VerdantDeep = C("#14281a"), Arcane = C("#a57ae6"), ArcaneDeep = C("#231636");
        public static readonly Color RiteAtk = C("#e0674f"), RiteDef = C("#5aa2e6"), RiteAny = C("#5fc9b0"), RiteHand = C("#b98be6");
        public static readonly Color Aura = C("#ffb02e"), AuraHi = C("#ffd27a");
        public static readonly Color CoinUp = C("#a6f04a"), CoinDown = C("#ff4b3e"), FxBlood = C("#e0344a"), FxShield = C("#9be8ff"), FxHeal = C("#7fe39c"), FxSpark = C("#ffd27a");
        // --card-sm/md/lg (px, 웹 기준)
        public const float CardSm = 96, CardMd = 138, CardLg = 220;

        // js/cards.js:42-53 ELEMENTS.color
        static readonly Dictionary<string, Color> elements = new Dictionary<string, Color>
        {
            { "fire", C("#ff6b3d") }, { "metal", C("#a9b4c2") }, { "lightning", C("#ffd84a") }, { "earth", C("#b88a5a") }, { "forest", C("#58b85f") },
            { "water", C("#4fb3ff") }, { "dark", C("#8b5cf6") }, { "light", C("#ffe9a8") }, { "wind", C("#9fe3d6") }, { "steel", C("#c9b27a") },
        };

        static GameData D { get { return DataBundle.Shared; } }

        public static Color Grade(string grade)
        {
            GradeDef g;
            return grade != null && D.T.GRADES != null && D.T.GRADES.TryGetValue(grade, out g) && g.color != null ? C(g.color) : Ink;
        }

        public static Color Group(string group)
        {
            GroupDef g;
            return group != null && D.T.GROUPS != null && D.T.GROUPS.TryGetValue(group, out g) && g.color != null ? C(g.color) : Gold;
        }

        public static Color Element(string el) { Color c; return el != null && elements.TryGetValue(el, out c) ? c : Ink; }

        public static Color Faction(string f) { return f == "brass" ? Brass : f == "verdant" ? Verdant : f == "arcane" ? Arcane : Gold; }

        // ── 글꼴 ──
        static readonly Dictionary<string, TMP_FontAsset> fonts = new Dictionary<string, TMP_FontAsset>();

        static TMP_FontAsset Font(string file)
        {
            TMP_FontAsset fa;
            if (fonts.TryGetValue(file, out fa) && fa != null) return fa;
            var f = Resources.Load<Font>("Fonts/" + file);
            fa = f != null ? TMP_FontAsset.CreateFontAsset(f) : null;
            if (fa == null) { Debug.LogWarning("글꼴 없음 " + file + " — python3 tools/unity/sync.py"); fa = TMP_Settings.defaultFontAsset; }
            else if (file != "Hahmlet-Variable" && Body != fa) fa.fallbackFontAssetTable = new List<TMP_FontAsset> { Body };   // 한글이 없는 글꼴(Cinzel)은 함렛으로 이어 그린다
            fonts[file] = fa;
            return fa;
        }

        public static TMP_FontAsset Body { get { return Font("Hahmlet-Variable"); } }       // 본문(바탕 계열 자리)
        public static TMP_FontAsset CardName { get { return Font("SongMyung-Regular"); } }  // 카드 이름
        public static TMP_FontAsset NameAlt { get { return Font("Gugi-Regular"); } }        // 카드 이름 다른 글꼴(fonts-names.css)
        public static TMP_FontAsset Number { get { return Font("Cinzel-Variable"); } }      // 숫자 · 턴 시계
        public static TMP_FontAsset Title { get { return Font("CinzelDecorative-Bold"); } } // 제목
    }
}
