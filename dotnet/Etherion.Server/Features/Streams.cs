using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Etherion.Server.Api;
using Etherion.Server.Core;
using Newtonsoft.Json.Linq;

namespace Etherion.Server.Features
{
    // 커서 사건 흐름의 "기다림 · 깨우기" 틀 — 방(ver) · 대기실(n/nv) · 중계(n) · (뒤에) 판(ver/ln/en)이 함께 쓴다.
    //   Node의 롱폴 꼴 그대로: 기다리는 이(Hold)를 목록(WaitList)에 걸어 두고, 바뀌면 깨운다(Done — 그때의 답을 큐 안에서 만든다).
    //   holdMs가 지나면 시간 끝(onTimeout — 보통 목록에서 빼고 Done), 기기가 먼저 끊으면 몸 없이 끝(Node `res(null)` → `res.end()`).
    //   Task 22의 WebSocket도 같은 WaitList에 걸어 "커서보다 새 것"을 받는다.
    //   모든 Done · 목록 고치기는 큐(Serial) 안에서. 시간 끝 · 끊김은 큐에 넣어(Post) 차례로 한다.
    public sealed class Hold
    {
        readonly TaskCompletionSource<JToken> _tcs = new TaskCompletionSource<JToken>(TaskCreationOptions.RunContinuationsAsynchronously);
        readonly Func<JToken> _answer;
        CancellationTokenSource _timer;
        CancellationTokenRegistration _abort;

        public readonly string Uid;   // 방: 누구의 기다림인가 (drop이 그 사람 것만 끝낸다)
        public bool Ended { get; private set; }
        public Task<JToken> Task { get { return _tcs.Task; } }

        internal Hold(string uid, Func<JToken> answer) { Uid = uid; _answer = answer; }

        // 깨우기: 한 번만. 그때의 답을 만들어 돌려준다 (Node w.done())
        public void Done()
        {
            if (Ended) return;
            Ended = true; Stop();
            JToken body;
            try { body = _answer(); }
            catch (Exception e) { _tcs.TrySetException(e); return; }
            _tcs.TrySetResult(body);
        }

        // 기기가 끊음: 답 없이 끝 (Node req.on("close") → res(null))
        internal void Drop()
        {
            if (Ended) return;
            Ended = true; Stop();
            _tcs.TrySetResult(null);
        }

        void Stop()
        {
            var t = _timer; _timer = null;
            if (t != null) { try { t.Cancel(); } catch (ObjectDisposedException) { } t.Dispose(); }
            _abort.Dispose();
        }

        internal void Arm(Streams s, int holdMs, Action onTimeout, Action onClose, CancellationToken aborted)
        {
            _timer = new CancellationTokenSource();
            var tok = _timer.Token;
            s.Delay(holdMs, tok).ContinueWith(t => { if (!t.IsCanceled) s.Serial.Post(() => { if (!Ended) onTimeout(); }); }, TaskScheduler.Default);
            if (aborted.CanBeCanceled) _abort = aborted.Register(() => s.Serial.Post(() => { if (Ended) return; onClose(); Drop(); }));
        }
    }

    // 기다리는 이들 (온 차례)
    public sealed class WaitList
    {
        readonly List<Hold> _list = new List<Hold>();
        public int Count { get { return _list.Count; } }
        public void Add(Hold h) { _list.Add(h); }
        public bool Remove(Hold h) { return _list.Remove(h); }
        public void Clear() { _list.Clear(); }

        // 모두 깨움 (목록을 먼저 비우고 — Node `waiters.delete(id); for (w of list) w.done()`)
        public void WakeAll()
        {
            if (_list.Count == 0) return;
            var all = _list.ToArray(); _list.Clear();
            foreach (var h in all) h.Done();
        }

        // 그 사람 것만 깨우고 나머지는 남김
        public void WakeUid(string uid)
        {
            var rest = new List<Hold>(); var hit = new List<Hold>();
            foreach (var h in _list) (h.Uid == uid ? hit : rest).Add(h);
            _list.Clear(); _list.AddRange(rest);
            foreach (var h in hit) h.Done();
        }
    }

    public sealed class Streams
    {
        public readonly Serial Serial;
        // 붙잡는 시간 재기 — 시험은 바꿔 끼운다
        public Func<int, CancellationToken, Task> Delay = (ms, ct) => System.Threading.Tasks.Task.Delay(ms, ct);

        public Streams(Serial serial) { Serial = serial; }

        // 큐 안에서 부른다: 기다림 하나를 만들고(link로 목록에 걸고) 큐 밖에서 기다리는 답을 돌려준다.
        //   onTimeout: holdMs 뒤(큐 안) — 보통 목록에서 빼고 h.Done(). onClose: 기기가 끊었을 때 목록에서 빼기.
        public Hold Begin(string uid, Func<JToken> answer)
        {
            return new Hold(uid, answer);
        }

        public ApiResult Wait(Hold h, int holdMs, Action onTimeout, Action onClose, CancellationToken aborted)
        {
            h.Arm(this, holdMs, onTimeout, onClose, aborted);
            return ApiResult.Wait(async () =>
            {
                var body = await h.Task.ConfigureAwait(false);
                return body == null ? ApiResult.End() : ApiResult.Ok(body);
            });
        }
    }
}
