using NUnit.Framework;
using CheckersBrawl.Audio;
using CheckersBrawl.Battle;
using CheckersBrawl.Data;

namespace CheckersBrawl.Tests.Audio
{
    /// <summary>
    /// 混音总线 / 限幅 / 闪避与新增触发映射的纯逻辑测试（纯 C#，可无头跑）。
    /// </summary>
    public class AudioDynamicsTests
    {
        // ------------------------------------------------------------------
        // 统一总线增益组合（AudioBusRules）
        // ------------------------------------------------------------------

        [Test]
        public void BusGain_CombinesMixerAndDuckAndSilencesWhenMuted()
        {
            var mixer = new VolumeMixer();
            mixer.SetAll(0.8f, 0.9f, 0.6f, 0.7f);
            var ducker = new AudioDucker();
            ducker.Trigger(0d);

            // 闪避只压环境/音乐；音效与总闸不受影响
            Assert.That(AudioBusRules.Gain(mixer, AudioCategory.Sfx, ducker, 0d),
                Is.EqualTo(0.8f * 0.9f).Within(1e-5f));
            Assert.That(AudioBusRules.Gain(mixer, AudioCategory.Ambient, ducker, 0d),
                Is.EqualTo(0.8f * 0.6f * AudioDucker.DefaultDuckedGain).Within(1e-5f));
            Assert.That(AudioBusRules.Gain(mixer, AudioCategory.Music, ducker, 0d),
                Is.EqualTo(0.8f * 0.7f * AudioDucker.DefaultDuckedGain).Within(1e-5f));

            // 静音（分类静音 / Master 静音）在组合层直接归零
            mixer.SetMuted(AudioCategory.Music, true);
            Assert.That(AudioBusRules.Gain(mixer, AudioCategory.Music, ducker, 0d), Is.EqualTo(0f));
            mixer.SetMuted(AudioCategory.Master, true);
            Assert.That(AudioBusRules.Gain(mixer, AudioCategory.Sfx, ducker, 0d), Is.EqualTo(0f));

            // 空混音器按静音处理，不抛异常
            Assert.That(AudioBusRules.Gain(null, AudioCategory.Sfx, ducker, 0d), Is.EqualTo(0f));
        }

        [Test]
        public void BusGain_WithoutDuckerEqualsMixerGain()
        {
            var mixer = new VolumeMixer();
            mixer.SetVolume(AudioCategory.Sfx, 0.5f);
            Assert.That(AudioBusRules.Gain(mixer, AudioCategory.Sfx, null, 5d),
                Is.EqualTo(0.5f).Within(1e-6f));
        }

        // ------------------------------------------------------------------
        // 限幅（AudioLimiter）
        // ------------------------------------------------------------------

        [Test]
        public void Limiter_ClampsToCeilingAndSetsGain()
        {
            var limiter = new AudioLimiter(ceiling: 0.8f, releaseSeconds: 0.5d);

            Assert.That(limiter.Process(0.5f, 0d), Is.EqualTo(0.5f).Within(1e-6f), "上限内不压缩");
            Assert.That(limiter.CurrentGain, Is.EqualTo(1f).Within(1e-6f));

            float limited = limiter.Process(2.0f, 0.1d);
            Assert.That(limited, Is.EqualTo(0.8f).Within(1e-6f), "超上限瞬时压到 ceiling");
            Assert.That(limiter.CurrentGain, Is.EqualTo(0.4f).Within(1e-6f));
            Assert.That(limiter.Process(10f, 0.1d), Is.LessThanOrEqualTo(0.8f + 1e-6f), "任意大输入都不越界");
            Assert.That(limiter.IsReducing, Is.True);
        }

        [Test]
        public void Limiter_RecoversLinearlyOverReleaseSeconds()
        {
            var limiter = new AudioLimiter(ceiling: 0.8f, releaseSeconds: 0.4d);
            limiter.Process(2.0f, 0d); // gain 0.4

            // 半程释放：增益 0.4 → 0.7，输入 0.5 时输出应低于未压缩的 0.5
            float half = limiter.Process(0.5f, 0.2d);
            Assert.That(limiter.CurrentGain, Is.EqualTo(0.7f).Within(1e-5f));
            Assert.That(half, Is.EqualTo(0.35f).Within(1e-5f));

            // 满释放时间后回到 1
            float full = limiter.Process(0.5f, 0.41d);
            Assert.That(limiter.CurrentGain, Is.EqualTo(1f).Within(1e-6f));
            Assert.That(full, Is.EqualTo(0.5f).Within(1e-6f));
            Assert.That(limiter.IsReducing, Is.False);
        }

        [Test]
        public void Limiter_NonPositiveInputRecoversAndResetRestoresUnity()
        {
            var limiter = new AudioLimiter(ceiling: 0.8f, releaseSeconds: 0.4d);
            limiter.Process(2.0f, 0d);
            Assert.That(limiter.Process(0f, 0.4d), Is.EqualTo(0f));
            Assert.That(limiter.CurrentGain, Is.EqualTo(1f).Within(1e-6f));

            limiter.Process(5f, 0.4d);
            limiter.Reset();
            Assert.That(limiter.CurrentGain, Is.EqualTo(1f));
            Assert.That(limiter.Process(0.5f, 100d), Is.EqualTo(0.5f).Within(1e-6f));
        }

        // ------------------------------------------------------------------
        // 闪避（AudioDucker / AudioDuckRules）
        // ------------------------------------------------------------------

        [Test]
        public void DuckRules_OnlyExplosionTriggersAndOnlyAmbientMusicAreDucked()
        {
            Assert.That(AudioDuckRules.TriggersDuck(SfxId.Explosion), Is.True);
            Assert.That(AudioDuckRules.TriggersDuck(SfxId.WoodCrack), Is.False);
            Assert.That(AudioDuckRules.TriggersDuck(SfxId.FleshHit), Is.False);

            Assert.That(AudioDuckRules.IsDuckedCategory(AudioCategory.Ambient), Is.True);
            Assert.That(AudioDuckRules.IsDuckedCategory(AudioCategory.Music), Is.True);
            Assert.That(AudioDuckRules.IsDuckedCategory(AudioCategory.Sfx), Is.False);
            Assert.That(AudioDuckRules.IsDuckedCategory(AudioCategory.Master), Is.False);
        }

        [Test]
        public void Ducker_HoldsThenRecoversLinearly()
        {
            var ducker = new AudioDucker(duckedGain: 0.4f, holdSeconds: 0.2d, releaseSeconds: 0.8d);
            ducker.Trigger(0d);

            Assert.That(ducker.GainFor(AudioCategory.Ambient, 0d), Is.EqualTo(0.4f).Within(1e-6f));
            Assert.That(ducker.GainFor(AudioCategory.Music, 0.19d), Is.EqualTo(0.4f).Within(1e-6f));
            Assert.That(ducker.GainFor(AudioCategory.Sfx, 0d), Is.EqualTo(1f), "音效不被闪避压低");

            // 保持期（0.2 s）结束后的半程释放：0.4 → 0.7
            Assert.That(ducker.GainFor(AudioCategory.Ambient, 0.6d), Is.EqualTo(0.7f).Within(1e-5f));
            Assert.That(ducker.IsDucked(0.6d), Is.True);

            // 释放完成
            Assert.That(ducker.GainFor(AudioCategory.Ambient, 1.01d), Is.EqualTo(1f).Within(1e-6f));
            Assert.That(ducker.IsDucked(1.01d), Is.False);
        }

        [Test]
        public void Ducker_RetriggerExtendsHoldAndResetClears()
        {
            var ducker = new AudioDucker(duckedGain: 0.5f, holdSeconds: 0.2d, releaseSeconds: 0.5d);
            ducker.Trigger(0d);
            ducker.Trigger(0.15d);

            // 第二次触发把保持起点后移到 0.15s → 0.34s 仍在保持期（若未续期，0.34s 已进入释放）
            Assert.That(ducker.GainFor(AudioCategory.Ambient, 0.34d), Is.EqualTo(0.5f).Within(1e-6f));

            ducker.Reset();
            Assert.That(ducker.GainFor(AudioCategory.Ambient, 0.4d), Is.EqualTo(1f));
            Assert.That(ducker.IsDucked(0.4d), Is.False);
        }

        // ------------------------------------------------------------------
        // 新接线音效的触发映射
        // ------------------------------------------------------------------

        [Test]
        public void Mapper_SelectionChangedPlaysUnitSelectOnlyWhenSelected()
        {
            Assert.That(AudioEventMapper.TrySfxForSelectionChanged(
                new SelectionChangedPayload(3, true), out SfxId selected), Is.True);
            Assert.That(selected, Is.EqualTo(SfxId.UnitSelect));

            Assert.That(AudioEventMapper.TrySfxForSelectionChanged(
                new SelectionChangedPayload(3, false), out _), Is.False);
        }

        [Test]
        public void Mapper_OperationChangedPlaysWeaponSwitchOnlyOnWeaponActivation()
        {
            Assert.That(AudioEventMapper.TrySfxForOperationChanged(
                new OperationChangedPayload(1, true, WeaponId.Cannonball, true), out SfxId id), Is.True);
            Assert.That(id, Is.EqualTo(SfxId.WeaponSwitch));

            Assert.That(AudioEventMapper.TrySfxForOperationChanged(
                new OperationChangedPayload(1, true, WeaponId.Cannonball, false), out _), Is.False,
                "结束/取消武器操作不播");
            Assert.That(AudioEventMapper.TrySfxForOperationChanged(
                new OperationChangedPayload(1, false, default, true), out _), Is.False,
                "抛自己不是武器切换");
        }

        [Test]
        public void Mapper_DangerWarningTriggersOnlyOnRisingEdge()
        {
            Assert.That(AudioEventMapper.ShouldTriggerDangerWarning(false, false), Is.False);
            Assert.That(AudioEventMapper.ShouldTriggerDangerWarning(false, true), Is.True);
            Assert.That(AudioEventMapper.ShouldTriggerDangerWarning(true, true), Is.False,
                "持续停在落水落点上不重复刷警笛");
            Assert.That(AudioEventMapper.ShouldTriggerDangerWarning(true, false), Is.False);
        }

        [Test]
        public void Service_SubscribesToSelectionAndOperationChannels()
        {
            var channels = new System.Collections.Generic.HashSet<CheckersBrawl.Events.Event>(
                AudioService.SubscribedChannels());
            Assert.That(channels.Contains(BattleEvents.SelectionChanged), Is.True);
            Assert.That(channels.Contains(BattleEvents.OperationChanged), Is.True);
        }
    }
}
