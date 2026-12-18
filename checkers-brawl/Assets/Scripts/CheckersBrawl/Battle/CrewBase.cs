using System;
using System.Collections.Generic;
using CheckersBrawl.Core;
using CheckersBrawl.Combat;
using CheckersBrawl.Data;
using CheckersBrawl.Visual;
using UnityEngine;

namespace CheckersBrawl.Battle
{
    /// <summary>
    /// 战斗中的单位运行时（3D 语义）。
    ///
    /// 【对应章节】§4.1（maxHealth 100 / weight 1 / evilness / canThrow / canShoot）、
    ///             §4.4（SubtractHealth 四舍五入、死亡、<b>落水即死全局规则</b>）、
    ///             §3.4（单回合两阶段行动经济）、§3.2（回合开始 evilness/action 复位、保底武器）。
    ///
    /// 【3D 物理口径】
    ///   · 用 <see cref="Rigidbody"/>，重力交给 PhysX（<c>useGravity</c> + <c>Physics.gravity</c>），
    ///     不逐帧改 velocityY。
    ///   · 速度换算统一走 <see cref="LevelGeometry"/>（预览与实弹同源）。
    ///   · 竞技场是 XZ 水平面（地面顶面 y=0，重力沿 -Y），位置**不**约束、只锁旋转保持直立
    ///     ——见 docs/技术/3D空间模型对齐.md。
    ///   · 保底武器由 <see cref="ResetForTurnStart"/> 调用 <see cref="WeaponInventory.EnsureFallbackWeapon"/> 完成。
    ///   · 落地翻滚 / 落水死亡演出（参考原版玩法数值）：刚体旋转保持冻结，
    ///     翻滚与演出全部作用在运行时创建的视觉滚动 Pivot 上（<see cref="RollRules"/> 出换算，
    ///     本类只做接地检测与 Rigidbody 线速度 / 视觉 Transform 的胶水）。
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class CrewBase : MonoBehaviour
    {
        [Header("身份（运行时由 BattleController.Initialize 覆盖）")]
        [SerializeField] string crewType = "redCrew";
        [SerializeField] int teamIndex;
        [SerializeField] int luck = CrewCatalog.DefaultLuck;
        [SerializeField] int maxHealth = CrewCatalog.MaxHealth;

        [Header("物理")]
        [SerializeField] float weight = CrewCatalog.Weight;
        [SerializeField] Rigidbody body;
        [SerializeField] Collider bodyCollider;
        [Tooltip("是否约束旋转（保持直立）。位置**不**约束——3D 化后 XZ 水平面都能动，见 Awake。")]
        [SerializeField] bool freezeRotation = true;

        [Header("视觉（表现层，不参与玩法判定）")]
        [Tooltip("代码驱动动画组件；留空则 Awake 时从子节点抓。仅用于投掷/受击的表现通知。")]
        [SerializeField] CrewVisualAnimator visualAnimator;

        [Header("落地翻滚（忠实转写 Flash 逆向）")]
        [Tooltip("总开关：关闭后无翻滚、无落地弹跳/摩擦转写、无落水旋转演出。")]
        [SerializeField] bool enableRolling = true;

        int _crewId = -1;
        int _health;
        bool _alive;
        int _evilness;
        ActionState _action = ActionState.Start;
        WeaponInventory _inventory = new WeaponInventory();
        bool _selected;
        bool _hovered;
        bool _thrown;
        bool _extraJump;
        bool _reducesKnockback;
        bool _weaponFired;
        CoinVolley _coins;

        // ---- 确定性物理（绑定 BattleController 后切入，与弹体同源走 BattlePhysicsWorld）----
        BattleController _battle;
        Vector3 _simPosition;
        Vector3 _simVelocity;
        bool UseDeterministicPhysics => _battle != null;

        // ---- 落地翻滚 / 落水演出（规则全在 RollRules，这里只存推进状态）----
        Transform _rollPivot;                // 视觉滚动枢轴（Awake 运行时包在 Visual 与 Body 之间）
        Quaternion _rollRotation = Quaternion.identity;
        Quaternion _prevRollRotation = Quaternion.identity;
        float _rollAngle;                    // 标量滚动角（度；语义见 RollRules 类头）
        float _groundDampPendingSeconds;     // 接地阻尼的步进余数
        bool _groundContactQueued;           // OnCollision* 队列的"法线朝上接触"，下一物理步消费
        bool _isGrounded;                    // 最近一个物理步是否接地
        bool _jumpActive;                    // 主动跳跃飞行中（不走旧脚底狂转，落地直落不乱弹）
        float _jumpGraceSeconds;             // 起跳离地保护窗口，防首帧脚底残余接触误判落地
        bool _blastKnockbackActive;          // 被爆炸轰飞中（交由视觉层绕质心翻滚 + 倒地弹起）
        float _knockbackGraceSeconds;        // 被炸离地保护窗口
        float _lastImpactDownSpeed;          // 最近一次落地前的竖直下落速度（正值，供果冻压扁）
        Vector3 _preStepVelocity;            // 本物理步步前速度（反弹用它近似碰撞前 vy）
        bool _drownPerforming;               // 落水死亡旋转下沉演出进行中
        float _drownSpinSpeed;               // 演出角速度（度/秒，落水瞬间定格）
        Vector3 _drownSpinAxis = Vector3.forward;
        /// <summary>接触点临时列表（grow-only）：OnCollision* 每物理帧都触发，<c>collision.contacts</c>
        /// 每次分配新 <c>ContactPoint[]</c>，改用预分配列表 + <see cref="Collision.GetContacts"/>。</summary>
        readonly List<ContactPoint> _contactScratch = new List<ContactPoint>(8);

        /// <summary>"法线朝上"的接触判定阈：normal.y ≥ 0.5（约 ≤60° 斜面按地面处理，提案）。</summary>
        const float GroundNormalMinUp = 0.5f;

        /// <summary>起跳/被炸离地保护时长（秒），避免首物理帧仍挨着地面立即误触发落地。</summary>
        const float LaunchGroundGraceSeconds = 0.06f;

        /// <summary>被炸飞判定进入「趴地停顿」的接地最大水平速度阈值（m/s）。</summary>
        const float KnockbackSettleHorizontalSpeed = 1.6f;

        /// <summary>是否处于接地状态（供表现层判断空中/地面）。</summary>
        public bool HasExtraJump => _extraJump;
        public bool ReducesKnockback => _reducesKnockback;

        public bool IsGrounded => _isGrounded;

        /// <summary>当前物理步的世界速度。战斗中的运动学刚体仅同步位置。</summary>
        public Vector3 CurrentVelocity => UseDeterministicPhysics
            ? _simVelocity
            : (body != null ? body.velocity : Vector3.zero);

        /// <summary>是否处于主动跳跃飞行中。</summary>
        public bool IsJumping => _jumpActive;

        /// <summary>是否处于被爆炸轰飞过程中。</summary>
        public bool IsBlastKnockback => _blastKnockbackActive;

        /// <summary>角色运行时唯一 id（由 BattleController 分配）。</summary>
        public int CrewId => _crewId;

        /// <summary>队伍索引：0 = 红队（team1），1 = 蓝队（team2）。</summary>
        public int TeamIndex => teamIndex;

        /// <summary>队伍编号：1 / 2（teamIndex + 1）。</summary>
        public int TeamNumber => teamIndex + 1;

        /// <summary>原版导出符号名（§4.2）。</summary>
        public string CrewType => crewType;

        /// <summary>AI 随机投掷次数基数（§4.1）。</summary>
        public int Luck => luck;

        /// <summary>重量（§4.1 = 1；击退不乘体重）。</summary>
        public float Weight => weight;

        /// <summary>当前生命值。</summary>
        public int Health => _health;

        /// <summary>含物件加成的最大生命值。</summary>
        public int MaxHealth => maxHealth;

        internal void SetRunBonuses(int healthBonus, bool extraJump, bool reducesKnockback)
        {
            maxHealth = CrewCatalog.MaxHealth + healthBonus;
            _health = maxHealth;
            _extraJump = extraJump;
            _reducesKnockback = reducesKnockback;
        }

        /// <summary>是否存活。</summary>
        public bool Alive => _alive;

        /// <summary>邪恶度（§3.2 每回合清零；§5.3 被爆炸命中累加 falloff）。</summary>
        public int Evilness => _evilness;

        /// <summary>本回合行动经济状态（§3.4）。</summary>
        public ActionState CurrentAction => _action;

        public int CoinThrowsRemaining => _coins.Remaining;

        /// <summary>是否已被抛出（表现层标记）。</summary>
        public bool Thrown => _thrown;

        /// <summary>是否已使用武器（表现层标记）。</summary>
        public bool WeaponFired => _weaponFired;

        /// <summary>武器背包（§5.5）。</summary>
        public WeaponInventory Inventory => _inventory;

        /// <summary>是否被玩家选中。</summary>
        public bool Selected => _selected;

        /// <summary>是否处于鼠标悬停。</summary>
        public bool Hovered => _hovered;

        /// <summary>刚体引用。</summary>
        public Rigidbody Body => body;

        /// <summary>碰撞体引用。</summary>
        public Collider BodyCollider => bodyCollider;

        /// <summary>碰撞体中心相对单位根（transform.position）的世界偏移；圆柱碰撞体中心在根上方。</summary>
        public Vector3 ColliderCenterOffset
        {
            get
            {
                if (bodyCollider == null)
                    return Vector3.zero;
                Vector3 localCenter;
                if (bodyCollider is BoxCollider box)
                    localCenter = box.center;
                else if (bodyCollider is CapsuleCollider capsule)
                    localCenter = capsule.center;
                else
                    return Vector3.zero;
                return bodyCollider.transform.TransformPoint(localCenter) - transform.position;
            }
        }

        /// <summary>确定性物理/障碍盒使用的碰撞体中心（世界坐标）。</summary>
        public Vector3 PhysicsCenter => transform.position + ColliderCenterOffset;

        /// <summary>单位碰撞体世界空间半尺寸（供确定性物理扫掠与预览障碍检测共用）。</summary>
        public Vector3 WorldHalfExtents
        {
            get
            {
                Vector3 scale = transform.lossyScale;
                if (bodyCollider is BoxCollider box)
                {
                    return new Vector3(
                        Mathf.Max(0.05f, Mathf.Abs(box.size.x * scale.x) * 0.5f),
                        Mathf.Max(0.05f, Mathf.Abs(box.size.y * scale.y) * 0.5f),
                        Mathf.Max(0.05f, Mathf.Abs(box.size.z * scale.z) * 0.5f));
                }
                if (bodyCollider is CapsuleCollider cap)
                {
                    float r = Mathf.Abs(cap.radius * Mathf.Max(scale.x, scale.z));
                    float h = Mathf.Abs(cap.height * scale.y) * 0.5f;
                    return new Vector3(Mathf.Max(0.05f, r), Mathf.Max(0.05f, h), Mathf.Max(0.05f, r));
                }
                return new Vector3(
                    LevelGeometry.PixelsToUnits(6f),
                    LevelGeometry.UnitPivotHeight,
                    LevelGeometry.PixelsToUnits(6f));
            }
        }

        /// <summary>生命值变化（本地事件，仅血条/UI 关心）。</summary>
        public event Action<CrewBase, int, int> HealthChanged;

        /// <summary>死亡（本地事件；同时通过 EventBus 广播 <see cref="BattleEvents.CrewDied"/>）。</summary>
        public event Action<CrewBase> Died;

        void Awake()
        {
            // 同对象自动绑定，避免 Inspector 漏拖；不是跨模块 GetComponent。
            if (body == null)
                body = GetComponent<Rigidbody>();
            if (bodyCollider == null)
                bodyCollider = GetComponent<Collider>();
            if (visualAnimator == null)
                visualAnimator = GetComponentInChildren<CrewVisualAnimator>(true);

            // 选中标记（头顶小血条）：自挂载，Prefab/场景零改动即可生效。
            if (GetComponent<SelectionHealthBar>() == null)
                gameObject.AddComponent<SelectionHealthBar>();

            if (freezeRotation && body != null)
            {
                // 只锁旋转（保持直立），**不锁位置**：3D 化后竞技场是 XZ 水平面，角色要能沿 X 和 Z 两个
                // 方向被抛飞/滑行。FreezePositionZ 会把深度方向焊死（2D 侧视时代的约束，
                // 详见 docs/技术/3D空间模型对齐.md）。
                body.constraints = RigidbodyConstraints.FreezeRotationX
                                   | RigidbodyConstraints.FreezeRotationY
                                   | RigidbodyConstraints.FreezeRotationZ;
            }

            _health = maxHealth;
            _alive = true;
            if (body != null)
                body.interpolation = RigidbodyInterpolation.Interpolate;

            // 落地翻滚：运行时在 Visual 与 Body 之间包一层滚动 Pivot（不改 CrewVisualPrefabBuilder 产物）。
            if (enableRolling)
                CreateRollPivot();
        }

    /// <summary>
    /// 在 <c>CrewVisualRig</c> 的 Visual 与 Body 之间插入滚动 Pivot。
    /// Pivot 只负责把 Body 子树的**世界缩放归一到竖轴基准**（任意刚体旋转不产生剪切；
    /// 静止时 Body 的世界矩阵与插入前完全一致，<see cref="CrewVisualAnimator"/> 对 rig.Body
    /// 的读写无感知）。
    ///
    /// 【为什么不能取 Visual localScale 的逐分量倒数】那会把装配器侧的补偿二次抵消：
    /// 预制体链条 = 根(1,1,1) × Visual(1,1,1) = (1,1,1)（视觉世界缩放恒均匀），
    /// 倒数层在这里是单位缩放的恒等操作，Body 子树世界缩放不被二次缩放。
    /// </summary>
    void CreateRollPivot()
    {
        if (_rollPivot != null)
            return;

        CrewVisualRig rig = GetComponentInChildren<CrewVisualRig>(true);
        if (rig == null || rig.Body == null)
            return;

        Transform visual = rig.transform;
        Vector3 visualWorld = visual.lossyScale;

        // 以竖轴为基准把 XZ 拉平：Body 子树世界缩放 = (基准, 基准, 基准)，均匀无剪切。
        float refScale = visualWorld.y;
        _rollPivot = new GameObject("RollPivot").transform;
        _rollPivot.SetParent(visual, false);
        _rollPivot.localPosition = Vector3.zero;
        _rollPivot.localRotation = Quaternion.identity;
        _rollPivot.localScale = new Vector3(
            visualWorld.x > 1e-5f ? refScale / visualWorld.x : 1f,
            1f,
            visualWorld.z > 1e-5f ? refScale / visualWorld.z : 1f);

        rig.Body.SetParent(_rollPivot, false);
    }

        /// <summary>
        /// 由 <see cref="BattleController"/> 按出战计划初始化（§4.1 共享属性 + §5.5 初始武器）。
        /// </summary>
        public void Initialize(int crewId, in SpawnPlanEntry entry)
        {
            _crewId = crewId;
            crewType = entry.TypeName;
            teamIndex = entry.TeamIndex;
            luck = entry.Luck;

            SetRunBonuses(0, false, false);
            weight = CrewCatalog.Weight;         // §4.1 统一 1
            _alive = true;
            _evilness = 0;
            _action = ActionState.Start;
            _coins.Finish();
            _inventory = new WeaponInventory(entry.InitialWeapons);
            Drowned = false;
            WentOutOfBounds = false;
            _sinkSeconds = 0f;
            if (bodyCollider != null) bodyCollider.enabled = true;

            // 翻滚/演出状态复位（战斗重建时不得残留上一场的滚动角与落水演出）。
            _drownPerforming = false;
            _jumpActive = false;
            _jumpGraceSeconds = 0f;
            _blastKnockbackActive = false;
            _knockbackGraceSeconds = 0f;
            _isGrounded = false;
            _lastImpactDownSpeed = 0f;
            SnapRollUpright();
            if (visualAnimator != null)
                visualAnimator.ResetForSpawn();

            transform.position = entry.WorldPosition;
            _simPosition = PhysicsCenter;
            _simVelocity = Vector3.zero;
            gameObject.name = entry.TypeName + "_T" + entry.TeamIndex + "_" + crewId;

            ApplyBodyMode();
        }

        /// <summary>
        /// 绑定战斗控制器后切入 <see cref="BattlePhysicsWorld"/> 确定性步进轨道：
        /// 刚体设为 kinematic（隔离场景装饰物理件，碰撞体继续服务爆炸与拾取查询）。
        /// 未调用本方法时保留原 PhysX 动态刚体路径，兼容孤立单测。
        /// </summary>
        public void AttachBattle(BattleController battle)
        {
            _battle = battle;
            _simPosition = PhysicsCenter;
            _simVelocity = Vector3.zero;
            ApplyBodyMode();
        }

        void ApplyBodyMode()
        {
            if (body == null)
                return;

            if (UseDeterministicPhysics)
            {
                body.useGravity = false;
                body.constraints = RigidbodyConstraints.FreezeAll;
                // 先清理动态刚体的惯性，已绑定模拟的刚体禁止再写 PhysX 速度。
                if (!body.isKinematic)
                {
                    body.velocity = Vector3.zero;
                    body.angularVelocity = Vector3.zero;
                    body.isKinematic = true;
                }
                body.interpolation = RigidbodyInterpolation.Interpolate;
            }
            else
            {
                body.isKinematic = false;
                body.useGravity = true;
                if (freezeRotation)
                {
                    body.constraints = RigidbodyConstraints.FreezeRotationX
                                       | RigidbodyConstraints.FreezeRotationY
                                       | RigidbodyConstraints.FreezeRotationZ;
                }
                body.velocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
        }

        // ------------------------------------------------------------------
        // §4.4 生命 / 死亡 / 落水
        // ------------------------------------------------------------------

        /// <summary>
        /// §4.4 <c>subtractHealth</c>：<c>health -= round(amount)</c>；≤0 则置 0 并死亡。
        /// AS2 <c>Math.round</c> 是四舍五入（.5 向上），这里用 <c>floor(x+0.5)</c> 精确对齐。
        /// </summary>
        /// <returns>本次是否导致死亡。</returns>
        public bool SubtractHealth(float amount)
        {
            if (!_alive)
                return false;

            int rounded = Mathf.FloorToInt(amount + 0.5f);
            int previous = _health;
            _health -= rounded;
            if (_health <= 0)
            {
                _health = 0;
                PublishHealthChanged(rounded, previous);
                Kill();
                return true;
            }

            PublishHealthChanged(rounded, previous);
            if (visualAnimator != null)
                visualAnimator.NotifyHit();
            return false;
        }

        /// <summary>血量变动广播（血量回调 + 受击事件）：死亡/存活两分支同序同参，
        /// 收拢一处防两份拷贝各自漂移。</summary>
        void PublishHealthChanged(int rounded, int previous)
        {
            HealthChanged?.Invoke(this, _health, maxHealth);
            EventBus.Publish(BattleEvents.CrewDamaged, new CrewDamagedPayload(
                _crewId, teamIndex, rounded, _health, maxHealth, Mathf.Max(0, previous - _health)));
        }

        /// <summary>直接死亡（§4.4；也用于落水）。幂等。</summary>
        public void Kill()
        {
            if (!_alive)
                return;

            _alive = false;
            _coins.Finish();
            _selected = false;
            _hovered = false;

            if (bodyCollider != null) bodyCollider.enabled = false;
            if (!Drowned) SnapRollUpright();
            if (visualAnimator != null) visualAnimator.NotifyDeath(Drowned);

            var cause = WentOutOfBounds ? CrewExitKind.OutOfBounds : EnteredWater ? CrewExitKind.Water
                : Drowned ? CrewExitKind.Fall
                : _health == 0 ? CrewExitKind.Health : CrewExitKind.None;
            var exit = new CrewDiedPayload(_crewId, teamIndex, crewType, cause, _health, transform.position);
            Died?.Invoke(this);
            EventBus.Publish(BattleEvents.CrewDied, exit);
        }

        /// <summary>
        /// §4.4 落水即死（<b>全局规则</b>）：世界 y 低于水面世界 y 即死亡。
        /// </summary>
        /// <returns>本次调用是否触发落水死亡。</returns>
        public bool CheckWaterDeath(float waterWorldY)
        {
            if (!_alive)
                return false;

            if (LevelGeometry.IsBelowWater(transform.position.y, waterWorldY))
            {
                Drowned = true;   // 表现层据此播"下沉"而不是"倒地"
                BeginDrownPerformance();   // 落水死亡旋转下沉演出（参考 Character.as:164-180）
                Kill();
                return true;
            }

            return false;
        }

        /// <summary>§5.3 累加邪恶度（施暴者）；§3.2 每回合开始时清零。</summary>
        public void AddEvilness(float amount)
        {
            if (amount <= 0f)
                return;
            _evilness += Mathf.RoundToInt(amount);
        }

        // ------------------------------------------------------------------
        // §3.2 / §3.4 回合与行动
        // ------------------------------------------------------------------

        /// <summary>
        /// §3.2 startTurn 对单个角色的重置：行动经济复位、evilness = 0、补保底武器、取消选中/装备。
        /// </summary>
        public void ResetForTurnStart()
        {
            _action = ActionState.Start;
            _coins.Finish();
            _evilness = 0;
            _thrown = false;
            _weaponFired = false;
            _inventory.Unequip();
            _inventory.EnsureFallbackWeapon();
            _jumpActive = false;
            _jumpGraceSeconds = 0f;
            _blastKnockbackActive = false;
            _knockbackGraceSeconds = 0f;
            // 瞄准保护：单位成为当前行动者时滚动角必须已归零。
            // 原版靠落地接触阻尼自然收敛；这里在回合边界主动补一个保证（空中被开回合的边角情况也归零）。
            SnapRollUpright();
            if (visualAnimator != null)
                visualAnimator.ResetMotionState();
        }

        /// <summary>主动跳跃后锁定行动者，由回合规则决定能否再跳。</summary>
        public void MarkThrowSelf()
        {
            _action = TurnRules.ApplyThrowSelf(_action, _extraJump);
            _thrown = true;
            StartJumpMotion();
        }

        /// <summary>影偶只执行一次物理跳跃；不持有输入，也不消费被命中者的回合动作。</summary>
        internal void BeginForcedJump(Vector3 velocity)
        {
            ApplyLaunchVelocity(velocity);
            StartJumpMotion();
        }

        void StartJumpMotion()
        {
            _jumpActive = true;
            _jumpGraceSeconds = LaunchGroundGraceSeconds;
            _blastKnockbackActive = false;
            _knockbackGraceSeconds = 0f;
            _isGrounded = false;
            _lastImpactDownSpeed = 0f;
            SnapRollUpright();
            if (visualAnimator != null)
            {
                visualAnimator.NotifyJumpLaunch(CurrentVelocity);
            }
        }

        /// <summary>提交一次普通武器动作；金币使用独立的连续投掷入口。</summary>
        public bool MarkUseWeapon(out WeaponId usedWeapon)
        {
            usedWeapon = default;
            if (!_alive || !_action.CanShoot || !_inventory.TryGetEquipped(out var equipped)
                || equipped == WeaponId.PiecesOfEight)
                return false;

            usedWeapon = equipped;
            _inventory.ConsumeEquipped();
            CommitThrowAction();
            LocalDuelTrace.Paid(this, usedWeapon);
            return true;
        }

        internal bool TryReleaseCoin()
        {
            bool first = _coins.Remaining == 0;
            if (!_alive || !_coins.TryRelease(_inventory, _action.CanShoot))
                return false;
            if (first)
            {
                CommitThrowAction();
                LocalDuelTrace.Paid(this, WeaponId.PiecesOfEight);
            }
            else if (visualAnimator != null)
                visualAnimator.NotifyThrow();
            return true;
        }

        internal void FinishCoinVolley() => _coins.Finish();

        internal void CommitThrowAction()
        {
            _action = TurnRules.ApplyUseWeapon(_action);
            _weaponFired = true;
            if (visualAnimator != null)
                visualAnimator.NotifyThrow();
        }

        /// <summary>§3.4 点 end go：立即结束回合。</summary>
        public void MarkEndGo()
        {
            _action = TurnRules.ApplyEndGo(_action);
            _coins.Finish();
        }

        // ------------------------------------------------------------------
        // 选中 / 悬停（§4.5）
        // ------------------------------------------------------------------

        /// <summary>设置选中状态（描边表现由外部渲染层负责，这里只维护状态位）。</summary>
        public void SetSelected(bool value)
        {
            _selected = value;
        }

        /// <summary>设置悬停状态。</summary>
        public void SetHover(bool value)
        {
            _hovered = value;
        }

        // ------------------------------------------------------------------
        // 物理（§5.1 / §5.3）
        // ------------------------------------------------------------------

        /// <summary>
        /// §5.1 施加初速（米制重立后接口）。传**完整世界初速向量**——由
        /// <see cref="StandardThrowRules.LaunchVelocity"/> 从三参数合成，与弹体生成、轨迹预览
        /// 同一份值（「预览 = 实弹」的不变量落在调用方传同一向量上）。
        /// 使用 <see cref="ForceMode.Impulse"/>：Δv = impulse / mass，与质量无关。
        /// </summary>
        public void ApplyLaunchVelocity(Vector3 worldVelocity)
        {
            if (worldVelocity == Vector3.zero)
                return;

            if (UseDeterministicPhysics)
            {
                _simPosition = PhysicsCenter;
                _simVelocity = worldVelocity;
                _preStepVelocity = worldVelocity;
                return;
            }

            if (body == null || body.isKinematic)
                return;

            // 直接赋初速而非 ForceMode.Impulse 排队，避免与预览积分产生 1 物理帧起跳相位差
            body.WakeUp();
            body.velocity = worldVelocity;
            _preStepVelocity = worldVelocity;
        }

        /// <summary>
        /// §5.3 施加击退速度增量。传入的已是 Unity 世界向量
        /// （由 BattleController 用 <see cref="LevelGeometry.FlashVelocityDeltaToArena"/> 换算而来）。
        /// </summary>
        public void ApplyImpulseDelta(Vector3 worldDeltaVelocity, bool reportPushOnly = false)
        {
            if (_reducesKnockback)
                worldDeltaVelocity *= 0.5f;

            if (UseDeterministicPhysics)
            {
                _simPosition = PhysicsCenter;
                _simVelocity += worldDeltaVelocity;
            }
            else
            {
                if (body == null || body.isKinematic)
                    return;

                body.WakeUp();
                body.AddForce(worldDeltaVelocity * body.mass, ForceMode.Impulse);
            }

            if (reportPushOnly && _alive && worldDeltaVelocity.sqrMagnitude >= .04f)
                EventBus.Publish(BattleEvents.CrewPushed,
                    new CrewPushedPayload(_crewId, teamIndex, transform.position));

            if (CrewMotionFeelRules.ShouldTriggerBlastKnockback(worldDeltaVelocity))
            {
                _blastKnockbackActive = true;
                _knockbackGraceSeconds = LaunchGroundGraceSeconds;
                _jumpActive = false;
                _jumpGraceSeconds = 0f;
                _isGrounded = false;
                _lastImpactDownSpeed = 0f;
                SnapRollUpright();
                if (visualAnimator != null)
                    visualAnimator.NotifyBlastKnockback(worldDeltaVelocity);
            }
        }

        /// <summary>是否处于可见运动（供 TurnManager 的 inactivity 判定）。
        /// 阈值默认取 <see cref="WeaponTriggerRules.AtRestSqrMagnitudeEpsilon"/>（3D 侧静止判据，无逆向出处）。</summary>
        public bool IsMoving(float thresholdSqr = WeaponTriggerRules.AtRestSqrMagnitudeEpsilon)
        {
            if (UseDeterministicPhysics)
                return !_drownPerforming && _simVelocity.sqrMagnitude > thresholdSqr;

            if (body == null)
                return false;
            if (body.IsSleeping())
                return false;
            return body.velocity.sqrMagnitude > thresholdSqr;
        }

        // ------------------------------------------------------------------
        // 落地翻滚 / 落水演出（换算与推进规则全在 RollRules）
        // ------------------------------------------------------------------

        /// <summary>
        /// 物理步推进：
        ///   · 绑定 <see cref="BattleController"/> 时走 <see cref="CrewPhysicsRules.SimulateStep"/> 确定性步进
        ///     与边界/落水判定；未绑定时保留 PhysX 兜底。
        ///   · 主动跳跃与被炸击飞期间不走旧 48°/s 脚底狂转，交由 <see cref="CrewVisualAnimator"/>
        ///     在渲染帧丝滑驱动（跳跃抛物线姿态 / 绕质心翻滚与倒地弹起）；
        ///   · 地面线性摩擦与落水演出照常按 <see cref="RollRules"/> 推进；
        ///   · 视觉旋转只写 <c>_prevRollRotation → _rollRotation</c>，由 <see cref="Update"/> 帧间插值。
        /// </summary>
        void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime > 0f ? Time.fixedDeltaTime : LevelGeometry.FrameSeconds;

            if (UseDeterministicPhysics)
            {
                if (_drownPerforming)
                {
                    AdvanceDrownPerformance();
                    return;
                }

                if (!_alive)
                    return;

                Vector3 centerOffset = ColliderCenterOffset;
                _simPosition = transform.position + centerOffset;
                _preStepVelocity = _simVelocity;

                CrewPhysicsRules.SimulateStep(
                    _battle.PhysicsWorld,
                    ref _simPosition,
                    ref _simVelocity,
                    WorldHalfExtents,
                    dt,
                    _crewId,
                    out bool groundedDet,
                    out bool hitWater,
                    out bool outOfBounds, jumping: _jumpActive);

                Vector3 rootPosition = _simPosition - centerOffset;
                if (body != null)
                    body.MovePosition(rootPosition);
                transform.position = rootPosition;

                if (hitWater)
                {
                    CheckWaterDeath(_battle.WaterWorldY);
                    return;
                }
                if (outOfBounds)
                {
                    Drowned = true;
                    WentOutOfBounds = true;
                    _simVelocity = Vector3.zero;
                    Kill();
                    return;
                }

                UpdateGroundState(_simVelocity, groundedDet, dt, applyPhysXFriction: false);
                return;
            }

            bool grounded = _groundContactQueued;
            _groundContactQueued = false;
            if (body != null && !body.isKinematic)
                _preStepVelocity = body.velocity;   // 物理步步前速度；反弹与落地压扁用它近似碰撞前 vy

            if (_drownPerforming)
            {
                if (enableRolling && _rollPivot != null)
                    AdvanceDrownPerformance();
                return;
            }

            if (body == null || body.isKinematic)
                return;

            UpdateGroundState(body.velocity, grounded, dt, applyPhysXFriction: true);
        }

        void UpdateGroundState(Vector3 velocity, bool grounded, float dt, bool applyPhysXFriction)
        {
            _isGrounded = grounded;
            _jumpGraceSeconds = Mathf.Max(0f, _jumpGraceSeconds - dt);
            _knockbackGraceSeconds = Mathf.Max(0f, _knockbackGraceSeconds - dt);
            _prevRollRotation = _rollRotation;
            Vector3 flat = new Vector3(velocity.x, 0f, velocity.z);
            float horizontalSpeed = flat.magnitude;

            // 主动跳跃落地判定：离地保护期过后一旦接地，立刻结束跳跃态并通知视觉层做果冻缓冲。
            if (_jumpActive && _jumpGraceSeconds <= 0f && grounded)
            {
                _jumpActive = false;
                float impactSpeed = Mathf.Max(_lastImpactDownSpeed, Mathf.Max(0f, -_preStepVelocity.y));
                _lastImpactDownSpeed = 0f;
                if (visualAnimator != null)
                    visualAnimator.NotifyJumpLand(impactSpeed);
            }

            // 被炸击飞落地稳定判定：离地保护期过后接地且水平速度衰减到阈值以下，进入「倒地 → 弹起」。
            if (_blastKnockbackActive && _knockbackGraceSeconds <= 0f && grounded
                && horizontalSpeed <= KnockbackSettleHorizontalSpeed && Mathf.Abs(velocity.y) <= 0.6f)
            {
                _blastKnockbackActive = false;
                float impactSpeed = Mathf.Max(_lastImpactDownSpeed, Mathf.Max(0f, -_preStepVelocity.y));
                _lastImpactDownSpeed = 0f;
                if (visualAnimator != null)
                    visualAnimator.NotifyBlastGrounded(impactSpeed);
            }

            if (!enableRolling || _rollPivot == null)
                return;

            // 主动跳跃 / 落地缓冲 / 被炸击飞与倒地弹起姿态由 CrewVisualAnimator 在 Update() 每帧丝滑驱动，跳过旧脚底狂转。
            bool customVisualMotion = _jumpActive || _blastKnockbackActive
                || (visualAnimator != null && visualAnimator.OwnsBodyMotion);
            if (!customVisualMotion)
            {
                // 1) 恒转（前滚翻：轴 = up × 水平速度）。
                if (horizontalSpeed > 1e-4f)
                {
                    _rollAngle = RollRules.AdvanceRollAngle(_rollAngle, horizontalSpeed, dt);
                    Vector3 axis = RollRules.RollAxis(velocity);
                    if (axis.sqrMagnitude > 0.5f)
                    {
                        float deltaDegrees = RollRules.SpinDegreesPerSecond(horizontalSpeed) * dt;
                        _rollRotation = Quaternion.AngleAxis(deltaDegrees, axis) * _rollRotation;
                    }
                }

                // 2) 接地阻尼（角减半时视觉旋转同步朝直立收敛一半）。
                if (grounded && _rollAngle > 0f)
                {
                    float before = _rollAngle;
                    _rollAngle = RollRules.DampGroundAngle(
                        _rollAngle, dt, ref _groundDampPendingSeconds);
                    if (_rollAngle <= 0f)
                    {
                        _rollRotation = Quaternion.identity;
                    }
                    else if (before > 1e-5f)
                    {
                        float keep = Mathf.Clamp01(Mathf.Abs(_rollAngle / before));
                        _rollRotation = Quaternion.Slerp(Quaternion.identity, _rollRotation, keep);
                    }
                }
            }

            // 3) PhysX 兜底下的地面线性摩擦（确定性轨道已在 CrewPhysicsRules.SimulateStep 中施加）。
            if (applyPhysXFriction && grounded && horizontalSpeed > 1e-6f && body != null && !body.isKinematic)
            {
                float after = RollRules.GroundSpeedAfterFriction(horizontalSpeed, dt);
                if (after < horizontalSpeed)
                    body.velocity = flat * (after / horizontalSpeed) + Vector3.up * velocity.y;
            }
        }

        void Update()
        {
            // 物理帧间插值写视觉滚动 Pivot，消除 50Hz FixedUpdate 与高刷渲染帧不同步的低帧阶跃。
            if (!enableRolling || _rollPivot == null)
                return;

            float fixedDt = Time.fixedDeltaTime;
            float alpha = fixedDt > 1e-5f
                ? Mathf.Clamp01((Time.time - Time.fixedTime) / fixedDt)
                : 1f;
            Quaternion interpolated = Quaternion.Slerp(_prevRollRotation, _rollRotation, alpha);
            if (_rollPivot.localRotation != interpolated)
                _rollPivot.localRotation = interpolated;
        }

        void OnCollisionEnter(Collision collision)
        {
            HandleRollContact(collision, isNewContact: true);
        }

        void OnCollisionStay(Collision collision)
        {
            HandleRollContact(collision, isNewContact: false);
        }

        /// <summary>
        /// 接触结算：任一接触点法线朝上即视为"接地"（供阻尼/摩擦），并在<b>开始接触</b>时施加
        /// 落地反弹 <c>vy → -0.2·vy</c>（主动跳跃落地跳过反弹，保持「点哪落哪」并交给视觉果冻缓冲）。
        /// </summary>
        void HandleRollContact(Collision collision, bool isNewContact)
        {
            if (UseDeterministicPhysics || !enableRolling || body == null || body.isKinematic || _drownPerforming)
                return;

            // GetContacts 填入预分配列表（先手动清空保证内容恰为本次接触点，零 GC 分配），
            // 与 collision.contacts 是同一批接触点：判定语义不变——任一接触点法线朝上即接地。
            _contactScratch.Clear();
            collision.GetContacts(_contactScratch);

            float bestUp = 0f;
            for (int i = 0; i < _contactScratch.Count; i++)
                bestUp = Mathf.Max(bestUp, _contactScratch[i].normal.y);
            if (bestUp < GroundNormalMinUp)
                return;

            _groundContactQueued = true;

            if (isNewContact && _preStepVelocity.y < -1e-4f)
            {
                float downSpeed = -_preStepVelocity.y;
                if (downSpeed > _lastImpactDownSpeed)
                    _lastImpactDownSpeed = downSpeed;

                // 主动跳跃落地不施加物理二次弹跳，稳稳停在目标点并由视觉层做果冻压扁回弹。
                if (enableRolling && !_jumpActive)
                {
                    float upSpeed = RollRules.LandBounceUpSpeed(downSpeed);
                    Vector3 v = body.velocity;
                    body.velocity = new Vector3(v.x, upSpeed, v.z);
                }
            }
        }

        /// <summary>
        /// 落水死亡旋转下沉演出（参考 Character.as:164-180）：转速 = 64°/s × 合速度（落水瞬间定格），
        /// 全速度每 0.04s ×0.8，且竖直速度钳到至少 2.34375 u/s（=1.5 px/帧）持续下沉。
        /// </summary>
        void BeginDrownPerformance()
        {
            if (!enableRolling)
                return;

            _drownPerforming = true;
            _jumpActive = false;
            _blastKnockbackActive = false;
            Vector3 velocity = CurrentVelocity;
            _drownSpinSpeed = RollRules.WaterSpinDegreesPerSecond(velocity.magnitude);
            _drownSpinAxis = RollRules.RollAxis(velocity);
            if (_drownSpinAxis.sqrMagnitude < 0.5f)
                _drownSpinAxis = Vector3.forward;   // 近垂直入水：兜底绕世界 Z 侧滚，演出保持稳定
        }

        float _sinkSeconds;
        void AdvanceDrownPerformance()
        {
            float dt = Time.fixedDeltaTime > 0f ? Time.fixedDeltaTime : LevelGeometry.FrameSeconds;
            _sinkSeconds += dt;
            if (_sinkSeconds >= CrewExitMotion.WaterSeconds)
            {
                _drownPerforming = false;
                _simVelocity = Vector3.zero;
                return;
            }

            if (UseDeterministicPhysics)
            {
                _simVelocity *= RollRules.WaterDampFactor(dt);
                _simVelocity.y = Mathf.Min(_simVelocity.y, -RollRules.WaterSinkSpeedUnitsPerSecond);
                _simPosition += _simVelocity * dt;
                Vector3 rootPosition = _simPosition - ColliderCenterOffset;
                if (body != null)
                    body.MovePosition(rootPosition);
                transform.position = rootPosition;
            }
            else if (body != null && !body.isKinematic)
            {
                Vector3 v = body.velocity * RollRules.WaterDampFactor(dt);
                v.y = Mathf.Min(v.y, -RollRules.WaterSinkSpeedUnitsPerSecond);
                body.velocity = v;
            }

            float deltaDegrees = _drownSpinSpeed * dt;
            if (deltaDegrees > 0f)
                _rollRotation = Quaternion.AngleAxis(deltaDegrees, _drownSpinAxis) * _rollRotation;
        }

        /// <summary>
        /// 瞄准保护：把滚动角/滚动旋转立即归零。
        /// 由 <see cref="ResetForTurnStart"/> 在回合边界调用，保证"单位成为当前行动者且静止时滚动角已归零"。
        /// </summary>
        public void SnapRollUpright()
        {
            _rollAngle = 0f;
            _groundDampPendingSeconds = 0f;
            _rollRotation = Quaternion.identity;
            _prevRollRotation = Quaternion.identity;
            if (_rollPivot != null)
                _rollPivot.localRotation = Quaternion.identity;
        }

        // ------------------------------------------------------------------
        // 表现层通知（仅视觉，不改玩法状态）
        // ------------------------------------------------------------------

        /// <summary>是否从下方或边界离场（表现层据此播下坠而非倒地）。</summary>
        public bool Drowned { get; private set; }
        public bool WentOutOfBounds { get; private set; }
        /// <summary>Drowned 是旧的坠出棋盘标志；只有场内且存在水面才表现为落水。</summary>
        public bool EnteredWater => Drowned && !WentOutOfBounds && _battle != null && _battle.HasExitWater;
        internal float ExitPlane => _battle != null ? _battle.WaterWorldY : transform.position.y;

        /// <summary>视觉落地前用对局的障碍判定预留倾倒空间，避免把头放进墙里或悬在崖外。</summary>
        internal bool CanTopple(Vector3 toward)
        {
            if (_battle == null) return false;
            var world = _battle.PhysicsWorld;
            var feet = transform.position - Vector3.up * CrewMeshLibrary.RootOriginAboveFeet;
            Vector3 from = feet + Vector3.up * .38f;
            Vector3 end = from + toward * 1.53f;
            if (world.SweepStep(from, end, Vector3.one * CrewMeshLibrary.BodyBottomRadius,
                    _crewId, out _)) return false;
            return world.Raycast(end, Vector3.down, .5f, out Vector3 hit, out var normal,
                       out bool water, _crewId) && !water && normal.y > .75f
                   && Mathf.Abs(hit.y - feet.y) <= CrewExitMotion.FloorMargin;
        }
    }
}
