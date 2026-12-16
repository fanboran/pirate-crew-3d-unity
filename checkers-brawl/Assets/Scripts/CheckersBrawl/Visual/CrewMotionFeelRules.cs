using UnityEngine;

namespace CheckersBrawl.Visual
{
    /// <summary>
    /// 角色丝滑跳跃、软体果冻弹性形变与「被炸倒 → 一个猛子弹起」的**纯 C# 规则层**。
    ///
    /// 【分层】只依赖托管数学（<see cref="Mathf"/> / <see cref="Vector3"/>），不实例化任何
    /// GameObject/MonoBehaviour，可在无头验证台完整断言；<see cref="CrewVisualAnimator"/> 仅消费
    /// 本类输出写 Transform。
    ///
    /// 【模型约束】适配两件式球头 + 圆台造型（脚底 y=0，圆台高 1.3215 m，头心 y=1.7321 m，
    /// 总高 2.0321 m；见 <see cref="CrewMeshLibrary"/>）：
    ///   · 软体挤压拉伸按体积守恒（sx = sz = 1/√sy）施加在脚底枢轴 <c>TorsoPivot</c> 上，
    ///     保证底面始终贴地不悬空、不穿地；
    ///   · 球头位于 <c>TorsoPivot</c> 子级，适度反缩放保圆润并叠加二阶弹簧惯性滞后；
    ///   · 被炸飞翻滚通过局部偏移近似绕质心（<see cref="BodyCenterHeight"/>）旋转，避免绕脚底甩圆规。
    /// </summary>
    public static class CrewMotionFeelRules
    {
        // ------------------------------------------------------------------
        // 几何参考（与 CrewMeshLibrary 同源）
        // ------------------------------------------------------------------

        /// <summary>两件式角色质心近似高度（米，脚底起算；用于被炸飞空中绕质心翻滚）。</summary>
        public const float BodyCenterHeight = CrewMeshLibrary.TotalHeight * 0.48f;

        // ------------------------------------------------------------------
        // 软体果冻弹性弹簧（体积守恒 Squash & Stretch）
        // ------------------------------------------------------------------

        /// <summary>挤压拉伸纵向缩放下限（重落地压扁极限）。</summary>
        public const float MinScaleY = 0.66f;

        /// <summary>挤压拉伸纵向缩放上限（高速起跳/猛子弹起拉伸极限）。</summary>
        public const float MaxScaleY = 1.34f;

        /// <summary>弹性弹簧固有角频率（rad/s；偏清脆的 Q 弹回弹）。</summary>
        public const float SquashSpringOmega = 24f;

        /// <summary>弹性弹簧阻尼比（&lt;1 欠阻尼，落地压扁后有一次利落的微弹回稳）。</summary>
        public const float SquashSpringDampingRatio = 0.44f;

        /// <summary>头球继承躯干非均匀形变的比例（0=完全保球形，1=完全跟随压扁；0.38 兼顾 Q 弹与不畸变）。</summary>
        public const float HeadSquashInheritRatio = 0.38f;

        /// <summary>头球纵向惯性弹簧固有角频率（rad/s；略慢于躯干以形成滞后追随）。</summary>
        public const float HeadSpringOmega = 19f;

        /// <summary>头球纵向惯性弹簧阻尼比。</summary>
        public const float HeadSpringDampingRatio = 0.48f;

        /// <summary>头球相对躯干纵向滞后偏移上限（米）。</summary>
        public const float HeadMaxLagOffsetY = 0.14f;

        // ------------------------------------------------------------------
        // 丝滑跳跃姿态
        // ------------------------------------------------------------------

        /// <summary>起跳瞬间施加给纵向缩放的初始拉伸量（1 + 该值）。</summary>
        public const float JumpTakeoffStretch = 0.24f;

        /// <summary>起跳瞬间施加给纵向缩放弹簧的向上速度（1/s）。</summary>
        public const float JumpTakeoffStretchVelocity = 2.2f;

        /// <summary>空中上升/下落随竖直速度叠加的最大拉伸量。</summary>
        public const float JumpAirMaxStretch = 0.16f;

        /// <summary>竖直速度达到该值（m/s）时空中拉伸饱和。</summary>
        public const float JumpAirStretchRefSpeed = 12f;

        /// <summary>跳跃上升期最大前冲倾角（度，绕局部 X 轴前倾）。</summary>
        public const float JumpAscentPitchDegrees = 20f;

        /// <summary>跳跃下落期最大俯冲倾角（度）。</summary>
        public const float JumpDescentPitchDegrees = 16f;

        /// <summary>落地缓冲态名义时长（秒）。</summary>
        public const float JumpLandDuration = 0.28f;

        /// <summary>落地压扁参考撞击速度（m/s；达到该值取满压扁）。</summary>
        public const float LandImpactRefSpeed = 13f;

        /// <summary>重落地时纵向最大压扁量（目标 scaleY = 1 − 该值）。</summary>
        public const float LandMaxSquash = 0.30f;

        /// <summary>落地瞬间给弹簧注入的向下压缩速度上限（1/s）。</summary>
        public const float LandMaxSquashVelocity = 5.5f;

        // ------------------------------------------------------------------
        // 击飞 → 承力 → 回正
        // ------------------------------------------------------------------

        /// <summary>触发「爆炸击飞倒地」状态机的最小速度冲击模长（m/s）。</summary>
        public const float BlastKnockbackMinSpeed = 2.2f;

        /// <summary>被炸飞空中绕质心翻滚的基准角速度系数（度/秒 per m/s）。</summary>
        public const float KnockbackSpinPerSpeed = 36f;

        /// <summary>被炸飞空中翻滚角速度上限（度/秒），防止强爆炸转成残影风火轮。</summary>
        public const float KnockbackMaxSpinDegreesPerSecond = 460f;

        /// <summary>活棋承力时仍有显著的直立轮廓，完整放平只留给出局。</summary>
        public const float KnockedDownTiltDegrees = 48f;
        public const float KnockedDownHoldSeconds = .12f;
        public const float BounceUpDuration = .29f;

        /// <summary>倾斜来自横向冲击，竖直炸起不应无故向侧面倒下。</summary>
        public static float StaggerWeight(Vector3 velocity)
        {
            float side = Mathf.Sqrt(velocity.x * velocity.x + velocity.z * velocity.z);
            float t = Mathf.InverseLerp(1.1f, 9.8f, side);
            return t * t * (3f - 2f * t);
        }

        public static float LandingTilt(float weight) =>
            Mathf.Lerp(4f, KnockedDownTiltDegrees, Mathf.Clamp01(weight));

        /// <summary>弹起动作中「贴地蓄力一缩」所占归一化时间比例。</summary>
        public const float BounceUpAnticipationEnd = 0.20f;

        /// <summary>弹起动作中「腾空回正落回地面」结束的归一化时间比例（之后为落地回弹收势）。</summary>
        public const float BounceUpAirEnd = 0.74f;

        /// <summary>弹起腾空最高视觉跳起高度（米，纯视觉偏移，不改刚体坐标）。</summary>
        public const float BounceUpPeakHeight = .34f;

        /// <summary>弹起回正瞬间的轻微反方向过冲角（度），强化「一个猛子」的利落爆发感。</summary>
        public const float BounceUpOvershootDegrees = -9f;

        /// <summary>视觉朝向平滑追踪角速度（度/秒）。</summary>
        public const float FacingTurnDegreesPerSecond = 720f;

        // ------------------------------------------------------------------
        // 体积守恒软体缩放
        // ------------------------------------------------------------------

        /// <summary>
        /// 按体积守恒将纵向缩放 <paramref name="scaleY"/> 换算为三轴缩放 <c>(1/√sy, sy, 1/√sy)</c>。
        /// 会钳在 [<see cref="MinScaleY"/>, <see cref="MaxScaleY"/>] 内，避免极端速度下穿模或失真。
        /// </summary>
        public static Vector3 VolumePreservingScale(float scaleY)
        {
            float sy = Mathf.Clamp(scaleY, MinScaleY, MaxScaleY);
            float sxz = 1f / Mathf.Sqrt(sy);
            return new Vector3(sxz, sy, sxz);
        }

        /// <summary>
        /// 计算挂在 <c>TorsoPivot</c> 下的 <c>HeadPivot</c> 局部补偿缩放：
        /// 抵消大部分躯干非均匀缩放，让球头保留 <see cref="HeadSquashInheritRatio"/> 的软体跟随而不过度扁平。
        /// </summary>
        public static Vector3 CompensatedHeadScale(Vector3 torsoScale)
        {
            float sy = Mathf.Max(0.1f, torsoScale.y);
            float sxz = Mathf.Max(0.1f, torsoScale.x);

            float desiredWorldY = Mathf.Lerp(1f, sy, HeadSquashInheritRatio);
            float desiredWorldXZ = Mathf.Lerp(1f, sxz, HeadSquashInheritRatio);
            return new Vector3(
                desiredWorldXZ / sxz,
                desiredWorldY / sy,
                desiredWorldXZ / sxz);
        }

        // ------------------------------------------------------------------
        // 解析稳定二阶阻尼弹簧（任意渲染帧 dt 下均不发散）
        // ------------------------------------------------------------------

        /// <summary>
        /// 推进一维二阶阻尼弹簧（semi-implicit 子步积分，最大子步 1/120s），
        /// 保证在 30fps / 60fps / 144fps 下回弹曲线一致且数值稳定。
        /// </summary>
        public static void StepSpring(
            ref float value,
            ref float velocity,
            float target,
            float omega,
            float dampingRatio,
            float dt)
        {
            if (dt <= 0f)
                return;

            // 限制单帧最大 dt（防切屏/卡顿产生巨幅弹跳）。
            float remaining = Mathf.Min(dt, 0.1f);
            const float MaxSubStep = 1f / 120f;
            float k = omega * omega;
            float c = 2f * dampingRatio * omega;

            while (remaining > 1e-6f)
            {
                float h = remaining > MaxSubStep ? MaxSubStep : remaining;
                float accel = (target - value) * k - velocity * c;
                velocity += accel * h;
                value += velocity * h;
                remaining -= h;
            }
        }

        // ------------------------------------------------------------------
        // 丝滑跳跃曲线
        // ------------------------------------------------------------------

        /// <summary>
        /// 跳跃空中目标纵向缩放：上升与下落高速时微微拉长，弧顶（vy≈0）舒展回 1.0。
        /// </summary>
        public static float JumpAirTargetScaleY(float verticalVelocity, float horizontalSpeed)
        {
            float vyNorm = Mathf.Clamp01(Mathf.Abs(verticalVelocity) / JumpAirStretchRefSpeed);
            float vhNorm = Mathf.Clamp01(horizontalSpeed / JumpAirStretchRefSpeed);
            // 竖直速度主导拉伸，水平速度补轻微流线感，弧顶不僵硬。
            float factor = Mathf.Clamp01(vyNorm * 0.85f + vhNorm * 0.25f);
            return 1f + JumpAirMaxStretch * factor;
        }

        /// <summary>
        /// 跳跃空中俯仰角（度，正 = 顺飞行方向前倾）：
        /// 上升期前冲（随 vy 与水平速度平滑建立），弧顶平滑归零舒展，下落期前倾准备落地。
        /// </summary>
        public static float JumpAirPitchDegrees(float verticalVelocity, float horizontalSpeed)
        {
            float horizWeight = Mathf.Clamp01(horizontalSpeed / 3.5f);
            float vyNorm = Mathf.Clamp(verticalVelocity / JumpAirStretchRefSpeed, -1f, 1f);

            if (vyNorm >= 0f)
            {
                // 上升期：向前上方冲刺前倾。
                return JumpAscentPitchDegrees * vyNorm * Mathf.Lerp(0.35f, 1f, horizWeight);
            }

            // 下落期：先在弧顶舒展，再逐渐前倾收脚准备着陆。
            return JumpDescentPitchDegrees * (-vyNorm) * Mathf.Lerp(0.25f, 1f, horizWeight);
        }

        /// <summary>
        /// 落地瞬间按撞击竖直速度（正值，m/s）换算果冻压扁强度 [0, 1]。
        /// </summary>
        public static float LandImpactStrength(float downwardSpeed)
        {
            if (downwardSpeed <= 0.25f)
                return 0f;
            return Mathf.Clamp01((downwardSpeed - 0.25f) / LandImpactRefSpeed);
        }

        /// <summary>
        /// 落地瞬间给纵向缩放弹簧的初始压扁值与向下速度。
        /// </summary>
        public static void ComputeLandSquashImpulse(
            float downwardSpeed,
            out float initialScaleY,
            out float initialScaleVelocity)
        {
            float strength = LandImpactStrength(downwardSpeed);
            initialScaleY = 1f - LandMaxSquash * strength;
            initialScaleVelocity = -LandMaxSquashVelocity * strength;
        }

        // ------------------------------------------------------------------
        // 被炸飞 → 倒地 → 一个猛子弹起（纯函数采样）
        // ------------------------------------------------------------------

        /// <summary>判断一次爆炸速度冲击是否足以触发「被炸飞倒地」状态机。</summary>
        public static bool ShouldTriggerBlastKnockback(Vector3 deltaVelocity)
        {
            return deltaVelocity.sqrMagnitude >= BlastKnockbackMinSpeed * BlastKnockbackMinSpeed;
        }

        /// <summary>被炸飞空中的翻滚角速度（度/秒），封顶防风火轮残影。</summary>
        public static float KnockbackSpinDegreesPerSecond(float speed)
        {
            float raw = KnockbackSpinPerSpeed * Mathf.Abs(speed);
            return Mathf.Min(raw, KnockbackMaxSpinDegreesPerSecond);
        }

        /// <summary>
        /// 绕局部质心（0, <see cref="BodyCenterHeight"/>, 0）旋转后的脚底局部补偿位移：
        /// 使脚底枢轴 <c>BodyPivot</c> 旋转 <paramref name="rotation"/> 时，角色视觉上围绕质心翻滚而非绕脚底甩动。
        /// </summary>
        public static Vector3 CenterPivotOffset(Quaternion rotation, float centerHeight = BodyCenterHeight)
        {
            Vector3 center = new Vector3(0f, centerHeight, 0f);
            return center - rotation * center;
        }

        /// <summary>
        /// 倒地态脚底补偿：倒地贴近地面时把角色圆台半径贴住地面（不沉地、不悬空）。
        /// </summary>
        public static float KnockedDownLiftY(float tiltDegrees)
        {
            float sinTilt = Mathf.Sin(Mathf.Clamp(Mathf.Abs(tiltDegrees), 0f, 90f) * Mathf.Deg2Rad);
            // 直立时底面在 y=0；横躺 90° 时圆柱中心需抬起一个半径高度（0.30 m）才能贴地不穿模。
            return CrewMeshLibrary.BodyBottomRadius * sinTilt;
        }

        /// <summary>
        /// 采样「一个猛子弹起（鲤鱼打挺）」在 <paramref name="elapsed"/> 秒时的完整姿态：
        ///   · <paramref name="tiltDegrees"/>：相对直立的倒地倾角（从 <paramref name="startTiltDegrees"/> 猛甩回 0°，带轻微过冲）；
        ///   · <paramref name="hopY"/>：视觉弹起高度（米）；
        ///   · <paramref name="scaleY"/>：纵向果冻缩放（蓄力压扁 → 腾空拉长 → 落地回弹）。
        /// </summary>
        public static void SampleBounceUpPose(
            float elapsed,
            float startTiltDegrees,
            out float tiltDegrees,
            out float hopY,
            out float scaleY)
        {
            float u = Mathf.Clamp01(elapsed / BounceUpDuration);

            if (u < BounceUpAnticipationEnd)
            {
                // 阶段 1（0% ~ 20%）：贴地发力蓄力一缩，倾角微压加深准备猛蹬。
                float t = CrewAnimationRules.SmoothStep(u / BounceUpAnticipationEnd);
                tiltDegrees = Mathf.Lerp(startTiltDegrees, startTiltDegrees + 4f, t);
                hopY = KnockedDownLiftY(tiltDegrees) * (1f - 0.15f * t);
                scaleY = Mathf.Lerp(1f, 0.78f, t);
                return;
            }

            if (u < BounceUpAirEnd)
            {
                // 阶段 2（20% ~ 74%）：一个小幅离地回正。
                float t = (u - BounceUpAnticipationEnd) / (BounceUpAirEnd - BounceUpAnticipationEnd);
                float liftStart = KnockedDownLiftY(startTiltDegrees + 4f) * 0.85f;

                // 抛物线小跳弧：起势迅猛，落回地面干净利落。
                float arc = 4f * t * (1f - t);
                hopY = Mathf.Lerp(liftStart, 0f, t) + BounceUpPeakHeight * arc;

                // 倾角用前快后收的爆发曲线迅速回正，并在后段给一点轻微过冲。
                float standEase = EaseOutCubic(t);
                float overshoot = Mathf.Sin(t * Mathf.PI) * BounceUpOvershootDegrees * Mathf.Clamp01((t - 0.35f) / 0.65f);
                tiltDegrees = Mathf.Lerp(startTiltDegrees + 4f, 0f, standEase) + overshoot;

                // 腾空前半拉长，后半略收回准备落地。
                float stretchPeak = Mathf.Sin(t * Mathf.PI);
                scaleY = Mathf.Lerp(0.84f, 1.24f, stretchPeak);
                return;
            }

            // 阶段 3（74% ~ 100%）：稳稳落回地面，果冻压扁一下立刻回正收势。
            {
                float t = (u - BounceUpAirEnd) / (1f - BounceUpAirEnd);
                hopY = 0f;
                // 过冲角利落回零。
                tiltDegrees = Mathf.Lerp(BounceUpOvershootDegrees * 0.45f, 0f, EaseOutCubic(t));
                // 落地瞬间压到 0.82，再弹性回 1.0（带一点 1.04 微回弹）。
                float squashWave = Mathf.Sin(t * Mathf.PI * 1.5f) * Mathf.Exp(-3.2f * t);
                scaleY = 1f - 0.22f * squashWave;
            }
        }

        // ------------------------------------------------------------------
        // 缓动工具
        // ------------------------------------------------------------------

        static float EaseOutCubic(float t)
        {
            t = Mathf.Clamp01(t);
            float inv = 1f - t;
            return 1f - inv * inv * inv;
        }
    }
}
