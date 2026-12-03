using Etherion.Parity;
using Xunit;
using Xunit.Abstractions;

namespace Etherion.Core.Tests.Basics
{
    // R47: JS 규칙 · 카드 수치는 기준 커밋에서 얼어 있다(Unity 이전 동안, 사용자 결정). 달라졌으면 같음 증명이 흐려진다.
    public class BaselineTests
    {
        readonly ITestOutputHelper _out;
        public BaselineTests(ITestOutputHelper o) { _out = o; }

        [Fact]
        public void Baseline_JsUnchanged()
        {
            var r = BaselineGuard.Check();
            _out.WriteLine(BaselineGuard.Describe(r));
            // git · .git 이 없으면(내보낸 소스 폴더) 견줄 수 없다 — xUnit 2.x에는 동적 건너뛰기가 없어 까닭을 남기고 지나간다(도구 parity도 같은 줄을 찍는다)
            if (r.outcome == BaselineGuard.Outcome.Skipped) return;
            Assert.True(r.outcome == BaselineGuard.Outcome.Same,
                "JS가 기준 커밋 " + r.baseline + " 에서 달라졌다(js · index.html · server · tools/balance/harness.js):\n" + r.detail + "\n"
                + BaselineGuard.Procedure);
        }
    }
}
