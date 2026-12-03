using System.Collections.Generic;
using Etherion.Core.Canonical;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Etherion.Core.State;
using Newtonsoft.Json.Linq;

namespace Etherion.Core.Combat
{
    // 전투 기록 한 걸음(engine.js recPush 316-325가 X.rec에 넣는 것 — 화면 연출 · 정답 묶음 fights의 steps[]).
    //   { fx: Object.assign({}, fx), dur: dur || 450, floats: X.floats, logs: X.logs.concat(X.deaths), snap }
    // 다섯 열쇠 모두 늘 있다(fields.json "step").
    public sealed class Step : ICanon
    {
        public Fx fx;
        public int dur;
        public List<(JsIntStr target, string text, string cls)> floats;   // fl(X, target, text, cls): 떠오르는 글자(대상 = 유닛 uid 또는 "life0" · "crys1" …)
        public List<(string text, string cls)> logs;                       // lg(X, text, cls || "") · lgDeath(X, u)
        public Snap snap;

        public void WriteCanon(CanonWriter w)
        {
            w.BeginObject();
            w.Prop("dur", dur);
            if (floats != null)
            {
                w.Key("floats"); w.BeginArray();
                foreach (var f in floats) { w.BeginArray(); w.Value(f.target); w.String(f.text); w.String(f.cls); w.EndArray(); }
                w.EndArray();
            }
            w.Prop("fx", fx);
            if (logs != null)
            {
                w.Key("logs"); w.BeginArray();
                foreach (var l in logs) { w.BeginArray(); w.String(l.text); w.String(l.cls); w.EndArray(); }
                w.EndArray();
            }
            w.Prop("snap", snap);
            w.EndObject();
        }

        internal static Step Read(JToken t, At at)
        {
            var o = R.Obj(t, at); SR.Need(o, at, "fx", "dur", "floats", "logs", "snap"); var r = new Step();
            foreach (var p in o.Properties())
            {
                var k = p.Name; var v = p.Value; var x = at.Key(k);
                switch (k)
                {
                    case "dur": r.dur = R.Int(v, x); break;
                    case "floats": r.floats = R.List(v, x, ReadFloat); break;
                    case "fx": r.fx = Fx.Read(v, x); break;
                    case "logs": r.logs = R.List(v, x, ReadLog); break;
                    case "snap": r.snap = Snap.Read(v, x); break;
                    default: throw at.Unknown(k);
                }
            }
            return r;
        }

        // [대상, 글, cls] — 큰 묶음 전부가 [int|str, str, str]
        static (JsIntStr, string, string) ReadFloat(JToken t, At at)
        {
            var a = CR.Tuple(t, at, 3);
            return (CR.IntStr(a[0], at.Idx(0)), R.Str(a[1], at.Idx(1)), R.Str(a[2], at.Idx(2)));
        }

        // [글, cls] — 큰 묶음 전부가 [str, str]
        static (string, string) ReadLog(JToken t, At at)
        {
            var a = CR.Tuple(t, at, 2);
            return (R.Str(a[0], at.Idx(0)), R.Str(a[1], at.Idx(1)));
        }
    }

    // step.snap — 그 걸음 뒤의 판 그림.
    //   players: 플레이어마다 SnapPlayer · units: 전장 유닛 uid → it.t 깊은 복사 · toks: Object.assign({}, X.toks)(전투가 부른 토큰 uid → 카드 id).
    // units · toks의 열쇠는 uid(정수 꼴 글) — JS 객체는 정수 꼴 열쇠를 넣은 차례와 상관없이 수 오름차순으로 돈다(canon은 어차피 글 순으로 정렬).
    public sealed class Snap : ICanon
    {
        public List<SnapPlayer> players;
        public OrderedMap<string, UnitTurn> units;
        public OrderedMap<string, string> toks;

        public void WriteCanon(CanonWriter w) { w.BeginObject(); w.Prop("players", players); w.Prop("toks", toks); w.Prop("units", units); w.EndObject(); }

        internal static Snap Read(JToken t, At at)
        {
            var o = R.Obj(t, at); SR.Need(o, at, "players", "units", "toks"); var r = new Snap();
            foreach (var p in o.Properties())
            {
                var k = p.Name; var v = p.Value; var x = at.Key(k);
                switch (k)
                {
                    case "players": r.players = R.List(v, x, SnapPlayer.Read); break;
                    case "toks": r.toks = R.Map(v, x, R.Str); break;
                    case "units": r.units = R.Map(v, x, UnitTurn.Read); break;
                    default: throw at.Unknown(k);
                }
            }
            return r;
        }
    }

    // step.snap.players[] — recPush의 플레이어 그림:
    //   { field: 칸마다 uid 또는 null, life, crystals · burn · fell: 복사, reload, bonus: p.bonus || 0, light: p.light(천족 깃발만 — 없으면 열쇠 없음) }
    public sealed class SnapPlayer : ICanon
    {
        public List<int?> field;
        public int life;
        public List<string> crystals, burn, fell;
        public int reload, bonus;
        public int? light;

        public void WriteCanon(CanonWriter w)
        {
            w.BeginObject();
            w.Prop("bonus", bonus); w.Prop("burn", burn); w.Prop("crystals", crystals); w.Prop("fell", fell); w.Prop("field", field);
            w.Prop("life", life); w.Prop("light", light); w.Prop("reload", reload);
            w.EndObject();
        }

        internal static SnapPlayer Read(JToken t, At at)
        {
            var o = R.Obj(t, at); SR.Need(o, at, "field", "life", "crystals", "burn", "fell", "reload", "bonus"); var r = new SnapPlayer();
            foreach (var p in o.Properties())
            {
                var k = p.Name; var v = p.Value; var x = at.Key(k);
                switch (k)
                {
                    case "bonus": r.bonus = R.Int(v, x); break;
                    case "burn": r.burn = R.StrList(v, x); break;
                    case "crystals": r.crystals = R.StrList(v, x); break;
                    case "fell": r.fell = R.StrList(v, x); break;
                    case "field": r.field = R.List(v, x, (y, ya) => y.Type == JTokenType.Null ? (int?)null : R.Int(y, ya)); break;
                    case "life": r.life = R.Int(v, x); break;
                    case "light": r.light = R.Int(v, x); break;
                    case "reload": r.reload = R.Int(v, x); break;
                    default: throw at.Unknown(k);
                }
            }
            return r;
        }
    }

    // 정답 묶음의 전투 기록 JSON → 모델(시험 · 도구가 쓴다). 엄격하다: 모르는 열쇠 · 틀린 형 · 빠진 필수 열쇠는 DataException(길을 적는다).
    //   예: "fight vanilla-0000: unknown key 'steps[2].fx.zzz'"
    internal static class StepJson
    {
        // fights 한 줄(또는 steps를 가진 객체 — matches timeline의 combat 사건)의 steps. 다른 열쇠는 보지 않는다.
        public static List<Step> ReadSteps(string fightLineJson)
        {
            JObject o; At at;
            Root(fightLineJson, out o, out at);
            var st = o.Property("steps");
            if (st == null) throw at.Fail("missing key 'steps'");
            return R.List(st.Value, at.Key("steps"), Step.Read);
        }

        // fights 한 줄의 after(전투 뒤 플레이어 전체 — 전투 복제본 꼴)
        public static List<Player> ReadAfter(string fightLineJson)
        {
            JObject o; At at;
            Root(fightLineJson, out o, out at);
            var af = o.Property("after");
            if (af == null) throw at.Fail("missing key 'after'");
            return R.List(af.Value, at.Key("after"), Player.Read);
        }

        // fights 한 줄의 sides(전투 앞 두 편 — 기록기 fight()의 입력)
        public static List<Player> ReadSides(string fightLineJson)
        {
            JObject o; At at;
            Root(fightLineJson, out o, out at);
            var sd = o.Property("sides");
            if (sd == null) throw at.Fail("missing key 'sides'");
            return R.List(sd.Value, at.Key("sides"), Player.Read);
        }

        // 걸음 하나
        public static Step ReadStep(string stepJson)
        {
            return Step.Read(R.Parse(stepJson, "step"), new At("step", ""));
        }

        static void Root(string json, out JObject o, out At at)
        {
            var t = R.Parse(json, "fight");
            o = t as JObject;
            if (o == null) throw new DataException("fight: line must be a JSON object");
            var id = o["id"];
            at = new At(id != null && id.Type == JTokenType.String ? "fight " + (string)id : "fight", "");
        }
    }

    // 전투 기록 읽기 도우미(Data의 R · State의 SR에 더해)
    internal static class CR
    {
        public static JsIntStr IntStr(JToken t, At at)
        {
            if (t.Type == JTokenType.String) return JsIntStr.FromString((string)t);
            if (t.Type == JTokenType.Integer || t.Type == JTokenType.Float)
            {
                try { return JsIntStr.FromInt(R.Int(t, at)); }
                catch (DataException) { }   // 정수가 아닌 수 · 범위 밖 — 아래에서 이 자리의 형으로 다시 던진다
            }
            throw at.Wrong("integer or string", t);
        }

        // 길이가 정해진 배열(JSON 튜플)
        public static JArray Tuple(JToken t, At at, int n)
        {
            var a = R.Arr(t, at);
            if (a.Count != n) throw at.Fail("'" + at.Path + "' must be an array of " + n + " (got " + a.Count + ")");
            return a;
        }
    }
}
