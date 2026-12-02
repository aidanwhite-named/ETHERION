using Xunit;

namespace Etherion.Core.Tests.Basics
{
    public class SmokeTests
    {
        [Fact]
        public void CoreAssembly_IsEtherionCore()
        {
            Assert.Equal("Etherion.Core", typeof(Etherion.Core.CoreInfo).Assembly.GetName().Name);
            Assert.Equal("b7deed93", Etherion.Core.CoreInfo.BaselineCommit);
        }
    }
}
