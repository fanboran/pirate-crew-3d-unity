using NUnit.Framework;
using UnityEngine;
using CheckersBrawl.Battle.Terrain;

namespace CheckersBrawl.Battle.Tests
{
    /// <summary>
    /// StandardThrowRules 测试 = 投掷行为契约 #3/#8/#9 的可执行形式：
    /// 三参数步进与夹取、米制初速合成、落点终止采样。数值全部【提案/待定】的契约钉死。
    /// </summary>
    [TestFixture]
    public class StandardThrowRulesTests
    {
        const float Eps = 1e-4f;

        // ------------------------------------------------------------------
        // 参数步进与夹取（契约 #3）
        // ------------------------------------------------------------------

        [Test]
        public void Advance_YawDirectionSign_DIsClockwise()
        {
            // D = +1 = 顺时针（俯视 Unity yaw 正向），A = -1 = 逆时针
            var p = StandardThrowRules.Initial(0f);
            var d = StandardThrowRules.Advance(p, yawInput: 1, elevationInput: 0, powerInput: 0, dt: 1f);
            var a = StandardThrowRules.Advance(p, yawInput: -1, elevationInput: 0, powerInput: 0, dt: 1f);
            Assert.AreEqual(StandardThrowRules.YawRateDegreesPerSecond, d.YawDegrees, Eps);
            Assert.AreEqual(-StandardThrowRules.YawRateDegreesPerSecond, a.YawDegrees, Eps);
        }

        [Test]
        public void Advance_ElevationClampedToContractRange()
        {
            var p = new ThrowParams(0f, StandardThrowRules.ElevationMaxDegrees, 0.5f);
            var up = StandardThrowRules.Advance(p, 0, 1, 0, dt: 1f);
            Assert.AreEqual(StandardThrowRules.ElevationMaxDegrees, up.ElevationDegrees, Eps, "仰角夹上限");

            var low = new ThrowParams(0f, StandardThrowRules.ElevationMinDegrees, 0.5f);
            var down = StandardThrowRules.Advance(low, 0, -1, 0, dt: 1f);
            Assert.AreEqual(StandardThrowRules.ElevationMinDegrees, down.ElevationDegrees, Eps, "仰角夹下限");
        }

        [Test]
        public void Advance_PowerClamped_NeverBelowMinPower()
        {
            var p = new ThrowParams(0f, 35f, StandardThrowRules.MinPower);
            var down = StandardThrowRules.Advance(p, 0, 0, -1, dt: 10f);
            Assert.AreEqual(StandardThrowRules.MinPower, down.Power, Eps, "力度下限=误触保护");

            var maxed = new ThrowParams(0f, 35f, StandardThrowRules.MaxPower);
            var over = StandardThrowRules.Advance(maxed, 0, 0, 1, dt: 10f);
            Assert.AreEqual(StandardThrowRules.MaxPower, over.Power, Eps, "力度夹上限 1");
        }

        [Test]
        public void Advance_RatesMatchContract()
        {
            var p = StandardThrowRules.Initial(0f);
            var q = StandardThrowRules.Advance(p, 0, 1, 1, dt: 0.04f);
            Assert.AreEqual(35f + 45f * 0.04f, q.ElevationDegrees, Eps);
            Assert.AreEqual(0.6f + 0.45f * 0.04f, q.Power, Eps);
        }

        [Test]
        public void Initial_UsesContractDefaults_AndInheritsYaw()
        {
            var p = StandardThrowRules.Initial(123.5f);
            Assert.AreEqual(123.5f, p.YawDegrees, Eps, "方向角继承玩家面向");
            Assert.AreEqual(StandardThrowRules.DefaultElevationDegrees, p.ElevationDegrees, Eps);
            Assert.AreEqual(StandardThrowRules.DefaultPower, p.Power, Eps);
        }

        // ------------------------------------------------------------------
        // 初速合成（契约 #8）
        // ------------------------------------------------------------------

        [Test]
        public void LaunchDirection_CardinalAxes()
        {
            AssertDirection(Vector3.forward, StandardThrowRules.LaunchDirection(0f, 0f), "yaw0/elev0 → +Z");
            AssertDirection(Vector3.right, StandardThrowRules.LaunchDirection(90f, 0f), "yaw90/elev0 → +X（俯视顺时针）");
            AssertDirection(Vector3.up, StandardThrowRules.LaunchDirection(0f, 90f), "elev90 → +Y");
            AssertDirection(-Vector3.forward, StandardThrowRules.LaunchDirection(180f, 0f));
        }

        static void AssertDirection(Vector3 expected, Vector3 actual, string message = null)
        {
            // 三角构造的基数轴有 ~1e-7 尾差，用分量容差比较（Vector3== 是逐位精确比较）。
            Assert.LessOrEqual(Mathf.Abs(expected.x - actual.x), 1e-5f, message);
            Assert.LessOrEqual(Mathf.Abs(expected.y - actual.y), 1e-5f, message);
            Assert.LessOrEqual(Mathf.Abs(expected.z - actual.z), 1e-5f, message);
        }

        [Test]
        public void LaunchDirection_AlwaysUnitLength_ForAllYawAndElevation()
        {
            for (float yaw = 0f; yaw < 360f; yaw += 17f)
            {
                for (float elev = StandardThrowRules.ElevationMinDegrees;
                     elev <= StandardThrowRules.ElevationMaxDegrees; elev += 9f)
                {
                    Vector3 dir = StandardThrowRules.LaunchDirection(yaw, elev);
                    Assert.AreEqual(1f, dir.magnitude, 1e-3f,
                        $"yaw={yaw} elev={elev} 方向必须归一（仰角不改模长）");
                    Assert.IsTrue(dir.y >= -1e-3f, "仰角为正方向必向上");
                }
            }
        }

        /// <summary>
        /// 口径契约的字面量锁：初速上限 30 m/s、重力 −30 m/s²。
        /// 期望值不取自生产常量——常量被改成别的数时本用例要红（改口径必须同步改这里）。
        /// </summary>
        [Test]
        public void LaunchContract_MaxSpeedIs30_GravityIsMinus30()
        {
            Assert.AreEqual(30f, StandardThrowRules.MaxLaunchSpeed, Eps, "初速上限应为 30 m/s");
            Assert.AreEqual(-30f, StandardThrowRules.LaunchGravityY, Eps, "投掷重力应为 −30 m/s²");
        }

        [Test]
        public void LaunchSpeed_IsPowerTimesMax_IndependentOfDirection()
        {
            var p = new ThrowParams(37f, 62f, 0.5f);
            Assert.AreEqual(0.5f * 30f, StandardThrowRules.LaunchSpeed(p), Eps);

            var q = new ThrowParams(200f, 12f, 1f);
            Assert.AreEqual(30f, StandardThrowRules.LaunchSpeed(q), Eps);
        }

        [Test]
        public void LaunchVelocity_MagnitudeAndDecomposition()
        {
            var p = new ThrowParams(0f, 30f, 1f);
            Vector3 v = StandardThrowRules.LaunchVelocity(p);
            Assert.AreEqual(30f, v.magnitude, 1e-3f);
            // 仰角 30°：竖直分量 = v·sin30，水平分量 = v·cos30 沿 +Z
            Assert.AreEqual(15f, v.y, 1e-3f);
            Assert.AreEqual(30f * Mathf.Cos(30f * Mathf.Deg2Rad), v.z, 1e-3f);
            Assert.AreEqual(0f, v.x, Eps);
        }

        [Test]
        public void MinPower_GivesNonZeroSpeed_NoZeroVectorLaunch()
        {
            var p = new ThrowParams(0f, 35f, StandardThrowRules.MinPower);
            Assert.Greater(StandardThrowRules.LaunchSpeed(p), 0.5f, "误触保护：最小力度也有可观初速");
        }

        [Test]
        public void ThrowOrigin_RaisedByThrowOriginHeight()
        {
            Vector3 origin = StandardThrowRules.ThrowOrigin(new Vector3(3f, 0.25f, -2f));
            Assert.AreEqual(new Vector3(3f, 0.25f + StandardThrowRules.ThrowOriginHeight, -2f), origin);
        }

        // ------------------------------------------------------------------
        // 落点终止采样（契约 #9，ThrowTrajectory.TryPredictUntilImpact）
        // ------------------------------------------------------------------

        [Test]
        public void PredictUntilImpact_AllSamplesAtOrAboveGround_ImpactOnGround()
        {
            var p = new ThrowParams(45f, 35f, 1f);
            Vector3 origin = new Vector3(0f, StandardThrowRules.ThrowOriginHeight, 0f);
            var buffer = new Vector3[StandardThrowRules.PreviewMaxSteps];

            bool landed = ThrowTrajectory.TryPredictUntilImpact(
                origin, StandardThrowRules.LaunchVelocity(p), StandardThrowRules.LaunchGravityY,
                buffer, out int count, out Vector3 impact);

            Assert.IsTrue(landed, "满力 35° 仰角必在兜底步数内穿地");
            Assert.Greater(count, 1);
            Assert.AreEqual(0f, impact.y, 1e-3f, "落点恰在地面");
            for (int i = 0; i < count; i++)
                Assert.GreaterOrEqual(buffer[i].y, -1e-3f, $"采样点 {i} 不得入地");

            // 采样首点与「预览=实弹」的半隐式欧拉逐步一致（同一积分格式）
            Vector3 v = StandardThrowRules.LaunchVelocity(p);
            Vector3 step = origin + new Vector3(
                v.x * 0.04f,
                (v.y + StandardThrowRules.LaunchGravityY * 0.04f) * 0.04f,
                v.z * 0.04f);
            Assert.AreEqual(step, buffer[0]);
        }

        [Test]
        public void PredictUntilImpact_MinPowerStillLands()
        {
            var p = new ThrowParams(0f, StandardThrowRules.ElevationMinDegrees, StandardThrowRules.MinPower);
            Vector3 origin = new Vector3(0f, StandardThrowRules.ThrowOriginHeight, 0f);
            var buffer = new Vector3[StandardThrowRules.PreviewMaxSteps];

            bool landed = ThrowTrajectory.TryPredictUntilImpact(
                origin, StandardThrowRules.LaunchVelocity(p), StandardThrowRules.LaunchGravityY,
                buffer, out _, out Vector3 impact);

            Assert.IsTrue(landed, "最小力度 10° 仰角也应在兜底步数内落地");
            Assert.AreEqual(0f, impact.y, 1e-3f);
        }

        [Test]
        public void PredictUntilImpact_HorizontalEscape_HitsCapWithoutImpact()
        {
            // 兜底语义：永不穿地的轨迹（如水平速度且起点就在地面高度）返回 false，不写落点
            var buffer = new Vector3[8];
            bool landed = ThrowTrajectory.TryPredictUntilImpact(
                new Vector3(0f, 0.5f, 0f), new Vector3(100f, 0f, 0f), 0f,
                buffer, out int count, out Vector3 impact,
                groundY: 0f, maxSteps: 8);

            Assert.IsFalse(landed, "零重力水平直线永不穿地");
            Assert.AreEqual(8, count, "写满兜底步数");
            Assert.AreEqual(Vector3.zero, impact);
        }

        [Test]
        public void PredictUntilImpact_StepEquivalence_WithPlainPredict()
        {
            // 落点前的前 N-1 个采样与 Predict（同一初速/重力/dt）逐步一致——不变量「预览=实弹」的采样等价
            var p = new ThrowParams(90f, 45f, 0.8f);
            Vector3 origin = new Vector3(1f, StandardThrowRules.ThrowOriginHeight, 2f);
            Vector3 v0 = StandardThrowRules.LaunchVelocity(p);
            var untilBuffer = new Vector3[StandardThrowRules.PreviewMaxSteps];
            var plainBuffer = new Vector3[64];

            ThrowTrajectory.TryPredictUntilImpact(
                origin, v0, StandardThrowRules.LaunchGravityY, untilBuffer, out int count, out _);
            ThrowTrajectory.Predict(origin, v0, StandardThrowRules.LaunchGravityY, plainBuffer, 64);

            Assert.Less(count, 64, "45° 仰角 0.8 力度 64 步内应已落地");
            for (int i = 0; i < count - 1; i++)
                Assert.AreEqual(plainBuffer[i], untilBuffer[i], $"第 {i} 步应与裸积分一致");
        }

        // ------------------------------------------------------------------
        // 真实地表落点（掉血未生效 ③a：预览落点必须吃地形高度）
        // ------------------------------------------------------------------

        [Test]
        public void PredictUntilImpact_ElevatedTerrain_LandsEarlierThanFlatGround()
        {
            // 同一抛掷：平地落点 vs 纵深 8m 起抬到 4m 的岛面/云场。
            var p = new ThrowParams(0f, 35f, 1f);
            Vector3 origin = new Vector3(0f, StandardThrowRules.ThrowOriginHeight, 0f);
            Vector3 v0 = StandardThrowRules.LaunchVelocity(p);
            var flatBuffer = new Vector3[StandardThrowRules.PreviewMaxSteps];
            var hillBuffer = new Vector3[StandardThrowRules.PreviewMaxSteps];

            Assert.IsTrue(ThrowTrajectory.TryPredictUntilImpact(
                    origin, v0, StandardThrowRules.LaunchGravityY,
                    flatBuffer, out _, out Vector3 flatImpact),
                "平地基准必落地");
            Assert.IsTrue(ThrowTrajectory.TryPredictUntilImpact(
                    origin, v0, StandardThrowRules.LaunchGravityY,
                    hillBuffer, out int hillCount, out Vector3 hillImpact,
                    groundSampler: (x, z) => z >= 8f ? 4f : LevelGeometry.GroundTopY),
                "抬升地形上必落地");

            Assert.Less(hillImpact.z, flatImpact.z - 5f,
                "抬升地形的落点应显著短于平地（旧口径按 y=0 算会越过岛面）");
            Assert.AreEqual(4f, hillImpact.y, 1e-3f, "落点应贴在 4m 地表");
            for (int i = 0; i < hillCount; i++)
                Assert.GreaterOrEqual(hillBuffer[i].y, LevelGeometry.GroundTopY - 1e-3f,
                    $"采样点 {i} 不得穿到基础地面之下");
        }

        [Test]
        public void PredictUntilImpact_HighIslandSurface14m_SettlesOnPlateau()
        {
            // 85° 高抛弧顶约 15.9m，足以越过 14m 高台地表并落在台面上。
            var p = new ThrowParams(0f, 85f, 1f);
            Vector3 origin = new Vector3(0f, StandardThrowRules.ThrowOriginHeight, 0f);
            Vector3 v0 = StandardThrowRules.LaunchVelocity(p);
            var flatBuffer = new Vector3[StandardThrowRules.PreviewMaxSteps];
            var islandBuffer = new Vector3[StandardThrowRules.PreviewMaxSteps];

            ThrowTrajectory.TryPredictUntilImpact(
                origin, v0, StandardThrowRules.LaunchGravityY, flatBuffer, out _, out Vector3 flatImpact);
            bool landed = ThrowTrajectory.TryPredictUntilImpact(
                origin, v0, StandardThrowRules.LaunchGravityY,
                islandBuffer, out _, out Vector3 islandImpact,
                groundSampler: (x, z) => z >= 2f ? 14f : LevelGeometry.GroundTopY);

            Assert.IsTrue(landed, "高抛在兜底步数内应落到 14m 岛面");
            Assert.AreEqual(14f, islandImpact.y, 1e-3f, "落点应贴在 14m 高台地表");
            Assert.Less(islandImpact.z, flatImpact.z, "落到抬升岛面应缩短水平落点");
        }

        [Test]
        public void PredictUntilImpact_WaterCell_LandsBelowWaterSurface()
        {
            // 纵深 20m 起为水格：游戏性地表返回 WaterVoidY（水面以下哨兵）。
            var p = new ThrowParams(0f, 35f, 1f);
            Vector3 origin = new Vector3(0f, StandardThrowRules.ThrowOriginHeight, 0f);
            Vector3 v0 = StandardThrowRules.LaunchVelocity(p);
            var buffer = new Vector3[StandardThrowRules.PreviewMaxSteps];

            float waterVoidY = LevelGeometry.WaterSurfaceY - LevelGeometry.SampleCellSize * 0.5f;
            bool landed = ThrowTrajectory.TryPredictUntilImpact(
                origin, v0, StandardThrowRules.LaunchGravityY,
                buffer, out _, out Vector3 impact,
                groundSampler: (x, z) =>
                    z >= 20f ? waterVoidY : LevelGeometry.GroundTopY);

            Assert.IsTrue(landed, "落水格同样应在兜底步数内终止");
            Assert.Greater(impact.z, 20f, "应飞入水格后才落水");
            Assert.AreEqual(waterVoidY, impact.y, 1e-3f,
                "水格落点应取水面以下哨兵");
            Assert.Less(impact.y, LevelGeometry.WaterSurfaceY, "落点应判为落水（低于水面）");
        }

        // ------------------------------------------------------------------
        // 射程随起落点高度差变化（往高处打更近、往低处打更远，且严格单调）
        // ------------------------------------------------------------------

        [Test]
        public void SameLaunch_HeightDrop_LandsFartherThanSameHeight_LandsFartherThanRise()
        {
            // 同一点、同一初速仰角：起落高度差 -4 / 0 / +4 m 经真实积分 + 地面采样器落地。
            // 起点侧保持基础地面，远处（z >= 6 m）台地取目标高度，路径先越过台面再落地。
            Vector3 origin = StandardThrowRules.ThrowOrigin(Vector3.zero);
            var p = new ThrowParams(0f, 45f, 1f);
            Vector3 velocity = StandardThrowRules.LaunchVelocity(p);
            var buffer = new Vector3[StandardThrowRules.PreviewMaxSteps];

            float highToLow = SimulatedTerraceRange(origin, velocity, origin.y - 4f, buffer);
            float sameHeight = SimulatedTerraceRange(origin, velocity, origin.y, buffer);
            float lowToHigh = SimulatedTerraceRange(origin, velocity, origin.y + 4f, buffer);

            Assert.Greater(highToLow, sameHeight + 0.5f, "高打低水平射程必须大于同高");
            Assert.Greater(sameHeight, lowToHigh + 0.5f, "同高水平射程必须大于低打高");
        }

        static float SimulatedTerraceRange(
            Vector3 origin, Vector3 initialVelocity, float terraceY, Vector3[] buffer)
        {
            bool landed = ThrowTrajectory.TryPredictUntilImpact(
                origin, initialVelocity, StandardThrowRules.LaunchGravityY,
                buffer, out int count, out Vector3 impact,
                groundSampler: (x, z) => z >= 6f ? terraceY : LevelGeometry.GroundTopY);

            Assert.IsTrue(landed, $"台地 y={terraceY} 应在兜底步数内落地");
            Assert.Greater(count, 1);
            Assert.AreEqual(terraceY, impact.y, 1e-3f, "落点应贴在采样台地");
            return new Vector2(impact.x - origin.x, impact.z - origin.z).magnitude;
        }

        const float RangeProbeDistance = 500f;

        static Vector3 RangeOrigin => new Vector3(0f, StandardThrowRules.ThrowOriginHeight, 0f);

        /// <summary>往远处一个必超距的目标：夹取后的水平距离即该落点高度下的最大射程。</summary>
        static float MaxRangeAtHeight(float targetY)
        {
            Vector3 clamped = BallisticAimRules.ClampToReachable(
                RangeOrigin, new Vector3(0f, targetY, RangeProbeDistance),
                StandardThrowRules.MaxLaunchSpeed, StandardThrowRules.LaunchGravityY, out bool wasClamped);
            Assert.IsTrue(wasClamped, "探测目标必须超距，否则量到的不是射程边界");
            return new Vector2(clamped.x - RangeOrigin.x, clamped.z - RangeOrigin.z).magnitude;
        }

        /// <summary>夹取边界上那一抛按实弹积分格式（半隐式欧拉 + 落点线性插值）落到目标高度台地时的水平距离。
        /// 地表取「半程之后抬升/下沉到目标高度」的台地：起点一侧保持投掷者所站的平地。</summary>
        static float SimulatedRangeAtBoundary(float targetY)
        {
            Vector3 target = new Vector3(0f, targetY, MaxRangeAtHeight(targetY));
            Assert.IsTrue(BallisticAimRules.TrySolveVelocity(
                RangeOrigin, target, StandardThrowRules.MaxLaunchSpeed, StandardThrowRules.LaunchGravityY,
                out Vector3 velocity), "射程边界上的点必须可解");

            var buffer = new Vector3[StandardThrowRules.PreviewMaxSteps];
            Assert.IsTrue(ThrowTrajectory.TryPredictUntilImpact(
                RangeOrigin, velocity, StandardThrowRules.LaunchGravityY,
                buffer, out _, out Vector3 impact,
                groundSampler: (x, z) => z >= target.z * 0.5f ? targetY : LevelGeometry.GroundTopY),
                "射程边界上的抛掷必在兜底步数内落地");
            return new Vector2(impact.x - RangeOrigin.x, impact.z - RangeOrigin.z).magnitude;
        }

        [Test]
        public void Range_SameHeight_MatchesFlatGroundEnvelope()
        {
            float v = StandardThrowRules.MaxLaunchSpeed;
            float g = -StandardThrowRules.LaunchGravityY;
            float envelope = v / g * Mathf.Sqrt(v * v + 2f * g * StandardThrowRules.ThrowOriginHeight);

            Assert.AreEqual(envelope, MaxRangeAtHeight(LevelGeometry.GroundTopY), 1e-2f,
                "同高度射程 = 固定初速从投掷手高度平抛的包络");
        }

        [Test]
        public void Range_TargetHigher_IsStrictlyShorter()
        {
            float flat = MaxRangeAtHeight(0f);
            Assert.Less(MaxRangeAtHeight(4f), flat - 0.5f, "往高处打射程必须严格变近");
            Assert.Less(SimulatedRangeAtBoundary(4f), SimulatedRangeAtBoundary(0f), "实弹积分同样变近");
        }

        [Test]
        public void Range_TargetLower_IsStrictlyLonger()
        {
            float flat = MaxRangeAtHeight(0f);
            Assert.Greater(MaxRangeAtHeight(-4f), flat + 0.5f, "往低处打射程必须严格变远");
            Assert.Greater(SimulatedRangeAtBoundary(-4f), SimulatedRangeAtBoundary(0f), "实弹积分同样变远");
        }

        [Test]
        public void Range_IsStrictlyMonotonicAcrossHeights()
        {
            float previous = MaxRangeAtHeight(-10f);
            for (float h = -9.5f; h <= 10f; h += 0.5f)
            {
                float range = MaxRangeAtHeight(h);
                Assert.Less(range, previous, $"落点高度 {h} m 的射程必须小于 {h - 0.5f} m");
                previous = range;
            }
        }

        [Test]
        public void Range_Boundary_SimulatedImpactStaysInside_AndBeyondIsUnreachable()
        {
            for (float h = -10f; h <= 10f; h += 1f)
            {
                float boundary = MaxRangeAtHeight(h);
                float simulated = SimulatedRangeAtBoundary(h);
                Assert.LessOrEqual(simulated, boundary + 1e-2f,
                    $"落点高度 {h} m：实弹落点不得越过射程边界");
                Assert.Greater(simulated, boundary - 1.5f,
                    $"落点高度 {h} m：边界上的抛掷不应显著提前落地（夹取口径与实弹积分分叉）");

                Vector3 beyond = new Vector3(0f, h, boundary + 0.5f);
                Assert.IsFalse(BallisticAimRules.TrySolveVelocity(
                    RangeOrigin, beyond, StandardThrowRules.MaxLaunchSpeed, StandardThrowRules.LaunchGravityY, out _),
                    $"落点高度 {h} m：边界外 0.5 m 必须判超距");
            }
        }
    }
}
