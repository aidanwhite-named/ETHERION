using System;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Newtonsoft.Json.Linq;

namespace Etherion.Core.State
{
    // 정답 묶음의 state JSON → 판(시험 · 도구가 쓴다). 엄격하다: 모르는 열쇠 · 틀린 형 · 빠진 필수 열쇠는 DataException(길을 적는다).
    //   예: "state: unknown key 'players[0].field[2].t.keep.zzz'"
    internal static class StateJson
    {
        public static Match ReadMatchState(string json, GameData d)
        {
            if (d == null) throw new ArgumentNullException("d");
            return Match.ReadState(R.Parse(json, "state"), new At("state", ""), d);
        }
    }

    // 상태 읽기 도우미(Data의 R에 더해)
    internal static class SR
    {
        // 늘 있어야 하는 열쇠(값형 필드 — 없으면 0 · false로 조용히 바뀌어 canon이 달라지므로)
        public static void Need(JObject o, At at, params string[] keys)
        {
            foreach (var k in keys)
                if (o.Property(k) == null) throw at.Fail("'" + (at.Path.Length == 0 ? "(root)" : at.Path) + "' missing key '" + k + "'");
        }

        // null이면 JS null, 아니면 값
        public static JsNullable<T> Opt<T>(JToken t, At at, Func<JToken, At, T> read)
        {
            return t.Type == JTokenType.Null ? JsNullable<T>.Null : JsNullable<T>.Of(read(t, at));
        }

        public static JsBoolStr BoolStr(JToken t, At at)
        {
            if (t.Type == JTokenType.Boolean) return JsBoolStr.FromBool((bool)t);
            if (t.Type == JTokenType.String) return JsBoolStr.FromString((string)t);
            throw at.Wrong("boolean or string", t);
        }
    }
}
