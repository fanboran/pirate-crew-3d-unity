using System;
using System.Collections;
using System.Linq;
using CheckersBrawl.Battle;
using CheckersBrawl.Battle.Levels;
using CheckersBrawl.Core;
using CheckersBrawl.Data;
using CheckersBrawl.Roguelike;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace CheckersBrawl.Tests
{
    public sealed class BattlePlacementPlayModeTests
    {
        [UnityTest]
        public IEnumerator WoodGroupConsumesOnceAndPersistsAsCoverAndJumpSupport()
        {
            yield return OpenFreeBattle();
            var battle = Object.FindObjectOfType<BattleController>();
            var input = Object.FindObjectOfType<BattleInteractionController>();
            var owner = battle.CurrentTeam.Characters.First(c => c.Alive && c.IsGrounded);
            WeaponId item = WeaponId.WoodenCrate;
            AwardOneRealKit(owner, item);
            Assert.IsTrue(input.SelectUnit(owner));
            int uses = owner.Inventory.CountUses(item);
            Assert.IsTrue(BattleApi.SelectWeapon((int)item));
            Assert.AreEqual(3, input.PlacementRemaining);
            BattleApi.CancelOperation();
            Assert.AreEqual(uses, owner.Inventory.CountUses(item));
            Assert.AreEqual(0, battle.PersistentObjects.Count);
            Assert.IsTrue(BattleApi.SelectWeapon((int)item));

            Vector3 ownerFeet = owner.PhysicsCenter - Vector3.up * owner.WorldHalfExtents.y;
            Assert.IsFalse(input.TryPlaceAt(ownerFeet), "棋子脚边不可重叠。");
            Assert.AreEqual(uses, owner.Inventory.CountUses(item));
            Assert.IsTrue(PlaceNear(battle, input, ownerFeet, 1.7f, 7f, out var first));
            Assert.AreEqual(uses - 1, owner.Inventory.CountUses(item));
            Assert.AreEqual(2, input.PlacementRemaining);
            Assert.IsTrue(PlaceNear(battle, input, ownerFeet, 1.7f, 7f, out _));
            Assert.AreEqual(uses - 1, owner.Inventory.CountUses(item));
            Assert.AreEqual(1, input.PlacementRemaining);

            Assert.IsTrue(input.FinishPlacementGroup());
            Assert.IsFalse(input.IsPlacementActive);
            int team = battle.CurrentTeam.TeamIndex;
            Object.FindObjectOfType<TurnManager>().RequestEndTurn();
            yield return new WaitForFixedUpdate();
            Assert.AreNotEqual(team, battle.CurrentTeam.TeamIndex);
            Assert.AreEqual(2, battle.PersistentObjects.All.Count(e => e.Weapon == item));
            Assert.IsTrue(battle.PhysicsWorld.Obstacles.Any(o => o.Id == -1 - first.Id && !o.IsCrew));

            Vector3 half = owner.WorldHalfExtents;
            Vector3 standCenter = first.Position + Vector3.up * (first.HalfExtents.y + half.y + .003f);
            Assert.IsTrue(CrewPhysicsRules.HasGroundSupport(battle.PhysicsWorld, standCenter, half, owner.CrewId),
                "木箱顶应在真实棋子支撑查询中出现。");
            Vector3 near = first.Position - Vector3.right * (first.HalfExtents.x + 1f);
            Assert.IsTrue(battle.PhysicsWorld.SweepStep(near, first.Position, Vector3.one * .08f,
                owner.CrewId, out var contact));
            Assert.AreEqual(-1 - first.Id, contact.ObstacleId, "常驻箱体应该挡住从侧面进入的轨迹。");
        }

        [UnityTest]
        public IEnumerator PrismGroupUsesTwoPlacementsAndRelaysExactlyOnce()
        {
            yield return OpenFreeBattle();
            var battle = Object.FindObjectOfType<BattleController>();
            var input = Object.FindObjectOfType<BattleInteractionController>();
            var owner = battle.CurrentTeam.Characters.First(c => c.Alive && c.IsGrounded);
            WeaponId item = WeaponId.GunpowderBarrel;
            AwardOneRealKit(owner, item);
            Assert.IsTrue(input.SelectUnit(owner));
            int uses = owner.Inventory.CountUses(item);
            Assert.IsTrue(BattleApi.SelectWeapon((int)item));
            Vector3 feet = owner.PhysicsCenter - Vector3.up * owner.WorldHalfExtents.y;
            Assert.IsTrue(PlaceNear(battle, input, feet, 2f, 6.5f, out var first));
            Vector3 firstFoot = first.Position - Vector3.up * first.HalfExtents.y;
            Assert.IsTrue(PlaceNear(battle, input, firstFoot, 2.15f, 2.45f, out var second));
            Assert.AreEqual(uses - 1, owner.Inventory.CountUses(item));
            Assert.IsFalse(input.IsPlacementActive, "该组完整落位应自动完成。");
            // 这个小范围起点只接触首块，第二块必须靠正式连锁才会触发。
            float firstRadius = LevelGeometry.PixelsToUnits(Combat.ExplosionResolver.Radius(0));
            var authored = new System.Collections.Generic.List<PersistentObjectEntry>();
            battle.PersistentObjects.CollectBlastAffected(first.Position, firstRadius, authored);
            Assert.That(authored.Select(x => x.Id).ToArray(), Is.EquivalentTo(new[] { first.Id }));
            battle.ResolveExplosion(first.Position, 0, 1f, owner);
            Assert.AreEqual(2, battle.PlacedEnergyPulses);
            Assert.IsFalse(battle.PersistentObjects.TryGet(first.Id, out _));
            Assert.IsFalse(battle.PersistentObjects.TryGet(second.Id, out _));
            Assert.IsFalse(battle.PhysicsWorld.Obstacles.Any(p => p.Id == -1 - second.Id));
        }

        static IEnumerator OpenFreeBattle()
        {
            HeadlessFrustumNoise.Suppress();
            Assert.IsFalse(RoguelikeRunApi.HasPlayerRun || RoguelikeRunApi.BattleRequested);
            Assert.IsTrue(PendingLevel.SetPending(1));
            yield return SceneManager.LoadSceneAsync(SceneNames.Battle);
            var battle = Object.FindObjectOfType<BattleController>();
            Assert.NotNull(battle);
            battle.GetTeam(0).AiControlled = battle.GetTeam(1).AiControlled = false;
            for (int i = 0; i < 12; i++) yield return new WaitForFixedUpdate();
        }

        static void AwardOneRealKit(CrewBase owner, WeaponId item)
        {
            var receipt = new SupplyReceipt();
            Assert.IsTrue(receipt.TryStart(owner.Inventory, new[] { item }, 0),
                "正式库存接入口需识别放置物，不允许测试或 HUD 自造弹药。");
            Assert.IsTrue(receipt.Tick(.01f, out var awarded));
            CollectionAssert.AreEqual(new[] { item }, awarded);
        }

        internal static bool PlaceNear(BattleController battle, BattleInteractionController input, Vector3 origin,
            float min, float max, out PersistentObjectEntry entry)
        {
            for (float r = min; r <= max + .01f; r += .25f)
                for (int phase = 0; phase < 24; phase++)
                {
                    var candidate = origin + Quaternion.Euler(0, phase * 15f, 0) * Vector3.forward * r;
                    var terrain = battle.PhysicsWorld.TerrainCollision;
                    if (!terrain.Raycast(candidate + Vector3.up * 3f, Vector3.down, 6f, out BallisticHit hit)
                        || hit.Kind != BallisticHitKind.Floor || !input.TryPlaceAt(hit.Point))
                        continue;
                    entry = battle.PersistentObjects.All.Last();
                    return true;
                }
            entry = default;
            return false;
        }

        [TearDown] public void ClearPending()
        {
            PendingLevel.ClearPending();
            BattleApi.ForceResume();
        }
    }
}
