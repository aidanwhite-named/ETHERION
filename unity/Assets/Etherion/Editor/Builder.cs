using System;
using System.IO;
using System.Linq;
using Etherion.Client;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;

namespace Etherion.EditorTools
{
    // Unity CLI 일괄 빌드(tools/unity/build.py가 부른다): -executeMethod Etherion.EditorTools.Builder.Build<플랫폼> -etherionOut <길>
    //   결과가 Succeeded가 아니면 EditorApplication.Exit(1). 맥에서 짓는다(3단계 계획 "호스트 변경" 절).
    public static class Builder
    {
        public const string WatchScene = "Assets/Etherion/Scenes/Watch.unity";
        public const string MatchScene = "Assets/Etherion/Scenes/Match.unity";   // 3단계 Task 6: 전장 화면(지금은 컴퓨터끼리)
        const string DataAsset = "Assets/Etherion/Imported/Resources/etherion-data.json";

        [MenuItem("ETHERION/장면 만들기")]
        public static void EnsureScenes()
        {
            Scene(WatchScene, "Watch", typeof(WatchScreen));
            Scene(MatchScene, "Match", typeof(MatchScreen));
        }

        static void Scene(string path, string name, Type screen)
        {
            if (File.Exists(path)) return;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var cam = new GameObject("Main Camera", typeof(Camera));
            cam.tag = "MainCamera";
            var c = cam.GetComponent<Camera>();
            c.clearFlags = CameraClearFlags.SolidColor; c.backgroundColor = Color.black; c.orthographic = true;
            new GameObject(name, screen);
            new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            EditorSceneManager.SaveScene(scene, path);
            AssetDatabase.Refresh();
        }

        static void Common()
        {
            if (!File.Exists(DataAsset)) Fail("데이터 묶음 없음: " + DataAsset + " — python3 tools/unity/sync.py");
            EnsureScenes();
            PlayerSettings.companyName = "ETHERION";
            PlayerSettings.productName = "ETHERION";
            PlayerSettings.bundleVersion = "0.1.0";
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.allowedAutorotateToPortrait = false;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;
            // PC: 창 모드 · 크기 바꿈 · Alt+Enter 전체 화면(처음 크기는 AppBoot.FirstWindow가 모니터에 맞춘다)
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.defaultIsNativeResolution = false;
            PlayerSettings.defaultScreenWidth = 1280;
            PlayerSettings.defaultScreenHeight = 720;
            PlayerSettings.allowFullscreenSwitch = true;
            foreach (var t in new[] { NamedBuildTarget.Android, NamedBuildTarget.iOS, NamedBuildTarget.Standalone })
                PlayerSettings.SetManagedStrippingLevel(t, ManagedStrippingLevel.Minimal);
        }

        static string Out(string fallback)
        {
            var a = Environment.GetCommandLineArgs();
            for (int i = 0; i < a.Length - 1; i++) if (a[i] == "-etherionOut") return a[i + 1];
            return fallback;
        }

        static void Run(BuildTarget target, BuildTargetGroup group, string path, BuildOptions opt = BuildOptions.None)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            var r = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { MatchScene, WatchScene }, locationPathName = path, target = target, targetGroup = group, options = opt,   // Task 8: 앱은 시작 화면(Match)으로 켜진다. 자체 검사는 장면과 상관없음(AppBoot)
            });
            var s = r.summary;
            Debug.Log("ETHERION build " + target + ": " + s.result + " · " + s.totalSize / (1024 * 1024) + " MB · " + s.totalTime + " · " + path);
            if (s.result != BuildResult.Succeeded)
            {
                foreach (var st in r.steps) foreach (var m in st.messages.Where(m => m.type == LogType.Error || m.type == LogType.Exception)) Debug.LogError(m.content);
                Fail("빌드 실패 " + target + ": " + s.result);
            }
        }

        static void Fail(string why) { Debug.LogError(why); if (Application.isBatchMode) EditorApplication.Exit(1); throw new BuildFailedException(why); }

        public static void BuildAndroid()
        {
            Common();
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel24;
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, "com.etherion.unitytest");
            EditorUserBuildSettings.buildAppBundle = false;
            Run(BuildTarget.Android, BuildTargetGroup.Android, Out("Builds/Android/ETHERION-unitytest.apk"));
        }

        public static void BuildMac()
        {
            Common();
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, ScriptingImplementation.IL2CPP);
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Standalone, "com.etherion.unitytest");
            UnityEditor.OSXStandalone.UserBuildSettings.architecture = OSArchitecture.x64ARM64;
            Run(BuildTarget.StandaloneOSX, BuildTargetGroup.Standalone, Out("Builds/Mac/ETHERION.app"));
        }

        // Xcode 프로젝트를 내보낸다. -etherionSim 이면 시뮬레이터 SDK(서명 없이 시뮬레이터에서 켜 보기), 아니면 기기 SDK(서명은 7단계)
        public static void BuildIOS()
        {
            Common();
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.iOS, ScriptingImplementation.IL2CPP);
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.iOS, "com.etherion.unitytest");
            PlayerSettings.iOS.targetOSVersionString = "15.0";
            PlayerSettings.iOS.sdkVersion = Environment.GetCommandLineArgs().Contains("-etherionSim") ? iOSSdkVersion.SimulatorSDK : iOSSdkVersion.DeviceSDK;
            PlayerSettings.iOS.simulatorSdkArchitecture = AppleMobileArchitectureSimulator.ARM64;   // Apple Silicon 시뮬레이터(iOS 27)는 x86_64 앱을 깔지 않는다
            Run(BuildTarget.iOS, BuildTargetGroup.iOS, Out("Builds/iOS/Xcode"));
        }

        public static void BuildWindows()
        {
            Common();
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);
            Run(BuildTarget.StandaloneWindows64, BuildTargetGroup.Standalone, Out("Builds/Windows/ETHERION.exe"));
        }
    }
}
