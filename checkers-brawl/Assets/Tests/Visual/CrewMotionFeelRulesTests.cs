using NUnit.Framework;
using UnityEngine;

namespace CheckersBrawl.Visual.Tests
{
    /// <summary>
    /// <see cref="CrewMotionFeelRules"/> 纯 C# 规则单元测试（无 Unity 实例化依赖，可无头跑）：
    /// 校验体积守恒软体形变、头球补偿缩放、跨帧率弹簧稳定性、跳跃弧线姿态、质心翻滚补偿
    /// 与「被炸倒 → 一个猛子弹起」三段动作曲线。
    /// </summary>
    [TestFixture]
    public class CrewMotionFeelRulesTests
    {
        const float Epsilon = 1e-4f;

        [Test]
        public void VolumePreservingScale_KeepsVolumeConstantAndClampsBounds()
        {
            float[] samples = { 0.7f, 0.85f, 1.0f, 1.15f, 1.3f };
            for (int i = 0; i < samples.Length; i++)
            {
                Vector3 s = CrewMotionFeelRules.VolumePreservingScale(samples[i]);
                float volume = s.x * s.y * s.z;
                Assert.That(volume, Is.EqualTo(1f).Within(1e-3f), $"scaleY={samples[i]} 体积应守恒");
                Assert.AreEqual(s.x, s.z, Epsilon, "XZ 应各向同性");
            }

            Vector3 clampedLow = CrewMotionFeelRules.VolumePreservingScale(0.1f);
            Assert.AreEqual(CrewMotionFeelRules.MinScaleY, clampedLow.y, Epsilon, "下限钳位");

            Vector3 clampedHigh = CrewMotionFeelRules.VolumePreservingScale(5.0f);
            Assert.AreEqual(CrewMotionFeelRules.MaxScaleY, clampedHigh.y, Epsilon, "上限钳位");
        }

        [Test]
        public void CompensatedHeadScale_ReducesDeformationWhileKeepingSoftFollow()
        {
            Vector3 torso = CrewMotionFeelRules.VolumePreservingScale(0.75f);
            Vector3 headLocal = CrewMotionFeelRules.CompensatedHeadScale(torso);
            Vector3 headNet = Vector3.Scale(torso, headLocal);

            // 合成后球头应介于 1.0（完全刚体）与躯干缩放（完全扁平）之间。
            Assert.That(headNet.y, Is.GreaterThan(torso.y).And.LessThan(1f), "球头纵向压扁幅度应温和于躯干");
            Assert.That(headNet.x, Is.LessThan(torso.x).And.GreaterThan(1f), "球头横向外扩幅度应温和于躯干");
        }

        [Test]
        public void StepSpring_ConvergesToTargetAcrossFrameRates()
        {
            float val60 = 0.72f, vel60 = -3.0f;
            float val144 = 0.72f, vel144 = -3.0f;

            // 模拟 0.6s：欠阻尼弹簧应在不同刷新率下收敛到同一目标且无发散。
            for (int i = 0; i < 36; i++)
                CrewMotionFeelRules.StepSpring(ref val60, ref vel60, 1f,
                    CrewMotionFeelRules.SquashSpringOmega, CrewMotionFeelRules.SquashSpringDampingRatio, 1f / 60f);

            for (int i = 0; i < 86; i++)
                CrewMotionFeelRules.StepSpring(ref val144, ref vel144, 1f,
                    CrewMotionFeelRules.SquashSpringOmega, CrewMotionFeelRules.SquashSpringDampingRatio, 1f / 144f);

            Assert.That(val60, Is.EqualTo(1f).Within(0.02f), "60fps 下应收敛至目标");
            Assert.That(val144, Is.EqualTo(1f).Within(0.02f), "144fps 下应收敛至目标");
            Assert.That(Mathf.Abs(val60 - val144), Is.LessThan(0.02f), "60fps 与 144fps 收敛一致");
        }

        [Test]
        public void JumpAir_StretchesAtHighVerticalSpeedAndRelaxesAtApex()
        {
            float ascentStretch = CrewMotionFeelRules.JumpAirTargetScaleY(11f, 8f);
            float apexStretch = CrewMotionFeelRules.JumpAirTargetScaleY(0f, 8f);
            float descentStretch = CrewMotionFeelRules.JumpAirTargetScaleY(-11f, 8f);

            Assert.That(ascentStretch, Is.GreaterThan(apexStretch), "上升高速期应比弧顶更舒展拉长");
            Assert.That(descentStretch, Is.GreaterThan(apexStretch), "下落高速期应比弧顶更拉长");

            float apexPitch = CrewMotionFeelRules.JumpAirPitchDegrees(0f, 8f);
            float ascentPitch = CrewMotionFeelRules.JumpAirPitchDegrees(10f, 8f);
            float descentPitch = CrewMotionFeelRules.JumpAirPitchDegrees(-10f, 8f);

            Assert.That(apexPitch, Is.EqualTo(0f).Within(Epsilon), "弧顶俯仰角应平滑归零");
            Assert.That(ascentPitch, Is.GreaterThan(5f), "上升期应前冲倾斜");
            Assert.That(descentPitch, Is.GreaterThan(5f), "下落期应前倾准备着陆");
        }

        [Test]
        public void LandSquashImpulse_ScalesWithImpactSpeed()
        {
            CrewMotionFeelRules.ComputeLandSquashImpulse(0.1f, out float tinyScale, out float tinyVel);
            Assert.AreEqual(1f, tinyScale, Epsilon, "微小触地不压扁");
            Assert.AreEqual(0f, tinyVel, Epsilon);

            CrewMotionFeelRules.ComputeLandSquashImpulse(12f, out float heavyScale, out float heavyVel);
            Assert.That(heavyScale, Is.LessThan(0.8f), "高速落地应明显压扁");
            Assert.That(heavyVel, Is.LessThan(-2f), "高速落地应有向下压缩初速");
        }

        [Test]
        public void CenterPivotOffset_KeepsBodyCenterStationaryDuringRotation()
        {
            Vector3 center = new Vector3(0f, CrewMotionFeelRules.BodyCenterHeight, 0f);
            Quaternion rot = Quaternion.Euler(90f, 35f, 0f);
            Vector3 offset = CrewMotionFeelRules.CenterPivotOffset(rot);

            // 质心经旋转再加补偿位移后应留在原位。
            Vector3 transformedCenter = offset + rot * center;
            Assert.That(Vector3.Distance(center, transformedCenter), Is.LessThan(1e-4f),
                "绕质心翻滚补偿应使质心位置不变");
        }

        [Test]
        public void BlastKnockback_ThresholdAndSpinCap()
        {
            Assert.IsFalse(CrewMotionFeelRules.ShouldTriggerBlastKnockback(new Vector3(0.5f, 0.5f, 0f)));
            Assert.IsTrue(CrewMotionFeelRules.ShouldTriggerBlastKnockback(new Vector3(5f, 4f, 0f)));

            float capped = CrewMotionFeelRules.KnockbackSpinDegreesPerSecond(50f);
            Assert.AreEqual(CrewMotionFeelRules.KnockbackMaxSpinDegreesPerSecond, capped, Epsilon,
                "高速爆炸翻滚角速度应封顶防残影");
        }

        [Test]
        public void UprightLaunchStaysVertical_LateralStaggerNeverReadsAsExit()
        {
            Assert.AreEqual(0, CrewMotionFeelRules.StaggerWeight(new Vector3(0, 20, 0)));
            Assert.Less(CrewMotionFeelRules.LandingTilt(0), 8);
            Assert.Greater(CrewMotionFeelRules.StaggerWeight(new Vector3(6, 0, 2)),
                CrewMotionFeelRules.StaggerWeight(new Vector3(3, 0, 1)));
            float cap = CrewMotionFeelRules.LandingTilt(CrewMotionFeelRules.StaggerWeight(new Vector3(45, 0, 0)));
            Assert.LessOrEqual(cap, 50, "非致死只承力，不和死亡的放平动作共用轮廓");
            Assert.Less(CrewMotionFeelRules.KnockedDownHoldSeconds + CrewMotionFeelRules.BounceUpDuration, .45f);
        }

        [Test]
        public void BounceUpPose_AnticipatesThenHopsAndLandsUpright()
        {
            float startTilt = CrewMotionFeelRules.KnockedDownTiltDegrees;

            // 1) 蓄力阶段（15%）：仍贴地并压扁蓄力。
            CrewMotionFeelRules.SampleBounceUpPose(
                CrewMotionFeelRules.BounceUpDuration * 0.15f,
                startTilt,
                out float antTilt,
                out _,
                out float antScale);
            Assert.That(antTilt, Is.GreaterThanOrEqualTo(startTilt), "蓄力阶段倾角贴地蓄势");
            Assert.That(antScale, Is.LessThan(0.95f), "蓄力阶段应纵向压扁");

            // 2) 腾空回正中段（47%）：明显跳离地面并拉长。
            CrewMotionFeelRules.SampleBounceUpPose(
                CrewMotionFeelRules.BounceUpDuration * 0.47f,
                startTilt,
                out float midTilt,
                out float midHop,
                out float midScale);
            Assert.That(midHop, Is.GreaterThan(0.3f), "猛子弹起中段应腾空跃起");
            Assert.That(midTilt, Is.LessThan(startTilt * 0.35f), "腾空过程应迅速回正");
            Assert.That(midScale, Is.GreaterThan(1.05f), "腾空过程应纵向拉伸");

            // 3) 收尾终点（100%）：回到直立、贴地、缩放复原。
            CrewMotionFeelRules.SampleBounceUpPose(
                CrewMotionFeelRules.BounceUpDuration,
                startTilt,
                out float endTilt,
                out float endHop,
                out float endScale);
            Assert.That(endTilt, Is.EqualTo(0f).Within(0.05f), "弹起结束应完全直立");
            Assert.That(endHop, Is.EqualTo(0f).Within(Epsilon), "弹起结束应落回地面");
            Assert.That(endScale, Is.EqualTo(1f).Within(0.05f), "弹起结束缩放应回归 1");
        }

        [Test]
        public void NewVisualStates_HavePositiveDurationsForTimedStates()
        {
            Assert.That(CrewAnimationRules.Duration(CrewVisualState.JumpLand), Is.GreaterThan(0f));
            Assert.That(CrewAnimationRules.Duration(CrewVisualState.KnockedDown), Is.GreaterThan(0f));
            Assert.That(CrewAnimationRules.Duration(CrewVisualState.BounceUp), Is.GreaterThan(0f));
            Assert.AreEqual(0f, CrewAnimationRules.Duration(CrewVisualState.JumpAir), Epsilon, "空中跳跃非固定时长");
            Assert.AreEqual(0f, CrewAnimationRules.Duration(CrewVisualState.KnockbackAir), Epsilon, "被炸空中非固定时长");
        }
    }
}
