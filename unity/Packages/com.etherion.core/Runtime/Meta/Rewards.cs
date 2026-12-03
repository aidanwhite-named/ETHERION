using System;
using System.Collections.Generic;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Newtonsoft.Json.Linq;

namespace Etherion.Core.Meta
{
    // js/rewards.js (기준 커밋 b7deed93) — 서버가 정하는 판 보상: 판 시작(matchStart) · 작은 게임(matchArcade) · 수레바퀴(wheelSpin) ·
    //   판 끝(matchEnd — 검산 대기열 m.job · 온라인 맞물림 _pairEnd) · 검산 결과(matchSettle) · 서버 판(matchSrvEnd) · 시계 작업(matchSweep) · 정산(_settle).
    //   economy.js의 econLucky · pachinkoRoll, expedition.js의 판 규칙(DRAGONS · VOID_SEAT — rewardExpRule)도 여기.
    //   REWARD · ECON · PILGRIM · DRAGONS · VOID_SEAT · EXP_LEN은 meta.json 표. AIDECK(aideck.js)은 서버 문맥에 없어 lvDrift = 4(+1).
    //   Store._srvCall은 MetaCtx.SrvCall. wheelSpin은 quests.js가 감싼다 — 감싼 것은 Quests.cs WheelSpin.
    public static partial class Store
    {
        static JToken RW(MetaCtx x) { return x.MD.T("REWARD"); }
        static double RN(MetaCtx x, string k) { return Js.Num(RW(x)[k]); }

        // +x || 0 → Math.floor
        static double FloorOr0(JToken t) { var v = Js.Num(t); return Math.Floor(double.IsNaN(v) ? 0 : v); }

        static void Put(JObject o, string k, JToken v) { if (v != null) o[k] = v.DeepClone(); }

        // ---------- economy.js ----------

        // econLucky(u): 판 끝의 행운 { k: "card", id, grade, gold } | { k: "gold", gold } | null
        public static JObject EconLucky(MetaCtx x, JObject u)
        {
            var L = Js.Get(x.MD.T("ECON"), "lucky");
            if (!Js.Truthy(L) || u == null) return null;
            var r = x.Random();
            var card = Js.Num(L["card"]);
            if (r < card)
            {
                var grade = Pilgrim.RollGrade(x, Pilgrim.P(x)["gamble"]) ?? "common";
                var c = Pilgrim.PickCard(x, u, grade);
                if (Js.Truthy(c["id"])) return new JObject { ["k"] = "card", ["id"] = c["id"].DeepClone(), ["grade"] = grade, ["gold"] = c["gold"].DeepClone() };
            }
            var G = L["gold"];
            if (r >= card && r < card + Js.Num(G["p"])) { AddGold(x, u, G["gold"], (JToken)"행운: 환석 조각"); return new JObject { ["k"] = "gold", ["gold"] = G["gold"].DeepClone() }; }
            return null;
        }

        // pick(a): a[Math.floor(Math.random() * a.length)]
        static T Pick<T>(MetaCtx x, IReadOnlyList<T> a) { return a[JsMath.ToInt32(Math.Floor(x.Random() * a.Count))]; }

        // pachinkoRoll(): { kind: "card"|"faction"|"group"|"miss", gold, card | id } — 카드 풀은 Store.user()(요청한 사람)의 보유로 거른다
        public static JObject PachinkoRoll(MetaCtx x)
        {
            var r = x.Random();
            var P = x.MD.T("ECON")["pachinko"];
            double pc = Js.Num(P["card"]["p"]), pf = Js.Num(P["faction"]["p"]), pg = Js.Num(P["group"]["p"]);
            if (r < pc)
            {
                var u = x.Cur;
                var pool = new List<CardDef>();
                foreach (var c in x.MD.CardListJs) if (c.@base == null && (u == null || ColNum(u, c.id) < CardFns.MaxCopiesOf(x.D, c))) pool.Add(c);
                if (pool.Count == 0) foreach (var c in x.MD.CardListJs) if (c.@base == null) pool.Add(c);
                return new JObject { ["kind"] = "card", ["gold"] = 0, ["card"] = Pick(x, pool).id };
            }
            if (r < pc + pf)
            {
                var fs = new List<string>();
                foreach (var kv in x.D.T.FACTIONS) fs.Add(kv.Key);
                return new JObject { ["kind"] = "faction", ["gold"] = P["faction"]["gold"].DeepClone(), ["id"] = Pick(x, fs) };
            }
            if (r < pc + pf + pg) return new JObject { ["kind"] = "group", ["gold"] = P["group"]["gold"].DeepClone(), ["id"] = Pick(x, x.MD.GroupIds) };
            return new JObject { ["kind"] = "miss", ["gold"] = 0 };
        }

        // ---------- rewards.js 도우미 ----------

        // rewardExpRule(r): 용 · 빈 자리 규칙(또는 규칙 없음 {}) 가운데 하나면 그 규칙 + 이름 · 글 · 누구(잘라서), 아니면 null
        public static JObject RewardExpRule(MetaCtx x, JToken r)
        {
            var core = new JObject();
            bool obj = Js.Truthy(r) && Js.IsObjectLike(r);
            if (obj) foreach (var k in KeysOf(r)) if (k != "name" && k != "text" && k != "who") core[k] = Js.Get(r, k).DeepClone();
            var ok = new List<JToken> { new JObject() };
            foreach (var d in Js.Values((JObject)x.MD.T("DRAGONS"))) ok.Add(d["rule"]);
            ok.Add(x.MD.T("VOID_SEAT")["rule"]);
            Func<JToken, string> key = o =>
            {
                var ks = KeysOf(o);
                JsSort.Stable(ks, string.CompareOrdinal);
                var a = new JArray();
                foreach (var k in ks) a.Add(new JArray(k, Js.Get(o, k).DeepClone()));
                return JsJson.Stringify(a);
            };
            var want = key(core);
            JToken hit = null;
            foreach (var o in ok) if (key(o) == want) { hit = o; break; }
            if (hit == null) return null;
            var res = Js.Assign(new JObject(), hit);
            if (obj)
            {
                Func<string, int, string> cut = (k, n) => { var v = Js.Get(r, k); var s = Js.Str(Js.Truthy(v) ? v : ""); return s.Length > n ? s.Substring(0, n) : s; };
                res["name"] = cut("name", 30); res["text"] = cut("text", 120); res["who"] = cut("who", 30);
            }
            return res;
        }

        // rewardToday(u, t): 오늘 셈 u.rewardDay { day, n, starts, arcade, pairs } (날이 바뀌면 새로)
        static JObject RewardToday(MetaCtx x, JObject u, double t = 0)
        {
            var day = Pilgrim.DayKey(x, t != 0 && !double.IsNaN(t) ? t : x.Now());
            var rd = Js.Get(u, "rewardDay");
            var dd = Js.Get(rd, "day");
            if (!Js.Truthy(rd) || !(Js.IsString(dd) && (string)dd == day)) u["rewardDay"] = new JObject { ["day"] = day, ["n"] = 0 };
            var c = (JObject)u["rewardDay"];
            if (!Js.Truthy(c["starts"])) c["starts"] = 0;
            if (!Js.Truthy(c["arcade"])) c["arcade"] = 0;
            if (!Js.Truthy(c["pairs"])) c["pairs"] = new JObject();
            return c;
        }

        // rewardRid(): Math.random().toString(36).slice(2, 10) + Date.now().toString(36)
        static string RewardRid(MetaCtx x)
        {
            var a = Js.ToRadix(x.Random(), 36);
            var s = a.Length > 2 ? a.Substring(2, Math.Min(10, a.Length) - 2) : "";
            return s + Js.ToRadix(x.Now(), 36);
        }

        // rewardPach(u, res, why): 파친코 결과를 실제로 준다(카드 · 조각)
        static JObject RewardPach(MetaCtx x, JObject u, JObject res, string why)
        {
            var kind = Js.Str(res["kind"]);
            if (kind == "miss") return res;
            if (kind == "card")
            {
                if (!AllCards(x, u) && !GrantCard(x, u, res["card"])) { res["gold"] = Js.N(ShopPrice(x, Js.Str(res["card"]))); AddGold(x, u, res["gold"], (JToken)(why + ": 이미 다 가진 카드")); }
            }
            else if (Js.Truthy(res["gold"])) AddGold(x, u, res["gold"], (JToken)why);
            return res;
        }

        // rewardOrb(u, today, why, m): 운명의 구슬 — 하루 ORB.daily개까지, 필멸자 · 관리자는 없음
        static int RewardOrb(MetaCtx x, JObject u, JObject today, string why, JObject m)
        {
            if (u == null || Js.Truthy(u["guest"]) || Js.Truthy(u["admin"])) return 0;
            var O = x.MD.T("ORB");
            if (Js.Num0(today, "orbs") >= Js.Num(O["daily"])) return 0;
            if (x.Random() >= Js.Num(O["p"])) return 0;
            today["orbs"] = Js.N(Js.Num0(today, "orbs") + 1);
            AddOrbs(x, u, 1, why);
            if (m != null) m["orb"] = Js.N(Js.Num0(m, "orb") + 1);
            return 1;
        }

        // Store._matches(): db.matches (오래된 판은 지우며 작은 게임 조각을 되돌린다)
        static JObject Matches(MetaCtx x)
        {
            if (!Js.Truthy(Js.Get(x.Db, "matches"))) x.Db["matches"] = new JObject();
            var D = (JObject)x.Db["matches"];
            var now = x.Now();
            var keep = RN(x, "keepMs");
            foreach (var id in Js.Keys(D))
                if (now - Js.Num(Js.Get(D[id], "at")) > keep) { ArcadeBack(x, D[id] as JObject, "끝내지 않은 판"); D.Remove(id); }
            return D;
        }

        // Store._arcadeBack(m, why): 확인되지 못한 판의 작은 게임 조각 · 구슬을 되돌린다
        static void ArcadeBack(MetaCtx x, JObject m, string why)
        {
            if (m == null || Js.Truthy(m["kept"]) || !(Js.Num(m["arcade"]) > 0 || Js.Num(m["orb"]) > 0)) return;
            var users = x.Users;
            var uid = Js.Str(m["uid"]);
            var u = Js.HasOwn(users, uid) ? users[uid] as JObject : null;
            if (u != null && !Js.Truthy(u["guest"]))
            {
                if (Js.Num(m["arcade"]) > 0) AddGold(x, u, -Js.Num(m["arcade"]), "작은 게임 되돌림: " + why);
                if (Js.Num(m["orb"]) > 0) AddOrbs(x, u, -Js.Num(m["orb"]), "작은 게임 되돌림: " + why);
            }
            m["arcade"] = 0; m["orb"] = 0;
        }

        static JObject Match(MetaCtx x, JObject u, JToken id)
        {
            var m = Js.Get(Matches(x), Js.Str(id)) as JObject;
            return m != null && StrictEq(m["uid"], u["id"]) && !Js.Truthy(m["end"]) ? m : null;
        }

        static JObject SkipOut(JObject m, string msg)
        {
            var o = new JObject { ["ok"] = true, ["pending"] = false, ["skip"] = msg, ["gold"] = 0, ["bonus"] = 0, ["brokenGold"] = 0 };
            Put(o, "arcade", m["arcade"]);
            o["mile"] = new JArray();
            return o;
        }

        static bool IsStr(JToken t, string s) { return Js.IsString(t) && (string)t == s; }

        // ---------- 판 ----------

        // matchStart(u, info) → { ok, id, seed, verify } | { ok: false, msg }
        public static JObject MatchStart(MetaCtx x, JObject u, JToken info)
        {
            u = U(x, u);
            if (u == null) return Fail("모험가가 없습니다.");
            if (!Js.Truthy(info)) info = new JObject();
            var D = Matches(x);
            var mine = new List<string>();
            foreach (var k in Js.Keys(D)) if (StrictEq(Js.Get(D[k], "uid"), u["id"]) && !Js.Truthy(Js.Get(D[k], "end"))) mine.Add(k);
            JsSort.Stable(mine, (a, b) => { var d = Js.Num(Js.Get(D[a], "at")) - Js.Num(Js.Get(D[b], "at")); return d < 0 ? -1 : d > 0 ? 1 : 0; });
            var today = RewardToday(x, u);
            bool guest = Js.Truthy(u["guest"]);
            if (!guest && Js.Num(today["starts"]) >= RN(x, "dailyStarts")) return Fail("오늘 시작할 수 있는 판(" + JsMath.NumberToString(RN(x, "dailyStarts")) + "판)을 다 썼습니다.");
            var im = Js.Get(info, "mode");
            string mode = IsStr(im, "ai") || IsStr(im, "pil") || IsStr(im, "exp") || IsStr(im, "online") ? (string)im : "ai";
            var stage = Math.Max(0, Math.Min(20, FloorOr0(Js.Get(info, "stage"))));
            if (mode == "pil")
            {
                var PG = Pilgrim.P(x);
                if (!Js.Truthy(PG["open"])) return Fail("성로 순례는 지금 닫혀 있습니다.");
                if (!Js.Truthy(Js.Get(u, "pilSrv"))) u["pilSrv"] = new JObject();
                var P = (JObject)u["pilSrv"];
                var day = Pilgrim.DayKey(x, x.Now());
                if (!IsStr(P["gateDay"], day)) { P["gateDay"] = day; P["gate"] = 0; P["fights"] = 0; }
                if (stage > Js.Num0(P, "gate")) return Fail("아직 열리지 않은 관문입니다.");
                if (Js.Num0(P, "fights") >= Js.Num(PG["fights"])) return Fail("오늘의 순례 " + Js.Str(PG["fights"]) + "판을 모두 썼습니다.");
                P["fights"] = Js.N(Js.Num0(P, "fights") + 1);
            }
            today["starts"] = Js.N(Js.Num(today["starts"]) + 1);
            while (mine.Count >= 3) { var k = mine[0]; mine.RemoveAt(0); ArcadeBack(x, D[k] as JObject, "끝내지 않은 판"); D.Remove(k); }
            var id = RewardRid(x);
            bool verify = !guest && (mode == "ai" || mode == "pil" || mode == "exp");
            JToken trial;
            if (!Js.Truthy(Js.Get(info, "trial")) || !(mode == "ai" || mode == "online")) trial = false;
            else { var T = TrialDeckOf(x, u, 0); trial = T == null ? JValue.CreateNull() : (JToken)StrictEq(T["group"], Js.Get(info, "group")); }
            var ig = Js.Get(info, "group");
            var m = new JObject();
            Put(m, "uid", u["id"]);
            m["mode"] = mode; m["trial"] = trial;
            Put(m, "group", x.MD.Group(Js.Str(ig)) != null ? ig : u["group"]);
            m["stage"] = Js.N(stage); m["at"] = Js.N(x.Now()); m["slot"] = new JObject(); m["water"] = new JArray(); m["arcade"] = 0;
            m["seed"] = verify ? Js.N(JsMath.ToUint32(x.Random() * 4294967296.0)) : JValue.CreateNull();
            D[id] = m;
            return new JObject { ["ok"] = true, ["id"] = id, ["seed"] = m["seed"].DeepClone(), ["verify"] = verify };
        }

        // matchArcade(u, id, kind, round): "slot"(파친코, 라운드마다 한 번) · "water"(결정 — 다섯 라운드 이어지면)
        public static JObject MatchArcade(MetaCtx x, JObject u, JToken id, JToken kind, JToken roundArg)
        {
            u = U(x, u);
            var m = u != null ? Match(x, u, id) : null;
            var round = FloorOr0(roundArg);
            if (m == null) return Fail("끝났거나 없는 판입니다.");
            if (round < 1 || round > RN(x, "maxTurns")) return Fail("라운드가 올바르지 않습니다.");
            bool guest = Js.Truthy(u["guest"]);
            if (!guest && x.Now() - Js.Num(m["at"]) < (round - 1) * RN(x, "roundMs")) return Fail("아직 그 라운드가 아닙니다.");
            var today = RewardToday(x, u);
            bool full = !guest && Js.Num(today["arcade"]) >= RN(x, "arcadeDaily");
            m["top"] = Js.N(Math.Max(Js.Num0(m, "top"), round));
            if (IsStr(kind, "slot"))
            {
                var slot = (JObject)m["slot"];
                var rk = JsMath.NumberToString(round);
                if (Js.Truthy(Js.Get(slot, rk))) return Fail("이 라운드에는 이미 돌렸습니다.");
                slot[rk] = 1;
                if (full) return new JObject { ["ok"] = true, ["kind"] = "miss", ["gold"] = 0, ["cap"] = true };
                var res = RewardPach(x, u, PachinkoRoll(x), "문양 맞추기");
                if (RewardOrb(x, u, today, "문양 맞추기: " + Js.Str(x.MD.T("ORB")["name"]), m) != 0) res["orb"] = 1;
                var g = res["gold"];
                m["arcade"] = Js.N(Js.Num(m["arcade"]) + (Js.Truthy(g) ? Js.Num(g) : 0));
                double ta = Js.Truthy(g) ? Js.Num(g) : IsStr(res["kind"], "card") ? 100 : 0;
                today["arcade"] = Js.N(Js.Num(today["arcade"]) + ta);
                return Js.Assign(new JObject { ["ok"] = true }, res);
            }
            if (IsStr(kind, "water"))
            {
                var water = (JArray)m["water"];
                foreach (var w in water) if (Js.IsNumber(w) && Js.NumOf(w) == round) return Fail("이 라운드에는 이미 물을 주었습니다.");
                var last = water.Count > 0 ? water[water.Count - 1] : null;
                JArray nw;
                if (Js.IsNumber(last) && Js.NumOf(last) == round - 1) { nw = (JArray)water.DeepClone(); nw.Add(Js.N(round)); }
                else nw = new JArray(Js.N(round));
                m["water"] = nw;
                double gold = 0;
                if (nw.Count >= RN(x, "crystalTurns"))
                {
                    m["water"] = new JArray();
                    if (!full)
                    {
                        gold = RN(x, "crystal");
                        AddGold(x, u, gold, "에테르 결정이 여물었다");
                        m["arcade"] = Js.N(Js.Num(m["arcade"]) + gold);
                        today["arcade"] = Js.N(Js.Num(today["arcade"]) + gold);
                    }
                }
                return new JObject { ["ok"] = true, ["gold"] = Js.N(gold), ["streak"] = ((JArray)m["water"]).Count };
            }
            return Fail("모르는 작은 게임입니다.");
        }

        // wheelSpin(u) — 감싸기 전: 표 하나를 쓰고 서버가 굴린다
        internal static JObject WheelSpin0(MetaCtx x, JObject u)
        {
            u = U(x, u);
            if (u == null) return Fail("모험가가 없습니다.");
            if (!(Js.Num0(u, "spins") > 0)) return Fail("수레바퀴 표가 없습니다. 대전을 한 판 마치면 1장.");
            u["spins"] = Js.N(Js.Num(u["spins"]) - 1);
            var res = RewardPach(x, u, PachinkoRoll(x), "수레바퀴");
            var today = RewardToday(x, u);
            if (RewardOrb(x, u, today, "수레바퀴: " + Js.Str(x.MD.T("ORB")["name"]), null) != 0) res["orb"] = 1;
            var o = new JObject { ["ok"] = true, ["spins"] = u["spins"].DeepClone() };
            return Js.Assign(o, res);
        }

        // matchEnd(u, id, rep): rep = { won, turns, broken, kills, p0, p1, rules, log, room, … }
        public static JToken MatchEnd(MetaCtx x, JObject u, JToken id, JToken repArg)
        {
            u = U(x, u);
            if (u != null)
            {
                var d = Js.Get(Matches(x), Js.Str(id)) as JObject;
                if (d != null && StrictEq(d["uid"], u["id"]) && Js.Truthy(d["srvOut"]) && !x.SrvCall) return d["srvOut"];
            }
            var m = u != null ? Match(x, u, id) : null;
            if (m == null) return Fail("끝났거나 없는 판입니다.");
            var rep = Js.Truthy(repArg) && repArg is JObject ? (JObject)repArg : new JObject();
            m["end"] = Js.N(x.Now());
            if (IsStr(m["mode"], "online"))
            {
                var room = rep["room"];
                JObject foe = null;
                if (Js.Truthy(room))
                {
                    var rf = Js.Get(room, "foe");
                    var fk = Js.Str(Js.Truthy(rf) ? rf : "");
                    if (Js.HasOwn(x.Users, fk)) foe = x.Users[fk] as JObject;
                }
                if (Js.Truthy(u["guest"]) || (foe != null && Js.Truthy(foe["guest"])))
                {
                    const string msg = "필멸자가 함께한 친선전이라 보상 · 전적이 없습니다.";
                    m["state"] = "done"; ArcadeBack(x, m, msg); return SkipOut(m, msg);
                }
                if (!x.SrvCall)
                {
                    const string msg = "서버가 진행하지 않은 대전이라 보상 · 전적이 없습니다.";
                    m["state"] = "done"; ArcadeBack(x, m, msg); return SkipOut(m, msg);
                }
                return PairEnd(x, u, m, id, rep);
            }
            if (!Js.IsNullish(m["seed"]))
            {
                var bad = CheckDecks(x, u, m, rep);
                if (bad != null)
                {
                    m["state"] = "bad"; ArcadeBack(x, m, bad);
                    var note = new JObject(); Put(note, "id", id); note["ok"] = false; note["msg"] = bad;
                    RewardNote(x, u, note);
                    return SkipOut(m, bad);
                }
                m["state"] = "queued";
                var p1 = rep["p1"];
                var ai = Js.Get(p1, "ai");
                m["ai"] = Js.Truthy(p1) && (IsStr(ai, "normal") || IsStr(ai, "hard")) ? ai.DeepClone() : JValue.CreateNull();
                bool exp = IsStr(m["mode"], "exp");
                var p0 = rep["p0"];
                var j0 = new JObject(); Put(j0, "name", u["id"]); Put(j0, "group", m["group"]); Put(j0, "cards", Js.Truthy(p0) ? Js.Get(p0, "cards") : p0); j0["isAI"] = false;
                var j1 = new JObject { ["name"] = "AI" }; Put(j1, "group", Js.Get(p1, "group")); Put(j1, "cards", Js.Get(p1, "cards")); j1["isAI"] = true;
                if (!exp) Put(j1, "ai", Js.Get(p1, "ai"));
                var job = new JObject(); Put(job, "seed", m["seed"]); job["p0"] = j0; job["p1"] = j1;
                if (exp) Put(job, "rules", RewardExpRule(x, rep["rules"]) ?? (JToken)JValue.CreateNull());
                var log = rep["log"] as JArray;
                var jl = new JArray();
                if (log != null) for (int i = 0; i < log.Count && i < 5000; i++) jl.Add(log[i].DeepClone());
                job["log"] = jl;
                var tv = Js.Num(rep["turns"]);
                job["claim"] = new JObject { ["won"] = Js.Truthy(rep["won"]), ["turns"] = Js.N(tv != 0 && !double.IsNaN(tv) ? tv : 0) };
                m["job"] = job;
                var o = new JObject { ["ok"] = true, ["pending"] = true }; Put(o, "id", id); Put(o, "arcade", m["arcade"]);
                return o;
            }
            return Settle(x, u, m, id, rep);
        }

        // matchSettle(u, id, res): 서버 일꾼이 다시 둔 결과(res = { winner, turn, broken, kills } | { error })로 보상. 대기 중이 아니면 null
        public static JToken MatchSettle(MetaCtx x, JObject u, JToken id, JToken res)
        {
            var m = Js.Get(Matches(x), Js.Str(id)) as JObject;
            if (m == null) return JValue.CreateNull();
            if (u == null) throw new JsError("TypeError: Cannot read properties of undefined (reading 'id')");
            if (!StrictEq(m["uid"], u["id"]) || !IsStr(m["state"], "queued")) return JValue.CreateNull();
            m["state"] = "done"; m.Remove("job");
            var err = Js.Get(res, "error");
            if (!Js.Truthy(res) || Js.Truthy(err))
            {
                var msg = "판을 다시 두지 못했습니다" + (Js.Truthy(res) && Js.Truthy(err) ? " (" + Js.Str(err) + ")" : "");
                ArcadeBack(x, m, "확인하지 못한 판");
                var note = new JObject(); Put(note, "id", id); note["ok"] = false; note["msg"] = msg;
                RewardNote(x, u, note);
                return new JObject { ["ok"] = false, ["msg"] = msg };
            }
            var w = Js.Get(res, "winner");
            var rep = new JObject { ["won"] = Js.IsNumber(w) && Js.NumOf(w) == 0 };
            Put(rep, "turns", Js.Get(res, "turn")); Put(rep, "broken", Js.Get(res, "broken")); Put(rep, "kills", Js.Get(res, "kills")); rep["verified"] = true;
            var out_ = Settle(x, u, m, id, rep);
            var n = new JObject(); Put(n, "id", id); n["ok"] = !Js.Truthy(out_["skip"]);
            RewardNote(x, u, Js.Assign(n, out_));
            return out_;
        }

        // _rewardNote(u, o): u.rewardLog(최근 20)
        static void RewardNote(MetaCtx x, JObject u, JObject o)
        {
            if (!(Js.Get(u, "rewardLog") is JArray)) u["rewardLog"] = new JArray();
            var L = (JArray)u["rewardLog"];
            Func<string, JToken, JToken> or = (k, dflt) => Js.Truthy(o[k]) ? o[k].DeepClone() : dflt;
            var e = new JObject { ["at"] = Js.N(x.Now()) };
            Put(e, "id", o["id"]);
            e["ok"] = Js.Truthy(o["ok"]);
            e["msg"] = Js.Truthy(o["msg"]) ? o["msg"].DeepClone() : Js.Truthy(o["skip"]) ? o["skip"].DeepClone() : "";
            e["won"] = Js.Truthy(o["won"]);
            e["gold"] = or("gold", 0);
            e["winCard"] = or("winCard", JValue.CreateNull());
            e["lucky"] = or("lucky", JValue.CreateNull());
            e["mile"] = or("mile", new JArray());
            e["done"] = or("done", 0);
            L.Add(e);
            while (L.Count > 20) L.RemoveAt(0);
        }

        // StrictEq(a[k], b[k]) — 같은 열쇠 · 값인가(_checkDecks same: 0보다 큰 장수만)
        static bool SameCounts(JToken a, JToken b)
        {
            var ka = new List<string>(); var kb = new List<string>();
            foreach (var k in KeysOf(a)) if (Js.Num(Js.Get(a, k)) > 0) ka.Add(k);
            foreach (var k in KeysOf(b)) if (Js.Num(Js.Get(b, k)) > 0) kb.Add(k);
            if (ka.Count != kb.Count) return false;
            foreach (var k in ka) if (!StrictEq(Js.Get(a, k), Js.Get(b, k))) return false;
            return true;
        }

        static JObject StarterJ(MetaCtx x, string g)
        {
            OrderedMap<string, int> sd;
            if (g == null || !x.D.STARTER_DECKS.TryGetValue(g, out sd)) return null;
            var o = new JObject();
            foreach (var kv in sd) o[kv.Key] = kv.Value;
            return o;
        }

        static JObject HardJ(MetaCtx x, string g)
        {
            OrderedMap<string, int> sd;
            if (g == null || !x.D.HARD_DECKS.TryGetValue(g, out sd)) return null;
            var o = new JObject();
            foreach (var kv in sd) o[kv.Key] = kv.Value;
            return o;
        }

        // deckScore(cards).total — 등급 점수 + 레벨, 장수만큼
        static double DeckTotal(MetaCtx x, JToken cards)
        {
            double g = 0, l = 0;
            foreach (var id in KeysOf(cards))
            {
                var c = x.MD.Card(id);
                var kv = Js.Get(cards, id);
                var k = Js.Truthy(kv) ? Js.Num(kv) : 0;
                if (c == null || k <= 0) continue;
                g += k * (Etherion.Core.Ai.Grades.CardScore(x.D, c) - c.lv); l += k * c.lv;
            }
            return g + l;
        }

        // _checkDecks(u, m, rep): 검산할 판의 덱 확인 — 문제가 있으면 그 글, 없으면 null
        static string CheckDecks(MetaCtx x, JObject u, JObject m, JObject rep)
        {
            if (IsStr(m["mode"], "exp")) return CheckExp(x, u, m, rep);
            var rp0 = rep["p0"];
            var p0 = Js.Truthy(rp0) ? Js.Get(rp0, "cards") : rp0;
            var p1 = Js.Truthy(rep["p1"]) ? rep["p1"] : new JObject();
            var saved = Js.Truthy(m["trial"]) ? TrialDeckOf(x, u, Js.Num(m["at"])) : Deck(x, u, Js.Str(m["group"]));
            if (!Js.Truthy(saved) || !SameCounts(p0, Js.Get(saved, "cards"))) return "저장한 덱과 다른 덱으로 둔 판입니다.";
            const string badOpp = "상대 덱이 올바르지 않습니다.";
            var g1 = Js.Get(p1, "group");
            var cards1 = Js.Get(p1, "cards");
            if (x.MD.Group(Js.Str(g1)) == null || !Js.Truthy(cards1) || !Js.IsObjectLike(cards1)) return badOpp;
            string grp1 = Js.IsString(g1) ? (string)g1 : null;
            double n = 0; bool str = false;
            foreach (var id in KeysOf(cards1))
            {
                var k = Js.Get(cards1, id);
                var c = x.MD.Card(id);
                if (!(Js.Num(k) > 0)) continue;
                if (c == null || c.group != grp1 || Js.Num(k) > CardFns.MaxCopiesOf(x.D, c)) return badOpp;
                if (Js.IsNumber(k) || Js.IsBool(k)) n += Js.Num(k); else str = true;
            }
            if (str || n != x.D.RULES.deckSize) return badOpp;
            // 짜임: 유닛 · 아이템 · 마법 장수가 기본 덱 · 정예 덱 중 하나와 같고 레벨 합이 lvDrift + 1 안
            Func<JToken, double[]> shape = cs =>
            {
                var o = new double[4];
                foreach (var id in KeysOf(cs))
                {
                    var c = x.MD.Card(id); var k = Js.Num(Js.Get(cs, id));
                    if (c == null || !(k > 0)) continue;
                    o[c.type == "unit" ? 0 : c.type == "item" ? 1 : 2] += k;
                    o[3] += k * c.lv;
                }
                return o;
            };
            var mine1 = shape(cards1);
            const double drift = 4 + 1;   // AIDECK은 서버 문맥에 없다(aideck.js는 economy.js 뒤)
            var bases = new List<double[]> { shape(StarterJ(x, grp1)) };
            var hd = HardJ(x, grp1);
            if (hd != null) bases.Add(shape(hd));
            bool fit = false;
            foreach (var b in bases) if (b[0] == mine1[0] && b[1] == mine1[1] && b[2] == mine1[2] && Math.Abs(b[3] - mine1[3]) <= drift) fit = true;
            if (!fit) return "상대 덱의 짜임이 올바르지 않습니다.";
            double scale = 1;
            var a1 = Js.Get(p1, "ai");
            string ai = IsStr(a1, "normal") || IsStr(a1, "hard") ? (string)a1 : null;
            if (IsStr(m["mode"], "pil"))
            {
                var PG = Pilgrim.P(x);
                var st = Js.Num(m["stage"]);
                bool forest = st >= Js.Num(PG["gates"]) - 1;
                if (forest) { var fs = Js.Num(PG["forestScale"]); scale = fs != 0 && !double.IsNaN(fs) ? fs : 1; }
                else { var sv = Js.Num(Js.Get(PG["scale"], Js.Str(m["stage"]))); scale = sv != 0 && !double.IsNaN(sv) ? sv : 1; }
                if (!StrictEq(a1, PG["ai"])) ai = null;
                if (forest && !StrictEq(g1, m["group"])) return "숲의 상대 깃발이 올바르지 않습니다.";
            }
            if (ai == null) return "컴퓨터 난이도가 올바르지 않습니다.";
            var ratio = DeckTotal(x, Js.Get(saved, "cards")) / DeckTotal(x, StarterJ(x, Js.IsString(m["group"]) ? (string)m["group"] : null));
            var want = DeckTotal(x, StarterJ(x, grp1)) * ratio * scale;
            if (DeckTotal(x, cards1) < want * 0.97) return "상대 덱이 정해진 세기보다 약합니다.";
            return null;
        }

        // _checkExp(u, m, rep): 원정 판의 덱 확인(맞으면 rep.p0 = { cards: 다듬은 덱 })
        static string CheckExp(MetaCtx x, JObject u, JObject m, JObject rep)
        {
            var rp0 = rep["p0"];
            var p0 = CleanCards(x, Js.Truthy(rp0) ? Js.Get(rp0, "cards") : rp0);
            var p1 = Js.Truthy(rep["p1"]) ? rep["p1"] : new JObject();
            double n = 0, over = 0;
            const string bad = "원정 덱이 올바르지 않습니다.";
            string mg = Js.IsString(m["group"]) ? (string)m["group"] : null;
            foreach (var id in Js.Keys(p0))
            {
                var c = x.MD.Card(id);
                var k = Js.NumOf(p0[id]);
                if (c == null || c.group != mg || c.retired || k > CardFns.MaxCopiesOf(x.D, c)) return bad;
                n += k; over += Math.Max(0, k - OwnedCount(x, u, id));
            }
            var len = Js.Num(x.MD.T("EXP_LEN"));
            int size = x.D.RULES.deckSize;
            if (n < size || n > size + len || over > len) return bad;
            var g1 = Js.Get(p1, "group");
            var gk = Js.Str(g1);
            var sd = StarterJ(x, gk);
            if (x.MD.Group(gk) == null || sd == null || JsJson.Stringify(CleanCards(x, Js.Get(p1, "cards"))) != JsJson.Stringify(CleanCards(x, sd))) return "원정 상대 덱이 올바르지 않습니다.";
            if (RewardExpRule(x, rep["rules"]) == null) return "원정 판 규칙이 올바르지 않습니다.";
            rep["p0"] = new JObject { ["cards"] = p0 };
            return null;
        }

        // _pairEnd(u, m, id, rep): 온라인 — 두 사람의 판 끝 보고가 맞물릴 때만 보상
        static JObject PairEnd(MetaCtx x, JObject u, JObject m, JToken id, JObject rep)
        {
            var room = Js.Truthy(rep["room"]) ? rep["room"] : new JObject();
            var seedTok = Js.Get(room, "seed");
            double seed = JsMath.ToUint32(Js.Num(seedTok));
            var rf = Js.Get(room, "foe");
            var foe = Js.Str(Js.Truthy(rf) ? rf : "");
            var rp0 = rep["p0"];
            var mine = CleanCards(x, Js.Truthy(rp0) ? Js.Get(rp0, "cards") : rp0);
            var saved = Js.Truthy(m["trial"]) ? TrialDeckOf(x, u, Js.Num(m["at"])) : Deck(x, u, Js.Str(m["group"]));
            Func<string, JObject> skip = msg =>
            {
                m["state"] = "bad"; ArcadeBack(x, m, msg);
                var note = new JObject(); Put(note, "id", id); note["ok"] = false; note["msg"] = msg;
                RewardNote(x, u, note);
                return SkipOut(m, msg);
            };
            var users = x.Users;
            if (foe == "" || StrictEq((JToken)foe, u["id"]) || !Js.HasTruthy(users, foe) || !Js.Truthy(seedTok)) return skip("상대를 알 수 없는 판입니다.");
            if (!Js.Truthy(saved) || JsJson.Stringify(CleanCards(x, Js.Get(saved, "cards"))) != JsJson.Stringify(mine)) return skip("저장한 덱과 다른 덱으로 둔 판입니다.");
            var maxB = RN(x, "maxBroken");
            var broken = new JArray();
            var rb = rep["broken"] as JArray;
            if (rb != null) foreach (var b in rb) { if (broken.Count >= maxB) break; if (IsCardId(x, b)) broken.Add(b.DeepClone()); }
            Func<JToken, JToken> kn = t => Js.IsNullish(t) ? (JToken)JValue.CreateNull() : Js.N(Math.Max(0, Math.Min(maxB, FloorOr0(t))));
            m["state"] = "pair";
            var rp1 = rep["p1"];
            var fc = Js.Truthy(rp1) ? Js.Get(rp1, "cards") : null;
            var claim = new JObject
            {
                ["seed"] = Js.N(seed), ["foe"] = foe, ["won"] = Js.Truthy(rep["won"]), ["turns"] = Js.N(FloorOr0(rep["turns"])), ["broken"] = broken, ["deck"] = mine,
                ["kills"] = kn(rep["kills"]), ["killsFoe"] = kn(rep["killsFoe"]),
                ["foeDeck"] = Js.Truthy(fc) && Js.IsObjectLike(fc) ? (JToken)CleanCards(x, fc) : JValue.CreateNull()
            };
            m["claim"] = claim;
            var D = Matches(x);
            string oid = null;
            foreach (var k in Js.Keys(D))
            {
                var o0 = D[k] as JObject;
                if (o0 == null) continue;
                var oc = o0["claim"];
                if (IsStr(o0["mode"], "online") && IsStr(o0["state"], "pair") && IsStr(o0["uid"], foe) && Js.Truthy(oc) && StrictEq(Js.Get(oc, "seed"), Js.N(seed)) && StrictEq(Js.Get(oc, "foe"), u["id"])) { oid = k; break; }
            }
            if (oid == null)
            {
                var p = new JObject { ["ok"] = true, ["pending"] = true }; Put(p, "id", id); Put(p, "arcade", m["arcade"]);
                return p;
            }
            var o = (JObject)D[oid];
            var v = (JObject)users[foe];
            var a = (JObject)m["claim"];
            var bc = (JObject)o["claim"];
            Func<JToken, string> bag = L =>
            {
                var s = new List<string>();
                var arr = L as JArray;
                if (arr != null) foreach (var t in arr) s.Add(Js.IsNullish(t) ? "" : Js.Str(t));
                JsSort.Stable(s, string.CompareOrdinal);
                return string.Join(",", s);
            };
            Func<JToken, string> f = d =>
            {
                var ks = new List<string>();
                foreach (var k in KeysOf(d)) if (Js.Num(Js.Get(d, k)) > 0) ks.Add(k);
                JsSort.Stable(ks, string.CompareOrdinal);
                var parts = new List<string>();
                foreach (var k in ks) parts.Add(k + ":" + Js.Str(Js.Get(d, k)));
                return string.Join(",", parts);
            };
            string bad = null;
            if (StrictEq(a["won"], bc["won"]) || !StrictEq(a["turns"], bc["turns"]) || bag(a["broken"]) != bag(bc["broken"])) bad = "두 사람이 보낸 판 결과가 다릅니다.";
            else if (!Js.IsNullish(a["kills"]) && !Js.IsNullish(bc["killsFoe"]) && (!StrictEq(a["kills"], bc["killsFoe"]) || !StrictEq(a["killsFoe"], bc["kills"]))) bad = "두 사람이 보낸 판 결과가 다릅니다.";
            else if ((Js.Truthy(a["foeDeck"]) && f(a["foeDeck"]) != f(bc["deck"])) || (Js.Truthy(bc["foeDeck"]) && f(bc["foeDeck"]) != f(a["deck"]))) bad = "판에서 쓴 덱이 저장한 덱과 다릅니다.";
            else
            {
                var pool = new Dictionary<string, double>(StringComparer.Ordinal);
                foreach (var k in KeysOf(a["deck"])) pool[k] = Js.Num(Js.Get(a["deck"], k));
                foreach (var k in KeysOf(bc["deck"])) { double p0v; pool.TryGetValue(k, out p0v); pool[k] = (p0v != 0 && !double.IsNaN(p0v) ? p0v : 0) + Js.Num(Js.Get(bc["deck"], k)); }
                var cnt = new Dictionary<string, double>(StringComparer.Ordinal);
                var ab = a["broken"] as JArray;
                if (ab != null) foreach (var t in ab)
                {
                    var k = Js.Str(t);
                    double c0; cnt.TryGetValue(k, out c0); cnt[k] = c0 + 1;
                    double pv; pool.TryGetValue(k, out pv);
                    if (cnt[k] > (pv != 0 && !double.IsNaN(pv) ? pv : 0)) { bad = "두 덱에 없는 카드가 부서졌다고 합니다."; break; }
                }
            }
            o["state"] = "done"; m["state"] = "done";
            if (bad != null)
            {
                ArcadeBack(x, m, bad); ArcadeBack(x, o, bad);
                var n1 = new JObject(); Put(n1, "id", id); n1["ok"] = false; n1["msg"] = bad; RewardNote(x, u, n1);
                var n2 = new JObject { ["id"] = oid, ["ok"] = false, ["msg"] = bad }; RewardNote(x, v, n2);
                return SkipOut(m, bad);
            }
            o["kept"] = true; m["kept"] = true;
            var pd = RN(x, "pairDaily");
            Func<JObject, bool> pairOk = xu =>
            {
                var t = RewardToday(x, xu, Js.Num(m["end"]));
                var other = ReferenceEquals(xu, u) ? foe : Js.Str(u["id"]);
                var pairs = (JObject)t["pairs"];
                pairs[other] = Js.N(Js.Num0(pairs, other) + 1);
                return Js.Num(pairs[other]) <= pd;
            };
            bool okU = pairOk(u), okV = pairOk(v);
            bool both = !Js.IsNullish(a["kills"]) && !Js.IsNullish(bc["kills"]);
            var skipMsg = "같은 상대와는 하루 " + JsMath.NumberToString(pd) + "판까지 보상을 받습니다.";
            JObject outV;
            if (okV)
            {
                var r = new JObject(); Put(r, "won", bc["won"]); Put(r, "turns", bc["turns"]); Put(r, "broken", bc["broken"]);
                r["kills"] = both ? bc["kills"].DeepClone() : 0; r["verified"] = true;
                outV = Settle(x, v, o, (JToken)oid, r);
            }
            else { outV = new JObject { ["skip"] = skipMsg }; Put(outV, "won", bc["won"]); }
            var nv = new JObject { ["id"] = oid, ["ok"] = !Js.Truthy(outV["skip"]) };
            RewardNote(x, v, Js.Assign(nv, outV));
            JObject outU;
            if (okU)
            {
                var r = new JObject(); Put(r, "won", a["won"]); Put(r, "turns", a["turns"]); Put(r, "broken", a["broken"]);
                r["kills"] = both ? a["kills"].DeepClone() : 0; r["verified"] = true;
                outU = Settle(x, u, m, id, r);
            }
            else
            {
                outU = new JObject { ["ok"] = true, ["skip"] = skipMsg }; Put(outU, "won", a["won"]);
                outU["gold"] = 0; outU["bonus"] = 0; outU["brokenGold"] = 0; Put(outU, "arcade", m["arcade"]); outU["mile"] = new JArray();
            }
            if (okU && okV && !Js.Truthy(outU["skip"]) && !Js.Truthy(outV["skip"]) && !Js.Truthy(u["admin"]) && !Js.Truthy(v["admin"]))
            {
                var ru = new JObject { ["rank"] = Js.Assign(new JObject(), u["rank"]) };
                var rv = new JObject { ["rank"] = Js.Assign(new JObject(), v["rank"]) };
                outU["rank"] = (JToken)Quests.RankMatch(x, u, rv, Js.Truthy(a["won"])) ?? JValue.CreateNull();
                outV["rank"] = (JToken)Quests.RankMatch(x, v, ru, Js.Truthy(bc["won"])) ?? JValue.CreateNull();
            }
            m["pairOut"] = outU.DeepClone(); o["pairOut"] = outV.DeepClone();
            return outU;
        }

        // matchSrvEnd(a, b, res): 서버가 가진 판이 끝났다 — 두 사람의 열린 온라인 판에 결과(srvOut)를 붙인다
        public static void MatchSrvEnd(MetaCtx x, JToken aArg, JToken bArg, JToken res)
        {
            if (!Js.Truthy(aArg) || !Js.Truthy(bArg)) return;
            var a = (JObject)aArg; var b = (JObject)bArg;
            var D = Matches(x);
            Func<JObject, string> open = u =>
            {
                var ks = new List<string>();
                foreach (var k in Js.Keys(D)) { var o = D[k]; if (StrictEq(Js.Get(o, "uid"), u["id"]) && IsStr(Js.Get(o, "mode"), "online") && !Js.Truthy(Js.Get(o, "end"))) ks.Add(k); }
                JsSort.Stable(ks, (p, q) => { var d = Js.Num(Js.Get(D[q], "at")) - Js.Num(Js.Get(D[p], "at")); return d < 0 ? -1 : d > 0 ? 1 : 0; });
                return ks.Count > 0 ? ks[0] : null;
            };
            var ids = new[] { open(a), open(b) };
            var us = new[] { a, b };
            double seed = JsMath.ToUint32(Math.Floor(x.Random() * 4294967295.0) + 1);
            x.SrvCall = true;
            try
            {
                var kills = Js.Get(res, "kills");
                var decks = Js.Get(res, "decks");
                if (!Js.IsObjectLike(kills) && (ids[0] != null && ids[1] != null)) throw new JsError("TypeError: Cannot read properties of undefined (reading '0')");
                for (int i = 0; i < 2; i++)
                {
                    if (ids[i] == null || ids[1 - i] == null) continue;
                    var w = Js.Get(res, "winner");
                    var rep = new JObject { ["won"] = Js.IsNumber(w) && Js.NumOf(w) == i };
                    Put(rep, "turns", Js.Get(res, "turns")); Put(rep, "broken", Js.Get(res, "broken"));
                    Put(rep, "kills", Js.Get(kills, JsMath.NumberToString(i))); Put(rep, "killsFoe", Js.Get(kills, JsMath.NumberToString(1 - i)));
                    var p0 = new JObject(); Put(p0, "cards", Js.Get(decks, JsMath.NumberToString(i))); rep["p0"] = p0;
                    var p1 = new JObject(); Put(p1, "cards", Js.Get(decks, JsMath.NumberToString(1 - i))); rep["p1"] = p1;
                    var room = new JObject { ["seed"] = Js.N(seed) }; Put(room, "foe", us[1 - i]["id"]); rep["room"] = room;
                    var out_ = MatchEnd(x, us[i], (JToken)ids[i], rep);
                    var mi = D[ids[i]] as JObject;
                    if (mi != null) mi["srvOut"] = out_.DeepClone();
                }
                for (int i = 0; i < 2; i++)
                {
                    var m = ids[i] != null ? D[ids[i]] as JObject : null;
                    if (m != null && Js.Truthy(m["pairOut"]))
                    {
                        var so = new JObject { ["ok"] = true, ["pending"] = false, ["gold"] = 0, ["bonus"] = 0, ["brokenGold"] = 0 };
                        Put(so, "arcade", m["arcade"]); so["mile"] = new JArray();
                        m["srvOut"] = Js.Assign(so, m["pairOut"]);
                        m.Remove("pairOut");
                    }
                }
                for (int i = 0; i < 2; i++)
                {
                    var m = ids[i] != null ? D[ids[i]] as JObject : null;
                    var o = ids[1 - i] != null ? D[ids[1 - i]] as JObject : null;
                    if (m != null && Js.Truthy(m["srvOut"]) && Js.Truthy(Js.Get(m["srvOut"], "pending")) && o != null && Js.Truthy(o["srvOut"]) && !Js.Truthy(Js.Get(o["srvOut"], "pending")))
                    {
                        var so = Js.Assign(new JObject(), o["srvOut"]);
                        Put(so, "arcade", m["arcade"]);
                        m["srvOut"] = so;
                    }
                }
            }
            finally { x.SrvCall = false; }
        }

        // matchSweep(): 상대 보고가 오지 않은 온라인 판(pair)을 REWARD.pairMs 뒤에 닫는다 → 닫은 수
        public static double MatchSweep(MetaCtx x)
        {
            var D = Matches(x);
            var now = x.Now();
            double n = 0;
            foreach (var id in Js.Keys(D))
            {
                var m = D[id] as JObject;
                if (m == null || !IsStr(m["state"], "pair") || now - Js.Num(m["end"]) < RN(x, "pairMs")) continue;
                m["state"] = "done"; n++;
                ArcadeBack(x, m, "상대의 판 끝 보고가 없음");
                var u = Js.Get(x.Users, Js.Str(m["uid"])) as JObject;
                if (u != null) RewardNote(x, u, new JObject { ["id"] = id, ["ok"] = false, ["msg"] = "상대의 판 끝 보고가 오지 않아 보상이 없습니다." });
            }
            return n;
        }

        // _settle(u, m, id, rep): 정산 — 조각 · 행운 · 수레바퀴 표 · 승리 카드 · 순례 이정표 · 퀘스트
        static JObject Settle(MetaCtx x, JObject u, JObject m, JToken id, JObject rep)
        {
            bool won = Js.Truthy(rep["won"]);
            double turns = Math.Max(0, Math.Min(RN(x, "maxTurns"), FloorOr0(rep["turns"])));
            var out_ = new JObject { ["ok"] = true, ["won"] = won, ["gold"] = 0, ["bonus"] = 0, ["brokenGold"] = 0, ["lucky"] = null, ["winCard"] = null, ["spins"] = 0, ["done"] = 0, ["mile"] = new JArray() };
            Put(out_, "arcade", m["arcade"]);
            var end = Js.Num(m["end"]);
            var day = Pilgrim.DayKey(x, end);
            var cnt = RewardToday(x, u, end);
            bool verified = Js.Truthy(rep["verified"]);
            if (verified || Js.Truthy(u["guest"])) m["kept"] = true;
            double rt = Math.Ceiling(turns / 2) + 1;
            if (verified && Js.Truthy(m["top"]) && Js.Num(m["top"]) > rt && Js.Num(m["arcade"]) > 0)
            {
                AddGold(x, u, -Js.Num(m["arcade"]), "작은 게임 되돌림: 판에 없던 라운드");
                m["arcade"] = 0; out_["arcade"] = 0;
            }
            if (verified && Js.Truthy(m["top"]) && Js.Num(m["top"]) > rt && Js.Num(m["orb"]) > 0)
            {
                AddOrbs(x, u, -Js.Num(m["orb"]), "작은 게임 되돌림: 판에 없던 라운드");
                m["orb"] = 0;
            }
            if (end - Js.Num(m["at"]) < RN(x, "minMs") + turns * RN(x, "perTurnMs") || turns < 1) { out_["skip"] = "판이 너무 짧아 보상이 없습니다."; return out_; }
            if (verified || Js.Truthy(u["guest"]))
            {
                if (!Js.Truthy(Js.Get(u, "stats"))) u["stats"] = new JObject { ["w"] = 0, ["l"] = 0 };
                var st = (JObject)u["stats"];
                if (won) st["w"] = Js.N(Js.Num0(st, "w") + 1); else st["l"] = Js.N(Js.Num0(st, "l") + 1);
            }
            if (Js.Num(cnt["n"]) >= RN(x, "dailyMatches")) { out_["skip"] = "오늘 보상을 받는 판(" + JsMath.NumberToString(RN(x, "dailyMatches")) + "판)을 다 썼습니다."; return out_; }
            cnt["n"] = Js.N(Js.Num(cnt["n"]) + 1);
            var E = x.MD.T("ECON");
            var mode = m["mode"];
            double rate = IsStr(mode, "pil") ? Js.Num(Pilgrim.P(x)["battleRate"]) : IsStr(mode, "online") ? Js.Num(E["rate"]["online"]) : Js.Num(E["rate"]["ai"]);
            double price = 0;
            var rb = rep["broken"] as JArray;
            if (rb != null) for (int i = 0; i < rb.Count && i < RN(x, "maxBroken"); i++) { var bid = Js.Str(rb[i]); price += x.MD.Card(bid) != null ? CardPrice(x, bid) : 0; }
            var brokenGold = JsMath.Round(price * Js.Num(E["breakRate"]) * rate);
            var bonus = JsMath.Round(price * (won ? Js.Num(E["winMul"]) : Js.Num(E["loseMul"])) * rate);
            out_["brokenGold"] = Js.N(brokenGold);
            out_["bonus"] = Js.N(bonus);
            if (brokenGold > 0) AddGold(x, u, brokenGold, "전투: 부서진 카드");
            if (bonus > 0) AddGold(x, u, bonus, won ? "승리 정산" : "패배 정산");
            var lucky = EconLucky(x, u);
            out_["lucky"] = lucky ?? (JToken)JValue.CreateNull();
            if (IsStr(mode, "ai") || IsStr(mode, "pil") || IsStr(mode, "exp")) { u["spins"] = Js.N(Js.Num0(u, "spins") + 1); out_["spins"] = 1; }
            if (IsStr(mode, "ai") && won && !AllCards(x, u))
            {
                string g = Js.IsString(m["group"]) ? (string)m["group"] : null;
                var pool = new List<CardDef>();
                foreach (var c in x.MD.CardListJs) if (c.group == g && c.@base == null && ColNum(u, c.id) < CardFns.MaxCopiesOf(x.D, c)) pool.Add(c);
                if (pool.Count > 0)
                {
                    double tot = 0;
                    foreach (var c in pool) tot += 9 - c.lv;
                    var r = x.Random() * tot;
                    var pick = pool[0];
                    for (int i = 0; i < pool.Count; i++) { r -= 9 - pool[i].lv; if (r <= 0) { pick = pool[i]; break; } }
                    GrantCard(x, u, pick.id);
                    out_["winCard"] = pick.id;
                }
            }
            var mile = (JArray)out_["mile"];
            if (IsStr(mode, "pil") && won)
            {
                var PG = Pilgrim.P(x);
                if (!Js.Truthy(Js.Get(u, "pilSrv"))) u["pilSrv"] = new JObject();
                var P = (JObject)u["pilSrv"];
                var week = Pilgrim.WeekKey(x, end);
                if (!IsStr(P["week"], week)) { P["week"] = week; P["days"] = new JArray(); P["mile"] = new JArray(); }
                var days = (JArray)P["days"];
                bool has = false;
                foreach (var t in days) if (IsStr(t, day)) has = true;
                if (!has)
                {
                    days.Add(day);
                    double n = days.Count;
                    var ms = Js.Get(PG["steps"], JsMath.NumberToString(n));
                    var pm = (JArray)P["mile"];
                    bool inM = false;
                    foreach (var t in pm) if (Js.IsNumber(t) && Js.NumOf(t) == n) inM = true;
                    if (Js.Truthy(ms) && !inM)
                    {
                        pm.Add(Js.N(n));
                        if (Js.Truthy(ms["gold"])) { AddGold(x, u, ms["gold"], (JToken)"순례 이정표"); mile.Add(new JObject { ["k"] = "step", ["n"] = Js.N(n), ["gold"] = ms["gold"].DeepClone() }); }
                        if (Js.Truthy(ms["card"]))
                        {
                            var cardT = (JObject)ms["card"];
                            var keys = Js.Keys(cardT);
                            var grade = Pilgrim.RollGrade(x, cardT) ?? (keys.Count > 0 ? keys[keys.Count - 1] : null);
                            var r = Pilgrim.PickCard(x, u, grade);
                            mile.Add(new JObject { ["k"] = "step", ["n"] = Js.N(n), ["card"] = r["id"].DeepClone(), ["grade"] = grade, ["gold"] = r["gold"].DeepClone() });
                        }
                    }
                }
                if (!IsStr(P["gateDay"], day)) { P["gateDay"] = day; P["gate"] = 0; P["fights"] = Js.Truthy(P["fights"]) ? P["fights"] : 0; }
                P["gate"] = Js.N(Math.Max(Js.Num0(P, "gate"), Js.Num(m["stage"]) + 1));
                var seal = PG["seal"];
                if (Js.Truthy(seal)) { out_["seals"] = seal["win"].DeepClone(); AddSeals(x, u, Js.Num(seal["win"]), "순례 관문 승리"); }
                if (Js.Num(m["stage"]) >= Js.Num(PG["gates"]) - 1 && !IsStr(P["doneDay"], day))
                {
                    P["doneDay"] = day;
                    AddGold(x, u, PG["done"], (JToken)"순례 완주");
                    out_["done"] = PG["done"].DeepClone();
                    if (Js.Truthy(seal)) { out_["seals"] = Js.N(Js.Num0(out_, "seals") + Js.Num(seal["done"])); AddSeals(x, u, Js.Num(seal["done"]), "순례 완주"); }
                }
            }
            double mg = 0;
            foreach (var t in mile) mg += Js.Num0(t, "gold");
            double lg = lucky != null && IsStr(lucky["k"], "gold") ? Js.Num(lucky["gold"]) : 0;
            out_["gold"] = Js.N(Js.Num(out_["brokenGold"]) + Js.Num(out_["bonus"]) + lg + Js.Num(out_["done"]) + mg);
            if (verified)
            {
                var PG = Pilgrim.P(x);
                bool forest = IsStr(mode, "pil") && Js.Num(m["stage"]) >= Js.Num(PG["gates"]) - 1;
                Quests.QuestMatch(x, u, mode, won, turns, rep["kills"], m["group"], m["ai"], forest);
            }
            return out_;
        }

        // trialDeckOf(u, t): 지금 쓸 수 있는 체험 덱(끝났으면 null)
        public static JObject TrialDeckOf(MetaCtx x, JObject u, double t)
        {
            var T = Js.Get(u, "trial") as JObject;
            if (T == null || !Js.Truthy(T["cards"]) || x.MD.Group(Js.Str(T["group"])) == null) return null;
            var now = t != 0 && !double.IsNaN(t) ? t : x.Now();
            return now < Js.Num(T["until"]) ? T : null;
        }
    }
}
