using System.Collections.Generic;
using Etherion.Core.Canonical;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Newtonsoft.Json.Linq;

namespace Etherion.Core.State
{
    // 유닛의 t.keep — 턴이 지나도 남는 값(engine.js resetTurn이 새 t로 옮긴다 · uK(u)가 만든다).
    // 필드 = tools/oracle/golden/fields.json "keep" 열쇠 전부. 없는 열쇠는 null(값형은 int? · bool?).
    // JsNullable<>: JS가 null을 일부러 넣는 열쇠(ember · curse · scorchT) — 없음과 null을 가른다.
    public sealed class Keep : ICanon
    {
        public KeepBlood blood;                                    // [피의 맹세] 다음 턴 공격 + (g1OathEnd)
        public int? born, charge, emberT, expire, eyeT, face, fuse, judgeT, mana, sang, scorch, scorchBy, scrap, seed, soulT, tideT, wingN, wingT;
        public bool? bow, brand, eyeH, hcIn, rooted, tb;
        public List<KeepMark> burns;                               // 화상 기록
        public JsNullable<OrderedMap<string, List<KeepMark>>> curse;   // 저주 종류(fear · plague …) → 기록. JS 열쇠 차례(for…in)
        public JsNullable<int> ember, scorchT;
        public OrderedMap<string, int> grow;                       // [전리품] · [포식]으로 판 동안 자란 스탯(for…in으로 더함)
        public string rev;                                         // 토큰이 쓰러지면 소각장에 갈 카드 id
        public Shock shock;

        public Keep Clone()
        {
            var c = (Keep)MemberwiseClone();   // 값형 · 문자열은 그대로
            c.blood = blood == null ? null : blood.Clone();
            c.burns = JsonCopy.List(burns, x => x.Clone());
            c.curse = JsonCopy.Opt(curse, m => JsonCopy.Map(m, l => JsonCopy.List(l, x => x.Clone())));
            c.grow = JsonCopy.IntMap(grow);
            c.shock = shock == null ? null : shock.Clone();
            return c;
        }

        public void WriteCanon(CanonWriter w)
        {
            w.BeginObject();
            w.Prop("blood", blood); w.Prop("born", born); w.Prop("bow", bow); w.Prop("brand", brand); w.Prop("burns", burns);
            w.Prop("charge", charge); w.Prop("curse", curse); w.Prop("ember", ember); w.Prop("emberT", emberT); w.Prop("expire", expire);
            w.Prop("eyeH", eyeH); w.Prop("eyeT", eyeT); w.Prop("face", face); w.Prop("fuse", fuse); w.Prop("grow", grow);
            w.Prop("hcIn", hcIn); w.Prop("judgeT", judgeT); w.Prop("mana", mana); w.Prop("rev", rev); w.Prop("rooted", rooted);
            w.Prop("sang", sang); w.Prop("scorch", scorch); w.Prop("scorchBy", scorchBy); w.Prop("scorchT", scorchT); w.Prop("scrap", scrap);
            w.Prop("seed", seed); w.Prop("shock", shock); w.Prop("soulT", soulT); w.Prop("tb", tb); w.Prop("tideT", tideT);
            w.Prop("wingN", wingN); w.Prop("wingT", wingT);
            w.EndObject();
        }

        internal static Keep Read(JToken t, At at)
        {
            var o = R.Obj(t, at); var r = new Keep();
            foreach (var p in o.Properties())
            {
                var k = p.Name; var v = p.Value; var a = at.Key(k);
                switch (k)
                {
                    case "blood": r.blood = KeepBlood.Read(v, a); break;
                    case "born": r.born = R.Int(v, a); break;
                    case "bow": r.bow = R.Bool(v, a); break;
                    case "brand": r.brand = R.Bool(v, a); break;
                    case "burns": r.burns = R.List(v, a, KeepMark.Read); break;
                    case "charge": r.charge = R.Int(v, a); break;
                    case "curse": r.curse = SR.Opt(v, a, (x, xa) => R.Map(x, xa, (y, ya) => R.List(y, ya, KeepMark.Read))); break;
                    case "ember": r.ember = SR.Opt(v, a, R.Int); break;
                    case "emberT": r.emberT = R.Int(v, a); break;
                    case "expire": r.expire = R.Int(v, a); break;
                    case "eyeH": r.eyeH = R.Bool(v, a); break;
                    case "eyeT": r.eyeT = R.Int(v, a); break;
                    case "face": r.face = R.Int(v, a); break;
                    case "fuse": r.fuse = R.Int(v, a); break;
                    case "grow": r.grow = R.Map(v, a, R.Int); break;
                    case "hcIn": r.hcIn = R.Bool(v, a); break;
                    case "judgeT": r.judgeT = R.Int(v, a); break;
                    case "mana": r.mana = R.Int(v, a); break;
                    case "rev": r.rev = R.Str(v, a); break;
                    case "rooted": r.rooted = R.Bool(v, a); break;
                    case "sang": r.sang = R.Int(v, a); break;
                    case "scorch": r.scorch = R.Int(v, a); break;
                    case "scorchBy": r.scorchBy = R.Int(v, a); break;
                    case "scorchT": r.scorchT = SR.Opt(v, a, R.Int); break;
                    case "scrap": r.scrap = R.Int(v, a); break;
                    case "seed": r.seed = R.Int(v, a); break;
                    case "shock": r.shock = Shock.Read(v, a); break;
                    case "soulT": r.soulT = R.Int(v, a); break;
                    case "tb": r.tb = R.Bool(v, a); break;
                    case "tideT": r.tideT = R.Int(v, a); break;
                    case "wingN": r.wingN = R.Int(v, a); break;
                    case "wingT": r.wingT = R.Int(v, a); break;
                    default: throw at.Unknown(k);
                }
            }
            return r;
        }
    }

    // keep.burns[] · keep.curse.<종류>[] — { n, t, by } (by: 건 유닛 uid 또는 null)
    public sealed class KeepMark : ICanon
    {
        public int n, t;
        public JsNullable<int> by;

        public KeepMark Clone() { return (KeepMark)MemberwiseClone(); }

        public void WriteCanon(CanonWriter w)
        {
            w.BeginObject(); w.Prop("by", by); w.Prop("n", n); w.Prop("t", t); w.EndObject();
        }

        internal static KeepMark Read(JToken tok, At at)
        {
            var o = R.Obj(tok, at); SR.Need(o, at, "n", "t"); var r = new KeepMark();
            foreach (var p in o.Properties())
            {
                var k = p.Name; var v = p.Value; var a = at.Key(k);
                switch (k)
                {
                    case "by": r.by = SR.Opt(v, a, R.Int); break;
                    case "n": r.n = R.Int(v, a); break;
                    case "t": r.t = R.Int(v, a); break;
                    default: throw at.Unknown(k);
                }
            }
            return r;
        }
    }

    // keep.shock — [감전 N] { turn: 다음 턴, n }
    public sealed class Shock : ICanon
    {
        public int n, turn;

        public Shock Clone() { return (Shock)MemberwiseClone(); }

        public void WriteCanon(CanonWriter w) { w.BeginObject(); w.Prop("n", n); w.Prop("turn", turn); w.EndObject(); }

        internal static Shock Read(JToken t, At at)
        {
            var o = R.Obj(t, at); SR.Need(o, at, "n", "turn"); var r = new Shock();
            foreach (var p in o.Properties())
            {
                var k = p.Name; var v = p.Value; var a = at.Key(k);
                switch (k)
                {
                    case "n": r.n = R.Int(v, a); break;
                    case "turn": r.turn = R.Int(v, a); break;
                    default: throw at.Unknown(k);
                }
            }
            return r;
        }
    }

    // keep.blood — [피의 맹세] { turn: 다음 턴, v: [{ a, n }] }
    public sealed class KeepBlood : ICanon
    {
        public int turn;
        public List<KeepBloodVal> v;

        public KeepBlood Clone()
        {
            var c = (KeepBlood)MemberwiseClone();
            c.v = JsonCopy.List(v, x => x.Clone());
            return c;
        }

        public void WriteCanon(CanonWriter w) { w.BeginObject(); w.Prop("turn", turn); w.Prop("v", v); w.EndObject(); }

        internal static KeepBlood Read(JToken t, At at)
        {
            var o = R.Obj(t, at); SR.Need(o, at, "turn"); var r = new KeepBlood();
            foreach (var p in o.Properties())
            {
                var k = p.Name; var val = p.Value; var a = at.Key(k);
                switch (k)
                {
                    case "turn": r.turn = R.Int(val, a); break;
                    case "v": r.v = R.List(val, a, KeepBloodVal.Read); break;
                    default: throw at.Unknown(k);
                }
            }
            return r;
        }
    }

    // keep.blood.v[] — { a: 공격 +, n: 피를 준 카드 id }
    public sealed class KeepBloodVal : ICanon
    {
        public int a;
        public string n;

        public KeepBloodVal Clone() { return (KeepBloodVal)MemberwiseClone(); }

        public void WriteCanon(CanonWriter w) { w.BeginObject(); w.Prop("a", a); w.Prop("n", n); w.EndObject(); }

        internal static KeepBloodVal Read(JToken t, At at)
        {
            var o = R.Obj(t, at); SR.Need(o, at, "a"); var r = new KeepBloodVal();
            foreach (var p in o.Properties())
            {
                var k = p.Name; var v = p.Value; var ka = at.Key(k);
                switch (k)
                {
                    case "a": r.a = R.Int(v, ka); break;
                    case "n": r.n = R.Str(v, ka); break;
                    default: throw at.Unknown(k);
                }
            }
            return r;
        }
    }
}
