using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using CheckersBrawl.Battle;
using CheckersBrawl.Battle.Levels;
using CheckersBrawl.Battle.Terrain;
using CheckersBrawl.Combat;
using CheckersBrawl.Core;
using CheckersBrawl.Data;
using CheckersBrawl.Roguelike;
using CheckersBrawl.Rendering.Pixelart;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace CheckersBrawl.Tests
{
    public sealed class InkBananaPlaybackTests
    {
        const string OptIn = "PC3D_L8_BANANA_REPLAY";
        const string FlywheelOptIn = "PC3D_L9_BANANA_REPLAY";
        static readonly Vector3 RecordedAim = new Vector3(42.33f, 5f, 30.60f);
        static readonly Vector3 RecordedRed0 = new Vector3(52.37f, 5.25f, 20.56f);
        static readonly Vector3 RecordedBlue1 = new Vector3(41.41f, 5.25f, 31.52f);
        static readonly BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        static readonly FieldInfo Position = typeof(WeaponProjectile).GetField("_position", Private);
        static readonly FieldInfo Velocity = typeof(WeaponProjectile).GetField("_velocity", Private);
        static string _saveRoot;

        [GameBootstrap(GameBootstrapPhase.Initialize, order: -90)]
        static void IsolateSave()
        {
            if (!Application.isBatchMode || (Environment.GetEnvironmentVariable(OptIn) != "1" &&
                Environment.GetEnvironmentVariable(FlywheelOptIn) != "1")) return;
            _saveRoot = Path.Combine(Path.GetTempPath(), "pc3d-ink-banana-save-" + Guid.NewGuid().ToString("N"));
            SaveManager.Instance.SaveRootPath = _saveRoot;
        }

        [UnityTest]
        public IEnumerator L08_InkBananaAtRecordedPointResolvesWithoutSecondClick() => Replay(false);

        [UnityTest]
        public IEnumerator L09_FlywheelBananaAtCrewFlankResolvesWithoutSecondClick() => Replay(true);

        static IEnumerator Replay(bool flywheel)
        {
            int level = flywheel ? 9 : 8;
            string opt = flywheel ? FlywheelOptIn : OptIn;
            if (Environment.GetEnvironmentVariable(opt) != "1")
                Assert.Ignore("只在隔离批处理启用 " + opt + "=1。");
            Assert.IsTrue(Application.isBatchMode, "不在用户交互进程复现。");
            HeadlessFrustumNoise.Suppress();
            AimMode? previousAim = null;
            int previousReview = ArtReview.ArtReviewCaptureOverride.LevelNumber;
            var evidence = new List<string>();
            string report = Path.Combine(Path.GetTempPath(), $"pc3d-l{level}-banana-" + Guid.NewGuid().ToString("N") + ".tsv");
            BattleInteractionController input = null;
            ProjectileDetonatedPayload? explosion = null;
            void OnDetonation(ProjectileDetonatedPayload p)
            {
                if (p.Weapon == WeaponId.Banana) explosion = p;
            }
            EventBus.Subscribe(BattleEvents.ProjectileDetonated, OnDetonation);
            try
            {
                yield return SceneFlowTests.LoadBootstrapperFresh();
                yield return SceneFlowTests.WaitForService<SaveManager>();
                yield return SceneFlowTests.WaitForScene(SceneNames.MainMenu);
                yield return SceneFlowTests.WaitForTransitionEnd();
                Assert.IsNotNull(_saveRoot);
                Assert.AreEqual(_saveRoot, SaveManager.Instance.SaveRootPath,
                    "启动阶段必须使用独立空目录，不碰默认存档。");
                Assert.IsFalse(RoguelikeRunApi.HasPlayerRun || RoguelikeRunApi.BattleRequested);
                previousAim = AimSettings.Mode;
                AimSettings.SetCached(AimMode.Point);
                ArtReview.ArtReviewCaptureOverride.LevelNumber = 0;
                Assert.IsTrue(PendingLevel.SetPending(level));
                void SetHotseat(Scene scene, LoadSceneMode mode)
                {
                    if (scene.name != SceneNames.Battle) return;
                    var b = Object.FindObjectOfType<BattleController>();
                    if (b == null || b.LevelNumber != level) return;
                    b.GetTeam(0).AiControlled = false;
                    b.GetTeam(1).AiControlled = false;
                }
                SceneManager.sceneLoaded += SetHotseat;
                try { yield return SceneManager.LoadSceneAsync(SceneNames.Battle, LoadSceneMode.Single); }
                finally { SceneManager.sceneLoaded -= SetHotseat; }
                yield return SceneFlowTests.WaitForTransitionEnd();

                var battle = Object.FindObjectOfType<BattleController>();
                input = Object.FindObjectOfType<BattleInteractionController>();
                Assert.IsNotNull(battle);
                Assert.IsNotNull(input);
                Assert.AreEqual(level, battle.LevelNumber);
                Assert.That(battle.PhysicsWorld.TerrainCollision, Is.InstanceOf<SceneTerrainCollision>());
                for (int i = 0; i < 60 && battle.IsAnythingActive(); ++i) yield return new WaitForFixedUpdate();
                Assert.IsFalse(battle.IsAnythingActive(), "开局未收敛，不能把出生问题当本次香蕉卡死。");
                var actor = battle.AllCrews.Single(c => c.CrewId == 0 && c.TeamIndex == 0);
                int blue = flywheel ? 7 : 1;
                var enemy = battle.AllCrews.Single(c => c.CrewId == blue && c.TeamIndex == 1);
                evidence.Add($"opening\tred0={V(actor.transform.position)}\tblue{blue}={V(enemy.transform.position)}");
                Assert.That(Vector3.Distance(actor.transform.position, flywheel ? new Vector3(28.3f, 6f, 22.9f) : RecordedRed0), Is.LessThan(.20f), "开局红0与实测不同");
                Assert.That(Vector3.Distance(enemy.transform.position, flywheel ? new Vector3(50.4f, 2.25f, 44.5f) : RecordedBlue1), Is.LessThan(.20f), "开局蓝棋与实测不同");
                Assert.IsTrue(actor.IsGrounded && enemy.IsGrounded);
                var world = battle.PhysicsWorld;
                var stats = WeaponCatalog.Get(WeaponId.Banana);
                var profile = ProjectileProfile.FromStats(stats);
                var half = new Vector3(profile.HalfWidth, profile.HalfHeight, profile.HalfDepth);
                ProjectileContactRules.Resolve(WeaponId.Banana, out float friction, out float bounce);
                Assert.IsTrue(input.SelectUnit(actor));
                Assert.IsTrue(BattleApi.SelectWeapon((int)WeaponId.Banana));

                Vector3 aim;
                if (flywheel)
                {
                    // R124 局面中红 0 和蓝 7 都在初始站位。角点的两面会产生不同轨迹；
                    // 从 +X 一侧向面内收 1mm，下面还须命中实测的 -Z 侧，而不是相邻面。
                    aim = new Vector3(50.7f, 2.244946f, 44.799f);
                    var rig = Object.FindObjectOfType<BattleCameraDriver>();
                    bool foundFace = false;
                    foreach (float yaw in new[] { 45f, 135f, 225f, 315f, 0f, 90f, 180f, 270f })
                    {
                        rig.ApplyCaptureYaw(yaw, aim, CameraFraming.BaseDistance);
                        var camera = Camera.main;
                        if (camera.transform.forward.x > -.4f) continue;
                        Ray ray = camera.ScreenPointToRay(camera.WorldToScreenPoint(aim));
                        if (!world.Raycast(ray.origin, ray.direction, 500f, out var at, out var normal,
                                out bool water, actor.CrewId) || water || normal.x < .99f ||
                            Vector3.Distance(at, aim) > .012f) continue;
                        evidence.Add($"flank_view yaw={yaw} point={V(at)} n={V(normal)}");
                        foundFace = true;
                        break;
                    }
                    Assert.IsTrue(foundFace, "没有从合法视口找到蓝棋 +X 侧面，不用相邻面代替。");
                    yield return null;
                }
                else
                {
                    // R47 战报只记两位小数；Tactical 的 Ground() 从蓝1往红0退 1.30 米。
                    Vector3 direction = enemy.PhysicsCenter - actor.PhysicsCenter;
                    direction.y = 0f;
                    aim = enemy.PhysicsCenter - direction.normalized * 1.30f;
                    aim.y = world.SampleSurfaceY(aim.x, aim.z, out bool wet, out bool absent);
                    Assert.IsFalse(wet || absent);
                    Assert.That(Vector3.Distance(aim, RecordedAim), Is.LessThan(.012f), "必须还原 R47 两位小数的原始落点");
                }
                Vector3 baseAim = aim;
                if (!flywheel && Environment.GetEnvironmentVariable("PC3D_L8_BANANA_SWEEP") == "1")
                    aim = FindNearbyPersistentShot(world, actor, aim, half, profile, stats, friction, bounce, evidence);
                // 首选生产的屏幕拾取，再以世界表面输入兜底；均用实际点瞄解算、预览、确认和真弹。
                bool screen = TrySetScreenPoint(input, world, actor, aim, evidence);
                if (!screen)
                {
                    // 自由对局出生机位与长跑镜头可能不同。只把视口中心移到该点，
                    // 不改变站位、布景、物理或投掷计算；再走真正的视口射线。
                    var rig = Object.FindObjectOfType<BattleCameraDriver>();
                    var camera = Camera.main;
                    if (rig != null && camera != null)
                    {
                        float yaw = (float)typeof(BattleCameraDriver).GetField("_yaw", Private).GetValue(rig);
                        rig.ApplyCaptureYaw(yaw, aim, CameraFraming.BaseDistance);
                        yield return null;
                        screen = TrySetScreenPoint(input, world, actor, aim, evidence);
                    }
                }
                if (!screen)
                {
                    Assert.IsFalse(flywheel, "未在真实屏幕拾取到蓝棋的接触面。");
                    Assert.AreNotEqual("1", Environment.GetEnvironmentVariable("PC3D_L8_BANANA_REQUIRE_SCREEN"),
                        "严格真鼠标回归未进入实际视口，不能用世界表面兜底替代");
                    input.ReviewPointAimWorldTarget = aim;
                }
                yield return null;
                yield return null;
                Assert.IsTrue(input.IsOperationActive);

                evidence.Add($"aim\treconstructed={V(baseAim)}\trequested={V(aim)}\trealAim={V(input.AimTarget)}"
                    + $"\tscreen={screen}\tpreview={V(input.AimImpactHit.Point)}\tdt={F(Time.fixedDeltaTime)}");
                if (flywheel)
                {
                    Assert.AreEqual(BallisticHitKind.Obstacle, input.AimImpactHit.Kind);
                    Assert.AreEqual(7, input.AimImpactHit.ObstacleId);
                    Assert.That(Vector3.Distance(input.AimImpactHit.Point,
                        new Vector3(50.049790f, 3.553987f, 43.7f)), Is.LessThan(.025f), "未复现 R124 的棋侧接触。");
                }
                else
                {
                    Assert.AreEqual(BallisticHitKind.Floor, input.AimImpactHit.Kind);
                    Assert.That(Vector3.Distance(input.AimImpactHit.Point, new Vector3(42.34f, 5.50f, 30.60f)),
                        Is.LessThan(.25f), "同坐标没有产生 R47 的第一碰撞，不能声称复现原发。");
                }
                int uses = actor.Inventory.CountUses(WeaponId.Banana);
                BattleApi.ConfirmOperation();
                input.ReviewPointAimWorldTarget = null;
                input.ReviewPointAimScreenPosition = null;
                Assert.AreEqual(uses - 1, actor.Inventory.CountUses(WeaponId.Banana));
                Assert.AreEqual(InteractionState.Executing, input.State);
                var shot = battle.AllProjectiles.Single(p => p != null && p.WeaponId == WeaponId.Banana);
                BallisticHitKind predictedMiss = BallisticHitKind.None;
                evidence.Add("step\taction\tactive\tprojectile_active\tactual_position\tactual_velocity\tnext_first_hit_prediction\tnext_hit_id\tnext_hit_normal");
                for (int frame = 0; frame < 400 && shot != null && !explosion.HasValue; ++frame)
                {
                    Vector3 p = (Vector3)Position.GetValue(shot), v = (Vector3)Velocity.GetValue(shot);
                    Vector3 p1 = p, v1 = v;
                    world.SimulateStep(ref p1, ref v1, half, StandardThrowRules.LaunchGravityY * profile.GravityScale,
                        Time.fixedDeltaTime, actor.CrewId, false, friction, bounce, out var anticipated);
                    if (anticipated.Kind == BallisticHitKind.Water || anticipated.Kind == BallisticHitKind.OutOfBounds)
                        predictedMiss = anticipated.Kind;
                    evidence.Add($"{frame}\t{input.State}\t{battle.IsAnythingActive()}\t{shot.IsInFlight}\t{V(p)}\t{V(v)}"
                        + $"\t{anticipated.Kind}\t{anticipated.ObstacleId}\t{V(anticipated.Normal)}");
                    yield return new WaitForFixedUpdate();
                }

                evidence.Add($"projectile_end\tblast={(explosion.HasValue ? V(explosion.Value.Position) : "none")}\t"
                    + $"miss={predictedMiss}\tpresent={shot != null}\tstate={input.State}\t" + Activity(battle));
                if (shot != null && shot.IsInFlight && !explosion.HasValue)
                    Assert.Fail("原生香蕉出手后 400 个物理步仍在飞，未二次点击；" + report);
                Assert.IsTrue(explosion.HasValue || predictedMiss != BallisticHitKind.None,
                    "弹体应实际引爆或合法落水/出界，不能无理由删弹；" + report);
                for (int i = 0; i < 250 && input.State == InteractionState.Executing; ++i)
                    yield return new WaitForFixedUpdate();
                evidence.Add($"operation_end\tstate={input.State}\t" + Activity(battle));
                Assert.AreNotEqual(InteractionState.Executing, input.State, "真实退出弹体之后，回合仍须可继续；" + report);
            }
            finally
            {
                EventBus.Unsubscribe(BattleEvents.ProjectileDetonated, OnDetonation);
                if (input != null)
                {
                    input.ReviewPointAimWorldTarget = null;
                    input.ReviewPointAimScreenPosition = null;
                }
                ArtReview.ArtReviewCaptureOverride.LevelNumber = previousReview;
                if (previousAim.HasValue) AimSettings.SetCached(previousAim.Value);
                PendingLevel.ClearPending();
                File.WriteAllLines(report, evidence);
                Debug.Log("[InkBananaReplay] " + report);
            }
        }

        static string Activity(BattleController battle)
        {
            var crews = battle.AllCrews.Where(c => c != null && c.Alive && (!c.IsGrounded || c.IsMoving()))
                .Select(c => $"{c.CrewId}:{V(c.PhysicsCenter)}:{V(c.CurrentVelocity)}");
            return $"active={battle.IsAnythingActive()}\tsupplyBusy={battle.Supplies?.Busy == true}\t"
                + $"field={battle.IsFieldWeaponActive}\tcherry={battle.IsCherrySplitActive}\tactiveCrews={string.Join("|", crews)}"
                + $"\tactiveProjectiles={battle.AllProjectiles.Count(p => p != null && p.IsInFlight)}\ttimescale={F(Time.timeScale)}";
        }

        static bool TrySetScreenPoint(BattleInteractionController input, BattlePhysicsWorld world, CrewBase actor,
            Vector3 aim, List<string> evidence)
        {
            var camera = Camera.main;
            if (camera == null) return false;
            Vector3 view = camera.WorldToScreenPoint(aim);
            if (view.z <= camera.nearClipPlane || view.z >= camera.farClipPlane) return false;
            var cursor = PixelScaleContract.ViewToZoomed(view, camera.pixelRect.center, Mathf.Max(1f, PixelartZoom.Current));
            if (!camera.pixelRect.Contains(cursor)) return false;
            Ray ray = camera.ScreenPointToRay(view);
            bool hit = world.Raycast(ray.origin, ray.direction, 500f, out var surface, out var normal,
                out bool water, actor.CrewId);
            evidence.Add($"screen_pick\texpected={V(aim)}\tactual={V(surface)}\t"
                + $"normal={V(normal)}\tmatrixOrigin={V(ray.origin)}\thit={hit}\twater={water}");
            if (!hit || water || Vector3.Distance(surface, aim) > .012f) return false;
            input.ReviewPointAimScreenPosition = cursor;
            return true;
        }

        static Vector3 FindNearbyPersistentShot(BattlePhysicsWorld world, CrewBase actor, Vector3 baseAim,
            Vector3 half, ProjectileProfile profile, WeaponStats stats, float friction, float bounce, List<string> evidence)
        {
            var samples = new Vector3[StandardThrowRules.PreviewMaxSteps + 2];
            Vector3 origin = StandardThrowRules.ThrowOrigin(actor.transform.position);
            float gravity = StandardThrowRules.LaunchGravityY * profile.GravityScale;
            // 先覆盖战报最后一位的误差，再扩到 3 cm（不是另找无关平台）。
            foreach (float step in new[] { 0f, .004f, .012f, .03f })
                for (int x = -1; x <= 1; ++x)
                    for (int z = -1; z <= 1; ++z)
                    {
                        if (step == 0f && (x != 0 || z != 0) || step > 0f && x == 0 && z == 0) continue;
                        Vector3 aim = baseAim + new Vector3(x * step, 0f, z * step);
                        if (!world.TerrainCollision.Raycast(aim + Vector3.up * .5f, Vector3.down, 1f, out var surface)
                            || Vector3.Distance(surface.SurfacePoint, aim) > .035f)
                            continue;
                        Vector3 v = PointAimRules.SelectThrow(world, origin,
                            new PointAimSurface(surface.SurfacePoint, surface.Normal), half,
                            actor.CrewId, profile.TwangMax, gravity, samples, out _, out _);
                        if (!StandardThrowRules.TryReadWeaponParams(v, out var control)) continue;
                        v = StandardThrowRules.LaunchVelocity(control);
                        Vector3 p = origin;
                        bool resolved = false;
                        BallisticHit contact = default;
                        for (int i = 0; i < 400; ++i)
                        {
                            bool hit = world.SimulateStep(ref p, ref v, half, gravity, Time.fixedDeltaTime, actor.CrewId,
                                stopOnContact: false, friction, bounce, out contact);
                            if (contact.Kind == BallisticHitKind.Water || contact.Kind == BallisticHitKind.OutOfBounds
                                || LevelGeometry.IsBelowWater(p.y, world.WaterWorldY))
                            {
                                resolved = true;
                                break;
                            }
                            WeaponProjectile.FlashRestComponents(v, out float vx, out float vy);
                            if (v.sqrMagnitude < .04f) vx = vy = 0f;
                            if (ProjectileTriggerRules.ShouldDetonateThisFrame(stats.Trigger,
                                new TriggerContext(hit, false, false, vx, vy)))
                            {
                                resolved = true;
                                break;
                            }
                        }
                        evidence.Add($"physics_scan\taim={V(aim)}\tresolved={resolved}\tend={V(p)}\tv={V(v)}\thit={contact.Kind}");
                        if (!resolved) return aim;
                    }
            return baseAim;
        }

        static string F(float n) => n.ToString("G9", CultureInfo.InvariantCulture);
        static string V(Vector3 v) => $"{F(v.x)},{F(v.y)},{F(v.z)}";
    }
}
