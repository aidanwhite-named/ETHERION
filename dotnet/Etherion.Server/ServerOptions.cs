using System;
using System.IO;
using Etherion.Core.Data;
using Etherion.Server.Core;

namespace Etherion.Server
{
    // 서버를 짜는 데 바깥에서 넣는 것 — 시험은 시계 · 출력 · 경로 · 미리 읽은 게임 데이터를 바꿔 끼운다
    public sealed class ServerOptions
    {
        public string[] Args = new string[0];
        public Func<string, string> Env = Environment.GetEnvironmentVariable;
        public IClock Clock = new SystemClock();
        public TextWriter Out, Err;
        public string RepoRoot = ServerPaths.RepoRoot();
        public GameData GameData;
        // 메타 규칙 (null이면 임시 구현 TempMetaRules — Core Meta가 들어오면 그것)
        public Func<EtherionServer, Etherion.Server.Features.IMetaRules> Meta;   // null이면 --gamedata(또는 기본 자리)에서 읽음
        // 서버 판 (null이면 임시 NoMatchHost — 늘 "판을 시작하지 못했습니다.")
        public Func<EtherionServer, Etherion.Server.Features.IMatchHost> Match;
    }
}
