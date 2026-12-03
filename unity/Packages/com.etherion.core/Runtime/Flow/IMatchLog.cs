using System.Collections.Generic;

namespace Etherion.Core.Flow
{
    // 판 기록 글(game.js 108 log(text, cls) → G.log)을 받는 곳. 판(Match.mlog)에 걸어 두면 규칙이 기록 줄을 하나씩 넘긴다.
    //   null이면(기본) 아무 일도 없다 — 글을 만들지도 않는다(규칙 · 정답 견줌은 그대로).
    //   서버가 갖는 판(server/matchwork.js mLog)이 두 사람에게 보내는 글이 이것이다. 화면 절의 log(연출 재생 530 · 저주 연출 4342)는 옮기지 않는다.
    public interface IMatchLog
    {
        void Line(string text, string cls);
    }

    // G.log 그대로: { text, cls } 목록, 5000줄을 넘으면 앞에서 버린다(108 G.log.shift())
    public sealed class MatchLogList : IMatchLog
    {
        public const int Max = 5000;
        public readonly List<(string text, string cls)> Lines = new List<(string text, string cls)>();

        public void Line(string text, string cls)
        {
            Lines.Add((text, cls ?? ""));
            if (Lines.Count > Max) Lines.RemoveAt(0);
        }
    }
}
