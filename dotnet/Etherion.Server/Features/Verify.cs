using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Etherion.Core.Data;
using Etherion.Core.Js;
using Etherion.Core.Online;
using Etherion.Server.Json;
using Newtonsoft.Json.Linq;

namespace Etherion.Server.Features
{
    // server/server.js 462–501 (v3.40 판 검산 일꾼) + server/replay.js.
    //   컴퓨터와 대전 · 순례 · 원정 판이 끝나면(Store.matchEnd가 m.state = "queued", m.job) 일꾼이 판을 다시 두고(Core ServerReplay — Headless.Play replay),
    //   그 결과로 Store.matchSettle이 보상을 넣는다. 일꾼은 따로 돌아(작업 스레드 · 우선순위 낮음) 다시 두는 동안에도 서버는 다른 요청을 받는다.
    //   한 번에 하나(Node 일꾼 프로세스 하나와 같게). 120초를 넘기면 그 일은 "일꾼이 멈췄습니다"로 끝내고 1초 뒤 다시 받는다.
    public sealed class Verify
    {
        public const int TimeoutMsDefault = 120000, RestartMs = 1000;
        public const string MsgStopped = "일꾼이 멈췄습니다";

        sealed class Job { public string Jid, Mid; }

        readonly EtherionServer _s;
        readonly List<Job> _q = new List<Job>();
        Job _busy;
        bool _ready = true;

        // 판 하나 다시 두기(시험이 바꿔 끼운다) — 작업 스레드에서 부른다
        public Func<GameData, JToken, JObject> Work = ServerReplay.Run;
        public int TimeoutMs = TimeoutMsDefault;

        public Verify(EtherionServer s)
        {
            _s = s;
            // 서버를 다시 켜면 못 끝낸 검산을 다시
            foreach (var m in Matches()) if (Is(m["state"], "queued")) m["sent"] = false;
        }

        IEnumerable<JObject> Matches()
        {
            var D = _s.Db.Root["matches"] as JObject;
            if (D == null) return Enumerable.Empty<JObject>();
            return D.Properties().Select(p => p.Value as JObject).Where(x => x != null).ToList();
        }

        static bool Is(JToken t, string s) { return t != null && t.Type == JTokenType.String && (string)t == s; }

        public int Waiting { get { return _q.Count; } }
        public bool Busy { get { return _busy != null; } }

        // rpQueue — 큐 안에서
        public void Queue()
        {
            var D = _s.Db.Root["matches"] as JObject;
            if (D != null)
                foreach (var p in D.Properties())
                {
                    var m = p.Value as JObject;
                    if (m != null && Is(m["state"], "queued") && JsValue.Truthy(m["job"]) && !JsValue.Truthy(m["sent"]) && !_q.Any(j => j.Mid == p.Name))
                        _q.Add(new Job { Jid = p.Name + ":" + JsMath.NumberToString(_s.Now), Mid = p.Name });
                }
            Next();
        }

        // rpNext
        void Next()
        {
            while (_ready && _busy == null && _q.Count > 0)
            {
                var j = _q[0]; _q.RemoveAt(0);
                var D = _s.Db.Root["matches"] as JObject;
                var m = D != null && JsValue.Own(D, j.Mid) ? D[j.Mid] as JObject : null;
                if (m == null || !Is(m["state"], "queued") || !JsValue.Truthy(m["job"])) continue;
                _busy = j; m["sent"] = true;
                Start(j, m["job"].DeepClone());
                return;
            }
        }

        void Start(Job j, JToken job)
        {
            var done = new TaskCompletionSource<JObject>(TaskCreationOptions.RunContinuationsAsynchronously);
            var D = _s.Data; var work = Work;
            var th = new Thread(() =>
            {
                JObject r;
                try { r = work(D, job); }
                catch (Exception e) { var msg = e.Message ?? ""; r = new JObject { ["error"] = msg.Length > 200 ? msg.Substring(0, 200) : msg }; }
                done.TrySetResult(r);
            }) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "etherion-verify" };
            th.Start();
            int limit = TimeoutMs;
            Task.WhenAny(done.Task, Task.Delay(limit)).ContinueWith(t =>
            {
                if (done.Task.IsCompleted)
                {
                    var res = done.Task.Result;
                    _s.Serial.Post(() => { if (_busy != j) return; _busy = null; Done(j, res); Next(); });
                }
                else
                    _s.Serial.Post(() =>
                    {
                        if (_busy != j) return;
                        // Node: 일꾼 프로세스를 죽이고(exit → 그 일은 오류로) 1초 뒤 다시 띄운다. C#은 스레드를 죽일 수 없어 그 스레드는 버려 둔다(QUIRKS)
                        _s.Log.Log("검산", "시간 넘김 — 일꾼을 다시 띄움");
                        _busy = null; _ready = false;
                        Done(j, new JObject { ["error"] = MsgStopped });
                        Task.Delay(RestartMs).ContinueWith(_ => _s.Serial.Post(() => { _ready = true; Queue(); }), TaskScheduler.Default);
                    });
            }, TaskScheduler.Default);
        }

        // rpDone(job, res)
        void Done(Job job, JObject res)
        {
            var D = _s.Db.Root["matches"] as JObject;
            var m = D != null && JsValue.Own(D, job.Mid) ? D[job.Mid] as JObject : null; if (m == null) return;
            var users = _s.Db.Root["users"] as JObject;
            string uid = JsValue.Str(m["uid"]);
            var u = users != null && JsValue.Own(users, uid) ? users[uid] as JObject : null; if (u == null) return;
            try
            {
                var c = (m["job"] as JObject)?["claim"];
                bool err = JsValue.Truthy(res["error"]);
                bool won0 = res["winner"] != null && res["winner"].Type != JTokenType.Null && JsValue.Num(res["winner"]) == 0;
                bool mism = JsValue.Truthy(c) && !err && won0 != JsValue.Truthy((c as JObject)?["won"]);
                var r = _s.Meta.Call("Store.matchSettle", u, uid, new JArray(job.Mid, res));
                string what;
                if (err) what = "실패: " + JsValue.Str(res["error"]);
                else
                {
                    var bt = res["broken"];   // res.broken.length — 없으면 TypeError(Node도 기록 줄 없이 오류만)
                    string bl = bt is JArray ba ? ba.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)
                        : bt != null && bt.Type == JTokenType.String ? ((string)bt).Length.ToString(System.Globalization.CultureInfo.InvariantCulture)
                        : bt == null || bt.Type == JTokenType.Null || bt.Type == JTokenType.Undefined ? throw new InvalidOperationException("TypeError: Cannot read properties of undefined (reading 'length')") : "undefined";
                    what = (won0 ? "승" : "패") + " " + JsValue.Str(res["turn"]) + "턴 부서짐 " + bl + (mism ? " (기기의 말과 다름)" : "");
                }
                var ro = r as JObject;
                var gold = ro?["gold"];
                string tail = "";
                if (JsValue.Truthy(r) && gold != null && gold.Type != JTokenType.Null && gold.Type != JTokenType.Undefined)
                {
                    var wc = ro["winCard"];
                    tail = "→ +" + JsValue.Str(gold) + " 조각"
                        + (JsValue.Truthy(wc) ? " · 카드 " + CardName(wc) : "")
                        + (JsValue.Truthy(ro["skip"]) ? " (" + JsValue.Str(ro["skip"]) + ")" : "");
                }
                _s.Log.Log("검산", JsValue.Str(u["id"]), what, tail);
            }
            catch (Exception e) { _s.Log.Error(e); }
            _s.Db.MarkDirty();
        }

        string CardName(JToken id)
        {
            CardDef c; string k = JsValue.Str(id);
            return _s.Data.CARDS.TryGetValue(k, out c) ? c.name : k;
        }
    }
}
