using System;
using System.Globalization;
using System.IO;
using System.Threading;
using Etherion.Core.Flow;
using UnityEngine;

namespace Etherion.Client
{
    // 켜질 때 한 번: 문화권(RULINGS — 호스트는 invariant) · 프레임 · 가로 고정.
    //   명령줄 -etherion-selfcheck <파일> 이면 화면 없이 자체 검사만 돌려 "PASS n/n" · "FAIL …"을 파일에 쓰고 끝낸다(통과 0 · 실패 1).
    public static class AppBoot
    {
        public const string SelfCheckArg = "-etherion-selfcheck";

        // 소리를 들을 귀(AudioListener): 장면 카메라에 없어 Unity가 아무 소리도 내지 않던 것 — 장면이 바뀌어도 남는 것 하나
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Ears() { EnsureListener(); }
        public static void EnsureListener()
        {
            if (!Application.isPlaying || UnityEngine.Object.FindAnyObjectByType<AudioListener>() != null) return;
            var go = new GameObject("Ears"); UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<AudioListener>();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Boot()
        {
            CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
            CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.InvariantCulture;
            Thread.CurrentThread.CurrentCulture = CultureInfo.InvariantCulture;
            Thread.CurrentThread.CurrentUICulture = CultureInfo.InvariantCulture;
            Application.targetFrameRate = 60;
            ClientStamp.App = DataBundle.AppVersion;   // 7단계 Task 2: Application.version은 메인 스레드에서만 — 요청 머리글 · 데이터 묶음 확인이 작업 스레드에서도 읽는다
            Screen.orientation = ScreenOrientation.AutoRotation;
            Screen.autorotateToPortrait = false;
            Screen.autorotateToPortraitUpsideDown = false;
            Screen.autorotateToLandscapeLeft = true;
            Screen.autorotateToLandscapeRight = true;

            if (!Application.isMobilePlatform && !Application.isEditor && !Application.isBatchMode) FirstWindow();

            var outFile = ArgAfter(SelfCheckArg);
            if (outFile != null && !Application.isEditor) RunSelfCheckAndQuit(outFile);
        }

        // PC: 처음 켤 때 한 번 창 모드(지금 모니터의 85% 안 16:9)로 연다 — 창은 모니터 사이로 옮기고 크기를 바꿀 수 있다.
        //   그 뒤로는 사용자가 고른 모드(F11 · Alt+Enter)를 Unity가 기억한다. 옛 판이 남긴 전체 화면 기억도 이 한 번으로 덮는다.
        const string PrefWindow = "etherion.pref.window";
        static void FirstWindow()
        {
            if (PlayerPrefs.GetString(PrefWindow, "") == "1") return;
            PlayerPrefs.SetString(PrefWindow, "1"); PlayerPrefs.Save();
            Windowed();
        }

        public static Vector2Int WindowSize(int dw, int dh)
        {
            float w = Mathf.Min(1600, dw * .85f), h = w * 9 / 16;
            if (h > dh * .85f) { h = dh * .85f; w = h * 16 / 9; }
            return new Vector2Int(Mathf.RoundToInt(w), Mathf.RoundToInt(h));
        }

        public static void Windowed()
        {
            var d = Screen.mainWindowDisplayInfo;
            int dw = d.width > 0 ? d.width : Screen.currentResolution.width, dh = d.height > 0 ? d.height : Screen.currentResolution.height;
            var s = WindowSize(dw, dh);
            Screen.SetResolution(s.x, s.y, FullScreenMode.Windowed);
        }

        // F11: 창 ↔ 전체 화면(지금 창이 있는 모니터)
        public static void ToggleFullscreen()
        {
            if (Application.isMobilePlatform) return;
            if (Screen.fullScreenMode == FullScreenMode.Windowed)
            {
                var d = Screen.mainWindowDisplayInfo;
                Screen.SetResolution(d.width, d.height, FullScreenMode.FullScreenWindow);
            }
            else Windowed();
        }

        public static string ArgAfter(string name)
        {
            var a = Environment.GetCommandLineArgs();
            for (int i = 0; i < a.Length - 1; i++) if (a[i] == name) return a[i + 1];
            return null;
        }

        static void RunSelfCheckAndQuit(string outFile)
        {
            string line; int code;
            try
            {
                var r = SelfCheck.Run(DataBundle.Shared, DataBundle.SelfCheckCases(), null);
                line = r.Line; code = r.Ok ? 0 : 1;
            }
            catch (Exception e) { line = "FAIL threw " + e; code = 1; }
            try { File.WriteAllText(outFile, line + "\n"); } catch (Exception e) { Debug.LogError("selfcheck: 결과를 쓰지 못함 " + e.Message); code = 1; }
            Debug.Log("selfcheck: " + line);
            Application.Quit(code);
        }
    }
}
