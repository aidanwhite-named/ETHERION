using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Etherion.Core.Data;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Etherion.Client.Tests
{
    // 6단계 Task 5: 상점 — 값 · 재고 표가 게임 js와 같은지(export_meta --check) · 구매 상태 · 판매 가능 장수 · 목록 거르기 · 확률 글 · 화면 누르기 · 로컬 서버 구매/판매
    public class ShopTests
    {
        static GameData D { get { return DataBundle.Shared; } }
        GameObject host;
        [TearDown] public void Down() { if (host != null) UnityEngine.Object.DestroyImmediate(host); }
        static T Sync<T>(Func<Task<T>> f) { return Task.Run(f).GetAwaiter().GetResult(); }

        static string F { get { return D.Manifest.groups[1]; } }
        static JObject Me(bool admin = false, int gold = 5000)
        {
            var col = new JObject(); var deck = new JObject();
            foreach (var kv in D.STARTER_DECKS[F]) { col[kv.Key] = kv.Value; deck[kv.Key] = kv.Value; }
            return new JObject
            {
                ["id"] = "가람", ["admin"] = admin, ["group"] = F, ["gold"] = gold,
                ["owned"] = new JObject { [F] = true }, ["collection"] = col,
                ["decks"] = new JObject { [F] = new JObject { ["name"] = "내 덱", ["cards"] = deck } },
            };
        }
        static ShopData S(JObject me, JObject stock = null) { return new ShopData(D, ShopMeta.Shared) { Me = me, Stock = stock ?? new JObject() }; }

        [Test, Timeout(60000)]
        public void Meta_Matches_Game_Js()
        {
            string root = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            string node = new[] { "/opt/homebrew/bin/node", "/usr/local/bin/node", "/usr/bin/node" }.FirstOrDefault(File.Exists) ?? "node";
            var p = Process.Start(new ProcessStartInfo(node, "\"" + Path.Combine(root, "tools", "unity", "export_meta.js") + "\" --check") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true, WorkingDirectory = root });
            string o = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd(); p.WaitForExit();
            Assert.AreEqual(0, p.ExitCode, o);
            var m = ShopMeta.Shared;
            Assert.AreEqual(D.CARD_LIST.Count, m.cards.Count, "카드마다 값");
            Assert.Greater(m.odds.Count, 0); Assert.IsTrue(m.odds.All(s => s.blocks.Count > 0));
            Assert.IsTrue(m.cards.Values.All(v => v.price > 0 && v.max >= 0));
        }

        [Test]
        public void BuyState_Sellable_Qty()
        {
            var me = Me(); var s = S(me);
            var inDeck = D.STARTER_DECKS[F].First(kv => s.Tradable(kv.Key)).Key;
            var b = s.BuyState(inDeck, false);
            Assert.AreEqual(s.Price(inDeck), b.price); Assert.AreEqual(D.STARTER_DECKS[F][inDeck], b.own);
            Assert.AreEqual(0, s.Sellable(inDeck), "덱에 든 만큼은 못 판다");
            var outside = CardFns.CardsOfGroup(D, F).First(c => !c.retired && string.IsNullOrEmpty(c.@base) && s.Tradable(c.id) && me["collection"][c.id] == null).id;
            me["collection"][outside] = 1;
            Assert.AreEqual(1, s.Sellable(outside));
            Assert.AreEqual((int)Math.Floor(s.Price(outside) * ShopMeta.Shared.sellRate), s.SellPrice(outside));
            Assert.AreEqual("구매", s.BuyState(outside, true).label); StringAssert.Contains("덱 초안", s.BuyState(outside, true).why);
            // 재고 0 · 지갑 부족 · 모두 보유
            var st = new JObject { [outside] = 0 }; s.Stock = st;
            Assert.AreEqual("품절", s.BuyState(outside, false).label); Assert.IsTrue(s.BuyState(outside, false).off);
            Assert.AreEqual(0, s.Qty(outside).Count);
            s.Stock = new JObject(); me["gold"] = 0;
            Assert.IsTrue(s.BuyState(outside, false).poor); StringAssert.Contains("부족", s.BuyState(outside, false).why);
            me["gold"] = 100000; me["collection"][outside] = s.Max(outside);
            Assert.AreEqual("모두 보유", s.BuyState(outside, false).label);
            me["collection"][outside] = 0;
            CollectionAssert.AreEqual(new[] { 1 }.Concat(s.Max(outside) >= 2 ? new[] { s.Max(outside) } : new int[0]).ToArray(), s.Qty(outside).ToArray(), "1장 · 최대 장수까지(단추 둘)");
            // 관리자: 무료 · 장수 무제한(재고만)
            var ad = S(Me(true, 0));
            Assert.IsFalse(ad.BuyState(outside, false).off); CollectionAssert.AreEqual(new[] { 1 }.Concat(ad.Max(outside) >= 2 ? new[] { ad.Max(outside) } : new int[0]).ToArray(), ad.Qty(outside).ToArray());
            // 강화 카드 · 사고팔 수 없는 등급
            var up = D.CARD_LIST.FirstOrDefault(c => !string.IsNullOrEmpty(c.@base));
            if (up != null) Assert.AreEqual(0, s.Sellable(up.id));
            var noTrade = D.CARD_LIST.FirstOrDefault(c => string.IsNullOrEmpty(c.@base) && !c.retired && !s.Tradable(c.id));
            if (noTrade != null) { Assert.IsTrue(s.BuyState(noTrade.id, false).noSale); Assert.AreEqual("구매 불가", s.BuyState(noTrade.id, false).label); }
            // 관리자가 정한 값 · 내림
            s.Cfg = new JObject { ["c"] = new JObject { [outside] = new JObject { ["price"] = 777, ["off"] = true } } };
            Assert.AreEqual(777, s.Price(outside)); Assert.AreEqual("off", s.State(outside, ShopData.NowMs));
            Assert.IsFalse(s.Cards(F, "all", 0, "", ShopData.NowMs).Any(c => c.id == outside), "내린 카드는 목록에 없음");
        }

        [Test]
        public void Cards_Filters_And_Order()
        {
            var s = S(Me()); long now = ShopData.NowMs;
            var all = s.Cards("root", "all", 0, "", now);
            Assert.AreEqual(D.CARD_LIST.Count(c => !c.retired && s.Open(string.IsNullOrEmpty(c.@base) ? c.id : c.@base, now)), all.Count);
            var g = s.Cards(F, "all", 0, "", now);
            Assert.IsTrue(g.All(c => c.group == F)); Assert.Greater(g.Count, 0);
            var fac = D.T.GROUPS[F].faction;
            Assert.IsTrue(s.Cards(fac, "all", 0, "", now).All(c => c.faction == fac));
            Assert.IsTrue(s.Cards(F, "unit", 0, "", now).All(c => c.type == "unit"));
            Assert.IsTrue(s.Cards(F, "spell", 0, "", now).All(c => c.type != "unit" && c.type != "item"));
            Assert.IsTrue(s.Cards(F, "upgrade", 0, "", now).All(c => !string.IsNullOrEmpty(c.@base)));
            Assert.IsTrue(s.Cards(F, "all", 3, "", now).All(c => c.lv == 3));
            var gn = s.GradeN(F, "all", 0, now);
            Assert.AreEqual(g.Count, gn.Values.Sum());
            foreach (var kv in gn) Assert.AreEqual(kv.Value, s.Cards(F, "all", 0, kv.Key, now).Count);
            // 단체 순 → 유닛 먼저
            var gi = D.Manifest.groups;
            for (int i = 1; i < all.Count; i++) Assert.LessOrEqual(gi.IndexOf(all[i - 1].group), gi.IndexOf(all[i].group));
            Assert.AreEqual("unit", g[0].type);
        }

        [Test]
        public void Odds_Text_Focus_First()
        {
            var m = ShopMeta.Shared;
            var open = m.odds.Where(x => x.open).ToList();
            var last = open[open.Count - 1];
            var t = OddsPanel.Build(m, last.key);
            int at = t.IndexOf(last.title, StringComparison.Ordinal);
            Assert.GreaterOrEqual(at, 0);
            foreach (var x in open) if (x != last) Assert.Greater(t.IndexOf(x.title, StringComparison.Ordinal), at, "고른 섹션이 맨 위");
            Assert.IsFalse(t.Contains("「") || t.Contains("undefined") || t.Contains("NaN"));
            StringAssert.Contains("<pos=", t);
        }

        [Test]
        public void Screen_Taps_Tree_Filters_Zoom_Odds()
        {
            host = new GameObject("Host", typeof(RectTransform));
            var root = (RectTransform)host.transform; root.sizeDelta = new Vector2(1600, 720);
            var me = Me(); var sh = new ShopScreen(root, D);
            string act = null; sh.Act = x => act = x; string toast = null; sh.Toast = x => toast = x;
            sh.Show(new Vector2(1600, 720), me, new JObject(), null, null, "root");
            Assert.IsTrue(sh.Open); StringAssert.Contains("모든 카드", sh.TitleText); StringAssert.Contains("5,000", sh.WalletText);
            var fac = D.T.GROUPS[F].faction;
            sh.Tap(sh.NodeRect(fac).center); Assert.AreEqual(fac, sh.NodeId); Assert.IsTrue(sh.OpenFac.Contains(fac));
            sh.Tap(sh.NodeRect(F).center); Assert.AreEqual(F, sh.NodeId); StringAssert.Contains(D.T.GROUPS[F].name, sh.TitleText);
            Assert.IsTrue(sh.Ids.All(id => D.CARDS[id].group == F));
            sh.Tap(sh.ChipRect("type", "unit").center); Assert.AreEqual("unit", sh.Type); Assert.IsTrue(sh.Ids.All(id => D.CARDS[id].type == "unit"));
            sh.Tap(sh.ChipRect("lv", "2").center); Assert.AreEqual(2, sh.Lv); Assert.IsTrue(sh.Ids.All(id => D.CARDS[id].lv == 2));
            sh.Tap(sh.ChipRect("lv", "0").center); sh.Tap(sh.ChipRect("type", "all").center);
            // 카드 누르기 = 크게 보기 → 덱 조정실에서 보기
            var id = sh.Ids[0];
            sh.ScrollTo(id); sh.Tap(sh.CardAt(id)); Assert.AreEqual(id, sh.ZoomId);
            Assert.Contains("close", sh.ZoomActs); Assert.Contains("editor", sh.ZoomActs);
            sh.Tap(new Vector2(20, 700)); Assert.IsFalse(sh.ZoomOpen, "밖을 누르면 닫힘");
            // 서버 없이 구매 = 알림만(보유 그대로)
            var buyable = sh.Ids.First(x => sh.S.Tradable(x) && !sh.S.BuyState(x, false).off);
            int had = sh.S.Owned(buyable);
            sh.ScrollTo(buyable); sh.Tap(sh.BuyAt(buyable));
            Assert.AreEqual(had, sh.S.Owned(buyable)); Assert.IsNotNull(toast);
            // 덱에 든 카드 판매 = 거절 알림
            var inDeck = sh.Ids.First(x => sh.S.DeckUse(x) > 0 && sh.S.Tradable(x));
            toast = null; sh.ScrollTo(inDeck); sh.Tap(sh.SellAt(inDeck)); StringAssert.Contains("덱에", toast);
            // 덱 길 · 확률 창 · 산 카드 덱에 넣기
            Assert.AreNotEqual(Rect.zero, sh.DeckLinkRect);
            sh.Tap(sh.DeckLinkRect.center); Assert.AreEqual("editor:" + F, act);
            sh.Tap(sh.OddsRect.center); Assert.IsTrue(sh.Odds.Open); StringAssert.Contains(ShopMeta.Shared.odds[0].title, sh.Odds.Text);
            sh.Odds.Tap(new Vector2(5, 700)); Assert.IsFalse(sh.Odds.Open);
            bool td = sh.ToDeck; sh.Tap(new Vector2(sh.DeckLinkRect.x - 200, sh.DeckLinkRect.center.y)); Assert.AreEqual(!td, sh.ToDeck);
            PlayerPrefs.SetInt(ShopScreen.PrefToDeck, td ? 1 : 0);
        }

        [Test, Timeout(90000)]
        public void LocalServer_Buy_Sell()
        {
            using (var srv = new NetTests.LocalServer())
            {
                var g = D.Manifest.groups[0];
                var n = new Net(new HttpTransport(), srv.Url);
                Assert.IsTrue(Sync(() => n.Hello()));
                var r = Sync(() => n.Register("상점시험", "longpassword1", new[] { g }, null, NetTests.Agree));
                Assert.IsTrue(r.ok, r.msg);
                var s = new ShopData(D, ShopMeta.Shared) { Me = n.Me, Stock = n.Stock, Cfg = n.Shop };
                long now = ShopData.NowMs;
                int gold0 = s.Gold;
                var id = s.Cards(g, "all", 0, "", now).Where(c => string.IsNullOrEmpty(c.@base) && s.Tradable(c.id) && s.Owned(c.id) == 0 && s.Price(c.id) <= gold0).OrderBy(c => s.Price(c.id)).First().id;
                int price = s.Price(id), left = s.StockLeft(id);
                Assert.Greater(left, 0);
                var b = Sync(() => n.Run("buyCard", id, 1, new JObject { ["toDeck"] = false })) as JObject;
                Assert.IsNotNull(b); Assert.AreEqual(true, b.Value<bool?>("ok"), "buyCard: " + b);
                Assert.AreEqual(price, b.Value<int>("price"), "기기가 그린 값 = 서버가 받은 값");
                s.Me = n.Me; s.Stock = n.Stock; if (n.Shop != null) s.Cfg = n.Shop;
                Assert.AreEqual(1, s.Owned(id)); Assert.AreEqual(gold0 - price, s.Gold); Assert.AreEqual(left - 1, s.StockLeft(id), "스냅샷 재고");
                StringAssert.Contains(D.CARDS[id].name, s.BuyMsg(id, b));
                Assert.AreEqual(1, s.Sellable(id));
                var sl = Sync(() => n.Run("sellCard", id)) as JObject;
                Assert.AreEqual(true, sl.Value<bool?>("ok"), "sellCard: " + sl);
                Assert.AreEqual(s.SellPrice(id), sl.Value<int>("price"), "기기가 그린 판매값 = 서버");
                s.Me = n.Me; s.Stock = n.Stock;
                Assert.AreEqual(0, s.Owned(id)); Assert.AreEqual(gold0 - price + s.SellPrice(id), s.Gold); Assert.AreEqual(left, s.StockLeft(id));
                // 덱에 든 카드는 서버도 판매 거절
                var inDeck = ((JObject)n.Me["decks"][g]["cards"]).Properties().Select(p => p.Name).First(x => s.Tradable(x));
                Assert.AreEqual(0, s.Sellable(inDeck));
                var no = Sync(() => n.Run("sellCard", inDeck)) as JObject;
                Assert.AreEqual(false, no.Value<bool?>("ok")); StringAssert.Contains("덱에", no.Value<string>("msg"));
                // 산 카드를 덱 초안에: 덱이 가득이라 보관함에만
                var id2 = s.Cards(g, "all", 0, "", now).Where(c => string.IsNullOrEmpty(c.@base) && s.Tradable(c.id) && s.Owned(c.id) == 0 && s.Price(c.id) <= s.Gold).OrderBy(c => s.Price(c.id)).First().id;
                var b2 = Sync(() => n.Run("buyCard", id2, 1, new JObject { ["toDeck"] = true })) as JObject;
                Assert.AreEqual(true, b2.Value<bool?>("ok"), "buyCard toDeck: " + b2);
                s.Me = n.Me;
                StringAssert.Contains("보관함에만", s.BuyMsg(id2, b2));
            }
        }
    }
}
