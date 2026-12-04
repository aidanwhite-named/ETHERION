using System;
using System.Linq;
using System.Threading.Tasks;
using Etherion.Core.Data;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Etherion.Client.Tests
{
    // 6단계 Task 4: 덱 조정실 — 넣고 빼기 규칙(보유 · 같은 카드 최대 · 덱 장수 · 유니크) · 초안 · 거르기 · 덱 점수 · 덱 코드 · 화면 누르기 · 로컬 서버 초안/저장
    public class DeckEditorTests
    {
        static GameData D { get { return DataBundle.Shared; } }
        GameObject host;
        [TearDown] public void Down() { if (host != null) UnityEngine.Object.DestroyImmediate(host); }
        static T Sync<T>(Func<Task<T>> f) { return Task.Run(f).GetAwaiter().GetResult(); }
        static void Sync(Func<Task> f) { Task.Run(f).GetAwaiter().GetResult(); }

        static string F { get { return D.Manifest.groups[1]; } }
        // 기본 덱 저장 · 기본 덱 장수만큼 + 기본 덱 밖 카드 한 장씩 보유
        static JObject Me(bool admin = false)
        {
            var col = new JObject(); var deck = new JObject();
            foreach (var kv in D.STARTER_DECKS[F]) { col[kv.Key] = kv.Value; deck[kv.Key] = kv.Value; }
            foreach (var c in CardFns.CardsOfGroup(D, F)) if (!c.retired && col[c.id] == null && c.type == "unit") col[c.id] = 1;
            return new JObject
            {
                ["id"] = "가람", ["admin"] = admin, ["group"] = F,
                ["owned"] = new JObject { [F] = true }, ["collection"] = col,
                ["decks"] = new JObject { [F] = new JObject { ["name"] = "내 덱", ["cards"] = deck } },
            };
        }
        static string Outside() { var me = Me(); return CardFns.CardsOfGroup(D, F).First(c => !c.retired && c.type == "unit" && !D.STARTER_DECKS[F].ContainsKey(c.id) && CardFns.UniqueBlock(D, new Core.Js.OrderedMap<string, int>(), c.id) == null).id; }

        [Test]
        public void Rules_Owned_Copies_Full_Later_Unique()
        {
            var e = new DeckEdit(D, Me(), F);
            Assert.AreEqual(D.RULES.deckSize, e.Count); Assert.IsFalse(e.Dirty); Assert.AreEqual("내 덱", e.Name);
            string a, l; bool w;
            var first = D.STARTER_DECKS[F].First().Key;
            Assert.IsFalse(e.Add(first, 1, out a, out w, out l), "가진 만큼 다 넣음");
            StringAssert.Contains("덱 밖에 남은", a); Assert.IsTrue(w);
            var o = Outside();
            Assert.IsFalse(e.Add(o, 1, out a, out w, out l), "50장 가득");
            StringAssert.Contains("덱이 가득 찼습니다", a); Assert.IsFalse(w);
            Assert.IsTrue(e.Remove(first, out a, out w, out l)); Assert.IsTrue(e.Dirty);
            Assert.AreEqual(e.N - 1, e.Count);
            Assert.AreEqual("need", e.Status().cls);
            Assert.IsTrue(e.Add(o, 1, out a, out w, out l)); Assert.AreEqual(1, e.In(o));
            Assert.AreEqual("ready", e.Status().cls); Assert.IsTrue(e.CanSave);
            // 관리자: 최대 장수까지, 넘치면 '같은 카드는 N장까지'
            var ad = new DeckEdit(D, Me(true), F); ad.Clear();
            Assert.IsTrue(ad.Fill(o, out a, out w, out l)); Assert.AreEqual(ad.Max(o), ad.In(o));
            Assert.IsFalse(ad.Add(o, 1, out a, out w, out l)); Assert.IsNotNull(a);
            // 남은 자리보다 많이 넣으면 넣을 수 있는 만큼 + 나중 경보
            ad.Clear(); foreach (var kv in D.STARTER_DECKS[F]) ad.Cards[kv.Key] = kv.Value;
            var x = ad.DeckCards().First(c => ad.In(c.id) >= 2 && ad.In(c.id) < D.RULES.maxCopies).id; int had = ad.In(x);
            Assert.IsTrue(ad.SetCount(x, 0, out a, out w, out l));
            var y = CardFns.CardsOfGroup(D, F).First(c => !c.retired && !ad.Cards.ContainsKey(c.id) && ad.Max(c.id) > had && CardFns.UniqueBlock(D, ad.Cards, c.id) == null).id;
            Assert.IsTrue(ad.Fill(y, out a, out w, out l)); Assert.AreEqual(had, ad.In(y)); Assert.IsNotNull(l, "50장까지만 넣었습니다");
            Assert.AreEqual(ad.N, ad.Count);
            // 유니크 종 수
            var uniq = CardFns.CardsOfGroup(D, F).Where(c => CardFns.IsUniqueCard(D, c.id)).Select(c => c.id).ToList();
            if (uniq.Count > D.T.UNIQUE_DECK_MAX)
            {
                ad.Clear();
                for (int i = 0; i < D.T.UNIQUE_DECK_MAX; i++) Assert.IsTrue(ad.Add(uniq[i], 1, out a, out w, out l));
                Assert.IsFalse(ad.Add(uniq[D.T.UNIQUE_DECK_MAX], 1, out a, out w, out l)); StringAssert.Contains("유니크", a);
            }
        }

        [Test]
        public void DoubleTap_Pip_Draft_Starter_Revert_Fresh()
        {
            var me = Me(); var o = Outside(); me["fresh"] = new JObject { [o] = 1 };
            var e = new DeckEdit(D, me, F); string a, l; bool w;
            var first = e.DeckCards().First(c => e.In(c.id) >= 2).id; int full = e.In(first);
            Assert.IsTrue(e.DoubleTap(first, out a, out w, out l), "가득이면 모두 빼기"); Assert.AreEqual(0, e.In(first));
            Assert.IsTrue(e.DoubleTap(first, out a, out w, out l), "없으면 가득"); Assert.AreEqual(full, e.In(first));
            Assert.IsTrue(e.Pip(first, full, out a, out w, out l), "같은 마름모 = 하나 내림"); Assert.AreEqual(full - 1, e.In(first));
            Assert.IsFalse(e.DoubleTap(first, out a, out w, out l), "중간이면 아무 일 없음");
            Assert.IsTrue(e.Fresh(o));
            Assert.IsTrue(e.Add(o, 1, out a, out w, out l)); Assert.IsFalse(e.Fresh(o), "넣으면 NEW 지움");
            e.PutDraftLocal();
            Assert.AreEqual(e.N, ((JObject)me["drafts"][F]["cards"]).Properties().Sum(p => (int)p.Value));
            var again = new DeckEdit(D, me, F);
            Assert.AreEqual(1, again.In(o), "다시 열면 초안"); Assert.IsTrue(again.Dirty);
            again.Revert(); again.PutDraftLocal();
            Assert.IsFalse(again.Dirty); Assert.IsNull(me["drafts"][F], "되돌리면 초안 지움");
            again.Clear(); again.Starter();
            Assert.AreEqual(D.STARTER_DECKS[F].Sum(kv => kv.Value), again.Count); Assert.AreEqual(D.T.GROUPS[F].name + " 기본 덱", again.Name);
            Assert.IsTrue(again.Dirty, "이름이 다르면 초안");
        }

        [Test]
        public void Filters_Kinds_Grades_Own_HideOut_Score()
        {
            var e = new DeckEdit(D, Me(), F);
            var R = e.PoolRows();
            Assert.AreEqual(e.PoolPre().Count, R.kinds[0].n, "전체 = 보관함 종 수");
            Assert.AreEqual(R.kinds.First(k => k.type == "unit").n + R.kinds.First(k => k.type == "spell" && k.kind == null).n + R.kinds.First(k => k.type == "item").n, R.kinds[0].n);
            e.PickKind(false, "spell", "atk"); Assert.AreEqual("atk", e.Kind);
            Assert.IsTrue(e.Visible().All(c => c.type == "atk"));
            e.PickKind(false, "spell", "atk"); Assert.AreEqual("all", e.Kind, "같은 마법 종류를 다시 누르면 모든 마법");
            var g = e.PoolRows().grades[0].grade;
            e.PickGrade(false, g); Assert.IsTrue(e.Visible().All(c => Etherion.Core.Ai.Grades.GradeOf(D, c) == g));
            e.PickKind(false, "item", null);
            if (!e.PoolPre().Any(c => c.type == "item" && Etherion.Core.Ai.Grades.GradeOf(D, c) == g)) { e.PoolRows(); Assert.AreEqual("", e.Grade, "고른 등급이 사라지면 모든 등급"); }
            e.PickKind(false, "all", null); e.Grade = "";
            int have = e.Visible().Count;
            e.Own = "every"; Assert.Greater(e.Visible().Count, have, "모든 카드 = 못 가진 것도");
            e.Own = "have"; e.HideOut = true;
            Assert.IsTrue(e.Visible().All(c => e.Owned(c.id) - e.In(c.id) > 0));
            e.HideOut = false;
            e.Scope = "deck"; Assert.AreEqual(e.N, e.DeckRows().all, "내 덱 수 = 장수");
            e.PickLv(3); Assert.AreEqual("pool", e.Scope); Assert.AreEqual(3, e.Lv); e.PickLv(3); Assert.AreEqual(0, e.Lv);
            var sc = e.Score();
            Assert.AreEqual("B", sc.tier, "기본 덱 = B 한가운데"); Assert.AreEqual(0, sc.diff); Assert.AreEqual(sc.starter, sc.total);
            Assert.AreEqual(8, e.Curve().Length); Assert.AreEqual(e.N, e.Curve().Sum());
            var mx = e.Mix(); Assert.AreEqual(e.N, mx.unit + mx.spell + mx.item);
        }

        [Test]
        public void DeckCode_RoundTrip_Skip_Group_Short()
        {
            var cards = D.STARTER_DECKS[F];
            var code = DeckEdit.Encode(D, F, cards);
            StringAssert.StartsWith("E1:" + F + ":", code);
            Assert.IsTrue(code.Substring(("E1:" + F + ":").Length).Split(',').All(x => !x.StartsWith(F + "-", StringComparison.Ordinal)), "깃발 머리는 뗌");
            var dec = DeckEdit.Decode(D, "  친구가 보낸 덱\n" + code + " ");
            Assert.IsTrue(dec.ok); Assert.AreEqual(F, dec.g);
            CollectionAssert.AreEquivalent(cards.Select(kv => kv.Key + "*" + kv.Value), dec.cards.Select(kv => kv.Key + "*" + kv.Value));
            var bad = DeckEdit.Decode(D, "안녕"); Assert.IsFalse(bad.ok);
            var sk = DeckEdit.Decode(D, "E1:" + F + ":99*2,ZZ-1,01*99"); Assert.AreEqual(2, sk.skipped.Count, "없는 카드는 건너뜀");
            if (D.CARDS.ContainsKey(F + "-01")) Assert.AreEqual(CardFns.MaxCopiesOf(D, D.CARDS[F + "-01"]), sk.cards[F + "-01"], "장수는 최대까지");
            var e = new DeckEdit(D, Me(), F);
            var other = D.Manifest.groups[2];
            var wrong = e.ApplyCode(DeckEdit.Encode(D, other, D.STARTER_DECKS[other])); Assert.IsFalse(wrong.ok); StringAssert.Contains("깃발의 덱", wrong.msg);
            var o = Outside(); var want = new Core.Js.OrderedMap<string, int>(); want[o] = 3;
            var r = e.ApplyCode(DeckEdit.Encode(D, F, want));
            Assert.IsTrue(r.ok); Assert.AreEqual(1, e.In(o), "가진 장수까지만"); Assert.AreEqual(1, r.shortList.Count);
        }

        [Test]
        public void Screen_Taps_Add_Remove_Scope_Save_Back()
        {
            host = new GameObject("Host", typeof(RectTransform));
            var root = (RectTransform)host.transform; root.sizeDelta = new Vector2(1600, 720);
            var me = Me(); var ed = new DeckEditor(root, D);
            string act = null; ed.Act = s => act = s; string toast = null; ed.Toast = s => toast = s;
            ed.Show(new Vector2(1600, 720), me, F, null);
            Assert.IsTrue(ed.Open); StringAssert.Contains(D.CARDS[D.STARTER_DECKS[F].First().Key].name, ed.DeckText);
            var o = Outside();
            Assert.Contains(o, ed.VisibleIds);
            ed.ScrollTo(o); ed.Tap(ed.TilePlus(o)); Assert.IsNotNull(ed.Alarm, "가득 찬 덱에 + = 경보"); Assert.AreEqual(0, ed.E.In(o));
            var first = ed.E.DeckCards()[0].id;
            ed.ScrollTo(first); ed.Tap(ed.TileMinus(first)); Assert.AreEqual(D.STARTER_DECKS[F][first] - 1, ed.E.In(first));
            Assert.IsNotNull(me["drafts"][F], "고치면 초안");
            ed.ScrollTo(o); ed.Tap(ed.TilePlus(o)); Assert.AreEqual(1, ed.E.In(o));
            ed.Tap(ed.TileCenter(o)); ed.Tap(ed.TileCenter(o)); Assert.AreEqual(0, ed.E.In(o), "두 번 누르기: 가득이면 모두 빼기");
            ed.Tap(ed.TileCenter(o)); ed.ForceZoomNow(); Assert.AreEqual(o, ed.ZoomId, "한 번 누르기 = 크게 보기");
            ed.Tap(new Vector2(20, 700)); Assert.IsFalse(ed.ZoomOpen, "밖을 누르면 닫힘");
            ed.ScrollTo(o); ed.Tap(ed.TilePlus(o));
            ed.Tap(ed.ChipRect("scope", "deck").center); Assert.AreEqual("deck", ed.E.Scope);
            Assert.IsTrue(ed.VisibleIds.All(id => ed.E.In(id) > 0), "내 덱 쪽은 덱 카드만");
            ed.Tap(ed.ChipRect("scope", "pool").center);
            ed.Tap(ed.ChipRect("kind", "unit").center); Assert.AreEqual("unit", ed.E.Type);
            ed.Tap(ed.ButtonRect("save").center);
            Assert.IsFalse(ed.E.Dirty, "저장(서버 없이) = 기기 사본에"); StringAssert.Contains("저장", toast);
            Assert.AreEqual(1, (int)me["decks"][F]["cards"][o]); Assert.IsNull(me["drafts"][F]);
            ed.Tap(ed.ButtonRect("code").center); Assert.IsTrue(ed.CodeOpen);
            Assert.AreEqual(DeckEdit.Encode(D, F, ed.E.Cards), ed.CodeOutText);
            ed.Tap(ed.ButtonRect("back").center); Assert.IsTrue(ed.CodeOpen, "창이 떠 있으면 창 먼저");
            ed.CloseCode();
            ed.Tap(ed.ButtonRect("back").center); Assert.AreEqual("back", act);
            act = null; ed.Tap(ed.ButtonRect("play").center); Assert.AreEqual("play", act, "저장된 50장이면 대전");
        }

        [Test, Timeout(90000)]
        public void LocalServer_Draft_Save()
        {
            using (var srv = new NetTests.LocalServer())
            {
                var g = D.Manifest.groups[0];
                var n = new Net(new HttpTransport(), srv.Url);
                Assert.IsTrue(Sync(() => n.Hello()));
                var r = Sync(() => n.Register("덱조정시험", "longpassword1", new[] { g }, null, NetTests.Agree));
                Assert.IsTrue(r.ok, r.msg);
                var e = new DeckEdit(D, n.Me, g);
                Assert.AreEqual(D.RULES.deckSize, e.Count, "서버가 기본 덱을 줌"); Assert.IsFalse(e.Dirty);
                string a, l; bool w;
                var first = e.DeckCards()[0].id;
                Assert.IsTrue(e.Remove(first, out a, out w, out l));
                e.PutDraftLocal();
                n.Queue("setDraft", g, DeckEdit.Json(e.Cards), e.Name);
                Sync(() => n.Settle());
                Sync(() => n.Sync());
                var dr = n.Me["drafts"] as JObject;
                Assert.IsNotNull(dr != null ? dr[g] : null, "서버에 초안");
                Assert.AreEqual(D.RULES.deckSize - 1, ((JObject)dr[g]["cards"]).Properties().Sum(p => (int)p.Value));
                var bad = Sync(() => n.Run("saveDeck", g, DeckEdit.Json(e.Cards), e.Name));
                Assert.AreEqual(false, bad.Value<bool?>("ok"), "49장은 서버가 거절"); StringAssert.Contains("부족", bad.Value<string>("msg"));
                Assert.IsTrue(e.Add(first, 1, out a, out w, out l));
                e.Name = "유니티 조정실 덱";
                var ok = Sync(() => n.Run("saveDeck", g, DeckEdit.Json(e.Cards), e.Name));
                Assert.IsTrue(ok == null || ok.Value<bool?>("ok") != false, "saveDeck: " + ok);
                Assert.AreEqual("유니티 조정실 덱", (string)n.Me["decks"][g]["name"]);
                Assert.IsTrue(!(n.Me["drafts"] is JObject d2) || d2[g] == null, "저장하면 초안 지움");
                var back = new DeckEdit(D, n.Me, g);
                Assert.IsFalse(back.Dirty); Assert.IsTrue(back.CanPlay);
            }
        }
    }
}
