using NUnit.Framework;
using CheckersBrawl.Rendering.Pixelart;
using UnityEngine;

namespace CheckersBrawl.Battle.Tests
{
    /// <summary>
    /// <see cref="CameraFeelRules"/> 纯逻辑测试（可在无头验证台跑，不碰 MonoBehaviour）。
    ///
    /// 覆盖：
    ///   · 震屏强度随"距离/爆炸半径"的衰减形状（借 §5.3 falloff）、递减包络、位移/滚转采样边界；
    ///   · 聚焦速率与"90% 到位时长"的反推、FOV 推近曲线、旁观 FOV；
    ///   · 落水下压曲线；
    ///   · 跟随状态机（超时/TargetLost 回焦）；
    ///   · 顿帧安全上限（时长 ≤2 帧 @25fps、timeScale 下限 0.05、对局结束/他人占用 timeScale 时不施加）。
    /// </summary>
    [TestFixture]
    public class CameraFeelRulesTests
    {
        // ------------------------------------------------------------------
        // 震屏强度：距离 / 半径
        // ------------------------------------------------------------------

        [Test]
        public void ShakeFalloff_AtCenter_IsFull()
        {
            Assert.AreEqual(1f, CameraFeelRules.ShakeFalloff(0f, 10f), 1e-5f);
        }

        [Test]
        public void ShakeFalloff_AtRadius_IsHalf()
        {
            // 射程 = 2×radius，故 d=radius 处还剩 50%。
            Assert.AreEqual(0.5f, CameraFeelRules.ShakeFalloff(10f, 10f), 1e-5f);
        }

        [Test]
        public void ShakeFalloff_AtTwiceRadius_IsZero()
        {
            Assert.AreEqual(0f, CameraFeelRules.ShakeFalloff(20f, 10f), 1e-5f);
        }

        [Test]
        public void ShakeFalloff_BeyondRange_ClampsToZero()
        {
            Assert.AreEqual(0f, CameraFeelRules.ShakeFalloff(999f, 10f), 1e-5f);
        }

        [Test]
        public void ShakeFalloff_IsMonotonicallyDecreasing()
        {
            float previous = float.MaxValue;
            for (int i = 0; i <= 20; i++)
            {
                float falloff = CameraFeelRules.ShakeFalloff(i, 10f);
                Assert.LessOrEqual(falloff, previous + 1e-6f, "衰减应单调不增");
                previous = falloff;
            }
        }

        [Test]
        public void ExplosionShake_AtCenter_ReachesMaxima()
        {
            ShakeProfile profile = CameraFeelRules.ExplosionShake(
                distanceWorld: 0f, explosionRadiusWorld: 10f,
                maxAmplitude: 0.35f, maxRollDegrees: 1.2f, durationSeconds: 0.3f);

            Assert.AreEqual(0.35f, profile.Amplitude, 1e-5f);
            Assert.AreEqual(1.2f, profile.RollDegrees, 1e-5f);
            Assert.AreEqual(0.3f, profile.DurationSeconds, 1e-5f);
            Assert.IsTrue(profile.IsActive);
        }

        [Test]
        public void ExplosionShake_FarAway_IsInactive()
        {
            ShakeProfile profile = CameraFeelRules.ExplosionShake(
                distanceWorld: 100f, explosionRadiusWorld: 5f,
                maxAmplitude: 0.35f, maxRollDegrees: 1.2f, durationSeconds: 0.3f);

            Assert.IsFalse(profile.IsActive, "远端无关爆炸不应震屏");
            Assert.AreEqual(0f, profile.Amplitude, 1e-6f);
        }

        [Test]
        public void ExplosionShake_CloserIsStronger()
        {
            ShakeProfile near = CameraFeelRules.ExplosionShake(2f, 10f, 0.35f, 1.2f, 0.3f);
            ShakeProfile far = CameraFeelRules.ExplosionShake(12f, 10f, 0.35f, 1.2f, 0.3f);
            Assert.Greater(near.Amplitude, far.Amplitude);
        }

        // ------------------------------------------------------------------
        // 震屏包络 / 采样边界
        // ------------------------------------------------------------------

        [Test]
        public void ShakeEnvelope_StartOne_EndZero()
        {
            Assert.AreEqual(1f, CameraFeelRules.ShakeEnvelope(0f), 1e-5f);
            Assert.AreEqual(0f, CameraFeelRules.ShakeEnvelope(1f), 1e-5f);
            Assert.AreEqual(0f, CameraFeelRules.ShakeEnvelope(2f), 1e-5f);
            Assert.AreEqual(0.25f, CameraFeelRules.ShakeEnvelope(0.5f), 1e-5f);
        }

        [Test]
        public void ShakeOffset2D_ZeroAtStartAndEnd()
        {
            Assert.AreEqual(Vector2.zero, CameraFeelRules.ShakeOffset2D(0f, 0.3f, 0.35f, 18f, 0.7f));
            Assert.AreEqual(Vector2.zero, CameraFeelRules.ShakeOffset2D(0.3f, 0.3f, 0.35f, 18f, 0.7f));
            Assert.AreEqual(Vector2.zero, CameraFeelRules.ShakeOffset2D(0.5f, 0.3f, 0.35f, 18f, 0.7f));
            Assert.AreEqual(Vector2.zero, CameraFeelRules.ShakeOffset2D(0.1f, 0.3f, 0f, 18f, 0.7f));
        }

        [Test]
        public void ShakeOffset2D_PerAxisBoundedByAmplitude()
        {
            const float amplitude = 0.35f;
            for (int i = 1; i < 30; i++)
            {
                float elapsed = 0.3f * i / 30f;
                Vector2 offset = CameraFeelRules.ShakeOffset2D(elapsed, 0.3f, amplitude, 18f, 1.234f);
                Assert.LessOrEqual(Mathf.Abs(offset.x), amplitude + 1e-5f);
                Assert.LessOrEqual(Mathf.Abs(offset.y), amplitude + 1e-5f);
            }
        }

        [Test]
        public void ShakeOffset2D_IsDeterministic()
        {
            Vector2 a = CameraFeelRules.ShakeOffset2D(0.123f, 0.3f, 0.35f, 18f, 0.5f);
            Vector2 b = CameraFeelRules.ShakeOffset2D(0.123f, 0.3f, 0.35f, 18f, 0.5f);
            Assert.AreEqual(a, b);
        }

        [Test]
        public void ShakeRoll_BoundedAndZeroAtEnds()
        {
            Assert.AreEqual(0f, CameraFeelRules.ShakeRoll(0f, 0.3f, 1.2f, 18f, 0.4f), 1e-5f);
            Assert.AreEqual(0f, CameraFeelRules.ShakeRoll(0.3f, 0.3f, 1.2f, 18f, 0.4f), 1e-5f);

            for (int i = 1; i < 30; i++)
            {
                float roll = CameraFeelRules.ShakeRoll(0.3f * i / 30f, 0.3f, 1.2f, 18f, 0.4f);
                Assert.LessOrEqual(Mathf.Abs(roll), 1.2f + 1e-5f);
            }
        }

        [Test]
        public void ShouldReplaceShake_OnlyStrongerWins()
        {
            Assert.IsTrue(CameraFeelRules.ShouldReplaceShake(0.1f, 0.2f));
            Assert.IsFalse(CameraFeelRules.ShouldReplaceShake(0.2f, 0.1f));
            Assert.IsFalse(CameraFeelRules.ShouldReplaceShake(0.2f, 0.2f), "等强不替换，避免 AoE 连抖");
        }

        // ------------------------------------------------------------------
        // 聚焦缓动 / FOV
        // ------------------------------------------------------------------

        [Test]
        public void FocusLerpPerSecond_MatchesNinetyPercentInDuration()
        {
            const float duration = 0.4f;   // 原版 10 帧 @25fps
            float k = CameraFeelRules.FocusLerpPerSecond(duration);
            float alpha = CameraFeelRules.ApproachAlpha(k, duration);
            Assert.AreEqual(CameraFeelRules.FocusTargetFraction, alpha, 1e-4f);
        }

        [Test]
        public void FocusLerpPerSecond_ZeroDuration_IsZero()
        {
            Assert.AreEqual(0f, CameraFeelRules.FocusLerpPerSecond(0f), 1e-6f);
        }

        [Test]
        public void ApproachAlpha_ZeroDtOrRate_IsZero()
        {
            Assert.AreEqual(0f, CameraFeelRules.ApproachAlpha(6f, 0f), 1e-6f);
            Assert.AreEqual(0f, CameraFeelRules.ApproachAlpha(0f, 0.016f), 1e-6f);
        }

        [Test]
        public void PushInFov_ReturnsBaseAtEnds_PeaksInMiddle()
        {
            const float baseFov = 60f;
            const float peak = 1.5f;
            const float duration = 0.3f;

            Assert.AreEqual(baseFov, CameraFeelRules.PushInFov(baseFov, peak, 0f, duration), 1e-5f);
            Assert.AreEqual(baseFov, CameraFeelRules.PushInFov(baseFov, peak, duration, duration), 1e-5f);
            Assert.AreEqual(baseFov - peak,
                CameraFeelRules.PushInFov(baseFov, peak, duration * 0.5f, duration), 1e-4f);
        }

        [Test]
        public void PushInFov_ZeroParameters_IsNoOp()
        {
            Assert.AreEqual(60f, CameraFeelRules.PushInFov(60f, 0f, 0.1f, 0.3f), 1e-6f);
            Assert.AreEqual(60f, CameraFeelRules.PushInFov(60f, 1.5f, 0.1f, 0f), 1e-6f);
        }

        // ------------------------------------------------------------------
        // 落水下压
        // ------------------------------------------------------------------

        [Test]
        public void DrownDipOffset_StartsAtNegativePeak_EndsAtZero()
        {
            Assert.AreEqual(-0.45f, CameraFeelRules.DrownDipOffset(0f, 0.5f, 0.45f), 1e-5f);
            Assert.AreEqual(0f, CameraFeelRules.DrownDipOffset(0.5f, 0.5f, 0.45f), 1e-6f);
            Assert.AreEqual(0f, CameraFeelRules.DrownDipOffset(0.6f, 0.5f, 0.45f), 1e-6f);
        }

        [Test]
        public void DrownDipOffset_MonotonicallyRecoversToZero()
        {
            float previous = float.MinValue;
            for (int i = 0; i <= 10; i++)
            {
                float dip = CameraFeelRules.DrownDipOffset(0.5f * i / 10f, 0.5f, 0.45f);
                Assert.GreaterOrEqual(dip, previous - 1e-6f, "下压应单调回到 0");
                previous = dip;
            }
        }

        // ------------------------------------------------------------------
        // 跟随状态机
        // ------------------------------------------------------------------

        static CameraFeelTimings Timings => new CameraFeelTimings(2.5f, 0.35f, 0.35f);

        [Test]
        public void Follow_None_ShotFired_EntersFollow()
        {
            Assert.AreEqual(CameraFollowState.FollowProjectile,
                CameraFeelRules.Advance(CameraFollowState.None, CameraFollowTrigger.ShotFired,
                    targetActive: true, elapsedInState: 0f, timings: Timings));
        }

        [Test]
        public void Follow_None_Detonated_EntersHold()
        {
            Assert.AreEqual(CameraFollowState.DetonationHold,
                CameraFeelRules.Advance(CameraFollowState.None, CameraFollowTrigger.Detonated,
                    targetActive: false, elapsedInState: 0f, timings: Timings));
        }

        [Test]
        public void Follow_Projectile_Detonated_EntersHold()
        {
            Assert.AreEqual(CameraFollowState.DetonationHold,
                CameraFeelRules.Advance(CameraFollowState.FollowProjectile, CameraFollowTrigger.Detonated,
                    targetActive: true, elapsedInState: 0.1f, timings: Timings));
        }

        [Test]
        public void Follow_Projectile_TargetLost_ReturnsToFocus()
        {
            Assert.AreEqual(CameraFollowState.ReturnToFocus,
                CameraFeelRules.Advance(CameraFollowState.FollowProjectile, CameraFollowTrigger.TargetLost,
                    targetActive: true, elapsedInState: 0.1f, timings: Timings));
        }

        [Test]
        public void Follow_Projectile_TargetStops_ReturnsToFocus()
        {
            Assert.AreEqual(CameraFollowState.ReturnToFocus,
                CameraFeelRules.Advance(CameraFollowState.FollowProjectile, CameraFollowTrigger.None,
                    targetActive: false, elapsedInState: 0.1f, timings: Timings));
        }

        [Test]
        public void Follow_Projectile_Timeout_ReturnsToFocus()
        {
            Assert.AreEqual(CameraFollowState.ReturnToFocus,
                CameraFeelRules.Advance(CameraFollowState.FollowProjectile, CameraFollowTrigger.None,
                    targetActive: true, elapsedInState: 2.5f, timings: Timings));
        }

        [Test]
        public void Follow_Projectile_StillActive_StaysFollowing()
        {
            Assert.AreEqual(CameraFollowState.FollowProjectile,
                CameraFeelRules.Advance(CameraFollowState.FollowProjectile, CameraFollowTrigger.None,
                    targetActive: true, elapsedInState: 0.5f, timings: Timings));
        }

        [Test]
        public void Follow_SlowCaptureDoesNotSpendFlightBudgetBeforeActualContact()
        {
            // Uncut L8 counterexample: 24fps simulation and slow per-frame PNG writes.
            // The blue projectile is still in motion through ~1.4 game seconds.
            var state = CameraFollowState.FollowProjectile;
            float elapsed = 0f;
            for (int i = 0; i < 34; i++)
            {
                elapsed += CameraFeelRules.FollowSecondsThisStep(state, .12f, 1f / 24f);
                state = CameraFeelRules.Advance(state, CameraFollowTrigger.None, true, elapsed, Timings);
                Assert.That(state, Is.EqualTo(CameraFollowState.FollowProjectile),
                    "写盘墙钟超过预算不能让镜头抛下尚在真实运动的弹体");
            }
            Assert.That(elapsed, Is.EqualTo(34f / 24f).Within(.001f));
            Assert.That(CameraFeelRules.Advance(state, CameraFollowTrigger.Detonated, false, elapsed, Timings),
                Is.EqualTo(CameraFollowState.DetonationHold));
            Assert.That(CameraFeelRules.Advance(state, CameraFollowTrigger.TargetLost, false, elapsed, Timings),
                Is.EqualTo(CameraFollowState.ReturnToFocus), "真实落水或销毁仍立即释放弹体");
        }

        [Test]
        public void Follow_TrueFlightHasABoundButActionTailsUseWallTime()
        {
            const CameraFollowState flight = CameraFollowState.FollowProjectile;
            const CameraFollowState hold = CameraFollowState.DetonationHold;
            const CameraFollowState home = CameraFollowState.ReturnToFocus;
            // Production hitstop at .15 cannot drain a flight by the unscaled amount.
            Assert.That(CameraFeelRules.FollowSecondsThisStep(flight, .04f, .006f), Is.EqualTo(.006f));
            float actualExpiry = 2.49f + CameraFeelRules.FollowSecondsThisStep(flight, .08f, .02f);
            Assert.That(CameraFeelRules.Advance(flight, CameraFollowTrigger.None, true, actualExpiry, Timings),
                Is.EqualTo(home), "真实超时仍受上限约束");
            Assert.That(CameraFeelRules.FollowSecondsThisStep(hold, .08f, .012f), Is.EqualTo(.08f));
            Assert.That(CameraFeelRules.FollowSecondsThisStep(home, .08f, .012f), Is.EqualTo(.08f));
        }

        [Test]
        public void PlayerHandoff_StalledFrameCannotConsumeAWholeReturnFromWater()
        {
            // 千嶂飞练 R83 的同一焦距、同一方向，水花段到可操作红棋相差约 33m。
            Vector3 splash = new Vector3(98.69f, 15.31f, 49.49f);
            Vector3 pawn = new Vector3(67.12f, 21.27f, 42.37f);
            var move = new CameraFeelRules.PlayerHandoffMove(splash, pawn, 1.2f);
            const float stall = .28f;
            Assert.That(CameraFeelRules.ApproachAlpha(6f * 2.08f, stall), Is.GreaterThan(.96f),
                "对照是以前生产拍法，写盘慢时确实吃掉几乎整段");
            float distance = Vector3.Distance(splash, pawn);
            float previous = 0f;
            int frames = 0;
            while (move.IsActive && frames < 16)
            {
                Vector3 shown = move.Advance(stall);
                float u = Vector3.Distance(splash, shown) / distance;
                Assert.That(u, Is.GreaterThan(previous));
                Assert.That(u - previous, Is.LessThan(.15f), $"不能吞掉有意义的过渡画幅，第 {frames} 帧");
                previous = u;
                frames++;
            }
            Assert.That(move.IsActive, Is.False, "真正卡帧也不应再把人留在水面");
            Assert.That(previous, Is.EqualTo(1f).Within(.0001f));
        }

        [Test]
        public void PlayerHandoff_MatchesGameProgressAtTwoFrameRatesAndPauses()
        {
            Vector3 pawn = Vector3.right * 32f;
            var normal = new CameraFeelRules.PlayerHandoffMove(Vector3.zero, pawn, 1f);
            var recorded = new CameraFeelRules.PlayerHandoffMove(Vector3.zero, pawn, 1f);
            Vector3 a = default, b = default;
            for (int i = 0; i < 12; i++) a = normal.Advance(1f / 48f);
            for (int i = 0; i < 6; i++) b = recorded.Advance(1f / 24f);
            Assert.That(Vector3.Distance(a, b), Is.LessThan(.001f));
            Assert.That(Vector3.Distance(b, recorded.Advance(0f)), Is.LessThan(.001f));
        }

        [Test]
        public void Follow_Hold_BeforeAndAfterThreshold()
        {
            Assert.AreEqual(CameraFollowState.DetonationHold,
                CameraFeelRules.Advance(CameraFollowState.DetonationHold, CameraFollowTrigger.None,
                    targetActive: false, elapsedInState: 0.2f, timings: Timings));

            Assert.AreEqual(CameraFollowState.ReturnToFocus,
                CameraFeelRules.Advance(CameraFollowState.DetonationHold, CameraFollowTrigger.None,
                    targetActive: false, elapsedInState: 0.35f, timings: Timings));
        }

        [Test]
        public void Follow_ReturnToFocus_AfterDuration_BecomesNone()
        {
            Assert.AreEqual(CameraFollowState.ReturnToFocus,
                CameraFeelRules.Advance(CameraFollowState.ReturnToFocus, CameraFollowTrigger.None,
                    targetActive: false, elapsedInState: 0.1f, timings: Timings));

            Assert.AreEqual(CameraFollowState.None,
                CameraFeelRules.Advance(CameraFollowState.ReturnToFocus, CameraFollowTrigger.None,
                    targetActive: false, elapsedInState: 0.35f, timings: Timings));
        }

        [Test]
        public void Follow_TriggerSet_HasNoAutoFocusSource()
        {
            // 自动聚焦（回合开始 / 点选单位）已删除：「居中」是显式请求且不打断跟随演出，
            // 跟随状态机的触发源只剩弹体/被抛角色自身生命周期。
            Assert.IsFalse(System.Enum.IsDefined(typeof(CameraFollowTrigger), 4),
                "CameraFollowTrigger 不应再有外部聚焦触发源");
        }

        [Test]
        public void Follow_DefaultTimings_ArePositiveAndOrdered()
        {
            CameraFeelTimings timings = CameraFeelRules.DefaultFollowTimings;
            Assert.Greater(timings.FollowTimeoutSeconds, 0f);
            Assert.Greater(timings.DetonationHoldSeconds, 0f);
            Assert.Greater(timings.ReturnSeconds, 0f);
            Assert.Greater(timings.FollowTimeoutSeconds, timings.ReturnSeconds);
        }

        // ------------------------------------------------------------------
        // 顿帧安全上限
        // ------------------------------------------------------------------

        [Test]
        public void HitStop_MaxDuration_IsTwoFramesAt25Fps()
        {
            Assert.AreEqual(2f * LevelGeometry.FrameSeconds, CameraFeelRules.MaxHitStopSeconds, 1e-6f);
            Assert.AreEqual(0.08f, CameraFeelRules.MaxHitStopSeconds, 1e-6f);
        }

        [Test]
        public void HitStop_ClampDuration()
        {
            Assert.AreEqual(0f, CameraFeelRules.ClampHitStopDuration(-1f), 1e-6f);
            Assert.AreEqual(0.05f, CameraFeelRules.ClampHitStopDuration(0.05f), 1e-6f);
            Assert.AreEqual(CameraFeelRules.MaxHitStopSeconds, CameraFeelRules.ClampHitStopDuration(10f), 1e-6f);
        }

        [Test]
        public void HitStop_ClampTimeScale_KeepsStrictlyPositive()
        {
            Assert.AreEqual(CameraFeelRules.MinHitStopTimeScale,
                CameraFeelRules.ClampHitStopTimeScale(0.0001f), 1e-6f);
            Assert.AreEqual(0.5f, CameraFeelRules.ClampHitStopTimeScale(0.5f), 1e-6f);
            Assert.AreEqual(1f, CameraFeelRules.ClampHitStopTimeScale(5f), 1e-6f);
        }

        [Test]
        public void HitStop_MinTimeScale_IsStrictlyPositive()
        {
            // 必须 > 0：timeScale=0 会让物理停步、IsAnythingActive 恒真 → 回合推进死锁。
            Assert.Greater(CameraFeelRules.MinHitStopTimeScale, 0f);
        }

        [Test]
        public void HitStop_DurationFromFrames_ClampedAtTwoFrames()
        {
            Assert.AreEqual(0f, CameraFeelRules.HitStopDurationFromFrames(0), 1e-6f);
            Assert.AreEqual(LevelGeometry.FrameSeconds, CameraFeelRules.HitStopDurationFromFrames(1), 1e-6f);
            Assert.AreEqual(CameraFeelRules.MaxHitStopSeconds, CameraFeelRules.HitStopDurationFromFrames(2), 1e-6f);
            Assert.AreEqual(CameraFeelRules.MaxHitStopSeconds, CameraFeelRules.HitStopDurationFromFrames(99), 1e-6f);
        }

        [Test]
        public void HitStop_SafetyCheck()
        {
            Assert.IsTrue(CameraFeelRules.IsHitStopSafe(
                CameraFeelRules.MaxHitStopSeconds, CameraFeelRules.MinHitStopTimeScale));
            Assert.IsFalse(CameraFeelRules.IsHitStopSafe(
                CameraFeelRules.MaxHitStopSeconds + 0.01f, CameraFeelRules.MinHitStopTimeScale));
            Assert.IsFalse(CameraFeelRules.IsHitStopSafe(0.05f, CameraFeelRules.MinHitStopTimeScale - 0.01f));
            Assert.IsFalse(CameraFeelRules.IsHitStopSafe(-0.01f, 0.5f));
        }

        [Test]
        public void HitStop_ShouldApply_RespectsMatchOverAndTimeScaleOwner()
        {
            Assert.IsTrue(CameraFeelRules.ShouldApplyHitStop(false, false, 1f));
            Assert.IsFalse(CameraFeelRules.ShouldApplyHitStop(true, false, 1f), "对局结束不顿帧");
            Assert.IsFalse(CameraFeelRules.ShouldApplyHitStop(false, true, 1f), "场景过渡不顿帧");
            Assert.IsFalse(CameraFeelRules.ShouldApplyHitStop(false, false, 0.5f), "timeScale 已被他人接管时不抢");
        }

        // ------------------------------------------------------------------
        // 默认机位档位（等距像素卡通 · 正交口径：
        //   正交投影 + 整数 OrthoSize + 俯角统一 30°；两档取景制下
        //   近景 = 基准档、远景 = 全景档，Tab/滚轮切换）。
        //   这些是 CameraFraming 的 public const 常量/纯函数，无需实例化 MonoBehaviour。
        // ------------------------------------------------------------------

        [Test]
        public void CloseUpPreset_IsFramingLogicOnly()
        {
            // CloseUpOrthoSize 保留为取景/逻辑量（数值不动）；实际渲染可见高度以 rig 为准：
            // 960×540 画布 × 1/36 米 = 15 米（正交半高 7.5）。
            Assert.AreEqual(11.25f, CameraFraming.CloseUpOrthoSize, 1e-3f, "取景/逻辑档数值不动");
            Assert.AreEqual(22.5f, CameraFraming.CloseUpOrthoSize * 2f, 1e-4f, "逻辑可见高度 = 2 × OrthoSize");
            Assert.AreEqual(1f / 36f, PixelScaleContract.ArtPixelMeters, 1e-7f,
                "渲染真值：每艺术像素 1/36 米");
            Assert.AreEqual(15f, PixelScaleContract.VisibleMetersForCanvas(540), 1e-5f,
                "2× 画布 540 行 = 可见 15 米（不是逻辑量的 22.5 米）");
        }

        [Test]
        public void OrthographicPreset_UsesFixed30DegreesAndBakingDistance()
        {
            // 等距轴测：俯角锁 30°（不随档位插值，方位角另由右键环绕自由旋转）；
            // 机位距离恒 30（只定机位，不表达视野）；
            // 全场档 size 17 = 距离 30 + FOV 60 → 等效半高 30×tan30° ≈ 17.3 取整。
            // 【俯角口径】游戏内俯角 = 出图俯角 30°（sin=0.5 → 规则像素阶梯）；真等距 35.264° 不采用。
            Assert.AreEqual(30f, CameraFraming.BasePitchDegrees, 1e-3f);
            Assert.AreEqual(30f, CameraFraming.BaseDistance, 1e-4f);
            Assert.AreEqual(17, CameraFraming.FullFieldOrthoSize);
        }

        [Test]
        public void PanoramaOrthoSizeForSpan_ClampsPerM4Contract()
        {
            // 【禁多镜头距离】全景档与近景档合一——
            // 任何跨度都返回恒定档，不随 span 变化。恒定值 = 基准档 CloseUpOrthoSize
            // 11.25（可见 22.5 m）取整 → 11。
            Assert.AreEqual(11, CameraFraming.PanoramaOrthoSizeForSpan(100f));
            Assert.AreEqual(11, CameraFraming.PanoramaOrthoSizeForSpan(50f));
            Assert.AreEqual(11, CameraFraming.PanoramaOrthoSizeForSpan(300f));
            Assert.AreEqual(CameraFraming.PanoramaOrthoSizeForSpan(
                CameraFraming.DefaultWorldSpan), 11, "默认跨度也 = 恒定档");
        }

        // ------------------------------------------------------------------
        // 手感：弹体追焦
        // ------------------------------------------------------------------

        [Test]
        public void ProjectileFollowFocusScale_IsSubUnitDecelerator()
        {
            Assert.That(CameraFeelRules.ProjectileFollowFocusScale,
                Is.InRange(0f, 1f), "追焦平滑缩放应是减速因子");
            Assert.Less(CameraFeelRules.ProjectileFollowFocusScale, 1f, "追焦要比回焦更慢（迟滞感）");
        }

        [Test]
        public void OffsetDirectionForPitch_RoundTripsThroughPitchOf()
        {
            // 烘焙机位：offset 三分量中水平两分量等分（方位 45°）、竖直分量 sinθ；
            // 两个 helper 必须互逆（yaw 0 = 等距基准方位 45°）。
            foreach (float pitch in new[] { 30f, 35.264f, 25f, 45f })
            {
                Vector3 dir = CameraFraming.OffsetDirectionForPitch(pitch);
                Assert.AreEqual(1f, dir.magnitude, 1e-4f, "单位方向模长应为 1");
                Assert.AreEqual(dir.z, dir.x, 1e-5f, "真等距：水平分量在 X/Z 上等分（方位 45°）");
                Assert.AreEqual(pitch, CameraFraming.PitchOf(dir), 1e-3f);
            }
        }

        [Test]
        public void LookAtHeight_FollowsUnitHeightAndRatio()
        {
            // lookAt 抬高 = 单位视觉高 × 比例；视觉高 = 两件式常量推导 2.0321
            // （"单位 = 标定人偶体格"，预制体重烘落盘 Visual 补偿）。
            Assert.That(CameraFraming.UnitVisualHeight, Is.EqualTo(2.0321f).Within(1e-4f),
                "单位视觉总高应 = 2.0321（身体 1.3215 + 头心 1.7321 + 头半径 0.3）");
            Assert.That(CameraFraming.LookAtHeightRatio, Is.InRange(0.6f, 0.7f),
                "lookAt 抬高比例应在 0.6–0.7");
            Assert.That(CameraFraming.LookAtHeight,
                Is.EqualTo(2.0321f * 0.65f).Within(1e-4f), "lookAt 抬高 ≈ 1.32");
        }
    }
}
