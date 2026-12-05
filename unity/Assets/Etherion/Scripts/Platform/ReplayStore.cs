using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;

namespace Etherion.Client
{
    // 6단계 Task 8: 지난 판 다시보기(js/replays.js Replays) — 컴퓨터와 대전을 마치면 시드 · 덱 · 사람 쪽 수(vlog)를 이 기기에 남긴다(마지막 Keep판).
    //   다시 볼 때는 같은 cfg로 새 판을 열고 기록대로 사람 수를 천천히 둔다(MatchScreen.PlayReplay · ResumeRunner.ViewStep). 보상 · 전적에는 세지 않는다.
    //   웹의 localStorage 대신 persistentDataPath/replays.json — 기기마다 따로, 온라인 대전은 남기지 않는다.
    public sealed class ReplayRec
    {
        public long at;          // 유닉스 ms
        public string who;       // 남긴 모험가 아이디(없으면 연습 대전)
        public bool won;
        public int turn;
        public ResumeData data;  // 판을 다시 여는 것 그대로(seed · g0 · g1 · level · c0 · c1 · n0 · n1 · log)
    }

    public static class ReplayStore
    {
        public const int Keep = 5, MaxLog = 5000;
        public static string PathOverride;   // 시험
        public static string FilePath { get { return PathOverride ?? Path.Combine(Application.persistentDataPath, "replays.json"); } }

        public static List<ReplayRec> All()
        {
            try
            {
                if (!File.Exists(FilePath)) return new List<ReplayRec>();
                var l = JsonConvert.DeserializeObject<List<ReplayRec>>(File.ReadAllText(FilePath));
                return l != null ? l.FindAll(r => r != null && r.data != null && r.data.g0 != null && r.data.g1 != null) : new List<ReplayRec>();
            }
            catch (Exception) { return new List<ReplayRec>(); }
        }

        static void Put(List<ReplayRec> l)
        {
            if (l.Count > Keep) l.RemoveRange(Keep, l.Count - Keep);
            try { File.WriteAllText(FilePath, JsonConvert.SerializeObject(l)); } catch (Exception e) { Debug.LogWarning("replays save: " + e.Message); }
        }

        public static void Add(ReplayRec r)
        {
            if (r == null || r.data == null) return;
            if (r.data.log != null && r.data.log.Count > MaxLog) r.data.log = r.data.log.GetRange(0, MaxLog);
            var l = All(); l.Insert(0, r); Put(l);
        }

        public static void Remove(int i) { var l = All(); if (i >= 0 && i < l.Count) { l.RemoveAt(i); Put(l); } }
        public static void Clear() { try { if (File.Exists(FilePath)) File.Delete(FilePath); } catch (Exception) { } }
    }
}
