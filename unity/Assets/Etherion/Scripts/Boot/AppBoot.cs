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

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Boot()
        {
            CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
            CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.InvariantCulture;
            Thread.CurrentThread.CurrentCulture = CultureInfo.InvariantCulture;
            Thread.CurrentThread.CurrentUICulture = CultureInfo.InvariantCulture;
            Application.targetFrameRate = 60;
            Screen.orientation = ScreenOrientation.AutoRotation;
            Screen.autorotateToPortrait = false;
            Screen.autorotateToPortraitUpsideDown = false;
            Screen.autorotateToLandscapeLeft = true;
            Screen.autorotateToLandscapeRight = true;

            var outFile = ArgAfter(SelfCheckArg);
            if (outFile != null && !Application.isEditor) RunSelfCheckAndQuit(outFile);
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
