using System;
using System.Collections;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Etherion.Core.Ai;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Etherion.Client.Tests
{
    // 6단계 Task 13: 친구 초대 · 체험 덱(v3.48 — js/quests.js inviteApply · trialDeckOf · js/deckcode.js 체험 띠)
    //   덱 조정실 [덱 코드] 창의 초대 코드 → 등록할 때 초대 코드 → 대기실 체험 덱 띠 · 카드 보기 → 방(체험 덱 깃발) · 서버 판 시작(trial)
    public class TrialTests
    {
        static GameData D { get { return DataBundle.Shared; } }
        GameObject host;
        [TearDown] public void Down() { if (host != null) UnityEngine.Object.DestroyImmediate(host); }
        static T Sync<T>(Func<Task<T>> f) { return Task.Run(f).GetAwaiter().GetResult(); }
        static IEnumerator Until(Func<bool> c, string what, double sec = 20)
        {
            var sw = Stopwatch.StartNew();
            while (!c()) { if (sw.Elapsed.TotalSeconds > sec) Assert.Fail(what + ": 시간 초과"); MainThread.Drain(); yield return null; }
            for (int i = 0; i < 5; i++) { MainThread.Drain(); yield return null; }
        }
        RectTransform Root() { host = new GameObject("Host", typeof(RectTransform)); var r = (RectTransform)host.transform; r.sizeDelta = new Vector2(1600, 720); return r; }
        static string F { get { return D.Manifest.groups[1]; } }
        static string G2 { get { return D.Manifest.groups[5]; } }
        static long Now { get { return DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(); } }

        static JObject TrialMe(long until)
        {
            var cards = new JObject(); foreach (var kv in D.STARTER_DECKS[F]) cards[kv.Key] = kv.Value;
            return new JObject
            {
                ["id"] = "체험이", ["groups"] = new JArray(G2), ["owned"] = new JObject(), ["decks"] = new JObject(),
                ["trial"] = new JObject { ["from"] = "친구", ["group"] = F, ["name"] = "불꽃 덱", ["cards"] = cards, ["until"] = until },
            };
        }

        [Test]
        public void Trial_Data_Lobby_Band_And_Card_Window()
        {
            Assert.AreEqual(7, ShopMeta.Shared.trialDays, "js TRIAL.days");
            var me = TrialMe(Now + 3 * 86400000L + 5 * 3600000L + 60000);
            var T = LobbyData.Trial(D, me); Assert.IsNotNull(T);
            Assert.AreEqual(D.RULES.deckSize, LobbyData.Count(LobbyData.TrialCards(D, me)));
            Assert.AreEqual("3일 5시간 남음", LobbyData.TrialLeft(T));
            Assert.IsNull(LobbyData.Trial(D, TrialMe(Now - 1000)), "기한이 지나면 없음");
            var bad = TrialMe(Now + 86400000L); bad["trial"]["group"] = "ZZ"; Assert.IsNull(LobbyData.Trial(D, bad), "없는 깃발");

            var root = Root();
            var lobby = new LobbyScreen(root, D); string act = null; lobby.Act = a => act = a;
            lobby.Show(new Vector2(1600, 720), me);
            Assert.IsTrue(lobby.TrialShown);
            StringAssert.Contains("친구</noparse>님의 “<noparse>불꽃 덱", lobby.TrialText); StringAssert.Contains(D.T.GROUPS[F].name, lobby.TrialText); StringAssert.Contains("3일 5시간 남음", lobby.TrialText);
            foreach (var k in new[] { "view", "ai", "online" }) { act = null; lobby.Tap(lobby.TrialButton(k).center); Assert.AreEqual("trial:" + k, act, k); }
            lobby.Refresh(TrialMe(Now - 1)); Assert.IsFalse(lobby.TrialShown, "기한이 지나면 띠도 없음");

            var w = new TrialPanel(root, D);
            w.Show(new Vector2(1600, 720), me);
            Assert.IsTrue(w.Open); StringAssert.Contains("체험 덱 — <noparse>불꽃 덱", w.PageText); StringAssert.Contains("친구</noparse>님이 저장한", w.PageText);
            Assert.AreEqual(LobbyData.TrialCards(D, me).Count, w.CardCount, "카드 종류마다 한 장");
            Assert.IsTrue(w.Press("box")); Assert.IsTrue(w.Open, "창 안을 누르면 그대로");
            Assert.IsTrue(w.Press("close")); Assert.IsFalse(w.Open);
            w.Show(new Vector2(1600, 720), me); w.Tap(new Vector2(5, 5)); Assert.IsFalse(w.Open, "바깥을 누르면 닫힘");
            w.Show(new Vector2(1600, 720), TrialMe(Now - 1)); Assert.IsFalse(w.Open, "기한이 지난 체험 덱은 열지 않음");

            // 방 깃발: 내 덱이 없어도 체험 덱으로 고를 수 있음
            var net = new Net(new HttpTransport(), "http://localhost:1");
            net.Apply(new JObject { ["me"] = me, ["rev"] = 1 }, true);
            var rc = new RoomClient(D) { Net = net };
            Assert.IsTrue(rc.HasPick); Assert.IsTrue(rc.PickDefault(null)); Assert.AreEqual(F, rc.Flag); Assert.IsTrue(rc.Trial, "고를 덱이 체험 덱뿐이면 체험 덱");
            Assert.AreEqual(Grades.DeckScore(D, LobbyData.TrialCards(D, me)).total, rc.Score(F, true));
        }

        // 로컬 서버: 초대한 모험가가 덱을 저장 → 덱 조정실 초대 코드 → 새 모험가가 그 코드로 등록 → me.trial · 방 만들기(체험 덱) · 서버 판 시작(trial)
        [UnityTest, Timeout(180000)]
        public IEnumerator LocalServer_Invite_Register_Room_MatchStart()
        {
            Assert.IsNotNull(D);   // 자료는 주 스레드에서 먼저 읽어 둔다(Sync 안 람다는 다른 스레드)
            using (var srv = new NetTests.LocalServer())
            {
                var a = new Net(new HttpTransport(), srv.Url);
                Assert.IsTrue(Sync(() => a.Register("초대하는이", "longpassword1", new[] { F }, null, NetTests.Agree)).ok);
                var deck = new JObject(); foreach (var kv in D.STARTER_DECKS[F]) deck[kv.Key] = kv.Value;
                var sv = Sync(() => a.Run("saveDeck", F, deck, "친구 불꽃")) as JObject;
                Assert.IsTrue(sv != null && sv.Value<bool?>("ok") != false, sv?.ToString());
                yield return Until(() => LobbyData.Playable(D, a.Me, F), "덱 저장 반영");

                var root = Root();
                var ed = new DeckEditor(root, D); ed.Show(new Vector2(1600, 720), a.Me, F, a);
                Assert.AreEqual("INV:초대하는이:" + F, ed.InviteCode);
                ed.ShowCode();
                Assert.IsTrue(ed.CodeOpen, "덱 코드 창"); Assert.IsTrue(ed.InviteShown, "덱 코드 창의 초대 코드 · 복사 단추: ");
                string toast = null; ed.Toast = x => toast = x; ed.CopyInvite();
                Assert.AreEqual(ed.InviteCode, GUIUtility.systemCopyBuffer); StringAssert.Contains("초대 코드", toast);
                var ed2 = new DeckEditor(root, D); ed2.Show(new Vector2(1600, 720), a.Me, F, null);
                Assert.IsNull(ed2.InviteCode, "서버에 붙지 않으면 초대 코드 없음");
                var gm = (JObject)a.Me.DeepClone(); gm["guest"] = true; ed2.Show(new Vector2(1600, 720), gm, F, a);
                Assert.IsNull(ed2.InviteCode, "손님은 초대 코드 없음");

                var b = new Net(new HttpTransport(), srv.Url);
                var reg = Sync(() => b.Register("초대받은이", "longpassword1", new[] { G2 }, ed.InviteCode, NetTests.Agree));
                Assert.IsTrue(reg.ok, reg.msg);
                var ir = reg.j["invite"] as JObject; Assert.IsNotNull(ir); Assert.AreEqual(true, ir.Value<bool?>("ok"), (string)ir["msg"]);
                Assert.AreEqual(7, (int)ir["days"]);
                var T = LobbyData.Trial(D, b.Me); Assert.IsNotNull(T, "me.trial");
                Assert.AreEqual("초대하는이", (string)T["from"]); Assert.AreEqual("친구 불꽃", (string)T["name"]); Assert.AreEqual(F, (string)T["group"]);
                Assert.AreEqual(D.RULES.deckSize, LobbyData.Count(LobbyData.TrialCards(D, b.Me)));

                var bad = Sync(() => new Net(new HttpTransport(), srv.Url).Register("잘못초대", "longpassword1", new[] { G2 }, "INV:없는이:" + F, NetTests.Agree));
                Assert.IsTrue(bad.ok); Assert.AreEqual(false, bad.j["invite"].Value<bool?>("ok"), "없는 모험가의 초대는 실패 · 등록은 됨");

                var rc = new RoomClient(D) { Net = b };
                Assert.IsTrue(rc.PickDefault(F, true)); Assert.IsTrue(rc.Trial);
                var err = Sync(() => rc.Create("체험 방", null, true)); Assert.IsNull(err, err);
                yield return Until(() => rc.MeM != null, "방에 들어감");
                Assert.AreEqual(F, (string)rc.MeM["flag"]); Assert.AreEqual(true, rc.MeM.Value<bool?>("trial"), "방에서 체험 덱");
                Sync(async () => { await rc.Leave(); return 0; }); rc.Stop();

                var (mid, seed, msg) = Sync(() => MatchRewards.Start(b, F, "ai", 0, true));
                Assert.IsNotNull(mid, msg);
            }
        }
    }
}
