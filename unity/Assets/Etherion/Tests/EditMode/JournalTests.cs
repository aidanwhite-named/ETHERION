using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Etherion.Core.Data;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Etherion.Client.Tests
{
    // 6단계 Task 8: 퀘스트 수첩 — 수첩 값(도감 % · 레벨 · 업적 값 · 받을 것의 수)이 게임 js와 같은지 · 화면(탭 · 받기 단추 · 칭호 · 도감 · 다시보기 목록) ·
    //   다시보기 저장소(5판까지 · 지우기) · 로컬 서버에서 퀘스트 · 업적 받기 → 칭호 달기(화면 그대로)
    public class JournalTests
    {
        static GameData D { get { return DataBundle.Shared; } }
        GameObject host;
        string replayPath;
        [SetUp] public void Up() { replayPath = Path.Combine(Path.GetTempPath(), "etherion-replays-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".json"); ReplayStore.PathOverride = replayPath; }
        [TearDown] public void Down() { if (host != null) UnityEngine.Object.DestroyImmediate(host); ReplayStore.Clear(); ReplayStore.PathOverride = null; }
        static T Sync<T>(Func<Task<T>> f) { return Task.Run(f).GetAwaiter().GetResult(); }
        // 화면 일(async)은 UnitySynchronizationContext에서 돈다 — 시간으로 기다리며 메인 스레드 일을 돌린다
        static IEnumerator Until(Func<bool> c, string what, double sec = 20)
        {
            var sw = Stopwatch.StartNew();
            while (!c()) { if (sw.Elapsed.TotalSeconds > sec) Assert.Fail(what + ": 시간 초과"); MainThread.Drain(); yield return null; }
            for (int i = 0; i < 5; i++) { MainThread.Drain(); yield return null; }
        }

        static string F { get { return D.Manifest.groups[0]; } }
        static string G2 { get { return D.Manifest.groups[1]; } }
        static JObject Q(string id, int n, int goal, bool done, bool got, string flag = null)
        {
            var q = new JObject { ["id"] = id, ["n"] = n, ["goal"] = goal, ["gold"] = 50, ["done"] = done, ["got"] = got };
            if (flag != null) q["flag"] = flag;
            return q;
        }
        // 깃발 둘을 가진 모험가: F는 카드를 많이, G2는 조금 · 퀘스트 하나 끝남 · 별 7개(상자 둘) · 업적 값 몇
        static JObject Me(bool guest = false)
        {
            var col = new JObject();
            var poolF = new JournalData(D, null).BookPool(F);
            for (int i = 0; i < poolF.Count; i++) col[poolF[i]] = i % 4 == 0 ? 0 : i % 3 == 0 ? 1 : 3;
            foreach (var id in new JournalData(D, null).BookPool(G2).Take(2)) col[id] = 1;
            var J = JournalData.J;
            var d0 = (string)J["daily"][0]["id"]; var d1 = (string)J["daily"][1]["id"]; var w0 = (string)J["weekly"][0]["id"];
            var flagDef = (J["daily"] as JArray).OfType<JObject>().FirstOrDefault(x => x.Value<bool?>("flag") == true);
            var daily = new JArray(Q(d0, 1, 1, true, false), Q(d1, 0, 3, false, false));
            if (flagDef != null) daily.Add(Q((string)flagDef["id"], 0, (int)flagDef["goal"], false, false, F));
            return new JObject
            {
                ["id"] = "수첩가", ["guest"] = guest, ["admin"] = false, ["group"] = F, ["gold"] = 1000, ["xp"] = 2500000,
                ["owned"] = new JObject { [F] = true, [G2] = true }, ["collection"] = col,
                ["quests"] = new JObject { ["day"] = "x", ["week"] = "y", ["daily"] = daily, ["weekly"] = new JArray(Q(w0, 2, 5, false, false)), ["stars"] = 7, ["starGot"] = new JArray(0), ["reroll"] = 0 },
                ["ach"] = new JObject { ["c"] = new JObject { ["matches"] = 30, ["wins"] = 12, ["quests"] = 4 }, ["flags"] = new JObject { [F] = true, [G2] = true }, ["got"] = new JObject { ["m1"] = 1700000000000L } },
                ["titles"] = new JArray("thousand"), ["title"] = null,
                ["rank"] = new JObject { ["season"] = "2026-12", ["pts"] = 120, ["w"] = 3, ["l"] = 1, ["bestTier"] = 0, ["prev"] = new JObject { ["season"] = "2026-11", ["best"] = 2, ["got"] = false } },
                ["book"] = new JObject { ["got"] = new JArray() },
            };
        }

        [Test, Timeout(60000)]
        public void Values_Match_Game_Js()
        {
            string root = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            string node = new[] { "/opt/homebrew/bin/node", "/usr/local/bin/node", "/usr/bin/node" }.FirstOrDefault(File.Exists) ?? "node";
            var me = Me();
            long[] xps = { 0, 179999, 180000, 2500000, 50000000, 999999999 };
            string js = Path.Combine(Path.GetTempPath(), "etherion-journal-" + Guid.NewGuid().ToString("N").Substring(0, 6) + ".js");
            File.WriteAllText(js, "const R=require(" + new JValue(Path.Combine(root, "server", "rules.js")).ToString(Newtonsoft.Json.Formatting.None) + ").load();const vm=require('vm');" +
                "R.ctx.__u=" + me.ToString(Newtonsoft.Json.Formatting.None) + ";R.ctx.__xps=" + new JArray(xps) + ";" +
                "console.log(JSON.stringify(vm.runInContext(`(()=>{const u=__u;if(!LEVEL.table)LEVEL.build();const book={};for(const g of GROUP_IDS)book[g]=questBookOf(u,g);" +
                "return {book,pct:questBookPct(u),ready:questReady(u),lv:__xps.map(x=>LEVEL.of(x)),ach:Object.fromEntries(ACHIEVEMENTS.map(a=>[a.id,a.v(u)])),tier:questTierOf(130),best:questBestTier(u),title:titleName('flag:'+u.group),title2:titleName('thousand')};})()`,R.ctx)));");
            try
            {
                var p = Process.Start(new ProcessStartInfo(node, "\"" + js + "\"") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true, WorkingDirectory = root, StandardOutputEncoding = System.Text.Encoding.UTF8, StandardErrorEncoding = System.Text.Encoding.UTF8 });
                string o = p.StandardOutput.ReadToEnd(), e = p.StandardError.ReadToEnd(); p.WaitForExit();
                Assert.AreEqual(0, p.ExitCode, e);
                var j = JObject.Parse(o.Trim().Split('\n').Last());
                var jd = new JournalData(D, me);
                foreach (var g in D.Manifest.groups)
                {
                    var b = jd.BookOf(g); var t = j["book"][g];
                    Assert.AreEqual((int)t["have"], b.have, g); Assert.AreEqual((int)t["all"], b.all, g); Assert.AreEqual((int)t["got"], b.got, g); Assert.AreEqual((int)t["max"], b.max, g); Assert.AreEqual((int)t["pct"], b.pct, g);
                }
                Assert.AreEqual((int)j["pct"], jd.BookPct, "questBookPct");
                for (int i = 0; i < xps.Length; i++) Assert.AreEqual((int)j["lv"][i], JournalData.LevelOf(xps[i]), "LEVEL.of " + xps[i]);
                foreach (var a in JournalData.AchList) Assert.AreEqual((int)j["ach"][(string)a["id"]], jd.AchValue(a), "업적 값 " + a["id"] + " (" + a["v"] + ")");
                Assert.AreEqual((int)j["tier"], JournalData.TierOf(130)); Assert.AreEqual((int)j["best"], jd.BestTier);
                Assert.AreEqual((int)j["ready"], jd.Ready, "questReady(위 띠의 수)");
                Assert.AreEqual((string)j["title"], jd.TitleName("flag:" + F)); Assert.AreEqual((string)j["title2"], jd.TitleName("thousand"));
            }
            finally { try { File.Delete(js); } catch (Exception) { } }
        }

        [Test]
        public void Data_Texts_Dots_Time()
        {
            var jd = new JournalData(D, Me());
            Assert.IsTrue(jd.Ok); Assert.IsFalse(new JournalData(D, Me(guest: true)).Ok); Assert.AreEqual(0, new JournalData(D, Me(guest: true)).Ready, "필멸자는 받을 것 없음");
            Assert.AreEqual(1 + 1, jd.Dot("quest"), "끝낸 퀘스트 1 + 별 7개로 열 상자(3개 상자는 이미 엶) 1");
            Assert.AreEqual(1, jd.Dot("rank"), "지난 시즌 보상");
            var flagged = jd.Daily.FirstOrDefault(q => q["flag"] != null);
            if (flagged != null) StringAssert.Contains("“" + D.T.GROUPS[F].name + "”", jd.QuestText(flagged));
            Assert.AreEqual("", jd.TitleName("flag:없는깃발"));
            StringAssert.Contains("수레바퀴 표 2장", jd.StarWhat(JournalData.StarBoxes[0]));
            StringAssert.Contains("%", jd.CardOdds(new JObject { ["rare"] = .9, ["epic"] = .1 }));
            var sat = new DateTime(2026, 12, 5, 22, 30, 0);
            Assert.AreEqual(TimeSpan.FromMinutes(90), JournalData.ToNextDay(sat));
            var wk = JournalData.ToNextWeek(sat); Assert.Greater(wk.TotalMinutes, 0); Assert.LessOrEqual(wk.TotalDays, 7);
            Assert.AreEqual("1시간 30분", JournalData.Left(TimeSpan.FromMinutes(90))); Assert.AreEqual("2일 3시간", JournalData.Left(TimeSpan.FromHours(51)));
        }

        JournalScreen NewScreen(JObject me)
        {
            host = new GameObject("Host", typeof(RectTransform));
            var root = (RectTransform)host.transform; root.sizeDelta = new Vector2(1600, 720);
            var s = new JournalScreen(root, D);
            s.Replays = ReplayStore.All; s.RemoveReplay = ReplayStore.Remove;
            s.Show(new Vector2(1600, 720), me, null);
            return s;
        }

        [Test]
        public void Screen_Tabs_Buttons()
        {
            var me = Me(); var s = NewScreen(me);
            Assert.AreEqual("quest", s.Tab);
            foreach (var k in new[] { "quest", "ach", "book", "rank", "replay" }) Assert.IsTrue(s.Has("tab:" + k), k);
            Assert.IsTrue(s.Has("q:claim:daily:0"), "끝낸 퀘스트 = 받기"); Assert.IsTrue(s.Has("q:reroll:1"), "끝내지 않은 오늘 퀘스트 = 바꾸기");
            Assert.IsFalse(s.Has("q:reroll:0")); Assert.IsTrue(s.Has("star:1"), "별 7개 = 둘째 상자"); Assert.IsFalse(s.Has("star:0"), "이미 연 상자"); Assert.IsFalse(s.Has("star:2"));
            StringAssert.Contains("2", s.SideText);
            s.Press("tab:ach"); Assert.AreEqual("ach", s.Tab);
            Assert.IsTrue(s.Has("ach:m25"), "30판 = 단련 받기"); Assert.IsFalse(s.Has("ach:m1"), "이미 받음"); Assert.IsFalse(s.Has("ach:m100"));
            Assert.IsTrue(s.Has("title:thousand")); StringAssert.Contains(new JournalData(D, me).TitleName("thousand"), s.PageText);
            s.Press("tab:book"); Assert.IsTrue(s.Has("flag:" + F) && s.Has("flag:" + G2));
            var b = new JournalData(D, me).BookOf(F);
            StringAssert.Contains(b.pct + "%", s.PageText);
            foreach (var m in JournalData.BookMs) Assert.AreEqual(b.pct >= (int)m["p"], s.Has("book:" + F + ":" + (int)m["p"]), "도감 " + m["p"] + "%");
            s.Press("flag:" + G2); Assert.AreEqual(G2, s.Flag);
            s.Press("tab:rank"); Assert.IsTrue(s.Has("rank:claim"));
            s.Press("tab:replay"); StringAssert.Contains("아직 남은 판이 없습니다", s.PageText);
            // 필멸자: 보기만
            s.Refresh(Me(guest: true)); s.Press("tab:quest"); Assert.IsFalse(s.Has("q:claim:daily:0")); StringAssert.Contains("필멸자", s.PageText);
        }

        static ReplayRec Rec(int i, string who = "수첩가", bool won = true)
        {
            return new ReplayRec { at = ShopData.NowMs - i * 60000, who = who, won = won, turn = 10 + i, data = new ResumeData { seed = i, g0 = F, g1 = G2, level = "normal", log = new List<ResumeData.Line> { new ResumeData.Line { t = "ready" } } } };
        }

        [Test]
        public void ReplayStore_Keeps_Five_And_Screen_Lists()
        {
            for (int i = 0; i < 7; i++) ReplayStore.Add(Rec(6 - i));
            var all = ReplayStore.All();
            Assert.AreEqual(ReplayStore.Keep, all.Count); Assert.AreEqual(0, all[0].data.seed, "새것이 앞"); Assert.AreEqual("ready", all[0].data.log[0].t);
            ReplayStore.Remove(0); Assert.AreEqual(4, ReplayStore.All().Count); Assert.AreEqual(1, ReplayStore.All()[0].data.seed);
            ReplayStore.Add(Rec(9, who: "남", won: false));
            var s = NewScreen(Me()); string act = null; s.Act = a => act = a;
            s.Press("tab:replay");
            Assert.IsFalse(s.Has("replay:0"), "남의 기록은 숨김"); Assert.IsTrue(s.Has("replay:1"));
            StringAssert.Contains("승리", s.PageText); StringAssert.Contains(D.T.GROUPS[G2].name, s.PageText);
            s.Press("replay:1"); Assert.AreEqual("replay:1", act);
            s.Press("rdel:1"); Assert.AreEqual(4, ReplayStore.All().Count);
            File.WriteAllText(replayPath, "망가진 글"); Assert.AreEqual(0, ReplayStore.All().Count, "망가진 파일은 빈 목록");
        }

        // 로컬 서버: 가입 → 수첩 열기(questSync) → 서버 자료를 고쳐 퀘스트 끝냄 · 1,000판 → 화면에서 받기 · 업적 받기(칭호) · 칭호 달기
        [UnityTest, Timeout(120000)]
        public IEnumerator LocalServer_Claim_Quest_Ach_Title_On_Screen()
        {
            using (var srv = new NetTests.LocalServer())
            {
                var net = new Net(new HttpTransport(), srv.Url);
                var r = Sync(() => net.Register("수첩시험", "longpassword1", new[] { F }, null, NetTests.Agree));
                Assert.IsTrue(r.ok, r.msg);
                var s = NewScreen(net.Me); s.Net = net; string toast = null; s.Toast = x => toast = x;
                var t = s.Sync(); yield return Until(() => t.IsCompleted, "questSync");
                Assert.IsNotNull(net.Me["quests"]?["daily"], "questSync가 오늘 퀘스트를 뽑음");
                Assert.AreEqual(3, ((JArray)net.Me["quests"]["daily"]).Count);
                var token = net.Token;
                srv.Restart(db =>
                {
                    var u = (JObject)db["users"]["수첩시험"];
                    var q = (JObject)u["quests"]["daily"][0]; q["n"] = q["goal"]; q["done"] = true;
                    u["ach"]["c"]["matches"] = 1000;
                });
                var net2 = new Net(new HttpTransport(), srv.Url);
                var rs = Sync(() => net2.Resume(token)); Assert.IsTrue(rs.ok, rs.msg);
                s.Net = net2; s.Refresh(net2.Me);
                int gold0 = (int)net2.Me["gold"];
                int qGold = (int)net2.Me["quests"]["daily"][0]["gold"];
                Assert.IsTrue(s.Press("q:claim:daily:0"));
                yield return Until(() => toast != null, "퀘스트 받기");
                Assert.IsTrue((bool)net2.Me["quests"]["daily"][0]["got"], "받음: " + toast);
                Assert.AreEqual(gold0 + qGold, (int)net2.Me["gold"]); Assert.AreEqual(1, (int)net2.Me["quests"]["stars"]);
                StringAssert.Contains("" + qGold, toast ?? "");
                Assert.IsFalse(s.Has("q:claim:daily:0"));
                // 업적: 1,000판 → 칭호 thousand
                s.Press("tab:ach"); Assert.IsTrue(s.Has("ach:m1000"));
                toast = null; s.Press("ach:m1000");
                yield return Until(() => toast != null, "업적 받기");
                Assert.IsTrue(new JournalData(D, net2.Me).AchGot("m1000"), toast);
                Assert.IsTrue(s.Has("title:thousand"));
                s.Press("title:thousand");
                yield return Until(() => (string)net2.Me["title"] == "thousand" && s.Has("title:thousand"), "칭호 달기");
                Assert.AreEqual("thousand", (string)net2.Me["title"]);
                // 서버가 거절하면 그 글
                Sync(() => net2.Run("questClaim", "daily", 0));
                var again = Sync(() => net2.Run("questClaim", "daily", 0)) as JObject;
                Assert.IsNotNull(again); Assert.AreEqual(false, again.Value<bool?>("ok")); StringAssert.Contains("이미", (string)again["msg"]);
            }
        }
    }
}
