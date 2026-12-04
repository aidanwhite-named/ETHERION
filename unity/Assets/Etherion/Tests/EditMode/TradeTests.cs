using System;
using System.Collections;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Etherion.Core.Ai;
using Etherion.Core.Data;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Etherion.Client.Tests
{
    // 6단계 Task 7: 교역소 — 거래 꾸러미(TA) · 거래 못 하는 까닭 · 맡길 수 있나 · 화면(게시판 · 거래 창 · 꾸리기 · 탭 · 소식) · 실시간 거래 말 주고받기 ·
    //   로컬 서버에서 올리기 → 참여 → 성사(화면 그대로) · 두 기기 실시간 거래(서버 중계 + liveSettle)
    public class TradeTests
    {
        static GameData D { get { return DataBundle.Shared; } }
        GameObject host;
        [TearDown] public void Down() { if (host != null) UnityEngine.Object.DestroyImmediate(host); }
        static T Sync<T>(Func<Task<T>> f) { return Task.Run(f).GetAwaiter().GetResult(); }
        static void Sync(Func<Task> f) { Task.Run(f).GetAwaiter().GetResult(); }

        static string F { get { return D.Manifest.groups[1]; } }
        // 덱 밖 카드(두 장)
        static string Extra { get { return CardFns.CardsOfGroup(D, F).First(c => !c.retired && string.IsNullOrEmpty(c.@base) && !D.STARTER_DECKS[F].ContainsKey(c.id)).id; } }
        static string InDeck { get { return D.STARTER_DECKS[F].First().Key; } }
        static JObject Me(bool veteran = true, bool admin = false, bool guest = false, int gold = 5000)
        {
            var col = new JObject(); var deck = new JObject();
            foreach (var kv in D.STARTER_DECKS[F]) { col[kv.Key] = kv.Value; deck[kv.Key] = kv.Value; }
            col[Extra] = 2;
            long now = ShopData.NowMs;
            return new JObject
            {
                ["id"] = "가람", ["admin"] = admin, ["guest"] = guest, ["group"] = F, ["gold"] = gold,
                ["created"] = veteran ? now - 3L * 86400000 : now - 3600000, ["stats"] = new JObject { ["w"] = veteran ? 2 : 0, ["l"] = veteran ? 1 : 0 },
                ["owned"] = new JObject { [F] = true }, ["collection"] = col,
                ["decks"] = new JObject { [F] = new JObject { ["name"] = "내 덱", ["cards"] = deck } },
            };
        }
        static JObject Pack(string id, int k, int shards) { var a = TA.Blank(); if (id != null) TA.Add(a, id, k); a["shards"] = shards; return a; }

        [Test]
        public void TA_Clean_Key_Covers_Text()
        {
            var x = Extra; var y = InDeck;
            var a = TA.Clean(D, new JObject { ["cards"] = new JObject { [x] = 9, ["없는카드"] = 1, [y] = 0 }, ["shards"] = -5 });
            Assert.AreEqual(ShopMeta.Shared.trade.maxCards, TA.Of(a, x), "장수는 maxCards까지"); Assert.AreEqual(1, TA.Ids(a).Count, "모르는 카드 · 0장 빠짐"); Assert.AreEqual(0, TA.Shards(a));
            Assert.AreEqual(ShopMeta.Shared.trade.maxShards, TA.Shards(TA.Clean(D, new JObject { ["shards"] = 99999999 })));
            var p = Pack(x, 2, 30); TA.Add(p, y, 1);
            var ids = new[] { x, y }.OrderBy(s => s, StringComparer.Ordinal).ToArray();
            Assert.AreEqual(ids[0] + ":" + TA.Of(p, ids[0]) + "," + ids[1] + ":" + TA.Of(p, ids[1]) + "|30", TA.Key(p), "열쇠 = 이름순 카드:장수 | 조각(js TA.key)");
            Assert.IsTrue(TA.Covers(p, Pack(x, 1, 30))); Assert.IsFalse(TA.Covers(p, Pack(x, 3, 0))); Assert.IsFalse(TA.Covers(p, Pack(null, 0, 31)));
            StringAssert.Contains("“" + D.CARDS[x].name + "” ×2", TA.Text(D, p)); StringAssert.Contains("30", TA.Text(D, p));
            Assert.AreEqual("없음", TA.Text(D, TA.Blank())); Assert.IsTrue(TA.Empty(TA.Blank()));
            TA.Add(p, x, -2); Assert.AreEqual(0, TA.Of(p, x)); Assert.IsFalse(TA.Ids(p).Contains(x));
            Assert.AreEqual("마감", TradeData.Left(0)); Assert.AreEqual("1일 2시간", TradeData.Left((26 * 3600 + 5) * 1000.0)); Assert.AreEqual("5:07", TradeData.Left(307000));
            Assert.AreEqual("방금", TradeData.Ago(ShopData.NowMs, ShopData.NowMs)); Assert.AreEqual("2시간 전", TradeData.Ago(ShopData.NowMs - 2 * 3600e3 - 10, ShopData.NowMs));
        }

        [Test]
        public void Block_And_Escrow()
        {
            long now = ShopData.NowMs;
            StringAssert.Contains("관리자", new TradeData(D, Me(admin: true)).Block(now));
            StringAssert.Contains("필멸자", new TradeData(D, Me(guest: true)).Block(now));
            StringAssert.Contains("새 모험가", new TradeData(D, Me(veteran: false)).Block(now));
            var td = new TradeData(D, Me(gold: 50));
            Assert.IsNull(td.Block(now));
            Assert.AreEqual(2, td.Tradeable(Extra)); Assert.AreEqual(0, td.Tradeable(InDeck), "덱에 든 장수는 못 검");
            Assert.IsNull(td.EscrowCheck(Pack(Extra, 2, 50), now));
            StringAssert.Contains("덱에", td.EscrowCheck(Pack(InDeck, 1, 0), now));
            StringAssert.Contains("거래 가능 2장", td.EscrowCheck(Pack(Extra, 3, 0), now));
            StringAssert.Contains("부족", td.EscrowCheck(Pack(null, 0, 51), now));
            Assert.AreEqual(2, td.Room("give", Pack(null, 0, 0), Extra)); Assert.AreEqual(CardFns.MaxCopiesOf(D, D.CARDS[InDeck]) - 1, td.Room("want", Pack(InDeck, 1, 0), InDeck));
        }

        static JObject Listing(string id, string owner, string kind, string give, int wantShards, long now)
        {
            return new JObject
            {
                ["id"] = id, ["owner"] = owner, ["kind"] = kind, ["created"] = now - 60000, ["ends"] = now + 3600000, ["minutes"] = 60, ["note"] = "구해요",
                ["give"] = Pack(give, 1, 0), ["want"] = Pack(null, 0, wantShards), ["openWant"] = false, ["offers"] = new JArray(), ["state"] = "open", ["closed"] = null, ["result"] = null,
                ["left"] = 3600000, ["mine"] = false, ["open"] = 0, ["myOffer"] = null, ["joined"] = false, ["best"] = null, ["minBid"] = kind == "auction" ? wantShards : (JToken)null, ["top"] = Grades.GradeOf(D, D.CARDS[give]),
            };
        }
        TradeScreen NewScreen(JObject me, Net net = null)
        {
            host = new GameObject("Host", typeof(RectTransform));
            var root = (RectTransform)host.transform; root.sizeDelta = new Vector2(1600, 720);
            var t = new TradeScreen(root, D);
            t.Show(new Vector2(1600, 720), me, net);
            return t;
        }

        [Test]
        public void Screen_Board_Detail_Compose_Tabs()
        {
            var me = Me(); var t = NewScreen(me); string toast = null; t.Toast = x => toast = x;
            long now = ShopData.NowMs; var give = CardFns.CardsOfGroup(D, D.Manifest.groups[0]).First(c => !c.retired && string.IsNullOrEmpty(c.@base)).id;
            t.SetData(new JArray(Listing("T1", "다른이", "offer", give, 100, now), Listing("T2", "경매꾼", "auction", give, 40, now)), new JArray(), new JArray(), Pack(null, 0, 0),
                new JArray(new JObject { ["kind"] = "join", ["text"] = "교환 제안 #T9에 누가 참여했습니다.", ["at"] = now - 5000, ["read"] = false, ["lid"] = "T9" }), now);
            Assert.IsTrue(t.Has("tile:T1") && t.Has("tile:T2")); Assert.IsTrue(t.Has("new"), "거래할 수 있는 계정은 [거래 올리기]");
            StringAssert.Contains("구해요", t.PageText); StringAssert.Contains("경매", t.PageText);
            Assert.AreEqual(1, t.Unread); StringAssert.Contains("1", t.SideText);
            // 거르기
            t.Press("fk:auction"); Assert.AreEqual(1, t.BoardList().Count); t.Press("fk:");
            t.SetText("boardQ", "없는이름"); Assert.AreEqual(0, t.BoardList().Count); StringAssert.Contains("조건에 맞는 거래가 없습니다", t.PageText);
            t.SetText("boardQ", "다른"); Assert.AreEqual("T1", (string)t.BoardList().Single()["id"]); t.SetText("boardQ", "");
            // 거래 창 → 참여하기(원하는 조각이 미리 채워짐)
            Assert.IsTrue(t.Press("tile:T1")); Assert.AreEqual("detail", t.WinKind); StringAssert.Contains("다른이", t.WinText);
            Assert.IsTrue(t.Has("d:join")); Assert.IsFalse(t.Has("d:cancel"), "남의 거래는 못 내림");
            t.Press("d:join"); Assert.AreEqual("compose", t.WinKind); Assert.AreEqual("offer", t.C.mode); Assert.AreEqual(100, TA.Shards(t.C.give));
            var (msg, ok) = t.Sum(); Assert.IsTrue(ok); StringAssert.Contains("조건 충족", msg);
            t.SetText("shGive", "60"); Assert.AreEqual(60, TA.Shards(t.C.give)); StringAssert.Contains("다른 제안", t.Sum().msg);
            Assert.IsTrue(t.Has("pick:give:" + Extra)); Assert.IsFalse(t.Has("pick:give:" + InDeck), "덱에 든 카드는 못 고름");
            t.Press("pick:give:" + Extra); Assert.AreEqual(1, TA.Of(t.C.give, Extra));
            t.Press("c:close"); Assert.IsNull(t.WinKind);
            // 경매 창: 시작가 · 다음 입찰
            t.Press("tile:T2"); StringAssert.Contains("다음 입찰", t.WinText); t.Press("d:join"); Assert.AreEqual(40, TA.Shards(t.C.give)); t.Press("c:cancel");
            // 거래 올리기: 경매는 카드 1장 이상 + 시작가 minStart 이상
            t.Press("new"); Assert.AreEqual("new", t.C.mode); Assert.IsFalse(t.Sum().ok, "빈 꾸러미");
            t.Press("pick:give:" + Extra); t.Press("pick:give:" + Extra); Assert.AreEqual(2, TA.Of(t.C.give, Extra)); Assert.IsFalse(t.Has("pick:give:" + Extra), "거래 가능 장수까지만");
            Assert.IsTrue(t.Sum().ok);
            t.Press("c:kind:auction"); Assert.IsFalse(t.Sum().ok, "시작가 부족");
            t.SetText("shWant", "5"); Assert.IsFalse(t.Sum().ok); t.Press("c:add:want:100"); Assert.AreEqual(105, TA.Shards(t.C.want)); Assert.IsTrue(t.Sum().ok);
            t.Press("c:minus:give:" + Extra); Assert.AreEqual(1, TA.Of(t.C.give, Extra));
            t.Press("c:kind:offer"); t.Press("c:open"); Assert.IsTrue(t.C.open); Assert.IsTrue(TA.Empty(t.C.want)); StringAssert.Contains("조건 없이", t.Sum().msg);
            t.Press("c:min:10"); Assert.AreEqual(10, t.C.minutes); StringAssert.Contains("10분", t.Sum().msg);
            t.Tap(new Vector2(5, 715)); Assert.IsNull(t.WinKind, "창 밖을 누르면 닫힘");
            // 탭
            t.Press("tab:mine"); Assert.AreEqual("mine", t.Tab); StringAssert.Contains("올린 거래", t.PageText);
            t.Press("tab:live"); StringAssert.Contains("방 만들기", t.PageText); Assert.IsFalse(t.Has("live:host"), "서버 없으면 방을 못 엶");
            t.Press("tab:notices"); StringAssert.Contains("참여했습니다", t.PageText); Assert.IsTrue(t.Has("readAll"));
            t.ReadAll(); Assert.AreEqual(0, t.Unread); Assert.IsFalse(t.Has("readAll"));
            // 새 모험가는 [거래 올리기]가 꺼지고 까닭이 보임
            t.Refresh(Me(veteran: false)); Assert.IsFalse(t.Has("new")); StringAssert.Contains("새 모험가", t.SideText);
        }

        [Test]
        public void Live_Messages_Lock_Go()
        {
            var me = Me(); var L = new TradeLive(D) { MeData = () => me };
            int fired = 0; L.Changed = () => fired++;
            L.State = "open"; L.Role = "host"; L.Code = "ABCDE";
            L.Receive(new JObject { ["t"] = "hi", ["name"] = "친구", ["lv"] = 3, ["sig"] = TradeLive.Sig });
            Assert.IsTrue(L.Foe.here); Assert.AreEqual("친구", L.Foe.name); Assert.AreEqual("", L.Err);
            L.Receive(new JObject { ["t"] = "hi", ["name"] = "친구2", ["sig"] = "web-1" }); StringAssert.Contains("버전", L.Err); L.Err = "";
            L.Put(Pack(Extra, 1, 0)); Assert.AreEqual(1, TA.Of(L.Me.offer, Extra));
            L.Receive(new JObject { ["t"] = "put", ["cards"] = new JObject(), ["shards"] = 120 }); Assert.AreEqual(120, TA.Shards(L.Foe.offer));
            L.Receive(new JObject { ["t"] = "put", ["cards"] = new JObject { [Extra] = 7 }, ["shards"] = 0 }); Assert.AreEqual(ShopMeta.Shared.trade.maxCards, TA.N(L.Foe.offer), "넘는 장수는 잘라 받음(Clean)");
            L.Receive(new JObject { ["t"] = "put", ["cards"] = new JObject(), ["shards"] = 120 });
            Assert.IsFalse(L.Go(), "둘 다 확인 전에는 교환 못 함");
            Assert.IsTrue(L.Lock(true)); Assert.IsTrue(L.MyLock); Assert.IsFalse(L.FoeLock);
            L.Receive(new JObject { ["t"] = "lock", ["on"] = true, ["k"] = L.PairKey() }); Assert.IsTrue(L.FoeLock);
            Assert.IsTrue(L.Go()); Assert.IsTrue(L.MyGo);
            // 상대가 놓은 것을 바꾸면 열쇠가 바뀌어 확인 · 교환이 풀린다
            L.Receive(new JObject { ["t"] = "put", ["cards"] = new JObject(), ["shards"] = 130 });
            Assert.IsFalse(L.MyLock); Assert.IsFalse(L.FoeLock); Assert.IsFalse(L.MyGo);
            // 덱에 든 카드는 확인 못 함
            L.Put(Pack(InDeck, 1, 0)); Assert.IsFalse(L.Lock(true)); StringAssert.Contains("덱에", L.Err);
            L.Receive(new JObject { ["t"] = "bye", ["why"] = "상대가 거래 방을 나갔습니다." }); Assert.AreEqual("closed", L.State); Assert.IsFalse(L.Foe.here);
            Assert.Greater(fired, 5);
            var bad = new TradeLive(D); bad.Join("AB"); StringAssert.Contains("다섯 글자", bad.Err);
        }

        // ── 로컬 서버 ──
        static IEnumerator Wait(Task t, string what, float sec = 40)
        {
            var sw = Stopwatch.StartNew();
            while (!t.IsCompleted) { MainThread.Drain(); if (sw.Elapsed.TotalSeconds > sec) Assert.Fail("기다림 끝: " + what); yield return null; }
            MainThread.Drain();
            if (t.IsFaulted) throw t.Exception;
        }
        static IEnumerator Until(Func<bool> f, string what, Func<string> why = null, float sec = 40)
        {
            var sw = Stopwatch.StartNew();
            while (!f()) { MainThread.Drain(); if (sw.Elapsed.TotalSeconds > sec) Assert.Fail("기다림 끝: " + what + (why != null ? " — " + why() : "")); yield return null; }
        }
        static Net Account(NetTests.LocalServer srv, string id)
        {
            var n = new Net(new HttpTransport(), srv.Url);
            Assert.IsTrue(Sync(() => n.Hello()));
            var r = Sync(() => n.Register(id, "longpassword1", new[] { D.Manifest.groups[0] }, null, NetTests.Agree));
            Assert.IsTrue(r.ok, r.msg);
            return n;
        }
        static string Giveable(Net n) { var td = new TradeData(D, n.Me); return ((JObject)n.Me["collection"]).Properties().Select(p => p.Name).First(id => D.CARDS.ContainsKey(id) && td.Tradeable(id) > 0); }
        static int Col(Net n, string id) { return n.Me["collection"]?[id] != null ? (int)n.Me["collection"][id] : 0; }
        static int Gold(Net n) { return (int)n.Me["gold"]; }

        [UnityTest, Timeout(180000)]
        public IEnumerator LocalServer_Create_Offer_Accept_On_Screen()
        {
            using (var srv = new NetTests.LocalServer())
            {
                var na = Account(srv, "교역가"); var nb = Account(srv, "교역상대");
                StringAssert.Contains("새 모험가", new TradeData(D, na.Me).Block(ShopData.NowMs), "막 만든 계정은 거래 못 함");
                srv.Restart(db => { NetTests.LocalServer.Veteran(db, "교역가"); NetTests.LocalServer.Veteran(db, "교역상대"); });
                Sync(() => na.Sync()); Sync(() => nb.Sync());
                Assert.IsNull(new TradeData(D, na.Me).Block(ShopData.NowMs), "등록 이틀 · 대전 3판 → 거래 가능(기기도 같게 봄)");
                var x = Giveable(na); int ax0 = Col(na, x), bx0 = Col(nb, x), ag0 = Gold(na), bg0 = Gold(nb);
                string toast = null;
                var sa = NewScreen(na.Me, na); sa.Toast = m => toast = m;
                yield return Wait(sa.Load(), "A 불러오기");
                sa.OpenCompose("new", null); sa.PickAdd("give", x); sa.SetText("shWant", "100"); sa.SetText("note", "유니티 시험");
                var go = sa.Go(); yield return Wait(go, "올리기");
                Assert.IsTrue(go.Result, toast); Assert.AreEqual("mine", sa.Tab); Assert.AreEqual(1, TA.Of(sa.Held, x), "교역소가 맡음");
                Assert.AreEqual(ax0 - 1, Col(na, x), "맡긴 카드는 보유에서 빠짐");
                // B: 게시판 → 거래 창 → 참여(원하는 조각 100이 미리 채워짐)
                var hb = new GameObject("HostB", typeof(RectTransform)); ((RectTransform)hb.transform).sizeDelta = new Vector2(1600, 720);
                try
                {
                    var sb = new TradeScreen((RectTransform)hb.transform, D); sb.Toast = m => toast = m;
                    sb.Show(new Vector2(1600, 720), nb.Me, nb);
                    yield return Wait(sb.Load(), "B 불러오기");
                    var L = sb.BoardList().Single(l => (string)l["owner"] == "교역가"); string lid = (string)L["id"];
                    Assert.AreEqual("유니티 시험", (string)L["note"]); Assert.IsTrue(sb.Has("tile:" + lid));
                    yield return Wait(sb.OpenDetail(lid), "B 거래 창");
                    Assert.IsTrue(sb.Has("d:join"));
                    sb.OpenCompose("offer", sb.Detail); Assert.AreEqual(100, TA.Shards(sb.C.give)); StringAssert.Contains("조건 충족", sb.Sum().msg);
                    go = sb.Go(); yield return Wait(go, "참여");
                    Assert.IsTrue(go.Result, toast); Assert.AreEqual("detail", sb.WinKind); Assert.AreEqual(JTokenType.Object, sb.Detail["myOffer"].Type);
                    Assert.AreEqual(bg0 - 100, Gold(nb), "참여 조각은 맡김");
                    // A: 거래 창 → 이 참여와 성사
                    yield return Wait(sa.Load(), "A 다시");
                    StringAssert.Contains("참여했습니다", string.Join("\n", sa.Notices.Select(n => (string)n["text"])));
                    yield return Wait(sa.OpenDetail(lid), "A 거래 창");
                    var oid = (string)((JArray)sa.Detail["offers"])[0]["id"];
                    Assert.IsTrue(sa.Has("d:accept:" + oid)); Assert.IsTrue(sa.Has("d:cancel"));
                    yield return Wait(sa.Do("accept", sa.Detail, oid), "성사");
                    Assert.AreEqual("done", (string)sa.Detail["state"], toast);
                    Assert.AreEqual(ag0 + 100, Gold(na)); Assert.AreEqual(ax0 - 1, Col(na, x));
                    Sync(() => nb.Sync());
                    Assert.AreEqual(bx0 + 1, Col(nb, x), "B가 카드를 받음"); Assert.AreEqual(bg0 - 100, Gold(nb));
                    yield return Wait(sb.Load(), "B 소식");
                    StringAssert.Contains("성사", string.Join("\n", sb.Notices.Select(n => (string)n["text"])));
                    Assert.AreEqual(1, sb.MineClosed.Count);
                }
                finally { UnityEngine.Object.DestroyImmediate(hb); }
            }
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator LocalServer_Live_Trade_Over_Relay()
        {
            using (var srv = new NetTests.LocalServer())
            {
                var na = Account(srv, "실시간가"); var nb = Account(srv, "실시간벗");
                srv.Restart(db => { NetTests.LocalServer.Veteran(db, "실시간가"); NetTests.LocalServer.Veteran(db, "실시간벗"); });
                Sync(() => na.Sync()); Sync(() => nb.Sync());
                var x = Giveable(na); int ax0 = Col(na, x), bx0 = Col(nb, x), ag0 = Gold(na), bg0 = Gold(nb);
                var A = new TradeLive(D) { Net = na, MeData = () => na.Me }; var B = new TradeLive(D) { Net = nb, MeData = () => nb.Me };
                try
                {
                    A.Host();
                    yield return Until(() => A.State == "wait", "방 열기", () => A.State + " " + A.Err);
                    Assert.AreEqual(5, A.Code.Length);
                    B.Join(A.Code.ToLowerInvariant());
                    yield return Until(() => A.State == "open" && B.State == "open" && A.Foe.here && B.Foe.here, "잇기", () => A.State + "/" + B.State + " " + A.Err + B.Err);
                    Assert.AreEqual("실시간벗", A.Foe.name); Assert.AreEqual("실시간가", B.Foe.name);
                    A.Put(Pack(x, 1, 0)); B.Put(Pack(null, 0, 100));
                    yield return Until(() => TA.Of(B.Foe.offer, x) == 1 && TA.Shards(A.Foe.offer) == 100, "놓은 것 건너감");
                    Assert.AreEqual(A.PairKey(), B.PairKey(), "두 쪽이 같은 열쇠");
                    Assert.IsTrue(A.Lock(true), A.Err); Assert.IsTrue(B.Lock(true), B.Err);
                    yield return Until(() => A.FoeLock && B.FoeLock, "둘 다 확인");
                    Assert.IsTrue(A.Go()); Assert.IsTrue(B.Go());
                    yield return Until(() => A.Last != null && B.Last != null, "맞바꿈", () => "A: " + A.Err + " / B: " + B.Err, 60);
                    Assert.AreEqual(1, A.History.Count); Assert.AreEqual(1, B.History.Count);
                    Sync(() => na.Sync()); Sync(() => nb.Sync());
                    Assert.AreEqual(ax0 - 1, Col(na, x)); Assert.AreEqual(ag0 + 100, Gold(na));
                    Assert.AreEqual(bx0 + 1, Col(nb, x)); Assert.AreEqual(bg0 - 100, Gold(nb));
                    Assert.IsTrue(TA.Empty(A.Me.offer) && TA.Empty(A.Foe.offer), "교환 뒤 창이 비워짐");
                    // 나가면 상대 쪽이 닫힘
                    A.Leave();
                    yield return Until(() => B.State == "closed", "나가기 전달", () => B.State);
                    StringAssert.Contains("나갔", B.Err);
                }
                finally { A.Leave(true); B.Leave(true); }
            }
        }
    }
}
