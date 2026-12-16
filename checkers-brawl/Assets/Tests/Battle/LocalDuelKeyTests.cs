using CheckersBrawl.Core;
using NUnit.Framework;

namespace CheckersBrawl.Battle.Tests
{
    public sealed class LocalDuelKeyTests
    {
        [TestCase("", false)]
        [TestCase("../other/slot", false)]
        [TestCase(@"D:\players\x", false)]
        [TestCase("hello.world", false)]
        [TestCase("slot0001\trow", false)]
        [TestCase("20261217-ink_01", true)]
        public void ASessionKeyCannotChooseAnOutputPath(string key, bool valid)
        {
            Assert.AreEqual(valid, LocalDuel.ValidKey(key));
        }
    }
}
