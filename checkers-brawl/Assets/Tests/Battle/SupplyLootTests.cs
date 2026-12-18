using System;
using System.Linq;
using CheckersBrawl.Combat;
using CheckersBrawl.Data;
using NUnit.Framework;

namespace CheckersBrawl.Battle.Tests
{
    public sealed class SupplyLootTests
    {
        [Test]
        public void DrawsOneToThreeUniformlyWithReplacementAndRealWeaponsOnly()
        {
            var inventory = new WeaponInventory(new[] { new WeaponStack(WeaponId.Cannonball, 10) });
            var map = new[] { new WeaponStack(WeaponId.Dynamite, 10), new WeaponStack(WeaponId.SweepingFlame, 30) };
            var counts = new int[4];
            var loot = new int[17];
            bool repeated = false;
            for (int i = 0; i < 1600; i++)
            {
                var result = SupplyLootRules.Draw(unchecked(i * 10801 + 17), map, inventory);
                Assert.That(result.Count, Is.InRange(1, 3));
                counts[result.Count]++;
                repeated |= result.Distinct().Count() < result.Count;
                foreach (WeaponId id in result)
                {
                    Assert.That(WeaponAvailability.IsPlayable(id), Is.True);
                    Assert.That(id, Is.Not.EqualTo(WeaponId.Cannonball));
                    loot[(int)id]++;
                }
            }

            for (int n = 1; n <= 3; n++) Assert.That(counts[n], Is.InRange(445, 625));
            Assert.That(repeated, Is.True, "两个相同物品必须可以作为两个真实入库件");
            Assert.That(loot[(int)WeaponId.Dynamite], Is.GreaterThan(loot[(int)WeaponId.Banana]));
            Assert.That(loot[(int)WeaponId.Banana], Is.GreaterThan(loot[(int)WeaponId.PiecesOfEight]));
            Assert.That(loot[(int)WeaponId.PiecesOfEight], Is.Positive);
            Assert.That(loot[(int)WeaponId.SweepingFlame], Is.Zero);
            foreach (var id in new[] { WeaponId.Anchor, WeaponId.TidalWave, WeaponId.WoodenCrate, WeaponId.GunpowderBarrel,
                                        WeaponId.RumBottle, WeaponId.Mine, WeaponId.Boulder, WeaponId.VoodooDoll, WeaponId.CherryBomb, WeaponId.ParachuteBomb, WeaponId.Seagull })
                Assert.Greater(loot[(int)id], 0, id.ToString());
        }

        [Test]
        public void DrawIsDeterministicAndFiltersInfiniteInventory()
        {
            var inventory = new WeaponInventory(new[] {
                new WeaponStack(WeaponId.Cannonball, 10), new WeaponStack(WeaponId.PiecesOfEight, 10)
            });
            var map = new[] { new WeaponStack(WeaponId.PiecesOfEight, 30) };
            for (int seed = 0; seed < 30; seed++)
            {
                var a = SupplyLootRules.Draw(seed, map, inventory);
                Assert.That(a, Is.EqualTo(SupplyLootRules.Draw(seed, map, inventory)));
                Assert.That(a.All(id => WeaponAvailability.IsPlayable(id) && !inventory.Contains(id)), Is.True);
            }
        }

        [Test]
        public void FirstTouchOwnsSnapshotAndPaysOnceEvenIfPresentationVanishes()
        {
            var first = new WeaponInventory(new[] { new WeaponStack(WeaponId.Cannonball, 10) });
            var second = new WeaponInventory();
            var receipt = new SupplyReceipt();
            var rolls = new[] { WeaponId.Dynamite, WeaponId.Dynamite, WeaponId.PiecesOfEight };
            Assert.That(receipt.TryStart(first, rolls, 0.35f), Is.True);
            Assert.That(receipt.TryStart(second, new[] { WeaponId.Banana }, 0.35f), Is.False);
            rolls[0] = WeaponId.Banana;
            Assert.That(receipt.Pending, Is.True);
            Assert.That(receipt.Items, Is.EqualTo(new[] {
                WeaponId.Dynamite, WeaponId.Dynamite, WeaponId.PiecesOfEight }));
            Assert.That(first.CountUses(WeaponId.Dynamite), Is.Zero);
            Assert.That(receipt.Tick(0.31f, out var early), Is.False);
            Assert.That(early, Is.Empty);

            // 独立于箱体是否仍存在、打开奖励的棋子是否还活着，原库存句柄上的债只结一次。
            Assert.That(receipt.Tick(0.05f, out var received), Is.True);
            Assert.That(received, Is.EqualTo(new[] {
                WeaponId.Dynamite, WeaponId.Dynamite, WeaponId.PiecesOfEight }));
            Assert.That(receipt.Pending, Is.False);
            Assert.That(receipt.Tick(2f, out var again), Is.False);
            Assert.That(again, Is.Empty);
            Assert.That(first.CountUses(WeaponId.Dynamite), Is.EqualTo(2));
            Assert.That(first.CountUses(WeaponId.PiecesOfEight), Is.EqualTo(8));
            Assert.That(second.Count, Is.Zero);
        }

        [Test]
        public void MultipleCoinsAddFiniteUsesAndEquipThroughTheNormalInventory()
        {
            var inventory = new WeaponInventory();
            var receipt = new SupplyReceipt();
            Assert.That(receipt.TryStart(inventory, Enumerable.Repeat(WeaponId.PiecesOfEight, 12).ToArray(), .35f),
                Is.True);
            Assert.That(receipt.Tick(1f, out _), Is.True);

            Assert.That(inventory.CountUses(WeaponId.PiecesOfEight), Is.EqualTo(96));
            Assert.That(inventory.EquipFirst(WeaponId.PiecesOfEight), Is.True);
            Assert.That(inventory.TryGetEquipped(out WeaponId used), Is.True);
            Assert.That(used, Is.EqualTo(WeaponId.PiecesOfEight));
            Assert.That(inventory.ConsumeEquipped(), Is.False, "每一槽八次，不是一碰就消失");
            Assert.That(inventory.CountUses(used), Is.EqualTo(95));
        }

        [Test]
        public void UnusableOrAlreadyInfiniteAwardsCannotStartAReceipt()
        {
            var inventory = new WeaponInventory(new[] { new WeaponStack(WeaponId.Cannonball, 10) });
            var receipt = new SupplyReceipt();
            Assert.That(receipt.TryStart(inventory, new[] { WeaponId.SweepingFlame }, .35f), Is.False);
            Assert.That(receipt.TryStart(inventory, new[] { WeaponId.Cannonball }, .35f), Is.False);
            Assert.That(receipt.TryStart(inventory, Array.Empty<WeaponId>(), .35f), Is.False);
            Assert.That(receipt.Pending, Is.False);
        }

        [Test]
        public void DynamiteWaitsForRestAndBananaCanPopOnCommand()
        {
            var incoming = new TriggerContext(contact: true, clicked: false, blastHit: false, velocityX: 2f, velocityY: -0.5f);
            var resting = new TriggerContext(contact: false, clicked: false, blastHit: false, velocityX: 0f, velocityY: 0f);
            var clicked = new TriggerContext(contact: false, clicked: true, blastHit: false, velocityX: 2f, velocityY: 3f);
            var dynamite = WeaponCatalog.Get(WeaponId.Dynamite);
            var banana = WeaponCatalog.Get(WeaponId.Banana);
            Assert.That(ProjectileTriggerRules.ShouldDetonateThisFrame(dynamite.Trigger, incoming), Is.False);
            Assert.That(ProjectileTriggerRules.ShouldDetonateThisFrame(dynamite.Trigger, resting), Is.True);
            Assert.That(ProjectileTriggerRules.ShouldDetonateThisFrame(dynamite.Trigger, clicked), Is.False);
            Assert.That(ProjectileTriggerRules.ShouldDetonateThisFrame(banana.Trigger, clicked), Is.True);
            ProjectileContactRules.Resolve(WeaponId.Banana, out _, out float bounce);
            Assert.That(bounce, Is.EqualTo(0.8f));
            Assert.That(WeaponAvailability.IsPlayable(WeaponId.SweepingFlame), Is.False);
        }
    }
}
