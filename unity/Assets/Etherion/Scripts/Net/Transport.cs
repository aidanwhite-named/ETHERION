using System;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using UnityEngine.Networking;

namespace Etherion.Client
{
    // 6단계 Task 1: 서버에 요청 하나 보내고 (상태, 글)을 받는 길. 앱은 UnityWebRequest, 시험은 HttpClient · 가짜.
    public interface ITransport
    {
        // status 0 = 닿지 않음(net)
        Task<(int status, string text)> Send(string method, string url, string body, string token);
    }

    public sealed class UnityTransport : ITransport
    {
        public int TimeoutSec = 30;
        public Task<(int, string)> Send(string method, string url, string body, string token)
        {
            var tcs = new TaskCompletionSource<(int, string)>();
            var req = new UnityWebRequest(url, method) { downloadHandler = new DownloadHandlerBuffer(), timeout = TimeoutSec };
            if (body != null) req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body));
            req.SetRequestHeader("Content-Type", "application/json");
            if (token != null) req.SetRequestHeader("Authorization", "Bearer " + token);
            var op = req.SendWebRequest();
            op.completed += _ =>
            {
                try
                {
                    if (req.result == UnityWebRequest.Result.ConnectionError) tcs.SetResult((0, ""));
                    else tcs.SetResult(((int)req.responseCode, req.downloadHandler.text ?? ""));
                }
                finally { req.Dispose(); }
            };
            return tcs.Task;
        }
    }

    // 시험 · 작업 스레드용(에디터 안에서 실제 로컬 서버에 붙을 때)
    public sealed class HttpTransport : ITransport
    {
        static readonly HttpClient http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        public async Task<(int, string)> Send(string method, string url, string body, string token)
        {
            try
            {
                var m = new HttpRequestMessage(new HttpMethod(method), url);
                if (body != null) m.Content = new StringContent(body, Encoding.UTF8, "application/json");
                if (token != null) m.Headers.TryAddWithoutValidation("Authorization", "Bearer " + token);
                using (var r = await http.SendAsync(m).ConfigureAwait(false))
                    return ((int)r.StatusCode, await r.Content.ReadAsStringAsync().ConfigureAwait(false));
            }
            catch (Exception) { return (0, ""); }
        }
    }
}
