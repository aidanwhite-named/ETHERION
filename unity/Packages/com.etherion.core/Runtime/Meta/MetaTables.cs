using System.Collections.Generic;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Newtonsoft.Json.Linq;

namespace Etherion.Core.Meta
{
    // meta.json의 카드 한 장 — JS 규칙 함수의 결과를 내보낼 때 미리 계산한 값(관리자 상점 설정이 없을 때).
    //   grade = gradeOf(c) · maxCopies = maxCopiesOf(c) · cardPrice = cardPrice(c)(전투 보상 값)
    //   shopPriceBase = shopPriceBase(c)(코드가 정한 상점 값 — 실제 상점 값은 db.shop.c[id].price가 있으면 그것: JS shopPrice/shopPriceAdmin, 규칙으로 옮김)
    //   stockMax = stockMax(c)(관리자가 max를 정하지 않았을 때의 재고 최대) · tradable = shopTradable(c)
    public sealed class MetaCard
    {
        public string grade;
        public int maxCopies, cardPrice, shopPriceBase, stockMax;
        public bool tradable;
    }

    // Data/meta.json — 메타 규칙(Store · 경제 · 교역 · 레벨 · 순례 · 원정 · 보상 · 합성 · 수첩)이 읽는 표.
    // 모양은 tools/oracle/README.md "meta.json". 표는 JS 값 그대로의 JObject다(S1 — 사용자 기록처럼 열린 모양, 키 차례 = JS).
    // 읽기 전용으로만 쓴다: Tables · Data의 JToken을 고치지 않는다(GameData처럼 여러 판 · 요청이 나눠 쓴다).
    public sealed class MetaTables
    {
        public string Baseline;
        // 서버 문맥이 메타 파일을 읽은 차례(덮어쓰기 — level.js의 addGold, quests.js의 감싸기 — 가 이 차례로 쌓인다)
        public IReadOnlyList<string> Files;
        // 메타 파일이 만든 표(ECON · TRADE · LEVEL · QUEST …). 함수 칸은 빠져 있다(Functions)
        public JObject Tables;
        // 데이터 파일의 전역 가운데 대전 규칙은 안 쓰고 메타 규칙만 쓰는 것(UPGRADE_RETIRED · GONE_SWAP · DECK50_ADD · DECK_LISTS …)
        public JObject Data;
        public IReadOnlyList<string> CardFields;
        public OrderedMap<string, MetaCard> Cards;
        // 옮길 함수 이름(값은 내보내지 않음) · 코드 묶음 객체의 함수 이름 · 쓰지 않은 전역과 까닭
        public IReadOnlyList<string> Functions;
        public OrderedMap<string, List<string>> Code;
        public OrderedMap<string, string> Skipped;

        static readonly string[] Keys = { "baseline", "files", "tables", "data", "cardFields", "cards", "functions", "code", "skipped" };
        static readonly string[] Fields = { "grade", "maxCopies", "cardPrice", "shopPriceBase", "stockMax", "tradable" };

        // 표 하나(없으면 DataException)
        public JToken Table(string name)
        {
            JToken t;
            if (!Tables.TryGetValue(name, out t)) throw new DataException("meta.json: no table '" + name + "'");
            return t;
        }

        // 데이터 표 하나(없으면 DataException)
        public JToken DataTable(string name)
        {
            JToken t;
            if (!Data.TryGetValue(name, out t)) throw new DataException("meta.json: no data '" + name + "'");
            return t;
        }

        // 카드 한 장의 미리 계산한 값(없는 카드면 null — JS CARDS[id]가 없을 때처럼 부르는 쪽이 가린다)
        public MetaCard Card(string id)
        {
            MetaCard c;
            return id != null && Cards.TryGetValue(id, out c) ? c : null;
        }

        // cards = 같이 읽은 GameData의 카드(있으면 meta.cards의 카드가 모두 있는 카드인지 · 활성 카드가 모두 meta에 있는지 본다)
        public static MetaTables Read(string text, OrderedMap<string, CardDef> cards)
        {
            const string F = "meta.json";
            var at = new At(F, "");
            var o = R.Obj(R.Parse(text, F), at);
            var m = new MetaTables();
            var seen = new HashSet<string>();
            foreach (var p in o.Properties())
            {
                var k = p.Name; var v = p.Value; var a = at.Key(k); seen.Add(k);
                switch (k)
                {
                    case "baseline": m.Baseline = R.Str(v, a); break;
                    case "files": m.Files = R.StrList(v, a); break;
                    case "tables": m.Tables = R.Obj(v, a); break;
                    case "data": m.Data = R.Obj(v, a); break;
                    case "cardFields": m.CardFields = R.StrList(v, a); break;
                    case "cards": break;   // cardFields를 먼저 확인한 뒤 아래에서
                    case "functions": m.Functions = R.StrList(v, a); break;
                    case "code": m.Code = R.Map(v, a, R.StrList); break;
                    case "skipped": m.Skipped = R.Map(v, a, R.Str); break;
                    default: throw at.Unknown(k);
                }
            }
            foreach (var need in Keys) if (!seen.Contains(need)) throw at.Fail("missing key '" + need + "'");
            if (m.Baseline != CoreInfo.BaselineCommit)
                throw at.Fail("baseline '" + m.Baseline + "' differs from Core baseline '" + CoreInfo.BaselineCommit + "'");
            if (m.CardFields.Count != Fields.Length) throw at.Fail("cardFields must be [" + string.Join(", ", Fields) + "]");
            for (int i = 0; i < Fields.Length; i++)
                if (m.CardFields[i] != Fields[i]) throw at.Fail("cardFields must be [" + string.Join(", ", Fields) + "]");

            var ca = at.Key("cards");
            m.Cards = R.Map(o["cards"], ca, (t, a) =>
            {
                var row = R.Arr(t, a);
                if (row.Count != Fields.Length) throw a.Fail("'" + a.Path + "' must have " + Fields.Length + " values");
                return new MetaCard
                {
                    grade = R.Str(row[0], a.Idx(0)),
                    maxCopies = R.Int(row[1], a.Idx(1)),
                    cardPrice = R.Int(row[2], a.Idx(2)),
                    shopPriceBase = R.Int(row[3], a.Idx(3)),
                    stockMax = R.Int(row[4], a.Idx(4)),
                    tradable = R.Bool(row[5], a.Idx(5))
                };
            });
            if (cards != null)
            {
                // 시험이 카드를 더해 읽는 일(active:false로 더함)이 있어 수는 맞추지 않는다: meta의 카드는 모두 있는 카드, 활성 카드는 모두 meta에
                foreach (var kv in m.Cards)
                    if (!cards.ContainsKey(kv.Key)) throw ca.Fail("'cards' unknown card '" + kv.Key + "'");
                foreach (var kv in cards)   // js-ok: 활성 카드가 meta에 있는지 확인만
                    if (kv.Value.active && !m.Cards.ContainsKey(kv.Key)) throw ca.Fail("'cards' is missing active card '" + kv.Key + "'");
            }
            return m;
        }
    }
}
