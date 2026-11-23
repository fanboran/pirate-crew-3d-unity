using UnityEngine;

namespace PirateCrew.Fx
{
    /// <summary>
    /// 伤害跳字的种类（决定曲线组与配色/字号档）。
    /// </summary>
    public enum DamageNumberKind
    {
        /// <summary>普通命中。</summary>
        Normal = 0,

        /// <summary>暴击（更大字号、更强位移、金色）。</summary>
        Crit = 1,
    }

    /// <summary>
    /// 折线曲线的一个关键帧（秒，值）。跳字的四条曲线（大小/水平/垂直/透明度）
    /// 全部由关键帧数组描述——数据化的最小形态，不依赖 <c>AnimationCurve</c> 的原生调用，
    /// 因此可被无头验证台（<c>external/harness</c>）直接测试。
    /// </summary>
    public readonly struct DamageNumberKey
    {
        public readonly float Time;
        public readonly float Value;

        public DamageNumberKey(float time, float value)
        {
            Time = time;
            Value = value;
        }
    }

    /// <summary>
    /// 分段线性曲线（端点外推为端点值）。关键帧按 Time 升序排列，构造时不做排序——
    /// 常量表由本文件内的静态预设保证有序，测试会钉住单调性。
    /// </summary>
    public readonly struct DamageNumberCurve
    {
        readonly DamageNumberKey[] _keys;

        public DamageNumberCurve(params DamageNumberKey[] keys)
        {
            _keys = keys;
        }

        public bool IsEmpty => _keys == null || _keys.Length == 0;

        /// <summary>曲线最后一个关键帧的时间（空曲线为 0）。</summary>
        public float EndTime => IsEmpty ? 0f : _keys[_keys.Length - 1].Time;

        /// <summary>按秒采样：小于首帧取首值、大于末帧取末值，中间线性插值。</summary>
        public float Evaluate(float time)
        {
            if (IsEmpty)
                return 0f;
            if (time <= _keys[0].Time)
                return _keys[0].Value;

            for (int i = 1; i < _keys.Length; i++)
            {
                DamageNumberKey b = _keys[i];
                if (time > b.Time)
                    continue;

                DamageNumberKey a = _keys[i - 1];
                float span = b.Time - a.Time;
                if (span <= 0f)
                    return b.Value;

                float t = (time - a.Time) / span;
                return a.Value + (b.Value - a.Value) * t;
            }

            return _keys[_keys.Length - 1].Value;
        }
    }

    /// <summary>
    /// 一跳字预设：四条曲线 + 伤害→字号映射参数。
    /// 曲线口径沿用「伤害跳字方法论」的三阶段：命中段（大字号收缩）→ 飘字段
    /// （水平沿受力方向 + 垂直上浮）→ 淡出段（透明度归零）。
    /// </summary>
    public readonly struct DamageNumberPreset
    {
        public readonly DamageNumberKind Kind;

        /// <summary>字号倍率曲线（1 = 基础字号）。</summary>
        public readonly DamageNumberCurve Scale;

        /// <summary>垂直位移曲线（世界单位，向上为正）。</summary>
        public readonly DamageNumberCurve Rise;

        /// <summary>水平位移曲线（世界单位，沿受力方向）。</summary>
        public readonly DamageNumberCurve Drift;

        /// <summary>透明度曲线（1 → 0）。</summary>
        public readonly DamageNumberCurve Alpha;

        /// <summary>伤害值对字号的加成上限（0.4 = 最多放大 40%）。</summary>
        public readonly float DamageSizeBonus;

        /// <summary>伤害值达到该值时字号加成饱和。</summary>
        public readonly float DamageSizeReference;

        public DamageNumberPreset(
            DamageNumberKind kind,
            DamageNumberCurve scale,
            DamageNumberCurve rise,
            DamageNumberCurve drift,
            DamageNumberCurve alpha,
            float damageSizeBonus,
            float damageSizeReference)
        {
            Kind = kind;
            Scale = scale;
            Rise = rise;
            Drift = drift;
            Alpha = alpha;
            DamageSizeBonus = damageSizeBonus;
            DamageSizeReference = damageSizeReference;
        }

        /// <summary>整条跳字的生命周期（四条曲线的最晚结束时间）。</summary>
        public float Lifetime
        {
            get
            {
                float end = Scale.EndTime;
                if (Rise.EndTime > end) end = Rise.EndTime;
                if (Drift.EndTime > end) end = Drift.EndTime;
                if (Alpha.EndTime > end) end = Alpha.EndTime;
                return end;
            }
        }
    }

    /// <summary>
    /// 伤害跳字的纯 C# 规则核：曲线预设、飘动方向、位移/大小/透明度的逐帧求值、
    /// 伤害→字号映射与文本格式化。
    ///
    /// 【为什么是纯静态类】表现层（<c>UI/DamageNumberLayer</c>）只负责把本类的求值结果
    /// 写进 TMP/RectTransform；曲线与随机方向都在这里，测试无需启动 Unity。
    /// 【受力方向】载荷（<see cref="Battle.CrewDamagedPayload"/>）目前不带命中方向，
    /// 调用方传零向量时用种子伪随机方向兜底（确定性，便于回归比对）；后续载荷扩展
    /// 出方向量后直接传入即可，规则不变。
    /// </summary>
    public static class DamageNumberRules
    {
        /// <summary>伤害值字号加成的默认饱和参考（= 满血值，§4.1）。</summary>
        public const float DefaultDamageReference = 100f;

        /// <summary>飘动方向的最小水平模长；低于此值视为「无方向」。</summary>
        public const float MinDirectionMagnitude = 0.0001f;

        static readonly DamageNumberPreset NormalPreset = new DamageNumberPreset(
            DamageNumberKind.Normal,
            // 命中段：1.75 → 1.0（14 帧内收缩，体现力度）
            scale: new DamageNumberCurve(
                new DamageNumberKey(0f, 1.75f),
                new DamageNumberKey(0.07f, 1.32f),
                new DamageNumberKey(0.17f, 1.0f)),
            // 垂直：上浮带减速
            rise: new DamageNumberCurve(
                new DamageNumberKey(0f, 0f),
                new DamageNumberKey(0.18f, 0.55f),
                new DamageNumberKey(0.55f, 0.9f)),
            // 水平：沿受力方向推开
            drift: new DamageNumberCurve(
                new DamageNumberKey(0f, 0f),
                new DamageNumberKey(0.2f, 0.32f),
                new DamageNumberKey(0.55f, 0.48f)),
            // 淡出：前 60% 保持全不透明
            alpha: new DamageNumberCurve(
                new DamageNumberKey(0f, 1f),
                new DamageNumberKey(0.34f, 1f),
                new DamageNumberKey(0.55f, 0f)),
            damageSizeBonus: 0.4f,
            damageSizeReference: DefaultDamageReference);

        static readonly DamageNumberPreset CritPreset = new DamageNumberPreset(
            DamageNumberKind.Crit,
            // 暴击：命中段更大更急，收缩更长
            scale: new DamageNumberCurve(
                new DamageNumberKey(0f, 2.2f),
                new DamageNumberKey(0.08f, 1.72f),
                new DamageNumberKey(0.22f, 1.12f)),
            rise: new DamageNumberCurve(
                new DamageNumberKey(0f, 0f),
                new DamageNumberKey(0.2f, 0.7f),
                new DamageNumberKey(0.7f, 1.18f)),
            drift: new DamageNumberCurve(
                new DamageNumberKey(0f, 0f),
                new DamageNumberKey(0.2f, 0.5f),
                new DamageNumberKey(0.7f, 0.72f)),
            alpha: new DamageNumberCurve(
                new DamageNumberKey(0f, 1f),
                new DamageNumberKey(0.44f, 1f),
                new DamageNumberKey(0.7f, 0f)),
            damageSizeBonus: 0.45f,
            damageSizeReference: DefaultDamageReference);

        /// <summary>取预设（结构体含数组引用，直接返回副本，不分配）。</summary>
        public static DamageNumberPreset Preset(DamageNumberKind kind)
        {
            return kind == DamageNumberKind.Crit ? CritPreset : NormalPreset;
        }

        /// <summary>文本内容：四舍五入到整数，最小 1（0.4→0 的净伤害不产生跳字，由调用方过滤）。</summary>
        public static string Label(float damage)
        {
            int rounded = Mathf.RoundToInt(damage);
            if (rounded < 1)
                rounded = 1;
            return rounded.ToString();
        }

        /// <summary>
        /// 伤害→字号倍率：1 + bonus × clamp01(damage / reference)。
        /// 伤害越大字越大（[1] 的「传入伤害只影响大小」口径）。
        /// </summary>
        public static float DamageSize(float damage, in DamageNumberPreset preset)
        {
            if (preset.DamageSizeReference <= 0f)
                return 1f;
            float t = Mathf.Clamp01(damage / preset.DamageSizeReference);
            return 1f + preset.DamageSizeBonus * t;
        }

        /// <summary>
        /// 飘动方向（水平面单位向量）。有受力方向时取其水平分量；无方向时按种子
        /// 取确定性的伪随机角度——同一发命中的多次回归结果可复现。
        /// </summary>
        public static Vector3 DriftDirection(Vector3 hitVelocity, int seed)
        {
            Vector3 planar = new Vector3(hitVelocity.x, 0f, hitVelocity.z);
            float magnitude = planar.magnitude;
            if (magnitude > MinDirectionMagnitude)
                return planar / magnitude;

            // 种子哈希 → [0, 2π)：确定性伪随机（不做全局 Random，避免污染/不可复现）。
            uint h = (uint)seed * 2654435761u;
            float angle = (h % 10000u) / 10000f * Mathf.PI * 2f;
            return new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
        }

        /// <summary>位移（世界单位）：水平沿受力方向 + 垂直上浮 + 屏幕对齐的亚像素抖动。</summary>
        public static Vector3 OffsetAt(in DamageNumberPreset preset, float age, Vector3 direction, Vector2 jitter)
        {
            float drift = preset.Drift.Evaluate(age);
            float rise = preset.Rise.Evaluate(age);
            return new Vector3(
                direction.x * drift + jitter.x,
                rise + jitter.y,
                direction.z * drift);
        }

        /// <summary>字号倍率（含暴击与伤害加成由调用方相乘；本方法只给曲线值）。</summary>
        public static float ScaleAt(in DamageNumberPreset preset, float age)
        {
            return preset.Scale.Evaluate(age);
        }

        /// <summary>透明度（0..1）。</summary>
        public static float AlphaAt(in DamageNumberPreset preset, float age)
        {
            return preset.Alpha.Evaluate(age);
        }

        /// <summary>生命周期结束判定。</summary>
        public static bool IsExpired(in DamageNumberPreset preset, float age)
        {
            return age >= preset.Lifetime;
        }

        /// <summary>
        /// 确定性抖动（世界单位，±0.12）：让同帧多次命中不重叠成一条竖线。
        /// </summary>
        public static Vector2 Jitter(int seed)
        {
            uint h = (uint)seed * 2246822519u ^ 0x9E3779B9u;
            float x = ((h >> 8) & 0xFFFF) / 65535f * 2f - 1f;
            float y = ((h >> 16) & 0xFFFF) / 65535f * 2f - 1f;
            return new Vector2(x * 0.12f, y * 0.08f);
        }
    }
}
