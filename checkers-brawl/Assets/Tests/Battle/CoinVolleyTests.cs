using CheckersBrawl.Battle;
using CheckersBrawl.Data;
using NUnit.Framework;

namespace CheckersBrawl.Tests
{
    public sealed class CoinVolleyTests
    {
        const WeaponId Coin = WeaponId.PiecesOfEight;

        [Test]
        public void OneRewardIsOnePackAndEightPhysicalReleasesNeverDrawNextPack()
        {
            var bag = new WeaponInventory();
            bag.AddFiniteSupply(Coin);
            bag.AddFiniteSupply(Coin);
            Assert.That(bag.CoinPackCount, Is.EqualTo(2));
            Assert.That(bag.CountUses(Coin), Is.EqualTo(16));
            Assert.That(bag.EquipFirst(Coin), Is.True);
            var volley = new CoinVolley();
            for (int release = 1; release <= 8; release++)
            {
                Assert.That(volley.TryRelease(bag, release == 1), Is.True);
                Assert.That(volley.Remaining, Is.EqualTo(8 - release));
                Assert.That(bag.CoinPackCount, Is.EqualTo(1));
                Assert.That(bag.CountUses(Coin), Is.EqualTo(8));
                Assert.That(bag.HasEquipped, Is.False);
            }

            Assert.That(bag.EquipFirst(Coin), Is.True);
            Assert.That(volley.TryRelease(bag, false), Is.False);
            Assert.That(bag.CoinPackCount, Is.EqualTo(1));
        }

        [Test]
        public void OldPartialPackKeepsItsRemainingCapAndEarlyEndDoesNotRefund()
        {
            var bag = new WeaponInventory(new[] { new WeaponStack(Coin, 2) });
            bag.EquipFirst(Coin);
            for (int i = 0; i < 3; i++) bag.ConsumeEquipped();
            Assert.That(bag.EquippedCoinPackShots, Is.EqualTo(5));
            var volley = new CoinVolley();
            Assert.That(volley.TryRelease(bag, true), Is.True);
            Assert.That(volley.Remaining, Is.EqualTo(4));
            volley.Finish();
            Assert.That(volley.TryRelease(bag, false), Is.False);
            Assert.That(bag.CountUses(Coin), Is.EqualTo(8));
            bag.EquipFirst(Coin);
            Assert.That(volley.TryRelease(bag, true), Is.True);
            Assert.That(volley.Remaining, Is.EqualTo(7));
        }

        [Test]
        public void InfiniteLegacySlotStillOnlyGrantsEightInOneActivation()
        {
            var bag = new WeaponInventory(new[] { new WeaponStack(Coin, 10) });
            bag.EquipFirst(Coin);
            var volley = new CoinVolley();
            for (int i = 0; i < 8; i++)
                Assert.That(volley.TryRelease(bag, i == 0), Is.True);
            Assert.That(volley.Remaining, Is.Zero);
            Assert.That(volley.TryRelease(bag, false), Is.False);
            Assert.That(bag.CoinPackCount, Is.EqualTo(int.MaxValue));
            Assert.That(volley.TryRelease(bag, true), Is.True, "新回合才可另开");
        }

        [Test]
        public void RunLoadoutKeepsDiceBaselineAndAcceptsFiniteCoinLoot()
        {
            var bag = new WeaponInventory(new[] { new WeaponStack(Coin, 1) });
            bag.ApplyRunLoadout();
            Assert.That(bag.CoinPackCount, Is.Zero);
            Assert.That(bag.Contains(CrewCatalog.FallbackWeapon), Is.True);
            bag.AddFiniteSupply(Coin);
            Assert.That(bag.EquipFirst(Coin), Is.True);
            var volley = new CoinVolley();
            Assert.That(volley.TryRelease(bag, true), Is.True);
            Assert.That(volley.Remaining, Is.EqualTo(7));
            Assert.That(bag.Contains(CrewCatalog.FallbackWeapon), Is.True);
        }
    }
}
