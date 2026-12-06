using NUnit.Framework;
using CheckersBrawl.Data;

namespace CheckersBrawl.Tests.Data
{
    /// <summary>武器面板可玩集合：只有普通炸弹与八枚金币接通投掷链。</summary>
    public sealed class WeaponAvailabilityTests
    {
        [Test]
        public void OnlyBombAndPiecesOfEightArePlayable()
        {
            Assert.IsTrue(WeaponAvailability.IsPlayable(WeaponId.Cannonball));
            Assert.IsTrue(WeaponAvailability.IsPlayable(WeaponId.PiecesOfEight));

            foreach (WeaponId id in System.Enum.GetValues(typeof(WeaponId)))
            {
                if (id == WeaponId.Cannonball || id == WeaponId.PiecesOfEight)
                    continue;
                Assert.IsFalse(WeaponAvailability.IsPlayable(id), id + " 现阶段不应可按");
            }
        }
    }
}
