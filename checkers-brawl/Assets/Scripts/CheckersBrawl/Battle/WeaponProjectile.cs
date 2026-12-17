using CheckersBrawl.Combat;
using CheckersBrawl.Core;
using CheckersBrawl.Data;
using CheckersBrawl.Roguelike;
using UnityEngine;

namespace CheckersBrawl.Battle
{
    /// <summary>
    /// 标准炸弹弹体运行时（MonoBehaviour 薄壳）。
    ///
    /// 【单一弹体】普通武器共用通用路径，巨石在飞行后改为接触滚动：
    /// 抛出 → 重力弹道（<see cref="ProjectileProfile"/> 驱动的 PhysX 配置）→
    /// 撞地/静止引爆（<see cref="ProjectileTriggerRules"/> 桥接 <see cref="WeaponTriggerRules"/>）→
    /// <see cref="BattleController.ResolveExplosion"/> 结算爆炸（击退/固定抬升/邪恶度/连锁全在其内）。
    /// 巨石共用发射与 sweep，但只结算实体碾压，不走引信。
    ///
    /// 【分层】可测规则全在纯 C#：<see cref="ProjectileProfile"/>（标准口径 → PhysX 参数）、
    /// <see cref="ProjectileTriggerRules"/>（引爆判定桥）、<see cref="ProjectileLifetimeRules"/>（寿命）、
    /// <see cref="ProjectileSpawnPlanner"/>（生成计划）、<see cref="StandardBombRules"/>（数值单一规则源）。
    /// 本类只做：PhysX 配置、碰撞回调、逐帧组装触发上下文、引爆时调结算入口。
    ///
    /// 【程序化兜底】弹体可由 <c>BattleController.projectilePrefab</c> 提供；为空时由
    /// <see cref="BattleController"/> 用图元 + 颜色程序化构建，因此<b>既有场景无需重新装配</b>。
    ///
    /// 【3D 运动语义（见 docs/技术/3D空间模型对齐.md）】
    ///   · 竞技场是 <b>XZ 水平面</b>、重力沿 <b>-Y</b>：弹体在 X/Z 上惯性飞行、在 Y 上受重力。
    ///   · 刚体<b>只锁旋转、不锁位置</b>。
    ///
    /// 【Flash 帧口径】引爆判定输入（接触/静止）在物理步与渲染帧各取所长：
    ///   重力在 <c>FixedUpdate</c>（fixedDeltaTime=0.04 = Flash 25fps 帧）施加；
    ///   输入轮询（无点击引爆路径后已无）与出界/落水清退在 <c>Update</c>。
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    [DisallowMultipleComponent]
    public sealed partial class WeaponProjectile : MonoBehaviour
    {
        /// <summary>
        /// 视为「静止」的世界总速度阈值（Flash 0.2px/帧 ≈ 0.15625 米/秒，这里取 0.2 略宽）。
        /// </summary>
        const float RestSnapSpeed = 0.2f;

        /// <summary>通用弹体的出界判定的宽松边距（米）。</summary>
        const float OutOfMapMargin = 4f;

        [SerializeField] Rigidbody body;
        [SerializeField] Collider hitCollider;

        WeaponStats _stats;
        ProjectileProfile _profile;
        BattleController _battle;
        CrewBase _owner;
        Material _ownedMaterial;
        BoulderRoll _boulder;
        BoulderRollVisual _boulderView;
        System.Action<int, Vector3, float> _boulderStrike;

        bool _detonated;
        bool _initialized;
        bool _placed;
        bool _inFlight;
        Vector3 _position;
        Vector3 _velocity;
        Vector3 _halfExtents;
        int _ignoreCrewId = int.MinValue;
        float _friction;
        float _bounce;
        float _cherryAge;
        Vector3 _cherryApproach;
        global::CheckersBrawl.Data.WeaponTrigger _effectiveTrigger;
        bool _stopOnContact;
        int _launchFrame;
        bool _pendingClickDetonate;
        internal DieFace? Roll { get; set; }
        internal Transform DieVisual { get; set; }
        bool _fuseArmed;
        int _fuseFramesRemaining;
        int _ignoreProximityFrames;

        /// <summary>武器 id。</summary>
        public WeaponId WeaponId => _stats.Id;

        /// <summary>是否仍在本回合物理运动（用于 <see cref="BattleController.IsAnythingActive"/>）。</summary>
        public bool IsInFlight => !_detonated && _initialized && (_inFlight || IsGlowWarning);

        /// <summary>是否会在被爆炸命中时连锁引爆（数据锚 <c>Trigger</c> 含 OnExplosionHit 的武器保留此语义）。</summary>
        public bool TriggersOnBlast => _boulder == null && ProjectileTriggerRules.CanChainFromBlast(_stats.Trigger);

        /// <summary>外部输入层或测试请求在下一个物理步触发点击引爆（仅对带 OnClick 触发的武器有效）。</summary>
        public void RequestClickDetonate()
        {
            if (TryRequestParasolClose()) return;
            if (!_detonated && _initialized && _boulder == null && ProjectileTriggerRules.HasClickTrigger(_effectiveTrigger))
                _pendingClickDetonate = true;
        }

        bool CanReceiveClick(CrewBase acting) =>
            acting != null && _owner == acting && !_placed && IsInFlight && Time.frameCount > _launchFrame;

        internal bool CanClickBananaFor(CrewBase acting) =>
            _stats.Id == WeaponId.Banana && CanReceiveClick(acting) && !_pendingClickDetonate &&
            _boulder == null && ProjectileTriggerRules.HasClickTrigger(_effectiveTrigger);

        internal void RequestClickDetonateFor(CrewBase acting)
        {
            if (CanReceiveClick(acting)) RequestClickDetonate();
        }

        /// <summary>
        /// 把 3D 世界速度折算成 Flash「静止」判据需要的 (vx, vy)（px/帧）。
        ///   · vx = XZ 平面速度模长；vy = 世界 Y 速度 / FlashSpeedScale。
        /// 纯函数（不触实例状态），供无头测试直接验证口径。
        /// </summary>
        public static void FlashRestComponents(Vector3 worldVelocity, out float vx, out float vy)
        {
            Vector2 flat = LevelGeometry.ArenaVelocityToFlash(worldVelocity);
            vx = flat.magnitude;
            vy = worldVelocity.y / LevelGeometry.FlashSpeedScale;
        }

        void Awake()
        {
            if (body == null)
                body = GetComponent<Rigidbody>();
            if (hitCollider == null)
                hitCollider = GetComponent<Collider>();
        }

        /// <summary>由 <see cref="BattleController"/> 生成后初始化。</summary>
        public void Initialize(
            WeaponStats stats, BattleController battle, CrewBase owner, bool placed, Vector3 worldVelocity)
        {
            _stats = stats;
            _profile = ProjectileProfile.FromStats(stats);
            _battle = battle;
            _owner = owner;
            _detonated = false;
            _initialized = true;
            _placed = placed;
            _position = transform.position;
            _velocity = placed ? Vector3.zero : worldVelocity;
            _halfExtents = new Vector3(_profile.HalfWidth, _profile.HalfHeight, _profile.HalfDepth);
            _ignoreCrewId = owner != null ? owner.CrewId : int.MinValue;
            _inFlight = !placed;
            _launchFrame = Time.frameCount;
            _pendingClickDetonate = false;
            _fuseArmed = false;
            _fuseFramesRemaining = ProjectileTriggerRules.ProximityFuseFrames;
            _ignoreProximityFrames = ProjectileTriggerRules.ProximityIgnoreFrames;

            // 按武器数值表配置的触发条件分发，缺失时回落标准炸弹默认触发（接触/静止）。
            ProjectileContactRules.Resolve(stats.Id, out _friction, out _bounce);
            _effectiveTrigger = stats.Trigger != global::CheckersBrawl.Data.WeaponTrigger.None
                ? stats.Trigger
                : StandardBombRules.Trigger;
            _stopOnContact = (_effectiveTrigger & global::CheckersBrawl.Data.WeaponTrigger.OnContact) != 0;
            _cherryAge = 0f;
            _cherryApproach = worldVelocity;
            if (stats.Id == WeaponId.CherryBomb) _stopOnContact = false;

            if (body == null)
                body = GetComponent<Rigidbody>();
            if (hitCollider == null)
                hitCollider = GetComponent<Collider>();

            if (body != null)
            {
                body.mass = _profile.Mass;
                body.useGravity = false;
                body.constraints = RigidbodyConstraints.FreezeAll;
                // 运动由纯 C# 确定性步进器推进（与 TrajectoryPreview 逐帧同源），
                // 刚体设为 kinematic、碰撞体继续服务爆炸/连锁的 OverlapSphere 查询。
                // 与棋子装配一致：接管前停掉动态惯性；运动学刚体禁止写入 PhysX 速度。
                if (!body.isKinematic)
                {
                    body.velocity = Vector3.zero;
                    body.angularVelocity = Vector3.zero;
                    body.isKinematic = true;
                }
                body.interpolation = RigidbodyInterpolation.Interpolate;
            }

            // 不与投掷者自身碰撞，避免 Overlap/辅助碰撞误触发。
            if (hitCollider != null && owner != null && owner.BodyCollider != null)
                Physics.IgnoreCollision(hitCollider, owner.BodyCollider, true);

            gameObject.name = "WeaponProjectile_" + stats.DisplayName + (placed ? "_placed" : "");
            if (stats.Id == WeaponId.Boulder)
            {
                _boulder = new BoulderRoll(_ignoreCrewId);
                _boulderStrike = StrikeByBoulder;
                _boulderView = BoulderRollVisual.Attach(transform, _profile.HalfWidth);
            }
            InitializeBoardField();
        }

        void FixedUpdate()
        {
            if (!_initialized || _detonated)
                return;

            if (_boulder != null)
            {
                StepBoulder();
                return;
            }

            bool hitNow = false;
            BallisticHit hit = BallisticHit.None;

            if (!_placed)
            {
                float dt = Time.fixedDeltaTime > 0f ? Time.fixedDeltaTime : LevelGeometry.FrameSeconds;
                float gravityY = _profile.UsesGravity ? StandardThrowRules.LaunchGravityY * _profile.GravityScale : 0f;
                gravityY = PrepareParasolGravity(gravityY, dt);

                if (_battle != null)
                {
                    BattlePhysicsWorld world = _battle.PhysicsWorld;
                    hitNow = world.SimulateStep(
                        ref _position, ref _velocity, _halfExtents, gravityY, dt,
                        _ignoreCrewId, _stopOnContact, _friction, _bounce, out hit);
                }
                else
                {
                    _velocity.y += gravityY * dt;
                    _position += _velocity * dt;
                }

                if (body != null)
                    body.MovePosition(_position);
                else
                    transform.position = _position;
                transform.position = _position;

                if (hitNow && (hit.Kind == BallisticHitKind.Water || hit.Kind == BallisticHitKind.OutOfBounds))
                {
                    VanishFromMiss(hit.Kind, hit.SurfacePoint);
                    return;
                }

                HandleWaterAndBounds();
                if (_detonated)
                    return;
            }

            if (HandleBoardFieldStep(hitNow, hit)) return;
            if (HandleCherryContact(hitNow, hit)) return;

            // 通用邻近触发只处理未注册自有地面玩法的弹体。
            if (ProjectileTriggerRules.HasProximityFuse(_effectiveTrigger))
            {
                bool crewNear = HasMovingCrewWithinProximity();
                ProjectileTriggerRules.StepProximityFuse(
                    ref _fuseArmed, ref _fuseFramesRemaining, ref _ignoreProximityFrames, crewNear);
            }

            FlashRestComponents(_velocity, out float vx, out float vy);
            if (_placed || _velocity.sqrMagnitude < RestSnapSpeed * RestSnapSpeed)
            {
                vx = 0f;
                vy = 0f;
                if (!hitNow)
                    _inFlight = false;
            }
            else
            {
                _inFlight = true;
            }

            bool clickedNow = _pendingClickDetonate;
            _pendingClickDetonate = false;

            var context = new TriggerContext(
                hitNow, clicked: clickedNow, blastHit: false, vx, vy,
                fuseArmed: _fuseArmed, fuseFramesRemaining: _fuseFramesRemaining);
            if (ProjectileTriggerRules.ShouldDetonateThisFrame(_effectiveTrigger, context))
            {
                Detonate();
                return;
            }
        }

        void StepBoulder()
        {
            float dt = Time.fixedDeltaTime > 0f ? Time.fixedDeltaTime : LevelGeometry.FrameSeconds;
            if (!_inFlight)
            {
                if (_boulderView == null || !_boulderView.StepRetreat(dt)) Vanish();
                return;
            }

            Vector3 before = _position;
            BoulderRoll.Outcome result = _boulder.Step(_battle?.PhysicsWorld, ref _position, ref _velocity,
                _halfExtents, StandardThrowRules.LaunchGravityY * _profile.GravityScale, dt, _boulderStrike);
            if (body != null) body.MovePosition(_position);
            transform.position = _position;
            _boulderView?.Advance(_position - before);
            if (result == BoulderRoll.Outcome.Lost)
            {
                Vanish();
                return;
            }
            if (result == BoulderRoll.Outcome.Settled)
            {
                _inFlight = false;
                if (hitCollider != null) hitCollider.enabled = false;
            }
        }

        void StrikeByBoulder(int targetId, Vector3 push, float damage)
        {
            if (_battle == null) return;
            var crews = _battle.AllCrews;
            for (int i = 0; i < crews.Count; i++)
            {
                CrewBase target = crews[i];
                if (target == null || !target.Alive || target.CrewId != targetId) continue;
                // Give a forward shove, not continuing acceleration if already travelling with the stone.
                Vector3 direction = new Vector3(push.x, 0f, push.z).normalized;
                float alreadyMoving = Mathf.Max(0f, Vector3.Dot(target.CurrentVelocity, direction));
                float neededSpeed = Mathf.Max(0f, Vector3.Dot(push, direction) - alreadyMoving);
                target.ApplyImpulseDelta(direction * neededSpeed + Vector3.up * push.y);
                target.SubtractHealth(damage);
                break;
            }
        }

        bool HandleCherryContact(bool hitNow, in BallisticHit hit)
        {
            if (_stats.Id != WeaponId.CherryBomb) return false;
            _cherryAge += Time.fixedDeltaTime;
            _inFlight = true;
            if (hitNow && hit.Kind == BallisticHitKind.Floor && hit.Normal.y > .47f &&
                _battle != null && _battle.StartCherrySplit(_owner, hit.SurfacePoint, _cherryApproach))
                Vanish();
            else if (_cherryAge >= CherrySplitRules.MotherMaximumFlight)
                Vanish();
            return true;
        }

        void Update()
        {
            if (!_initialized || _detonated)
                return;

            if (DieVisual != null)
                DieVisual.Rotate(new Vector3(2, 3, 1), 510f * Time.deltaTime, Space.Self);


            HandleWaterAndBounds();
        }

        bool HasMovingCrewWithinProximity()
        {
            if (_battle == null)
                return false;

            float radius = ProjectileTriggerRules.ProximityRadiusUnits;
            float radiusSqr = radius * radius;
            Vector3 center = transform.position;
            var crews = _battle.AllCrews;
            for (int i = 0; i < crews.Count; i++)
            {
                CrewBase crew = crews[i];
                if (crew == null || !crew.Alive || !crew.IsMoving())
                    continue;
                if ((crew.transform.position - center).sqrMagnitude <= radiusSqr)
                    return true;
            }
            return false;
        }

        /// <summary>
        /// 移交运行期材质的所有权（仅程序化兜底外观路径调用；资产材质不走此口）。
        /// 材质随后在 <see cref="OnDestroy"/> 释放——Unity 不随 GameObject 自动回收 Material。
        /// </summary>
        public void AttachOwnedMaterial(Material material)
        {
            _ownedMaterial = material;
        }

        void OnDestroy()
        {
            _battle?.UnregisterProjectile(this);

            // 【资源释放防线】兜底材质是运行期 new 的孤儿资产，不随场景卸载自动释放——
            // 播放期 Destroy、编辑器 DestroyImmediate（与工程内其它运行期资源登记同一条口径）。
            if (_ownedMaterial == null)
                return;
            if (Application.isPlaying)
                Destroy(_ownedMaterial);
            else
                DestroyImmediate(_ownedMaterial);
            _ownedMaterial = null;
        }

        // ==================================================================
        // 出界 / 落水
        // ==================================================================

        void HandleWaterAndBounds()
        {
            if (_battle == null)
                return;

            // 落水即熄火消失（不引爆）：水面阈值方向无关（3D 空间模型对齐 §4）。
            if (LevelGeometry.IsBelowWater(transform.position.y, _battle.WaterWorldY))
            {
                VanishFromMiss(BallisticHitKind.Water, transform.position);
                return;
            }

            BattlePlan plan = _battle.Plan;
            if (plan == null)
                return;

            Vector3 p = transform.position;
            bool outOfMap = p.x < -OutOfMapMargin
                            || p.x > plan.WorldWidth + OutOfMapMargin
                            || p.z < -OutOfMapMargin
                            || p.z > plan.WorldDepth + OutOfMapMargin
                            || p.y < LevelGeometry.WaterSurfaceY - OutOfMapMargin;

            if (outOfMap)
                VanishFromMiss(BallisticHitKind.OutOfBounds, p);
        }

        /// <summary>离开场上（落水/出界）：标记已消费并销毁，避免同帧再走引爆逻辑。</summary>
        void Vanish(ThrowEndKind reason = ThrowEndKind.Other)
        {
            _detonated = true;
            if (reason == ThrowEndKind.Water && (_battle == null || !_battle.HasExitWater))
                reason = ThrowEndKind.Fall;
            FinishFeedback(reason);
            Destroy(gameObject);
        }

        // ------------------------------------------------------------------
        // 引爆
        // ------------------------------------------------------------------

        /// <summary>被爆炸命中触发连锁引爆（数据锚触发里带 OnExplosionHit 的武器；由 <see cref="BattleController.ResolveExplosion"/> 调用）。</summary>
        public void DetonateFromBlast()
        {
            if (_detonated || !TriggersOnBlast)
                return;
            // 直接引爆而非置标志等 Update 判定：爆炸回调发生在别处的事件栈里，
            // 本帧内弹体随即销毁，Update 不会再读到任何"被炸"标志。
            Detonate();
        }

        /// <summary>引爆：按武器表参数走 <see cref="BattleController.ResolveExplosion"/>，然后移除自身。</summary>
        void Detonate()
        {
            if (_detonated)
                return;
            _detonated = true;

            if (_battle != null && Roll?.Kind == DieKind.Percentile)
                _battle.ResolvePercentile(Roll.Value);
            else if (_battle != null && Roll?.IsDud != true)
            {
                ProjectileTriggerRules.ResolveExplosionParams(
                    _stats, out float explosionSize, out float explosionMaxDamage);
                CrewBase caster = _owner != null && _owner.Alive ? _owner : null;
                _battle.ResolveExplosion(
                    transform.position,
                    explosionSize,
                    Roll?.Score ?? explosionMaxDamage,
                    caster,
                    this);
                if (Roll?.GrantsBonus == true) _battle.QueueDiceBonus(transform.position);
            }

            FinishFeedback(_battle != null && Roll?.IsDud != true && Roll?.Kind != DieKind.Percentile
                ? ThrowEndKind.Burst : ThrowEndKind.Other);
            EventBus.Publish(BattleEvents.ProjectileDetonated, new ProjectileDetonatedPayload(
                _stats.Id, transform.position));

            Destroy(gameObject);
        }
    }
}
