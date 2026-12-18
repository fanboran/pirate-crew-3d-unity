using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using CheckersBrawl.Battle;
using CheckersBrawl.Battle.Levels;
using CheckersBrawl.Combat;
using CheckersBrawl.Core;
using CheckersBrawl.Data;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace CheckersBrawl.Tests
{
    public sealed class DyeBottleContactPlayModeTests
    {
        readonly List<DyeBottleImpactPayload> _impacts = new();
        readonly List<CrewDamagedPayload> _damage = new();
        BattleController _battle;
        BattleInteractionController _input;
        AimMode _priorAim;
        bool _listening;
        int _falseBlasts;
        readonly Vector3[] _aimSamples = new Vector3[StandardThrowRules.PreviewMaxSteps];
        static readonly WeaponId Dye = WeaponId.RumBottle;

        [TearDown]
        public void CleanUp()
        {
            if (!_listening) return;
            EventBus.Unsubscribe(BattleEvents.DyeBottleImpact, OnImpact);
            EventBus.Unsubscribe(BattleEvents.CrewDamaged, OnDamage);
            EventBus.Unsubscribe(BattleEvents.ProjectileDetonated, OnBlast);
            if (_input != null) _input.ReviewPointAimWorldTarget = null;
            PendingLevel.ClearPending();
            AimSettings.SetCached(_priorAim);
            _listening = false;
        }

        [UnityTest]
        public IEnumerator L08_DirectDyeHitUsesActualCrewAndNeverDoubleChargesWithinATurn()
        {
            yield return Open();
            var world = _battle.PhysicsWorld;
            CrewBase owner = null, target = null;
            Vector3 aim = default;
            foreach (var red in _battle.CurrentTeam.Characters.Where(c => c.Alive && c.IsGrounded))
            {
                foreach (var blue in _battle.GetTeam(1).Characters.Where(c => c.Alive && c.IsGrounded))
                {
                    var body = blue.PhysicsCenter;
                    foreach (float y in new[] { .12f, -.08f, .22f, .34f, -.18f })
                    {
                        var wanted = body + Vector3.up * y;
                        if (!PredictHit(world, red, wanted, out var contact, out _) ||
                            contact.Kind != BallisticHitKind.Obstacle || contact.ObstacleId != blue.CrewId) continue;
                        owner = red;
                        target = blue;
                        aim = wanted;
                        break;
                    }
                    if (owner != null) break;
                }
                if (owner != null) break;
            }
            Assert.IsNotNull(owner, "在原生地形和开局棋位未找到可确证的直击航线。");
            int before = target.Health;
            yield return Launch(owner, aim, BallisticHitKind.Obstacle, target.CrewId);
            yield return Until(() => _impacts.Count != 0, "染色瓶没有报告真正接触。");
            var impact = _impacts.Single();
            Assert.AreEqual(BallisticHitKind.Obstacle, impact.ContactKind);
            Assert.AreEqual(target.CrewId, impact.CrewId, "必须是真棋子被扫掠命中，不是近处的地面或木箱。");
            Assert.AreEqual(BoardFieldRules.DyeContactDamage, impact.Damage);
            Assert.AreEqual(before - BoardFieldRules.DyeContactDamage, target.Health, "接触当回合立即扣血。");
            Assert.IsTrue(impact.PaintLaid, "有同层支承时从棋子脚下铺色，不从接触位置悬空画。");
            var patch = Object.FindObjectOfType<BoardDyeTrail>();
            Assert.IsNotNull(patch);
            Assert.That(Vector3.Distance(impact.PaintPoint.Value, Feet(target)), Is.LessThan(.25f));
            Assert.AreEqual(1, HitsOn(target));

            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();
            Assert.AreEqual(0, _battle.CurrentTeam.TeamIndex, "去重断言须在原投掷回合。");
            Assert.AreEqual(1, HitsOn(target), "不能把直接接触和同瓶首轮沾染结算两次。");
            yield return Until(() => _battle.CurrentTeam.TeamIndex == 1, "仍留色线但应正常交回合。");
            Assert.IsTrue(patch != null && patch.VisiblePointCount > 0, "留痕应跨过真实回合边界。");
            yield return Until(() => HitsOn(target) == 2, "下一回合仍站在色线上应再次沾染一次。");
            for (int i = 0; i < 5; i++) yield return new WaitForFixedUpdate();
            Assert.AreEqual(2, HitsOn(target), "第二队的同一回合也必须去重。");
            Assert.AreEqual(before - 2 * BoardFieldRules.DyeContactDamage, target.Health);
            Assert.AreEqual(1, _impacts.Count, "每瓶只报告一次实际结果；持续色线不伪装新瓶撞击。");
            Assert.AreEqual(0, _falseBlasts);
        }

        [UnityTest]
        public IEnumerator L08_EmptyDryFloorSpawnsTwoRealArmsWithoutInventingAHit()
        {
            yield return Open();
            var world = _battle.PhysicsWorld;
            var arm = new List<Vector3>();
            CrewBase owner = null;
            Vector3 aim = default, expectedFloor = default;
            foreach (var red in _battle.CurrentTeam.Characters.Where(c => c.Alive && c.IsGrounded))
            {
                for (float distance = 3.5f; distance <= 21f && owner == null; distance += .75f)
                    for (int sector = 0; sector < 24; sector++)
                    {
                        Vector3 at = red.PhysicsCenter + Quaternion.Euler(0f, 15f * sector, 0f) * Vector3.forward * distance;
                        float y = world.SampleSurfaceY(at.x, at.z, out bool wet, out bool empty);
                        var wanted = new Vector3(at.x, y, at.z);
                        if (wet || empty || !PredictHit(world, red, wanted, out var contact, out var axis) ||
                            contact.Kind != BallisticHitKind.Floor ||
                            !BoardFieldRules.TryFloorNear(world, contact.SurfacePoint, .24f, out var floor)) continue;
                        if (!IsEmptyArm(floor, axis, arm) || !IsEmptyArm(floor, -axis, arm)) continue;
                        owner = red;
                        aim = wanted;
                        expectedFloor = floor;
                        break;
                    }
                if (owner != null) break;
            }
            Assert.IsNotNull(owner, "未找到两翼均可铺开的无棋干地。");
            yield return Launch(owner, aim, BallisticHitKind.Floor, floor: expectedFloor);
            yield return Until(() => _impacts.Count != 0, "实际投掷没有报告触面。");
            var result = _impacts.Single();
            Assert.AreEqual(BallisticHitKind.Floor, result.ContactKind);
            Assert.AreEqual(-1, result.CrewId);
            Assert.AreEqual(0, result.Damage);
            Assert.IsTrue(result.PaintLaid);
            Assert.That(Vector3.Distance(result.PaintPoint.Value, expectedFloor), Is.LessThan(.30f),
                "落色位置不能与正式预览跑到不同台面。");
            yield return Until(() => Object.FindObjectOfType<BoardDyeTrail>() is BoardDyeTrail trail
                && trail.VisiblePointCount >= 16, "已报道铺色，但实际未长出两臂。");
            var painted = Object.FindObjectOfType<BoardDyeTrail>();
            foreach (string name in new[] { "DyeLeft", "DyeRight" })
            {
                var mesh = painted.transform.Find(name).GetComponent<MeshFilter>();
                Assert.That(mesh.sharedMesh.vertexCount, Is.GreaterThan(10));
                foreach (var v in mesh.sharedMesh.vertices)
                    Assert.IsTrue(BoardFieldRules.TryFloorNear(world, mesh.transform.TransformPoint(v), .10f, out _));
            }
            yield return Until(() => _battle.CurrentTeam.TeamIndex == 1, "空地双臂不能锁住回合。");
            Assert.IsNotNull(painted);
            Assert.IsEmpty(_damage, "空地留色不是命中棋子。");
            Assert.AreEqual(0, _falseBlasts);
        }

        void OnImpact(DyeBottleImpactPayload p) => _impacts.Add(p);
        void OnDamage(CrewDamagedPayload p) => _damage.Add(p);
        void OnBlast(ProjectileDetonatedPayload p) { if (p.Weapon == WeaponId.RumBottle) _falseBlasts++; }
        int HitsOn(CrewBase target) => _damage.Count(p => p.CrewId == target.CrewId);
        static Vector3 Feet(CrewBase c) => c.PhysicsCenter - Vector3.up * c.WorldHalfExtents.y;

        bool IsEmptyArm(Vector3 floor, Vector3 direction, List<Vector3> arm)
        {
            BoardFieldRules.TraceDyeArm(_battle.PhysicsWorld, floor, direction, arm);
            return arm.Count >= 9 && !_battle.AllCrews.Any(c => c.Alive && BoardFieldRules.FeetOnDye(Feet(c), arm, arm.Count));
        }

        IEnumerator Open()
        {
            if (Environment.GetEnvironmentVariable("PC3D_DYE_CONTACT") != "1") Assert.Ignore("设置 PC3D_DYE_CONTACT=1");
            _priorAim = AimSettings.Mode;
            _impacts.Clear(); _damage.Clear(); _falseBlasts = 0;
            EventBus.Subscribe(BattleEvents.DyeBottleImpact, OnImpact);
            EventBus.Subscribe(BattleEvents.CrewDamaged, OnDamage);
            EventBus.Subscribe(BattleEvents.ProjectileDetonated, OnBlast);
            _listening = true;
            HeadlessFrustumNoise.Suppress();
            AimSettings.SetCached(AimMode.Point);
            Assert.IsTrue(PendingLevel.SetPending(8));
            yield return SceneManager.LoadSceneAsync(SceneNames.Battle);
            _battle = Object.FindObjectOfType<BattleController>();
            _input = Object.FindObjectOfType<BattleInteractionController>();
            Assert.IsNotNull(_battle);
            Assert.IsNotNull(_input);
            Assert.AreEqual(8, _battle.LevelNumber);
            _battle.GetTeam(0).AiControlled = _battle.GetTeam(1).AiControlled = false;
            yield return Until(() => _battle.CurrentTeam != null && _battle.AllCrews.All(c => !c.Alive || c.IsGrounded),
                "真实棋局未落稳。");
        }

        IEnumerator Launch(CrewBase owner, Vector3 aim, BallisticHitKind expected,
            int obstacleId = int.MinValue, Vector3? floor = null)
        {
            if (!owner.Inventory.Contains(WeaponId.RumBottle))
            {
                var receipt = new SupplyReceipt();
                Assert.IsTrue(receipt.TryStart(owner.Inventory, new[] { WeaponId.RumBottle }, 0));
                Assert.IsTrue(receipt.Tick(.01f, out var awarded));
                CollectionAssert.AreEqual(new[] { WeaponId.RumBottle }, awarded);
            }
            int before = owner.Inventory.CountUses(WeaponId.RumBottle);
            Assert.IsTrue(_input.SelectUnit(owner));
            Assert.IsTrue(BattleApi.SelectWeapon((int)WeaponId.RumBottle));
            _input.ReviewPointAimWorldTarget = aim;
            yield return Until(() => (_input.AimTarget - aim).sqrMagnitude < .0025f &&
                _input.AimImpactHit.Kind != BallisticHitKind.None, "真实点选未进入有碰撞预测的瞄准。");
            var impact = _input.AimImpactHit;
            Assert.That(impact.Kind, Is.EqualTo(expected), $"正式预览和候选首触不同，目标 {aim:F2}，预览 {impact.SurfacePoint:F2}");
            if (obstacleId != int.MinValue) Assert.AreEqual(obstacleId, impact.ObstacleId);
            if (floor is Vector3 dry)
                Assert.That(Vector3.Distance(impact.SurfacePoint, dry), Is.LessThan(.30f));
            var trajectory = Object.FindObjectOfType<TrajectoryPreview>();
            Assert.NotNull(trajectory);
            Assert.Greater(trajectory.DyePreviewSamples, 2, "实图首触有干地时，确认前应已画出横向染色路径");
            BattleApi.ConfirmOperation();
            Assert.Zero(trajectory.DyePreviewSamples, "确认后不能把预测和实物双画");
            Assert.AreEqual(before - 1, owner.Inventory.CountUses(WeaponId.RumBottle));
            Assert.IsTrue(_battle.AllProjectiles.Any(p => p != null && p.WeaponId == WeaponId.RumBottle));
            _input.ReviewPointAimWorldTarget = null;
        }

        bool PredictHit(BattlePhysicsWorld world, CrewBase owner, Vector3 aim, out BallisticHit hit, out Vector3 axis)
        {
            Vector3 hand = StandardThrowRules.ThrowOrigin(owner.transform.position);
            var profile = ProjectileProfile.FromStats(WeaponCatalog.Get(Dye));
            var half = new Vector3(profile.HalfWidth, profile.HalfHeight, profile.HalfDepth);
            float gravity = StandardThrowRules.LaunchGravityY * profile.GravityScale;
            // Same solver, virtual pointer surface, shape and fixed-step prediction as the actual HUD.
            var launch = PointAimRules.SelectThrow(world, hand, new PointAimSurface(aim, Vector3.up), half,
                owner.CrewId, profile.TwangMax, gravity, _aimSamples, out _, out bool clamped);
            axis = Vector3.Cross(Vector3.up, launch).normalized;
            hit = default;
            if (clamped || axis.sqrMagnitude < .01f) return false;
            ProjectileContactRules.Resolve(Dye, out float friction, out float bounce);
            return ThrowTrajectory.Simulate(world, hand, launch, half, gravity, true, friction, bounce,
                0, owner.CrewId, _aimSamples, out _, out hit, out _);
        }

        static IEnumerator Until(Func<bool> condition, string reason)
        {
            float deadline = Time.realtimeSinceStartup + 10f;
            while (!condition())
            {
                if (Time.realtimeSinceStartup >= deadline) Assert.Fail(reason);
                yield return null;
            }
        }
    }
}
