using System;
using System.Linq;
using CheckersBrawl.Data;
using NUnit.Framework;

namespace CheckersBrawl.Battle.Tests
{
    public sealed class BattleOpeningKitTests
    {
        static readonly WeaponId[] AirAndWind =
            { WeaponId.Anchor, WeaponId.Banana, WeaponId.Boulder, WeaponId.Seagull };
        static readonly WeaponId[] ShoreControl =
            { WeaponId.TidalWave, WeaponId.Dynamite, WeaponId.RumBottle };
        static readonly WeaponId[] CoverAndEdges =
            { WeaponId.WoodenCrate, WeaponId.CherryBomb, WeaponId.Mine };
        static readonly WeaponId[] RelayAndDisplacement =
            { WeaponId.GunpowderBarrel, WeaponId.ParachuteBomb, WeaponId.VoodooDoll };

        static readonly WeaponId[] TacticalSet = AirAndWind.Concat(ShoreControl)
            .Concat(CoverAndEdges).Concat(RelayAndDisplacement).ToArray();

        // 审核用的席位表，不复写生产的槽位步进算法。
        static WeaponId[][] ExpectedFor(int count) => count switch
        {
            1 => new[] { TacticalSet },
            2 => new[] { AirAndWind.Concat(CoverAndEdges).ToArray(), ShoreControl.Concat(RelayAndDisplacement).ToArray() },
            3 => new[] { AirAndWind.Concat(RelayAndDisplacement).ToArray(), ShoreControl, CoverAndEdges },
            4 => new[] { AirAndWind, ShoreControl, CoverAndEdges, RelayAndDisplacement },
            _ => throw new ArgumentOutOfRangeException(nameof(count)),
        };

        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        [TestCase(4)]
        public void EveryTeamSizeDistributesTheThirteenActualTacticsAcrossTheExpectedSeats(int count)
        {
            var bags = Enumerable.Range(0, count).Select(_ => new WeaponInventory()).ToArray();
            var expected = ExpectedFor(count);

            for (int slot = 0; slot < count; slot++)
            {
                WeaponInventory bag = bags[slot];
                BattleOpeningKit.ApplyTo(bag, slot, count);
                var granted = bag.ToWeaponIdList();
                CollectionAssert.AreEquivalent(expected[slot], granted, $"{count} 人队的第 {slot + 1} 席");
                Assert.AreEqual(expected[slot].Length, bag.Count, "每件道具只有一个发放槽位");
                foreach (WeaponId id in granted)
                {
                    Assert.IsTrue(WeaponAvailability.IsPlayable(id), $"不可把未接好操作的 {id} 发入实战");
                    Assert.IsTrue(WeaponCatalog.TryGet(id, out var spec), $"{id} 缺实际武器目录定义");
                    Assert.AreEqual(id, spec.Id);
                    Assert.IsFalse(bag.IsInfiniteAt(bag.FirstIndexOf(id)), $"{id} 不应被发成无限");
                    Assert.AreEqual(Math.Max(1, spec.MaxReuses), bag.CountUses(id), $"{id} 按正式目录发一份而非发满弹药");
                }
            }

            WeaponId[] combined = bags.SelectMany(b => b.ToWeaponIdList()).ToArray();
            Assert.AreEqual(13, combined.Length);
            Assert.AreEqual(13, combined.Distinct().Count(), "空背包的小队在并席时不漏发、不跨棋重复发");
            CollectionAssert.AreEquivalent(TacticalSet, combined);
        }

        [Test]
        public void AppendingTacticsPreservesCommonItemsExistingRolesAndPartiallyUsedStock()
        {
            var bag = new WeaponInventory(new[]
            {
                new WeaponStack(WeaponId.Cannonball, 10), // 常备、无限
                new WeaponStack(WeaponId.Banana, 10), // 已有本席战术道具，不再发一份有限装
                new WeaponStack(WeaponId.WoodenCrate, 3), // 原本三份有限装
                new WeaponStack(WeaponId.PiecesOfEight, 2), // 两个可复用槽，各自保留已消耗次数
            });
            int equipped = bag.FirstIndexOf(WeaponId.PiecesOfEight);
            Assert.IsTrue(bag.Equip(equipped));
            Assert.IsFalse(bag.ConsumeEquipped(), "部分消耗的可复用道具仍留原槽");
            int originalCoins = 2 * WeaponCatalog.Get(WeaponId.PiecesOfEight).MaxReuses - 1;
            Assert.AreEqual(originalCoins, bag.CountUses(WeaponId.PiecesOfEight));
            var before = Snapshot(bag);

            BattleOpeningKit.ApplyTo(bag, 0, 1);
            BattleOpeningKit.ApplyTo(bag, 0, 1);

            CollectionAssert.AreEqual(before, Snapshot(bag).Take(before.Length).ToArray(),
                "原有槽顺序、每槽剩余次数和无限标记均不能改");
            Assert.AreEqual(equipped, bag.EquippedIndex);
            Assert.AreEqual(WeaponId.PiecesOfEight, bag.EquippedWeapon);
            Assert.AreEqual(int.MaxValue, bag.CountUses(WeaponId.Cannonball));
            Assert.AreEqual(int.MaxValue, bag.CountUses(WeaponId.Banana));
            Assert.AreEqual(3, bag.CountUses(WeaponId.WoodenCrate));
            Assert.AreEqual(originalCoins, bag.CountUses(WeaponId.PiecesOfEight));
            var existing = before.Select(s => s.Item).Distinct();
            CollectionAssert.AreEquivalent(TacticalSet.Except(existing), bag.ToWeaponIdList().Skip(before.Length));
        }

        [TestCase(1, 0)]
        [TestCase(2, 1)]
        [TestCase(3, 0)]
        [TestCase(4, 3)]
        public void ApplyingTheSameSeatAgainDoesNotAddSlotsOrUses(int count, int slot)
        {
            var bag = new WeaponInventory();
            Assert.IsTrue(bag.EnsureFallbackWeapon());
            BattleOpeningKit.ApplyTo(bag, slot, count);
            var before = Snapshot(bag);
            for (int i = 0; i < 3; i++)
                BattleOpeningKit.ApplyTo(bag, slot, count);
            CollectionAssert.AreEqual(before, Snapshot(bag));
            Assert.AreEqual(1, bag.CountUses(CrewCatalog.FallbackWeapon), "只保留已有的有限保底品");
        }

        [Test]
        public void OpeningKitDoesNotHandOutFallbackOrHelperIds()
        {
            var bag = new WeaponInventory();
            BattleOpeningKit.ApplyTo(bag, 0, 1);
            var excluded = new[]
            {
                CrewCatalog.FallbackWeapon, WeaponId.PiecesOfEight, WeaponId.Cannon, WeaponId.SweepingFlame,
            };
            Assert.IsTrue(WeaponAvailability.IsPlayable(CrewCatalog.FallbackWeapon));
            Assert.IsTrue(WeaponAvailability.IsPlayable(WeaponId.PiecesOfEight));
            Assert.IsFalse(WeaponAvailability.IsPlayable(WeaponId.Cannon));
            Assert.IsFalse(WeaponAvailability.IsPlayable(WeaponId.SweepingFlame));
            foreach (WeaponId id in excluded)
                Assert.IsFalse(bag.Contains(id), $"{id} 不属于开局角色职责");
        }

        [TestCase(-1, 4)]
        [TestCase(4, 4)]
        [TestCase(0, 0)]
        [TestCase(0, -1)]
        public void InvalidSeatLeavesBothEmptyAndExistingInventoryUntouched(int slot, int count)
        {
            var empty = new WeaponInventory();
            var existing = new WeaponInventory(new[] { new WeaponStack(WeaponId.Cannonball, 10) });
            var before = Snapshot(existing);
            Assert.DoesNotThrow(() => BattleOpeningKit.ApplyTo(empty, slot, count));
            Assert.DoesNotThrow(() => BattleOpeningKit.ApplyTo(existing, slot, count));
            Assert.IsFalse(empty.HasAny);
            CollectionAssert.AreEqual(before, Snapshot(existing));
        }

        [Test]
        public void MissingInventoryAndEmptyTeamAreSafeToApply()
        {
            var emptyTeam = new BattleTeam(1, false);
            Assert.DoesNotThrow(() => BattleOpeningKit.Apply(null));
            Assert.DoesNotThrow(() => BattleOpeningKit.Apply(emptyTeam));
            Assert.DoesNotThrow(() => BattleOpeningKit.ApplyTo(null, 0, 4));
            Assert.IsEmpty(emptyTeam.Characters);
        }

        [Test]
        public void APreexistingUnregisteredIdDoesNotChangeTheValidGrants()
        {
            var legacy = (WeaponId)98765;
            Assert.IsFalse(WeaponCatalog.TryGet(legacy, out _));
            Assert.IsFalse(WeaponAvailability.IsPlayable(legacy));
            var bag = new WeaponInventory(new[] { new WeaponStack(legacy, 1) });
            var original = Snapshot(bag)[0];
            Assert.DoesNotThrow(() => BattleOpeningKit.ApplyTo(bag, 2, 4));
            Assert.AreEqual(original, Snapshot(bag)[0], "角色配装不应重写一个未登记的旧槽");
            Assert.AreEqual(1, bag.CountUses(legacy), "未知 ID 不应额外被发放");
            CollectionAssert.AreEquivalent(CoverAndEdges, bag.ToWeaponIdList().Skip(1));
        }

        [Test]
        public void FormationPreviewUsesTheSameRoleAsTheActualSeatAfterSwapAndLoss()
        {
            var run = new Roguelike.RoguelikeRunState(0, 0, 4);
            var moved = run.Pieces[0];
            Assert.IsTrue(run.TrySwapPieces(0, 1));
            Assert.AreSame(moved, run.Pieces[1]);
            Assert.That(BattleOpeningKit.ForSeat(1, run.PieceCount), Is.EquivalentTo(ShoreControl));

            // 减员发生在左边：棋号不变，但余下首席承接原第四席，符合实战发放。
            run.ResolveVictory(new[] { run.Pieces[0].Id });
            Assert.AreSame(moved, run.Pieces[0]);
            var preview = BattleOpeningKit.ForSeat(0, run.PieceCount).ToArray();
            var actual = new WeaponInventory();
            BattleOpeningKit.ApplyTo(actual, 0, run.PieceCount);
            Assert.That(preview, Is.EqualTo(actual.ToWeaponIdList()));
            Assert.That(preview, Is.EquivalentTo(AirAndWind.Concat(RelayAndDisplacement)));
            Assert.That(BattleOpeningKit.ForSeat(3, run.PieceCount), Is.Empty);
        }

        static (WeaponId Item, int Uses, bool Infinite)[] Snapshot(WeaponInventory bag) =>
            bag.ToWeaponIdList().Select((id, slot) => (id, bag.UsesRemainingAt(slot), bag.IsInfiniteAt(slot))).ToArray();
    }
}
