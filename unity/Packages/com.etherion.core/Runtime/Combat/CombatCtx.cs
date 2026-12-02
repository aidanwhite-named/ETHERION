using System;
using System.Collections.Generic;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Etherion.Core.State;

namespace Etherion.Core.Combat
{
    // 전투 하나의 맥락 X(engine.js ctx 282-286 + 전투 중 engine.js가 X에 붙이는 칸). 필드만 — 동작은 Task 8.
    // 필드 이름 = JS 속성 이름. JS 전역 RNG(ctx가 정한다) · CARDS · RULES는 인스턴스 칸 RNG · D로 옮긴다(static 가변 상태 금지).
    public sealed class CombatCtx
    {
        // ---------- JS 전역 → 인스턴스 ----------
        public GameData D;                    // CARDS · RULES …(읽기 전용)
        public Func<double> RNG;              // ctx: opts.seed != null ? mulberry32(opts.seed) : RNG_GAME(판 난수 GRand)
        public Func<double> RNG_GAME;         // JS RNG_GAME(= GRand) — resetRng가 RNG를 이것으로 되돌린다(CtxOpts.gameRand)
        public MatchRules CRULES;             // JS 전역 CRULES(setCombatRules — 판 규칙 G.rules, 없으면 {}): baseStats · applyCoins가 읽는다(CtxOpts.crules)

        // ---------- ctx(P, ai, turn, rec, opts)가 만드는 칸 ----------
        public Player[] P;                    // 두 플레이어(전투 복제본 — fields.json "combatPlayer")
        public int ai;                        // 공격하는 플레이어 번호
        public int turn;
        public List<Step> rec;                // 기록(화면 연출 · 정답) — null이면 기록하지 않는다(컴퓨터의 미리 셈). fl · lg · brokeCard도 rec이 있을 때만
        public List<(JsIntStr target, string text, string cls)> floats;   // 다음 step까지 모은 떠오르는 글자 → Step.floats
        public List<(string text, string cls)> logs;                       // 다음 step까지 모은 기록 줄 → Step.logs
        public int direct;                    // 직접 공격 피해 합
        public bool[] broke;                  // [false, false]
        public List<BrokenCard> broken;       // 전투로 부서진 카드(brokeCard) — 서버 검산 · 경제가 센다
        public int clashN;                    // 맞붙음 번호(코인 열쇠 "clashN:uid:g")
        public OrderedMap<int, List<ClashCoin>> defFix;   // 방어 유닛 uid → 처음 맞붙을 때 던진 코인(이 전투 동안 고정, clashCoins keep)
        public OrderedMap<string, bool> over;            // opts.over || null — "교전번호:유닛uid:동전번호" → 다시 던진 면
        public MatchRules rules;              // opts.rules || {}
        public OrderedMap<string, string> toks;           // 전투가 부른 토큰 uid → 카드 id(정수 꼴 열쇠 — JS는 수 오름차순으로 돈다) → Snap.toks
        public int tokN;                      // 토큰 uid 번호(tokUid)
        public List<(string text, string cls)> deaths;    // "OO 쓰러짐" 줄 — step이 logs 뒤에 붙인다(lgDeath)

        // ---------- 전투 중에 붙는 칸(JS: 처음엔 없음 — 여기서는 null · 0 · false) ----------
        public Player A;                      // 공격하는 플레이어(runCombatCore — 빼앗기가 대기 마법의 주인을 바꿀 때)
        public List<PendSpell> pend;          // 발동을 기다리는 전장 마법
        public int casting;                   // 발동 중인 마법 깊이(castSpell) — 0이 아니면 새 오라 연출을 미룬다
        public int? castBy;                   // 지금 발동 중인 마법의 플레이어 번호([전도] · [저주 면역])
        public List<AuraNote> auraFx;         // 이번 걸음에서 새로 켜지거나 커진 레어 오라(auraNote) — step이 따로 보인다
        public CardInst[] clash;              // 이 맞붙음의 [공격 유닛, 방어 유닛]([치유] · [너울]) — 끝나면 null
        public int[] dhit;                    // 플레이어마다 이번 턴 직접 공격을 받았나(0/1)
        public OrderedMap<string, JsNumBool> eyeCast;     // 이번 마법의 [폭풍의 눈] 빗나감(uid → 참/거짓) · [마력 흡수]("a"+uid → 1)
        public int opHit;                     // 앞 효과가 맞힌 대상 수(ifPrev)
        public int negated;                   // [무효]로 부순 상대 마법 수(ifNeg)
        public OrderedMap<int, int> negBy;    // 마법 uid → 그 마법이 무효로 한 장수(negBuff)
        public bool linkSolo;                 // 지금 효과가 한 대상만 치는가([연결] 나눔)
        public int[] paid;                    // 플레이어마다 이번 턴 마법에 낸 생명(제물)
        public Offer offerNow;                // 지금 발동 중인 마법의 [제물] 증표
        public List<Offer> offers;            // 이번 전투의 [제물] 증표들
        public OrderedMap<int, List<string>> died;        // 플레이어 번호 → 쓰러져 소각장으로 간 카드 id(되살리기 · 되돌리기가 뺀다)
        public List<UAfter> uAfter;           // 쓰러진 유닛을 치운 뒤 부를 것(uPreSweep → uPostSweep)
        public OrderedMap<int, CardInst> bleedSrc;        // [출혈]을 건 유닛 uid → 그 유닛(먼저 치워져도 쓰러뜨린 이를 찾는다)
        public int? tokFrom;                  // 토큰을 부른 카드 uid
        public A2Blk a2Blk;                   // [응보의 빛]: 이번 턴 막은 피해
        public OrderedMap<int, List<int>> a2Ret;          // [응보의 빛] 발동 대기(플레이어 번호 → 목록)
        public bool[] a2Wound;                // [성흔] 켠 플레이어
        public bool[] a2Mar;                  // [순교] 켠 플레이어
        public int[] a2LightGot;              // [새벽빛] 이번 셈에 모은 빛
        public int?[] a2LifeAt;               // [새벽빛] 셈 시작 때 생명(빛이 없는 플레이어는 null)
        public OrderedMap<int, List<int>> g1Vic;          // [승리의 함성] 대기(플레이어 번호 → per 목록)
        public bool g1Oath;                   // [피의 맹세]를 이번 전투에 맺었나
    }

    // X.broken[] — { p: 플레이어 번호, id: 카드, how: "unit" · "item" · "spell" … }
    public sealed class BrokenCard
    {
        public int p;
        public string id, how;
    }

    // X.pend[] — 발동을 기다리는 전장 마법 { p: 주인, it: 카드, who: "atk" · "def", k: 칸 번호(1부터) }
    public sealed class PendSpell
    {
        public Player p;
        public CardInst it;
        public string who;
        public int k;
    }

    // X.auraFx[] — auraNote(engine.js 1960-1976): { uid, name, d: 보일 몫(수 또는 true), tv: 실제로 바뀐 t, prev: 바뀌기 전 t.au 또는 null, by }
    public sealed class AuraNote
    {
        public int uid;
        public string name;
        public OrderedMap<string, JsNumBool> d;
        public OrderedMap<string, int> tv;
        public Aura prev;
        public List<AuraNoteBy> by;
    }

    // X.auraFx[].by[] — 오라를 준 레어 { u: uid, nm: 이름 }
    public sealed class AuraNoteBy
    {
        public int u;
        public string nm;
    }

    // X.offerNow · X.offers[] — [제물] 증표(abOfferOpen): { id, p: 낸 플레이어, n: 바친 생명, name: 마법 이름, uids: 증표 유닛, done }
    public sealed class Offer
    {
        public int id, p, n;
        public string name;
        public List<int> uids;
        public bool done;
    }

    // X.uAfter[] — 치운 뒤 부를 것(uPreSweep): { p, id?: 부를 토큰, after?: 그 유닛 뒤에, keep?: 토큰의 keep, kegs?, dawn?: 카드 id, why }
    public sealed class UAfter
    {
        public Player p;
        public string id;
        public CardInst after;
        public Keep keep;
        public bool? kegs;
        public string dawn;
        public string why;
    }

    // X.a2Blk — { turn, v: [플레이어마다 막은 피해] }
    public sealed class A2Blk
    {
        public int turn;
        public int[] v;
    }
}
