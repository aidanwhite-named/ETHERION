using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Etherion.Client.Tests
{
    // 6단계 Task 12: 나머지 화면 — 원정(이어하기만) · 설정 창 · 계정 관리(로컬 서버: 암호 바꾸기 · 다른 기기 나가기 · 탈퇴) · 관리자 보관소 · 관리자 상점
    public class Task12Tests
    {
        static GameData D { get { return DataBundle.Shared; } }
        GameObject host;
        float speed0; string fx0;
        [SetUp] public void Up() { speed0 = Pace.Speed; fx0 = PlayerPrefs.GetString(FxTier.Pref, ""); }
        [TearDown]
        public void Down()
        {
            if (host != null) UnityEngine.Object.DestroyImmediate(host);
            Pace.Speed = speed0; PlayerPrefs.DeleteKey(SettingsPanel.PrefSpeed); PlayerPrefs.DeleteKey(SettingsPanel.PrefTurnLimitOff);
            PlayerPrefs.SetString(FxTier.Pref, fx0); FxTier.Override(null); PlayerPrefs.DeleteKey(ArcadeBox.PrefOpen);
        }
        static T Sync<T>(Func<Task<T>> f) { return Task.Run(f).GetAwaiter().GetResult(); }
        static IEnumerator Until(Func<bool> c, string what, double sec = 20)
        {
            var sw = Stopwatch.StartNew();
            while (!c()) { if (sw.Elapsed.TotalSeconds > sec) Assert.Fail(what + ": 시간 초과"); MainThread.Drain(); yield return null; }
            for (int i = 0; i < 5; i++) { MainThread.Drain(); yield return null; }
        }
        RectTransform Root() { host = new GameObject("Host", typeof(RectTransform)); var r = (RectTransform)host.transform; r.sizeDelta = new Vector2(1600, 720); return r; }

        static string F { get { return D.Manifest.groups[1]; } }
        static OrderedMap<string, int> Starter(string g) { var m = new OrderedMap<string, int>(); foreach (var kv in D.STARTER_DECKS[g]) m[kv.Key] = kv.Value; return m; }
        static JObject Me(JObject exp = null)
        {
            var me = new JObject
            {
                ["id"] = "원정가", ["gold"] = 100, ["admin"] = false, ["group"] = F, ["owned"] = new JObject { [F] = true },
                ["decks"] = new JObject { [F] = new JObject { ["name"] = "덱", ["cards"] = DeckEdit.Json(Starter(F)) } }, ["stats"] = new JObject { ["w"] = 0, ["l"] = 0 },
            };
            if (exp != null) me["expedition"] = exp;
            return me;
        }

        [Test]
        public void Expedition_Route_Fight_Rules_End_Choose()
        {
            var me = Me(ExpData.Make(D, F, Starter(F), 3));
            var x = new ExpData(D, me);
            Assert.IsTrue(x.InProgress); Assert.AreEqual(6, x.Route.Count); Assert.AreEqual(6, ExpData.Len);
            var kinds = x.Route.Select(n => (string)n["kind"]).ToList();
            CollectionAssert.AreEqual(new[] { "group", "group", "dragon", "group", "dragon", "void" }, kinds);
            Assert.AreEqual(D.T.GROUPS[F].faction, D.T.GROUPS[(string)x.Route[0]["g"]].faction, "이웃(같은 진영) 먼저");
            // 단체 판: 그 깃발 · 규칙 없음
            var (opp, name, rules) = x.Fight(11);
            Assert.AreEqual((string)x.Route[0]["g"], opp); Assert.IsNull(rules); Assert.AreEqual(D.T.GROUPS[opp].ai ?? D.T.GROUPS[opp].name, name);
            // 이김 → 보상 후보 3장(그 단체 카드) · 다음 관문
            x.OnEnd(true, new System.Random(1));
            Assert.AreEqual(1, x.Stage); var p = x.Pending; Assert.AreEqual(3, p.Count);
            Assert.IsTrue(p.All(id => D.CARDS[id].group == opp && string.IsNullOrEmpty(D.CARDS[id].@base)), string.Join(",", p));
            int n0 = LobbyData.Count(x.Deck);
            Assert.IsFalse(x.Choose("없는카드"));
            Assert.IsFalse(x.Choose(p[0]), "완주 전에는 완주 보상 없음");
            Assert.AreEqual(n0 + 1, LobbyData.Count(x.Deck), "원정 덱 +1 " + p[0] + " " + me["expedition"]["deck"]); CollectionAssert.AreEqual(new[] { p[0] }, x.Got); Assert.IsNull(x.Pending);
            // 용 판: 용의 깃발 · 판 규칙(양쪽)
            me["expedition"]["stage"] = 2;
            var (o2, n2, r2) = new ExpData(D, me).Fight(5);
            var dr = (JObject)ShopMeta.Shared.exp["dragons"][(string)x.Route[2]["d"]];
            Assert.AreEqual((string)dr["group"], o2); Assert.IsNotNull(r2); Assert.AreEqual((string)dr["ruleName"], r2.name);
            StringAssert.Contains((string)dr["name"], n2);
            var rj = ExpData.RulesJson(r2, n2);
            foreach (var kv in (JObject)dr["rule"]) Assert.AreEqual(kv.Value.ToString(), rj[kv.Key].ToString(), kv.Key);
            Assert.AreEqual(n2, (string)rj["who"]);
            // 빈 자리: 내 깃발이 아닌 무작위 · 마법 금지
            me["expedition"]["stage"] = 5;
            var (o3, n3, r3) = new ExpData(D, me).Fight(9);
            Assert.AreNotEqual(F, o3); Assert.AreEqual(true, r3.noSpell); Assert.AreEqual("오블리온의 그림자", n3);
            // 마지막 관문을 이김 → 완주 · 고르면 완주 보상 한 번
            var x5 = new ExpData(D, me); x5.OnEnd(true, new System.Random(2));
            Assert.IsTrue(x5.Over && x5.Won); Assert.IsTrue(x5.Choose(x5.Pending[0]), "완주 보상");
            Assert.IsFalse(x5.InProgress, "끝난 원정은 대기실에 안 보임");
            // 지면 끝
            var me2 = Me(ExpData.Make(D, F, Starter(F), 4)); var y = new ExpData(D, me2);
            y.OnEnd(false, new System.Random(1));
            Assert.IsTrue(y.Over); Assert.IsFalse(y.Won); Assert.IsNull(y.Pending); Assert.AreEqual(0, y.Stage);
            y.Abandon(); Assert.IsFalse(new ExpData(D, me2).Has);
            // 판 설정: 원정 덱 · 상대 기본 덱 · 규칙
            var rd = new ResumeData { seed = 1, g0 = F, g1 = o2, level = "normal", c0 = ResumeStore.List(x.Deck), exp = true, rules = r2, n1 = n2 };
            var cfg = ResumeStore.Cfg(D, rd);
            Assert.AreEqual(r2.name, cfg.rules.name); Assert.AreEqual(D.STARTER_DECKS[o2].Count, cfg.p1.cards.Count, "상대 기본 덱");
            var back = ResumeStore.FromJson(ResumeStore.ToJson(rd), 0);
            if (back != null) { Assert.IsTrue(back.exp); Assert.AreEqual(r2.name, back.rules.name); }
        }

        [Test]
        public void Expedition_Screen_And_Lobby_Gate()
        {
            var root = Root();
            var me = Me(ExpData.Make(D, F, Starter(F), 3));
            var ls = new LobbyScreen(root, D); string act = null; ls.Act = a => act = a;
            ls.Show(new Vector2(1600, 720), me);
            var gate = (RectTransform)root.Find("Lobby/GoExp"); Assert.IsTrue(gate.gameObject.activeSelf, "하던 원정 → 원정 계속");
            ls.Tap(new Vector2(gate.anchoredPosition.x + gate.sizeDelta.x / 2, -gate.anchoredPosition.y + gate.sizeDelta.y / 2)); Assert.AreEqual("exp", act);
            ls.Show(new Vector2(1600, 720), Me()); Assert.IsFalse(gate.gameObject.activeSelf, "원정이 없으면 단추 없음(새 원정은 열리지 않음)");
            ls.Hide();

            var s = new ExpeditionScreen(root, D); var acts = new List<string>(); s.Act = a => acts.Add(a);
            Action yes = null; s.Confirm = (h, t, y, a) => yes = a;
            s.Show(new Vector2(1600, 720), me);
            StringAssert.Contains(D.T.GROUPS[F].name + "</noparse>의 원정", s.PageText);
            StringAssert.Contains("1 / 6", s.PageText);
            Assert.IsTrue(s.Has("fight") && s.Has("abandon") && s.Has("deck"));
            s.Press("deck"); Assert.IsTrue(s.DeckOpen); StringAssert.Contains("원정 덱 " + D.RULES.deckSize + "장", s.PageText);
            s.Press("close"); Assert.IsFalse(s.DeckOpen);
            s.Press("fight"); Assert.AreEqual("fight", acts.Last());
            // 이김 → 보상 고르기
            new ExpData(D, me).OnEnd(true, new System.Random(3)); s.Draw();
            var pick = new ExpData(D, me).Pending[1];
            Assert.IsFalse(s.Has("fight")); Assert.IsTrue(s.Has("pick:" + pick));
            s.Press("pick:" + pick); Assert.AreEqual("changed", acts.Last());
            CollectionAssert.Contains(new ExpData(D, me).Got, pick); Assert.IsTrue(s.Has("fight"));
            StringAssert.Contains("2 / 6", s.PageText);
            // 포기 → 확인 → 지움 · 대기실
            s.Press("abandon"); Assert.IsNotNull(yes); yes();
            Assert.IsFalse(new ExpData(D, me).Has); Assert.AreEqual("lobby", acts.Last());
            s.Draw(); Assert.IsTrue(s.Has("lobby")); StringAssert.Contains("하던 원정이 없습니다", s.PageText);
        }

        [Test]
        public void Settings_Chips_Save()
        {
            var root = Root();
            var s = new SettingsPanel(root, D);
            s.Show(new Vector2(1600, 720), null);
            Assert.IsFalse(s.Has("account"), "로그인 없으면 계정 관리 없음");
            Assert.IsFalse(s.Has("bots:0"), "관리자 칸 없음");
            Assert.IsTrue(s.Press("set:연출 속도:2")); Assert.AreEqual(2f, Pace.Speed); Assert.AreEqual(2f, SettingsPanel.SavedSpeed);
            Assert.IsTrue(s.Press("set:연출:off")); Assert.AreEqual(FxLevel.Off, FxTier.Current);
            s.Press("set:연출:rich"); Assert.AreEqual(FxLevel.Rich, FxTier.Current);
            s.Press("close"); Assert.IsFalse(s.Open);
        }

        // 로컬 서버: 계정 관리 — 지금 암호로 암호 바꾸기 → 옛 암호 막힘 · 새 암호 들어감 → 다른 기기 나가기 → 탈퇴(확인) → 로그인 안 됨. 관리자는 서버 봇 칸
        [UnityTest, Timeout(120000)]
        public IEnumerator LocalServer_Account_Password_Delete_And_Admin_Bots()
        {
            using (var srv = new NetTests.LocalServer())
            {
                var net = new Net(new HttpTransport(), srv.Url);
                Assert.IsTrue(Sync(() => net.Hello()));
                var r = Sync(() => net.Register("계정시험", "longpassword1", new[] { F }, null, NetTests.Agree));
                Assert.IsTrue(r.ok, r.msg);
                var root = Root();
                var s = new SettingsPanel(root, D); string toast = null; s.Toast = t => toast = t;
                Action yes = null; s.Confirm = (h, t, y, a) => yes = a; bool deleted = false; s.Deleted = () => deleted = true;
                s.Show(new Vector2(1600, 720), net);
                Assert.IsTrue(s.AccountOk); Assert.IsTrue(s.Has("account")); Assert.IsFalse(s.Has("bots:0"));
                s.Press("account");
                yield return Until(() => s.Mode == "account", "계정 정보");
                StringAssert.Contains("계정시험", s.Text); StringAssert.Contains("정해져 있음", s.Text);
                // 본인 확인 없이 바꾸기 → 서버가 거절
                s.Fill("pw", "newpassword22"); var t1 = s.Do("pw"); yield return Until(() => t1.IsCompleted, "암호 1");
                Assert.IsFalse(string.IsNullOrEmpty(s.Message)); Assert.IsFalse(s.Message.Contains("바꿨습니다"), s.Message);
                s.Fill("cur", "longpassword1"); s.Fill("pw", "newpassword22"); var t2 = s.Do("pw"); yield return Until(() => t2.IsCompleted, "암호 2");
                StringAssert.Contains("암호를 바꿨습니다", s.Message);
                Assert.IsFalse(Sync(() => new Net(new HttpTransport(), srv.Url).Login("계정시험", "longpassword1")).ok, "옛 암호 막힘");
                var other = new Net(new HttpTransport(), srv.Url);
                Assert.IsTrue(Sync(() => other.Login("계정시험", "newpassword22")).ok, "새 암호");
                var t3 = s.Do("out"); yield return Until(() => t3.IsCompleted, "다른 기기 나가기");
                StringAssert.Contains("모두 끊었습니다", s.Message);
                Assert.IsFalse(Sync(() => other.Resume(other.Token)).ok, "다른 기기의 로그인은 끊김");
                // 탈퇴: 본인 확인이 비면 막음 → 넣고 확인 → 지움
                s.Fill("cur", ""); var t4 = s.Do("del"); yield return Until(() => t4.IsCompleted, "탈퇴 1");
                StringAssert.Contains("본인 확인", s.Message); Assert.IsNull(yes);
                s.Fill("cur", "newpassword22"); var t5 = s.Do("del"); yield return Until(() => t5.IsCompleted, "탈퇴 2");
                Assert.IsNotNull(yes, "확인 창"); yes();
                yield return Until(() => deleted, "탈퇴 끝");
                Assert.IsNull(net.Token); StringAssert.Contains("지웠습니다", toast);
                Assert.IsFalse(Sync(() => new Net(new HttpTransport(), srv.Url).Login("계정시험", "newpassword22")).ok, "지운 모험가");
                // 관리자: 서버 봇 칸 · 계정 관리 없음
                Assert.IsTrue(Sync(() => new Net(new HttpTransport(), srv.Url).Register("관리시험", "longpassword1", new[] { F }, null, NetTests.Agree)).ok);
                srv.Restart(db => db["users"]["관리시험"]["admin"] = true);
                var adm = new Net(new HttpTransport(), srv.Url); Assert.IsTrue(Sync(() => adm.Hello()));
                Assert.IsTrue(Sync(() => adm.Login("관리시험", "longpassword1")).ok);
                s.Show(new Vector2(1600, 720), adm);
                Assert.IsFalse(s.Has("account"));
                yield return Until(() => s.Has("bots:1"), "서버 봇 상태");
                StringAssert.Contains("꺼짐", s.Text);
                s.Press("bots:1");
                yield return Until(() => s.Text.Contains("켜짐 1명"), "봇 하나");
                s.Press("bots:0");
                yield return Until(() => s.Text.Contains("꺼짐") && !s.Text.Contains("켜짐 1명"), "봇 끔");
                s.Press("set:턴 시간 제한:off"); Assert.IsTrue(SettingsPanel.TurnLimitOff);
            }
        }

        // 로컬 서버: 원정 판 시작(matchStart mode exp) · 판 끝 보고의 규칙 검사(서버 rewardExpRule — 용 · 빈 자리 규칙만)
        [Test, Timeout(120000)]
        public void LocalServer_Expedition_MatchStart_And_Rules()
        {
            using (var srv = new NetTests.LocalServer())
            {
                var net = new Net(new HttpTransport(), srv.Url);
                Assert.IsTrue(Sync(() => net.Register("원정시험", "longpassword1", new[] { F }, null, NetTests.Agree)).ok);
                var (mid, seed, msg) = Sync(() => MatchRewards.Start(net, F, "exp", 0));
                Assert.IsNotNull(mid, msg); Assert.IsTrue(seed.HasValue, "원정 판은 검산(시드)");
                var exp = ExpData.Make(D, F, Starter(F), 3); exp["stage"] = 2;
                var me = Me(exp); var (opp, name, rules) = new ExpData(D, me).Fight(seed.Value);
                JObject Rep(JObject rj) => new JObject
                {
                    ["won"] = false, ["turns"] = 3, ["broken"] = new JArray(), ["log"] = new JArray(),
                    ["p0"] = new JObject { ["cards"] = DeckEdit.Json(Starter(F)) }, ["p1"] = new JObject { ["group"] = opp, ["cards"] = DeckEdit.Json(Starter(opp)) }, ["rules"] = rj,
                };
                var bad = new JObject { ["defAll"] = 9, ["name"] = "가짜" };
                var rb = Sync(() => net.Run("matchEnd", mid, Rep(bad))) as JObject;
                Assert.IsNotNull(rb); StringAssert.Contains("규칙", (string)rb["skip"], "엉뚱한 규칙은 보상 없음");
                var (mid2, _, m2) = Sync(() => MatchRewards.Start(net, F, "exp", 0)); Assert.IsNotNull(mid2, m2);
                var rg = Sync(() => net.Run("matchEnd", mid2, Rep(ExpData.RulesJson(rules, name)))) as JObject;
                Assert.IsNotNull(rg); Assert.AreEqual(true, rg.Value<bool?>("pending"), (string)rg["skip"] ?? (string)rg["msg"]);
            }
        }

        // 관리자 보관소(서버 없이): 단체 탭 — 머리 · 네 묶음 · 카드 크게 · 덱 조정실 / 모험가 관리 · 공지 빈 모습
        [Test]
        public void Vault_Group_Tabs_Zoom()
        {
            var root = Root();
            var net = new Net(new HttpTransport(), "http://localhost:1");
            net.Apply(new JObject { ["me"] = new JObject { ["id"] = "관리", ["admin"] = true, ["owned"] = new JObject() }, ["rev"] = 1 }, true);
            var v = new VaultScreen(root, D); var acts = new List<string>(); v.Act = a => acts.Add(a);
            v.Show(new Vector2(1600, 720), net);
            var g0 = D.Manifest.groups[0];
            Assert.AreEqual(g0, v.Tab); StringAssert.Contains(D.T.GROUPS[g0].name, v.PageText);
            StringAssert.Contains("기본 덱", v.PageText); StringAssert.Contains("유닛", v.PageText); StringAssert.Contains("아이템", v.PageText);
            foreach (var g in D.Manifest.groups) Assert.IsTrue(v.Has("tab:" + g), g);
            Assert.IsTrue(v.Has("tab:users") && v.Has("tab:notice"));
            var key = v.HotKeys.First(k => k.StartsWith("card:기본 덱:")); var first = key.Substring("card:기본 덱:".Length);
            Assert.IsTrue(v.HotKeys.Any(k => k.StartsWith("card:유닛:")) && v.HotKeys.Any(k => k.StartsWith("card:아이템:")));
            Assert.IsTrue(v.Press(key)); Assert.AreEqual(first, v.ZoomId);
            v.Press("close"); Assert.IsNull(v.ZoomId);
            v.Press("edit"); Assert.AreEqual("editor:" + g0, acts.Last());
            v.Press("tab:" + D.Manifest.groups[4]); Assert.AreEqual(D.Manifest.groups[4], v.Tab);
            v.Press("tab:users"); StringAssert.Contains("아직 등록된 모험가가 없습니다", v.PageText);
            v.Press("tab:notice"); StringAssert.Contains("서버에 연결되어 있지 않습니다", v.PageText);
        }

        // 로컬 서버: 관리자 보관소 — 모험가 관리(단체 지급 · 회수 · 모든 카드) · 공지(더하기 · 저장 · 차례) · 관리자 상점(모두 내리기 · 상점 설정 창 · 재고 채우기)
        [UnityTest, Timeout(180000)]
        public IEnumerator LocalServer_Vault_Users_Notices_ShopAdmin()
        {
            using (var srv = new NetTests.LocalServer())
            {
                string other = D.Manifest.groups.First(g => g != F);
                Assert.IsTrue(Sync(() => new Net(new HttpTransport(), srv.Url).Register("모험가하나", "longpassword1", new[] { F }, null, NetTests.Agree)).ok);
                Assert.IsTrue(Sync(() => new Net(new HttpTransport(), srv.Url).Register("보관관리", "longpassword1", new[] { F }, null, NetTests.Agree)).ok);
                srv.Restart(db => db["users"]["보관관리"]["admin"] = true);
                var net = new Net(new HttpTransport(), srv.Url); Assert.IsTrue(Sync(() => net.Hello()));
                Assert.IsTrue(Sync(() => net.Login("보관관리", "longpassword1")).ok);
                var root = Root();
                var v = new VaultScreen(root, D); string toast = null; v.Toast = t => toast = t;
                v.Show(new Vector2(1600, 720), net, "users");
                Assert.AreEqual(1, v.Users.Count, "관리자는 목록에 없음"); StringAssert.Contains("모험가하나", v.PageText);
                Assert.IsFalse(v.Has("tog:모험가하나:" + F), "시작 단체는 못 바꿈");
                Assert.IsTrue(v.Press("tog:모험가하나:" + other));
                yield return Until(() => toast != null, "지급");
                StringAssert.Contains("지급", toast);
                Func<JObject> U = () => v.Users.First(x => (string)x["id"] == "모험가하나");
                Assert.AreEqual(true, (U()["owned"] as JObject).Value<bool?>(other), "서버가 지급");
                toast = null; v.Press("tog:모험가하나:" + other);
                yield return Until(() => toast != null, "회수");
                Assert.AreNotEqual(true, (U()["owned"] as JObject).Value<bool?>(other), "서버가 회수");
                int before = (U()["collection"] as JObject).Properties().Sum(p => (int)p.Value);
                toast = null; v.Press("all:모험가하나");
                yield return Until(() => toast != null, "모든 카드");
                Assert.Greater((U()["collection"] as JObject).Properties().Sum(p => (int)p.Value), before, "모든 카드 지급");
                // 공지
                v.Press("tab:notice");
                yield return Until(() => v.NoticeState.Contains("없습니다"), "공지 불러오기");
                v.Press("add"); v.FillNotice(0, "첫 공지"); v.Press("add"); v.FillNotice(1, "둘째 공지\n두 줄");
                Assert.AreEqual(2, v.Rows.Count); StringAssert.Contains("저장하지 않은", v.NoticeState);
                v.Press("up:1"); Assert.AreEqual("둘째 공지\n두 줄", v.Rows[0]);
                var ts = v.SaveNotices(); yield return Until(() => ts.IsCompleted, "공지 저장");
                StringAssert.Contains("저장했습니다 · 공지 2개", v.NoticeState);
                var chat = new LobbyChat(net); var tp = chat.PollOnce(); yield return Until(() => tp.IsCompleted, "공지 받기");
                CollectionAssert.AreEqual(new[] { "둘째 공지\n두 줄", "첫 공지" }, chat.Notices.Select(n => n.text).ToArray());
                v.Press("del:0"); var ts2 = v.SaveNotices(); yield return Until(() => ts2.IsCompleted, "공지 빼기");
                Assert.AreEqual(1, v.Rows.Count);
                v.Hide();
                // 관리자 상점
                var shop = new ShopScreen(root, D); string stoast = null; shop.Toast = t => stoast = t;
                Action yes = null; shop.Confirm = (h, t, y, a) => yes = a;
                shop.Show(new Vector2(1600, 720), net.Me, net.Stock, net.Shop, net, F);
                Assert.IsTrue(shop.AdminKeys.Contains("adm:off") && shop.AdminKeys.Contains("bulk:close"), "관리자 줄");
                var ids = shop.Ids.Where(id => string.IsNullOrEmpty(D.CARDS[id].@base)).ToList(); Assert.Greater(ids.Count, 0);
                shop.AdminPress("bulk:close"); Assert.IsNotNull(yes); yes();
                yield return Until(() => stoast != null, "모두 내리기");
                Assert.AreEqual("off", shop.S.State(ids[0], ShopData.NowMs), "서버가 내림");
                shop.AdminPress("adm:off"); Assert.AreEqual(ids.Count, shop.Ids.Count(id => string.IsNullOrEmpty(D.CARDS[id].@base)), "내림 거르기");
                // 일반 모험가는 내린 카드를 못 봄
                var nu = new Net(new HttpTransport(), srv.Url); Assert.IsTrue(Sync(() => nu.Login("모험가하나", "longpassword1")).ok);
                var sd = new ShopData(D, ShopMeta.Shared) { Me = nu.Me, Stock = nu.Stock, Cfg = nu.Shop };
                Assert.IsFalse(sd.Cards(F, "all", 0, "", ShopData.NowMs).Any(c => c.id == ids[0]), "내린 카드는 안 보임");
                // 상점 설정 창: 내놓기 · 값 · 지금 재고
                shop.Adm = "all"; shop.Draw();
                shop.ShowZoom(ids[0]); Assert.Contains("admin", shop.ZoomActs);
                shop.Tap(Vector2.zero); // 바깥(닫힘)
                shop.ShowZoom(ids[0]);
                var p = shop.AdminPanel; stoast = null;
                shop.ZoomPress("admin");
                Assert.IsTrue(p.Open);
                p.Press("on"); p.Fill("price", "0");
                Assert.IsNotNull(p.Read(out _, out _), "값 0은 거절");
                p.Fill("price", "777"); p.Fill("now", "3"); p.Fill("until", "2020-01-01 00:00"); p.Fill("from", "2020-02-01 00:00");
                StringAssert.Contains("뒤여야", p.Read(out _, out _));
                p.Fill("from", ""); p.Fill("until", "");
                var sv = p.Save(); yield return Until(() => sv.IsCompleted, "설정 저장");
                Assert.IsFalse(p.Open); StringAssert.Contains("상점 설정을 저장했습니다", stoast);
                Assert.AreEqual(777, shop.S.Price(ids[0])); Assert.AreEqual(3, shop.S.StockLeft(ids[0])); Assert.AreEqual("on", shop.S.State(ids[0], ShopData.NowMs));
                Assert.Contains("restock", shop.ZoomActs, "재고가 최대보다 적으면 채우기");
                stoast = null;
                shop.ZoomPress("restock");
                yield return Until(() => stoast != null, "재고 채우기");
                Assert.AreEqual(shop.S.StockMax(ids[0]), shop.S.StockLeft(ids[0]));
            }
        }

        // 전장의 작은 게임(서버 없이): 문양 맞추기 — 서버 답에 맞춰 릴이 멈춤 · 라운드마다 한 번 / 결정 키우기 — 라운드를 거르면 처음부터
        [Test]
        public void Arcade_Slot_Targets_And_Seed_Streak()
        {
            var root = Root();
            var box = new ArcadeBox(root, D);
            int round = 1; var calls = new List<string>(); string said = null;
            var g = D.Manifest.groups[0]; var fac = D.T.FACTIONS.Select(kv => kv.Key).ToList();
            JToken answer = null;
            box.Round = () => round; box.Over = () => false; box.Say = t => said = t;
            box.Call = (k, r) => { calls.Add(k + ":" + r); return Task.FromResult(answer); };
            PlayerPrefs.DeleteKey(ArcadeBox.PrefOpen);
            box.Show(new Rect(800, 353, 132, 170));
            Assert.IsTrue(box.Folded, "기본은 접힘(웹 arcOpen false)"); Assert.IsFalse(box.Has("spin")); StringAssert.Contains("놀이 상자", box.Text);
            Assert.IsFalse(box.Contains(new Vector2(810, 360)), "접히면 단추 자리만"); Assert.IsTrue(box.Press("toggle"));
            Assert.IsFalse(box.Folded); Assert.AreEqual("1", PlayerPrefs.GetString(ArcadeBox.PrefOpen), "펼침이 남음");
            Assert.IsTrue(box.Open); Assert.IsTrue(box.CanSpin); Assert.IsTrue(box.Has("spin")); Assert.IsTrue(box.Has("water")); Assert.IsTrue(box.Contains(new Vector2(810, 360)));
            StringAssert.Contains("라운드 1", box.Text);
            float now = 10;
            void Run() { box.Tick(now); for (int i = 0; i < 100 && box.Spinning; i++) { now += .1f; box.Tick(now); } Assert.IsFalse(box.Spinning); }

            answer = new JObject { ["ok"] = true, ["kind"] = "group", ["id"] = g, ["gold"] = 50 };
            box.Tick(now); box.Press("spin"); Assert.IsTrue(box.Spinning); Run();
            CollectionAssert.AreEqual(new[] { g, g, g }, box.Shown, "단체 문양 셋"); StringAssert.Contains("+50", box.Text);
            Assert.IsFalse(box.CanSpin, "라운드마다 한 번");
            round = 2; box.Tick(now); Assert.IsTrue(box.CanSpin);
            answer = new JObject { ["ok"] = true, ["kind"] = "card", ["card"] = D.CARDS.First().Key, ["gold"] = 0 };
            box.Press("spin"); Run();
            CollectionAssert.AreEquivalent(fac, box.Shown, "카드 = 세 진영 문장");
            round = 3; box.Tick(now);
            answer = new JObject { ["ok"] = true, ["kind"] = "miss", ["gold"] = 0 };
            box.Press("spin"); Run();
            var sh = box.Shown; Assert.IsFalse(sh.Distinct().Count() == 1, "꽝은 셋이 같지 않음");
            Assert.IsFalse(sh.All(k => fac.Contains(k)) && sh.Distinct().Count() == 3, "꽝은 세 진영 문장도 아님");
            round = 4; box.Tick(now);
            answer = new JObject { ["ok"] = false, ["msg"] = "아직 그 라운드가 아닙니다." };
            box.Press("spin"); Run(); Assert.AreEqual("아직 그 라운드가 아닙니다.", said, "서버 거절 글");
            CollectionAssert.AreEqual(new[] { "slot:1", "slot:2", "slot:3", "slot:4" }, calls);

            calls.Clear(); round = 1; box.Show(new Rect(800, 353, 132, 170));
            answer = new JObject { ["ok"] = true, ["gold"] = 0, ["streak"] = 1 }; box.Press("water");
            Assert.AreEqual(1, box.Streak); Assert.IsFalse(box.CanWater, "라운드마다 한 번");
            round = 2; answer = new JObject { ["ok"] = true, ["gold"] = 0, ["streak"] = 2 }; box.Tick(now); box.Press("water"); Assert.AreEqual(2, box.Streak);
            round = 4; box.Tick(now); Assert.AreEqual(0, box.Streak, "라운드 3을 걸러 처음부터"); StringAssert.Contains("시들었다", box.Text);
            answer = new JObject { ["ok"] = true, ["gold"] = 300, ["streak"] = 0 }; box.Press("water"); StringAssert.Contains("여물었다", box.Text);
            CollectionAssert.AreEqual(new[] { "water:1", "water:2", "water:4" }, calls);
            box.Over = () => true; box.Tick(now); Assert.IsFalse(box.CanSpin); Assert.IsFalse(box.CanWater); StringAssert.Contains("경기 종료", box.Text);
            box.Press("toggle"); Assert.IsTrue(box.Folded); Assert.IsFalse(box.Has("water"));
            box.Hide(); Assert.IsFalse(box.Contains(new Vector2(810, 360)));
        }

        // 로컬 서버: matchArcade — 판 번호로만 · 라운드마다 한 번 · 아직 오지 않은 라운드 거절 · 물 이어짐(서버 rewards.js가 정본)
        [UnityTest, Timeout(120000)]
        public IEnumerator LocalServer_Arcade_Slot_Water()
        {
            using (var srv = new NetTests.LocalServer())
            {
                var net = new Net(new HttpTransport(), srv.Url);
                Assert.IsTrue(Sync(() => net.Register("상자시험", "longpassword1", new[] { F }, null, NetTests.Agree)).ok);
                var (mid, _, msg) = Sync(() => MatchRewards.Start(net, F, "ai", 0)); Assert.IsNotNull(mid, msg);
                var a = Sync(() => net.Run("matchArcade", mid, "slot", 1)) as JObject;
                Assert.AreEqual(true, a.Value<bool?>("ok"), (string)a["msg"]); StringAssert.IsMatch("miss|group|faction|card", (string)a["kind"]);
                var again = Sync(() => net.Run("matchArcade", mid, "slot", 1)) as JObject; Assert.AreEqual(false, again.Value<bool?>("ok"), "같은 라운드 두 번");
                var early = Sync(() => net.Run("matchArcade", mid, "slot", 30)) as JObject; Assert.AreEqual(false, early.Value<bool?>("ok"), "아직 오지 않은 라운드");
                var w = Sync(() => net.Run("matchArcade", mid, "water", 1)) as JObject; Assert.AreEqual(1, w.Value<int?>("streak"), (string)w["msg"]);
                var bad = Sync(() => net.Run("matchArcade", "없는판", "slot", 1)) as JObject; Assert.AreEqual(false, bad.Value<bool?>("ok"));
                // 상자에 물리면: 서버 답대로 멈춤
                var box = new ArcadeBox(Root(), D); box.Round = () => 1; box.Over = () => false;
                var (mid2, _, m2) = Sync(() => MatchRewards.Start(net, F, "ai", 0)); Assert.IsNotNull(mid2, m2);
                JObject got = null;
                box.Call = async (k, r) => { var t = await Task.Run(() => net.Run("matchArcade", mid2, k, r)); got = t as JObject; return t; };
                box.Show(new Rect(800, 353, 132, 170));
                var task = box.Spin(); yield return Until(() => task.IsCompleted, "문양 맞추기 서버 답");
                Assert.IsNotNull(got); Assert.AreEqual(true, got.Value<bool?>("ok"));
                float now = 0; for (int i = 0; i < 100 && box.Spinning; i++) { now += .1f; box.Tick(now); }
                var k0 = (string)got["kind"];
                if (k0 == "group" || k0 == "faction") CollectionAssert.AreEqual(new[] { (string)got["id"], (string)got["id"], (string)got["id"] }, box.Shown);
            }
        }
    }
}
