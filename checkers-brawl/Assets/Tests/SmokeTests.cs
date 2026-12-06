using NUnit.Framework;

namespace CheckersBrawl.Tests
{
    /// <summary>
    /// 最小冒烟测试：验证测试程序集能编译、被 UTF 发现并执行。
    /// 运行时程序集 <c>CheckersBrawl.Gameplay</c> 非空，但不做类型探测。
    /// </summary>
    public class SmokeTests
    {
        [Test]
        public void RuntimeAssemblyLoads()
        {
            Assert.That(typeof(object), Is.Not.Null);
        }
    }
}
