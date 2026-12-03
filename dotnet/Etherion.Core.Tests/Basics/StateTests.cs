using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Etherion.Core.Canonical;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Etherion.Core.State;
using Etherion.Parity;
using Xunit;

namespace Etherion.Core.Tests.Basics
{
    public class StateTests
    {
        static string Golden(params string[] rel) { return Path.Combine(RepoPaths.Root, "tools", "oracle", "golden", Path.Combine(rel)); }

        // ---------- fields.json 열쇠 → 상태 클래스 필드 ----------

        // fields.json 종류(머리) → 클래스. step · fx · snap*는 전투 기록(Task 7)이라 보지 않는다.
        static readonly Dictionary<string, Type> Roots = new Dictionary<string, Type>
        {
            { "state", typeof(Match) }, { "player", typeof(Player) }, { "combatPlayer", typeof(Player) },
            { "inst", typeof(CardInst) }, { "item", typeof(ItemInst) }, { "t", typeof(UnitTurn) }, { "keep", typeof(Keep) },
        };

        [Fact]
        public void StateModel_CoversAllGoldenKeys()
        {
            var full = (OrderedMap<string, object>)StrictJson.Parse(File.ReadAllText(Golden("fields.json")));
            var smoke = (OrderedMap<string, object>)StrictJson.Parse(File.ReadAllText(Golden("smoke", "fields.json")));
            // smoke ⊆ full (열쇠 · 값 종류)
            foreach (var cat in smoke)
            {
                Assert.True(full.ContainsKey(cat.Key), "full fields.json lacks category " + cat.Key);
                var fc = (OrderedMap<string, object>)full[cat.Key];
                foreach (var k in (OrderedMap<string, object>)cat.Value)
                {
                    Assert.True(fc.ContainsKey(k.Key), "full fields.json lacks " + cat.Key + "." + k.Key);
                    var st = Types(k.Value, "types"); var ft = Types(fc[k.Key], "types");
                    Assert.True(st.All(ft.Contains), cat.Key + "." + k.Key + " smoke types not in full");
                }
            }
            var problems = new List<string>();
            int cats = 0, keys = 0;
            foreach (var cat in full)
            {
                var head = cat.Key.Split('.')[0];
                if (!Roots.ContainsKey(head)) continue;
                cats++;
                Type owner;
                try { owner = Resolve(cat.Key); }
                catch (Exception e) { problems.Add(cat.Key + ": " + e.Message); continue; }
                var entries = (OrderedMap<string, object>)cat.Value;
                double maxN = entries.Max(kv => (double)((OrderedMap<string, object>)kv.Value)["n"]);
                foreach (var kv in entries)
                {
                    keys++;
                    var info = (OrderedMap<string, object>)kv.Value;
                    var types = Types(info, "types"); var elems = Types(info, "elems");
                    bool optional = (double)info["n"] < maxN;
                    Type ft;
                    var map = MapValueType(owner);
                    if (map != null) ft = map;   // JS 사전(열쇠가 자유로운 객체) — 값 형만 본다
                    else
                    {
                        var f = owner.GetField(kv.Key, BindingFlags.Public | BindingFlags.Instance);
                        if (f == null) { problems.Add(cat.Key + "." + kv.Key + ": no field on " + owner.Name); continue; }
                        ft = f.FieldType;
                        if (optional && !CanBeAbsent(ft)) problems.Add(cat.Key + "." + kv.Key + ": sometimes absent but " + Name(ft) + " cannot be absent");
                    }
                    var why = Compatible(ft, types, elems);
                    if (why != null) problems.Add(cat.Key + "." + kv.Key + " " + string.Join("|", types) + ": " + why);
                }
            }
            Assert.True(problems.Count == 0, string.Join("\n", problems));
            Assert.True(cats >= 30 && keys >= 200, "checked " + cats + " categories, " + keys + " keys");
        }

        static List<string> Types(object info, string k)
        {
            var o = (OrderedMap<string, object>)info;
            return o.ContainsKey(k) ? ((List<object>)o[k]).Cast<string>().ToList() : new List<string>();
        }

        static Type Resolve(string cat)
        {
            var parts = cat.Split('.');
            var ty = Roots[parts[0]];
            for (int i = 1; i < parts.Length; i++)
            {
                var p = parts[i]; bool arr = p.EndsWith("[]"); var name = arr ? p.Substring(0, p.Length - 2) : p;
                var mv = MapValueType(ty);
                if (mv != null) ty = mv;
                else
                {
                    var f = ty.GetField(name, BindingFlags.Public | BindingFlags.Instance);
                    if (f == null) throw new Exception("no field '" + name + "' on " + ty.Name);
                    ty = f.FieldType;
                }
                ty = Unwrap(ty);
                if (arr) ty = Unwrap(ElemType(ty) ?? throw new Exception(name + " is not a list on the model"));
            }
            return Unwrap(ty);
        }

        static Type Unwrap(Type t)
        {
            if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(JsNullable<>)) t = t.GetGenericArguments()[0];
            return Nullable.GetUnderlyingType(t) ?? t;
        }
        static bool IsJsNullable(Type t) { return t.IsGenericType && t.GetGenericTypeDefinition() == typeof(JsNullable<>); }
        static Type ElemType(Type t)
        {
            if (t.IsArray) return t.GetElementType();
            if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(List<>)) return t.GetGenericArguments()[0];
            return null;
        }
        static Type MapValueType(Type t)
        {
            t = Unwrap(t);
            if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(OrderedMap<,>)) return t.GetGenericArguments()[1];
            return null;
        }
        static bool CanBeAbsent(Type t) { return !t.IsValueType || Nullable.GetUnderlyingType(t) != null || IsJsNullable(t); }
        static string Name(Type t) { return t.IsGenericType ? t.Name + "<" + string.Join(",", t.GetGenericArguments().Select(Name)) + ">" : t.Name; }

        // fields.json의 값 종류를 담을 수 있는 형인가. null이 있으면 JsNullable<>(없음 · null을 가른다).
        static string Compatible(Type ft, List<string> types, List<string> elems)
        {
            if (types.Contains("null") && !IsJsNullable(ft)) return "has null but field is " + Name(ft) + " (needs JsNullable<>)";
            var inner = Unwrap(ft);
            foreach (var ty in types)
            {
                if (ty == "null") continue;
                if (!Accepts(inner, ty)) return Name(ft) + " cannot hold " + ty;
            }
            if (types.Contains("arr"))
            {
                var et = ElemType(inner);
                foreach (var e in elems)
                {
                    if (e == "null") { if (et.IsValueType && Nullable.GetUnderlyingType(et) == null && !IsJsNullable(et)) return "list " + Name(et) + " cannot hold null"; continue; }
                    if (!Accepts(Unwrap(et), e)) return "list " + Name(et) + " cannot hold " + e;
                }
            }
            return null;
        }

        static bool Accepts(Type t, string ty)
        {
            switch (ty)
            {
                case "int": return t == typeof(int) || t == typeof(long) || t == typeof(double) || t == typeof(JsNumBool);
                case "num": return t == typeof(double) || t == typeof(JsNumBool);
                case "bool": return t == typeof(bool) || t == typeof(JsNumBool) || t == typeof(JsBoolStr);
                case "str": return t == typeof(string) || t == typeof(JsBoolStr);
                case "arr": return ElemType(t) != null;
                case "obj": return MapValueType(t) != null || (t.IsClass && typeof(ICanon).IsAssignableFrom(t));
                default: return false;
            }
        }

        // ---------- 손으로 쓴 state: 큰 묶음에만 나온 열쇠 · int|null · 없음/null ----------

        // 큰 묶음(fields.json 전체)에만 나온 열쇠와 형(keep.ember int|null · t.killer int|null · inst.from int|null · t.look null|str …)을
        // smoke로는 되돌려 보지 못하므로 여기서 한 번씩 담는다. 차례는 일부러 섞었다(canon이 정렬한다).
        public const string HandState = @"{
 ""turn"":3, ""attacker"":1, ""phase"":""defPrep"", ""uid"":40,
 ""players"":[
  {""idx"":0, ""name"":""P0"", ""group"":""A2"", ""faction"":""arcane"", ""isAI"":false, ""ai"":null, ""deck"":[""A2-27""],
   ""hand"":[{""uid"":1,""id"":""A2-29""}, {""uid"":2,""id"":""A2-21"",""hc"":{""plague"":1,""fear"":2}}],
   ""field"":[
    {""uid"":3, ""id"":""A2-04"", ""summoned"":1, ""from"":1, ""tokTemp"":true, ""phantom"":false,
     ""item"":{""id"":""IA2-1"",""equipped"":2,""from"":1,""coins"":[{""g"":0,""heads"":null,""src"":""item"",""st"":""a"",""v"":1}]},
     ""mod"":{""h"":1,""a"":-1}, ""modBy"":[{""src"":""X"",""ch"":{""h"":1,""a"":-1}}],
     ""t"":{""a"":2,""d"":1,""h"":3,""rb"":{""a"":2,""d"":1,""h"":3},""cb"":{""a"":0,""d"":0,""h"":0},""dmg"":0,""alive"":true,""shield"":""half"",
      ""sroll"":{""h"":true,""n"":""c3:3""},""ward"":0,""wardUsed"":false,""wardP"":[],""thornsP"":[1],""thorns"":1,""taunt"":false,""lock"":false,
      ""rest"":false,""thrown"":false,""noCoin"":false,
      ""coins"":[{""g"":0,""heads"":true,""src"":""card"",""st"":""a"",""v"":1,""p"":0.25,""clean"":true,""fate"":false,""jam"":false},
                 {""g"":1,""heads"":false,""src"":""card"",""st"":""d"",""v"":1,""p"":1}],
      ""floor"":{""a"":{""hi"":null,""lo"":null,""m"":""L"",""v"":2,""tmp"":true},""d"":{""hi"":3,""lo"":1,""m"":""U"",""v"":1,""tmp"":false},
                 ""h"":{""hi"":null,""lo"":null,""m"":""D"",""v"":3,""tmp"":true}},
      ""au"":{""a"":1,""d"":1,""amp"":1,""calm"":1,""magic"":1,""thorns"":1,""ward"":1,""leech"":true,""src"":[""B1"",""calm""],
              ""by"":[{""u"":9,""g"":""B1"",""n"":""포격"",""e"":{""a"":1,""d"":1,""amp"":1,""calm"":1,""magic"":1,""thorns"":1,""ward"":1,""leech"":true}}]},
      ""gx"":{""ranged"":true,""amp"":1,""chain"":1,""crit"":1,""farmor"":2,""heal"":1,""leech"":1,""magic"":true,""purify"":true,""regen"":1,""shred"":1},
      ""blood"":[{""u"":3,""n"":""A2-04"",""a"":null},{""u"":7,""n"":""B1-01"",""a"":2}],
      ""killer"":7,""killCtr"":true,""killVia"":""spell"",""look"":""TK-ICON"",""marked"":true,""ovl"":2,""redeemed"":""x"",""uDone"":true,
      ""mind"":""그림자 강탈"",""off"":[""보호막""],""sac"":[1,2],""sap"":1,""stolen"":false,""tide"":""in"",""zap"":true,""jam"":true,""noBleed"":true,
      ""regenHold"":true,""bledOut"":false,""bleed"":2,""bleedBy"":4,""calmT"":3,""coinDeath"":false,""cursed"":{""fear"":2,""plague"":true},
      ""endure"":true,""fate"":true,
      ""keep"":{""blood"":{""turn"":4,""v"":[{""a"":2,""n"":""B1-01""}]},""born"":1,""bow"":true,""brand"":false,
                ""burns"":[{""by"":null,""n"":1,""t"":2},{""by"":4,""n"":2,""t"":3}],""charge"":2,
                ""curse"":{""plague"":[{""by"":null,""n"":1,""t"":-1}],""fear"":[{""by"":3,""n"":2,""t"":2}]},
                ""ember"":3,""emberT"":2,""expire"":5,""eyeH"":true,""eyeT"":3,""face"":3,""fuse"":4,""grow"":{""h"":1,""a"":2},""hcIn"":true,
                ""judgeT"":2,""mana"":1,""rev"":""B1-01"",""rooted"":true,""sang"":1,""scorch"":2,""scorchBy"":4,""scorchT"":null,""scrap"":1,""seed"":3,
                ""shock"":{""n"":1,""turn"":4},""soulT"":2,""tb"":true,""tideT"":2,""wingN"":1,""wingT"":2}}},
    null,
    {""uid"":4, ""id"":""A2-09"", ""item"":null, ""summoned"":2, ""from"":null,
     ""t"":{""a"":1,""d"":0,""h"":2,""rb"":{""a"":1,""d"":0,""h"":2},""cb"":{""a"":0,""d"":0,""h"":0},""dmg"":1,""alive"":false,""shield"":false,
      ""sroll"":null,""ward"":0,""wardUsed"":false,""wardP"":[],""thornsP"":[],""thorns"":0,""taunt"":false,""lock"":false,""rest"":false,
      ""thrown"":false,""noCoin"":true,""coins"":[],""floor"":{},""au"":null,""gx"":null,""off"":null,""killer"":null,""look"":null,""mind"":true,
      ""keep"":{""ember"":null,""curse"":null,""scorchT"":5}}},
    null, null],
   ""burn"":[], ""fell"":[], ""crystals"":[""A2-03""], ""back"":[""A2-11""], ""gain"":[""A2-05""], ""life"":40, ""made"":1, ""crysBank"":1,
   ""spent"":0, ""reload"":0, ""reloadNow"":0, ""bonus"":0, ""bonusNow"":0, ""rec"":null, ""light"":3, ""committed"":true, ""shuffled"":false, ""upkeepNow"":1},
  {""idx"":1, ""name"":""P1"", ""life"":30, ""reload"":0, ""bonus"":0, ""field"":[null,null,null,null,null], ""burn"":[], ""crystals"":[]}
 ]}";

        static string CanonOf(string json) { return Canon.WriteValue(StrictJson.Parse(json)); }
        static Match ReadHand() { return StateJson.ReadMatchState(CanonOf(HandState), TestData.Load()); }

        [Fact]
        public void Canon_RoundTrip_HandStates()
        {
            var want = CanonOf(HandState);
            var m = StateJson.ReadMatchState(want, TestData.Load());
            Assert.Equal(want, Canon.Write(m));
            Assert.Equal(want, Canon.Write(m.Clone()));
            // 같은 글을 정렬 안 된 차례로 줘도 같은 모델
            Assert.Equal(want, Canon.Write(StateJson.ReadMatchState(HandState, TestData.Load())));

            var p0 = m.players[0]; var u3 = p0.field[0]; var u4 = p0.field[2];
            Assert.Equal(7, u3.t.killer.Value); Assert.True(u4.t.killer.IsNull); Assert.True(p0.hand[0].from.IsUndefined);
            Assert.Equal(1, u3.from.Value); Assert.True(u4.from.IsNull);
            Assert.Equal(3, u3.t.keep.ember.Value); Assert.True(u4.t.keep.ember.IsNull);
            Assert.True(u3.t.keep.scorchT.IsNull); Assert.Equal(5, u4.t.keep.scorchT.Value);
            Assert.Equal("TK-ICON", u3.t.look.Value); Assert.True(u4.t.look.IsNull);
            Assert.True(u3.t.blood[0].a.IsNull); Assert.Equal(2, u3.t.blood[1].a.Value);
            Assert.True(u3.t.keep.curse.Value["plague"][0].by.IsNull);
            // 사전 꼴 필드는 읽은 JSON의 열쇠 차례 그대로(canon 글은 정렬돼 있으니 정렬 전 원문으로 본다)
            var raw = StateJson.ReadMatchState(HandState, TestData.Load()).players[0];
            Assert.Equal(new[] { "plague", "fear" }, raw.field[0].t.keep.curse.Value.Select(kv => kv.Key));
            Assert.Equal(new[] { "plague", "fear" }, raw.hand[1].hc.Select(kv => kv.Key));
            Assert.Equal(new[] { "h", "a" }, raw.field[0].t.keep.grow.Select(kv => kv.Key));
            Assert.Equal(new[] { "fear", "plague" }, u3.t.keep.curse.Value.Select(kv => kv.Key));
            Assert.True(u3.t.gx.Value["magic"].IsBool); Assert.False(u3.t.gx.Value["amp"].IsBool);
            Assert.True(u3.t.shield.IsString); Assert.False(u4.t.shield.IsString); Assert.True(u4.t.mind.Value.Bool);
            Assert.True(u4.t.sroll.IsNull); Assert.True(u3.t.sroll.HasValue); Assert.True(u4.t.au.IsNull); Assert.True(u4.t.off.IsNull);
            Assert.True(u4.t.keep.curse.IsNull); Assert.True(u3.t.keep.curse.HasValue);
            Assert.True(p0.ai.IsNull); Assert.True(p0.rec.IsNull);
            // 전투 복제본 꼴(열쇠가 적은 플레이어): 없는 열쇠는 없는 그대로
            var p1 = m.players[1];
            Assert.Null(p1.deck); Assert.Null(p1.hand); Assert.Null(p1.made); Assert.Null(p1.isAI); Assert.True(p1.ai.IsUndefined); Assert.Null(p1.fell);
            Assert.Null(m.players[0].field[1]);
        }

        [Fact]
        public void ReadMatchState_RebuildsReg()
        {
            var m = ReadHand();
            Assert.Equal(new[] { 1, 2, 3, 4 }, m.reg.Select(kv => kv.Key));
            Assert.Same(m.players[0].field[0], m.reg[3]);
            Assert.Same(TestData.Load(), m.D);
        }

        // ---------- 엄격한 읽기 ----------

        [Fact]
        public void ReadMatchState_RejectsUnknownKey()
        {
            var bad = CanonOf(HandState).Replace("\"wingT\":2", "\"wingT\":2,\"zzz\":1");
            var e = Assert.Throws<DataException>(() => StateJson.ReadMatchState(bad, TestData.Load()));
            Assert.Equal("state: unknown key 'players[0].field[0].t.keep.zzz'", e.Message);
            var top = CanonOf(HandState).Replace("\"uid\":40", "\"uid\":40,\"reg\":{}");
            e = Assert.Throws<DataException>(() => StateJson.ReadMatchState(top, TestData.Load()));
            Assert.Equal("state: unknown key 'reg'", e.Message);
        }

        [Fact]
        public void ReadMatchState_RejectsWrongTypeAndMissingRequired()
        {
            var D = TestData.Load();
            var s = CanonOf(HandState);
            Assert.Throws<DataException>(() => StateJson.ReadMatchState(s.Replace("\"ovl\":2", "\"ovl\":2.5"), D));          // 정수 자리에 소수
            Assert.Throws<DataException>(() => StateJson.ReadMatchState(s.Replace("\"ovl\":2", "\"ovl\":null"), D));         // null이 없던 열쇠
            Assert.Throws<DataException>(() => StateJson.ReadMatchState(s.Replace("\"shield\":\"half\"", "\"shield\":1"), D)); // bool|str
            Assert.Throws<DataException>(() => StateJson.ReadMatchState(s.Replace("\"from\":1,\"id\"", "\"from\":\"x\",\"id\""), D));
            var e = Assert.Throws<DataException>(() => StateJson.ReadMatchState(s.Replace("\"wardP\":[],\"wardUsed\":false,\"zap\"", "\"wardP\":[],\"zap\""), D));
            Assert.Contains("missing key 'wardUsed'", e.Message);
            Assert.Contains("players[0].field[0].t", e.Message);
        }

        // ---------- 복사 ----------

        [Fact]
        public void Clone_IsDeep()
        {
            var m = ReadHand();
            var before = Canon.Write(m);
            var c = m.Clone();
            var u = c.players[0].field[0];
            u.t.keep.scorch = 99;
            u.t.keep.burns[0].n = 9;
            u.t.keep.curse.Value["fear"][0].n = 9;
            u.t.keep.grow["a"] = 9;
            u.t.keep.blood.v[0].a = 9;
            u.t.au.Value.by[0].e.a = 9;
            u.t.gx.Value["amp"] = JsNumBool.FromNumber(9);
            u.t.coins[0].v = 9; u.t.floor.a.v = 9; u.t.rb.a = 9; u.t.wardP.Add(9);
            u.item.Value.coins[0].v = 9; u.mod["a"] = 9; u.modBy[0].ch["a"] = 9;
            c.players[0].hand[1].hc["fear"] = 9;
            c.players[0].deck.Add("X"); c.players[0].field[1] = u;
            c.turn = 9;
            Assert.Equal(before, Canon.Write(m));
            Assert.NotEqual(before, Canon.Write(c));
            Assert.NotSame(m.players[0].field[0], c.reg[3]);   // JSON처럼 reg도 따로 복사된다
        }

        // 복사본에서 닿는 고칠 수 있는 객체(문자열 · GameData 빼고)는 하나도 원본과 같은 객체가 아니다
        [Fact]
        public void Clone_SharesNoMutableObject()
        {
            var states = new List<Match> { ReadHand() };
            int n = 0;
            foreach (var line in StrictJson.GzLines(CanonTests.SmokeMatches))
            {
                if (n++ >= 3) break;
                var root = (OrderedMap<string, object>)StrictJson.Parse(line);
                var tl = (List<object>)root["timeline"];
                var last = (OrderedMap<string, object>)tl[tl.Count - 1];
                states.Add(StateJson.ReadMatchState(Canon.WriteValue(last["state"]), TestData.Load()));
            }
            foreach (var m in states)
            {
                var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
                NoShared(m, m.Clone(), "match", seen);
                Assert.True(seen.Count > 20);
            }
        }

        static void NoShared(object a, object b, string path, HashSet<object> seen)
        {
            if (a == null || b == null) { Assert.True(a == null && b == null, path + ": null mismatch"); return; }
            var t = a.GetType();
            if (t.IsPrimitive || a is string || a is GameData || a is Delegate || t.IsEnum) return;
            if (a is IJsNullable na) { NoShared(na.BoxedValue, ((IJsNullable)b).BoxedValue, path, seen); return; }
            if (t.IsValueType) return;   // JsNumBool · JsBoolStr · Nullable<> 은 값
            Assert.False(ReferenceEquals(a, b), path + " (" + t.Name + ") is shared between original and clone");
            if (!seen.Add(a)) return;
            if (a is IOrderedMap ma)
            {
                var ea = ma.BoxedEntries().ToList(); var eb = ((IOrderedMap)b).BoxedEntries().ToList();
                Assert.Equal(ea.Count, eb.Count);
                for (int i = 0; i < ea.Count; i++) NoShared(ea[i].Value, eb[i].Value, path + "." + ea[i].Key, seen);
                return;
            }
            if (a is IList la)
            {
                var lb = (IList)b; Assert.Equal(la.Count, lb.Count);
                for (int i = 0; i < la.Count; i++) NoShared(la[i], lb[i], path + "[" + i + "]", seen);
                return;
            }
            foreach (var f in t.GetFields(BindingFlags.Public | BindingFlags.Instance))
                NoShared(f.GetValue(a), f.GetValue(b), path + "." + f.Name, seen);
        }

        [Fact]
        public void Clone_JsonSemantics()
        {
            // -0 → 0
            var coin = new CoinState { g = 0, v = 1, st = "a", src = "card", heads = JsNullable<bool>.Null, p = -0.0 };
            Assert.False(double.IsNegative(coin.Clone().p.Value));
            // NaN · ±Infinity는 JSON에서 null — 수 칸에는 담을 수 없으니 던진다
            coin.p = double.NaN;
            Assert.Throws<StateException>(() => coin.Clone());
            coin.p = double.PositiveInfinity;
            Assert.Throws<StateException>(() => coin.Clone());
            var t = new UnitTurn { gx = new OrderedMap<string, JsNumBool>() };
            t.gx.Value["amp"] = JsNumBool.FromNumber(-0.0);
            Assert.False(double.IsNegative(t.Clone().gx.Value["amp"].Number));
            t.gx.Value["amp"] = JsNumBool.FromNumber(double.NaN);
            Assert.Throws<StateException>(() => t.Clone());
            // 같은 객체를 두 곳에서 가리키면 복사본에서는 따로따로
            var it = new CardInst { uid = 5, id = "A2-29" };
            var p = new Player { idx = 0, hand = new List<CardInst> { it, it } };
            var pc = p.Clone();
            Assert.NotSame(pc.hand[0], pc.hand[1]);
            pc.hand[0].id = "X";
            Assert.Equal("A2-29", pc.hand[1].id);
            // 없음과 null은 복사본에서도 그대로
            var u = new CardInst { uid = 1, id = "a", item = JsNullable<ItemInst>.Null };
            Assert.True(u.Clone().item.IsNull); Assert.True(u.Clone().from.IsUndefined);
            // 함수(rand)는 JSON에서 빠진다 · 데이터(D)는 함께 쓴다
            var m = ReadHand(); m.rand = () => 0.5;
            var mc = m.Clone();
            Assert.Null(mc.rand); Assert.Same(m.D, mc.D);
        }

        [Fact]
        public void Match_GRand_CallsRand()
        {
            var r = new Etherion.Core.Rng.Mulberry32(7);
            var r2 = new Etherion.Core.Rng.Mulberry32(7);
            var m = new Match { rand = r.Next };
            for (int i = 0; i < 5; i++) Assert.Equal(r2.Next(), m.GRand());
        }
    }
}
