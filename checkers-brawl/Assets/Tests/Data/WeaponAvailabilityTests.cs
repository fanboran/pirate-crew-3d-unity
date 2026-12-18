using NUnit.Framework;
using CheckersBrawl.Data;

namespace CheckersBrawl.Tests.Data
{
    /// <summary>仅接通真实玩法的武器可以装备或作为补给。</summary>
    public sealed class WeaponAvailabilityTests
    {
        [Test]
        public void OnlyCompleteWeaponBehaviorsArePlayable()
        {
            foreach (WeaponId id in System.Enum.GetValues(typeof(WeaponId)))
            {
                bool expected = id == WeaponId.Cannonball || id == WeaponId.Dynamite
                    || id == WeaponId.Banana || id == WeaponId.PiecesOfEight
                    || id == WeaponId.WoodenCrate || id == WeaponId.GunpowderBarrel
                    || id == WeaponId.Anchor || id == WeaponId.TidalWave
                    || id == WeaponId.Mine || id == WeaponId.RumBottle
                    || id == WeaponId.Boulder || id == WeaponId.VoodooDoll
                    || id == WeaponId.CherryBomb || id == WeaponId.ParachuteBomb || id == WeaponId.Seagull;
                Assert.That(WeaponAvailability.IsPlayable(id), Is.EqualTo(expected), id.ToString());
            }
        }
    }
}
