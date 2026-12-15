using System;

namespace CheckersBrawl.Audio
{
    /// <summary>
    /// 主总线限幅器（纯 C#，可无头测试）：超过上限时瞬时压低增益，输入回落后按释放时间线性恢复。
    ///
    /// 【为什么是纯规则】Unity 的 <c>AudioSource</c> 没有逐采样限幅入口；把「上限 + 释放」
    /// 抽象成独立状态机后，可以在无头验证台精确断言上限绝不越界、释放曲线单调恢复，
    /// MonoBehaviour 胶水层只负责把返回值写回 <c>AudioSource.volume</c>。
    ///
    /// 【口径】<see cref="Process"/> 传入期望线性电平，返回限幅后的电平（恒 ≤ <see cref="Ceiling"/>）。
    /// 超过上限时增益瞬时落到 <c>Ceiling / requestedLevel</c>；低于上限后增益按
    /// <see cref="ReleaseSeconds"/> 线性回到 1。<see cref="CurrentGain"/> 供循环/音乐层跟随主总线衰减。
    ///
    /// 数值（上限 0.95、释放 0.25 s）为 **AI 提案/待定**，需人耳验收。
    /// </summary>
    public sealed class AudioLimiter
    {
        /// <summary>默认输出上限（线性，提案/待定）。</summary>
        public const float DefaultCeiling = 0.95f;

        /// <summary>默认释放时间（秒，提案/待定）。</summary>
        public const double DefaultReleaseSeconds = 0.25d;

        readonly float _ceiling;
        readonly double _releaseSeconds;

        float _gain = 1f;
        float _releaseStartGain = 1f;
        double _releaseStartTime;
        bool _recovering;

        public AudioLimiter(
            float ceiling = DefaultCeiling,
            double releaseSeconds = DefaultReleaseSeconds)
        {
            if (ceiling < 0f) ceiling = 0f;
            if (ceiling > 1f) ceiling = 1f;
            _ceiling = ceiling;
            _releaseSeconds = releaseSeconds < 0d ? 0d : releaseSeconds;
        }

        /// <summary>输出上限（线性）。</summary>
        public float Ceiling => _ceiling;

        /// <summary>释放时间（秒）。</summary>
        public double ReleaseSeconds => _releaseSeconds;

        /// <summary>当前限幅增益（1 = 未压缩）。</summary>
        public float CurrentGain => _gain;

        /// <summary>当前是否处于限幅压缩状态。</summary>
        public bool IsReducing => _gain < 1f - 1e-6f;

        /// <summary>
        /// 处理一次期望输出电平并返回限幅后的电平（非负，且 ≤ <see cref="Ceiling"/>）。
        /// 非正/NaN 输入按 0 处理，同时推进释放。
        /// </summary>
        public float Process(float requestedLevel, double nowSeconds)
        {
            Recover(nowSeconds);

            if (!(requestedLevel > 0f))
                return 0f;

            if (float.IsInfinity(requestedLevel))
                requestedLevel = float.MaxValue;

            if (_ceiling <= 0f)
            {
                _gain = 0f;
                return 0f;
            }

            if (requestedLevel * _gain > _ceiling)
            {
                float attackGain = _ceiling / requestedLevel;
                _gain = attackGain;
                _releaseStartGain = attackGain;
                _releaseStartTime = nowSeconds;
                _recovering = attackGain < 1f;
                return _ceiling;
            }

            return requestedLevel * _gain;
        }

        /// <summary>推进到指定时刻并按释放时间恢复增益，返回当前增益（胶水层刷新循环/音乐用）。</summary>
        public float AdvanceTo(double nowSeconds)
        {
            Recover(nowSeconds);
            return _gain;
        }

        /// <summary>清空压缩状态（换局/换场景时调用）。</summary>
        public void Reset()
        {
            _gain = 1f;
            _releaseStartGain = 1f;
            _releaseStartTime = 0d;
            _recovering = false;
        }

        /// <summary>
        /// 按绝对时间从限幅起点线性恢复：多次调用不改变曲线形状，
        /// 满 <see cref="ReleaseSeconds"/> 后增益精确回到 1。
        /// </summary>
        void Recover(double nowSeconds)
        {
            if (!_recovering)
                return;

            if (_releaseSeconds <= 0d)
            {
                _gain = 1f;
                _recovering = false;
                return;
            }

            double elapsed = nowSeconds - _releaseStartTime;
            if (elapsed <= 0d)
            {
                _gain = _releaseStartGain;
                return;
            }

            float t = (float)Math.Min(1d, elapsed / _releaseSeconds);
            _gain = _releaseStartGain + (1f - _releaseStartGain) * t;
            if (t >= 1f)
            {
                _gain = 1f;
                _recovering = false;
            }
        }
    }

    /// <summary>
    /// 闪避规则的静态判定（纯 C#，可无头测试）：哪些音效会触发闪避、哪些总线类别会被压低。
    ///
    /// 【触发清单】高优先级冲击（爆炸）触发闪避；清单集中在此，新增触发源只改一处。
    /// 【受影响类别】只压 Ambient / Music；Sfx（含爆炸本身）与 Master 不参与——
    /// 闪避的目的是让冲击音更清楚，不是把音效一起压小。
    /// </summary>
    public static class AudioDuckRules
    {
        /// <summary>会触发闪避的音效（单源清单，提案/待定）。</summary>
        public static readonly SfxId[] TriggerIds =
        {
            SfxId.Explosion,
        };

        /// <summary>该音效是否触发闪避。</summary>
        public static bool TriggersDuck(SfxId id)
        {
            for (int i = 0; i < TriggerIds.Length; i++)
            {
                if (TriggerIds[i] == id)
                    return true;
            }

            return false;
        }

        /// <summary>该总线类别是否会被闪避压低（只压环境与音乐）。</summary>
        public static bool IsDuckedCategory(AudioCategory category)
        {
            return category == AudioCategory.Ambient || category == AudioCategory.Music;
        }
    }

    /// <summary>
    /// 闪避包络（纯 C#，可无头测试）：触发后立即压低环境/音乐，保持一段时间，再线性释放回 1。
    ///
    /// 【为什么不做成「触发即设 0 再跳回」】硬切会产生音量台阶（可听见的抽吸感）；
    /// 保持 + 线性释放让听感平滑，且规则完全可测：保持期内恒为 <see cref="DuckedGain"/>，
    /// 释放期线性回 1，释放完恒为 1。重复触发会把保持起点后移，避免连续爆炸过早恢复。
    ///
    /// 数值（压低增益 0.45、保持 0.35 s、释放 0.80 s）为 **AI 提案/待定**，需人耳验收。
    /// </summary>
    public sealed class AudioDucker
    {
        /// <summary>闪避期间环境/音乐保留的增益（提案/待定）。</summary>
        public const float DefaultDuckedGain = 0.45f;

        /// <summary>触发后保持压低的时长（秒，提案/待定）。</summary>
        public const double DefaultHoldSeconds = 0.35d;

        /// <summary>保持期结束后的线性释放时长（秒，提案/待定）。</summary>
        public const double DefaultReleaseSeconds = 0.80d;

        readonly float _duckedGain;
        readonly double _holdSeconds;
        readonly double _releaseSeconds;
        double _triggerTime;
        bool _active;

        public AudioDucker(
            float duckedGain = DefaultDuckedGain,
            double holdSeconds = DefaultHoldSeconds,
            double releaseSeconds = DefaultReleaseSeconds)
        {
            if (duckedGain < 0f) duckedGain = 0f;
            if (duckedGain > 1f) duckedGain = 1f;
            _duckedGain = duckedGain;
            _holdSeconds = holdSeconds < 0d ? 0d : holdSeconds;
            _releaseSeconds = releaseSeconds < 0d ? 0d : releaseSeconds;
        }

        /// <summary>闪避期间保留的增益。</summary>
        public float DuckedGain => _duckedGain;

        /// <summary>保持时长（秒）。</summary>
        public double HoldSeconds => _holdSeconds;

        /// <summary>释放时长（秒）。</summary>
        public double ReleaseSeconds => _releaseSeconds;

        /// <summary>触发（或续期）一次闪避。</summary>
        public void Trigger(double nowSeconds)
        {
            if (_active && nowSeconds < _triggerTime)
                return;

            _triggerTime = nowSeconds;
            _active = true;
        }

        /// <summary>
        /// 该类别在指定时刻的闪避增益：不参与闪避的类别恒为 1；
        /// 参与类别在保持期后按释放时长从 <see cref="DuckedGain"/> 线性回到 1。
        /// </summary>
        public float GainFor(AudioCategory category, double nowSeconds)
        {
            if (!AudioDuckRules.IsDuckedCategory(category))
                return 1f;
            if (!_active)
                return 1f;

            double elapsed = nowSeconds - _triggerTime;
            if (elapsed < 0d)
                elapsed = 0d;

            if (elapsed <= _holdSeconds)
                return _duckedGain;

            if (_releaseSeconds <= 0d)
                return 1f;

            double releaseElapsed = elapsed - _holdSeconds;
            if (releaseElapsed >= _releaseSeconds)
                return 1f;

            float t = (float)(releaseElapsed / _releaseSeconds);
            return _duckedGain + (1f - _duckedGain) * t;
        }

        /// <summary>当前是否仍在闪避影响期内。</summary>
        public bool IsDucked(double nowSeconds)
        {
            return GainFor(AudioCategory.Ambient, nowSeconds) < 1f - 1e-6f;
        }

        /// <summary>清空闪避状态（换局/换场景时调用）。</summary>
        public void Reset()
        {
            _active = false;
            _triggerTime = 0d;
        }
    }

    /// <summary>
    /// 总线增益的统一组合规则（纯 C#，可无头测试）：
    /// 最终分类总线增益 = <see cref="VolumeMixer.EffectiveGain"/> × 闪避增益。
    /// 所有播放入口（一次性音效/循环/音乐）都走这一条组合，避免各自只乘分类增益或漏乘闪避。
    /// </summary>
    public static class AudioBusRules
    {
        /// <summary>组合分类总线增益；静音（任一因子为 0）结果为 0。</summary>
        public static float Gain(VolumeMixer mixer, AudioCategory category, AudioDucker ducker, double nowSeconds)
        {
            float gain = mixer != null ? mixer.EffectiveGain(category) : 0f;
            if (gain <= 0f)
                return 0f;

            if (ducker != null)
                gain *= ducker.GainFor(category, nowSeconds);

            return gain < 0f ? 0f : gain;
        }
    }
}
