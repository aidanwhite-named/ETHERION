using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Etherion.Core.Data;
using Etherion.Core.Flow;
using Etherion.Core.State;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace Etherion.Client.Tests
{
    // 6단계 Task 10: 온라인 방 · 서버가 갖는 판 — 로컬 Node 서버(임시 설정 · 자료)에 두 기기(Net 둘)를 붙여 끝까지 둔다
    public class OnlineTests
    {
        static GameData D { get { return DataBundle.Shared; } }
        static T Sync<T>(Func<Task<T>> f) { return Task.Run(f).GetAwaiter().GetResult(); }

        static IEnumerator Wait<T>(Task<T> t, string what, Action<T> got, float sec = 40)
        {
            var sw = Stopwatch.StartNew();
            while (!t.IsCompleted) { MainThread.Drain(); if (sw.Elapsed.TotalSeconds > sec) Assert.Fail("기다림 끝: " + what); yield return null; }
            MainThread.Drain();
            if (t.IsFaulted) throw t.Exception;
            got(t.Result);
        }
        static IEnumerator Wait(Task t, string what, Action<bool> got, float sec = 40)
        {
            var sw = Stopwatch.StartNew();
            while (!t.IsCompleted) { MainThread.Drain(); if (sw.Elapsed.TotalSeconds > sec) Assert.Fail("기다림 끝: " + what); yield return null; }
            MainThread.Drain();
            if (t.IsFaulted) throw t.Exception;
            got(true);
        }
        static IEnumerator Until(Func<bool> f, string what, Func<string> why = null, float sec = 40)
        {
            var sw = Stopwatch.StartNew();
            while (!f()) { MainThread.Drain(); if (sw.Elapsed.TotalSeconds > sec) Assert.Fail("기다림 끝: " + what + (why != null ? " — " + why() : "")); yield return null; }
        }

        public static Net Account(NetTests.LocalServer srv, string id, string group)
        {
            var n = new Net(new HttpTransport(), srv.Url);
            Assert.IsTrue(Sync(() => n.Hello()));
            var r = Sync(() => n.Register(id, "longpassword1", new[] { group }, null, NetTests.Agree));
            Assert.IsTrue(r.ok, r.msg);
            return n;
        }
        public static JObject Room(Net n, JObject b) { var r = Sync(() => n.Req("POST", "/api/room", b)); Assert.IsTrue(r.ok, (string)b["a"] + ": " + r.msg); return r.j; }

        // 두 사람이 방을 만들고 · 들어가고 · 준비하고 · 방장이 시작 → 서버 판 번호
        public static string StartRoomMatch(Net host, Net foe, string gh, string gf, ref string roomId)
        {
            if (roomId == null)
            {
                var c = Room(host, new JObject { ["a"] = "create", ["title"] = "유니티 시험 방", ["flag"] = gh });
                roomId = (string)c["room"]["id"];
                Room(foe, new JObject { ["a"] = "join", ["id"] = roomId, ["flag"] = gf });
            }
            Room(host, new JObject { ["a"] = "ready", ["v"] = true });
            Room(foe, new JObject { ["a"] = "ready", ["v"] = true });
            var s = Room(host, new JObject { ["a"] = "start" });
            Assert.AreEqual("play", (string)s["room"]["status"]);
            var mid = (string)s["room"]["match"];
            Assert.IsFalse(string.IsNullOrEmpty(mid), "서버 판 번호");
            return mid;
        }

        // 기기 하나의 자동 입력: 시작 핸드 그대로 · 낼 수 있는 카드를 몇 장 내고 준비 완료 · 전투는 곧바로 다 그림
        // 기기 하나의 자동 입력: 시작 핸드 그대로 · 결정화 하나 뒤 낼 수 있는 카드를 내고 준비 완료 ·
        //   전투는 맞붙음마다 내 쪽이 다시 굴릴 수 있으면 번갈아 다시 굴리기(서버가 면을 정함) / 넘어가기를 보내고, 다 정하면 다 그림
        public sealed class Bot
        {
            public OnlineSession S; public int Acts, Fights, Flips, Skips; public readonly List<string> Said = new List<string>();
            public readonly List<string> LifeMiss = new List<string>(), Why = new List<string>();
            public readonly Dictionary<int, string> Ends = new Dictionary<int, string>();   // 턴 → 그린 전투 끝 그림(canon)
            public bool NoCoins;
            string readyKey; string[] endLife; int endTurn = -1; bool fighting; int flipTurn = -1; bool alt;
            public void Step()
            {
                var s = S; if (s == null || s.M.phase == "over" || fighting) return;
                if (endLife != null && s.Combat == null && s.M.turn > endTurn && s.Wait == "prep")
                {
                    for (int i = 0; i < 2; i++) { var now = string.Join(",", s.M.players[i].field.Where(x => x != null).Select(x => x.uid).OrderBy(x => x)); if (now != endLife[i]) LifeMiss.Add("턴 " + endTurn + " 쪽 " + i + ": 그림 [" + endLife[i] + "] · 서버 [" + now + "]"); }
                    endLife = null;
                }
                if (s.Combat != null) { Fight(); return; }
                var n = s.Need;
                if (n.kind == NeedKind.Mulligan && n.who == s.Me) { s.Mulligan(new List<int>()); return; }
                if (n.kind == NeedKind.Prep && n.who == s.Me && !s.AiThinking)
                {
                    string key = s.M.turn + ":" + s.M.phase;
                    if (readyKey == key) return;
                    readyKey = key;
                    var me = s.M.players[s.Me];
                    var big = me.hand.OrderByDescending(x => MatchFlow.CostOf(s.M, Etherion.Core.Combat.Engine.C(D, x))).FirstOrDefault();
                    if (big != null) { int bu = big.uid; if (s.Act((m, p) => MatchFlow.ActCrystal(m, p, bu))) Acts++; }
                    foreach (var it in me.hand.ToList())
                    {
                        int uid = it.uid;
                        if (s.Act((m, p) => MatchFlow.ActPlace(m, p, uid, null))) Acts++;
                        else if (Why.Count < 3) Why.Add(s.M.phase + " " + it.id + ": " + MatchFlow.CanPlay(s.M, me, Etherion.Core.Combat.Engine.C(D, it)) + " ether " + MatchFlow.Ether(s.M, me));
                    }
                    s.Ready();
                }
            }

            async void Fight()
            {
                var s = S; var c = s.Fight; fighting = true;
                try
                {
                    if (!NoCoins)
                    {
                        int lastN = -1;
                        for (;;)
                        {
                            var st = c.Steps.FirstOrDefault(z => z.fx != null && z.fx.coin != null && z.fx.coin.n > lastN);
                            if (st == null) break;
                            var fc = st.fx.coin; lastN = fc.n;
                            var oc = new OnlineCoins(s, c, fc, false);
                            for (int side = 0; side < 2; side++)
                            {
                                if (!oc.Sides[side].human && oc.Asks(side))
                                {
                                    // 상대 기기의 결정을 기다린다(코인 창과 같다)
                                    string k = OnlineSession.CoinKey(c.Turn, fc.n, side == 0 ? "a" : "d");
                                    var sw = Stopwatch.StartNew();
                                    while (s.FoeCoin(k) == null && s.Live && sw.Elapsed.TotalSeconds < 60) await Task.Delay(30);
                                    if (s.FoeCoin(k) == null) Why.Add("상대 결정이 오지 않음 " + k);
                                    continue;
                                }
                                if (!oc.Sides[side].human || !oc.Asks(side)) continue;
                                var x = oc.Sides[side];
                                int gi = x.groups.FindIndex(o => MatchFlow.CoinBad(o, x.who) && o.p > 0 && o.p < 1);
                                // 한 턴에 한 번만 다시 굴린다(에테르) — 나머지는 넘어가기
                                if (flipTurn != c.Turn && (alt = !alt))
                                {
                                    flipTurn = c.Turn;
                                    var tcs = new TaskCompletionSource<bool?>();
                                    oc.BeginReflip(side, gi, h => tcs.TrySetResult(h));
                                    var h2 = await tcs.Task;
                                    if (h2 != null) Flips++; else Skips++;
                                }
                                else { oc.Skip(side); Skips++; }
                            }
                        }
                    }
                    if (s.Combat != c || s.M.phase == "over") return;
                    Fights++;
                    endTurn = c.Turn;
                    endLife = c.End != null ? c.End.players.Select(p => string.Join(",", p.field.Where(x => x != null).Select(x => x.Value).OrderBy(x => x))).ToArray() : null;
                    Ends[c.Turn] = c.Steps.Count + ":" + (c.End != null ? Etherion.Core.Canonical.Canon.Write(c.End) : "");
                    s.CombatDone();
                }
                finally { fighting = false; }
            }
        }


        [UnityTest, Timeout(240000)]
        public IEnumerator LocalServer_Rooms_On_Screen()
        {
            using (var srv = new NetTests.LocalServer())
            {
                string ga = D.Manifest.groups[0], gb = D.Manifest.groups[1];
                var na = Account(srv, "방화면장", ga); var nb = Account(srv, "방화면객", gb);
                var size = new UnityEngine.Vector2(1600, 720);
                var ha = new UnityEngine.GameObject("HostA", typeof(UnityEngine.RectTransform)); ((UnityEngine.RectTransform)ha.transform).sizeDelta = size;
                var hb = new UnityEngine.GameObject("HostB", typeof(UnityEngine.RectTransform)); ((UnityEngine.RectTransform)hb.transform).sizeDelta = size;
                try
                {
                    string ta = null, tb = null, ma = null, mb = null;
                    var A = new RoomScreen((UnityEngine.RectTransform)ha.transform, D); A.Toast = m => ta = m; A.C.MatchReady = m => ma = m;
                    var B = new RoomScreen((UnityEngine.RectTransform)hb.transform, D); B.Toast = m => tb = m; B.C.MatchReady = m => mb = m;
                    A.Show(size, na, ga);
                    yield return Until(() => A.PageText.Contains("아직 열린 방이 없습니다"), "빈 목록", () => A.PageText);
                    Assert.IsTrue(A.Has("flag:" + ga) && A.Has("quick") && A.Has("create") && A.Has("back"));
                    // 방 만들기: 제목 · 비밀번호 · 깃발 비공개
                    Assert.IsTrue(A.Press("create")); Assert.AreEqual("create", A.WinKind);
                    A.SetText("title", "유니티 방"); A.SetText("pw", "1234");
                    Assert.IsTrue(A.Press("w:flag"));
                    Assert.IsTrue(A.Press("w:ok"));
                    yield return Until(() => A.C.InRoom, "방 열림", () => ta);
                    Assert.IsNull(A.WinKind);
                    StringAssert.Contains("유니티 방", A.PageText); StringAssert.Contains("빈 자리", A.PageText); StringAssert.Contains("깃발 비공개", A.PageText);
                    Assert.IsTrue(A.Has("leave") && A.Has("ready") && A.Has("send")); Assert.IsFalse(A.Has("start"), "혼자서는 시작 못 함");
                    // B: 빠른 입장은 비밀번호 방에 들어가지 않는다 → 방을 만들까 묻는 창
                    B.Show(size, nb, gb);
                    yield return Until(() => B.C.List.Count == 1, "B 목록", () => B.PageText);
                    StringAssert.Contains("[잠김]", B.PageText); StringAssert.Contains("깃발 비공개", B.PageText);
                    Assert.IsTrue(B.Press("quick"));
                    yield return Until(() => B.WinKind == "none", "열린 방 없음 창", () => tb);
                    Assert.IsTrue(B.Press("w:cancel")); Assert.IsNull(B.WinKind);
                    // 비밀번호 방: 틀리면 창에 까닭 · 맞으면 들어감
                    string rid = (string)B.C.List[0]["id"];
                    Assert.IsTrue(B.Press("room:" + rid)); Assert.AreEqual("pw", B.WinKind);
                    B.SetText("joinPw", "0000"); Assert.IsTrue(B.Press("w:ok"));
                    yield return Until(() => B.WinText.Contains("맞지 않습니다"), "틀린 비밀번호", () => B.WinText);
                    B.SetText("joinPw", "1234"); Assert.IsTrue(B.Press("w:ok"));
                    yield return Until(() => B.C.InRoom, "B 들어감", () => tb + " / " + B.WinText);
                    yield return Until(() => A.PageText.Contains("방화면객"), "A가 상대를 봄");
                    // 깃발 비공개: 상대의 깃발 · 덱 점수가 가려진다(내 것은 보임)
                    Assert.IsNull((string)A.C.FoeM["flag"]); Assert.AreEqual(ga, (string)A.C.MeM["flag"]);
                    // 채팅
                    B.SetText("chat", "안녕하세요"); Assert.IsTrue(B.Press("send"));
                    yield return Until(() => A.PageText.Contains("안녕하세요"), "채팅 건너감");
                    // 준비 → 방장만 시작 → 두 기기 모두 같은 서버 판 번호를 받는다
                    Assert.IsTrue(A.Press("ready")); Assert.IsTrue(B.Press("ready"));
                    yield return Until(() => A.Has("start"), "시작 단추", () => A.PageText);
                    Assert.IsFalse(B.Has("start"), "도전자는 시작 못 함");
                    Assert.IsTrue(A.Press("start"));
                    yield return Until(() => ma != null && mb != null, "판 번호", () => ta + " / " + tb);
                    Assert.AreEqual(ma, mb);
                    Assert.AreEqual("play", A.C.Status);
                    yield return Until(() => B.PageText.Contains("대전이 진행 중"), "B 상태 줄", () => B.PageText);
                    Assert.AreEqual(gb, (string)A.C.FoeM["flag"], "대전이 시작되면 깃발이 드러난다");
                    // 대전에서 돌아옴(판을 열지 못했다고 알림) → 대기로 · 나가기 → 방이 닫힘
                    yield return Wait(A.C.Back(true), "돌아옴", _ => { });
                    yield return Until(() => A.C.Status == "wait" && B.C.Status == "wait", "대기로");
                    Assert.IsTrue(B.Press("leave"));
                    yield return Until(() => !B.C.InRoom && A.C.FoeM == null, "나감", () => A.PageText);
                    StringAssert.Contains("나갔습니다", A.PageText);
                    A.Hide(); B.Hide();
                }
                finally { UnityEngine.Object.DestroyImmediate(ha); UnityEngine.Object.DestroyImmediate(hb); }
            }
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator LocalServer_Room_ServerMatch_TwoDevices()
        {
            using (var srv = new NetTests.LocalServer())
            {
                string ga = D.Manifest.groups[0], gb = D.Manifest.groups[1];
                var na = Account(srv, "방장유니티", ga); var nb = Account(srv, "도전유니티", gb);
                // 방 목록: 만든 방이 보이고 깃발 공개
                string room = null;
                var mid = StartRoomMatch(na, nb, ga, gb, ref room);
                var list = Room(nb, new JObject { ["a"] = "list" });
                Assert.AreEqual(room, (string)list["mine"]);
                var row = ((JArray)list["rooms"]).OfType<JObject>().First(x => (string)x["id"] == room);
                Assert.AreEqual("play", (string)row["status"]); Assert.AreEqual(2, (int)row["n"]);

                OnlineSession sa = null, sb = null;
                yield return Wait(OnlineSession.Join(D, na, mid), "A 판 들어가기", x => sa = x);
                yield return Wait(OnlineSession.Join(D, nb, mid), "B 판 들어가기", x => sb = x);
                Assert.AreEqual(0, sa.Me); Assert.AreEqual(1, sb.Me);
                Assert.AreEqual("도전유니티", sa.FoeName); Assert.AreEqual("방장유니티", sb.FoeName);
                // 내가 볼 판: 내 손패는 카드, 상대 손패는 장수만(자리 카드) · 덱은 장수만
                Assert.AreEqual(sa.M.players[1].hand.Count, sb.M.players[1].hand.Count, "상대 손패 장수");
                CollectionAssert.AreEqual(sb.M.players[1].hand.Select(x => x.uid).ToList(), sa.M.players[1].hand.Select(x => x.uid).ToList(), "같은 uid");
                Assert.IsTrue(sa.M.players[1].hand.All(x => x.id == OnlineView.HandHolder(D)), "A는 B의 손패를 모른다");
                Assert.IsTrue(sb.M.players[1].hand.Any(x => x.id != OnlineView.HandHolder(D)), "B는 자기 손패를 안다");
                Assert.AreEqual(sb.M.players[1].deck.Count, sa.M.players[1].deck.Count, "덱 장수");

                var A = new Bot { S = sa }; var B = new Bot { S = sb };
                sa.Say += t => A.Said.Add(t); sb.Say += t => B.Said.Add(t);
                bool overA = false, overB = false; sa.Over += () => overA = true; sb.Over += () => overB = true;
                int starts = 0; sa.CombatStarted += _ => starts++;
                sa.Start(); sb.Start();
                yield return Until(() => sa.Need.kind == NeedKind.Mulligan, "시작 핸드");
                Assert.AreEqual(sa.Me, sa.Need.who, "내 시작 핸드 차례");

                // 둘 수 없는 수: 서버가 거절하고 서버 판으로 되돌린다
                bool badTried = false;
                var sw = Stopwatch.StartNew();
                while (!(overA && overB) && sw.Elapsed.TotalSeconds < 480)
                {
                    MainThread.Drain();
                    if (!badTried && sa.Need.kind == NeedKind.Prep && sa.Need.who == 0 && !sa.AiThinking && sa.Pending == 0)
                    {
                        badTried = true;
                        int hand0 = sa.M.players[0].hand.Count;
                        Assert.IsTrue(sa.Act((m, p) => { m.vlog.Add(new VlogEntry { t = "act", p = 0, fn = "actPlace", a = new List<object> { 999999, 0 } }); return true; }));
                        yield return Until(() => A.Said.Any(t => t.Contains("둘 수 없는")), "거절 알림", () => string.Join(" / ", A.Said));
                        yield return Until(() => sa.Pending == 0, "판정 끝");
                        Assert.AreEqual(hand0, sa.M.players[0].hand.Count, "서버 판으로 되돌림");
                    }
                    A.Step(); B.Step();
                    yield return null;
                }
                Assert.IsTrue(overA && overB, "두 기기 모두 판 끝 (" + sa.M.turn + "턴 · " + sa.Wait + "/" + sb.Wait + ")");
                Assert.IsTrue(badTried, "거절 시험을 했다");
                Assert.IsNotNull(sa.Result); Assert.IsNotNull(sb.Result);
                Assert.AreEqual(sa.M.winner, sb.M.winner, "같은 승자");
                Assert.AreEqual(sa.Result.ToString(), sb.Result.ToString(), "같은 결과");
                Assert.Greater(A.Acts + B.Acts, 0, "준비 수가 들어갔다: " + string.Join(" / ", A.Why.Concat(B.Why)));
                Assert.Greater(A.Fights, 0, "전투를 그렸다"); Assert.AreEqual(A.Fights, starts, "전투 알림");
                // 두 기기가 그린 전투(다시 던진 코인까지 넣은 뒤)가 같다 — 상대 결정은 소식으로, 내 결정의 면은 서버가 정함
                var bad = A.Ends.Where(kv => B.Ends.ContainsKey(kv.Key) && B.Ends[kv.Key] != kv.Value).Select(kv => kv.Key).ToList();
                Assert.IsEmpty(bad, "두 기기의 전투 끝 그림이 다른 턴");
                Assert.IsFalse(A.Why.Concat(B.Why).Any(w => w.StartsWith("상대 결정")), string.Join(" / ", A.Why.Concat(B.Why)));
                Assert.AreEqual(A.Ends.Count, B.Ends.Count, "같은 수의 전투");
                Assert.Greater(A.Flips + B.Flips, 0, "다시 던지기를 했다 (넘어가기 " + (A.Skips + B.Skips) + ")");
                Assert.IsEmpty(A.LifeMiss.Concat(B.LifeMiss).ToList(), "기기가 그린 전투 끝 전장(살아남은 카드) = 다음 턴 서버 판");
                Assert.Greater(sa.Log.Count, 0, "판 기록");
                UnityEngine.Debug.Log("[online] " + sa.M.turn + "턴 · 이긴 쪽 " + sa.M.winner + " · " + sa.M.reason + " · 수 " + (A.Acts + B.Acts) + " · 전투 " + A.Fights + " · 다시 던지기 " + (A.Flips + B.Flips) + " · 넘어가기 " + (A.Skips + B.Skips));

                // 방으로 돌아가 다시 시작 → 상대가 나가면 남은 사람이 이긴다
                yield return Until(() => true, "");
                Room(na, new JObject { ["a"] = "back" }); Room(nb, new JObject { ["a"] = "back" });
                var pr = Room(na, new JObject { ["a"] = "poll", ["ver"] = 0 });
                Assert.AreEqual("wait", (string)pr["room"]["status"], "두 사람이 돌아오면 대기");
                var mid2 = StartRoomMatch(na, nb, ga, gb, ref room);
                Assert.AreNotEqual(mid, mid2);
                OnlineSession qa = null, qb = null;
                yield return Wait(OnlineSession.Join(D, na, mid2), "A 둘째 판", x => qa = x);
                yield return Wait(OnlineSession.Join(D, nb, mid2), "B 둘째 판", x => qb = x);
                bool qOver = false; qa.Over += () => qOver = true;
                qa.Start(); qb.Start();
                qb.Surrender();
                Assert.AreEqual("over", qb.M.phase); Assert.AreEqual(0, qb.M.winner);
                yield return Until(() => qOver, "나감 전달", () => qa.Wait);
                Assert.AreEqual(0, qa.M.winner, "남은 사람이 이김");
                StringAssert.Contains("나갔", qa.M.reason);
            }
        }
    }
}
