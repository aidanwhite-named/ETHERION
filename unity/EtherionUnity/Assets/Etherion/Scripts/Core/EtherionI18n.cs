using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Etherion.Data;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Etherion.Core
{
    /// <summary>
    /// ETHERION 다국어 엔진 (ko · en · ja · zh).
    /// js/i18n.js와 동일한 원칙: 내부 데이터와 규칙은 한국어를 기준으로 유지하고,
    /// 화면 표시 직전에 사전 · 용어집(KW/TERM) · 카드 번역표 · {0} 패턴으로 변환한다.
    /// </summary>
    public static class EtherionI18n
    {
        public static readonly (string code, string label)[] SupportedLanguages =
        {
            ("ko", "한국어"),
            ("en", "English"),
            ("ja", "日本語"),
            ("zh", "简体中文")
        };

        public static string CurrentLang { get; private set; } = "ko";
        public static event Action OnLanguageChanged;

        private static readonly Regex HangulRegex = new("[가-힣]", RegexOptions.Compiled);
        private static readonly Dictionary<string, string> Exact = new();
        private static readonly Dictionary<string, string> KwTo = new();
        private static readonly List<PatternRule> Patterns = new();
        private static readonly Dictionary<string, CardTrans> CardMap = new();
        private static readonly Dictionary<string, string> Memo = new();
        private static Regex _kwRegex;

        private class PatternRule
        {
            public Regex regex;
            public string template;
            public List<int> order;
            public int litLen;
        }

        public class CardTrans
        {
            public string name;
            public string flavor;
            public string kin;
            public string text;
        }

        public static void SetLanguage(string langCode)
        {
            if (string.IsNullOrEmpty(langCode)) langCode = "ko";
            if (langCode != "ko" && langCode != "en" && langCode != "ja" && langCode != "zh")
                langCode = "ko";

            CurrentLang = langCode;
            PlayerPrefs.SetString("etherion.pref.lang", CurrentLang);
            PlayerPrefs.Save();

            LoadTables(CurrentLang);
            OnLanguageChanged?.Invoke();
        }

        public static void InitFromPrefs()
        {
            string saved = PlayerPrefs.GetString("etherion.pref.lang", "ko");
            SetLanguage(saved);
        }

        private static void LoadTables(string lang)
        {
            Exact.Clear();
            KwTo.Clear();
            Patterns.Clear();
            CardMap.Clear();
            Memo.Clear();
            _kwRegex = null;

            if (lang == "ko") return;

            EtherionDB.EnsureLoaded();
            int li = lang == "en" ? 0 : lang == "ja" ? 1 : 2;

            // 1) 용어집
            var gRoot = JObject.Parse(EtherionDB.ReadDataFile("i18n_glossary.json"));
            if (gRoot["TERM"] is JObject termObj)
            {
                foreach (var prop in termObj.Properties())
                {
                    var arr = prop.Value as JArray;
                    if (arr != null && li < arr.Count && arr[li]?.ToString() is string v && !string.IsNullOrEmpty(v))
                        Exact[prop.Name] = v;
                }
            }
            if (gRoot["KW"] is JObject kwObj)
            {
                var names = new List<string>();
                foreach (var prop in kwObj.Properties())
                {
                    var arr = prop.Value as JArray;
                    if (arr != null && li < arr.Count && arr[li]?.ToString() is string v && !string.IsNullOrEmpty(v))
                    {
                        KwTo[prop.Name] = v;
                        Exact[prop.Name] = v;
                        names.Add(prop.Name);
                    }
                }
                names.Sort((a, b) => b.Length.CompareTo(a.Length));
                if (names.Count > 0)
                {
                    var escaped = names.ConvertAll(Regex.Escape);
                    _kwRegex = new Regex($"^({string.Join("|", escaped)})((?:\\s*[+−\\-]?(?:\\d+|N)[^가-힣]*)?)$", RegexOptions.Compiled);
                }
            }

            // 2) UI 사전 + 카드 사전
            var lRoot = JObject.Parse(EtherionDB.ReadDataFile($"i18n_{lang}.json"));
            if (lRoot["ui"] is JObject uiObj)
            {
                foreach (var prop in uiObj.Properties())
                {
                    if (prop.Value.Type == JTokenType.Null) continue;
                    string k = prop.Name;
                    string v = prop.Value.ToString();
                    if (Regex.IsMatch(k, @"\{\d+\}"))
                        AddPattern(k, v);
                    else
                        Exact[k] = v;
                }
                Patterns.Sort((a, b) => b.litLen.CompareTo(a.litLen));
            }

            if (lRoot["cards"] is JObject cardsObj)
            {
                foreach (var prop in cardsObj.Properties())
                {
                    if (prop.Value is not JObject ct) continue;
                    var entry = new CardTrans
                    {
                        name = ct["n"]?.ToString(),
                        flavor = ct["f"]?.ToString(),
                        kin = ct["k"]?.ToString(),
                        text = ct["t"]?.ToString()
                    };
                    CardMap[prop.Name] = entry;
                    var card = EtherionDB.Get(prop.Name);
                    if (card != null)
                    {
                        if (!string.IsNullOrEmpty(entry.name) && !string.IsNullOrEmpty(card.name)) Exact[card.name] = entry.name;
                        if (!string.IsNullOrEmpty(entry.flavor) && !string.IsNullOrEmpty(card.flavor)) Exact[card.flavor] = entry.flavor;
                        if (!string.IsNullOrEmpty(entry.kin) && !string.IsNullOrEmpty(card.kin)) Exact[card.kin] = entry.kin;
                        if (!string.IsNullOrEmpty(entry.text) && !string.IsNullOrEmpty(card.text)) Exact[card.text] = entry.text;
                    }
                }
            }
        }

        private static void AddPattern(string k, string v)
        {
            var parts = Regex.Split(k, @"\{(\d+)\}");
            string src = "^";
            var order = new List<int>();
            int lit = 0;
            for (int i = 0; i < parts.Length; i++)
            {
                if (i % 2 == 1)
                {
                    int idx = int.Parse(parts[i]);
                    if (order.Contains(idx))
                    {
                        src += "\\" + (order.IndexOf(idx) + 1);
                        order.Add(-1);
                    }
                    else
                    {
                        src += "([\\s\\S]*?)";
                        order.Add(idx);
                    }
                }
                else
                {
                    src += Regex.Escape(parts[i]);
                    lit += parts[i].Length;
                }
            }
            Patterns.Add(new PatternRule
            {
                regex = new Regex(src + "$", RegexOptions.Compiled),
                template = v,
                order = order,
                litLen = lit
            });
        }

        public static string Tr(string s)
        {
            if (CurrentLang == "ko" || string.IsNullOrEmpty(s)) return s ?? "";
            if (!HangulRegex.IsMatch(s)) return s;
            if (Memo.TryGetValue(s, out var cached)) return cached;

            string res = TranslatePiece(s.Trim(), 0);
            if (Memo.Count > 15000) Memo.Clear();
            Memo[s] = res;
            return res;
        }

        public static string CardName(CardDef c)
        {
            if (c == null) return "";
            if (CurrentLang == "ko") return c.name;
            if (CardMap.TryGetValue(c.id, out var ct) && !string.IsNullOrEmpty(ct.name)) return ct.name;
            return Tr(c.name);
        }

        public static string CardText(CardDef c)
        {
            if (c == null) return "";
            if (CurrentLang == "ko") return c.text;
            if (CardMap.TryGetValue(c.id, out var ct) && !string.IsNullOrEmpty(ct.text)) return ct.text;
            return Tr(c.text);
        }

        public static string CardFlavor(CardDef c)
        {
            if (c == null) return "";
            if (CurrentLang == "ko") return c.flavor;
            if (CardMap.TryGetValue(c.id, out var ct) && !string.IsNullOrEmpty(ct.flavor)) return ct.flavor;
            return Tr(c.flavor);
        }

        public static string CardKin(CardDef c)
        {
            if (c == null) return "";
            if (CurrentLang == "ko") return c.kin;
            if (CardMap.TryGetValue(c.id, out var ct) && !string.IsNullOrEmpty(ct.kin)) return ct.kin;
            return Tr(c.kin);
        }

        private static string TranslatePiece(string core, int depth)
        {
            if (string.IsNullOrEmpty(core) || !HangulRegex.IsMatch(core) || depth > 5) return core;
            if (Exact.TryGetValue(core, out var direct)) return direct;

            if (core.Contains('\n'))
            {
                var lines = core.Split('\n');
                for (int i = 0; i < lines.Length; i++) lines[i] = TranslatePiece(lines[i].Trim(), depth + 1);
                return string.Join("\n", lines);
            }

            if (_kwRegex != null)
            {
                var km = _kwRegex.Match(core);
                if (km.Success && KwTo.TryGetValue(km.Groups[1].Value, out var kwTr))
                    return kwTr + km.Groups[2].Value;
            }

            if (core.StartsWith("[") && core.EndsWith("]") && core.Length > 2)
            {
                string inner = TranslatePiece(core.Substring(1, core.Length - 2), depth + 1);
                return "[" + inner + "]";
            }

            foreach (var p in Patterns)
            {
                var m = p.regex.Match(core);
                if (!m.Success) continue;
                var vals = new Dictionary<int, string>();
                for (int i = 0; i < p.order.Count; i++)
                {
                    if (p.order[i] >= 0)
                        vals[p.order[i]] = TranslatePiece(m.Groups[i + 1].Value, depth + 1);
                }
                return Regex.Replace(p.template, @"\{(\d+)\}", mm =>
                {
                    int idx = int.Parse(mm.Groups[1].Value);
                    return vals.TryGetValue(idx, out var rep) ? rep : mm.Value;
                });
            }

            if (core.Contains(" · "))
            {
                var parts = core.Split(" · ");
                for (int i = 0; i < parts.Length; i++) parts[i] = TranslatePiece(parts[i], depth + 1);
                return string.Join(" · ", parts);
            }

            return core;
        }
    }
}
