using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using Etherion.Core.Ai;
using Etherion.Core.Combat;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Etherion.Core.State;
using Etherion.Core.Tests.Basics;
using Newtonsoft.Json.Linq;
using Xunit;

namespace Etherion.Core.Tests.Legacy
{
    // 옛 규칙 시험(tools/*/test.js)의 `ok(cond, msg)` 대역과 tools/goblin/test.js의 side · prep · fight.
    // 시험 클래스마다 [Fact] 하나가 LegacyKit.Run(이름, () => { ... })로 감싸고 줄마다 Ok(조건, 메시지) · Skip(메시지, 까닭)을 부른다.
    //   - Ok가 거짓이어도 바로 던지지 않고 모아서 Run 끝에 한꺼번에 실패로 알린다(옛 시험이 "✗ 메시지"를 모아 찍던 것과 같다).
    //   - Skip은 옮길 수 없는 검사를 같은 자리에 적어 두기만 한다. 통과로 세지 않는다(Passed에 안 들어감).
    //   - 호출 자리 수는 Legacy_AssertCountsMatch가 tools/oracle/legacy_counts.json과 맞춘다(Ok( + Skip( — `using static`으로 맨 이름만 쓴다).
    public static class LegacyKit
    {
        sealed class Session
        {
            public string name;
            public int passed;
            public readonly List<string> fails = new List<string>(), skips = new List<string>();
            public int uidn = 1000;      // JS 시험의 var UIDN = 1000 (mk가 ++UIDN)
            public int tu = 7000000;     // JS 시험의 var TU=7e6 (side가 uid를 ++TU로 준다)
            public GameData d;           // 이 시험이 고친 데이터(UseData) — 없으면 나눠 쓰는 읽기 전용 데이터
        }

        [ThreadStatic] static Session cur;

        // 시험 이름 → Skip한 검사들(메시지 · 까닭). 요약용 — 통과 수에는 들어가지 않는다
        public static readonly ConcurrentDictionary<string, List<string>> SkipLog = new ConcurrentDictionary<string, List<string>>();

        // 읽기 전용 카드 데이터(시험끼리 나눠 쓴다 — 정의는 고치지 않는다)
        public static GameData D { get { return cur != null && cur.d != null ? cur.d : TestData.Load(); } }

        // JS 시험이 CARDS를 직접 고치던 자리(CARDS["T-3AB"] = … 따위): 파일 하나(rel = "cards/A3.json")의 JSON을 고쳐 읽은 새 데이터.
        // addedCards = 카드를 더했다면 그 수(manifest totalCount에 더한다 — 더한 카드는 active:false로 둔다). 나눠 쓰는 데이터는 건드리지 않는다
        public static GameData DataWith(string rel, Action<JObject> edit, int addedCards = 0)
        {
            return GameData.Load(f =>
            {
                var text = TestData.Read(f);
                if (f == rel) { var o = JObject.Parse(text); edit(o); return o.ToString(Newtonsoft.Json.Formatting.None); }
                if (f == "manifest.json" && addedCards != 0) { var o = JObject.Parse(text); o["totalCount"] = (int)o["totalCount"] + addedCards; return o.ToString(Newtonsoft.Json.Formatting.None); }
                return text;
            });
        }

        // 이 시험이 끝날 때까지 D를 고친 데이터로
        public static void UseData(GameData d) { if (cur == null) throw new InvalidOperationException("LegacyKit.UseData는 LegacyKit.Run 안에서만"); cur.d = d; }

        // JS truthy — 숫자 · 참 거짓을 함께 가진 값(gift · item의 magic · shred · ranged · crit)
        public static bool T(JsNumBool v) { return v.Truthy; }

        // JS Object.keys(CARDS).map(id => CARDS[id]) — 데이터 차례
        public static IEnumerable<CardDef> AllCards { get { return D.CARDS.Select(kv => kv.Value); } }

        // JS CARDS[id]
        public static CardDef Card(string id) { return D.CARDS[id]; }

        // JS gradeOf(id 또는 카드) — grades.js
        public static string Grade(string id) { return Grades.GradeOf(D, D.CARDS[id]); }
        public static string Grade(CardDef c) { return Grades.GradeOf(D, c); }

        // JS RETIRED_CARDS[id] (참인 글이 있나)
        public static bool Retired(string id) { string r; return D.T.RETIRED_CARDS.TryGetValue(id, out r) && !string.IsNullOrEmpty(r); }

        public static void Run(string name, Action body)
        {
            var s = new Session { name = name };
            cur = s;
            try { body(); }
            catch (Exception e) { s.fails.Add("예외: " + e); }
            finally { cur = null; }
            SkipLog[name] = s.skips;
            Assert.True(s.fails.Count == 0, name + ": " + s.fails.Count + " 실패 (통과 " + s.passed + ")\n" + string.Join("\n", s.fails.Select(f => "✗ " + f)));
        }

        public static void Ok(bool cond, string msg)
        {
            var s = cur ?? throw new InvalidOperationException("LegacyKit.Ok는 LegacyKit.Run 안에서만");
            if (cond) s.passed++; else s.fails.Add(msg);
        }

        // 옮길 수 없는 검사: JS 메시지 그대로 + 까닭 갈래(screen · source-text · economy · not-in-core: 표)
        public static void Skip(string msg, string reason)
        {
            var s = cur ?? throw new InvalidOperationException("LegacyKit.Skip은 LegacyKit.Run 안에서만");
            s.skips.Add(msg + " — " + reason);
        }

        // 칸 하나: 카드 id + (유닛에 끼운) 아이템 id
        public sealed class Slot { public string id, item; }
        public static Slot With(string id, string item) { return new Slot { id = id, item = item }; }

        // JS side(idx, ids, life): ids의 원소는 카드 id · null(빈 칸) · { id, item }
        public static Player Side(int idx, string[] ids, int life = 40) { return Side(idx, ids.Cast<object>().ToArray(), life); }

        public static Player Side(int idx, object[] ids, int life = 40)
        {
            var s = cur ?? throw new InvalidOperationException("LegacyKit.Side는 LegacyKit.Run 안에서만");
            var f = new List<CardInst>();
            foreach (var x in ids)
            {
                if (x == null) { f.Add(null); continue; }
                var o = x as Slot ?? new Slot { id = (string)x };
                var it = new CardInst { uid = ++s.tu, id = o.id };
                it.item = o.item != null ? JsNullable<ItemInst>.Of(new ItemInst { id = o.item, coins = new List<CoinState>() }) : JsNullable<ItemInst>.Null;
                f.Add(it);
            }
            while (f.Count < D.RULES.slots) f.Add(null);
            return new Player { idx = idx, name = "P" + idx, life = life, crystals = new List<string>(), burn = new List<string>(), reload = 0, bonus = 0, field = f };
        }

        // JS mk(id, o): { uid: ++UIDN, id, item: null, summoned: 0 } + init(Object.assign) → 유닛이면 resetTurn
        public static CardInst Mk(string id, Action<CardInst> init = null)
        {
            var s = cur ?? throw new InvalidOperationException("LegacyKit.Mk는 LegacyKit.Run 안에서만");
            var it = new CardInst { uid = ++s.uidn, id = id, item = JsNullable<ItemInst>.Null, summoned = 0 };
            if (init != null) init(it);
            if (Engine.IsUnit(D, it)) Engine.ResetTurn(D, it, false, null);
            return it;
        }

        // JS side(idx, ids) (UIDN 꼴, 생명 30): 원소는 카드 id(→ Mk) · CardInst(그대로) · null
        public static Player FSide(int idx, params object[] ids)
        {
            var f = new List<CardInst>();
            foreach (var x in ids) f.Add(x == null ? null : x as CardInst ?? Mk((string)x));
            while (f.Count < D.RULES.slots) f.Add(null);
            return new Player { idx = idx, name = "P" + idx, life = 30, crystals = new List<string>(), burn = new List<string>(), reload = 0, bonus = 0, field = f };
        }

        // JS prep(P): 전장의 유닛마다 resetTurn
        public static void Prep(Player[] P)
        {
            foreach (var p in P) foreach (var it in p.field) if (it != null && Engine.IsUnit(D, it)) Engine.ResetTurn(D, it, false, null);
        }

        // JS ctx(P, ai, turn, [], { seed }) — 기록을 늘 남긴다. seed가 없으면 판 난수는 고정 시드의 mulberry32
        public static CombatCtx Ctx(Player[] P, int ai, int turn, int? seed = null, List<Step> rec = null)
        {
            return Engine.Ctx(D, P, ai, turn, rec ?? new List<Step>(), new CtxOpts { seed = seed, gameRand = Engine.Mulberry32Of(1) });
        }

        // JS fight(P, ai, turn, seed): prep → ctx → runCombatCore
        public static CombatCtx Fight(GameData D, Player[] P, int ai, int turn = 1, int seed = 7)
        {
            Prep(P);
            var X = Engine.Ctx(D, P, ai, turn, new List<Step>(), new CtxOpts { seed = seed, gameRand = Engine.Mulberry32Of(1) });
            Engine.RunCombatCore(X);
            return X;
        }

        public static CombatCtx Fight(Player[] P, int ai, int turn = 1, int seed = 7) { return Fight(D, P, ai, turn, seed); }
    }
}
