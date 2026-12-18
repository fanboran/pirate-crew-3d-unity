using CheckersBrawl.Battle;
using UnityEngine;

namespace CheckersBrawl.Visual
{
    /// <summary>
    /// 角色视觉动画驱动（代码驱动，**不依赖 Animator 资产/AnimatorController**）。
    ///
    /// 【职责】读 <see cref="CrewBase"/> 的状态位（存活 / 移动 / 落水标记 / 速度）与外部显式通知
    /// （跳跃、落地、被炸击飞、投掷、受击），按 <see cref="CrewAnimationRules"/> 与
    /// <see cref="CrewMotionFeelRules"/> 的时长/曲线写 <see cref="CrewVisualRig"/> 的部件 Transform。
    /// 所有位移/旋转/软体缩放都作用在 <c>Visual</c> 子层级上，**不改 Rigidbody/根 Transform**，
    /// 因此不会影响战斗/AI/弹道判定（docs/设计/美术.md 纪律）。
    ///
    /// 【丝滑表现】跳跃姿态、体积守恒果冻弹簧、头球惯性滞后以及「击飞 → 承力 → 回正」
    /// 均在渲染帧 <c>Update()</c> 以 <c>Time.deltaTime</c> 连续推进，不锁死在物理步频，消除低帧感。
    ///
    /// 【淡出说明】描边 shader 的本体 Pass 是不透明（ZWrite On、无 Blend），没有 alpha 通道，
    /// 因此"淡出"用**整体收拢缩放**近似，不是真正的 alpha 渐隐。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CrewVisualAnimator : MonoBehaviour
    {
        enum MotionMode
        {
            None = 0,
            JumpAir = 1,
            JumpLand = 2,
            KnockbackAir = 3,
            KnockedDown = 4,
            BounceUp = 5,
        }

        [Header("引用")]
        [Tooltip("留空则在 Awake 时从子节点抓 CrewVisualRig。")]
        [SerializeField] CrewVisualRig rig;
        [Tooltip("留空则取同物体的 CrewBase。")]
        [SerializeField] CrewBase crew;

        [Header("整身表现")]
        [Tooltip("死亡倒地方向：+1 后倒 / −1 前扑。")]
        [SerializeField] float deathFallSign = 1f;

        // 基础状态
        CrewVisualState _baseState = CrewVisualState.Idle;
        CrewVisualState _throwPhase = CrewVisualState.Idle;
        bool _throwActive;
        float _throwElapsed;
        bool _hitActive;
        float _hitElapsed;
        bool _dead;
        bool _drown;
        float _deadElapsed;

        bool _exitDone;
        bool _hasRunway;
        bool _shedChips;
        Quaternion _fallYaw;
        float _time;
        float _preparation, _preparationYaw, _preparationEffort;
        bool _preparingThrow;


        // 跳跃与被炸倒弹起状态机
        MotionMode _motionMode = MotionMode.None;
        float _motionElapsed;
        float _facingYawDegrees;
        float _currentPitchDegrees;
        Vector3 _smoothedVelocity;

        // 被炸飞与倒地参数
        float _knockbackRollAngle;
        float _impactWeight;
        float _knockdownStartTilt;
        float _knockdownTargetTilt;
        float _knockdownSign = 1f;

        // 软体果冻二阶弹簧 + 头球惯性滞后弹簧
        float _squashScaleY = 1f;
        float _squashScaleVel;
        float _headLagY;
        float _headLagVel;

        // 部件基准（Awake 记录，动画在此之上叠加）
        Vector3 _headBasePosition;
        Vector3 _headBaseScale;
        Vector3 _torsoBaseScale;
        Vector3 _bodyBasePosition;
        Vector3 _bodyBaseScale;

        /// <summary>受击白闪写入器（Awake 缓存 + 首次使用惰性兜底，避免 Update 链路每帧
        /// <c>GetComponent</c> 扫描；binder 与本组件同物体，见 <see cref="UnitOutlineBinder"/>）。</summary>
        UnitOutlineBinder _outlineBinder;

        /// <summary>当前表现状态（调试/测试可见）。</summary>
        public CrewVisualState CurrentState => ResolveState();

        /// <summary>当前是否由本动画器接管整身姿态（跳跃/落地缓冲/被炸倒弹起期间抑制旧 RollRules 旋转）。</summary>
        public bool OwnsBodyMotion => _motionMode != MotionMode.None;

        /// <summary>绑定装配根（编辑器/测试注入用）。</summary>
        public void Bind(CrewVisualRig visualRig, CrewBase owner)
        {
            rig = visualRig;
            crew = owner;
            CaptureBasePose();
        }

        void Awake()
        {
            if (rig == null)
                rig = GetComponentInChildren<CrewVisualRig>(true);
            if (crew == null)
                crew = GetComponent<CrewBase>();
            if (_outlineBinder == null)
                _outlineBinder = GetComponent<UnitOutlineBinder>();

            CaptureBasePose();
        }

        void CaptureBasePose()
        {
            if (rig == null)
                return;

            if (rig.HeadPivot != null)
            {
                _headBasePosition = rig.HeadPivot.localPosition;
                _headBaseScale = rig.HeadPivot.localScale;
            }
            if (rig.TorsoPivot != null)
                _torsoBaseScale = rig.TorsoPivot.localScale;
            if (rig.Body != null)
            {
                _bodyBasePosition = rig.Body.localPosition;
                _bodyBaseScale = rig.Body.localScale;
            }
        }

        // ------------------------------------------------------------------
        // 外部通知（由 CrewBase 直接调用）
        // ------------------------------------------------------------------

        /// <summary>开始一次投掷表现（蓄力 → 释放 → 恢复）。</summary>
        public void NotifyThrow()
        {
            if (_dead)
                return;
            // 通知来自实际出手，蓄势属于出手前的瞄准或 CPU 既有准备窗。
            if (_preparation > 0f)
                _facingYawDegrees = _preparationYaw;
            ClearPreparation();
            _throwActive = true;
            _throwElapsed = 0f;
            _throwPhase = CrewVisualState.ThrowRelease;
            _squashScaleY = 1.075f;
            _squashScaleVel = .35f;
        }

        /// <summary>受击表现（后仰 + 白闪；若正处于被炸飞/弹起状态，保留白闪而不打断动作流）。</summary>
        public void NotifyHit()
        {
            if (_dead)
                return;
            ClearPreparation();
            _hitActive = true;
            _hitElapsed = 0f;
        }

        /// <summary>主动跳跃起跳通知：进入丝滑抛物线跳跃态并注入起跳拉伸果冻冲量。</summary>
        public void NotifyJumpLaunch(Vector3 launchVelocity)
        {
            if (_dead)
                return;

            if (crew != null) PawnImpactFx.PushOff(transform.position, crew.TeamIndex);
            ClearPreparation();
            _motionMode = MotionMode.JumpAir;
            _motionElapsed = 0f;
            _throwActive = false;
            _smoothedVelocity = launchVelocity;

            if (TryGetHorizontalYaw(launchVelocity, out float yaw))
                _facingYawDegrees = yaw;

            _currentPitchDegrees = CrewMotionFeelRules.JumpAirPitchDegrees(
                launchVelocity.y,
                new Vector2(launchVelocity.x, launchVelocity.z).magnitude) * 0.5f;

            // 起跳瞬间纵向拉长 + 头球微滞后下沉，给出利落的弹簧起势。
            _squashScaleY = Mathf.Clamp(
                1f + CrewMotionFeelRules.JumpTakeoffStretch,
                CrewMotionFeelRules.MinScaleY,
                CrewMotionFeelRules.MaxScaleY);
            _squashScaleVel = CrewMotionFeelRules.JumpTakeoffStretchVelocity;
            _headLagVel -= 1.4f;
        }

        /// <summary>主动跳跃落地通知：进入果冻压扁回弹缓冲态。</summary>
        public void NotifyJumpLand(float impactDownSpeed)
        {
            if (_dead)
                return;

            if (crew != null) PawnImpactFx.TouchDown(transform.position, crew.TeamIndex, impactDownSpeed);
            _motionMode = MotionMode.JumpLand;
            _motionElapsed = 0f;

            CrewMotionFeelRules.ComputeLandSquashImpulse(
                impactDownSpeed,
                out float landScaleY,
                out float landScaleVel);
            _squashScaleY = Mathf.Min(_squashScaleY, landScaleY);
            _squashScaleVel = Mathf.Min(_squashScaleVel, landScaleVel);

            float impactStrength = CrewMotionFeelRules.LandImpactStrength(impactDownSpeed);
            _headLagVel -= 1.8f * impactStrength;
        }

        /// <summary>被爆炸轰飞通知：沿冲量调整倾斜，接地后短暂下压并回正。</summary>
        public void NotifyBlastKnockback(Vector3 blastVelocity)
        {
            if (_dead)
                return;

            ClearPreparation();
            _motionMode = MotionMode.KnockbackAir;
            _motionElapsed = 0f;
            _throwActive = false;
            _smoothedVelocity = blastVelocity;

            if (TryGetHorizontalYaw(blastVelocity, out float yaw))
                _facingYawDegrees = yaw;

            _impactWeight = CrewMotionFeelRules.StaggerWeight(blastVelocity);
            _knockbackRollAngle = 16f * _impactWeight;
            _squashScaleY = Mathf.Clamp(1.14f, CrewMotionFeelRules.MinScaleY, CrewMotionFeelRules.MaxScaleY);
            _squashScaleVel = 1.6f;
            _headLagVel -= 1.2f;
        }

        /// <summary>被炸飞落地稳定通知：进入短暂承力，随后恢复直立。</summary>
        public void NotifyBlastGrounded(float impactDownSpeed)
        {
            if (_dead)
                return;

            if (crew != null) PawnImpactFx.TouchDown(transform.position, crew.TeamIndex, impactDownSpeed);
            _motionMode = MotionMode.KnockedDown;
            _motionElapsed = 0f;

            float normAngle = RollRules.NormalizeAngle180(_knockbackRollAngle);
            _knockdownSign = normAngle >= 0f ? 1f : -1f;
            _knockdownStartTilt = normAngle;
            _knockdownTargetTilt = _knockdownSign * CrewMotionFeelRules.LandingTilt(_impactWeight);

            CrewMotionFeelRules.ComputeLandSquashImpulse(
                Mathf.Max(impactDownSpeed, 5.5f),
                out float landScaleY,
                out float landScaleVel);
            _squashScaleY = Mathf.Min(_squashScaleY, landScaleY);
            _squashScaleVel = Mathf.Min(_squashScaleVel, landScaleVel);
            _headLagVel -= 1.5f;
        }

        /// <summary>复位跳跃/被炸倒运动状态（战斗重建与回合切换保护）。</summary>
        public void ResetMotionState()
        {
            ClearPreparation();
            _motionMode = MotionMode.None;
            _motionElapsed = 0f;
            _currentPitchDegrees = 0f;
            _knockbackRollAngle = 0f;
            _squashScaleY = 1f;
            _squashScaleVel = 0f;
            _headLagY = 0f;
            _headLagVel = 0f;
        }

        internal void ResetForSpawn()
        {
            _dead = _drown = _exitDone = _hitActive = _throwActive = false;
            if (rig != null && rig.Body != null)
            {
                rig.Body.gameObject.SetActive(true);
                ResetPose();
            }
            ResetMotionState();
        }

        /// <summary>只改变视觉层；死亡判定和碰撞体此时已在棋子侧完成。</summary>
        public void NotifyDeath(bool drowned)
        {
            if (_dead) return;
            ClearPreparation();
            _dead = true;
            _drown = drowned;
            _deadElapsed = 0f;
            _shedChips = _exitDone = _throwActive = false;
            _hitActive = !drowned;
            _hitElapsed = 0f;
            _motionMode = MotionMode.None;
            if (crew == null || rig == null || rig.Body == null) return;
            if (drowned)
            {
                var surface = transform.position;
                if (!crew.WentOutOfBounds) surface.y = crew.ExitPlane;
                PawnImpactFx.AtExit(surface, crew.TeamIndex, crew.EnteredWater);
                return;
            }

            var aim = Vector3.ProjectOnPlane(crew.CurrentVelocity, Vector3.up);
            if (aim.sqrMagnitude < .04f)
            {
                var camera = Camera.main;
                aim = Vector3.ProjectOnPlane(camera != null ? camera.transform.right : Vector3.right, Vector3.up)
                      * (deathFallSign * (crew.TeamIndex == 0 ? 1f : -1f));
            }
            aim.Normalize();
            _hasRunway = false;
            // 优先沿撞击方向，改向最多 90°。不把拥挤的边缘硬解释成可倒地的平面。
            for (int i = 0; i < 5; i++)
            {
                float yaw = ((i + 1) / 2) * 45f * (i % 2 == 0 ? 1f : -1f);
                Vector3 dir = Quaternion.AngleAxis(yaw, Vector3.up) * aim;
                if (!crew.CanTopple(dir)) continue;
                _hasRunway = true;
                _fallYaw = Quaternion.Inverse(rig.Body.parent.rotation) * Quaternion.LookRotation(dir);
                break;
            }
        }

        // ------------------------------------------------------------------
        // 每帧驱动
        // ------------------------------------------------------------------

        void Update()
        {
            if (rig == null)
                return;

            float dt = Time.deltaTime;
            _time += dt;

            // 死亡/落水检测（轮询 CrewBase，无需事件订阅）。
            if (!_dead && crew != null && crew.CrewId >= 0 && !crew.Alive)
                NotifyDeath(crew.Drowned);
            if (_dead)
                _deadElapsed += dt;

            AdvanceOverlays(dt);
            AdvanceMotion(dt);
            AdvancePreparation(dt);

            CrewVisualState state = ResolveState();
            _baseState = state;

            ApplyPose(state);
        }

        void AdvanceOverlays(float dt)
        {
            if (_hitActive)
            {
                _hitElapsed += dt;
                if (_hitElapsed >= CrewAnimationRules.HitTotalSeconds)
                    _hitActive = false;
            }

            if (_throwActive)
            {
                _throwElapsed += dt;
                float release = CrewAnimationRules.ThrowReleaseSeconds;
                float total = CrewAnimationRules.ThrowTotalSeconds - CrewAnimationRules.ThrowChargeSeconds;

                if (_throwElapsed < release)
                    _throwPhase = CrewVisualState.ThrowRelease;
                else if (_throwElapsed < total)
                    _throwPhase = CrewVisualState.ThrowRecover;
                else
                    _throwActive = false;
            }
        }

        void AdvanceMotion(float dt)
        {
            if (_dead || dt <= 0f)
                return;

            Vector3 rawVelocity = crew != null ? crew.CurrentVelocity : Vector3.zero;
            float velLerp = 1f - Mathf.Exp(-22f * dt);
            _smoothedVelocity = Vector3.Lerp(_smoothedVelocity, rawVelocity, velLerp);

            // 推进当前运动状态机与软体弹簧目标值。
            float targetScaleY = 1f;
            float targetHeadLagY = 0f;

            switch (_motionMode)
            {
                case MotionMode.JumpAir:
                {
                    _motionElapsed += dt;
                    float horizSpeed = new Vector2(_smoothedVelocity.x, _smoothedVelocity.z).magnitude;
                    if (TryGetHorizontalYaw(_smoothedVelocity, out float yaw))
                    {
                        _facingYawDegrees = Mathf.MoveTowardsAngle(
                            _facingYawDegrees, yaw, CrewMotionFeelRules.FacingTurnDegreesPerSecond * dt);
                    }

                    float targetPitch = CrewMotionFeelRules.JumpAirPitchDegrees(_smoothedVelocity.y, horizSpeed);
                    _currentPitchDegrees = Mathf.Lerp(_currentPitchDegrees, targetPitch, 1f - Mathf.Exp(-18f * dt));

                    targetScaleY = CrewMotionFeelRules.JumpAirTargetScaleY(_smoothedVelocity.y, horizSpeed);
                    // 上升时头微压紧，下落时头微上滞拉出轻盈感。
                    targetHeadLagY = Mathf.Clamp(
                        -_smoothedVelocity.y * 0.008f,
                        -CrewMotionFeelRules.HeadMaxLagOffsetY * 0.6f,
                        CrewMotionFeelRules.HeadMaxLagOffsetY * 0.7f);

                    // 兜底：若跳跃超时且刚体已完全静止（例如卡在特殊几何体），平滑收尾。
                    if (_motionElapsed > 3.5f && crew != null && !crew.IsMoving())
                        NotifyJumpLand(0f);
                    break;
                }

                case MotionMode.JumpLand:
                {
                    _motionElapsed += dt;
                    _currentPitchDegrees = Mathf.Lerp(_currentPitchDegrees, 0f, 1f - Mathf.Exp(-22f * dt));
                    targetScaleY = 1f;
                    targetHeadLagY = 0f;

                    if (_motionElapsed >= CrewMotionFeelRules.JumpLandDuration)
                    {
                        _motionMode = MotionMode.None;
                        _currentPitchDegrees = 0f;
                    }
                    break;
                }

                case MotionMode.KnockbackAir:
                {
                    _motionElapsed += dt;
                    float speed = _smoothedVelocity.magnitude;
                    if (TryGetHorizontalYaw(_smoothedVelocity, out float yaw))
                    {
                        _facingYawDegrees = Mathf.MoveTowardsAngle(
                            _facingYawDegrees, yaw, CrewMotionFeelRules.FacingTurnDegreesPerSecond * dt);
                    }

                    // 活棋保留球头在上、柱身在下的剪影。上升时迎着冲量倾斜，回落时主动收身。
                    float lean = _impactWeight * Mathf.Lerp(19f, 57f,
                        Mathf.Clamp01((_smoothedVelocity.y + 2f) / 8f));
                    float response = Mathf.Max(145f, CrewMotionFeelRules.KnockbackSpinDegreesPerSecond(speed));
                    _knockbackRollAngle = Mathf.MoveTowards(_knockbackRollAngle, lean, response * dt);

                    targetScaleY = 1f + Mathf.Clamp01(speed / 16f) * 0.12f;
                    targetHeadLagY = 0f;

                    // 兜底：若被炸飞超过上限时长且速度归零仍未收到落地回调，自动转倒地弹起。
                    if (_motionElapsed > 3.5f && crew != null && !crew.IsMoving())
                        NotifyBlastGrounded(4f);
                    break;
                }

                case MotionMode.KnockedDown:
                {
                    _motionElapsed += dt;
                    targetScaleY = 1f;
                    targetHeadLagY = 0f;

                    if (_motionElapsed >= CrewMotionFeelRules.KnockedDownHoldSeconds)
                    {
                        _motionMode = MotionMode.BounceUp;
                        _motionElapsed = 0f;
                    }
                    break;
                }

                case MotionMode.BounceUp:
                {
                    _motionElapsed += dt;
                    CrewMotionFeelRules.SampleBounceUpPose(
                        _motionElapsed,
                        Mathf.Abs(_knockdownTargetTilt),
                        out _,
                        out _,
                        out float bounceScaleY);
                    _squashScaleY = bounceScaleY;
                    _squashScaleVel = 0f;
                    targetScaleY = bounceScaleY;
                    targetHeadLagY = (bounceScaleY - 1f) * 0.12f;

                    if (_motionElapsed >= CrewMotionFeelRules.BounceUpDuration)
                    {
                        _motionMode = MotionMode.None;
                        _currentPitchDegrees = 0f;
                        _knockbackRollAngle = 0f;
                        _squashScaleY = 1f;
                        _squashScaleVel = 0f;
                    }
                    break;
                }

                default:
                {
                    _currentPitchDegrees = Mathf.Lerp(_currentPitchDegrees, 0f, 1f - Mathf.Exp(-18f * dt));
                    if (_throwActive && _throwPhase == CrewVisualState.ThrowRelease)
                        targetScaleY = 1.07f;
                    break;
                }
            }

            if (_motionMode != MotionMode.BounceUp)
            {
                CrewMotionFeelRules.StepSpring(
                    ref _squashScaleY,
                    ref _squashScaleVel,
                    targetScaleY,
                    CrewMotionFeelRules.SquashSpringOmega,
                    CrewMotionFeelRules.SquashSpringDampingRatio,
                    dt);
                _squashScaleY = Mathf.Clamp(_squashScaleY, CrewMotionFeelRules.MinScaleY, CrewMotionFeelRules.MaxScaleY);
            }

            CrewMotionFeelRules.StepSpring(
                ref _headLagY,
                ref _headLagVel,
                targetHeadLagY,
                CrewMotionFeelRules.HeadSpringOmega,
                CrewMotionFeelRules.HeadSpringDampingRatio,
                dt);
            _headLagY = Mathf.Clamp(
                _headLagY,
                -CrewMotionFeelRules.HeadMaxLagOffsetY,
                CrewMotionFeelRules.HeadMaxLagOffsetY);
        }

        CrewVisualState ResolveState()
        {
            if (_dead)
                return _drown ? CrewVisualState.Drown : CrewVisualState.Death;

            switch (_motionMode)
            {
                case MotionMode.KnockbackAir: return CrewVisualState.KnockbackAir;
                case MotionMode.KnockedDown: return CrewVisualState.KnockedDown;
                case MotionMode.BounceUp: return CrewVisualState.BounceUp;
                case MotionMode.JumpAir: return CrewVisualState.JumpAir;
                case MotionMode.JumpLand: return CrewVisualState.JumpLand;
            }

            if (_hitActive)
                return CrewVisualState.Hit;
            if (_throwActive)
                return _throwPhase;
            if (crew != null && crew.IsMoving())
                return CrewVisualState.Move;
            return CrewVisualState.Idle;
        }

        void ApplyPose(CrewVisualState state)
        {
            if (_exitDone) return;

            // 单一外观档：呼吸参数表保留分档接口，恒取 0 档。
            int professionIndex = 0;

            // 复位到基准姿势，再按状态叠加（状态间不会残留）。
            ResetPose();

            switch (state)
            {
                case CrewVisualState.Idle:
                    ApplyIdle(professionIndex);
                    if (_preparation > 0f) ApplyPreparation();
                    break;
                case CrewVisualState.Move:
                    ApplyMove();
                    break;
                case CrewVisualState.ThrowCharge:
                case CrewVisualState.ThrowRelease:
                case CrewVisualState.ThrowRecover:
                    ApplyThrow(state);
                    break;
                case CrewVisualState.Hit:
                    ApplyHit();
                    break;
                case CrewVisualState.JumpAir:
                    ApplyJumpAir();
                    break;
                case CrewVisualState.JumpLand:
                    ApplyJumpLand();
                    break;
                case CrewVisualState.KnockbackAir:
                    ApplyKnockbackAir();
                    break;
                case CrewVisualState.KnockedDown:
                    ApplyKnockedDown();
                    break;
                case CrewVisualState.BounceUp:
                    ApplyBounceUp();
                    break;
                case CrewVisualState.Death:
                    ApplyDeath();
                    break;
                case CrewVisualState.Drown:
                    ApplyDrown();
                    break;
            }

            if (!_dead && crew != null && (crew.IsGrounded || state == CrewVisualState.KnockbackAir) &&
                rig.Body != null && rig.TorsoPivot != null)
            {
                // 挤压会把模型变宽。按实际横截面抬起下缘，避免收身和落地的半径穿板。
                var axis = rig.Body.up;
                float rim = CrewMeshLibrary.BodyBottomRadius * rig.TorsoPivot.lossyScale.x
                    * Mathf.Sqrt(Mathf.Max(0f, 1f - axis.y * axis.y));
                var contact = rig.Body.localPosition;
                contact.y = Mathf.Max(contact.y, _bodyBasePosition.y + rim);
                rig.Body.localPosition = contact;
            }
            ApplyHitFlash();
        }

        void ResetPose()
        {
            if (rig.HeadPivot != null)
            {
                rig.HeadPivot.localPosition = _headBasePosition;
                rig.HeadPivot.localScale = _headBaseScale;
                rig.HeadPivot.localRotation = Quaternion.identity;
            }
            if (rig.TorsoPivot != null)
            {
                rig.TorsoPivot.localScale = _torsoBaseScale;
                rig.TorsoPivot.localRotation = Quaternion.identity;
            }
            if (rig.Body != null)
            {
                rig.Body.localPosition = _bodyBasePosition;
                rig.Body.localScale = _bodyBaseScale;
                rig.Body.localRotation = Quaternion.identity;
            }
            SetArmRotation(rig.ArmLPivot, 0f);
            SetArmRotation(rig.ArmRPivot, 0f);
            SetArmRotation(rig.LegLPivot, 0f);
            SetArmRotation(rig.LegRPivot, 0f);

            if (rig.HeldR != null && !rig.HeldR.gameObject.activeSelf)
                rig.HeldR.gameObject.SetActive(true);
        }

        void ApplySquashAndHeadSpring(float scaleY, float extraHeadOffsetY = 0f)
        {
            Vector3 squash = CrewMotionFeelRules.VolumePreservingScale(scaleY);

            if (rig.TorsoPivot != null)
                rig.TorsoPivot.localScale = Vector3.Scale(_torsoBaseScale, squash);

            if (rig.HeadPivot != null)
            {
                Vector3 headComp = CrewMotionFeelRules.CompensatedHeadScale(squash);
                rig.HeadPivot.localScale = Vector3.Scale(_headBaseScale, headComp);

                Vector3 p = _headBasePosition;
                p.y += _headLagY + extraHeadOffsetY;
                rig.HeadPivot.localPosition = p;
            }
        }

        void ClearPreparation()
        {
            _preparation = 0f;
            _preparationEffort = 0f;
        }

        void AdvancePreparation(float dt)
        {
            if (crew == null || _dead || _hitActive || _throwActive ||
                _motionMode != MotionMode.None || !crew.Alive || !crew.IsGrounded || crew.IsMoving())
            {
                ClearPreparation();
                return;
            }

            bool active = BattleApi.TryReadPawnPreparation(crew, out bool throwing, out float yaw, out float effort);
            if (active)
            {
                if (_preparation > 0f && _preparingThrow != throwing)
                    ClearPreparation();
                _preparationYaw = _preparation > 0f ? Mathf.MoveTowardsAngle(_preparationYaw, yaw, 480f * dt) : yaw;
                _preparationEffort = _preparation > 0f ? Mathf.MoveTowards(_preparationEffort, effort, 5f * dt) : effort;
                _preparingThrow = throwing;
            }
            _preparation = CrewAnimationRules.AdvancePreparation(_preparation, active, dt);
        }

        void ApplyPreparation()
        {
            CrewAnimationRules.SamplePreparation(_preparingThrow, _preparation, _preparationEffort,
                out float tilt, out float scaleY, out float headY);
            if (rig.Body != null)
            {
                // 通过世界方向得出倾斜轴，再回到 Visual 局部。倾斜接地保护仍由 ApplyPose 处理。
                Quaternion heading = Quaternion.Euler(0f, _preparationYaw, 0f);
                Quaternion lean = heading * Quaternion.Euler(tilt, 0f, 0f) * Quaternion.Inverse(heading);
                Quaternion parent = rig.Body.parent.rotation;
                rig.Body.localRotation = Quaternion.Inverse(parent) * lean * parent;
            }
            ApplySquashAndHeadSpring(scaleY, headY);
        }

        void ApplyJumpAir()
        {
            if (rig.Body != null)
            {
                // 朝向飞行方向 + 随竖直速度丝滑俯仰（不绕脚底狂转）。
                Quaternion yawRot = Quaternion.Euler(0f, _facingYawDegrees, 0f);
                Quaternion pitchRot = Quaternion.Euler(_currentPitchDegrees, 0f, 0f);
                rig.Body.localRotation = yawRot * pitchRot;
            }

            ApplySquashAndHeadSpring(_squashScaleY);
        }

        void ApplyJumpLand()
        {
            if (rig.Body != null)
            {
                Quaternion yawRot = Quaternion.Euler(0f, _facingYawDegrees, 0f);
                Quaternion pitchRot = Quaternion.Euler(_currentPitchDegrees, 0f, 0f);
                rig.Body.localRotation = yawRot * pitchRot;
            }

            ApplySquashAndHeadSpring(_squashScaleY);
        }

        void ApplyKnockbackAir()
        {
            if (rig.Body != null)
            {
                Quaternion rot = Quaternion.Euler(0f, _facingYawDegrees, 0f)
                    * Quaternion.Euler(_knockbackRollAngle, 0f, 0f);
                rig.Body.localRotation = rot;
                // 绕质心翻滚补偿位移，避免脚底枢轴甩圆规。
                rig.Body.localPosition = _bodyBasePosition + CrewMotionFeelRules.CenterPivotOffset(rot);
            }

            ApplySquashAndHeadSpring(_squashScaleY);
        }

        void ApplyKnockedDown()
        {
            if (rig.Body != null)
            {
                // 脚底接力，重心下压；保留球头和柱身的高度差。
                float settleT = CrewAnimationRules.SmoothStep(
                    _motionElapsed / Mathf.Max(0.05f, CrewMotionFeelRules.KnockedDownHoldSeconds * 0.45f));
                float tilt = Mathf.Lerp(_knockdownStartTilt, _knockdownTargetTilt, settleT);

                rig.Body.localRotation = Quaternion.Euler(0f, _facingYawDegrees, 0f)
                    * Quaternion.Euler(tilt, 0f, 0f);
                Vector3 p = _bodyBasePosition;
                p.y += CrewMotionFeelRules.KnockedDownLiftY(tilt);
                rig.Body.localPosition = p;
            }

            ApplySquashAndHeadSpring(_squashScaleY);
        }

        void ApplyBounceUp()
        {
            CrewMotionFeelRules.SampleBounceUpPose(
                _motionElapsed,
                Mathf.Abs(_knockdownTargetTilt),
                out float tiltAbs,
                out float hopY,
                out float scaleY);

            float tilt = _knockdownSign * tiltAbs;
            hopY *= Mathf.Lerp(.34f, 1f, _impactWeight);

            if (rig.Body != null)
            {
                rig.Body.localRotation = Quaternion.Euler(0f, _facingYawDegrees, 0f)
                    * Quaternion.Euler(tilt, 0f, 0f);
                Vector3 p = _bodyBasePosition;
                p.y += hopY;
                rig.Body.localPosition = p;
            }

            ApplySquashAndHeadSpring(scaleY);
        }

        void ApplyIdle(int professionIndex)
        {
            if (rig.Body != null)
                rig.Body.localRotation = Quaternion.Euler(0f, _facingYawDegrees, 0f);

            float breathScaleY = CrewAnimationRules.BreathTorsoScaleY(_time, professionIndex);
            float combinedScaleY = breathScaleY * _squashScaleY;
            float breathHeadOffset = CrewAnimationRules.BreathHeadOffsetY(_time, professionIndex);

            if (Mathf.Abs(_squashScaleY - 1f) > 1e-3f || Mathf.Abs(_headLagY) > 1e-4f)
            {
                ApplySquashAndHeadSpring(combinedScaleY, breathHeadOffset);
            }
            else
            {
                if (rig.TorsoPivot != null)
                {
                    Vector3 scale = _torsoBaseScale;
                    scale.y *= breathScaleY;
                    rig.TorsoPivot.localScale = scale;
                }
                if (rig.HeadPivot != null)
                {
                    Vector3 p = _headBasePosition;
                    p.y += breathHeadOffset;
                    rig.HeadPivot.localPosition = p;
                }
            }

            float swing = CrewAnimationRules.BreathArmSwing(_time, professionIndex);
            SetArmRotation(rig.ArmLPivot, swing);
            SetArmRotation(rig.ArmRPivot, -swing);
        }

        void ApplyMove()
        {
            if (rig.Body != null)
            {
                Vector3 p = _bodyBasePosition;
                p.y += CrewAnimationRules.MoveBob(_time);
                rig.Body.localPosition = p;
            }
            if (rig.TorsoPivot != null)
            {
                // 前倾（约定：正角 = 前倾，视觉上用 −X 旋转实现，见 CrewAnimationRules）。
                rig.TorsoPivot.localRotation = Quaternion.Euler(-CrewAnimationRules.MoveLeanDegrees, 0f, 0f);
            }

            SetArmRotation(rig.ArmLPivot, CrewAnimationRules.WalkArmSwing(_time, 1f));
            SetArmRotation(rig.ArmRPivot, CrewAnimationRules.WalkArmSwing(_time, -1f));
            SetArmRotation(rig.LegLPivot, CrewAnimationRules.WalkLegSwing(_time, 1f));
            SetArmRotation(rig.LegRPivot, CrewAnimationRules.WalkLegSwing(_time, -1f));
        }

        void ApplyThrow(CrewVisualState phase)
        {
            if (rig.Body != null)
                rig.Body.localRotation = Quaternion.Euler(0f, _facingYawDegrees, 0f);

            if (rig.TorsoPivot != null)
            {
                float lean = CrewAnimationRules.ThrowLeanDegrees(phase, PhaseElapsed(phase));
                rig.TorsoPivot.localRotation = Quaternion.Euler(-lean, 0f, 0f);
            }

            if (Mathf.Abs(_squashScaleY - 1f) > 1e-3f)
                ApplySquashAndHeadSpring(_squashScaleY);

            float arm = CrewAnimationRules.ThrowArmDegrees(phase, PhaseElapsed(phase));
            SetArmRotation(rig.ArmRPivot, arm);

            // 释放帧后手持物脱手（隐藏；实际弹体由战斗层出膛，见规格 §4/R-7）。
            if (rig.HeldR != null)
            {
                bool released = CrewAnimationRules.IsHeldItemReleased(phase, PhaseElapsed(phase));
                if (rig.HeldR.gameObject.activeSelf == released)
                    rig.HeldR.gameObject.SetActive(!released);
            }
        }

        float PhaseElapsed(CrewVisualState phase)
        {
            switch (phase)
            {
                case CrewVisualState.ThrowRelease: return _throwElapsed;
                case CrewVisualState.ThrowRecover: return _throwElapsed - CrewAnimationRules.ThrowReleaseSeconds;
                default: return 0f;
            }
        }

        void ApplyHit()
        {
            if (rig.TorsoPivot != null)
            {
                // 后仰 = 负的"前倾"，故取 +X 旋转。
                float recoil = CrewAnimationRules.HitRecoilDegreesAt(_hitElapsed);
                rig.TorsoPivot.localRotation = Quaternion.Euler(recoil, 0f, 0f);
            }
        }

        void ApplyDeath()
        {
            if (rig.Body == null) return;
            var sample = CrewExitMotion.Sample(_deadElapsed, _hasRunway);
            var spin = _hasRunway ? _fallYaw * Quaternion.Euler(sample.Angle, 0f, 0f)
                : Quaternion.AngleAxis(_deadElapsed * 290, Vector3.up);
            rig.Body.localRotation = spin;
            rig.Body.localPosition = _bodyBasePosition + Vector3.up * sample.Lift;
            rig.Body.localScale = _bodyBaseScale * sample.Scale;
            if (!_shedChips && _deadElapsed >= CrewExitMotion.BreakAt)
            {
                _shedChips = true;
                if (crew != null)
                    PawnImpactFx.Break(rig.Body.TransformPoint(Vector3.up * .92f), crew.TeamIndex);
            }
            if (_deadElapsed >= CrewAnimationRules.DeathTotalSeconds) FinishExit();
        }

        void ApplyDrown()
        {
            if (rig.Body == null) return;
            // 根已承接下沉位移与滚动，表现层只收束。越界没有液面，从质心内收。
            bool over = crew != null && crew.WentOutOfBounds;
            float end = over ? CrewExitMotion.VoidSeconds : CrewExitMotion.WaterSeconds;
            float t = Mathf.Clamp01(_deadElapsed / end);
            float scale = 1f - Mathf.SmoothStep(0f, 1f, t);
            rig.Body.localScale = _bodyBaseScale * scale;
            if (over) rig.Body.localPosition = _bodyBasePosition + Vector3.up * (1f - scale);
            if (t >= 1f) FinishExit();
        }

        void FinishExit()
        {
            _exitDone = true;
            rig.Body.gameObject.SetActive(false);
        }

        void ApplyHitFlash()
        {
            if (_outlineBinder == null)
                _outlineBinder = GetComponent<UnitOutlineBinder>();
            if (_outlineBinder == null)
                return;

            float strength = _hitActive ? CrewAnimationRules.HitFlashStrength(_hitElapsed) : 0f;
            _outlineBinder.SetColorFlash(strength);
        }

        static bool TryGetHorizontalYaw(Vector3 velocity, out float yawDegrees)
        {
            float sqr = velocity.x * velocity.x + velocity.z * velocity.z;
            if (sqr < 0.04f)
            {
                yawDegrees = 0f;
                return false;
            }
            yawDegrees = Mathf.Atan2(velocity.x, velocity.z) * Mathf.Rad2Deg;
            return true;
        }

        static void SetArmRotation(Transform pivot, float degrees)
        {
            if (pivot != null)
                pivot.localRotation = Quaternion.Euler(degrees, 0f, 0f);
        }
    }
}
