using System;
using System.Collections.Concurrent;
using UnityEngine;

namespace Etherion.Client
{
    // 작업 스레드가 메인 스레드에 일을 넘기는 곳(3단계 Task 3). Update마다 큐를 비운다.
    //   앱이 내려가 있으면 Update가 돌지 않아 일이 쌓였다가 올라올 때 차례대로 돈다 — 한 번만 적용은 MatchSession의 세대 번호가 지킨다.
    public sealed class MainThread : MonoBehaviour
    {
        static readonly ConcurrentQueue<Action> queue = new ConcurrentQueue<Action>();
        static MainThread instance;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Boot()
        {
            if (instance != null) return;
            var go = new GameObject("MainThread");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<MainThread>();
        }

        public static void Post(Action a) { if (a != null) queue.Enqueue(a); }
        // 시험(EditMode — Update가 돌지 않음): 쌓인 일을 지금 돌린다
        public static int Drain() { int n = 0; while (queue.TryDequeue(out var a)) { n++; try { a(); } catch (Exception e) { Debug.LogException(e); } } return n; }

        void Update()
        {
            while (queue.TryDequeue(out var a))
            {
                try { a(); }
                catch (Exception e) { Debug.LogException(e); }
            }
        }
    }
}
