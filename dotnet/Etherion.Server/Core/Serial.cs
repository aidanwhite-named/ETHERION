using System;
using System.Threading;
using System.Threading.Tasks;

namespace Etherion.Server.Core
{
    // 단일 큐 (설계 6.5) — 규칙 호출 · DB 고치기는 모두 여기서 하나씩. Node가 요청을 한 스레드에서 차례로 돌리던 것과 같은 보장:
    //   같은 카드 마지막 1장 · 같은 거래에 겹친 요청도 차례대로. 기다림(롱폴 · 메일 보내기)은 큐 밖에서(HttpApi가 ApiResult.Later로).
    //   큐 안에서 다시 Run을 부르면 그 자리에서 바로 돈다(막히지 않게).
    public sealed class Serial
    {
        readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);   // 기다리는 이들은 온 차례로
        // 지금 큐의 차례를 돌리는 스레드(없으면 0). f는 동기 함수라 "큐 안" = 이 스레드 위에서 f가 도는 중.
        //   예전엔 AsyncLocal이었는데, 큐 안에서 건 ContinueWith · CancellationToken.Register(롱폴 시간 끝 · 끊김)가 그 값을 물려받아
        //   다른 스레드에서 Post가 큐 밖인데도 "안"으로 여겨 바로 돌았다 — 방 기다림 목록을 큐와 함께 고쳐 깨졌다(rooms/e2e)
        volatile int _owner;
        readonly Action<Exception> _onError;

        public Serial(Action<Exception> onError = null) { _onError = onError; }

        public bool Inside { get { return _owner != 0 && _owner == Environment.CurrentManagedThreadId; } }

        public async Task<T> Run<T>(Func<T> f)
        {
            if (Inside) return f();
            await _gate.WaitAsync().ConfigureAwait(false);
            try
            {
                _owner = Environment.CurrentManagedThreadId;
                return f();
            }
            finally
            {
                _owner = 0;
                _gate.Release();
            }
        }

        public Task Run(Action a) { return Run<bool>(() => { a(); return true; }); }

        // 시계 일(300ms 쓰기 · 정리)처럼 기다리지 않고 넣기만 — 오류는 기록만 (server.js uncaughtException처럼 서버를 끄지 않음)
        public void Post(Action a)
        {
            Run(a).ContinueWith(t => { if (t.Exception != null && _onError != null) _onError(t.Exception.GetBaseException()); }, TaskScheduler.Default);
        }
    }
}
