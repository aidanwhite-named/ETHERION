using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Etherion.Core.Data;
using Etherion.Core.Flow;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Etherion.Client
{
    // 앱에 든 데이터 묶음(tools/unity/sync.py가 만든 Imported/Resources/etherion-data.json)을 Core GameData로 읽는다.
    //   묶음 = { "<Core Data 기준 상대 경로, />": "<파일 글>", … }
    // 7단계 Task 2(설계 6.6): 서버가 지금 데이터 묶음을 내려준다(server/databundle.js) — 받은 묶음은 기기에(persistentDataPath/data/current.json) 두고
    //   다음부터 그걸 먼저 읽는다(앱에 든 묶음은 처음 켤 때 · 오프라인 · 받은 것이 망가졌을 때).
    //   데이터 버전 = 묶음 글(UTF-8)의 SHA-256 앞 16자리(서버와 같은 셈). 묶음 안 app.json의 minApp보다 낮은 앱은 그 묶음을 쓰지 않는다.
    public static class DataBundle
    {
        public const string ResourceName = "etherion-data";
        static GameData _shared;
        static readonly object Lock = new object();

        // 판끼리 읽기 전용으로 나눠 쓴다(정의는 고치지 않는다 — dotnet TestData와 같은 약속).
        //   처음 읽기는 메인 스레드에서(Resources.Load) — 화면은 작업 스레드를 띄우기 전에 한 번 부른다
        public static GameData Shared
        {
            get { lock (Lock) { if (_shared == null) { string v; _shared = LoadBest(out v); Version = v; } return _shared; } }
        }

        // 지금 쓰는 묶음의 데이터 버전(Shared를 읽은 뒤) · 이 앱의 버전(PlayerSettings bundleVersion)
        static string version;
        public static string Version { get { if (version == null) { var _ = Shared; } return version; } private set { version = value; ClientStamp.Data = value; } }
        static string app;
        public static string AppVersion { get { return app ?? (app = Application.version); } }
        public static string Embedded { get; private set; }   // 앱에 든 묶음의 버전

        public static string VersionOf(string text)
        {
            using (var h = SHA256.Create())
            {
                var b = h.ComputeHash(new UTF8Encoding(false).GetBytes(text));
                var sb = new StringBuilder(16);
                for (int i = 0; i < 8; i++) sb.Append(b[i].ToString("x2"));
                return sb.ToString();
            }
        }

        // "1.2.3" 꼴 견주기(server/databundle.js cmpVer와 같음 — 모자란 자리는 0)
        public static int CmpVer(string a, string b)
        {
            int[] P(string s)
            {
                var r = new int[3]; var parts = (s ?? "0").Split('.', '+', '-');
                for (int i = 0; i < 3 && i < parts.Length; i++) { int n = 0; foreach (var ch in parts[i]) { if (ch < '0' || ch > '9') break; n = n * 10 + (ch - '0'); } r[i] = n; }
                return r;
            }
            var x = P(a); var y = P(b);
            for (int i = 0; i < 3; i++) if (x[i] != y[i]) return x[i] < y[i] ? -1 : 1;
            return 0;
        }

        public static string EmbeddedText()
        {
            var ta = Resources.Load<TextAsset>(ResourceName);
            if (ta == null) throw new InvalidOperationException("데이터 묶음 없음: Resources/" + ResourceName + " — python3 tools/unity/sync.py");
            return ta.text;
        }
        public static Dictionary<string, string> FilesOf(string text) { return JsonConvert.DeserializeObject<Dictionary<string, string>>(text); }
        public static Dictionary<string, string> Files() { return FilesOf(EmbeddedText()); }

        public static string MinAppOf(Dictionary<string, string> files)
        {
            string s;
            if (files == null || !files.TryGetValue("app.json", out s)) return "0.0.0";
            try { return (string)JObject.Parse(s)["minApp"] ?? "0.0.0"; } catch (Exception) { return "0.0.0"; }
        }

        public static GameData Load() { return Load(Files()); }
        public static GameData Load(Dictionary<string, string> files)
        {
            return GameData.Load(rel =>
            {
                string s;
                if (!files.TryGetValue(rel, out s)) throw new KeyNotFoundException("데이터 묶음에 없는 파일: " + rel);
                return s;
            });
        }

        // ── 기기에 둔 묶음 ── (에디터 EditMode 시험 · 갤러리는 앱에 든 것만 — 판이 늘 같게)
        public static string StoreDirOverride;   // 시험: 임시 폴더
        public static string StoreDir { get { return StoreDirOverride ?? Path.Combine(Application.persistentDataPath, "data"); } }
        static string StorePath { get { return Path.Combine(StoreDir, "current.json"); } }
        public static bool UseStored = true;

        static GameData LoadBest(out string v)
        {
            var emb = EmbeddedText();
            Embedded = VersionOf(emb);
            ClientStamp.App = AppVersion;
            if (UseStored && (Application.isPlaying || StoreDirOverride != null))
            {
                try
                {
                    if (File.Exists(StorePath))
                    {
                        var text = File.ReadAllText(StorePath, Encoding.UTF8);
                        var files = FilesOf(text);
                        if (CmpVer(AppVersion, MinAppOf(files)) >= 0) { var d = Load(files); v = VersionOf(text); return d; }
                        Debug.Log("기기에 둔 데이터 묶음은 새 앱이 필요해 앱에 든 묶음을 씀");
                    }
                }
                catch (Exception e) { Debug.LogWarning("기기에 둔 데이터 묶음을 읽지 못해 앱에 든 묶음을 씀: " + e.Message); }
            }
            v = Embedded;
            return Load(FilesOf(emb));
        }

        // 받은 묶음 넣기: 버전 · 최소 앱 버전 · 읽히는지 본 뒤 기기에 쓰고 "곧 바꿀 것"으로 둔다. 문제가 있으면 그 글, 없으면 null
        static GameData pending;
        public static string PendingVersion { get; private set; }
        public static bool HasPending { get { return pending != null; } }
        public static string Store(string text, string v)
        {
            if (string.IsNullOrEmpty(text)) return "빈 묶음";
            if (VersionOf(text) != v) return "버전이 맞지 않음(받다가 깨짐)";
            Dictionary<string, string> files;
            try { files = FilesOf(text); } catch (Exception e) { return "묶음을 읽지 못함: " + e.Message; }
            if (CmpVer(AppVersion, MinAppOf(files)) < 0) return "새 앱이 필요한 묶음(" + MinAppOf(files) + ")";
            GameData d;
            try { d = Load(files); } catch (Exception e) { return "묶음 데이터를 읽지 못함: " + e.Message; }
            try
            {
                Directory.CreateDirectory(StoreDir);
                var tmp = StorePath + ".tmp";
                File.WriteAllText(tmp, text, new UTF8Encoding(false));
                if (File.Exists(StorePath)) File.Delete(StorePath);
                File.Move(tmp, StorePath);
            }
            catch (Exception e) { Debug.LogWarning("데이터 묶음 저장 실패(이번만 씀): " + e.Message); }
            lock (Lock) { pending = d; PendingVersion = v; }
            return null;
        }
        // 받아 둔 묶음으로 바꾼다 — 화면이 GameData를 들고 있으니 부른 뒤 장면을 다시 읽는다(MenuHost.ApplyData)
        public static bool ApplyPending()
        {
            lock (Lock)
            {
                if (pending == null) return false;
                _shared = pending; Version = PendingVersion; pending = null; PendingVersion = null;
                return true;
            }
        }
        // 시험용: 읽은 것만 잊음(파일은 그대로)
        public static void ForgetLoaded() { lock (Lock) { _shared = null; version = null; pending = null; PendingVersion = null; } }
        // 시험용: 기기에 둔 묶음(StoreDir)을 지우고 처음처럼
        public static void ResetForTests()
        {
            lock (Lock) { _shared = null; version = null; pending = null; PendingVersion = null; }
            try { if (File.Exists(StorePath)) File.Delete(StorePath); } catch (Exception) { }
        }

        public static SelfCheckFile SelfCheckCases()
        {
            var ta = Resources.Load<TextAsset>("selfcheck");
            if (ta == null) throw new InvalidOperationException("Resources/selfcheck.json 없음 — dotnet run --project dotnet/Etherion.Tools -c Release -- selfcheck");
            return SelfCheck.FromJson(ta.text);
        }
    }
}
