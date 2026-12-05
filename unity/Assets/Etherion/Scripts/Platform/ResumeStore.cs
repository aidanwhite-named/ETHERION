using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Etherion.Core.Data;
using Etherion.Core.Flow;
using Etherion.Core.Js;
using Etherion.Core.State;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Etherion.Client
{
    // 3단계 Task 12: 이어하기(웹 Resume RJ:22-86) — 컴퓨터 판의 시드 · 덱(단체) · 컴퓨터 수준과 사람 쪽 기록(vlog)을 persistentDataPath/resume.json에.
    //   12시간 지나면 버린다. 다시 세울 때는 같은 cfg로 새 판을 열고 기록을 차례로 다시 둔다(ResumeRunner) — 컴퓨터 수는 같은 시드라 같게 나온다.
    public sealed class ResumeData
    {
        public long savedAt;          // 유닉스 ms
        public long seed;
        public string g0, g1, level;
        // 6단계 Task 3: 대기실에서 연 판 — 내 저장 덱 · 컴퓨터 맞춤 덱(차례 그대로) · 이름. 없으면 두 깃발의 기본 덱(연습 대전)
        public List<CardN> c0, c1;
        public string n0, n1;
        public bool exp;              // 6단계 Task 12: 원정 판(판 규칙 rules · 끝나면 원정 진행 · 다시 하기 없음)
        public Etherion.Core.State.MatchRules rules;
        public string dv;             // 7단계 Task 2: 판을 시작할 때의 데이터 버전 — 데이터가 바뀌었으면 이어 두지 않는다(같은 시드 · 수라도 판이 달라짐)
        public string mid;            // 6단계 Task 9: 서버가 준 판 번호(matchStart — 끝나면 matchEnd로 검산 · 보상). 없으면 보상 없는 판
        public sealed class CardN { public string id; public int n; }
        public int turn;              // 저장할 때의 턴 · 기다리던 것(Mulligan · Prep · Combat) — 기록 끝의 전투가 이미 끝난 것인지 가린다
        public string need;
        public List<Line> log = new List<Line>();

        // vlog 한 줄(VlogEntry를 JSON으로 — a는 정수 · null · 정수 목록)
        public sealed class Line
        {
            public string t, fn;
            public List<object> a;
            public List<int> u;
            public int? turn, n, p, uid, idx;
        }
    }

    public static class ResumeStore
    {
        public const double MaxMs = 12 * 3600 * 1000.0;
        public static string FilePath { get { return Path.Combine(Application.persistentDataPath, "resume.json"); } }
        public static long NowMs { get { return DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(); } }

        public static ResumeData From(MatchCfg cfg, string level, IEnumerable<VlogEntry> vlog, long nowMs, int turn = 0, string need = null)
        {
            return new ResumeData
            {
                turn = turn, need = need,
                savedAt = nowMs, seed = cfg.seed.HasValue ? (long)cfg.seed.Value : 0, g0 = cfg.p0.group, g1 = cfg.p1.group, level = level,
                log = (vlog ?? Enumerable.Empty<VlogEntry>()).Select(e => new ResumeData.Line { t = e.t, fn = e.fn, a = e.a != null ? new List<object>(e.a) : null, u = e.u != null ? new List<int>(e.u) : null, turn = e.turn, n = e.n, p = e.p, uid = e.uid, idx = e.idx }).ToList(),
            };
        }

        public static string ToJson(ResumeData d) { return JsonConvert.SerializeObject(d); }

        // 망가졌거나 12시간이 지났으면 null
        public static ResumeData FromJson(string json, long nowMs)
        {
            try
            {
                var d = JsonConvert.DeserializeObject<ResumeData>(json);
                if (d == null || d.g0 == null || d.g1 == null) return null;
                if (nowMs - d.savedAt > MaxMs || nowMs < d.savedAt - 60000) return null;
                return d;
            }
            catch (Exception) { return null; }
        }

        // 판을 여는 cfg(MatchScreen.NewGame과 같은 모양)
        public static MatchCfg Cfg(GameData D, ResumeData d)
        {
            SideCfg S(string name, string grp, List<ResumeData.CardN> cards, bool ai) => new SideCfg { name = name, group = grp, cards = cards != null ? Map(cards) : JsonCopy.IntMap(D.STARTER_DECKS[grp]), isAI = ai, ai = ai ? JsNullable<string>.Of(d.level) : JsNullable<string>.Null };
            return new MatchCfg { mode = "ai", speed = 1, seed = d.seed, verify = true, p0 = S(d.n0 ?? "나", d.g0, d.c0, false), p1 = S(d.n1 ?? "상대", d.g1, d.c1, true), rules = d.rules != null ? d.rules.Clone() : null };
        }

        public static OrderedMap<string, int> Map(List<ResumeData.CardN> l) { var m = new OrderedMap<string, int>(); foreach (var x in l) m[x.id] = x.n; return m; }
        public static List<ResumeData.CardN> List(OrderedMap<string, int> m) { var l = new List<ResumeData.CardN>(); foreach (var kv in m) l.Add(new ResumeData.CardN { id = kv.Key, n = kv.Value }); return l;
        }

        public static List<VlogEntry> Entries(ResumeData d)
        {
            return d.log.Select(x => new VlogEntry { t = x.t, fn = x.fn, a = x.a != null ? x.a.Select(Plain).ToList() : null, u = x.u, turn = x.turn, n = x.n, p = x.p, uid = x.uid, idx = x.idx }).ToList();
        }

        // JSON에서 온 값: 정수 → int, 배열 → List<object>, null 그대로
        static object Plain(object v)
        {
            if (v == null) return null;
            if (v is JValue jv) return Plain(jv.Value);
            if (v is JArray ja) return ja.Select(x => Plain(x)).ToList();
            if (v is long l && l >= int.MinValue && l <= int.MaxValue) return (int)l;
            if (v is double db && Math.Abs(db - Math.Round(db)) < 1e-9) return (int)Math.Round(db);
            return v;
        }

        public static void Save(ResumeData d)
        {
            if (d != null && d.dv == null) d.dv = DataBundle.Version;
            try { File.WriteAllText(FilePath, ToJson(d)); } catch (Exception e) { Debug.LogWarning("resume save: " + e.Message); }
        }

        public static ResumeData Load()
        {
            try
            {
                var d = File.Exists(FilePath) ? FromJson(File.ReadAllText(FilePath), NowMs) : null;
                return d != null && d.dv != null && d.dv != DataBundle.Version ? null : d;   // 데이터가 바뀜 → 이어 두지 않음
            }
            catch (Exception) { return null; }
        }

        public static void Clear() { try { if (File.Exists(FilePath)) File.Delete(FilePath); } catch (Exception) { } }
    }

    // 기록을 판에 다시 둔다(속도 0). Step()을 되풀이해 부르고, 거짓이 되면(기록이 끝나 사람 차례) 화면이 손을 넘겨받는다.
    //   컴퓨터 생각은 MatchSession의 작업 스레드 — 기다리는 동안엔 참을 돌려준다(부르는 쪽이 메인 스레드 일을 돌림).
    //   멀리건 중에 나갔으면 그 멀리건부터, 전투 중이었으면 그 전투는 다시 던지기 없이(코인 물음 "아니요") 화면이 재생한다.
    public sealed class ResumeRunner
    {
        readonly MatchSession s;
        readonly List<VlogEntry> log;
        readonly int stopTurn;
        readonly string stopNeed;
        public bool Live { get; private set; }
        public int Left { get { return log.Count; } }

        // stopTurn · stopNeed: 저장할 때 판이 있던 곳(ResumeData.turn · need) — 거기까지는 기록이 끝나도 전투를 마저 끝낸다
        public ResumeRunner(MatchSession s, List<VlogEntry> log, int stopTurn = 0, string stopNeed = null) { this.s = s; this.log = log; this.stopTurn = stopTurn; this.stopNeed = stopNeed; }

        bool AtStop { get { return stopNeed == null || (s.M.turn >= stopTurn && s.Need.kind.ToString() == stopNeed); } }

        int Me { get { return s.Me; } }

        public bool Step()
        {
            if (Live) return false;
            var n = s.Need;
            if (n.kind == NeedKind.Over) { Live = true; return false; }
            if (s.Combat != null)
            {
                var run = s.Combat;
                while (run.Pending != null && run.PendingPlayer == Me)
                {
                    var q = run.Pending;
                    int at = log.FindIndex(e => e.t == "coin" && e.turn == s.M.turn && e.n == q.n && e.uid == q.uid && e.idx == q.idx && (e.p == null || e.p == Me));
                    if (at >= 0) log.RemoveAt(at);
                    s.AnswerCoin(at >= 0);
                }
                DropCoins();
                if (log.Count == 0 && AtStop) { Live = true; return false; }   // 전투 중에 나갔다: 이 전투는 화면이 재생한다
                s.CombatDone();
                return true;
            }
            if (s.PendingAiActs != null) { while (s.ApplyNextAiAct()) { } return true; }
            if (s.AiThinking || s.Paused) return true;
            DropCoins();
            if (log.Count == 0 && (AtStop || n.who == Me)) { Live = true; return false; }
            if (n.kind == NeedKind.Mulligan && n.who == Me)
            {
                var e = log[0];
                if (e.t != "mull") { s.Mulligan(new List<int>()); return true; }
                log.RemoveAt(0);
                var hand = s.M.players[Me].hand.Select(h => h.uid).ToList();
                s.Mulligan((e.u ?? new List<int>()).Where(hand.Contains).ToList());
                return true;
            }
            if (n.kind == NeedKind.Prep && n.who == Me)
            {
                while (log.Count > 0)
                {
                    var e = log[0];
                    if (e.t == "ready") { log.RemoveAt(0); s.Ready(); return true; }
                    if (e.t != "act") { log.RemoveAt(0); continue; }
                    log.RemoveAt(0);
                    s.Act((m, p) => Apply(m, p, e));
                }
                Live = true; return false;   // 준비 도중에 나갔다: 여기서부터 사람이
            }
            Live = true; return false;
        }

        // 6단계 Task 8 다시보기: 사람 수를 한 번에 하나만 둔다(멀리건 · 준비 행동 하나 · 준비 완료). 전투 · 컴퓨터 수 · 생각 · 띠는 화면이 평소대로 보인다.
        //   참 = 하나 두었다(다음 수는 박자 뒤), 거짓 = 둘 것이 없다(기다리는 중이거나 끝 — Live를 보라).
        public bool ViewStep()
        {
            if (Live) return false;
            var n = s.Need;
            if (n.kind == NeedKind.Over) { Live = true; return false; }
            if (s.Combat != null || s.PendingAiActs != null || s.AiThinking || s.Paused) return false;
            if (n.who != Me) return false;
            DropCoins();
            if (log.Count == 0) { Live = true; return false; }   // 기록이 끝났다(항복 · 나가기로 끝난 판)
            if (n.kind == NeedKind.Mulligan)
            {
                var e = log[0];
                if (e.t != "mull") { s.Mulligan(new List<int>()); return true; }
                log.RemoveAt(0);
                var hand = s.M.players[Me].hand.Select(h => h.uid).ToList();
                s.Mulligan((e.u ?? new List<int>()).Where(hand.Contains).ToList());
                return true;
            }
            if (n.kind == NeedKind.Prep)
            {
                while (log.Count > 0)
                {
                    var e = log[0]; log.RemoveAt(0);
                    if (e.t == "ready") { s.Ready(); return true; }
                    if (e.t != "act") continue;
                    s.Act((m, p) => Apply(m, p, e));
                    return true;
                }
                Live = true; return false;
            }
            return false;
        }

        // 다시보기의 코인 물음: 기록에 이 물음의 "다시 던짐"이 있으면 예(그 줄을 지운다)
        public bool CoinAnswer(CoinAsk q)
        {
            int at = log.FindIndex(e => e.t == "coin" && e.turn == s.M.turn && e.n == q.n && e.uid == q.uid && e.idx == q.idx && (e.p == null || e.p == Me));
            if (at >= 0) log.RemoveAt(at);
            return at >= 0;
        }

        // 컴퓨터 쪽 코인 줄 · 이미 지난 코인 줄은 버린다(컴퓨터는 같은 판단을 다시 한다)
        void DropCoins() { while (log.Count > 0 && log[0].t == "coin") log.RemoveAt(0); }

        static int? I(List<object> a, int i)
        {
            if (a == null || i >= a.Count || a[i] == null) return null;
            var v = a[i];
            if (v is int x) return x;
            if (v is long l) return (int)l;
            if (v is double d) return (int)Math.Round(d);
            return null;
        }

        static bool Apply(Match m, Player p, VlogEntry e)
        {
            var a = e.a;
            switch (e.fn)
            {
                case "actPlace": return I(a, 0) != null && MatchFlow.ActPlace(m, p, I(a, 0).Value, I(a, 1));
                case "actEquip": return I(a, 0) != null && I(a, 1) != null && MatchFlow.ActEquip(m, p, I(a, 0).Value, I(a, 1).Value);
                case "actCrystal": return I(a, 0) != null && MatchFlow.ActCrystal(m, p, I(a, 0).Value);
                case "actBurnHand": return I(a, 0) != null && MatchFlow.ActBurnHand(m, p, I(a, 0).Value);
                case "actBurnField": return I(a, 0) != null && MatchFlow.ActBurnField(m, p, I(a, 0).Value);
                case "actMove": return I(a, 0) != null && I(a, 1) != null && MatchFlow.ActMove(m, p, I(a, 0).Value, I(a, 1).Value);
                case "actShuffle": return MatchFlow.ActShuffle(m, p);
                case "order":
                    {
                        var list = a != null && a.Count > 0 ? a[0] as System.Collections.IEnumerable : null;
                        if (list == null) return false;
                        var uids = new List<int>(); foreach (var x in list) uids.Add(Convert.ToInt32(x));
                        MatchFlow.Reorder(m, p, uids); return true;
                    }
            }
            return false;
        }
    }
}
