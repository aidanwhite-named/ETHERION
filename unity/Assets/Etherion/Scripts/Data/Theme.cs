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
            else if (file != "Hahmlet-Variable") fa.fallbackFontAssetTable = new List<TMP_FontAsset> { Body };   // 한글이 없는 글꼴(Cinzel)은 본문 글꼴로 이어 그린다
            if (fa != TMP_Settings.defaultFontAsset) fa.hideFlags = HideFlags.DontUnloadUnusedAsset;   // 장면을 바꿔도 지우지 않음(아틀라스가 다시 차오르지 않게)
            fonts[file] = fa;
            return fa;
        }

        public static TMP_FontAsset Body { get { return LangFont() ?? Font("Hahmlet-Variable"); } }       // 본문(바탕 계열 자리)
        public static TMP_FontAsset CardName { get { return LangFont() ?? Font("SongMyung-Regular"); } }  // 카드 이름
        public static TMP_FontAsset NameAlt { get { return LangFont() ?? Font("Gugi-Regular"); } }        // 카드 이름 다른 글꼴(fonts-names.css)

        // 7단계 Task 1: 일본어 · 중국어는 그 말의 기기 글꼴을 먼저(웹 css/i18n.css — 한글 글꼴의 한자는 한국식 모양이고 가나 · 간체가 없다), 없는 글자는 함렛으로.
        //   기기 글꼴만 쓴다(앱에 글꼴을 싣지 않음 — 웹 앱과 같음). 못 찾으면 함렛 그대로(가나 · 간체는 TMP 기본 대체 글꼴로).
        static readonly Dictionary<string, string[]> LangFamilies = new Dictionary<string, string[]>
        {
            { "ja", new[] { "Hiragino Mincho ProN", "Yu Mincho", "YuMincho", "Noto Serif JP", "Noto Serif CJK JP", "Source Han Serif JP", "MS PMincho", "Hiragino Sans", "Hiragino Kaku Gothic ProN", "Yu Gothic", "Meiryo", "Noto Sans CJK JP" } },
            { "zh", new[] { "Songti SC", "STSong", "Noto Serif SC", "Noto Serif CJK SC", "Source Han Serif SC", "SimSun", "PingFang SC", "Hiragino Sans GB", "Microsoft YaHei", "Noto Sans CJK SC" } },
        };
        static readonly string[] Styles = { "Regular", "W3", "W4", "Medium", "Book", "Light" };
        static TMP_FontAsset langFont; static string langFontOf;
        public static string LangFontName { get; private set; }
        static TMP_FontAsset LangFont()
        {
            string[] fams;
            if (!LangFamilies.TryGetValue(Lang.Code, out fams)) return null;
            // 장면을 바꾸면(UnloadUnusedAssets) 런타임에 만든 글꼴 자산이 지워질 수 있다 — 지워졌으면(Unity null) 다시 만든다
            if (langFontOf == Lang.Code && (LangFontName == null || langFont != null)) return LangFontName == null ? null : langFont;
            langFontOf = Lang.Code; langFont = null; LangFontName = null;
            var have = new HashSet<string>(UnityEngine.Font.GetOSInstalledFontNames());
            foreach (var fam in fams)
                foreach (var st in Styles)
                {
                    if (!have.Contains(fam)) break;
                    var fa = TMP_FontAsset.CreateFontAsset(fam, st);
                    if (fa == null) continue;
                    fa.fallbackFontAssetTable = new List<TMP_FontAsset> { Font("Hahmlet-Variable") };
                    fa.hideFlags = HideFlags.DontUnloadUnusedAsset;
                    langFont = fa; LangFontName = fam + " " + st;
                    return langFont;
                }
            Debug.LogWarning("기기에 " + Lang.Code + " 글꼴이 없음 — 함렛으로");
            return null;
        }
        // 말을 바꾼 뒤(장면 다시 읽기 전): 이어 그리기 표가 새 본문 글꼴을 가리키게
        public static void ResetFonts()
        {
            // 옛 글꼴은 다음 장면 바꾸기 때 치우도록 지킴 표를 뗀다(지금 그리는 글이 아직 쓰고 있을 수 있어 바로 지우지 않음)
            foreach (var fa in fonts.Values) if (fa != null) fa.hideFlags = HideFlags.None;
            if (langFont != null) langFont.hideFlags = HideFlags.None;
            fonts.Clear(); langFont = null; langFontOf = null; LangFontName = null;
        }
        public static TMP_FontAsset Number { get { return Font("Cinzel-Variable"); } }      // 숫자 · 턴 시계
        public static TMP_FontAsset Title { get { return Font("CinzelDecorative-Bold"); } } // 제목
    }
}
