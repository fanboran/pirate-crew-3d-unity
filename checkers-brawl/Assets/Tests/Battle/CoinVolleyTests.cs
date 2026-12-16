using System.Linq;
using System.Reflection;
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
            Receive(bag, Coin, Coin);
            Assert.That(Packs(bag), Is.EqualTo(2));
            Assert.That(bag.CountUses(Coin), Is.EqualTo(16));
            Assert.That(bag.EquipFirst(Coin), Is.True);
            var volley = new CoinVolley();
            for (int release = 1; release <= 8; release++)
            {
                Assert.That(volley.TryRelease(bag, release == 1), Is.True);
                Assert.That(volley.Remaining, Is.EqualTo(8 - release));
                Assert.That(Packs(bag), Is.EqualTo(1));
                Assert.That(bag.CountUses(Coin), Is.EqualTo(8));
                Assert.That(bag.HasEquipped, Is.False);
            }

            Assert.That(bag.EquipFirst(Coin), Is.True);
            Assert.That(volley.TryRelease(bag, false), Is.False);
            Assert.That(Packs(bag), Is.EqualTo(1));
        }

        [Test]
        public void OldPartialPackKeepsItsRemainingCapAndEarlyEndDoesNotRefund()
        {
            var bag = new WeaponInventory(new[] { new WeaponStack(Coin, 2) });
            bag.EquipFirst(Coin);
            for (int i = 0; i < 3; i++) bag.ConsumeEquipped();
            Assert.That(bag.UsesRemainingAt(bag.EquippedIndex), Is.EqualTo(5));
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
            Assert.That(bag.IsInfiniteAt(bag.EquippedIndex), Is.True);
            Assert.That(volley.TryRelease(bag, true), Is.True, "新回合才可另开");
        }

        [Test]
        public void RunLoadoutKeepsDiceBaselineAndAcceptsFiniteCoinLoot()
        {
            var bag = new WeaponInventory(new[] { new WeaponStack(Coin, 1) });
            var runLoadout = typeof(WeaponInventory).GetMethod("ApplyRunLoadout", BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.That(runLoadout, Is.Not.Null);
            runLoadout.Invoke(bag, null);
            Assert.That(Packs(bag), Is.Zero);
            Assert.That(bag.Contains(CrewCatalog.FallbackWeapon), Is.True);
            Receive(bag, Coin);
            Assert.That(bag.EquipFirst(Coin), Is.True);
            var volley = new CoinVolley();
            Assert.That(volley.TryRelease(bag, true), Is.True);
            Assert.That(volley.Remaining, Is.EqualTo(7));
            Assert.That(bag.Contains(CrewCatalog.FallbackWeapon), Is.True);
        }

        static int Packs(WeaponInventory bag) => bag.ToWeaponIdList().Count(id => id == Coin);

        static void Receive(WeaponInventory bag, params WeaponId[] rewards)
        {
            var receipt = new SupplyReceipt();
            Assert.That(receipt.TryStart(bag, rewards, .35f), Is.True);
            Assert.That(receipt.Tick(.4f, out _), Is.True);
        }
    }
}
