using CheckersBrawl.Battle.Terrain;
using NUnit.Framework;
using UnityEngine;

namespace CheckersBrawl.Battle.Tests
{
    /// <summary>
    /// 确定性 3D 物理碰撞核 <see cref="BattlePhysicsWorld"/> 与 <see cref="ThrowTrajectory.Simulate"/> 单测：
    /// 钉住高台顶面 3D 拾取不穿透、崖壁侧撞阻挡、相邻地板接缝不卡顿、以及预览与逐帧仿真等价。
    /// </summary>
    [TestFixture]
    public class BattlePhysicsWorldTests
    {
        const float Eps = 1e-3f;

        static HeightfieldGrid MakePlatformGrid()
        {
            // 10×10 网格（每格 2 m → 20×20 m）：
            // 左半 (gx=0..3) 为低平地 y=0（1 块? 设 base=1 -> 0.5m）；
            // z ∈ [8, 12] (gy=4..5, gx=3..6) 为高台：blocks=10 → surfaceY = 5.0 m；
            // 其余部分用平台簇设为水道 (-1)。
            int w = 10;
            int d = 10;
            int[] clusters = new int[w * d];
            int[] cellBlocks = new int[w * d];
            for (int i = 0; i < clusters.Length; i++)
                clusters[i] = -1;

            for (int gy = 0; gy < d; gy++)
            {
                for (int gx = 0; gx < w; gx++)
                {
                    int idx = gx + gy * w;
                    if (gx <= 3 && gy <= 3)
                    {
                        clusters[idx] = 0;
                        cellBlocks[idx] = 1; // topY = 0.5 m
                    }
                    else if (gx >= 3 && gx <= 6 && gy >= 4 && gy <= 5)
                    {
                        clusters[idx] = 1;
                        cellBlocks[idx] = 10; // topY = 5.0 m
                    }
                }
            }

            var map = new PlatformMap(
                w, d, cellBlocks, clusters,
                new[]
                {
                    new PlatformClusterInfo("Low", PlatformClusterKind.TerraceIsland, 0, 0, 3, 3, 1, 1),
                    new PlatformClusterInfo("High", PlatformClusterKind.TerraceIsland, 3, 4, 6, 5, 10, 10),
                });
            return new HeightfieldGrid(w, d, null, LevelGeometry.BlockWorldHeight, map);
        }

        [Test]
        public void Raycast_HitsElevatedPlateauTop_InsteadOfGroundBehindIt()
        {
            HeightfieldGrid grid = MakePlatformGrid();
            var world = new BattlePhysicsWorld();
            world.Configure(grid, LevelGeometry.WaterSurfaceY, 20f, 20f);

            // 高台在 x ∈ [6, 14], z ∈ [8, 12], y = 5.0。
            // 模拟 30° 俯视斜线从后上方 (+X, +Y, +Z) 射向高台顶面中心 (10, 5, 10)：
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
        public void Raycast_WaterGap_ReturnsWaterHit()
        {
            HeightfieldGrid grid = MakePlatformGrid();
            var world = new BattlePhysicsWorld();
            world.Configure(grid, LevelGeometry.WaterSurfaceY, 20f, 20f);

            // gx=8, gy=8 (x=17, z=17) 属于水道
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
            HeightfieldGrid grid = MakePlatformGrid();
            var world = new BattlePhysicsWorld();
            world.Configure(grid, LevelGeometry.WaterSurfaceY, 20f, 20f);

            // 从 (7, 2.0, 5) 沿 +Z 平射冲向 z=8 起抬到 y=5.0 的高台侧壁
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
        public void Simulate_SlidingAlongAdjacentFlatFloorCells_DoesNotSnagOnSeam()
        {
            // 全 0 平坦网格 (surfaceY = 0)：水平跨多个 2m 格滑行时不得被格缝卡停
            var world = new BattlePhysicsWorld();
            world.Configure(HeightfieldGrid.Flat(10, 10), LevelGeometry.WaterSurfaceY, 20f, 20f);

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
                    $"跨格 x={pos.x:F2} 时相邻同高网格不得判定成撞墙 (step={step})");
                Assert.IsFalse(hit && hitInfo.Kind == BallisticHitKind.Wall);
            }

            Assert.Greater(pos.x, 4.0f, "跨格后应顺利滑到 x > 4");
        }

        [Test]
        public void Simulate_MatchesLiveStepByStep()
        {
            HeightfieldGrid grid = MakePlatformGrid();
            var world = new BattlePhysicsWorld();
            world.Configure(grid, LevelGeometry.WaterSurfaceY, 20f, 20f);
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

            // 按同一步进手跑实弹（模拟 WeaponProjectile.FixedUpdate）逐帧对齐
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
