using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Etherion.Core.Js;
using Etherion.Server.Api;
using Etherion.Server.Json;
using Newtonsoft.Json.Linq;

namespace Etherion.Server.Features
{
    // server/server.js 435–460 — POST /api/trade {fn, args}: 교역소(TradeLocal 함수 이름 그대로, uid = 로그인한 모험가) · 기한 정산 시계(20초).
    //   함수는 Core Meta(MetaApi "TradeLocal.<fn>")가 맡는다.
    public sealed class Trade
    {
        public static readonly HashSet<string> Fns = new HashSet<string>(StringComparer.Ordinal)
            { "board", "get", "mine", "held", "notices", "readAll", "create", "offer", "withdraw", "accept", "cancel", "forceEnd", "liveSettle" };
        static readonly HashSet<string> Logged = new HashSet<string>(StringComparer.Ordinal) { "create", "offer", "withdraw", "accept", "cancel", "forceEnd", "liveSettle" };

        public const int SweepMs = 20000;                       // 기한 정산 시계
        public const int LiveWaitMs = 200, LiveWaitTries = 100;   // v3.44 실시간 거래: 상대 쪽 반영을 200ms마다 · 최대 20초

        readonly EtherionServer _s;
        // 기다리기(시험이 바꿔 끼운다)
        public Func<int, CancellationToken, Task> Delay = (ms, ct) => Task.Delay(ms, ct);

        public Trade(EtherionServer s) { _s = s; }

        IMetaRules Meta { get { return _s.Meta; } }

        public void Mount(HttpApi api)
        {
            api.AddExact(Phase.Session, "/api/trade", "POST", r => Wait(r.Sess, r.Body));
        }

        JObject WithSnap(JObject o, JObject u)
        {
            foreach (var p in _s.Accounts.Snapshot(u).Properties()) o[p.Name] = p.Value;
            return o;
        }

        // trade(sess, body)
        public JObject Handle(Sessions.Sess sess, JToken body)
        {
            var fnT = Accounts.Prop(body, "fn");
            string fn = JsValue.Truthy(fnT) ? JsValue.Str(fnT) : "";
            if (!Fns.Contains(fn)) return new JObject { ["ok"] = false, ["msg"] = "모르는 거래 요청입니다." };
            var args = Accounts.Prop(body, "args") as JArray ?? new JArray();
            string uid = JsValue.Str(sess.U["id"]);
            JToken result;
            try { result = Meta.Call("TradeLocal." + fn, sess.U, uid, args); }
            catch (Exception e) { _s.Log.Error(e); result = new JObject { ["ok"] = false, ["msg"] = "거래 처리 중 문제가 생겼습니다." }; }
            _s.Db.MarkDirty();   // TradeLocal 안의 Store.save() 자리 (Core Meta는 save를 부르지 않는다)
            if (Logged.Contains(fn))
            {
                bool truthy = JsValue.Truthy(result);
                var o = result as JObject;
                _s.Log.Log("거래", uid, fn, truthy && JsValue.Truthy(o?["ok"]) ? "→ 됨" : "→ " + (truthy ? JsValue.Str(o?["msg"]) : JsValue.Str(result)));
            }
            var out_ = new JObject { ["ok"] = true };
            if (result != null) out_["result"] = result;   // undefined면 JSON에서 빠진다
            return WithSnap(out_, sess.U);
        }

        // tradeWait(sess, body) — v3.44 실시간 거래: 먼저 온 쪽은 상대 쪽 반영이 올 때까지 잠깐(최대 20초) 응답을 붙잡아 둔다 → 두 기기가 거의 함께 끝을 본다
        public ApiResult Wait(Sessions.Sess sess, JToken body)
        {
            var out_ = Handle(sess, body);
            var fn = Accounts.Prop(body, "fn");
            if (!(fn != null && fn.Type == JTokenType.String && (string)fn == "liveSettle") || !JsValue.Truthy(out_["result"]) || !JsValue.Truthy((out_["result"] as JObject)?["pending"])) return ApiResult.Ok(out_);
            var args = Accounts.Prop(body, "args") as JArray ?? new JArray();
            JToken peerT = args.Count > 2 ? args[2] : null, keyT = args.Count > 3 ? args[3] : null;
            string peer = JsValue.Truthy(peerT) ? JsValue.Str(peerT) : "";
            string key = JsValue.Slice(JsValue.Truthy(keyT) ? JsValue.Str(keyT) : "", 80);
            var first = out_["result"];
            var u = sess.U;
            string uid = JsValue.Str(u["id"]);
            return ApiResult.Wait(async () =>
            {
                for (int i = 0; i < LiveWaitTries; i++)
                {
                    await Delay(LiveWaitMs, CancellationToken.None);
                    var done = await _s.Serial.Run(() =>
                    {
                        var r = Meta.Call("TradeLocal.liveResult", u, uid, new JArray(peer, key));
                        return JsValue.Truthy(r) ? WithSnap(new JObject { ["ok"] = true, ["result"] = r }, u) : null;
                    });
                    if (done != null) return ApiResult.Ok(done);
                }
                return ApiResult.Ok(await _s.Serial.Run(() => WithSnap(new JObject { ["ok"] = true, ["result"] = first }, u)));
            });
        }

        // 기한 정산 시계: 20초마다 (거래 게시판의 기한이 지난 거래를 성사 · 닫기, 상대 보고 없는 온라인 판 닫기)
        public void Sweep()
        {
            try
            {
                double n = JsValue.Num(Meta.Call("TradeLocal.sweep", null, null, new JArray()));
                if (n != 0 && !double.IsNaN(n)) { _s.Db.MarkDirty(); _s.Log.Log("거래", "기한 정산 " + JsMath.NumberToString(n) + "건"); }
                double k = Meta.Has("Store.matchSweep") ? JsValue.Num(Meta.Call("Store.matchSweep", null, null, new JArray())) : 0;
                if (k != 0 && !double.IsNaN(k)) { _s.Db.MarkDirty(); _s.Log.Log("보상", "상대 보고 없는 온라인 판 " + JsMath.NumberToString(k) + "개 닫음"); }
            }
            catch (Exception e) { _s.Log.Error(e); }
        }
    }
}
