using System;
using System.Linq;
using Etherion.Core.Meta;
using Etherion.Core.Tests.Basics;
using Etherion.Parity;
using Xunit;
using Xunit.Abstractions;

namespace Etherion.Core.Tests.Meta
{
    // 서버 계획 Task 7~12 — 메타 규칙(Runtime/Meta)을 메타 정답(meta.jsonl.gz)과 견준다
    public class MetaParityTests
    {
        readonly ITestOutputHelper _out;
        public MetaParityTests(ITestOutputHelper o) { _out = o; }

        static readonly Lazy<MetaData> _md = new Lazy<MetaData>(() => new MetaData(TestData.Load()));

        GoldenMeta.Report Run(Func<string, bool> ported)
        {
            var rep = GoldenMeta.Run(_md.Value, MetaFeatures.Lines(MetaFeatures.GoldenFile), ported);
            _out.WriteLine(MetaFeatures.GoldenFile);
            _out.WriteLine(rep.ToString());
            return rep;
        }

        static void Check(GoldenMeta.Report rep, params string[] mustSee)
        {
            Assert.True(rep.FailCount == 0, rep.ToString());
            foreach (var fn in mustSee) Assert.True(rep.SameByFn.ContainsKey(fn), fn + " never compared:\n" + rep);
        }

        // Task 7: store.js 함수 줄
        [Fact]
        public void Meta_Store_MatchesGolden()
        {
            var rep = Run(MetaFeatures.Only(MetaFeatures.Store7));
            Check(rep, MetaFeatures.Store7.ToArray());
        }

        // Task 8: economy.js · level.js 함수 줄(addGold는 level.js가 감싼 뜻 — 경험치까지)
        [Fact]
        public void Meta_Economy_MatchesGolden()
        {
            var rep = Run(MetaFeatures.Only(MetaFeatures.Economy8));
            Check(rep, MetaFeatures.Economy8.ToArray());
        }

        // Task 8: level.js LEVEL 셈(표는 meta.json) — 경험치가 붙는 길은 addGold 정답 줄이 지킨다
        [Fact]
        public void Meta_Level_Table()
        {
            var md = _md.Value;
            Assert.Equal(99, md.LevelMax);
            Assert.Equal(1, Level.Of(md, 0));
            Assert.Equal(1, Level.Of(md, 179999));
            Assert.Equal(2, Level.Of(md, 180000));
            for (int L = 1; L <= md.LevelMax; L++) { Assert.Equal(L, Level.Of(md, md.LevelTable[L])); if (L > 1) Assert.Equal(L - 1, Level.Of(md, md.LevelTable[L] - 1)); }
            Assert.Equal(99, Level.Of(md, 1e12));
            Assert.Equal("{\"xp\":90000,\"lv\":1,\"top\":false,\"need\":180000,\"into\":90000,\"left\":90000,\"p\":0.5}", JsJson.Stringify(Level.Info(md, 90000.7)));
            Assert.True(Level.NoXp("판매 x") && Level.NoXp("거래 받음") && !Level.NoXp("구매 판매") && !Level.NoXp(""));
        }

        // Task 9: trade.js TradeLocal 서버 쪽(게시판 · 경매 · 맡김 · 기한 정산 · 실시간 거래 · 소식)
        [Fact]
        public void Meta_Trade_MatchesGolden()
        {
            var rep = Run(MetaFeatures.Only(MetaFeatures.Trade9));
            Check(rep, MetaFeatures.Trade9.ToArray());
        }

        // 옮긴 함수 전부(MetaApi.Functions) — 아직 안 옮긴 fn의 줄은 건너뛰고 수를 보고한다(Ported 틀)
        [Fact]
        public void Meta_PortedSet()
        {
            var rep = Run(MetaApi.Has);
            Assert.True(rep.FailCount == 0, rep.ToString());
            Assert.True(rep.Compared > 0);
            foreach (var fn in MetaApi.Functions) if (!MetaFeatures.NotCalledByRecorder.Contains(fn)) Assert.True(rep.SameByFn.ContainsKey(fn), fn + " is ported but never compared:\n" + rep);
        }

        // Task 10: rewards.js 판 길(시작 · 작은 게임 · 끝 — 검산 대기열 m.job · 온라인 맞물림 · 서버 판 · 시계 작업 · 하루 상한 · 덱 검사) · 수레바퀴
        [Fact]
        public void Meta_Rewards_MatchesGolden()
        {
            var set = new[] { "Store.matchStart", "Store.matchArcade", "Store.matchEnd", "Store.matchSettle", "Store.matchSrvEnd", "Store.matchSweep", "Store.wheelSpin" };
            Check(Run(MetaFeatures.Only(set)), set);
        }

        // Task 10: 순례 첫 승(pilgrimClaim — 날짜 열쇠 · 확률표 · pilPickCard)
        [Fact]
        public void Meta_Pilgrim_MatchesGolden()
        {
            Check(Run(MetaFeatures.Only(new[] { "Store.pilgrimClaim" })), "Store.pilgrimClaim");
        }

        // Task 10: 승화(fuseRare — rareFuseOdds 확률 · 운명의 구슬)
        [Fact]
        public void Meta_Fusion_MatchesGolden()
        {
            Check(Run(MetaFeatures.Only(new[] { "Store.fuseRare" })), "Store.fuseRare");
        }

        // Task 10: 원정 판 규칙(DRAGONS · VOID_SEAT — 검산 일의 rules) · _checkExp — 정답 줄은 matchEnd가 지키고, 여기는 규칙 표 자체
        [Fact]
        public void Meta_ExpeditionRules()
        {
            var md = _md.Value;
            var x = new MetaCtx(md, new Newtonsoft.Json.Linq.JObject(), () => 0, () => 0);
            Assert.Equal("{}", JsJson.Stringify(Store.RewardExpRule(x, null)));
            Assert.Equal("{\"defAll\":1,\"name\":\"대지\",\"text\":\"\",\"who\":\"\"}", JsJson.Stringify(Store.RewardExpRule(x, JsJson.Parse("{\"name\":\"대지\",\"defAll\":1}"))));
            Assert.Equal("{\"noSpell\":true,\"name\":\"\",\"text\":\"\",\"who\":\"\"}", JsJson.Stringify(Store.RewardExpRule(x, JsJson.Parse("{\"noSpell\":true}"))));
            Assert.Null(Store.RewardExpRule(x, JsJson.Parse("{\"lifeTide\":9,\"name\":\"?\"}")));
            Assert.Null(Store.RewardExpRule(x, JsJson.Parse("{\"defAll\":1,\"noHeal\":true}")));
        }

        // Task 10: rewardRid의 Number.prototype.toString(36)(V8 DoubleToRadixCString) — 값은 node로 뽑은 것
        [Fact]
        public void Meta_ToRadix36_MatchesV8()
        {
            Assert.Equal("0.i", Etherion.Core.Meta.Js.ToRadix(0.5, 36));
            Assert.Equal("0.3lllllllllm", Etherion.Core.Meta.Js.ToRadix(0.1, 36));
            Assert.Equal("0.4fzzzxjylrx", Etherion.Core.Meta.Js.ToRadix(0.123456789, 36));
            Assert.Equal("0.zzzzzzzzzza", Etherion.Core.Meta.Js.ToRadix(0.9999999999999999, 36));
            Assert.Equal("0.c", Etherion.Core.Meta.Js.ToRadix(1.0 / 3, 36));
            Assert.Equal("miqo5xc0", Etherion.Core.Meta.Js.ToRadix(1764806400000, 36));
            Assert.Equal("0.0001ogs5wo29m8", Etherion.Core.Meta.Js.ToRadix(0.000001, 36));
            Assert.Equal("0.0000020zd2w3ik9", Etherion.Core.Meta.Js.ToRadix(Math.Pow(2, -30), 36));
            // mulberry32(12345) 2000번의 (x).toString(36)을 ","로 이은 글의 SHA-1
            var r = new Etherion.Core.Rng.Mulberry32(12345);
            var parts = new string[2000];
            for (int i = 0; i < parts.Length; i++) parts[i] = Etherion.Core.Meta.Js.ToRadix(r.Next(), 36);
            Assert.Equal("0.z9q79vcb43", parts[0]);
            var sha = System.Security.Cryptography.SHA1.HashData(System.Text.Encoding.UTF8.GetBytes(string.Join(",", parts)));
            Assert.Equal("481af28266b693dd1ee28ebed9bde95cc12a35d3", Convert.ToHexString(sha).ToLowerInvariant());
        }

        // Task 11: quests.js 수첩 · 등급 · 초대(upgradeCard는 quests.js가 감싼 뜻)
        [Fact]
        public void Meta_Quests_MatchesGolden()
        {
            Check(Run(MetaFeatures.Only(MetaFeatures.Quests11)), MetaFeatures.Quests11.ToArray());
        }

        // Task 11: inviteParse의 글 꼴 · decodeURIComponent(잘못된 %는 null)
        [Fact]
        public void Meta_InviteParse_Shapes()
        {
            var x = new MetaCtx(_md.Value, new Newtonsoft.Json.Linq.JObject(), () => 0, () => 0);
            Func<string, string> p = s => JsJson.Stringify(Quests.InviteParse(x, s));
            Assert.Equal("{\"from\":\"친구\",\"group\":\"B1\"}", p("INV:친구:b1"));
            Assert.Equal("{\"from\":\"친구\",\"group\":\"G2\"}", p("https://x/?invite=%EC%B9%9C%EA%B5%AC.G2#a"));
            Assert.Equal("null", p("x?invite=%E0%A4%A"));
            Assert.Equal("{\"from\":\"ab\",\"group\":\"B1\"}", p("  ab.b1 "));
            Assert.Equal("{\"from\":\"a:b\",\"group\":\"B2\"}", p("inv:a:b:B2"));
            Assert.Equal("{\"from\":\"a\",\"group\":\"B1\"}", p("?invite=a.b1&invite=c.b2"));
            Assert.Equal("null", p(".B1"));
            Assert.Equal("null", p("a.ZZ"));
        }

        // Task 12 문턱: smoke 메타 묶음의 모든 fn이 옮겨졌다(건너뜀 0) · 모두 같다
        [Fact]
        public void Meta_AllPorted()
        {
            var rep = GoldenMeta.Run(_md.Value, MetaFeatures.Lines(MetaFeatures.SmokeFile), MetaApi.Has);
            _out.WriteLine(rep.ToString());
            Assert.True(rep.Skipped == 0 && rep.FailCount == 0 && rep.Compared > 0, rep.ToString());
        }

        [Fact]
        public void Meta_ApplyAfter_And_Fnv()
        {
            Assert.Equal(0x811c9dc5u, GoldenMeta.Fnv(""));
            var db = Newtonsoft.Json.Linq.JToken.Parse("{\"users\":{\"a\":{\"x\":1}},\"stock\":{}}");
            var after = (Newtonsoft.Json.Linq.JArray)JsJson.Parse("[[[\"users\",\"a\",\"x\"]],[[\"users\",\"b\"],{\"y\":2}],[[\"stock\",\"c\"],1]]");
            Assert.Equal("{\"users\":{\"a\":{},\"b\":{\"y\":2}},\"stock\":{\"c\":1}}", JsJson.Stringify(GoldenMeta.ApplyAfter(db, after)));
        }
    }
}
