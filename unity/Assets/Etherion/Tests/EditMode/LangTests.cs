using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Etherion.Core.Data;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using TMPro;
using UnityEngine;

namespace Etherion.Client.Tests
{
    // 7단계 Task 1: 말 바꾸기 — 사전이 js/i18n과 같음(export_i18n --check) · 같은 글을 웹 번역기(js/i18n.js I18N.tr)와 똑같이 바꿈 ·
    //   서식 꼬리표 사이만 · Raw 표 · 글 칸은 그대로 · 마법 짧은 문구(카드 ID 번역, 대상 색은 한국어 줄에서) · 일본어 · 중국어 기기 글꼴
    public class LangTests
    {
        static GameData D { get { return DataBundle.Shared; } }
        static string Root { get { return Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..")); } }
        static string Node { get { return new[] { "/opt/homebrew/bin/node", "/usr/local/bin/node", "/usr/bin/node" }.FirstOrDefault(File.Exists) ?? "node"; } }
        GameObject host;
        [TearDown] public void Down() { Lang.Use(PlayerPrefs.GetString(Lang.Pref, "ko")); Theme.ResetFonts(); if (host != null) UnityEngine.Object.DestroyImmediate(host); }

        static (int code, string output) RunNode(string args, string stdin = null)
        {
            var p = Process.Start(new ProcessStartInfo(Node, args) { UseShellExecute = false, RedirectStandardInput = stdin != null, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true, WorkingDirectory = Root, StandardOutputEncoding = System.Text.Encoding.UTF8 });
            if (stdin != null) { var w = new StreamWriter(p.StandardInput.BaseStream, new System.Text.UTF8Encoding(false)); w.Write(stdin); w.Close(); }
            var o = p.StandardOutput.ReadToEndAsync(); var e = p.StandardError.ReadToEndAsync();
            p.WaitForExit();
            return (p.ExitCode, o.Result + e.Result);
        }

        [Test, Timeout(120000)]
        public void Dict_Matches_Js()
        {
            var r = RunNode("\"" + Path.Combine(Root, "tools", "unity", "export_i18n.js") + "\" --check");
            Assert.AreEqual(0, r.code, r.output);
            foreach (var l in new[] { "en", "ja", "zh" }) Assert.IsNotNull(Resources.Load<TextAsset>("i18n/" + l), l);
        }

        // 견줄 글: Unity 코드의 한글 글 조각 전부 + 카드 글 + 사전 열쇠를 조금 바꾼 꼴(끝 마침표 · 빈칸 · " · "로 이음 · 자리에 숫자)
        static List<string> Samples(JObject dict)
        {
            var set = new HashSet<string>();
            var lit = new Regex(@"""((?:[^""\\\n]|\\.)*)""");
            foreach (var f in Directory.GetFiles(Path.Combine(Application.dataPath, "Etherion", "Scripts"), "*.cs", SearchOption.AllDirectories))
                foreach (Match m in lit.Matches(File.ReadAllText(f)))
                {
                    string s;
                    try { s = Regex.Unescape(m.Groups[1].Value); } catch (ArgumentException) { continue; }
                    if (s.Any(ch => ch >= '가' && ch <= '힣')) set.Add(s);
                }
            foreach (var c in D.CARD_LIST) foreach (var s in new[] { c.name, c.text, c.flavor, c.kin }) if (!string.IsNullOrEmpty(s)) set.Add(s);
            var keys = ((JObject)dict["exact"]).Properties().Select(p => p.Name).ToList();
            for (int i = 0; i < keys.Count; i += 7)
            {
                set.Add(keys[i] + "."); set.Add("  " + keys[i] + " ");
                if (i + 7 < keys.Count) set.Add(keys[i] + " · " + keys[i + 7]);
            }
            int n = 0;
            foreach (JArray p in (JArray)dict["pat"]) if (n++ % 3 == 0) set.Add(Regex.Replace((string)p[0], @"\{\d+\}", "3"));
            // “ ”는 Unity만 더 받는다(「」를 “”로 그리므로) — 웹과 견주지 않고 아래 시험에서 따로
            return set.Where(s => s.IndexOfAny(new[] { '“', '”' }) < 0).OrderBy(s => s, StringComparer.Ordinal).ToList();
        }

        [TestCase("en"), TestCase("ja"), TestCase("zh"), Timeout(300000)]
        public void Tr_SameAsWeb(string lang)
        {
            Lang.Use(lang);
            var dict = JObject.Parse(Resources.Load<TextAsset>("i18n/" + lang).text);
            var input = Samples(dict);
            Assert.Greater(input.Count, 3000, "견줄 글이 충분함");
            var r = RunNode("\"" + Path.Combine(Root, "tools", "unity", "i18n_web.js") + "\" " + lang, new JArray(input).ToString(Newtonsoft.Json.Formatting.None));
            Assert.AreEqual(0, r.code, r.output);
            var web = (JArray)JObject.Parse(r.output)["out"];
            Assert.AreEqual(input.Count, web.Count);
            var bad = new List<string>();
            for (int i = 0; i < input.Count; i++)
            {
                var mine = Lang.Tr(input[i]);
                if (mine != (string)web[i]) bad.Add(input[i] + "\n   웹: " + (string)web[i] + "\n   Unity: " + mine);
            }
            int changed = input.Where((s, i) => (string)web[i] != s).Count();
            UnityEngine.Debug.Log(lang + ": " + input.Count + "개 중 " + changed + "개 번역 · 다름 " + bad.Count);
            Assert.AreEqual(0, bad.Count, string.Join("\n", bad.Take(15)));
            Assert.Greater(changed, input.Count / 2, "대부분 번역됨");
        }

        [Test]
        public void Rich_Tags_Raw_Quotes()
        {
            Lang.Use("ko");
            Assert.IsFalse(Lang.On);
            Assert.AreEqual("설정", Lang.TrRich("설정"));
            Lang.Use("en");
            var o = Lang.TrRich("<b>설정</b>  <size=78%><color=#8a8577>— 연출 속도</color></size>");
            Assert.AreEqual("<b>" + Lang.Tr("설정") + "</b>  <size=78%><color=#8a8577>" + Lang.Tr("— 연출 속도") + "</color></size>", o);
            StringAssert.DoesNotMatch("[가-힣]", o);
            Assert.AreEqual(Lang.Raw("한국어") + " <b>" + Lang.Tr("설정") + "</b>", Lang.TrRich(Lang.Raw("한국어") + " <b>설정</b>"), "Raw 뒤 조각만 그대로");
            // 「」를 “”로 그린 글도 같은 번역
            var key = ((JObject)JObject.Parse(Resources.Load<TextAsset>("i18n/en").text)["exact"]).Properties().Select(p => p.Name).First(k => k.Contains("「") && k.Length < 40);
            Assert.AreEqual(Lang.Tr(key), Lang.Tr(key.Replace("「", "“").Replace("」", "”")), key);
            Assert.AreEqual("You can change the language after the match ends.", Lang.T("대전이 끝난 뒤에 언어를 바꿀 수 있습니다."));
        }

        [Test]
        public void Attach_Skip_TextBox()
        {
            host = new GameObject("Host", typeof(RectTransform));
            Lang.Use("ko");
            var k = Gfx.Text(host.transform, "K", Theme.Body, 14, Color.white, TextAlignmentOptions.Left);
            Assert.IsNull(k.textPreprocessor, "한국어면 붙이지 않음");
            Lang.Use("en");
            var t = Gfx.Text(host.transform, "T", Theme.Body, 14, Color.white, TextAlignmentOptions.Left);
            Assert.IsNotNull(t.textPreprocessor);
            t.text = "설정";
            Assert.AreEqual("설정", t.text, "코드가 읽는 글은 한국어 그대로");
            Assert.AreEqual("Settings", t.textPreprocessor.PreprocessText(t.text), "그리는 글은 번역");
            var box = new TextBox(host.transform, "Box", "이메일", "6자리");
            box.Value = "설정";
            Assert.IsNull(box.field.textComponent.textPreprocessor, "넣은 글은 바꾸지 않음");
            Assert.IsNotNull(box.field.placeholder.GetComponent<TMP_Text>().textPreprocessor, "자리 글은 바꿈");
        }

        [Test]
        public void SpellBrief_Translated_ToneFromKorean()
        {
            Lang.Use("en");
            var c = D.CARD_LIST.First(x => x.type != "unit" && x.type != "item" && Lang.Brief(x.id) != null && D.KW.SPELL_BRIEF.ContainsKey(x.id) && D.KW.SPELL_BRIEF[x.id].StartsWith("{"));
            var f = CardFace.Of(D, c);
            Assert.Greater(f.brief.Count, 0);
            var first = f.brief[0];
            Assert.IsNotNull(first.tone, c.id);
            StringAssert.StartsWith("{" + first.tone + "}", D.KW.SPELL_BRIEF[c.id], "색은 한국어 대상에서");
            StringAssert.DoesNotMatch("[가-힣]", first.target ?? "");
            Lang.Use("ko");
            var k = CardFace.Of(D, c);
            Assert.IsNull(k.brief[0].tone);
            Assert.AreEqual(first.tone, k.brief[0].target);
        }

        // Unity 보충 사전(tools/unity/i18n_extra.js) · 단체 기본 덱 이름 · 룰북은 웹 번역기로 그린 본문(rulebook_<말>.json)
        [Test]
        public void Supplement_DeckName_Rulebook()
        {
            Lang.Use("en");
            Assert.AreEqual("Sound On", Lang.Tr("소리 켬"));
            Assert.AreEqual("3 short", Lang.Tr("3장 부족"));
            var g = D.T.GROUPS["B1"];
            StringAssert.EndsWith(" Deck", Lang.Tr(g.name + " 덱"));
            StringAssert.DoesNotMatch("[가-힣]", Lang.Tr(g.name + " 덱"));
            int Hangul(List<Reading.Chapter> b) { return b.Sum(c => c.blocks.Sum(x => Regex.Matches(x.ToString(), "[가-힣]").Count)); }
            var en = Reading.Shared.Book("rulebook");
            Lang.Use("ko");
            var ko = Reading.Shared.Book("rulebook");
            Assert.AreSame(Reading.Shared.rulebook, ko);
            Assert.AreEqual(ko.Count, en.Count);
            Assert.AreEqual(ko.Select(c => c.id), en.Select(c => c.id));
            Assert.Less(Hangul(en), Hangul(ko) / 5, "본문 줄은 웹 번역기로 이미 바뀜(표 칸은 전처리기가)");
        }

        [Test]
        public void LangFont_FromDevice()
        {
            Lang.Use("ja"); Theme.ResetFonts();
            var ja = Theme.Body;
            Assert.IsNotNull(ja);
            UnityEngine.Debug.Log("ja 글꼴: " + Theme.LangFontName);
            if (Theme.LangFontName != null)
            {
                Assert.IsTrue(ja.HasCharacter('あ', false, true) || ja.TryAddCharacters("あ"), "가나");
                Assert.IsTrue(ja.fallbackFontAssetTable.Count > 0, "한글은 함렛으로");
                Assert.AreSame(ja, Theme.CardName);
                Assert.AreSame(ja, Theme.Number.fallbackFontAssetTable[0], "Cinzel도 그 말 글꼴로 이어 그림");
            }
            Lang.Use("ko"); Theme.ResetFonts();
            Assert.IsNull(Theme.LangFontName);
            Assert.AreNotSame(ja, Theme.Body);
        }
    }
}
