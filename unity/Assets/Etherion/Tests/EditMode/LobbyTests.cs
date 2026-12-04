using System;
using System.Linq;
using System.Threading.Tasks;
using Etherion.Core.Data;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Etherion.Client.Tests
{
    // 6단계 Task 3: 대기실 — me에서 읽는 값(가진 덱 · 장수 · 출전 가능 · 줄) · 컴퓨터 판 꾸리기(시드 → 같은 덱) · 화면 누르기 · 채팅(로컬 서버)
    public class LobbyTests
    {
        static GameData D { get { return DataBundle.Shared; } }
        GameObject host;
        [TearDown] public void Down() { if (host != null) UnityEngine.Object.DestroyImmediate(host); }
        static T Sync<T>(Func<Task<T>> f) { return Task.Run(f).GetAwaiter().GetResult(); }

        static JObject Starter(string g) { var o = new JObject(); foreach (var kv in D.STARTER_DECKS[g]) o[kv.Key] = kv.Value; return o; }
        static JObject Me(bool admin = false)
        {
            var g = D.Manifest.groups;
            return new JObject
            {
                ["id"] = "가람", ["gold"] = 1234, ["admin"] = admin, ["group"] = g[1],
                ["owned"] = new JObject { [g[0]] = true, [g[1]] = true },
                ["decks"] = new JObject { [g[1]] = new JObject { ["name"] = "<b>불꽃</b> 덱", ["cards"] = Starter(g[1]) }, [g[0]] = new JObject { ["name"] = "모자란 덱", ["cards"] = new JObject { [D.STARTER_DECKS[g[0]].First().Key] = 1 } } },
                ["stats"] = new JObject { ["w"] = 3, ["l"] = 1 },
            };
        }

        [Test]
        public void Data_Owns_Count_Playable_Sections()
        {
            var g = D.Manifest.groups; var me = Me();
            Assert.IsTrue(LobbyData.Owns(me, g[0])); Assert.IsFalse(LobbyData.Owns(me, g[2]));
            Assert.IsTrue(LobbyData.Owns(Me(true), g[2]), "관리자는 모든 깃발");
            Assert.AreEqual(g[1], LobbyData.FirstGroup(D, me));
            Assert.IsTrue(LobbyData.Playable(D, me, g[1]));
            Assert.IsFalse(LobbyData.Playable(D, me, g[0]), "1장 덱은 저장 필요");
            Assert.IsFalse(LobbyData.Playable(D, me, g[2]), "없는 깃발");
            Assert.IsTrue(LobbyData.Playable(D, me, g[1]));
            var cards = LobbyData.Cards(D, me, g[1]);
            Assert.AreEqual(D.RULES.deckSize, LobbyData.Count(cards));
            var secs = LobbyData.Sections(D, cards);
            Assert.AreEqual(D.RULES.deckSize, secs.Sum(x => x.total));
            Assert.AreEqual("unit", secs[0].kind);
            Assert.AreEqual(D.RULES.deckSize, LobbyData.GradeCounts(D, cards).Sum(x => x.n));
            Assert.AreEqual(D.STARTER_DECKS[g[2]].Count(), LobbyData.Cards(D, me, g[2]).Count(), "덱이 없으면 기본 덱");
        }

        [Test]
        public void BuildAi_SeedDecides_AndCfgUsesDecks()
        {
            var g = D.Manifest.groups; var me = Me();
            var a = MenuHost.BuildAi(D, me, g[1], null, "hard", 42);
            var b = MenuHost.BuildAi(D, me, g[1], null, "hard", 42);
            Assert.AreNotEqual(g[1], a.g1, "무작위 상대는 내 깃발이 아님");
            Assert.AreEqual(a.g1, b.g1);
            CollectionAssert.AreEqual(a.c1.Select(x => x.id + "x" + x.n).ToList(), b.c1.Select(x => x.id + "x" + x.n).ToList(), "같은 시드 = 같은 맞춤 덱");
            Assert.AreEqual(D.RULES.deckSize, a.c0.Sum(x => x.n));
            Assert.AreEqual(D.RULES.deckSize, a.c1.Sum(x => x.n));
            Assert.AreEqual("가람", a.n0); Assert.IsFalse(string.IsNullOrEmpty(a.n1));
            var cfg = ResumeStore.Cfg(D, a);
            Assert.AreEqual("가람", cfg.p0.name); Assert.AreEqual(a.n1, cfg.p1.name);
            Assert.AreEqual("hard", cfg.p1.ai.Value);
            CollectionAssert.AreEqual(a.c0.Select(x => x.id).ToList(), cfg.p0.cards.Select(kv => kv.Key).ToList(), "덱 차례 그대로");
            var again = ResumeStore.FromJson(ResumeStore.ToJson(a), 0);
            if (again != null) CollectionAssert.AreEqual(a.c1.Select(x => x.id).ToList(), again.c1.Select(x => x.id).ToList(), "이어하기 저장에도 덱");
            var fixedOpp = MenuHost.BuildAi(D, me, g[1], g[5], "normal", 7);
            Assert.AreEqual(g[5], fixedOpp.g1);
        }

        static Vector2 Center(Transform root, string path)
        {
            var r = (RectTransform)root.Find(path); Assert.IsNotNull(r, path);
            return new Vector2(r.anchoredPosition.x + r.sizeDelta.x / 2, -r.anchoredPosition.y + r.sizeDelta.y / 2);
        }

        [Test]
        public void Screen_Draws_Taps_Tabs()
        {
            host = new GameObject("Host", typeof(RectTransform));
            var root = (RectTransform)host.transform; root.sizeDelta = new Vector2(1600, 720);
            var g = D.Manifest.groups; var me = Me();
            var ls = new LobbyScreen(root, D);
            string act = null; ls.Act = a => act = a;
            ls.Show(new Vector2(1600, 720), me);
            Assert.AreEqual(g[1], ls.Group);
            StringAssert.Contains(D.CARDS[D.STARTER_DECKS[g[1]].First().Key].name, ls.ListText);
            ls.Tap(ls.TileRect(g[2]).center); Assert.AreEqual("locked", act);
            act = null; ls.Tap(ls.TileRect(g[0]).center);
            Assert.AreEqual(g[0], ls.Group); Assert.IsNull(act);
            ls.Tap(ls.TileRect(g[0]).center); Assert.AreEqual("editor", act, "두 번 누르면 덱 조정실");
            act = null; ls.Tap(Center(root, "Lobby/GoAi")); Assert.AreEqual("unplayable", act, "모자란 덱은 대전 못 함");
            ls.Tap(ls.TileRect(g[1]).center);
            act = null; ls.Tap(Center(root, "Lobby/GoAi")); Assert.AreEqual("ai", act);
            ls.Tap(Center(root, "Lobby/Tab_stats")); Assert.AreEqual("stats", ls.Tab);
            StringAssert.Contains("3</b></size>승", ls.ListText);
            ls.Tap(Center(root, "Lobby/Tab_deck")); Assert.AreEqual("deck", ls.Tab);
            Assert.IsFalse(ls.ListText.Contains("<b>불꽃</b> 덱"), "덱 이름의 태그는 그대로 보이게(noparse)");
        }

        [Test]
        public void Chat_Take_Restart_Notices_Plain()
        {
            var c = new LobbyChat(new Net(new HttpTransport(), "http://x"));
            int changed = 0; c.Changed += () => changed++;
            Assert.IsTrue(c.Take(JObject.Parse("{msgs:[{n:1,from:'a',text:'안녕'},{n:2,from:'b',text:'반가워'}],n:2,nv:1,online:2,notices:[{id:'x',text:'점검'}]}")));
            Assert.AreEqual(2, c.Lines.Count); Assert.AreEqual(1, c.Notices.Count); Assert.AreEqual(2, c.Online);
            Assert.IsFalse(c.Take(JObject.Parse("{msgs:[{n:2,from:'b',text:'반가워'}],n:2,nv:1,online:2}")), "같은 줄은 다시 넣지 않음");
            c.Take(JObject.Parse("{msgs:[{n:1,from:'c',text:'다시 켬'}],n:1,nv:1,online:1}"));
            Assert.AreEqual(1, c.Lines.Count, "서버를 다시 켜면 처음부터"); Assert.AreEqual("다시 켬", c.Lines[0].text);
            Assert.AreEqual("<noparse><b>x</ noparse ></noparse>", LobbyChat.Plain("<b>x</noparse>"));
        }

        [Test, Timeout(90000)]
        public void Chat_LocalServer_SayAndPoll()
        {
            using (var srv = new NetTests.LocalServer())
            {
                Net Make(string id)
                {
                    var n = new Net(new HttpTransport(), srv.Url);
                    Assert.IsTrue(Sync(() => n.Hello()));
                    var r = Sync(() => n.Register(id, "longpassword1", new[] { D.Manifest.groups[0] }, null, NetTests.Agree));
                    Assert.IsTrue(r.ok, r.msg);
                    return n;
                }
                var a = Make("채팅하나"); var b = Make("채팅둘");
                var ca = new LobbyChat(a); var cb = new LobbyChat(b);
                Sync(() => cb.PollOnce());
                var s = Sync(() => ca.Say("  유니티에서 안녕  "));
                Assert.IsTrue(s.ok, s.msg);
                Sync(() => cb.PollOnce());
                Assert.IsTrue(cb.Lines.Any(l => l.from == "채팅하나" && l.text == "유니티에서 안녕"), "다른 사람 글이 보임");
                Assert.IsTrue(cb.Reached);
                var again = Sync(() => ca.Say("유니티에서 안녕"));
                Assert.IsFalse(again.ok, "같은 글 잇달아 막힘");
                var empty = Sync(() => ca.Say("   "));
                Assert.IsFalse(empty.ok);
            }
        }
    }
}
