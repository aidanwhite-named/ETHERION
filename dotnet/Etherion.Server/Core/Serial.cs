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
        readonly AsyncLocal<bool> _inside = new AsyncLocal<bool>();
        readonly Action<Exception> _onError;

        public Serial(Action<Exception> onError = null) { _onError = onError; }

        public bool Inside { get { return _inside.Value; } }

        public async Task<T> Run<T>(Func<T> f)
        {
            if (_inside.Value) return f();
            await _gate.WaitAsync().ConfigureAwait(false);
            try
            {
                _inside.Value = true;
                return f();
            }
            finally
            {
                _inside.Value = false;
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
