using System.Collections.Generic;
using Etherion.Core.Canonical;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Etherion.Core.State;
using Newtonsoft.Json.Linq;

namespace Etherion.Core.Combat
{
    // 전투 기록 한 걸음의 연출 표시 fx(engine.js step(X, fx, dur) · recPush 316-325 — Object.assign({}, fx)).
    // 열쇠 = JS가 step에 넘기는 열쇠 전부(engine.js 202-3038) = fields.json "fx" 열쇠 + pierce(xfx.pierce, engine.js 683 — 큰 묶음엔 아직 안 나옴).
    // 모두 가끔 있는 열쇠: null = 열쇠 없음(canon에서 빠짐).
    public sealed class Fx : ICanon
    {
        public int? act;                  // 움직이는 유닛 uid
        public JsIntStr? tgt;             // 대상: 유닛 uid 또는 "life0" · "life1"(직접 공격)
        public bool? hit;                 // 맞는 수(늘 true)
        public int? thr, sn;              // thr: 던진 아이템 유닛 uid · sn: 사격(1)
        public int? chain, pierce;        // [연쇄] · [꿰뚫기]로 남은 피해를 받은 유닛 uid(화면 연출)
        public int? dg;                   // 방어가 피해를 일부 막음(1)
        public int? counter;              // 반격하는 유닛 uid
        public FxCoin coin;               // 맞붙음 코인
        public bool? coinRes;             // 코인 결과를 보일 틈(늘 true)
        public FxSpellCoin spellCoin;     // 마법 코인
        public int? reveal;               // 뒤집는 마법 uid
        public string spell;              // 발동한 마법 카드 id
        public int? shown;                // 크게 보이는 카드 uid
        public List<int> shatter;         // 부서지는 유닛 uid
        public int? conjure, pyre;        // 불려 나온 유닛 uid · 소각장에서 부른 플레이어 번호
        public FxFizzle fizzle;           // 빈 칸이 없어 부서진 소환
        public List<int> aura, auraSrc;   // 오라를 받은 유닛 · 준 레어 uid
        public FxSwell swell;             // [너울]로 밀려남

        // recPush의 Object.assign({}, fx) — 얕은 복사
        public Fx Copy() { return (Fx)MemberwiseClone(); }

        public void WriteCanon(CanonWriter w)
        {
            w.BeginObject();
            w.Prop("act", act); w.Prop("aura", aura); w.Prop("auraSrc", auraSrc); w.Prop("chain", chain); w.Prop("coin", coin);
            w.Prop("coinRes", coinRes); w.Prop("conjure", conjure); w.Prop("counter", counter); w.Prop("dg", dg); w.Prop("fizzle", fizzle);
            w.Prop("hit", hit); w.Prop("pierce", pierce); w.Prop("pyre", pyre); w.Prop("reveal", reveal); w.Prop("shatter", shatter);
            w.Prop("shown", shown); w.Prop("sn", sn); w.Prop("spell", spell); w.Prop("spellCoin", spellCoin); w.Prop("swell", swell);
            w.Prop("tgt", tgt); w.Prop("thr", thr);
            w.EndObject();
        }

        internal static Fx Read(JToken t, At at)
        {
            var o = R.Obj(t, at); var r = new Fx();
            foreach (var p in o.Properties())
            {
                var k = p.Name; var v = p.Value; var x = at.Key(k);
                switch (k)
                {
                    case "act": r.act = R.Int(v, x); break;
                    case "aura": r.aura = R.IntList(v, x); break;
                    case "auraSrc": r.auraSrc = R.IntList(v, x); break;
                    case "chain": r.chain = R.Int(v, x); break;
                    case "coin": r.coin = FxCoin.Read(v, x); break;
                    case "coinRes": r.coinRes = R.Bool(v, x); break;
                    case "conjure": r.conjure = R.Int(v, x); break;
                    case "counter": r.counter = R.Int(v, x); break;
                    case "dg": r.dg = R.Int(v, x); break;
                    case "fizzle": r.fizzle = FxFizzle.Read(v, x); break;
                    case "hit": r.hit = R.Bool(v, x); break;
                    case "pierce": r.pierce = R.Int(v, x); break;
                    case "pyre": r.pyre = R.Int(v, x); break;
                    case "reveal": r.reveal = R.Int(v, x); break;
                    case "shatter": r.shatter = R.IntList(v, x); break;
                    case "shown": r.shown = R.Int(v, x); break;
                    case "sn": r.sn = R.Int(v, x); break;
                    case "spell": r.spell = R.Str(v, x); break;
                    case "spellCoin": r.spellCoin = FxSpellCoin.Read(v, x); break;
                    case "swell": r.swell = FxSwell.Read(v, x); break;
                    case "tgt": r.tgt = CR.IntStr(v, x); break;
                    case "thr": r.thr = R.Int(v, x); break;
                    default: throw at.Unknown(k);
                }
            }
            return r;
        }
    }

    // fx.coin — 맞붙음 코인(engine.js 613): { n: 교전 번호, a · d: 공격 · 방어 유닛 uid, coinsA · coinsD, keptD: 방어 코인 고정, pa · pd: 플레이어 번호 }
    public sealed class FxCoin : ICanon
    {
        public int n, a, d, pa, pd;
        public List<ClashCoin> coinsA, coinsD;
        public bool keptD;

        public void WriteCanon(CanonWriter w)
        {
            w.BeginObject();
            w.Prop("a", a); w.Prop("coinsA", coinsA); w.Prop("coinsD", coinsD); w.Prop("d", d); w.Prop("keptD", keptD);
            w.Prop("n", n); w.Prop("pa", pa); w.Prop("pd", pd);
            w.EndObject();
        }

        internal static FxCoin Read(JToken t, At at)
        {
            var o = R.Obj(t, at); SR.Need(o, at, "n", "a", "d", "pa", "pd", "coinsA", "coinsD", "keptD"); var r = new FxCoin();
            foreach (var p in o.Properties())
            {
                var k = p.Name; var v = p.Value; var x = at.Key(k);
                switch (k)
                {
                    case "a": r.a = R.Int(v, x); break;
                    case "coinsA": r.coinsA = R.List(v, x, ClashCoin.Read); break;
                    case "coinsD": r.coinsD = R.List(v, x, ClashCoin.Read); break;
                    case "d": r.d = R.Int(v, x); break;
                    case "keptD": r.keptD = R.Bool(v, x); break;
                    case "n": r.n = R.Int(v, x); break;
                    case "pa": r.pa = R.Int(v, x); break;
                    case "pd": r.pd = R.Int(v, x); break;
                    default: throw at.Unknown(k);
                }
            }
            return r;
        }
    }

    // fx.coin.coinsA[] · coinsD[] — 던진 코인 하나(clashCoins, engine.js 247-267).
    // kept: 고정된 방어 코인을 다시 쓸 때만(X.defFix, engine.js 249). p: 앞면 확률(0 · 0.5 · 1 — 정수일 수도).
    public sealed class ClashCoin : ICanon
    {
        public string st, src;
        public int v, g;
        public bool heads;
        public double p;
        public bool clean, fate, jam;
        public bool? kept;

        // Object.assign({}, k) — 얕은 복사(값 칸뿐)
        public ClashCoin Copy() { return (ClashCoin)MemberwiseClone(); }

        public void WriteCanon(CanonWriter w)
        {
            w.BeginObject();
            w.Prop("clean", clean); w.Prop("fate", fate); w.Prop("g", g); w.Prop("heads", heads); w.Prop("jam", jam);
            w.Prop("kept", kept); w.Prop("p", p); w.Prop("src", src); w.Prop("st", st); w.Prop("v", v);
            w.EndObject();
        }

        internal static ClashCoin Read(JToken t, At at)
        {
            var o = R.Obj(t, at); SR.Need(o, at, "v", "g", "heads", "p", "clean", "fate", "jam"); var r = new ClashCoin();
            foreach (var pr in o.Properties())
            {
                var k = pr.Name; var val = pr.Value; var x = at.Key(k);
                switch (k)
                {
                    case "clean": r.clean = R.Bool(val, x); break;
                    case "fate": r.fate = R.Bool(val, x); break;
                    case "g": r.g = R.Int(val, x); break;
                    case "heads": r.heads = R.Bool(val, x); break;
                    case "jam": r.jam = R.Bool(val, x); break;
                    case "kept": r.kept = R.Bool(val, x); break;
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

    // fx.spellCoin — 마법 코인(castSpellCore, engine.js 448-458): { uid, id: 마법 카드, sets }
    public sealed class FxSpellCoin : ICanon
    {
        public int uid;
        public string id;
        public List<FxSpellCoinSet> sets;

        public void WriteCanon(CanonWriter w) { w.BeginObject(); w.Prop("id", id); w.Prop("sets", sets); w.Prop("uid", uid); w.EndObject(); }

        internal static FxSpellCoin Read(JToken t, At at)
        {
            var o = R.Obj(t, at); SR.Need(o, at, "uid", "id", "sets"); var r = new FxSpellCoin();
            foreach (var p in o.Properties())
            {
                var k = p.Name; var v = p.Value; var x = at.Key(k);
                switch (k)
                {
                    case "id": r.id = R.Str(v, x); break;
                    case "sets": r.sets = R.List(v, x, FxSpellCoinSet.Read); break;
                    case "uid": r.uid = R.Int(v, x); break;
                    default: throw at.Unknown(k);
                }
            }
            return r;
        }
    }

    // fx.spellCoin.sets[] — 효과 하나의 코인 { v: 앞면마다 값, faces, label } + spellCoinLabel(engine.js 404-410)의 gate
    // (보호막 · 파괴 · 공격 0 — 값이 아니라 문인 효과. 큰 묶음엔 아직 안 나옴)
    public sealed class FxSpellCoinSet : ICanon
    {
        public int v;
        public List<bool> faces;
        public string label;
        public bool? gate;

        public void WriteCanon(CanonWriter w) { w.BeginObject(); w.Prop("faces", faces); w.Prop("gate", gate); w.Prop("label", label); w.Prop("v", v); w.EndObject(); }

        internal static FxSpellCoinSet Read(JToken t, At at)
        {
            var o = R.Obj(t, at); SR.Need(o, at, "v", "faces", "label"); var r = new FxSpellCoinSet();
            foreach (var p in o.Properties())
            {
                var k = p.Name; var val = p.Value; var x = at.Key(k);
                switch (k)
                {
                    case "faces": r.faces = R.List(val, x, R.Bool); break;
                    case "gate": r.gate = R.Bool(val, x); break;
                    case "label": r.label = R.Str(val, x); break;
                    case "v": r.v = R.Int(val, x); break;
                    default: throw at.Unknown(k);
                }
            }
            return r;
        }
    }

    // fx.fizzle — 빈 칸이 없어 부서진 소환(fizzle, engine.js 893-896): { p: 플레이어, id: 카드, from: 부른 카드 uid 또는 null }
    public sealed class FxFizzle : ICanon
    {
        public int p;
        public string id;
        public JsNullable<int> from;      // JS: from ? from.uid : null

        public void WriteCanon(CanonWriter w) { w.BeginObject(); w.Prop("from", from); w.Prop("id", id); w.Prop("p", p); w.EndObject(); }

        internal static FxFizzle Read(JToken t, At at)
        {
            var o = R.Obj(t, at); SR.Need(o, at, "p", "id", "from"); var r = new FxFizzle();
            foreach (var pr in o.Properties())
            {
                var k = pr.Name; var v = pr.Value; var x = at.Key(k);
                switch (k)
                {
                    case "from": r.from = SR.Opt(v, x, R.Int); break;
                    case "id": r.id = R.Str(v, x); break;
                    case "p": r.p = R.Int(v, x); break;
                    default: throw at.Unknown(k);
                }
            }
            return r;
        }
    }

    // fx.swell — [너울](mrSwell, engine.js 3038): { by: 민 유닛, u: 밀려난 유닛, w: 자리를 바꾼 유닛 } uid
    public sealed class FxSwell : ICanon
    {
        public int by, u, w;

        public void WriteCanon(CanonWriter cw) { cw.BeginObject(); cw.Prop("by", by); cw.Prop("u", u); cw.Prop("w", w); cw.EndObject(); }

        internal static FxSwell Read(JToken t, At at)
        {
            var o = R.Obj(t, at); SR.Need(o, at, "by", "u", "w"); var r = new FxSwell();
            foreach (var p in o.Properties())
            {
                var k = p.Name; var v = p.Value; var x = at.Key(k);
                switch (k)
                {
                    case "by": r.by = R.Int(v, x); break;
                    case "u": r.u = R.Int(v, x); break;
                    case "w": r.w = R.Int(v, x); break;
                    default: throw at.Unknown(k);
                }
            }
            return r;
        }
    }
}
