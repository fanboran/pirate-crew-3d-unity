using CheckersBrawl.Battle.Terrain;
using CheckersBrawl.Data;
using NUnit.Framework;
using UnityEngine;

namespace CheckersBrawl.Battle.Tests
{
    public sealed class PlacementRulesTests
    {
        static BattlePhysicsWorld World(out StaticBoxTerrain terrain)
        {
            terrain = new StaticBoxTerrain();
            var world = new BattlePhysicsWorld();
            world.Configure(terrain, 0f, 36f, 36f);
            return world;
        }

        [Test]
        public void GroupSizes_ReadCatalog_AndExcludeProjectileItems()
        {
            Assert.AreEqual(3, PlaceModuleRules.GroupSize(WeaponId.WoodenCrate));
            Assert.AreEqual(2, PlaceModuleRules.GroupSize(WeaponId.GunpowderBarrel));
            Assert.AreEqual(0, PlaceModuleRules.GroupSize(WeaponId.Cannonball));
        }

        [Test]
        public void WoodSeatsOnActualFloor_ButNotOnLedgeOrOverOpenWater()
        {
            var world = World(out var terrain);
            terrain.AddPlatform(2, 2, 9, 9, 2);
            Assert.IsTrue(PlaceModuleRules.TrySite(world, WeaponId.WoodenCrate, new Vector3(7, 2, 7), out var center));
            Assert.That(center.y, Is.InRange(2.55f, 2.58f));
            Assert.IsFalse(PlaceModuleRules.TrySite(world, WeaponId.WoodenCrate, new Vector3(8.8f, 2, 7), out _));
            Assert.IsFalse(PlaceModuleRules.TrySite(world, WeaponId.WoodenCrate, new Vector3(10, 2, 7), out _));
        }

        [Test]
        public void InputsOnPawnsOrPriorPlacementsCannotConsumePieces()
        {
            var world = World(out var terrain);
            terrain.AddPlatform(2, 2, 13, 13, 2);
            world.AddObstacle(new PhysicsObstacle(2, new Vector3(6.7f, 2, 6.7f), new Vector3(7.3f, 3, 7.3f), true));
            world.AddObstacle(new PhysicsObstacle(-2, new Vector3(8.5f, 2, 6.5f), new Vector3(9.5f, 3, 7.5f), false));
            Assert.IsFalse(PlaceModuleRules.TrySite(world, WeaponId.WoodenCrate, new Vector3(7, 2, 7), out _));
            Assert.IsFalse(PlaceModuleRules.TrySite(world, WeaponId.WoodenCrate, new Vector3(9, 2, 7), out _));
            Assert.IsTrue(PlaceModuleRules.TrySite(world, WeaponId.WoodenCrate, new Vector3(7.7f, 2, 9), out _));
        }

        [Test]
        public void BothPlacementKitsCanUseDistantDryGroundButCannotSnapAcrossVerticalGaps()
        {
            var world = World(out var terrain);
            terrain.AddPlatform(2, 2, 22, 22, 2);
            terrain.AddPlatform(8, 8, 12, 12, 8, .4f);
            foreach (var item in new[] { WeaponId.GunpowderBarrel, WeaponId.WoodenCrate })
            {
                Assert.IsTrue(PlaceModuleRules.TrySite(world, item, new Vector3(9, 8, 9), out var upper));
                Assert.Greater(upper.y, 8f);
                Assert.IsFalse(PlaceModuleRules.TrySite(world, item, new Vector3(9, 5, 9), out _));
                Assert.IsTrue(PlaceModuleRules.TrySite(world, item, new Vector3(15, 2, 5), out _));
                Assert.IsFalse(PlaceModuleRules.TrySite(world, item, new Vector3(36, 2, 5), out _));
                Assert.IsFalse(PlaceModuleRules.TrySite(world, item, new Vector3(float.NaN, 2, 5), out _));
            }
        }
    }
}
