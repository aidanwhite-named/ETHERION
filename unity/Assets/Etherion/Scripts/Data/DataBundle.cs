using System;
using System.Collections.Generic;
using Etherion.Core.Data;
using Etherion.Core.Flow;
using Newtonsoft.Json;
using UnityEngine;

namespace Etherion.Client
{
    // 앱에 든 데이터 묶음(tools/unity/sync.py가 만든 Imported/Resources/etherion-data.json)을 Core GameData로 읽는다.
    //   묶음 = { "<Core Data 기준 상대 경로, />": "<파일 글>", … }
    public static class DataBundle
    {
        public const string ResourceName = "etherion-data";
        static GameData _shared;
        static readonly object Lock = new object();

        // 판끼리 읽기 전용으로 나눠 쓴다(정의는 고치지 않는다 — dotnet TestData와 같은 약속).
        //   처음 읽기는 메인 스레드에서(Resources.Load) — 화면은 작업 스레드를 띄우기 전에 한 번 부른다
        public static GameData Shared
        {
            get { lock (Lock) { return _shared ?? (_shared = Load()); } }
        }

        public static Dictionary<string, string> Files()
        {
            var ta = Resources.Load<TextAsset>(ResourceName);
            if (ta == null) throw new InvalidOperationException("데이터 묶음 없음: Resources/" + ResourceName + " — python3 tools/unity/sync.py");
            return JsonConvert.DeserializeObject<Dictionary<string, string>>(ta.text);
        }

        public static GameData Load()
        {
            var files = Files();
            return GameData.Load(rel =>
            {
                string s;
                if (!files.TryGetValue(rel, out s)) throw new KeyNotFoundException("데이터 묶음에 없는 파일: " + rel);
                return s;
            });
        }

        public static SelfCheckFile SelfCheckCases()
        {
            var ta = Resources.Load<TextAsset>("selfcheck");
            if (ta == null) throw new InvalidOperationException("Resources/selfcheck.json 없음 — dotnet run --project dotnet/Etherion.Tools -c Release -- selfcheck");
            return SelfCheck.FromJson(ta.text);
        }
    }
}
