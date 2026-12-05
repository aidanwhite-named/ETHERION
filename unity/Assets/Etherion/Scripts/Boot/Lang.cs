using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;

namespace Etherion.Client
{
    // 7단계 Task 1: 말 바꾸기 — 웹 js/i18n.js를 옮김. 한국어(기본) · English · 日本語 · 简体中文.
    //   원칙(웹과 같음): 게임 데이터 · 규칙 · 서버는 한국어 그대로, 말은 **화면에 나가는 마지막 순간**에만 바꾼다.
    //     글 조각(TMP_Text)마다 TMP 글 전처리기(ITextPreprocessor)를 붙여, 글이 그려지기(재기) 직전에 서식 꼬리표(<b> · <color=…> …) 사이 글을 사전으로 바꾼다.
    //     그래서 코드가 읽는 t.text는 한국어 그대로다. 글 칸(입력) · 채팅 · 소설 글은 Lang.Skip으로 뺀다(웹 data-i18n-skip).
    //   사전: Resources/i18n/<말>.json(node tools/unity/export_i18n.js — js/i18n의 용어집 · 화면 글 · 카드 번역).
    //   찾는 차례(웹 trPiece 그대로): 통째 → 빈칸 맞춤 → 줄마다 → 끝 마침표 → 키워드 칩 → 머리 기호 → 자리표시 열쇠 → 문장마다 → 따옴표 → 머리 기호 → [키워드] 뜻 → 낱말 + 숫자
    //   → 괄호 속 → " · " 등으로 나눠서. 끝까지 못 찾으면 한국어 그대로(Miss에 모인다).
    //   말 고르기: 설정 창 "언어" → PlayerPrefs etherion.pref.lang("ko"|"en"|"ja"|"zh"), 바꾸면 장면을 다시 읽는다(웹 location.reload). 판 중에는 못 바꿈(웹과 같음).
    public static class Lang
    {
        public const string Pref = "etherion.pref.lang";
        public static readonly (string code, string name)[] Langs = { ("ko", "한국어"), ("en", "English"), ("ja", "日本語"), ("zh", "简体中文") };

        static string code;
        public static string Code
        {
            get
            {
                if (code == null) { var v = PlayerPrefs.GetString(Pref, "ko"); code = Langs.Any(l => l.code == v) ? v : "ko"; }
                return code;
            }
        }
        public static bool On { get { return Code != "ko"; } }
        public static string Label(string c) { foreach (var l in Langs) if (l.code == c) return l.name; return Langs[0].name; }

        // 저장만(다시 읽기는 부르는 쪽 — SettingsPanel)
        public static void Save(string c)
        {
            if (!Langs.Any(l => l.code == c)) return;
            PlayerPrefs.SetString(Pref, c); PlayerPrefs.Save();
            Use(c);
        }
        // 지금 말을 바꾸고 표를 비움(시험 · 다시 읽기 전)
        public static void Use(string c)
        {
            code = Langs.Any(l => l.code == c) ? c : "ko";
            ready = false; exact.Clear(); pats.Clear(); kwTo.Clear(); kwFrom.Clear(); brief.Clear(); memo.Clear(); richMemo.Clear(); Miss.Clear(); kwRe = null;
        }

        // ── 표 ──
        sealed class Pat { public Regex re; public string output; public List<int> order; public string anchor; public int lit; }
        static readonly Dictionary<string, string> exact = new Dictionary<string, string>();
        static readonly List<Pat> pats = new List<Pat>();
        static readonly Dictionary<string, string> kwTo = new Dictionary<string, string>(), kwFrom = new Dictionary<string, string>(), brief = new Dictionary<string, string>();
        static readonly Dictionary<string, string> memo = new Dictionary<string, string>();
        public static readonly HashSet<string> Miss = new HashSet<string>();
        public static HashSet<string> Left;   // 개발용(Gallery.CaptureMiss): 바꾼 뒤에도 한글이 남은 글을 모음 — null이면 모으지 않음
        static Regex kwRe;
        static bool ready;

        static bool HasHangul(string s)
        {
            if (s == null) return false;
            foreach (var ch in s) if (ch >= '가' && ch <= '힣') return true;
            return false;
        }

        static void Init()
        {
            if (ready || !On) return;
            ready = true;
            var ta = Resources.Load<TextAsset>("i18n/" + Code);
            if (ta == null) { Debug.LogWarning("말 사전 없음 i18n/" + Code + " — node tools/unity/export_i18n.js"); return; }
            var j = JObject.Parse(ta.text);
            foreach (var p in (JObject)j["kw"]) { var v = (string)p.Value; kwTo[p.Key] = v; kwFrom[v] = p.Key; }
            foreach (var p in (JObject)j["exact"]) exact[p.Key] = (string)p.Value;
            var raw = new List<Pat>();
            foreach (var a in (JArray)j["pat"]) raw.Add(MakePat((string)a[0], (string)a[1]));
            pats.AddRange(raw.OrderByDescending(p => p.lit));   // 안정 정렬(웹 Array.sort와 같은 차례)
            foreach (var p in (JObject)j["brief"]) brief[p.Key] = (string)p.Value;
            var names = kwTo.Keys.OrderByDescending(k => k.Length).Select(Regex.Escape).ToList();
            if (names.Count > 0) kwRe = new Regex(@"\A(" + string.Join("|", names) + @")((?:\s*[+−\-]?(?:[0-9]+|N)[^가-힣]*)?)\z", RegexOptions.CultureInvariant);
        }

        static readonly Regex PlaceRe = new Regex(@"\{(\d+)\}");
        static Pat MakePat(string k, string v)
        {
            var parts = PlaceRe.Split(k);   // [글, 자리, 글, 자리, 글]
            var src = new StringBuilder(@"\A"); var order = new List<int>(); string anchor = ""; int lit = 0;
            for (int i = 0; i < parts.Length; i++)
            {
                if (i % 2 == 1)
                {
                    int n = int.Parse(parts[i]);
                    if (order.Contains(n)) { src.Append('\\').Append(order.IndexOf(n) + 1); order.Add(-1); }   // 같은 자리가 두 번 → 같은 글
                    else { src.Append(@"([\s\S]*?)"); order.Add(n); }
                }
                else { src.Append(Regex.Escape(parts[i])); if (parts[i].Length > anchor.Length) anchor = parts[i]; lit += parts[i].Length; }
            }
            return new Pat { re = new Regex(src.Append(@"\z").ToString(), RegexOptions.CultureInvariant), output = v, order = order, anchor = anchor, lit = lit };
        }

        // ── 한 글 바꾸기 ──
        public static string Tr(string s)
        {
            if (!On || s == null || !HasHangul(s)) return s;
            if (!ready) Init();
            string hit;
            if (memo.TryGetValue(s, out hit)) return hit;
            var r = TrCore(s);
            if (Left != null && HasHangul(r)) Left.Add(s);
            if (memo.Count > 20000) memo.Clear();
            memo[s] = r;
            return r;
        }

        // 자리에 값을 끼움: Lang.T("{0}장", n)
        public static string T(string ko, params object[] args)
        {
            var s = On ? Tr(ko) : ko;
            return args.Length == 0 ? s : PlaceRe.Replace(s, m => { int i = int.Parse(m.Groups[1].Value); return i < args.Length && args[i] != null ? args[i].ToString() : m.Value; });
        }

        // 바꾸지 않을 글(말 이름 · 사람 글)을 HotPanel 같은 그리기 도구로 넘길 때: 빈 <noparse></noparse>를 앞에 붙이면 그 뒤 글은 그대로 둔다(TMP는 아무것도 그리지 않음)
        public const string RawMark = "<noparse></noparse>";
        public static string Raw(string s) { return RawMark + s; }

        // TMP 서식 글: 꼬리표 사이 글 조각마다(웹의 글 마디마다와 같음)
        static readonly Regex TagRe = new Regex(@"<\/?[A-Za-z#][^<>]*>", RegexOptions.CultureInvariant);
        static readonly Dictionary<string, string> richMemo = new Dictionary<string, string>();
        public static string TrRich(string s)
        {
            if (!On || s == null || !HasHangul(s)) return s;
            string hit;
            if (richMemo.TryGetValue(s, out hit)) return hit;
            string r;
            if (s.IndexOf('<') < 0) r = Tr(s);
            else
            {
                var sb = new StringBuilder(s.Length + 16); int at = 0;
                bool raw = false;
                foreach (Match m in TagRe.Matches(s))
                {
                    if (m.Index > at) { var piece = s.Substring(at, m.Index - at); sb.Append(raw ? piece : Tr(piece)); raw = false; }
                    sb.Append(m.Value); at = m.Index + m.Length;
                    if (m.Value == "</noparse>" && m.Index >= 9 && string.CompareOrdinal(s, m.Index - 9, "<noparse>", 0, 9) == 0) raw = true;   // Raw 표: 바로 뒤 글 조각은 그대로
                }
                if (at < s.Length) { var piece = s.Substring(at); sb.Append(raw ? piece : Tr(piece)); }
                r = sb.ToString();
            }
            if (richMemo.Count > 20000) richMemo.Clear();
            richMemo[s] = r;
            return r;
        }

        static readonly Regex Ws = new Regex(@"\A(\s*)([\s\S]*?)(\s*)\z");
        static string TrCore(string s)
        {
            var m = Ws.Match(s);
            string lead = m.Groups[1].Value, core = m.Groups[2].Value, tail = m.Groups[3].Value;
            var o = TrPiece(core, 0);
            return o == core ? s : lead + o + tail;
        }

        static bool Ex(string k, out string v) { return exact.TryGetValue(k, out v); }
        static bool En { get { return Code == "en"; } }

        static readonly Regex WsRun = new Regex(@"\s+");
        static readonly Regex Dot = new Regex(@"\A([\s\S]+?)([.。])\z");
        static readonly Regex EndPunct = new Regex(@"[.。!?！？]\z");
        static readonly Regex KwOnly = new Regex(@"\A\[([^\[\]]+)\]\z");
        static readonly Regex Lead0 = new Regex(@"\A([—–\-·:•▲▼◆◈◎✦✧★☆※→]+\s*)([\s\S]+)\z");
        static readonly Regex Sents = new Regex(@"(?<=[.。!?])\s+(?=\S)");
        static readonly Regex Quote = new Regex(@"\A([“""「『(（])([\s\S]+)([”""」』)）])\z");
        static readonly Regex Lead = new Regex(@"\A((?:[—–\-·:•▲▼◆◈◎✦✧★☆※→⚔⛨♥☾⚓✚✖➶⤓≋]|🏹|🔒)+\s*)([\s\S]+)\z");
        static readonly Regex Head = new Regex(@"\A(\[[^\[\]]+\])\s+([\s\S]+)\z");
        static readonly Regex Num = new Regex(@"\A([^0-9]+?)\s*([+−\-]?[0-9]+(?:[~\/][0-9]+)?%?[.。]?)\z");
        static readonly Regex Mixed = new Regex(@"\[[^\[\]]*[가-힣][^\[\]]*\]|「[^」]*[가-힣][^」]*」|“[^”]*[가-힣][^”]*”");
        static readonly Regex InBracket = new Regex(@"\[([^\[\]]+)\]"), InCorner = new Regex(@"「([^」]+)」"), InCurly = new Regex(@"“([^”]+)”");
        static readonly Regex Paren = new Regex(@"\A([\s\S]*?)\s*\(([^()]+)\)\z");

        static string TrPiece(string core, int depth)
        {
            if (!HasHangul(core)) return core;
            string v; Match m;
            if (Ex(core, out v)) return v;
            var norm = WsRun.Replace(core, " ");
            if (norm != core && Ex(norm, out v)) return v;
            if (core.Contains("\n")) return string.Join("\n", core.Split('\n').Select(TrCore));
            if (depth > 5) return core;
            // 끝의 마침표만 다른 글
            m = Dot.Match(core);
            if (m.Success && Ex(m.Groups[1].Value, out v)) return EndPunct.IsMatch(v) ? v : v + (En ? "." : "。");
            // 키워드 칩: "사격 1" · "보호막" · "[가시 N]"
            if (kwRe != null) { m = kwRe.Match(core); if (m.Success) return kwTo[m.Groups[1].Value] + m.Groups[2].Value; }
            m = KwOnly.Match(core);
            if (m.Success) { var t = TrPiece(m.Groups[1].Value, depth + 1); if (t != m.Groups[1].Value) return "[" + t + "]"; }
            // 머리 기호 + 사전에 그대로 있는 글
            m = Lead0.Match(core);
            if (m.Success && Ex(m.Groups[2].Value, out v)) return m.Groups[1].Value + v;
            // 자리표시 열쇠
            var pv = TrPattern(core, depth);
            if (pv != null) return pv;
            // 문장 여러 개: 문장마다
            var sents = Sents.Split(core);
            if (sents.Length > 1)
            {
                var o = sents.Select(x => TrPiece(x, depth + 1)).ToArray();
                if (o.Where((x, i) => x != sents[i]).Any()) return string.Join(En ? " " : "", o);
            }
            // 따옴표로 감싼 글
            m = Quote.Match(core);
            if (m.Success) { var t = TrPiece(m.Groups[2].Value, depth + 1); if (t != m.Groups[2].Value) return m.Groups[1].Value + t + m.Groups[3].Value; }
            m = Lead.Match(core);
            if (m.Success) { var t = TrPiece(m.Groups[2].Value, depth + 1); if (t != m.Groups[2].Value) return m.Groups[1].Value + t; }
            // "[사격 1] 뜻 …" · "공격 3"
            m = Head.Match(core);
            if (m.Success) return TrPiece(m.Groups[1].Value, depth + 1) + " " + TrPiece(m.Groups[2].Value, depth + 1);
            m = Num.Match(core);
            if (m.Success && Ex(m.Groups[1].Value, out v)) return v + " " + m.Groups[2].Value;
            // [키워드] · 「카드 이름」(Unity에서는 “카드 이름”)이 섞인 글: 괄호 속만 바꾼 뒤 다시
            if (Mixed.IsMatch(core))
            {
                var t = InBracket.Replace(core, x => "[" + TrPiece(x.Groups[1].Value, depth + 1) + "]");
                t = InCorner.Replace(t, x => "「" + TrPiece(x.Groups[1].Value, depth + 1) + "」");
                t = InCurly.Replace(t, x => "“" + TrPiece(x.Groups[1].Value, depth + 1) + "”");
                if (t != core) { if (!HasHangul(t)) return t; if (Ex(t, out v)) return v; return SplitTry(t, depth); }
            }
            return SplitTry(core, depth);
        }

        static string TrPattern(string core, int depth)
        {
            foreach (var p in pats)
            {
                if (p.anchor.Length > 0 && core.IndexOf(p.anchor, StringComparison.Ordinal) < 0) continue;
                var mm = p.re.Match(core);
                if (!mm.Success) continue;
                var caps = new List<string>();
                for (int g = 1; g < mm.Groups.Count; g++) caps.Add(mm.Groups[g].Value);
                if (p.lit <= 2 && caps.Any(HasHangul)) continue;   // "{0}장" 같은 짧은 열쇠는 숫자 자리만
                Func<int, string> capOf = d => { int g = 0; foreach (var o in p.order) { if (o == -1) continue; if (o == d) return g < caps.Count ? caps[g] : ""; g++; } return ""; };
                return PlaceRe.Replace(p.output, x =>
                {
                    var c = capOf(int.Parse(x.Groups[1].Value));
                    var w = Ws.Match(c);
                    return w.Groups[1].Value + TrPiece(w.Groups[2].Value, depth + 1) + w.Groups[3].Value;
                });
            }
            return null;
        }

        static readonly string[] Seps = { " · ", " — ", " – ", " / ", " | ", " + ", " × ", "·", ", ", ": " };
        static string SplitTry(string core, int depth)
        {
            foreach (var sep in Seps)
            {
                if (core.IndexOf(sep, StringComparison.Ordinal) < 0) continue;
                var parts = core.Split(new[] { sep }, StringSplitOptions.None);
                if (parts.Length > 2)
                    for (int i = 1; i < parts.Length; i++)
                    {
                        string a = string.Join(sep, parts.Take(i)), b = string.Join(sep, parts.Skip(i));
                        string ta = TrPiece(a, depth + 1), tb = TrPiece(b, depth + 1);
                        if (!HasHangul(ta) && !HasHangul(tb)) return ta + sep + tb;
                    }
                var outp = parts.Select(x => TrPiece(x, depth + 1)).ToArray();
                if (outp.Where((o, i) => o != parts[i]).Any()) return string.Join(sep, outp);
            }
            var pm = Paren.Match(core);
            if (pm.Success)
            {
                string a = TrPiece(pm.Groups[1].Value, depth + 1), b = TrPiece(pm.Groups[2].Value, depth + 1);
                if (a != pm.Groups[1].Value || b != pm.Groups[2].Value) return a + " (" + b + ")";
            }
            if (depth == 0) Miss.Add(core);
            return core;
        }

        // ── 카드 · 키워드 도우미 ──
        // 마법 짧은 문구(SPELL_BRIEF 꼴, 줄은 "|") — 없으면 null
        public static string Brief(string id)
        {
            if (!On || id == null) return null;
            if (!ready) Init();
            string b; return brief.TryGetValue(id, out b) ? b : null;
        }
        // "Shot 1" → "사격 1"
        public static string KwKo(string s)
        {
            if (!On || s == null) return s;
            if (!ready) Init();
            var m = Regex.Match(s, @"\A(.+?)((?:\s*[+−\-]?[0-9]+.*)?)\z");
            string ko;
            if (m.Success && kwFrom.TryGetValue(m.Groups[1].Value.Trim(), out ko)) return ko + m.Groups[2].Value;
            foreach (var kv in kwFrom) if (s.StartsWith(kv.Key, StringComparison.Ordinal)) return kv.Value + s.Substring(kv.Key.Length);
            return s;
        }

        // ── 글 조각 ──
        sealed class Pre : ITextPreprocessor { public string PreprocessText(string text) { return TrRich(text); } }
        static readonly Pre pre = new Pre();
        // 글 조각을 만들 때 부름(Ui.Text · Gfx.Text · CardView) — 한국어면 아무것도 붙이지 않음
        public static void Attach(TMP_Text t)
        {
            if (t == null || !On) return;
            var no = t.GetComponentInParent<NoLangArea>(true);
            if (no != null && no.enabled) return;   // 이 갈래 아래 글은 그대로(카일란 지도 — 웹 kl-overlay)
            t.textPreprocessor = pre;
        }
        // 단추 글: 번역이 길어 넘치면 60%까지 줄여 칸에 맞춤(웹 css/i18n.css의 단추 · 칩 손질 자리)
        public static void Fit(TMP_Text t)
        {
            if (t == null || !On) return;
            t.fontSizeMax = t.fontSize; t.fontSizeMin = Mathf.Max(8, t.fontSize * .6f); t.enableAutoSizing = true;
        }
        // 바꾸지 않을 글: 입력 칸 · 채팅 · 이름 · 소설(웹 data-i18n-skip)
        public static X Skip<X>(X t) where X : TMP_Text { if (t != null && t.textPreprocessor != null) { t.textPreprocessor = null; var s = t.text; if (!string.IsNullOrEmpty(s)) { t.text = ""; t.text = s; } } return t; }
    }
}

namespace Etherion.Client
{
    // TMP GetPreferredValues(글)은 전처리기를 거치지 않는다 → 번역된 글로 잰다(글 조각에 Lang 전처리기가 붙었을 때)
    public static class LangMeasure
    {
        static string Pre(TMP_Text t, string s) { return t.textPreprocessor != null ? t.textPreprocessor.PreprocessText(s) : s; }
        public static Vector2 Pref(this TMP_Text t, string s) { return t.GetPreferredValues(Pre(t, s)); }
        public static Vector2 Pref(this TMP_Text t, string s, float w, float h) { return t.GetPreferredValues(Pre(t, s), w, h); }
    }
}

namespace Etherion.Client
{
    // 이 물체 아래에 새로 만드는 글 조각은 말을 바꾸지 않음(웹 data-i18n-skip을 단 뿌리)
    public sealed class NoLangArea : MonoBehaviour { }
}
