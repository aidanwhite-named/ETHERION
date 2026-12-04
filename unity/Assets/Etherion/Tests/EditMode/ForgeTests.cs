using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Etherion.Core.Ai;
using Etherion.Core.Data;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Etherion.Client.Tests
{
    // 6단계 Task 6: 합성소 — 강화 · 승화 검사(재료 · 덱 보호 · 인장 · 구슬 · 이미 가짐) · 승화 확률이 게임 js와 같은지 · 고를 카드 순서 · 표식 · 화면 누르기 · 연출 · 로컬 서버 승화/강화
    public class ForgeTests
    {
        static GameData D { get { return DataBundle.Shared; } }
        static ShopMeta M { get { return ShopMeta.Shared; } }
        GameObject host;
        [TearDown] public void Down() { if (host != null) UnityEngine.Object.DestroyImmediate(host); }
        static T Sync<T>(Func<Task<T>> f) { return Task.Run(f).GetAwaiter().GetResult(); }

        static string F { get { return D.Manifest.groups[1]; } }
        static string UpBase { get { return CardFns.CardsOfGroup(D, F).First(c => !c.retired && string.IsNullOrEmpty(c.@base) && M.fuse.up.ContainsKey(c.id) && !D.CARDS[M.fuse.up[c.id]].retired).id; } }
        static string Unc { get { return CardFns.CardsOfGroup(D, F).First(c => !c.retired && string.IsNullOrEmpty(c.@base) && Grades.GradeOf(D, c) == M.fuse.from).id; } }
        static JObject Me(int seals = 3, int orbs = 0)
        {
            return new JObject
            {
                ["id"] = "가람", ["group"] = F, ["seals"] = seals, ["orbs"] = orbs,
                ["owned"] = new JObject { [F] = true }, ["collection"] = new JObject { [UpBase] = 3, [Unc] = 3 },
                ["decks"] = new JObject(),
            };
        }

        [Test]
        public void Upgrade_And_Fuse_Checks()
        {
            var me = Me(); var f = new ForgeData(D, M, me);
            string b = UpBase, up = f.UpOf(b);
            Assert.AreEqual("up", f.KindOf(b)); Assert.AreEqual("up", f.KindOf(up)); Assert.AreEqual(b, f.BaseOf(up));
            Assert.AreEqual("rare", f.KindOf(Unc));
            Assert.IsTrue(f.UpgradeCheck(up).ok);
            // 덱 · 초안에 든 장수는 재료가 아님(둘 중 많은 쪽)
            me["decks"][F] = new JObject { ["cards"] = new JObject { [b] = 1 } };
            me["drafts"] = new JObject { [F] = new JObject { ["cards"] = new JObject { [b] = 2 } } };
            Assert.AreEqual(1, f.Free(b));
            var ch = f.UpgradeCheck(up); Assert.IsFalse(ch.ok); StringAssert.Contains("덱 · 초안에 든 2장", ch.msg);
            me["decks"] = new JObject(); me.Remove("drafts");
            // 인장
            me["seals"] = 2; ch = f.UpgradeCheck(up); Assert.IsFalse(ch.ok); Assert.IsTrue(ch.seal); StringAssert.Contains("순례의 인장 3개", ch.msg);
            me["seals"] = 3;
            // 이미 가짐
            me["collection"][up] = CardFns.MaxCopiesOf(D, D.CARDS[up]);
            ch = f.UpgradeCheck(up); Assert.IsFalse(ch.ok); StringAssert.Contains("이미 가지고", ch.msg);
            Assert.IsNull(f.Badge(b), "다른 까닭이면 표식 없음"); Assert.IsNull(f.ButtonLabel(b));
            ((JObject)me["collection"]).Remove(up);
            // 승화 · 구슬
            Assert.IsTrue(f.FuseCheck(Unc, false).ok);
            var oc = f.FuseCheck(Unc, true); Assert.IsFalse(oc.ok); Assert.IsTrue(oc.needOrb);
            me["orbs"] = 1; Assert.IsTrue(f.FuseCheck(Unc, true).ok);
            Assert.IsFalse(f.FuseCheck(b, false).ok, "일반 카드는 승화 못 함");
            // 관리자 · 깃발 없음
            me["admin"] = true; Assert.IsFalse(f.UpgradeCheck(up).ok); Assert.IsNull(f.Badge(b)); me["admin"] = false;
            me["owned"] = new JObject(); StringAssert.Contains("깃발이 없습니다", f.FuseCheck(Unc, false).msg);
            me["owned"] = new JObject { [F] = true };
            // 표식 · 단추
            var bd = f.Badge(b); Assert.IsTrue(bd.HasValue); Assert.AreEqual(3, bd.Value.n); Assert.IsTrue(bd.Value.ready);
            StringAssert.Contains("업그레이드", f.ButtonLabel(b)); StringAssert.Contains("승화", f.ButtonLabel(Unc));
            me["collection"][Unc] = 1; Assert.AreEqual("합성소에서 보기", f.ButtonLabel(Unc)); Assert.AreEqual(1, f.Badge(Unc).Value.n);
        }

        [Test]
        public void Odds_Sum_Order_Orb()
        {
            var f = new ForgeData(D, M, Me(3, 1));
            var o = f.Odds(Unc, false);
            Assert.Greater(o.Count, 0); Assert.AreEqual(1, o.Sum(x => x.p), 1e-9);
            Assert.IsTrue(o.All(x => D.CARDS[x.id].group == F && Grades.GradeOf(D, D.CARDS[x.id]) == "rare"));
            for (int i = 1; i < o.Count; i++) Assert.GreaterOrEqual(o[i - 1].p, o[i].p);
            Assert.LessOrEqual(o.First().score, o.Last().score, "센 카드일수록 드묾");
            var ob = f.Odds(Unc, true);
            Assert.AreEqual(1, ob.Sum(x => x.p), 1e-9);
            double pu = ob.Where(x => x.grade == "unique").Sum(x => x.p);
            if (ob.Any(x => x.grade == "unique")) Assert.AreEqual(M.fuse.orbUnique, pu, 1e-9);
            // 다 가진 레어는 0
            var me = Me(); var first = o[0].id; me["collection"][first] = CardFns.MaxCopiesOf(D, D.CARDS[first]);
            var o2 = new ForgeData(D, M, me).Odds(Unc, false);
            Assert.AreEqual(0, o2.Find(x => x.id == first).p); Assert.IsTrue(o2.Find(x => x.id == first).full);
        }

        [Test, Timeout(60000)]
        public void Odds_Match_Game_Js()
        {
            string root = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            string node = new[] { "/opt/homebrew/bin/node", "/usr/local/bin/node", "/usr/bin/node" }.FirstOrDefault(File.Exists) ?? "node";
            var ids = D.Manifest.groups.Select(g => CardFns.CardsOfGroup(D, g).FirstOrDefault(c => !c.retired && string.IsNullOrEmpty(c.@base) && Grades.GradeOf(D, c) == M.fuse.from)).Where(c => c != null).Select(c => c.id).ToList();
            string js = Path.Combine(Path.GetTempPath(), "etherion-fuse-odds-" + Guid.NewGuid().ToString("N").Substring(0, 6) + ".js");
            File.WriteAllText(js, "const R=require(" + JsonConvertString(Path.Combine(root, "server", "rules.js")) + ").load();const vm=require('vm');const ids=" + new JArray(ids) + ";" +
                "const out={};for(const id of ids){out[id]={a:vm.runInContext(`rareFuseOdds(${JSON.stringify(id)},null,false)`,R.ctx).map(x=>[x.id,x.p]),b:vm.runInContext(`rareFuseOdds(${JSON.stringify(id)},null,true)`,R.ctx).map(x=>[x.id,x.p])};}console.log(JSON.stringify(out));");
            try
            {
                var p = Process.Start(new ProcessStartInfo(node, "\"" + js + "\"") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true, WorkingDirectory = root });
                string o = p.StandardOutput.ReadToEnd(), e = p.StandardError.ReadToEnd(); p.WaitForExit();
                Assert.AreEqual(0, p.ExitCode, e);
                var j = JObject.Parse(o.Trim().Split('\n').Last());
                var f = new ForgeData(D, M, null);
                foreach (var id in ids)
                    foreach (var (key, orb) in new[] { ("a", false), ("b", true) })
                    {
                        var mine = f.Odds(id, orb).ToDictionary(x => x.id, x => x.p);
                        var theirs = (JArray)j[id][key];
                        Assert.AreEqual(theirs.Count, mine.Count, id + " " + key);
                        foreach (JArray x in theirs) Assert.AreEqual((double)x[1], mine[(string)x[0]], 1e-12, id + " " + key + " " + x[0]);
                    }
            }
            finally { try { File.Delete(js); } catch (Exception) { } }
        }
        static string JsonConvertString(string s) { return new JValue(s).ToString(Newtonsoft.Json.Formatting.None); }

        [Test]
        public void Candidates_Order()
        {
            var me = Me(); var f = new ForgeData(D, M, me);
            var other = CardFns.CardsOfGroup(D, F).First(c => !c.retired && string.IsNullOrEmpty(c.@base) && M.fuse.up.ContainsKey(c.id) && c.id != UpBase).id;
            me["collection"][other] = 1;
            var list = f.Candidates("up");
            Assert.AreEqual(UpBase, list[0].c.id, "합칠 수 있는 것 먼저"); Assert.IsTrue(list[0].ch.ok);
            Assert.AreEqual(1, list.Find(x => x.c.id == other).free);
            Assert.IsTrue(list.All(x => f.KindOf(x.c.id) == "up"));
            Assert.IsTrue(f.Candidates("rare").All(x => Grades.GradeOf(D, x.c) == M.fuse.from));
        }

        [Test]
        public void Screen_Taps_Tabs_Pick_Orb_Odds_Close()
        {
            host = new GameObject("Host", typeof(RectTransform));
            var root = (RectTransform)host.transform; root.sizeDelta = new Vector2(1600, 720);
            var me = Me(3, 1); var fs = new ForgeScreen(root, D);
            string toast = null; fs.Toast = x => toast = x; System.Collections.Generic.HashSet<string> closed = null; fs.Closed = x => closed = x;
            fs.Show(new Vector2(1600, 720), me, null, UpBase);
            Assert.AreEqual("up", fs.Mode); Assert.AreEqual(UpBase, fs.Pick); Assert.IsTrue(fs.GoEnabled); StringAssert.Contains("되돌릴 수 없습니다", fs.MsgText);
            // 같은 카드를 다시 누르면 풀림 · 다시 고름
            fs.ScrollTo(UpBase); fs.Tap(fs.TileAt(UpBase)); Assert.IsNull(fs.Pick); Assert.IsFalse(fs.GoEnabled);
            fs.Tap(fs.TileAt(UpBase)); Assert.AreEqual(UpBase, fs.Pick);
            // 서버 없이 합성 = 알림만
            fs.Tap(fs.GoRect.center); StringAssert.Contains("서버", toast); Assert.AreEqual(0, fs.Changed.Count);
            // 승화 탭 · 구슬 · 확률
            fs.Tap(fs.TabRect("rare").center); Assert.AreEqual("rare", fs.Mode); Assert.IsNull(fs.Pick);
            Assert.Contains(Unc, fs.Ids);
            fs.Tap(fs.TileAt(Unc)); Assert.AreEqual(Unc, fs.Pick);
            fs.Tap(fs.OrbRect.center); Assert.IsTrue(fs.Orb);
            fs.Tap(fs.OddsRect.center); Assert.IsTrue(fs.OddsOpen); StringAssert.Contains(M.fuse.orbName, fs.OddsText);
            fs.Tap(new Vector2(30, 700)); Assert.IsFalse(fs.OddsOpen);
            fs.Tap(fs.ChipRect(F).center); Assert.AreEqual(F, fs.Group);
            // 연출: 누르면 결과, 한 번 더 = 끝
            bool after = false; var outId = new ForgeData(D, M, me).Odds(Unc, false)[0].id;
            fs.Fx.Play(new Vector2(1600, 720), Unc, outId, "rare", .2, 3, () => after = true);
            Assert.IsTrue(fs.Fx.Open); fs.Fx.Tick(.5f); Assert.IsFalse(fs.Fx.Finished);
            fs.Tap(new Vector2(800, 400)); Assert.IsTrue(fs.Fx.Finished); Assert.IsFalse(after);
            fs.Tap(new Vector2(800, 400)); Assert.IsFalse(fs.Fx.Open); Assert.IsTrue(after);
            // 닫기
            fs.Tap(fs.CloseRect.center); Assert.IsFalse(fs.Open); Assert.IsNotNull(closed); Assert.AreEqual(0, closed.Count);
        }

        [Test, Timeout(120000)]
        public void LocalServer_Fuse_And_Upgrade()
        {
            using (var srv = new NetTests.LocalServer())
            {
                var g = D.Manifest.groups[0];
                var n = new Net(new HttpTransport(), srv.Url);
                Assert.IsTrue(Sync(() => n.Hello()));
                var r = Sync(() => n.Register("합성시험", "longpassword1", new[] { g }, null, NetTests.Agree));
                Assert.IsTrue(r.ok, r.msg);
                var s = new ShopData(D, M) { Me = n.Me, Stock = n.Stock, Cfg = n.Shop };
                var f = new ForgeData(D, M, n.Me);
                long now = ShopData.NowMs;
                // 새 모험가도 카드를 꽤 가지고 시작한다: 재료가 3장 모자라지 않게 더 살 수 있는 카드(쓸 수 있는 장수 + 살 장수 = 3, 보유가 최대를 넘지 않음)
                int Need(string id) { return 3 - f.Free(id); }
                string Pick(Func<CardDef, bool> want) { return s.Cards(g, "all", 0, "", now).Where(c => string.IsNullOrEmpty(c.@base) && s.Tradable(c.id) && Need(c.id) > 0 && f.Have(c.id) + Need(c.id) <= CardFns.MaxCopiesOf(D, c) && want(c)).OrderBy(c => s.Price(c.id)).First().id; }
                // 승화: 고급 3장을 사서 → 레어 1장
                var unc = Pick(c => Grades.GradeOf(D, c) == M.fuse.from); int k1 = Need(unc), had = f.Have(unc);
                var b = Sync(() => n.Run("buyCard", unc, k1, new JObject { ["toDeck"] = false })) as JObject;
                Assert.AreEqual(true, b.Value<bool?>("ok"), "buy: " + b); Assert.AreEqual(k1, b.Value<int>("n"));
                f.Me = n.Me;
                var ch = f.FuseCheck(unc, false); Assert.IsTrue(ch.ok, ch.msg);
                var pool = ch.odds.Where(x => x.w > 0).Select(x => x.id).ToList();
                var fr = Sync(() => n.Run("fuseRare", unc, false)) as JObject;
                Assert.AreEqual(true, fr.Value<bool?>("ok"), "fuseRare: " + fr);
                var got = fr.Value<string>("got"); Assert.Contains(got, pool, "기기가 보여 준 확률표 안의 카드");
                f.Me = n.Me;
                Assert.AreEqual(had + k1 - 3, f.Have(unc)); Assert.GreaterOrEqual(f.Have(got), 1);
                Assert.AreEqual(ch.odds.Find(x => x.id == got).p, fr.Value<double>("p"), 1e-9, "확률도 같음");
                // 강화: 새 모험가는 강화 재료(일반 카드)가 기본 덱에 들어 있어 쓸 수 없다 — 서버와 기기가 같은 까닭 · 같은 글로 거절
                s.Me = n.Me; f.Me = n.Me;
                var com = D.CARD_LIST.FirstOrDefault(c => c.group == g && f.UpOf(c.id) != null && f.KindOf(c.id) == "up" && f.Have(c.id) > 0 && f.Have(f.UpOf(c.id)) == 0);
                Assert.IsNotNull(com, "강화 재료");
                var uc = f.UpgradeCheck(f.UpOf(com.id)); Assert.IsFalse(uc.ok);
                var nu = Sync(() => n.Run("upgradeCard", f.UpOf(com.id))) as JObject;
                Assert.AreEqual(false, nu.Value<bool?>("ok")); Assert.AreEqual(uc.msg.Replace("“", "「").Replace("”", "」"), nu.Value<string>("msg"));
                // 구슬이 없으면 서버도 거절
                int k2 = Need(unc);
                var b2 = f.Have(unc) + k2 <= CardFns.MaxCopiesOf(D, D.CARDS[unc]) ? Sync(() => n.Run("buyCard", unc, k2, new JObject { ["toDeck"] = false })) as JObject : null;
                if (b2 != null && b2.Value<bool?>("ok") == true && b2.Value<int>("n") == k2)
                {
                    f.Me = n.Me; Assert.IsTrue(f.FuseCheck(unc, true).needOrb);
                    var no = Sync(() => n.Run("fuseRare", unc, true)) as JObject;
                    Assert.AreEqual(false, no.Value<bool?>("ok")); StringAssert.Contains(M.fuse.orbName, no.Value<string>("msg"));
                }
            }
        }
    }
}
