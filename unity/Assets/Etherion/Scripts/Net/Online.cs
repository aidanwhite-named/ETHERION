using System.Threading.Tasks;
using UnityEngine;

namespace Etherion.Client
{
    // 6단계 Task 1: 앱 하나에 서버 연결 하나 — 서버 주소 고르기 · 토큰 저장 · 늦게 보내기(60ms) · 다시 보내기(3초).
    //   서버 주소: 기기에 적어 둔 것(설정 화면 · 시험) → 빌드 때 넣은 Resources/server(.txt) → 없으면 오프라인(연습 대전만).
    public static class Online
    {
        public const string KeyToken = "token", KeyServer = "server";
        public static Net Net { get; private set; }
        public static bool Ready { get { return Net != null && Net.On; } }
        public static bool LoggedIn { get { return Ready && Net.Token != null && Net.Me != null; } }

        public static string ServerAddress()
        {
            var s = DeviceStore.Get(KeyServer);
            if (!string.IsNullOrEmpty(s)) return s.Trim().TrimEnd('/');
            var t = Resources.Load<TextAsset>("server");
            if (t == null) return null;
            foreach (var line in t.text.Split('\n'))
            {
                var l = line.Trim();
                if (l.StartsWith("http://", System.StringComparison.Ordinal) || l.StartsWith("https://", System.StringComparison.Ordinal)) return l.TrimEnd('/');
            }
            return null;
        }

        // 켜질 때: 서버 확인 → 저장한 토큰으로 다시 붙기. 돌려주는 값 = 서버에 닿았는가
        public static async Task<bool> Boot(ITransport tr = null)
        {
            var addr = ServerAddress();
            if (addr == null) { Net = null; return false; }
            Net = new Net(tr ?? new UnityTransport(), addr);
            Net.TokenSaved = t => DeviceStore.Set(KeyToken, t);
            Net.FlushSoon = () => Later(.06f, () => { var _ = Net.Flush(); });
            Net.RetryLater = () => Later(3f, () => { var _ = Net.Flush(); });
            if (!await Net.Hello()) return false;
            try { await DataSync.Check(Net); } catch (System.Exception e) { Debug.LogWarning("데이터 묶음 확인: " + e.Message); }   // 7단계 Task 2
            var tok = DeviceStore.Get(KeyToken);
            if (tok != null)
            {
                var r = await Net.Resume(tok);
                if (!r.ok && !r.net) DeviceStore.Set(KeyToken, null);
            }
            return true;
        }

        static void Later(float sec, System.Action a)
        {
            if (!Application.isPlaying) { a(); return; }
            Task.Delay((int)(sec * 1000)).ContinueWith(_ => MainThread.Post(a));
        }
    }
}
