using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Etherion.Core.Js;
using Etherion.Core.Meta;
using Etherion.Server.Api;
using Etherion.Server.Json;
using Newtonsoft.Json.Linq;

namespace Etherion.Server.Features
{
    // server/server.js 358–433 — POST /api/ops {cid, ops:[{seq, fn, target, args}]}: 게임의 Store 함수를 서버에서 그대로 차례로 부른다.
    //   target = 대상 모험가(보통 나, 관리자는 다른 모험가도). soft = 기기가 정하는 칸(PROTECTED 밖)만 고치기.
    //   OPS에 적힌 이름만 — 함수는 Core Meta(MetaApi "Store.<fn>")가 맡는다.
    public sealed class Ops
    {
        // OPS 표의 한 줄: admin · adminOrGuest · noGuest · check · today · noTarget
        public sealed class Spec
        {
            public bool Admin, AdminOrGuest, NoGuest, Today, NoTarget;
            public Func<JArray, string> Check;
        }

        // server.js OPS (같은 차례 · 같은 거름)
        public static readonly IReadOnlyDictionary<string, Spec> Table = BuildTable();

        static Dictionary<string, Spec> BuildTable()
        {
            var t = new Dictionary<string, Spec>(StringComparer.Ordinal);
            foreach (var n in new[] { "saveDeck", "setDraft", "clearDraft", "draftAdd" }) t[n] = new Spec();
            t["buyCard"] = new Spec { NoGuest = true }; t["sellCard"] = new Spec { NoGuest = true };   // v3.44 필멸자는 상점 재고를 건드리지 못한다
            t["grantCard"] = new Spec { AdminOrGuest = true };
            t["addGold"] = new Spec
            {
                AdminOrGuest = true,
                Check = a => { double n = JsValue.Num(a.Count > 0 ? a[0] : null); return n > 0 && n <= 100000 ? null : "보상으로 받을 수 있는 조각이 아닙니다."; }
            };
            foreach (var n in new[] { "matchStart", "matchArcade", "matchEnd", "wheelSpin" }) t[n] = new Spec();
            t["pilgrimClaim"] = new Spec { Today = true };
            t["upgradeCard"] = new Spec();
            t["fuseRare"] = new Spec();
            foreach (var n in new[] { "questSync", "questClaim", "questReroll", "starClaim", "achClaim", "bookClaim", "titleSet", "rankClaim" }) t[n] = new Spec();
            foreach (var n in new[] { "grantGroup", "revokeGroup", "grantAllCards" }) t[n] = new Spec { Admin = true };
            t["restock"] = new Spec { Admin = true, NoTarget = true };
            t["shopSet"] = new Spec { Admin = true, NoTarget = true }; t["shopStock"] = new Spec { Admin = true, NoTarget = true };
            return t;
        }

        // 기기가 정하는 칸(전적 · 수레바퀴 표 · 원정 · 경험치 · 설정 따위) 밖 — 서버만 바꾼다 (net.js NET_PROTECTED와 같게)
        public static readonly HashSet<string> Protected = new HashSet<string>(StringComparer.Ordinal)
        {
            "uid", "email", "agree", "account", "seen", "adult", "id", "pw", "admin", "guest", "created", "group", "owned", "collection", "gold", "ledger", "decks", "drafts", "fresh",
            "pilClaim", "spins", "pilSrv", "rewardDay", "rewardLog", "xp", "stats", "quests", "ach", "titles", "title", "book", "rank", "trial", "invitedBy", "seals", "orbs", "deck50"
        };
        public const int SoftMaxKeys = 200, SoftMaxBytes = 1000000, SoftMaxFields = 300000, MaxOps = 200, KeepClients = 12, CidMax = 40;
        public static readonly HashSet<string> SoftBad = new HashSet<string>(StringComparer.Ordinal) { "__proto__", "constructor", "prototype", "pw", "email" };

        public const string MsgError = "서버에서 처리하다 문제가 생겼습니다.";

        readonly EtherionServer _s;
        // v3.40 검산할 판이 생겼다(결과에 pending) — Task 15 검산 일꾼이 받는다 (server.js setImmediate(rpQueue))
        public Action OnPending = () => { };

        public Ops(EtherionServer s) { _s = s; }

        IMetaRules Meta { get { return _s.Meta; } }

        static JObject Fail(string msg) { return new JObject { ["ok"] = false, ["msg"] = msg }; }
        static JToken Prop(JToken b, string k) { return Accounts.Prop(b, k); }
        // r.k — r이 객체가 아니면 undefined
        static JToken G(JToken r, string k) { var o = r as JObject; return o == null ? null : o[k]; }
        static bool T(JToken t) { return JsValue.Truthy(t); }
        // `${x}`
        static string Tx(JToken t) { return JsValue.Str(t); }

        public void Mount(HttpApi api)
        {
            api.AddExact(Phase.Session, "/api/ops", "POST", r => ApiResult.Ok(Handle(r.Sess, r.Body)));
        }

        // ops(sess, body)
        public JObject Handle(Sessions.Sess sess, JToken body)
        {
            var cidT = Prop(body, "cid");
            string cid = JsValue.Slice(T(cidT) ? JsValue.Str(cidT) : "", CidMax);
            if (cid.Length == 0) cid = "x";
            var clients = sess.S["clients"] as JObject;
            if (clients == null) sess.S["clients"] = clients = new JObject();
            var mine = clients[cid] as JObject;
            double last = mine != null ? JsValue.Num(mine["seq"]) : 0;
            var results = new JObject(); double ack = last;
            var list = Prop(body, "ops") as JArray;
            if (list != null)
            {
                foreach (var op in list.Take(MaxOps).ToList())
                {
                    double seq = JsValue.Num(Prop(op, "seq"));   // +op.seq || 0 — op가 null이면 TypeError(→ 500, Node와 같음)
                    if (double.IsNaN(seq)) seq = 0;
                    if (seq <= ack) continue;                       // 이미 처리한 작업(다시 보낸 것)은 건너뛴다
                    JToken r;
                    try { r = RunOp(sess.U, op); }
                    catch (Exception e) { _s.Log.Error(e); r = Fail(MsgError); }
                    if (r != null) results[JsMath.NumberToString(seq)] = r;   // undefined(noTarget 함수가 돌려준 것 없음)는 JSON에서 빠진다
                    else results.Remove(JsMath.NumberToString(seq));
                    ack = seq;
                }
            }
            clients[cid] = new JObject { ["seq"] = JsValue.NumToken(ack), ["at"] = _s.Now };
            if (results.Properties().Any(p => T(p.Value) && T(G(p.Value, "pending")))) _s.Serial.Post(() => OnPending());   // v3.40 검산할 판
            var ids = clients.Properties().Select(p => p.Name).ToList();
            if (ids.Count > KeepClients)
            {
                ids = ids.OrderBy(k => JsValue.Num(G(clients[k], "at"))).ToList();   // 안정 정렬(Array.prototype.sort와 같이)
                foreach (var k in ids.Take(ids.Count - KeepClients)) clients.Remove(k);
            }
            _s.Db.MarkDirty();
            var out_ = new JObject { ["ok"] = true, ["results"] = results, ["ack"] = JsValue.NumToken(ack) };
            foreach (var p in _s.Accounts.Snapshot(sess.U).Properties()) out_[p.Name] = p.Value;
            return out_;
        }

        // runOp(me, op) — 돌려준 C# null = undefined
        public JToken RunOp(JObject me, JToken op)
        {
            var fnT = Prop(op, "fn");
            string fn = T(fnT) ? JsValue.Str(fnT) : "";
            var args = Prop(op, "args") as JArray ?? new JArray();
            if (fn == "soft")
            {
                var a0 = args.Count > 0 ? args[0] : null;
                return SoftUpdate(me, T(a0) ? a0 : new JObject());
            }
            Spec spec;
            if (!Table.TryGetValue(fn, out spec) || !Meta.Has("Store." + fn)) return Fail("모르는 작업입니다: " + fn);   // OPS에 적힌 이름만
            if (spec.Admin && !T(me["admin"])) return Fail("관리자만 할 수 있습니다.");
            if (spec.AdminOrGuest && !T(me["admin"]) && !T(me["guest"])) return Fail("보상은 서버가 정합니다.");   // v3.39
            if (spec.NoGuest && T(me["guest"])) return Fail("필멸자 계정은 상점에서 사고팔 수 없습니다. '새 모험가'로 등록해 주세요.");
            if (spec.Check != null) { var e = spec.Check(args); if (e != null) return Fail(e); }
            if (spec.Today)   // 기기가 보낸 오늘의 날짜는 서버의 오늘 · 어제여야 한다 (기기가 보낸 셋째 값은 버림)
                args = new JArray(args.Count > 0 ? args[0] : JValue.CreateUndefined(), args.Count > 1 ? args[1] : JValue.CreateUndefined(), Meta.PilOkDays(_s.Now));
            if (spec.NoTarget) return Meta.Call("Store." + fn, me, null, args);
            var tgt = Prop(op, "target");
            string key;
            JObject who;
            if (T(tgt))
            {
                key = JsValue.Str(tgt);
                var users = _s.Db.Root["users"] as JObject;
                who = users != null && JsValue.Own(users, key) ? users[key] as JObject : null;
            }
            else { who = me; key = JsValue.Str(me["id"]); }
            if (who == null) return Fail("없는 모험가입니다.");
            if (!ReferenceEquals(who, me) && !T(me["admin"])) return Fail("다른 모험가의 데이터는 바꿀 수 없습니다.");
            var r = Meta.Call("Store." + fn, me, key, args);
            if (spec.Today || fn == "upgradeCard" || fn == "fuseRare" || (fn == "matchArcade" && T(r) && T(G(r, "orb"))) || fn == "buyCard" || fn == "sellCard" || fn == "matchEnd" || fn == "wheelSpin" || fn.EndsWith("Claim", StringComparison.Ordinal))
                LogOp(me, fn, args, r);
            return r ?? JValue.CreateNull();
        }

        // softUpdate(u, a) — v3.45 기기는 바뀐 칸만 보낸다(patch): 그 칸만 고치고, 기기가 지운 칸(drop)만 지운다
        public JObject SoftUpdate(JObject u, JToken a)
        {
            var f = G(a, "fields");
            var fields = T(f) && (f is JObject || f is JArray) ? f : new JObject();
            if (JsJson.Stringify(fields).Length > SoftMaxFields) return Fail("너무 큽니다.");
            Func<string, bool> okKey = k => !Protected.Contains(k) && !SoftBad.Contains(k);
            var fieldList = Keys(fields);
            bool patch = T(G(a, "patch"));
            var drop = G(a, "drop") as JArray;
            // 지울 칸 이름 = String(k). Node는 이름을 글로 바꾸기 전에 거름을 봐서 ["pw"] 같은 배열 이름이 거름을 지나갔다 — C#은 바꾼 글로 본다(QUIRKS)
            var dropKeys = patch && drop != null ? drop.Select(k => JsValue.Str(k)).ToList() : new List<string>();
            // 2026-11-25 기기가 정하는 칸 전체에 상한 — 새 칸 이름으로 계속 보내 db.json을 끝없이 키우는 것을 막는다
            var next = new JObject();
            foreach (var p in u.Properties()) if (okKey(p.Name)) next[p.Name] = p.Value;
            foreach (var k in dropKeys) if (okKey(k)) next.Remove(k);
            foreach (var kv in fieldList) if (okKey(kv.Key)) next[kv.Key] = kv.Value;
            if (next.Count > SoftMaxKeys || JsJson.Stringify(next).Length > SoftMaxBytes) { _s.Log.Log("막음", JsValue.Str(u["id"]), "soft 칸이 너무 큼"); return Fail("저장할 칸이 너무 큽니다."); }
            foreach (var k in dropKeys) if (okKey(k)) u.Remove(k);
            foreach (var kv in fieldList) if (okKey(kv.Key)) u[kv.Key] = kv.Value;
            // for (const id of (a.freshDrop || [])) — 배열 · 글(글자마다)만 돈다, 다른 참 값은 TypeError
            var fd = G(a, "freshDrop");
            if (T(fd))
            {
                IEnumerable<string> drops;
                if (fd is JArray fa) drops = fa.Select(x => JsValue.Str(x)).ToList();
                else if (fd.Type == JTokenType.String) drops = ((string)fd).Select(c => c.ToString()).ToList();
                else throw new InvalidOperationException("TypeError: a.freshDrop is not iterable");
                foreach (var id in drops) { var fr = u["fresh"] as JObject; if (T(u["fresh"]) && fr != null) fr.Remove(id); }
            }
            _s.Db.MarkDirty();
            return new JObject { ["ok"] = true };
        }

        // Object.keys(x) · x[k] — 객체와 배열(번호 칸)
        static List<KeyValuePair<string, JToken>> Keys(JToken x)
        {
            var r = new List<KeyValuePair<string, JToken>>();
            if (x is JObject o) foreach (var p in o.Properties()) r.Add(new KeyValuePair<string, JToken>(p.Name, p.Value));
            else if (x is JArray a) for (int i = 0; i < a.Count; i++) r.Add(new KeyValuePair<string, JToken>(i.ToString(System.Globalization.CultureInfo.InvariantCulture), a[i]));
            return r;
        }

        // ---------- 기록 (server.js logOp — 줄 모양 Node 그대로) ----------

        string Name(JToken id)
        {
            string k = JsValue.Str(id);
            Etherion.Core.Data.CardDef c;
            return id != null && id.Type != JTokenType.Undefined && _s.Data.CARDS.TryGetValue(k, out c) ? c.name : k;
        }

        static JToken At(JArray a, int i) { return i < a.Count ? a[i] : null; }

        // "→ " + (r && r.msg)
        static string Msg(JToken r) { return "→ " + (T(r) ? Tx(G(r, "msg")) : Tx(r)); }

        // args.join(" ")
        static string Join(JArray a) { return string.Join(" ", a.Select(x => x == null || x.Type == JTokenType.Null || x.Type == JTokenType.Undefined ? "" : JsValue.Str(x))); }

        static bool Is(JToken t, string s) { return t != null && t.Type == JTokenType.String && (string)t == s; }

        static readonly Regex ClaimRe = new Regex("^(quest|star|ach|book|rank)Claim$", RegexOptions.CultureInvariant);

        public void LogOp(JObject me, string fn, JArray args, JToken r)
        {
            string ok = T(r) && G(r, "ok") != null && G(r, "ok").Type == JTokenType.Boolean && !(bool)G(r, "ok") ? "→ " + Tx(G(r, "msg")) : "";
            bool rok = T(r) && T(G(r, "ok"));
            string id = JsValue.Str(me["id"]);
            var L = _s.Log;
            if (fn == "buyCard") L.Log("상점", id, "구매 " + Name(At(args, 0)), rok ? "×" + Tx(G(r, "n")) + " (" + Tx(G(r, "price")) + " 조각)" : ok);
            else if (fn == "sellCard") L.Log("상점", id, "판매 " + Name(At(args, 0)), ok);
            else if (fn == "addGold") L.Log("보상", id, "+" + Tx(At(args, 0)) + " 조각 (" + (T(At(args, 1)) ? Tx(At(args, 1)) : "") + ")");
            else if (fn == "grantCard") L.Log("보상", id, "카드 " + Name(At(args, 0)), T(r) ? "" : "(이미 최대)");
            else if (fn == "matchEnd")
                L.Log("보상", id, T(r) && T(G(r, "pending")) ? "판 끝 → 검산 대기"
                    : rok ? "판 끝 " + (T(G(r, "won")) ? "승" : "패") + " +" + Tx(G(r, "gold")) + " 조각" + (T(G(r, "winCard")) ? " · 카드 " + Name(G(r, "winCard")) : "") + (T(G(r, "skip")) ? " (" + Tx(G(r, "skip")) + ")" : "")
                    : Msg(r));
            else if (fn == "wheelSpin")
                L.Log("보상", id, rok ? "수레바퀴 " + Tx(G(r, "kind")) + (T(G(r, "gold")) ? " +" + Tx(G(r, "gold")) : "") + (T(G(r, "card")) ? " 카드 " + Name(G(r, "card")) : "") + (T(G(r, "orb")) ? " · 운명의 구슬" : "") : Msg(r));
            else if (ClaimRe.IsMatch(fn))
                L.Log("수첩", id, fn, Join(args), rok ? "→ +" + (T(G(r, "gold")) ? Tx(G(r, "gold")) : "0") + " 조각" + (T(G(r, "card")) ? " · 카드 " + Name(G(r, "card")) : "") + (T(G(r, "spins")) ? " · 표 " + Tx(G(r, "spins")) : "") + (T(G(r, "title")) ? " · 칭호 " + Tx(G(r, "title")) : "") : Msg(r));
            else if (fn == "upgradeCard") L.Log("강화", id, Name(At(args, 0)), rok ? "→ 됨" : Msg(r));
            else if (fn == "fuseRare")
                L.Log("승화", id, Name(At(args, 0)) + " ×3" + (T(At(args, 1)) ? " + 운명의 구슬" : ""),
                    rok ? "→ " + (Is(G(r, "grade"), "unique") ? "유니크 " : "") + Name(G(r, "got")) + " (" + JsMath.NumberToString(JsMath.Round(JsValue.Num(G(r, "p")) * 1000) / 10) + "%)" : Msg(r));
            else if (fn == "matchArcade" && T(r) && T(G(r, "orb"))) L.Log("보상", id, "운명의 구슬 (파친코)");
            else if (fn == "pilgrimClaim")
                L.Log("순례", id, "첫 승 " + Tx(At(args, 1)) + " " + (Is(At(args, 0), "gamble") ? "뽑기" : "받기"),
                    rok ? (Is(G(r, "k"), "card") ? "→ " + Tx(G(r, "grade")) + " " + Name(G(r, "id")) + (T(G(r, "gold")) ? " (다 가져서 " + Tx(G(r, "gold")) + " 조각)" : "") : "→ " + Tx(G(r, "gold")) + " 조각")
                    : "→ 거절: " + (T(r) ? Tx(G(r, "msg")) : Tx(r)));
        }
    }
}
