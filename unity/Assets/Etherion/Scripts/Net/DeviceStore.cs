using System;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Etherion.Client
{
    // 6단계 Task 1: 기기 안 저장(설계 6.4) — persistentDataPath/etherion/device.json 하나에 토큰 · 서버 주소 · 마지막 덱 사본 등을 둔다.
    //   설정(pref.*)은 지금처럼 PlayerPrefs. 쓰기는 tmp → 바꿔치기.
    public static class DeviceStore
    {
        static JObject data;
        static string dirOverride;
        public static string Dir { get { return dirOverride ?? Path.Combine(Application.persistentDataPath, "etherion"); } }
        static string FilePath { get { return Path.Combine(Dir, "device.json"); } }

        // 시험: 다른 폴더를 쓴다(null이면 원래대로)
        public static void UseDir(string dir) { dirOverride = dir; data = null; }

        static JObject D
        {
            get
            {
                if (data != null) return data;
                try { data = File.Exists(FilePath) ? JObject.Parse(File.ReadAllText(FilePath)) : new JObject(); }
                catch (Exception) { data = new JObject(); }
                return data;
            }
        }

        public static string Get(string key) { var t = D[key]; return t == null || t.Type == JTokenType.Null ? null : (string)t; }
        public static JToken GetJ(string key) { return D[key]; }
        public static void Set(string key, string v) { if (v == null) D.Remove(key); else D[key] = v; Save(); }
        public static void SetJ(string key, JToken v) { if (v == null) D.Remove(key); else D[key] = v; Save(); }

        static void Save()
        {
            try
            {
                Directory.CreateDirectory(Dir);
                var tmp = FilePath + ".tmp";
                File.WriteAllText(tmp, D.ToString(Newtonsoft.Json.Formatting.None));
                if (File.Exists(FilePath)) File.Delete(FilePath);
                File.Move(tmp, FilePath);
            }
            catch (Exception e) { Debug.LogWarning("기기 저장 실패: " + e.Message); }
        }
    }
}
