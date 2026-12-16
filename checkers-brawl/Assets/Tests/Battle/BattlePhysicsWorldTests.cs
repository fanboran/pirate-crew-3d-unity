using CheckersBrawl.Battle.Terrain;
using CheckersBrawl.Combat;
using CheckersBrawl.Data;
using NUnit.Framework;
using UnityEngine;

namespace CheckersBrawl.Battle.Tests
{
    /// <summary>
    /// 确定性 3D 物理碰撞核 <see cref="BattlePhysicsWorld"/> 与 <see cref="ThrowTrajectory.Simulate"/> 单测：
    /// 钉住高台顶面 3D 拾取不穿透、崖壁侧撞阻挡、叠放平台、落水判定、以及预览与逐帧仿真等价。
    /// 地形使用纯 C# 盒体（与运行时同样支持任意高度叠放，不再是单列高度场）。
    /// </summary>
    [TestFixture]
    public class BattlePhysicsWorldTests
    {
        const float Eps = 1e-3f;

        static StaticBoxTerrain MakePlatforms()
        {
            // 低台：x[0,8] × z[0,8]，顶面 y=0.5；
            // 高台：x[6,14] × z[8,12]，顶面 y=5.0（侧壁在 z=8 处抬升）。
            var terrain = new StaticBoxTerrain();
            terrain.AddPlatform(0f, 0f, 8f, 8f, 0.5f, 4f);
            terrain.AddPlatform(6f, 8f, 14f, 12f, 5.0f, 5f);
            return terrain;
        }

        [Test]
        public void Raycast_HitsElevatedPlateauTop_InsteadOfGroundBehindIt()
        {
            var world = new BattlePhysicsWorld();
            world.Configure(MakePlatforms(), LevelGeometry.WaterSurfaceY, 20f, 20f);

            Vector3 targetOnPlateau = new Vector3(10f, 5f, 10f);
            Vector3 camDir = new Vector3(-0.6124f, -0.5f, -0.6124f).normalized;
            Vector3 camPos = targetOnPlateau - camDir * 20f;

            bool hit = world.Raycast(camPos, camDir, 100f,
                out Vector3 hitPoint, out Vector3 hitNormal, out bool hitWater);

            Assert.IsTrue(hit);
            Assert.IsFalse(hitWater);
            Assert.AreEqual(5f, hitPoint.y, Eps, "30° 斜向射线必须命在高台 5m 顶面，不得穿过台面打到台后低地");
            Assert.AreEqual(10f, hitPoint.x, 1e-2f);
            Assert.AreEqual(10f, hitPoint.z, 1e-2f);
            Assert.Greater(hitNormal.y, 0.9f);
        }

        [Test]
        public void Raycast_StackedPlatforms_PicksUpperSmallPlatform()
        {
            var terrain = new StaticBoxTerrain();
            terrain.AddPlatform(0f, 0f, 10f, 10f, 2f, 3f);
            terrain.AddPlatform(4f, 4f, 6f, 6f, 6f, 2f); // 大平台上的小平台

            var world = new BattlePhysicsWorld();
            world.Configure(terrain, LevelGeometry.WaterSurfaceY, 20f, 20f);

            Vector3 origin = new Vector3(5f, 20f, 5f);
            Assert.IsTrue(world.Raycast(origin, Vector3.down, 100f,
                out Vector3 hitPoint, out _, out bool hitWater));
            Assert.IsFalse(hitWater);
            Assert.AreEqual(6f, hitPoint.y, Eps, "同一 XZ 叠放时射线应命中最上方的小平台");

            Vector3 side = new Vector3(1f, 20f, 1f);
            Assert.IsTrue(world.Raycast(side, Vector3.down, 100f,
                out hitPoint, out _, out hitWater));
            Assert.AreEqual(2f, hitPoint.y, Eps, "小平台之外仍可落在大平台上");
        }

        [Test]
        public void Raycast_WaterGap_ReturnsWaterHit()
        {
            var world = new BattlePhysicsWorld();
            world.Configure(MakePlatforms(), LevelGeometry.WaterSurfaceY, 20f, 20f);

            Vector3 waterTarget = new Vector3(17f, LevelGeometry.WaterSurfaceY, 17f);
            Vector3 camDir = new Vector3(-0.5f, -0.6f, -0.5f).normalized;
            Vector3 camPos = waterTarget - camDir * 15f;

            bool hit = world.Raycast(camPos, camDir, 100f,
                out Vector3 hitPoint, out _, out bool hitWater);

            Assert.IsTrue(hit);
            Assert.IsTrue(hitWater);
            Assert.AreEqual(LevelGeometry.WaterSurfaceY, hitPoint.y, Eps);
        }

        [Test]
        public void Simulate_HitsVerticalCliffWall_DoesNotTunnelThrough()
        {
            var world = new BattlePhysicsWorld();
            world.Configure(MakePlatforms(), LevelGeometry.WaterSurfaceY, 20f, 20f);

            Vector3 origin = new Vector3(7f, 2.0f, 5f);
            Vector3 vel = new Vector3(0f, 0f, 25f);
            var buffer = new Vector3[StandardThrowRules.PreviewMaxSteps];

            bool landed = ThrowTrajectory.Simulate(
                world, origin, vel, new Vector3(0.4f, 0.4f, 0.4f),
                StandardThrowRules.LaunchGravityY, stopOnContact: true,
                friction: 0f, bounce: 0.2f, maxBounces: 0, ignoreObstacleId: int.MinValue,
                buffer, out int count, out BallisticHit hit, out _);

            Assert.IsTrue(landed);
            Assert.GreaterOrEqual(count, 1);
            Assert.AreEqual(BallisticHitKind.Wall, hit.Kind, "高速平射撞上 5m 崖壁必须被墙面阻挡");
            Assert.Less(hit.Point.z, 8f, "弹体中心不得穿过 z=8 的崖壁");
            Assert.Less(hit.Normal.z, -0.5f, "墙面法线应朝 -Z");
        }

        [Test]
        public void Simulate_SlidingAlongFlatFloor_DoesNotSnag()
        {
            var world = new BattlePhysicsWorld();
            world.Configure(new FlatPlaneTerrain(0f), LevelGeometry.WaterSurfaceY, 20f, 20f);

            Vector3 pos = new Vector3(1.9f, 0.5f, 3.0f);
            Vector3 vel = new Vector3(12f, 0f, 0f);
            Vector3 half = new Vector3(0.4f, 0.5f, 0.4f);

            for (int step = 0; step < 5; step++)
            {
                bool hit = world.SimulateStep(
                    ref pos, ref vel, half, gravityY: 0f, dt: 0.04f,
                    ignoreObstacleId: int.MinValue, stopOnContact: false,
                    friction: 0f, bounce: 0f, out BallisticHit hitInfo);

                Assert.AreNotEqual(BallisticHitKind.Wall, hitInfo.Kind,
                    $"平地滑行不应判定成撞墙 (step={step})");
                Assert.IsFalse(hit && hitInfo.Kind == BallisticHitKind.Wall);
            }

            Assert.Greater(pos.x, 4.0f, "平地应顺利滑到 x > 4");
        }

        [Test]
        public void BananaSubstepBounceOnFirmGroundSettlesRatherThanChattering()
        {
            var world = OnFlatGround();
            var stats = WeaponCatalog.Get(WeaponId.Banana);
            var half = new Vector3(.25f, .25f, .25f);
            // 原实现的离散固定点：地表每帧补回约 .533m/s，实际只在一厘米薄层抖动。
            Vector3 position = new Vector3(4f, .5f + half.y + .013f, 4f);
            Vector3 velocity = new Vector3(0f, .5333333f, 0f);
            DropStep(world, ref position, ref velocity, half, stats, out var hit);
            Assert.AreEqual(BallisticHitKind.Floor, hit.Kind, "先证明确实撞到支撑，不能在空中无故吸住");
            Assert.Zero(velocity.y, "一个物理步内便折返的微跳不是弹跳，不应永远悬住引信");
            WeaponProjectile.FlashRestComponents(velocity, out float vx, out float vy);
            Assert.IsTrue(ProjectileTriggerRules.ShouldDetonateThisFrame(stats.Trigger,
                new TriggerContext(true, false, false, vx, vy)), "稳定接触仍走原 OnRest 触发");
        }

        [Test]
        public void BananaRealHopKeepsItsReboundAndHorizontalFriction()
        {
            var world = OnFlatGround();
            var stats = WeaponCatalog.Get(WeaponId.Banana);
            var half = new Vector3(.25f, .25f, .25f);
            Vector3 position = new Vector3(4f, .5f + half.y + .1f, 4f);
            Vector3 velocity = new Vector3(2f, -4f, 0f);
            DropStep(world, ref position, ref velocity, half, stats, out var hit);
            Assert.AreEqual(BallisticHitKind.Floor, hit.Kind);
            Assert.That(velocity.x, Is.EqualTo(1.5f).Within(Eps));
            Assert.That(velocity.y, Is.EqualTo(4.16f).Within(Eps));
            float bounceY = position.y;
            Assert.IsFalse(DropStep(world, ref position, ref velocity, half, stats, out hit));
            Assert.Greater(position.y, bounceY, "真正的高弹不是微跳，下一步应继续离地上升");
        }

        [Test]
        public void BananaInOpenAirIsNotSnappedWhenMomentarilySlow()
        {
            var world = OnFlatGround();
            var stats = WeaponCatalog.Get(WeaponId.Banana);
            Vector3 position = new Vector3(4f, 3f, 4f);
            Vector3 velocity = new Vector3(0f, 1.3f, 0f);
            Assert.IsFalse(DropStep(world, ref position, ref velocity,
                new Vector3(.25f, .25f, .25f), stats, out _));
            Assert.That(velocity.y, Is.EqualTo(.1f).Within(Eps));
            Assert.Greater(position.y, 3f);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void SideContactSeparatesAndPreservesFall(bool crew)
        {
            var world = new BattlePhysicsWorld();
            world.Configure(MakePlatforms(), LevelGeometry.WaterSurfaceY, 20f, 20f);
            if (crew)
                world.AddObstacle(new PhysicsObstacle(7, new Vector3(6.5f, .5f, 5f),
                    new Vector3(7.5f, 2.5f, 6f), isCrew: true));
            // 同样的 -Z 垂直面：先测纯地形，再测立在低台的棋子，碰撞后还有约 .015s。
            var p = new Vector3(7f, 1.6f, crew ? 4.70f : 7.70f);
            var v = new Vector3(.65f, .95f, 2f);
            var half = Vector3.one * .25f;
            Assert.IsTrue(DropStep(world, ref p, ref v, half, WeaponCatalog.Get(WeaponId.Banana), out var hit));
            Assert.AreEqual(crew ? BallisticHitKind.Obstacle : BallisticHitKind.Wall, hit.Kind);
            Assert.Less(Vector3.Dot(Vector3.forward, hit.Normal), -.99f);
            Assert.That(Vector3.Dot(v, hit.Normal), Is.EqualTo(.8f).Within(Eps),
                "法向必须离开侧面，不能反射后再乘带负号的旧一维系数");
            Assert.Less(p.z, hit.Point.z);
            Assert.That(v.x, Is.EqualTo(.65f).Within(Eps), "侧碰不应反转沿墙的切向分量");
            Assert.That(v.y, Is.EqualTo(-.25f).Within(Eps), "碰侧壁不应靠连续反弹抵消重力");
        }

        [TestCase(.5333333f, .013f, 0f)]
        [TestCase(-4f, .1f, 4.16f)]
        [TestCase(-4f, .013f, 3.640048f)]
        public void CrewTopSettlesSubstepChatterButAllowsRealBounces(float before, float gap, float expected)
        {
            var world = OnFlatGround();
            world.AddObstacle(new PhysicsObstacle(7, new Vector3(3f, .5f, 3f),
                new Vector3(5f, 2.5f, 5f), isCrew: true));
            // 同一入速，离棋顶 10cm 仍按 .8 原样弹起；1.3cm 早接触再照搬原速度则会净增能。
            // 按实测位移和速度复核一次能量，不只对照速度常数。
            var p = new Vector3(4f, 2.75f + gap, 4f);
            var v = Vector3.up * before;
            var stats = WeaponCatalog.Get(WeaponId.Banana);
            Assert.IsTrue(DropStep(world, ref p, ref v, Vector3.one * .25f, stats, out var hit));
            Assert.AreEqual(BallisticHitKind.Obstacle, hit.Kind);
            Assert.AreEqual(7, hit.ObstacleId);
            Assert.AreEqual(Vector3.up, hit.Normal);
            Assert.That(v.y, Is.EqualTo(expected).Within(Eps));
            if (expected > 0f)
            {
                const float halfStep = .6f; // 30m/s²，25 Hz
                float entry = (before - halfStep) * (before - halfStep) + 60f * gap;
                float exit = (v.y - halfStep) * (v.y - halfStep) + 60f * (p.y - 2.75f);
                Assert.LessOrEqual(exit, .8f * entry + .0001f, "有损撞击不能让下一次落地反而更有能量");
                Assert.Greater(v.y, 2f * halfStep, "真实弹跳须能继续上升");
            }
            WeaponProjectile.FlashRestComponents(v, out float vx, out float vy);
            Assert.AreEqual(expected == 0f, ProjectileTriggerRules.ShouldDetonateThisFrame(stats.Trigger,
                new TriggerContext(true, false, false, vx, vy)));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void BananaSixStepLoopLosesEnergyAndActuallyRests(bool onCrew)
        {
            var world = OnFlatGround();
            if (onCrew)
                world.AddObstacle(new PhysicsObstacle(7, new Vector3(3f, .5f, 3f),
                    new Vector3(5f, 2.5f, 5f), isCrew: true));
            float top = onCrew ? 2.5f : .5f;
            Vector3 half = Vector3.one * .5f;
            // 按原离散步进反解：距台面 .02778、向下 2.8 时会回到同一相位，
            // 并非原先 .533m/s 的一步微跳。端点有实际支撑时必须自然收止。
            Vector3 p = new Vector3(4f, top + half.y + 1f / 36f, 4f);
            Vector3 v = Vector3.down * 2.8f;
            var stats = WeaponCatalog.Get(WeaponId.Banana);
            for (int i = 0; i < 100; ++i)
            {
                bool contact = DropStep(world, ref p, ref v, half, stats, out var hit);
                if (!contact) continue;
                Assert.AreEqual(onCrew ? BallisticHitKind.Obstacle : BallisticHitKind.Floor, hit.Kind);
                Assert.AreEqual(Vector3.up, hit.Normal);
                if (v.y != 0f) continue;
                WeaponProjectile.FlashRestComponents(v, out float vx, out float vy);
                Assert.IsTrue(ProjectileTriggerRules.ShouldDetonateThisFrame(stats.Trigger,
                    new TriggerContext(true, false, false, vx, vy)));
                return;
            }
            Assert.Fail($"支撑上持续自激：位置 {p:F6}，速度 {v:F6}");
        }

        [Test]
        public void BananaFlatContactAlwaysSettlesAcrossEntrySpeedsAndSubstepPhases()
        {
            var world = OnFlatGround();
            var stats = WeaponCatalog.Get(WeaponId.Banana);
            var half = Vector3.one * .5f;
            int longest = 0;
            for (int h = 0; h <= 20; ++h)
            for (int s = 0; s <= 25; ++s)
            {
                var p = new Vector3(4f, 1f + (h + .5f) * .02f, 4f);
                var v = Vector3.down * (s * .6f);
                bool stable = false;
                for (int i = 1; i <= 300; ++i)
                {
                    bool contact = DropStep(world, ref p, ref v, half, stats, out var hit);
                    if (!contact || hit.Kind != BallisticHitKind.Floor || v.y != 0f) continue;
                    longest = Mathf.Max(longest, i);
                    stable = true;
                    break;
                }
                if (!stable) Assert.Fail($"微跳未收敛：h={h}, s={s}, y={p.y:F6}, vy={v.y:F6}");
            }
            TestContext.WriteLine($"在原 25 Hz 步进下 546 个落地相位/入射速度组合最大 {longest} 步触地停稳。");
        }

        static BattlePhysicsWorld OnFlatGround()
        {
            var world = new BattlePhysicsWorld();
            world.Configure(new FlatPlaneTerrain(.5f), LevelGeometry.WaterSurfaceY, 20f, 20f);
            return world;
        }

        static bool DropStep(BattlePhysicsWorld world, ref Vector3 position, ref Vector3 velocity,
            Vector3 half, WeaponStats stats, out BallisticHit hit)
        {
            ProjectileContactRules.Resolve(stats.Id, out float friction, out float bounce);
            return world.SimulateStep(ref position, ref velocity, half, StandardThrowRules.LaunchGravityY,
                LevelGeometry.FrameSeconds, int.MinValue, false, friction, bounce, out hit);
        }

        [Test]
        public void Simulate_MatchesLiveStepByStep()
        {
            var world = new BattlePhysicsWorld();
            world.Configure(MakePlatforms(), LevelGeometry.WaterSurfaceY, 20f, 20f);
            world.AddObstacle(new PhysicsObstacle(
                99, new Vector3(9f, 5f, 9f), new Vector3(10f, 7f, 10f), isCrew: true));

            Vector3 origin = new Vector3(3f, 2f, 3f);
            Vector3 velocity = new Vector3(8f, 16f, 8f);
            Vector3 half = new Vector3(0.42f, 0.05f, 0.42f);
            var previewBuffer = new Vector3[StandardThrowRules.PreviewMaxSteps];

            bool landed = ThrowTrajectory.Simulate(
                world, origin, velocity, half,
                StandardThrowRules.LaunchGravityY, stopOnContact: true,
                friction: 0.3f, bounce: 0.2f, maxBounces: 0, ignoreObstacleId: 1,
                previewBuffer, out int count, out BallisticHit previewHit, out _);

            Assert.IsTrue(landed);

            Vector3 livePos = origin;
            Vector3 liveVel = velocity;
            BallisticHit liveHit = BallisticHit.None;
            int liveSteps = 0;
            for (int i = 0; i < StandardThrowRules.PreviewMaxSteps; i++)
            {
                bool h = world.SimulateStep(
                    ref livePos, ref liveVel, half, StandardThrowRules.LaunchGravityY,
                    LevelGeometry.FrameSeconds, ignoreObstacleId: 1, stopOnContact: true,
                    friction: 0.3f, bounce: 0.2f, out BallisticHit stepHit);

                Assert.AreEqual(previewBuffer[i], livePos, $"第 {i} 帧预览位置必须与实弹逐位一致");
                liveSteps++;
                if (h)
                {
                    liveHit = stepHit;
                    break;
                }
            }

            Assert.AreEqual(count, liveSteps, "命中步数必须与预览一致");
            Assert.AreEqual(previewHit.Kind, liveHit.Kind);
            Assert.AreEqual(previewHit.Point, liveHit.Point);
        }
    }
}
