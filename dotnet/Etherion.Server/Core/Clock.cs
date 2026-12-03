using System;

namespace Etherion.Server.Core
{
    // JS Date.now() 자리 — 시험은 시계를 바꿔 끼운다
    public interface IClock
    {
        // 1970-01-01 UTC부터 밀리초 (Date.now())
        long NowMs { get; }
    }

    public sealed class SystemClock : IClock
    {
        public long NowMs { get { return DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(); } }
    }

    // 시험용: 손으로 움직이는 시계
    public sealed class ManualClock : IClock
    {
        long _now;
        public ManualClock(long now) { _now = now; }
        public long NowMs { get { return System.Threading.Interlocked.Read(ref _now); } }
        public void Set(long ms) { System.Threading.Interlocked.Exchange(ref _now, ms); }
        public void Advance(long ms) { System.Threading.Interlocked.Add(ref _now, ms); }
    }

    public static class ClockExt
    {
        // Node new Date()의 getHours() · getDate() … = 이 컴퓨터의 지역 시각
        public static DateTime Local(this IClock c) { return DateTimeOffset.FromUnixTimeMilliseconds(c.NowMs).ToLocalTime().DateTime; }
    }
}
