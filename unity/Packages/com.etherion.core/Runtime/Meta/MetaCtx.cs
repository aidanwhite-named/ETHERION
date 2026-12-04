using System;
using System.Collections.Generic;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Newtonsoft.Json.Linq;

namespace Etherion.Core.Meta
{
    // JS가 던지는 TypeError 자리(예: 글이 아닌 이름에 .trim()). 규칙이 던지면 JS처럼 그 자리까지 고친 것은 남는다
    public sealed class JsError : Exception
    {
        public JsError(string msg) : base(msg) { }
    }

    // 메타 규칙이 나눠 쓰는 읽기 전용 자료(GameData + meta.json에서 한 번 만든 것). 여러 요청 · 스레드가 하나를 나눠 쓴다.
    public sealed class MetaData
    {
        public readonly GameData D;
        public readonly MetaTables M;
        // JS Object.keys(CARDS) 차례(meta.json cards 차례 = 서버 문맥의 CARDS 넣은 차례) — R17: GameData.CARDS는 깃발 파일 차례라 다르다
        public readonly IReadOnlyList<CardDef> CardsJs;
        // JS CARD_LIST 차례(활성 카드, CardsJs와 같은 차례)
        public readonly IReadOnlyList<CardDef> CardListJs;
        // LEVEL.table (table[L] = Lv L이 되는 누적 경험치)
        public readonly IReadOnlyList<double> LevelTable;
        public readonly int LevelMax;
        public readonly IReadOnlyList<string> GroupIds;

        public MetaData(GameData d)
        {
            if (d == null) throw new ArgumentNullException("d");
            if (d.Meta == null) throw new DataException("meta.json is not loaded (GameData.Meta is null)");
            D = d; M = d.Meta;
            var all = new List<CardDef>();
            var list = new List<CardDef>();
            foreach (var kv in M.Cards)
            {
                var c = D.CARDS[kv.Key];
                all.Add(c);
                if (c.active) list.Add(c);
            }
            CardsJs = all.AsReadOnly();
            CardListJs = list.AsReadOnly();
            var lv = (JObject)M.Table("LEVEL");
            var t = new List<double>();
            foreach (var x in (JArray)lv["table"]) t.Add(Js.Num(x));
            LevelTable = t.AsReadOnly();
            LevelMax = JsMath.ToInt32(Js.Num(lv["max"]));
            var g = new List<string>();
            foreach (var kv in D.T.GROUPS) g.Add(kv.Key);
            GroupIds = g.AsReadOnly();
        }

        public JToken T(string name) { return M.Table(name); }
        public JToken DataT(string name) { return M.DataTable(name); }

        // CARDS[id] (없거나 id가 글이 아니면 null)
        public CardDef Card(string id)
        {
            CardDef c;
            return id != null && D.CARDS.TryGetValue(id, out c) ? c : null;
        }

        public GroupDef Group(string g)
        {
            GroupDef x;
            return g != null && D.T.GROUPS.TryGetValue(g, out x) ? x : null;
        }

        public MetaCard MC(string id) { return M.Card(id); }
    }

    // 메타 규칙 한 번 부르기의 문맥(JS 서버 규칙 문맥의 Store.data · Store.user() · Date.now · Math.random 자리).
    //   static 가변 상태 없음 — 요청마다(또는 서버의 단일 큐에서) 이것 하나를 만들어 넘긴다.
    public sealed class MetaCtx
    {
        public readonly MetaData MD;
        public GameData D { get { return MD.D; } }

        // Store.data (맨 위 db)
        public JObject Db;
        // Store.user() — 지금 요청한 모험가(없으면 null)
        public JObject Cur;
        // TradeLocal.server (서버는 늘 true)
        public bool TradeServer = true;
        // 지역 시간대(ms, 지역 − UTC). 하루 · 주 · 시즌 열쇠가 지역 시각 — 운영 · 정답은 Asia/Seoul(+9시간, 서머타임 없음)
        public double TzOffsetMs = 9 * 3600000.0;
        // Store._srvCall (rewards.js matchSrvEnd가 matchEnd를 부르는 동안만 참 — 이 부르기 하나의 상태)
        public bool SrvCall;
        // MetaApi 인자 자리의 { "$user": id }를 모험가 객체로 바꾸는가(정답 기록기의 꼴). 서버는 끈다 — 기기가 보낸 인자는 JS처럼 그대로
        public bool UserRefs = true;

        readonly Func<double> _clock;
        readonly Func<double> _random;

        public MetaCtx(MetaData md, JObject db, Func<double> clock, Func<double> random)
        {
            MD = md; Db = db; _clock = clock; _random = random;
        }

        // Date.now()
        public double Now() { return _clock(); }
        // Math.random()
        public double Random() { return _random(); }

        // Store.data.users (없으면 만들지 않는다 — null)
        public JObject Users { get { return Js.AsObj(Js.Get(Db, "users")); } }

        // Store.data.users[id] (모험가 객체 아니면 null)
        public JObject UserById(string id)
        {
            if (id == null) return null;
            return Js.AsObj(Js.Get(Users, id));
        }
    }
}
