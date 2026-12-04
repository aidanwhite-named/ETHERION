using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Etherion.Core.Data;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Etherion.Client.Tests
{
    // 6단계 Task 2: 로그인 화면 — 깃발 고르기 규칙 · 화면 모드 · 누르기 · 기기 쪽 확인 순서, 진짜 로컬 서버로 가입 → 로그아웃 → 로그인
    public class LoginTests
    {
        static GameData D { get { return DataBundle.Shared; } }
        GameObject host;
        [TearDown] public void Down() { if (host != null) UnityEngine.Object.DestroyImmediate(host); }

        static T Sync<T>(Func<Task<T>> f) { return Task.Run(f).GetAwaiter().GetResult(); }

        sealed class Fake : ITransport
        {
            public readonly List<string> paths = new List<string>();
            public Func<string, JObject, (int, string)> answer;
            public Task<(int, string)> Send(string method, string url, string body, string token)
            {
                var path = url.Substring(url.IndexOf("/api", StringComparison.Ordinal));
                paths.Add(path);
                return Task.FromResult(answer(path, body == null ? null : JObject.Parse(body)));
            }
        }

        static Fake HelloFake(bool code)
        {
            return new Fake
            {
                answer = (p, b) =>
                {
                    if (p == "/api/hello") return (200, new JObject { ["ok"] = true, ["etherion"] = true, ["auth"] = new JObject { ["code"] = code, ["pwMin"] = 8, ["emailRequired"] = false } }.ToString());
                    if (p == "/api/login")
                        return (string)b["pw"] == "rightpass"
                            ? (200, new JObject { ["ok"] = true, ["token"] = "T", ["rev"] = 1, ["me"] = new JObject { ["id"] = (string)b["id"], ["gold"] = 50 } }.ToString())
                            : (200, new JObject { ["ok"] = false, ["msg"] = "이름 또는 암호가 맞지 않습니다." }.ToString());
                    return (404, "{\"ok\":false}");
                }
            };
        }

        [Test]
        public void Picks_OnePerFaction_UpToThree()
        {
            var p = new FactionPicks(D);
            var facs = new List<FactionDef>(); foreach (var kv in D.T.FACTIONS) facs.Add(kv.Value);
            Assert.AreEqual(3, facs.Count);
            Assert.IsNull(p.ButtonLabel, "보는 깃발이 없으면 단추 없음");
            string a0 = facs[0].groups[0], a1 = facs[0].groups[1], b0 = facs[1].groups[0], c2 = facs[2].groups[2];
            p.Look(a0); Assert.AreEqual("이 깃발 선택", p.ButtonLabel); p.Toggle();
            Assert.IsTrue(p.IsPicked(a0)); Assert.AreEqual("선택 풀기", p.ButtonLabel);
            p.Look(a1); Assert.AreEqual("이 깃발로 바꾸기", p.ButtonLabel); p.Toggle();
            Assert.IsFalse(p.IsPicked(a0), "같은 진영은 하나만"); Assert.IsTrue(p.IsPicked(a1));
            p.Look(c2); p.Toggle(); p.Look(b0); p.Toggle();
            CollectionAssert.AreEqual(new[] { a1, b0, c2 }, p.Chosen, "진영 차례대로");
            StringAssert.Contains("(3/3 · 무료)", p.Summary);
            p.Look(b0); p.Toggle();
            CollectionAssert.AreEqual(new[] { a1, c2 }, p.Chosen, "다시 누르면 풂");
        }

        RectTransform Root()
        {
            host = new GameObject("Host", typeof(RectTransform));
            var r = (RectTransform)host.transform; r.sizeDelta = new Vector2(1600, 720);
            return r;
        }

        static Vector2 Center(Transform root, string name)
        {
            var r = (RectTransform)root.Find("Login/" + name);
            Assert.IsNotNull(r, name);
            return new Vector2(r.anchoredPosition.x + r.sizeDelta.x / 2, -r.anchoredPosition.y + r.sizeDelta.y / 2);
        }

        [Test]
        public void Screen_Modes_Taps_And_ClientChecks()
        {
            var root = Root();
            var fake = HelloFake(true);
            var net = new Net(fake, "http://x");
            Assert.IsTrue(Sync(() => net.Hello()));
            var ls = new LoginScreen(root, D);
            string entered = null; ls.Entered = m => entered = m;
            bool practiced = false; ls.Practice = () => practiced = true;
            var size = new Vector2(1600, 720);

            ls.ShowOffline(size, "http://nowhere");
            Assert.AreEqual(LoginScreen.Mode.Offline, ls.Now);
            Assert.AreEqual("http://nowhere", ls.Field("server").Value);
            ls.Tap(Center(root, "Practice")); Assert.IsTrue(practiced, "연습 대전만");

            ls.Show(size, net);
            Assert.AreEqual(LoginScreen.Mode.Login, ls.Now); Assert.IsTrue(ls.Open);
            Assert.IsTrue(ls.Field("liId").Visible); Assert.IsFalse(ls.Field("nwId").Visible);

            // 빈 칸 → 기기에서 바로 막음(서버에 보내지 않음)
            var r0 = ls.SubmitAsync().Result;
            Assert.AreEqual(FlowKind.Fail, r0.kind); StringAssert.Contains("암호", ls.Error);
            Assert.IsFalse(fake.paths.Contains("/api/login"));

            // 메일 코드 모드 오가기
            ls.Tap(Center(root, "ToCode")); Assert.AreEqual(LoginScreen.Mode.Code, ls.Now);
            Assert.IsTrue(ls.Field("lcMail").Visible);
            ls.Tap(Center(root, "ToLogin")); Assert.AreEqual(LoginScreen.Mode.Login, ls.Now);

            // 새 모험가: 깃발 누름 → 이야기 판 → 고름, 동의 없이 등록 → 막힘
            ls.Tap(Center(root, "TabNew")); Assert.AreEqual(LoginScreen.Mode.New, ls.Now);
            Assert.IsTrue(ls.Field("nwMail").Visible, "코드가 켜진 서버면 메일 줄");
            string g = null; foreach (var kv in D.T.FACTIONS) { g = kv.Value.groups[1]; break; }
            ls.Tap(ls.TileRect(g).center);
            Assert.AreEqual(g, ls.Picks.View); Assert.IsFalse(ls.Picks.IsPicked(g), "누르면 먼저 이야기만");
            ls.Tap(Center(root, "LorePick"));
            Assert.IsTrue(ls.Picks.IsPicked(g));
            ls.Field("nwId").Value = "새사람";
            var r1 = ls.SubmitAsync().Result;
            Assert.AreEqual(FlowKind.Fail, r1.kind); StringAssert.Contains("동의", ls.Error);
            ls.AgreeAll();
            ls.Field("nwMail").Value = "a@b.c";
            var r2 = ls.SubmitAsync().Result;
            StringAssert.Contains("코드 받기", ls.Error, "메일을 넣었으면 코드부터");
            Assert.IsFalse(fake.paths.Contains("/api/register"));

            // 로그인: 틀린 암호 → 서버 글, 맞는 암호 → 들어옴
            ls.Tap(Center(root, "TabLogin")); Assert.AreEqual(LoginScreen.Mode.Login, ls.Now);
            ls.Field("liId").Value = "가람"; ls.Field("liPw").Value = "wrongpass";
            var r3 = ls.SubmitAsync().Result;
            Assert.AreEqual(FlowKind.Fail, r3.kind); StringAssert.Contains("맞지 않습니다", ls.Error);
            ls.Field("liPw").Value = "rightpass";
            var r4 = ls.SubmitAsync().Result;
            Assert.AreEqual(FlowKind.In, r4.kind);
            Assert.AreEqual("환영합니다, 가람.", entered); Assert.IsFalse(ls.Open);
            Assert.AreEqual("T", net.Token);
        }

        [Test]
        public void Screen_NoCodeServer_HidesMailRows()
        {
            var root = Root();
            var net = new Net(HelloFake(false), "http://x");
            Assert.IsTrue(Sync(() => net.Hello()));
            var ls = new LoginScreen(root, D);
            ls.Show(new Vector2(1600, 720), net);
            Assert.IsFalse(root.Find("Login/ToCode").gameObject.activeSelf, "메일 코드가 꺼진 서버면 링크 없음");
            ls.Go(LoginScreen.Mode.New);
            Assert.IsFalse(ls.Field("nwMail").Visible);
            Assert.IsTrue(ls.Field("nwId").Visible);
        }

        [Test, Timeout(90000)]
        public void Flow_LocalServer_Register_Logout_Login()
        {
            using (var srv = new NetTests.LocalServer())
            {
                var net = new Net(new HttpTransport(), srv.Url);
                Assert.IsTrue(Sync(() => net.Hello()));
                var flow = new LoginFlow(net);
                var picks = new FactionPicks(D);
                var f = new LoginFlow.Form { name = "첫돌시험", pw = "longpassword1", groups = picks.Chosen, terms = true, privacy = true, age14 = true };
                var r0 = Sync(() => flow.Register(f));
                Assert.AreEqual(FlowKind.Fail, r0.kind); StringAssert.Contains("깃발", r0.msg);
                string g0 = null, g1 = null; int i = 0;
                foreach (var kv in D.T.FACTIONS) { if (i == 0) g0 = kv.Value.groups[0]; if (i == 2) g1 = kv.Value.groups[1]; i++; }
                picks.Look(g0); picks.Toggle(); picks.Look(g1); picks.Toggle();
                f.groups = picks.Chosen;
                var r1 = Sync(() => flow.Register(f));
                Assert.AreEqual(FlowKind.In, r1.kind, r1.msg);
                StringAssert.Contains("깃발로 등록되었습니다", r1.msg);
                var owned = (JObject)net.Me["owned"];
                Assert.IsTrue(owned != null && owned.Value<bool?>(g0) == true && owned.Value<bool?>(g1) == true, "고른 깃발 둘: " + owned);
                var dup = Sync(() => new LoginFlow(new Net(new HttpTransport(), srv.Url)).Register(f));
                Assert.AreEqual(FlowKind.Fail, dup.kind, "같은 이름은 서버가 막음");
                Task.Run(() => net.Logout()).GetAwaiter().GetResult();
                var bad = Sync(() => flow.Login("첫돌시험", "wrongpassword"));
                Assert.AreEqual(FlowKind.Fail, bad.kind);
                var ok = Sync(() => flow.Login("첫돌시험", "longpassword1"));
                Assert.AreEqual(FlowKind.In, ok.kind, ok.msg); Assert.AreEqual("환영합니다, 첫돌시험.", ok.msg);
            }
        }
    }
}
