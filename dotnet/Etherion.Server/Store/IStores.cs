using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace Etherion.Server.Store
{
    // 저장소 인터페이스 (설계 5.5 · 계획 Task 3) — 파일 전체를 한 덩어리로 다루지 않는다.
    //   첫 구현 JsonDb는 맨 위 JObject 하나(Node db와 같은 모양)를 갖고, 아래 저장소들은 그 안의 자리를 보는 얇은 창이다.
    //   값은 JObject 그대로(S1) — 돌려준 JObject를 고치면 db가 고쳐진다(Node처럼). 고친 뒤에는 IDbWriter.MarkDirty().
    //   PostgreSQL 구현은 저장소마다 따로 짠다(이번 범위 밖).

    // db.users — 이름 → 사용자 기록
    public interface IUsers
    {
        JObject Get(string id);          // 없으면 null (자기 키만 — 프로토타입 이름 없음)
        bool Has(string id);
        void Put(string id, JObject u);
        bool Remove(string id);
        IEnumerable<KeyValuePair<string, JObject>> All();   // Object.keys 차례
        int Count { get; }
    }

    // db.sessions — 토큰 해시 → { uid, at, seen, clients }
    public interface ISessions
    {
        JObject Get(string key);
        void Put(string key, JObject s);
        bool Remove(string key);
        IEnumerable<KeyValuePair<string, JObject>> All();
        int Count { get; }
    }

    // auth.js: db.emails · db.codes · db.tickets · db.nameHold (없거나 객체가 아니면 {}로 — makeAuth와 같음)
    public interface IAuthBox
    {
        JObject Emails { get; }
        JObject Codes { get; }
        JObject Tickets { get; }
        JObject NameHold { get; }
    }

    // db.trade — 교역 규칙(TradeLocal)이 통째로 다루는 덩어리 (null일 수 있음)
    public interface ITradeStore
    {
        JToken Trade { get; set; }
    }

    // billing.js: db.orders · db.paidTid · db.gone
    public interface IOrders
    {
        JObject Orders { get; }
        JObject PaidTid { get; }
        JObject Gone { get; }
    }

    // lobby.js: db.notices = { ver, list } (모양이 아니면 { ver: 1, list: [] })
    public interface INotices
    {
        JObject Notices { get; }
    }

    // db.stock · db.shop (상점 재고 · 설정 — shop은 null일 수 있음)
    public interface IShop
    {
        JObject Stock { get; }
        JToken Shop { get; set; }
    }

    // db.matches — 검산 판
    public interface IMatchStore
    {
        JObject Matches { get; }
    }

    // db.bots — 서버 봇 ({ ids: [] } — bots/index.js)
    public interface IBotStore
    {
        JObject Bots { get; }
    }

    // 맨 위 값: v · created · rev · adminTag, 그리고 모르는 맨 위 키(그대로 지킨다)
    public interface IMeta
    {
        JToken V { get; }
        JToken Created { get; }
        double Rev { get; }
        string AdminTag { get; set; }
        IEnumerable<string> UnknownKeys();
        // Core 메타 규칙은 Node Store.data처럼 맨 위 db 하나를 본다
        JObject Root { get; }
    }

    public interface IDbWriter
    {
        void MarkDirty();    // rev++ · 300ms 뒤 쓰기
        void WriteNow();     // 바뀐 것이 있으면 바로 쓰기
    }
}
