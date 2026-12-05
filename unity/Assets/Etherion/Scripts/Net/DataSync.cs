using System;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Etherion.Client
{
    // 7단계 Task 2(설계 6.6 "업데이트"): /api/hello의 data { v 데이터 버전, minApp 최소 앱 버전, update 내려받기 주소? }를 보고
    //   ① 앱이 minApp보다 낮으면 UpdateNeeded(→ MenuHost가 업데이트 안내 · 판 시작 · 방은 서버도 거절)
    //   ② 데이터 버전이 다르면 /api/data?v=…로 묶음을 받아 DataBundle.Store(버전 · 최소 앱 · 읽히는지 확인 → 기기에 씀) → Pending
    //      MenuHost가 안전한 때(타이틀 뒤 · 판에서 돌아올 때 · 대기실)에 DataBundle.ApplyPending + 장면 다시 읽기.
    //   판 시작 · 방에서 서버가 stale(옛 데이터) · update(옛 앱)로 거절하면 Flag로 알려 다시 확인한다.
    public static class DataSync
    {
        public static string UpdateNeeded { get; private set; }   // 필요한 최소 앱 버전(앱이 낮을 때만)
        public static string UpdateUrl { get; private set; }
        public static string LastError { get; private set; }
        public static event Action Changed;                       // 받아 둔 묶음이 생김 · 업데이트가 필요해짐
        static Task<bool> running;

        // 서버가 알린 것으로 확인 · 받기. 돌려주는 값 = 바꿀 묶음이 있는가(HasPending)
        public static Task<bool> Check(Net net)
        {
            if (running != null && !running.IsCompleted) return running;
            return running = Run(net);
        }

        static async Task<bool> Run(Net net)
        {
            var d = net == null || net.Info == null ? null : net.Info["data"] as JObject;
            if (d == null) return DataBundle.HasPending;   // 데이터를 내려주지 않는 서버(옛 서버)
            string v = (string)d["v"], min = (string)d["minApp"] ?? "0.0.0";
            UpdateUrl = (string)d["update"];
            if (DataBundle.CmpVer(DataBundle.AppVersion, min) < 0)
            {
                bool was = UpdateNeeded == min; UpdateNeeded = min;
                if (!was) Changed?.Invoke();
                return false;
            }
            UpdateNeeded = null;
            if (string.IsNullOrEmpty(v) || v == DataBundle.Version) return false;
            if (v == DataBundle.PendingVersion) return true;
            var (st, text) = await net.Raw("GET", "/api/data?v=" + v);
            if (st != 200) { LastError = "데이터 묶음을 받지 못함(" + st + ")"; Debug.LogWarning(LastError); return false; }
            var err = DataBundle.Store(text, v);
            if (err != null) { LastError = err; Debug.LogWarning("데이터 묶음: " + err); return false; }
            LastError = null;
            Debug.Log("데이터 묶음 " + v + " 받음(지금 " + DataBundle.Version + ")");
            Changed?.Invoke();
            return true;
        }

        // 서버가 판 시작 · 방을 거절하며 붙인 표(stale · update) — 있으면 hello를 다시 받아 확인
        public static bool Flag(Net net, JToken r)
        {
            var o = r as JObject;
            if (o == null || net == null || (o.Value<bool?>("stale") != true && o.Value<bool?>("update") != true)) return false;
            _ = Recheck(net);
            return true;
        }
        static async Task Recheck(Net net) { if (await net.Hello()) await Check(net); }
    }
}
