namespace Etherion.Client
{
    // 3단계 Task 12: 뒤로(안드로이드 뒤로 · PC Esc) 차례 — 웹 BackNav.pop(RJ:100-113, WEB_BATTLE.md 10절)
    //   ① 맨 위 창 닫기 ② 결과 창이면 무시 ③ 끝나지 않은 판이면 항복 확인 창 ④ 시작 화면이면 2.5초 안에 한 번 더 누르면 끝(처음엔 알림)
    public enum BackAct { CloseTop, Ignore, AskSurrender, QuitHint, Quit }

    public sealed class BackButton
    {
        public const double AgainMs = 2500;
        double last = double.NegativeInfinity;

        public BackAct Press(bool topOpen, bool resultOpen, bool inMatch, double nowMs)
        {
            if (topOpen) return BackAct.CloseTop;
            if (resultOpen) return BackAct.Ignore;
            if (inMatch) return BackAct.AskSurrender;
            if (nowMs - last < AgainMs) { last = double.NegativeInfinity; return BackAct.Quit; }
            last = nowMs;
            return BackAct.QuitHint;
        }
    }
}
