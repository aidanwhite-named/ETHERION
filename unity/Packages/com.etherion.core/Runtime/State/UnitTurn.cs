using System.Collections.Generic;
using Etherion.Core.Canonical;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Newtonsoft.Json.Linq;

namespace Etherion.Core.State
{
    // 유닛의 이번 턴 상태 it.t (engine.js resetTurn이 새로 만든다 · 전투 기록 snap.units의 값도 이것).
    // 필드 = tools/oracle/golden/fields.json "t" 열쇠 전부.
    //   - 늘 있는 열쇠(resetTurn이 만드는 것)는 값형 그대로(int · bool), 읽을 때 없으면 던진다.
    //   - 가끔 있는 열쇠는 int? · bool? · 참조형 — null이면 열쇠 없음(canon에서 빠짐).
    //   - JsNullable<>: JS가 null을 일부러 넣는 열쇠(au · gx · killer · look · off · sroll) — 없음과 null을 가른다.
    //   - shield · mind는 JS에서 boolean 이거나 string(JsBoolStr).
    public sealed class UnitTurn : ICanon
    {
        public int a, d, h, dmg, thorns, ward;
        public bool alive, @lock, noCoin, rest, taunt, thrown, wardUsed;
        public Stats rb, cb;                                      // rb: 바탕 스탯(baseStats) · cb: 이번 전투에 더해진 몫
        public List<CoinState> coins;
        public Floor floor;                                       // 스탯 표시(pin)의 하한 · 상한
        public Keep keep;
        public JsBoolStr shield;                                  // false · true · "half"
        public JsNullable<SRoll> sroll;                           // [보호막 코인] 던짐
        public List<int> thornsP, wardP;                          // 칸별 가시 · 가호

        public JsNullable<Aura> au;                               // 받은 레어 오라(rareAuraSync)
        public JsNullable<OrderedMap<string, JsNumBool>> gx;      // 이번 턴 마법이 걸어 준 능력(mergeAbil — 열쇠가 자유로운 능력 묶음)
        public JsNullable<int> killer;                            // 쓰러뜨린 유닛 uid
        public JsNullable<string> look;                           // 이번 턴만 다른 카드 id
        public JsNullable<List<string>> off;                      // 꺼진 능력 이름
        public JsBoolStr? mind;                                   // 정신 지배: true · "그림자 강탈"
        public int? bleed, bleedBy, calmT, ovl, sap;
        public bool? bledOut, coinDeath, endure, fate, jam, killCtr, marked, noBleed, regenHold, stolen, uDone, zap;
        public List<Blood> blood;                                 // [피의 맹세] 맺은 피
        public Cursed cursed;                                     // 이번 턴 발동한 저주
        public string killVia, redeemed, tide;
        public List<int> sac;
        // 엔진이 쓰지만 기준 정답 묶음에는 보이지 않는 열쇠(R24) — 없으면 canon에서 빠진다
        public int? soul;                                         // 영혼 거둠: 거둔 플레이어 idx(uPreSweep)
        public int? sacTo;                                        // [제물] 갚을 플레이어 idx(abOffer)
        public bool? bombAt, rootNow, a2Mar, bloodGone, pierce;   // 폭탄 터짐 · 뿌리 되살림 · 순교 · 피 거둠 · 꿰뚫기(op pierce)

        public UnitTurn Clone()
        {
            var c = (UnitTurn)MemberwiseClone();   // 값형(JsBoolStr · int? …) · 문자열은 그대로
            c.rb = rb == null ? null : rb.Clone();
            c.cb = cb == null ? null : cb.Clone();
            c.coins = JsonCopy.List(coins, x => x.Clone());
            c.floor = floor == null ? null : floor.Clone();
            c.keep = keep == null ? null : keep.Clone();
            c.sroll = JsonCopy.Opt(sroll, x => x.Clone());
            c.thornsP = JsonCopy.Ints(thornsP);
            c.wardP = JsonCopy.Ints(wardP);
            c.au = JsonCopy.Opt(au, x => x.Clone());
            c.gx = JsonCopy.Opt(gx, m => JsonCopy.Map(m, v => JsonCopy.NumBool(v, "t.gx")));
            c.off = JsonCopy.Opt(off, JsonCopy.Strs);
            c.blood = JsonCopy.List(blood, x => x.Clone());
            c.cursed = cursed == null ? null : cursed.Clone();
            c.sac = JsonCopy.Ints(sac);
            return c;
        }

        public void WriteCanon(CanonWriter w)
        {
            w.BeginObject();
            w.Prop("a", a); w.Prop("a2Mar", a2Mar); w.Prop("alive", alive); w.Prop("au", au); w.Prop("bledOut", bledOut); w.Prop("bleed", bleed);
            w.Prop("bleedBy", bleedBy); w.Prop("blood", blood); w.Prop("bloodGone", bloodGone); w.Prop("bombAt", bombAt); w.Prop("calmT", calmT); w.Prop("cb", cb); w.Prop("coinDeath", coinDeath);
            w.Prop("coins", coins); w.Prop("cursed", cursed); w.Prop("d", d); w.Prop("dmg", dmg); w.Prop("endure", endure);
            w.Prop("fate", fate); w.Prop("floor", floor); w.Prop("gx", gx); w.Prop("h", h); w.Prop("jam", jam);
            w.Prop("keep", keep); w.Prop("killCtr", killCtr); w.Prop("killVia", killVia); w.Prop("killer", killer); w.Prop("lock", @lock);
            w.Prop("look", look); w.Prop("marked", marked); w.Prop("mind", mind); w.Prop("noBleed", noBleed); w.Prop("noCoin", noCoin);
            w.Prop("off", off); w.Prop("ovl", ovl); w.Prop("pierce", pierce); w.Prop("rb", rb); w.Prop("redeemed", redeemed); w.Prop("regenHold", regenHold);
            w.Prop("rest", rest); w.Prop("rootNow", rootNow); w.Prop("sac", sac); w.Prop("sacTo", sacTo); w.Prop("sap", sap); w.Prop("shield", shield);
            w.Prop("soul", soul); w.Prop("sroll", sroll);
            w.Prop("stolen", stolen); w.Prop("taunt", taunt); w.Prop("thorns", thorns); w.Prop("thornsP", thornsP); w.Prop("thrown", thrown);
            w.Prop("tide", tide); w.Prop("uDone", uDone); w.Prop("ward", ward); w.Prop("wardP", wardP); w.Prop("wardUsed", wardUsed);
            w.Prop("zap", zap);
            w.EndObject();
        }

        // resetTurn이 늘 만드는 열쇠
        static readonly string[] Required = { "a", "alive", "cb", "coins", "d", "dmg", "floor", "h", "keep", "lock", "noCoin", "rb", "rest",
            "shield", "sroll", "taunt", "thorns", "thornsP", "thrown", "ward", "wardP", "wardUsed" };

        internal static UnitTurn Read(JToken t, At at)
        {
            var o = R.Obj(t, at); SR.Need(o, at, Required); var r = new UnitTurn();
            foreach (var p in o.Properties())
            {
                var k = p.Name; var v = p.Value; var x = at.Key(k);
                switch (k)
                {
                    case "a": r.a = R.Int(v, x); break;
                    case "a2Mar": r.a2Mar = R.Bool(v, x); break;
                    case "alive": r.alive = R.Bool(v, x); break;
                    case "au": r.au = SR.Opt(v, x, Aura.Read); break;
                    case "bledOut": r.bledOut = R.Bool(v, x); break;
                    case "bleed": r.bleed = R.Int(v, x); break;
                    case "bleedBy": r.bleedBy = R.Int(v, x); break;
                    case "blood": r.blood = R.List(v, x, Blood.Read); break;
                    case "bloodGone": r.bloodGone = R.Bool(v, x); break;
                    case "bombAt": r.bombAt = R.Bool(v, x); break;
                    case "calmT": r.calmT = R.Int(v, x); break;
                    case "cb": r.cb = Stats.Read(v, x); break;
                    case "coinDeath": r.coinDeath = R.Bool(v, x); break;
                    case "coins": r.coins = R.List(v, x, CoinState.Read); break;
                    case "cursed": r.cursed = Cursed.Read(v, x); break;
                    case "d": r.d = R.Int(v, x); break;
                    case "dmg": r.dmg = R.Int(v, x); break;
                    case "endure": r.endure = R.Bool(v, x); break;
                    case "fate": r.fate = R.Bool(v, x); break;
                    case "floor": r.floor = Floor.Read(v, x); break;
                    case "gx": r.gx = SR.Opt(v, x, (y, ya) => R.Map(y, ya, R.NumBool)); break;
                    case "h": r.h = R.Int(v, x); break;
                    case "jam": r.jam = R.Bool(v, x); break;
                    case "keep": r.keep = Keep.Read(v, x); break;
                    case "killCtr": r.killCtr = R.Bool(v, x); break;
                    case "killVia": r.killVia = R.Str(v, x); break;
                    case "killer": r.killer = SR.Opt(v, x, R.Int); break;
                    case "lock": r.@lock = R.Bool(v, x); break;
                    case "look": r.look = SR.Opt(v, x, R.Str); break;
                    case "marked": r.marked = R.Bool(v, x); break;
                    case "mind": r.mind = SR.BoolStr(v, x); break;
                    case "noBleed": r.noBleed = R.Bool(v, x); break;
                    case "noCoin": r.noCoin = R.Bool(v, x); break;
                    case "off": r.off = SR.Opt(v, x, R.StrList); break;
                    case "ovl": r.ovl = R.Int(v, x); break;
                    case "pierce": r.pierce = R.Bool(v, x); break;
                    case "rb": r.rb = Stats.Read(v, x); break;
                    case "redeemed": r.redeemed = R.Str(v, x); break;
                    case "regenHold": r.regenHold = R.Bool(v, x); break;
                    case "rest": r.rest = R.Bool(v, x); break;
                    case "rootNow": r.rootNow = R.Bool(v, x); break;
                    case "sac": r.sac = R.IntList(v, x); break;
                    case "sacTo": r.sacTo = R.Int(v, x); break;
                    case "sap": r.sap = R.Int(v, x); break;
                    case "shield": r.shield = SR.BoolStr(v, x); break;
                    case "soul": r.soul = R.Int(v, x); break;
                    case "sroll": r.sroll = SR.Opt(v, x, SRoll.Read); break;
                    case "stolen": r.stolen = R.Bool(v, x); break;
                    case "taunt": r.taunt = R.Bool(v, x); break;
                    case "thorns": r.thorns = R.Int(v, x); break;
                    case "thornsP": r.thornsP = R.IntList(v, x); break;
                    case "thrown": r.thrown = R.Bool(v, x); break;
                    case "tide": r.tide = R.Str(v, x); break;
                    case "uDone": r.uDone = R.Bool(v, x); break;
                    case "ward": r.ward = R.Int(v, x); break;
                    case "wardP": r.wardP = R.IntList(v, x); break;
                    case "wardUsed": r.wardUsed = R.Bool(v, x); break;
                    case "zap": r.zap = R.Bool(v, x); break;
                    default: throw at.Unknown(k);
                }
            }
            return r;
        }
    }

    // t.rb · t.cb — { a, d, h }
    public sealed class Stats : ICanon
    {
        public int a, d, h;

        public Stats Clone() { return (Stats)MemberwiseClone(); }

        public void WriteCanon(CanonWriter w) { w.BeginObject(); w.Prop("a", a); w.Prop("d", d); w.Prop("h", h); w.EndObject(); }

        internal static Stats Read(JToken t, At at)
        {
            var o = R.Obj(t, at); SR.Need(o, at, "a", "d", "h"); var r = new Stats();
            foreach (var p in o.Properties())
            {
                var k = p.Name; var v = p.Value; var x = at.Key(k);
                switch (k)
                {
                    case "a": r.a = R.Int(v, x); break;
                    case "d": r.d = R.Int(v, x); break;
                    case "h": r.h = R.Int(v, x); break;
                    default: throw at.Unknown(k);
                }
            }
            return r;
        }
    }

    // t.coins[] · item.coins[] — 코인 하나(coinDefs). heads: 던진 결과, 아직 안 던졌으면 null
    public sealed class CoinState : ICanon
    {
        public int g, v;
        public string src, st;
        public JsNullable<bool> heads;
        public double? p;                 // 앞면 확률(0.5 · 1 …)
        public bool? clean, fate, jam;

        public CoinState Clone()
        {
            var c = (CoinState)MemberwiseClone();
            c.p = JsonCopy.Num(p, "coin.p");
            return c;
        }

        public void WriteCanon(CanonWriter w)
        {
            w.BeginObject();
            w.Prop("clean", clean); w.Prop("fate", fate); w.Prop("g", g); w.Prop("heads", heads); w.Prop("jam", jam);
            w.Prop("p", p); w.Prop("src", src); w.Prop("st", st); w.Prop("v", v);
            w.EndObject();
        }

        internal static CoinState Read(JToken t, At at)
        {
            var o = R.Obj(t, at); SR.Need(o, at, "g", "v"); var r = new CoinState();
            foreach (var pr in o.Properties())
            {
                var k = pr.Name; var val = pr.Value; var x = at.Key(k);
                switch (k)
                {
                    case "clean": r.clean = R.Bool(val, x); break;
                    case "fate": r.fate = R.Bool(val, x); break;
                    case "g": r.g = R.Int(val, x); break;
                    case "heads": r.heads = SR.Opt(val, x, R.Bool); break;
                    case "jam": r.jam = R.Bool(val, x); break;
                    case "p": r.p = R.Num(val, x); break;
                    case "src": r.src = R.Str(val, x); break;
                    case "st": r.st = R.Str(val, x); break;
                    case "v": r.v = R.Int(val, x); break;
                    default: throw at.Unknown(k);
                }
            }
            return r;
        }
    }

    // t.floor — 스탯마다 하한 · 상한(floorOf)
    public sealed class Floor : ICanon
    {
        public FloorStat a, d, h;

        public Floor Clone()
        {
            return new Floor { a = a == null ? null : a.Clone(), d = d == null ? null : d.Clone(), h = h == null ? null : h.Clone() };
        }

        public void WriteCanon(CanonWriter w) { w.BeginObject(); w.Prop("a", a); w.Prop("d", d); w.Prop("h", h); w.EndObject(); }

        internal static Floor Read(JToken t, At at)
        {
            var o = R.Obj(t, at); var r = new Floor();
            foreach (var p in o.Properties())
            {
                var k = p.Name; var v = p.Value; var x = at.Key(k);
                switch (k)
                {
                    case "a": r.a = FloorStat.Read(v, x); break;
                    case "d": r.d = FloorStat.Read(v, x); break;
                    case "h": r.h = FloorStat.Read(v, x); break;
                    default: throw at.Unknown(k);
                }
            }
            return r;
        }
    }

    // t.floor.<스탯> — { m: 표시, v: 값, lo · hi: 하한 · 상한(없으면 null), tmp }
    public sealed class FloorStat : ICanon
    {
        public string m;
        public int v;
        public JsNullable<int> hi, lo;
        public bool? tmp;

        public FloorStat Clone() { return (FloorStat)MemberwiseClone(); }

        public void WriteCanon(CanonWriter w)
        {
            w.BeginObject(); w.Prop("hi", hi); w.Prop("lo", lo); w.Prop("m", m); w.Prop("tmp", tmp); w.Prop("v", v); w.EndObject();
        }

        internal static FloorStat Read(JToken t, At at)
        {
            var o = R.Obj(t, at); SR.Need(o, at, "v"); var r = new FloorStat();
            foreach (var p in o.Properties())
            {
                var k = p.Name; var val = p.Value; var x = at.Key(k);
                switch (k)
                {
                    case "hi": r.hi = SR.Opt(val, x, R.Int); break;
                    case "lo": r.lo = SR.Opt(val, x, R.Int); break;
                    case "m": r.m = R.Str(val, x); break;
                    case "tmp": r.tmp = R.Bool(val, x); break;
                    case "v": r.v = R.Int(val, x); break;
                    default: throw at.Unknown(k);
                }
            }
            return r;
        }
    }

    // t.sroll — [보호막 코인] { h: 앞면, n: 던짐 번호 }
    public sealed class SRoll : ICanon
    {
        public bool h;
        public string n;

        public SRoll Clone() { return (SRoll)MemberwiseClone(); }

        public void WriteCanon(CanonWriter w) { w.BeginObject(); w.Prop("h", h); w.Prop("n", n); w.EndObject(); }

        internal static SRoll Read(JToken t, At at)
        {
            var o = R.Obj(t, at); SR.Need(o, at, "h"); var r = new SRoll();
            foreach (var p in o.Properties())
            {
                var k = p.Name; var v = p.Value; var x = at.Key(k);
                switch (k)
                {
                    case "h": r.h = R.Bool(v, x); break;
                    case "n": r.n = R.Str(v, x); break;
                    default: throw at.Unknown(k);
                }
            }
            return r;
        }
    }

    // t.cursed — 이번 턴 발동한 저주 { fear: N, plague: true }
    public sealed class Cursed : ICanon
    {
        public int? fear;
        public bool? plague;

        public Cursed Clone() { return (Cursed)MemberwiseClone(); }

        public void WriteCanon(CanonWriter w) { w.BeginObject(); w.Prop("fear", fear); w.Prop("plague", plague); w.EndObject(); }

        internal static Cursed Read(JToken t, At at)
        {
            var o = R.Obj(t, at); var r = new Cursed();
            foreach (var p in o.Properties())
            {
                var k = p.Name; var v = p.Value; var x = at.Key(k);
                switch (k)
                {
                    case "fear": r.fear = R.Int(v, x); break;
                    case "plague": r.plague = R.Bool(v, x); break;
                    default: throw at.Unknown(k);
                }
            }
            return r;
        }
    }

    // t.au — 받은 레어 오라(rareAuraSync). 스탯 열쇠 = RARE_AURA eff 열쇠의 합집합 + calm, 그리고 src · by
    public sealed class Aura : ICanon
    {
        public int? a, d, amp, calm, magic, thorns, ward;
        public bool? leech;
        public List<string> src;          // 준 깃발 열쇠 · "calm"
        public List<AuraBy> by;

        public Aura Clone()
        {
            var c = (Aura)MemberwiseClone();
            c.src = JsonCopy.Strs(src);
            c.by = JsonCopy.List(by, x => x.Clone());
            return c;
        }

        public void WriteCanon(CanonWriter w)
        {
            w.BeginObject();
            w.Prop("a", a); w.Prop("amp", amp); w.Prop("by", by); w.Prop("calm", calm); w.Prop("d", d); w.Prop("leech", leech);
            w.Prop("magic", magic); w.Prop("src", src); w.Prop("thorns", thorns); w.Prop("ward", ward);
            w.EndObject();
        }

        internal static Aura Read(JToken t, At at)
        {
            var o = R.Obj(t, at); var r = new Aura();
            foreach (var p in o.Properties())
            {
                var k = p.Name; var v = p.Value; var x = at.Key(k);
                switch (k)
                {
                    case "a": r.a = R.Int(v, x); break;
                    case "amp": r.amp = R.Int(v, x); break;
                    case "by": r.by = R.List(v, x, AuraBy.Read); break;
                    case "calm": r.calm = R.Int(v, x); break;
                    case "d": r.d = R.Int(v, x); break;
                    case "leech": r.leech = R.Bool(v, x); break;
                    case "magic": r.magic = R.Int(v, x); break;
                    case "src": r.src = R.StrList(v, x); break;
                    case "thorns": r.thorns = R.Int(v, x); break;
                    case "ward": r.ward = R.Int(v, x); break;
                    default: throw at.Unknown(k);
                }
            }
            return r;
        }
    }

    // t.au.by[] — 오라를 준 레어 { u: uid, g: 깃발 · "calm", n: 이름, e: 준 것 }
    public sealed class AuraBy : ICanon
    {
        public int u;
        public string g, n;
        public AuraEff e;

        public AuraBy Clone()
        {
            var c = (AuraBy)MemberwiseClone();
            c.e = e == null ? null : e.Clone();
            return c;
        }

        public void WriteCanon(CanonWriter w) { w.BeginObject(); w.Prop("e", e); w.Prop("g", g); w.Prop("n", n); w.Prop("u", u); w.EndObject(); }

        internal static AuraBy Read(JToken t, At at)
        {
            var o = R.Obj(t, at); SR.Need(o, at, "u"); var r = new AuraBy();
            foreach (var p in o.Properties())
            {
                var k = p.Name; var v = p.Value; var x = at.Key(k);
                switch (k)
                {
                    case "e": r.e = AuraEff.Read(v, x); break;
                    case "g": r.g = R.Str(v, x); break;
                    case "n": r.n = R.Str(v, x); break;
                    case "u": r.u = R.Int(v, x); break;
                    default: throw at.Unknown(k);
                }
            }
            return r;
        }
    }

    // t.au.by[].e — RARE_AURA[깃발].eff 의 복사본 또는 { calm: 1 }
    public sealed class AuraEff : ICanon
    {
        public int? a, d, amp, calm, magic, thorns, ward;
        public bool? leech;

        public AuraEff Clone() { return (AuraEff)MemberwiseClone(); }

        public void WriteCanon(CanonWriter w)
        {
            w.BeginObject();
            w.Prop("a", a); w.Prop("amp", amp); w.Prop("calm", calm); w.Prop("d", d); w.Prop("leech", leech);
            w.Prop("magic", magic); w.Prop("thorns", thorns); w.Prop("ward", ward);
            w.EndObject();
        }

        internal static AuraEff Read(JToken t, At at)
        {
            var o = R.Obj(t, at); var r = new AuraEff();
            foreach (var p in o.Properties())
            {
                var k = p.Name; var v = p.Value; var x = at.Key(k);
                switch (k)
                {
                    case "a": r.a = R.Int(v, x); break;
                    case "amp": r.amp = R.Int(v, x); break;
                    case "calm": r.calm = R.Int(v, x); break;
                    case "d": r.d = R.Int(v, x); break;
                    case "leech": r.leech = R.Bool(v, x); break;
                    case "magic": r.magic = R.Int(v, x); break;
                    case "thorns": r.thorns = R.Int(v, x); break;
                    case "ward": r.ward = R.Int(v, x); break;
                    default: throw at.Unknown(k);
                }
            }
            return r;
        }
    }

    // t.blood[] — [피의 맹세] 피 하나 { u: 맺은 유닛 uid, n: 카드 id, a: 공격(쓰러질 때 정함, 그 전엔 null) }
    public sealed class Blood : ICanon
    {
        public int u;
        public string n;
        public JsNullable<int> a;

        public Blood Clone() { return (Blood)MemberwiseClone(); }

        public void WriteCanon(CanonWriter w) { w.BeginObject(); w.Prop("a", a); w.Prop("n", n); w.Prop("u", u); w.EndObject(); }

        internal static Blood Read(JToken t, At at)
        {
            var o = R.Obj(t, at); SR.Need(o, at, "u"); var r = new Blood();
            foreach (var p in o.Properties())
            {
                var k = p.Name; var v = p.Value; var x = at.Key(k);
                switch (k)
                {
                    case "a": r.a = SR.Opt(v, x, R.Int); break;
                    case "n": r.n = R.Str(v, x); break;
                    case "u": r.u = R.Int(v, x); break;
                    default: throw at.Unknown(k);
                }
            }
            return r;
        }
    }
}
