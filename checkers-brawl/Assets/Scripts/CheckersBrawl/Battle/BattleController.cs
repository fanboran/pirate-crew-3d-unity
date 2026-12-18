using System;
using System.Collections;
using System.Collections.Generic;
using CheckersBrawl.Core;
using CheckersBrawl.Roguelike;
using CheckersBrawl.Combat;
using CheckersBrawl.Data;
using CheckersBrawl.Visual;
using CheckersBrawl.Battle.Levels;
using CheckersBrawl.Rendering.Pixelart;
using CheckersBrawl.SceneArt;
using UnityEngine;
using CheckersBrawl.Battle.Terrain;
using CheckersBrawl.Data.Levels;

namespace CheckersBrawl.Battle
{
    /// <summary>
    /// 战斗组装与结算根。
    ///
    /// 【对应章节】§4.3（按布阵坐标/队伍实例化出战单位）、§5.5（水位 = 全局常量
    ///             <see cref="LevelGeometry.WaterSurfaceY"/>）、
    ///             §5.3（Physics.OverlapSphere 取候选 → <see cref="ExplosionResolver"/> 纯逻辑算分 →
    ///             应用伤害与击退）、§3.3（胜负 <see cref="TurnRules.ComputeOutcome"/> /
    ///             得分 <see cref="ScoreRules.LevelScore"/>）、§4.4（落水即死）。
    ///
    /// 【3D 化决策】坐标/重力/初速换算全部集中在 <see cref="LevelGeometry"/>；
    /// 全局重力取 <see cref="StandardThrowRules.LaunchGravity"/>（米制），物理帧率 25 Hz，
    /// 保证 <see cref="TrajectoryPreview"/> 与实弹轨迹同源（详见 LevelGeometry 类头）。
    ///
    /// 【爆炸坐标约定】<see cref="ExplosionResolver.Resolve"/> 在 Flash 平面约定下算平面分量（单位 px/帧）；
    /// 本类把世界坐标投到 XZ 平面换成 Flash 像素，再拿回结果：
    /// 平面两分量经 <see cref="LevelGeometry.FlashVelocityDeltaToArena"/> 落到世界 (X, Z)，
    /// 竖直项 <c>DeltaVUp</c>（含原版固定上抛 6k）直接落到世界 +Y。
    ///
    /// 【内容来源】关卡数据全部来自**关卡资产**（<c>Assets/Data/Levels/</c>，关卡=唯一概念，
    /// 创始人裁决）。本类**不判定内容来源**——优先级（-artReviewLevel 覆盖 &gt;
    /// 待战关卡 &gt; 兜底关 1）只写在 <see cref="LevelSourceResolver"/> 一处，结果经
    /// <see cref="LevelSource"/> 注入。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed partial class BattleController : MonoBehaviour
    {
        [Header("组装引用（场景内直连）")]
        [SerializeField] CrewBase crewPrefab;
        [Tooltip("单位视觉预制体（单一外观档）：由 CrewVisualPrefabBuilder 生成；为空回落 crewPrefab（方块兜底）。")]
        [SerializeField] CrewBase crewVisualPrefab;
        [SerializeField] Transform team0Root;
        [SerializeField] Transform team1Root;
        [Tooltip("水位锚点（空物体，海面由场景件自带）。运行时只把 y 设为水位（§5.5）。")]
        [SerializeField] Transform waterPlane;
        [SerializeField] TurnManager turnManager;
        [SerializeField] BattleInteractionController interaction;
        [SerializeField] BattleCameraDriver battleCamera;
        [SerializeField] global::CheckersBrawl.Ambient.AmbientDirector ambientDirector;

        [Header("武器弹体（可选 Prefab；为空时程序化构建，无需重新装配既有场景）")]
        [Tooltip("标准小炸弹 Prefab（机械风格）；为空时用图元 + 颜色兜底构建。")]
        [SerializeField] GameObject projectilePrefab;
        [Tooltip("八枚金币的大号金币 Prefab；为空时回落 projectilePrefab / 图元兜底。")]
        [SerializeField] GameObject piecesOfEightPrefab;

        [Header("场景美术（可选）")]
        [Tooltip("关卡无关的静态陈设装配器：开局按实际关卡号重建船/岛/道具的合并网格。"
                 + "由 BattleSceneSetup 装配；为空时场景保持无静态陈设（地形与玩法不受影响）。")]
        [SerializeField] RuntimeSceneArt sceneArt;



        [Header("层掩码")]
        [Tooltip("爆炸候选与单位射线用的层。")]
        [SerializeField] LayerMask crewLayerMask = ~0;
        [Tooltip("瞄准目标点射线用的地面/瓦片层。")]
        [SerializeField] LayerMask groundLayerMask = ~0;

        [Header("模式")]
        [Tooltip("true = 1P（team2 由 AI 控制）；false = 2P 热座。")]
        [SerializeField] bool team1IsAi = true;

        readonly List<CrewBase> _allCrews = new List<CrewBase>();
        readonly List<WeaponProjectile> _projectiles = new List<WeaponProjectile>();
        readonly BattleTeam[] _teams = new BattleTeam[2];

        // ---- 物理查询 scratch（grow-only，稳态零逐帧分配；纪律同 CrewBase 的接触点 scratch）----
        /// <summary>CollectCrewsInRadius 的 OverlapSphere 缓冲：结果在同一次调用内
        /// 全部搬进 results 后即不再读取，复用不影响调用方。</summary>
        Collider[] _crewOverlapScratch = new Collider[32];
        /// <summary>爆炸路径（ResolveExplosion / TriggerChainReactions）的 OverlapSphere 缓冲：
        /// ResolveExplosion 在调用 TriggerChainReactions 前已读完缓冲；链式引爆会重入本缓冲，
        /// 因此 TriggerChainReactions 先把待引爆弹体快照进局部列表再逐个触发。</summary>
        Collider[] _explosionOverlapScratch = new Collider[32];

        BattlePlan _plan;
        /// <summary>本局的关卡来源（计划/地形/水位/图幅都在它里面；解析只发生在 Battle/Levels）。</summary>
        LevelSource _source;
        readonly BattlePhysicsWorld _physicsWorld = new BattlePhysicsWorld();
        int _obstaclesSyncedFrame = -1;
        bool _spawned;
        bool _spawnFailed;
        public bool SpawnFailed => _spawnFailed;
        public string SpawnFailureReason { get; private set; }
        bool _matchFinished;
        RunObjective _objective;
        CrewBase _protectedFirst;
        CrewBase _blueKing;
        CrewBase _blueTwin;

        public RunObjective Objective => _objective;
        public int CrownsLeft => (IsAlive(_blueKing) ? 1 : 0) + (IsAlive(_blueTwin) ? 1 : 0);
        internal bool HasCrown(CrewBase unit) => unit != null &&
            (unit == _protectedFirst || unit == _blueKing || unit == _blueTwin);
        public bool LostCrown => _objective.GuardFirst && !IsAlive(_protectedFirst);

        static bool IsAlive(CrewBase unit) => unit != null && unit.Alive;
        bool PlayerStanding => _objective.PlayerStanding(_teams[0].AnyAlive, IsAlive(_protectedFirst));
        bool RivalStanding => _objective.RivalStanding(_teams[1].AnyAlive, CrownsLeft);
        float _waterWorldY;
        int _nextCrewId;
        IReadOnlyList<int> _runBinding;
        public bool IsPlayerRunBattle => _runBinding != null && RoguelikeRunApi.HasPlayerRun;
        public bool PlayerConcededRun { get; private set; }

        /// <summary>本场密封补给。开局广播前已建立；UI 不参与发奖。</summary>
        public BattleSupply Supplies { get; private set; }
        List<CrewBase> _runTeam;

        readonly Dictionary<DieKind, DieArtwork> _diceArt = new Dictionary<DieKind, DieArtwork>();

        internal DieArtwork ArtFor(DieKind kind)
        {
            if (!DieArtwork.Supports(kind)) return null;
            if (!_diceArt.TryGetValue(kind, out var art))
                _diceArt.Add(kind, art = new DieArtwork(kind));
            return art;
        }

        // _runBinding 是入场时冻结的“红方席位 → 永久棋号”。战后阵亡会缩短编队，
        // 因此不可再用当前 Run.Pieces、交错的 CrewId，或战斗中的顺序反推身份。
        internal int RunPieceIdFor(CrewBase unit)
        {
            if (!IsPlayerRunBattle || unit == null || _runTeam == null) return 0;
            int slot = _runTeam.IndexOf(unit);
            return slot >= 0 && slot < _runBinding.Count ? _runBinding[slot] : 0;
        }

        internal void CollectDiceSets(CrewBase unit, List<WeaponInstanceState> sets) =>
            RoguelikeRunApi.CollectDiceSets(_runBinding, IsPlayerRunBattle && unit != null ? _runTeam.IndexOf(unit) : -1, sets);

        internal bool TrySelectDie(CrewBase unit, DieKind kind, int instanceId, out DieChoice choice)
        {
            choice = null;
            return IsPlayerRunBattle && unit != null
                && RoguelikeRunApi.TrySelectDie(_runBinding, _runTeam.IndexOf(unit), kind, out choice, instanceId);
        }

        internal int PartnerCount(DieChoice first, DieKind kind) =>
            RoguelikeRunApi.PartnerCount(_runBinding, first, kind);

        internal bool TryPairDie(DieChoice first, DieKind kind, out DieChoice pair) =>
            RoguelikeRunApi.TryPairDie(_runBinding, first, kind, out pair);

        internal bool TryConfirmDie(CrewBase unit, DieChoice choice, out DieRoll roll)
        {
            roll = default;
            return IsPlayerRunBattle && choice != null && unit != null && _runTeam.IndexOf(unit) == choice.Slot
                && RoguelikeRunApi.TryConfirmDie(_runBinding, choice, out roll);
        }

        /// <summary>进战斗前的全局物理口径（OnDestroy 还原，避免全局设置泄漏到菜单/其它场景）。</summary>
        Vector3 _previousGravity;
        float _previousFixedDeltaTime;
        bool _physicsConventionApplied;

        /// <summary>本场战斗序号（世界图 101–108 / 样板 1–3）。</summary>
        public int LevelNumber => _plan != null ? _plan.LevelNumber : 1;

        /// <summary>队伍数量（恒 2）。</summary>
        public int TeamCount => 2;

        /// <summary>出战计划（组装结果）。</summary>
        public BattlePlan Plan => _plan;

        /// <summary>确定性 3D 物理与射线世界（预览、实弹、瞄准拾取同源）。</summary>
        public BattlePhysicsWorld PhysicsWorld
        {
            get
            {
                SyncPhysicsObstacles();
                return _physicsWorld;
            }
        }

        /// <summary>同步存活单位与常驻放置物包围盒进 <see cref="_physicsWorld"/>（每帧至多刷一次）。</summary>
        public void SyncPhysicsObstacles(bool force = false)
        {
            int tick = Time.frameCount;
            if (!force && _obstaclesSyncedFrame == tick && !Time.inFixedTimeStep)
                return;
            _obstaclesSyncedFrame = tick;

            _physicsWorld.ClearObstacles();
            for (int i = 0; i < _allCrews.Count; i++)
            {
                CrewBase crew = _allCrews[i];
                if (crew == null || !crew.Alive)
                    continue;
                Vector3 center = crew.PhysicsCenter;
                Vector3 half = crew.WorldHalfExtents;
                _physicsWorld.AddObstacle(new PhysicsObstacle(
                    crew.CrewId, center - half, center + half, isCrew: true));
            }

            IReadOnlyList<PersistentObjectEntry> persistent = PersistentObjects.All;
            for (int i = 0; i < persistent.Count; i++)
            {
                PersistentObjectEntry p = persistent[i];
                // 常驻物 Id 用负值映射，与 CrewId(>=0) 不撞号
                _physicsWorld.AddObstacle(new PhysicsObstacle(
                    -1 - p.Id, p.Position - p.HalfExtents, p.Position + p.HalfExtents, isCrew: false));
            }
        }

        /// <summary>全部角色。</summary>
        public IReadOnlyList<CrewBase> AllCrews => _allCrews;

        /// <summary>水面世界 Y（Unity 约定，y 向上）。</summary>
        public float WaterWorldY => _waterWorldY;
        public bool HasExitWater => _physicsWorld.HasExitWater;

        /// <summary>爆炸/单位射线层掩码。</summary>
        public LayerMask CrewLayerMask => crewLayerMask;

        /// <summary>地面/瞄准射线层掩码。</summary>
        public LayerMask GroundLayerMask => groundLayerMask;

        /// <summary>当前回合队伍（由 TurnManager 维护）。</summary>
        public BattleTeam CurrentTeam => turnManager != null ? turnManager.CurrentTeam : _teams[0];

        /// <summary>相机聚焦参考点（用于「居中」目标的"离相机中心最近"判定）。</summary>
        public Vector3 CameraFocusPoint => battleCamera != null ? battleCamera.FocusPoint : transform.position;

        /// <summary>「居中」按钮的当前回合行动单位（选法在 <see cref="TurnManager.PickCenterTarget"/>）。</summary>
        public CrewBase CurrentTurnCenterUnit =>
            turnManager != null ? turnManager.PickCenterTarget() : null;

        /// <summary>对局是否已结束。</summary>
        public bool IsMatchOver => _spawned && !_spawnFailed
            && (_matchFinished || TurnRules.IsMatchOver(PlayerStanding, RivalStanding));

        // ------------------------------------------------------------------
        // 生命周期
        // ------------------------------------------------------------------

        void Awake()
        {
            // This is the formal Battle controller, not the legacy shoreline experiment.
            // Set identity even on failure, and before any dependent scene component starts.
            ambientDirector?.ApplyLevel(LevelSourceResolver.FallbackLevelNumber);
            try
            {
                if (!BuildLevelSource())
                {
                    FailSetup("没有找到正式关卡数据。");
                    return;
                }
                ambientDirector?.ApplyLevel(LevelNumber);
                if (turnManager == null)
                {
                    FailSetup("缺少回合控制器。");
                    return;
                }

                RebuildSceneArt();
                Physics.SyncTransforms();
                _physicsWorld.Configure(
                    new SceneTerrainCollision(BattleLayers.TerrainMask),
                    _waterWorldY, _plan.WorldWidth, _plan.WorldDepth,
                    TerrainSurfaceRules.HasExitWater(sceneArt, _waterWorldY, _plan.WorldWidth, _plan.WorldDepth));
                if (!SpawnTeams(out string problem))
                {
                    FailSetup(problem);
                    return;
                }
                ApplyPhysicsConvention();
                BindMatchServices();
                _spawned = true;
            }
            catch (Exception error)
            {
                FailSetup("战场装配出现异常，请重新选关。");
                Debug.LogException(error, this);
            }
        }

        void BindMatchServices()
        {
            bool preview = CommandLineOptions.Has(ToolFlags.RoguelikeBattle);
            if (RoguelikeRunApi.BattleRequested || preview)
            {
                _runTeam = _allCrews.FindAll(crew => crew.TeamIndex == CrewCatalog.RedTeamIndex);
                _runBinding = RoguelikeRunApi.BeginBattle(LevelNumber, _runTeam.Count, _teams[1].AiControlled, preview);
                if (IsPlayerRunBattle)
                    for (int i = 0; i < _runTeam.Count; i++)
                    {
                        _runTeam[i].Inventory.ApplyRunLoadout();
                        if (RoguelikeRunApi.Run.TryGetAttachmentBonusesAtSlot(i, out var bonus))
                            _runTeam[i].SetRunBonuses(bonus.MaxHealthBonus, bonus.ExtraJumps > 0, bonus.ReducesKnockback);
                    }
                if (IsPlayerRunBattle)
                    BindObjective(RoguelikeRunApi.Run);
                if (_runBinding == null)
                    Debug.LogWarning($"肉鸽战斗未绑定，请检查局状态、单人模式与红队人数（{_runTeam.Count}）。");
            }

            foreach (var team in _teams) BattleOpeningKit.Apply(team);
            if (IsPlayerRunBattle)
                for (int i = 0; i < _runTeam.Count; ++i)
                    BattleOpeningKit.ApplyPersonalAnchor(_runTeam[i].Inventory,
                        RoguelikeRunApi.PersonalAnchorGrant(_runBinding, i));
            int lootSeed;
            if (IsPlayerRunBattle)
            {
                var run = RoguelikeRunApi.Run;
                lootSeed = SupplyLootRules.DropSeed(
                    RoguelikeRouteRules.DoorSeed(run.Seed, run.CurrentChapter, run.CurrentLevel),
                    LevelNumber, (int)run.CurrentNode);
            }
            else
                lootSeed = unchecked((int)DateTime.UtcNow.Ticks ^ Environment.TickCount);
            Supplies = new BattleSupply(this, _source.Asset.airdropPool, lootSeed);
            Supplies.Revealed += BattleUiBridge.RevealSupply;
            Supplies.Received += BattleUiBridge.ReceiveSupply;
        }

        // 王位只在开局分配，阵亡不递补。第二顶蓝冠放在与第一顶相隔最远的另一出生位。
        void BindObjective(RoguelikeRunState run)
        {
            _objective = RunObjective.For(run.CurrentNode, run.CurrentChapter);
            if (_objective.GuardFirst)
            {
                _protectedFirst = _runTeam[0];
                _protectedFirst.GetComponent<SelectionHealthBar>()?.ShowCrown();
            }
            if (_objective.EnemyCrowns == 0) return;
            _blueKing = _teams[1].Captain() ?? _teams[1].FirstAlive();
            CrownRival(_blueKing);
            if (_objective.EnemyCrowns == 1 || _blueKing == null) return;

            float farthest = -1f;
            foreach (var unit in _teams[1].Characters)
            {
                if (unit == _blueKing || !IsAlive(unit)) continue;
                float distance = (unit.transform.position - _blueKing.transform.position).sqrMagnitude;
                if (distance <= farthest) continue;
                farthest = distance;
                _blueTwin = unit;
            }
            CrownRival(_blueTwin);
        }

        static void CrownRival(CrewBase unit)
        {
            if (!IsAlive(unit)) return;
            var armor = RoguelikeCatalog.GetAttachment(AttachmentId.ArmorShell);
            unit.SetRunBonuses(armor.MaxHealthBonus, false, true);
            unit.GetComponent<SelectionHealthBar>()?.ShowCrown();
        }

        void Start()
        {
            if (_spawnFailed)
            {
                EventBus.Publish(BattleEvents.SetupFailed, SpawnFailureReason);
                StartCoroutine(LeaveFailedSetup());
                return;
            }
            if (!_spawned)
                return;

            if (waterPlane != null)
            {
                Vector3 p = waterPlane.position;
                p.y = _waterWorldY;
                waterPlane.position = p;
            }

            SetupBattleEnvironment();

            LocalDuelTrace.TryAttach(this);
            EventBus.Publish(BattleEvents.BattleStarted, new BattleStartedPayload(LevelNumber, TeamCount));

            turnManager.StartBattle();
        }

        void FailSetup(string detail)
        {
            _spawnFailed = true;
            _spawned = false;
            SpawnFailureReason = _plan != null ? $"关卡 {LevelNumber} 未能开始：{detail}" : $"战场未能开始：{detail}";
            Log.Error("[BattleSetup] " + SpawnFailureReason);
            RoguelikeRunApi.CancelRequest();
            RoguelikeRunApi.AbortBattle(_runBinding);
            Supplies?.Dispose();
            foreach (CrewBase crew in _allCrews)
                if (crew != null) crew.gameObject.SetActive(false);
        }

        // Allow the current LoadSceneAsync/fade to finish; never stack an empty battle as a return point.
        IEnumerator LeaveFailedSetup()
        {
            float earliest = Time.realtimeSinceStartup + 1.10f;
            float deadline = earliest + 3.0f;
            while (Time.realtimeSinceStartup < earliest) yield return null;
            while (this != null && Time.realtimeSinceStartup < deadline)
            {
                var loader = SceneLoader.Instance;
                if (loader != null && !loader.IsLoading && loader.TryLeaveFailedBattle()) yield break;
                if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().name != SceneNames.Battle)
                    yield break;
                yield return null;
            }
            // If navigation is unavailable, leave state published so a caller can provide its Esc fallback.
            Log.Warn("[BattleSetup] 自动返回未完成。 " + SpawnFailureReason);
        }

        void OnEnable()
        {
            // §5.2 limitedToTurn=true 的弹体在回合结束时销毁；常驻类（mine/箱体）保留。
            EventBus.Subscribe(BattleEvents.TurnEnded, OnTurnEnded);
        }

        void OnDisable()
        {
            EventBus.Unsubscribe(BattleEvents.TurnEnded, OnTurnEnded);
        }

        void OnDestroy()
        {
            ClearFieldWeapon();
            ClearCherrySplits();
            Supplies?.Dispose();
            foreach (var art in _diceArt.Values) art.Release();
            _diceArt.Clear();
            RoguelikeRunApi.AbortBattle(_runBinding);
            // 物理口径是本局临时覆写：退出战斗时还原，避免菜单/其它场景继续吃 -30 m/s² 与 25 Hz。
            if (!_physicsConventionApplied)
                return;

            Physics.gravity = _previousGravity;
            Time.fixedDeltaTime = _previousFixedDeltaTime;
            _physicsConventionApplied = false;
        }

        void OnTurnEnded(int teamNumber)
        {
            FinishCoinBurst();
            // 载荷是队伍编号，本方法只做“回合结束”的收尾（清掉到期的弹体），不用队伍号。
            for (int i = _projectiles.Count - 1; i >= 0; i--)
            {
                WeaponProjectile projectile = _projectiles[i];
                if (projectile == null)
                {
                    _projectiles.RemoveAt(i);
                    continue;
                }

                if (ProjectileLifetimeRules.ShouldDestroyAtTurnEnd(WeaponCatalog.Get(projectile.WeaponId)))
                    Destroy(projectile.gameObject);
            }
        }

        void FixedUpdate()
        {
            if (!_spawned || _matchFinished || BattlePause.IsPaused) return;
            StepCoinVolley();
            StepFieldWeapon(Time.fixedDeltaTime);
            StepCherrySplits(Time.fixedDeltaTime);
            Supplies?.Tick(Time.fixedDeltaTime);
        }

        void LateUpdate() => Supplies?.SyncVisualFloor();

        void Update()
        {
            if (!_spawned || _matchFinished)
                return;

            // §4.4 落水即死：全局规则，每帧对所有存活角色判定。
            for (int i = 0; i < _allCrews.Count; i++)
            {
                CrewBase crew = _allCrews[i];
                if (crew != null && crew.Alive)
                    crew.CheckWaterDeath(_waterWorldY);
            }

            CheckMatchOver();
        }

        // ------------------------------------------------------------------
        // 组装
        // ------------------------------------------------------------------

        /// <summary>
        /// 组装本局：**关卡从哪里来**这件事整块交给 <see cref="LevelSourceResolver"/>
        /// （全仓唯一的内容来源判定处；重构前这段分叉散在本类的 BuildPlan / BuildTerrain /
        /// RebuildSceneArt / SetupBattleEnvironment 四处，战斗根类同时是内容路由器）。
        ///
        /// 解析结果把出战计划、水位、图幅、氛围档算好；地形碰撞由场景平台模型在
        /// <see cref="RebuildSceneArt"/> 实例化后生成（见 <see cref="TerrainSurfaceRules"/>）。
        /// </summary>
        /// <returns>取到关卡内容返回 true；资产缺失（构建配置错误）返回 false 并报错。</returns>
        bool BuildLevelSource()
        {
            _source = LevelSourceResolver.Resolve();
            if (_source == null)
            {
                global::CheckersBrawl.Core.Log.Error("[BattleController] 取不到任何关卡数据：检查 Assets/Data/Levels/Resources/LevelCatalog.asset "
                    + "是否已生成并列入构建（或开发者机上的 Assets/Data/**/_golden/*.json 是否齐全）。本局不组建战斗。");
                return false;
            }

            if (!string.IsNullOrEmpty(_source.Notice))
                global::CheckersBrawl.Core.Log.Warn(_source.Notice);

            _plan = _source.Plan;
            _waterWorldY = _source.WaterWorldY;
            _teams[0] = new BattleTeam(1, aiControlled: false);
            _teams[1] = new BattleTeam(2, aiControlled: team1IsAi && !HotSeatSession.OwnsBattle(_source.LevelNumber));
            return true;
        }

        /// <summary>
        /// 按关卡号重建静态陈设：<see cref="RuntimeSceneArt"/> 走烘焙 prefab 装配，并在可站面
        /// 模型上生成地形碰撞代理（MeshCollider）。
        /// </summary>
        void RebuildSceneArt()
        {
            if (sceneArt != null)
                sceneArt.RebuildFor(_source.LevelNumber);
        }

        /// <summary>
        /// 战斗环境接线（Start 调用，**统一走这一条路径**）：按本关可达的最松取景档校正远裁剪面。
        /// 落水死亡是纯 Y 阈值判定，不依赖水面碰撞。
        ///
        /// 【表现层纪律】场景件在烘焙期定稿，运行时不做任何"定向隐藏"。
        /// </summary>
        void SetupBattleEnvironment()
        {
            // 远裁剪面经 BattleCameraDriver 的例外口抬高（唯一写入者契约，见 Driver 类头）；
            // 无 Driver 的兜底场景才直写相机。
            // 【按需求推导，不写死大数】需求量 = 本关可达的最松取景档下"可见地面范围"的视线深度上界
            // （见 CameraFraming.MinFarClipForOrthoSize：基准档 ≈42、全景上限 ≈134），
            // SetFarClipForSpan 内部再保底 OrthoFarClip（200）。
            // 档位基准与 Driver 同源：有图幅用图幅，没有则 Driver 沿用 DefaultWorldSpan（全景档 30）。
            float reachableOrtho = CameraFraming.PanoramaOrthoSizeForSpan(CameraFraming.DefaultWorldSpan);
            float requiredFar = CameraFraming.MinFarClipForOrthoSize(reachableOrtho);
            if (battleCamera != null)
            {
                battleCamera.SetFarClipForSpan(requiredFar);
            }
            else
            {
                Camera cam = Camera.main;
                if (cam != null)
                    cam.farClipPlane = Mathf.Max(cam.farClipPlane, requiredFar);
            }
        }

        /// <summary>
        /// 物理口径（米制重立）：全局重力 = <see cref="StandardThrowRules.LaunchGravity"/>
        /// （-30 m/s²，投掷域唯一真源）；物理帧率 25 Hz（回合/像素节奏，非 Flash 专属），
        /// 使 PhysX 离散积分与预览积分器逐步一致（预览 = 实弹）。
        /// 角色/武器的 Rigidbody 用 <c>useGravity</c> 吃这份全局重力；WeightScale 型弹体由其实弹脚本自乘。
        /// </summary>
        void ApplyPhysicsConvention()
        {
            if (!_physicsConventionApplied)
            {
                _previousGravity = Physics.gravity;
                _previousFixedDeltaTime = Time.fixedDeltaTime;
                _physicsConventionApplied = true;
            }

            Physics.gravity = StandardThrowRules.LaunchGravity;
            Time.fixedDeltaTime = LevelGeometry.FrameSeconds;
        }

        bool SpawnTeams(out string problem)
        {
            problem = null;
            // 单一外观档；未接线时回落到方块预制体。
            CrewBase prefab = crewVisualPrefab != null ? crewVisualPrefab : crewPrefab;
            if (prefab == null)
            {
                problem = "缺少出战棋子预制体。";
                return false;
            }

            int redSlots = RoguelikeRunApi.BattleRequested && _teams[1].AiControlled
                ? RoguelikeRunApi.Run.PieceCount : int.MaxValue;
            var entries = new List<SpawnPlanEntry>(_plan.Entries.Count);
            var requests = new List<CrewSpawnRules.Body>(_plan.Entries.Count);
            for (int i = 0; i < _plan.Entries.Count; i++)
            {
                SpawnPlanEntry entry = _plan.Entries[i];
                if (entry.TeamIndex == CrewCatalog.RedTeamIndex && redSlots-- <= 0)
                    continue;
                Transform parent = SpawnRoot(entry.TeamIndex);
                Vector3 scale = parent.lossyScale;
                Vector3 absoluteScale = new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));
                entries.Add(entry);
                requests.Add(new CrewSpawnRules.Body(entry.WorldPosition,
                    Vector3.Scale(prefab.ColliderCenterOffset, scale),
                    Vector3.Scale(prefab.WorldHalfExtents, absoluteScale)));
            }

            if (!CrewSpawnRules.TryPlan(_physicsWorld, requests, out Vector3[] positions, out int failed))
            {
                var entry = entries[failed];
                problem = $"{entry.TypeName}（队伍 {entry.TeamIndex + 1}）出生点 "
                    + $"({entry.WorldPosition.x:F2}, {entry.WorldPosition.z:F2}) 附近没有可站的碰撞面，请重新选关。";
                return false;
            }

            for (int i = 0; i < entries.Count; i++)
            {
                SpawnPlanEntry entry = entries[i];
                Vector3 position = positions[i];
                var request = requests[i];
                float footY = position.y + request.CenterOffset.y - request.HalfExtents.y;
                Debug.Log($"[SpawnTeams] {entry.TypeName} t{entry.TeamIndex} "
                    + $"cell=({entry.CellX},{entry.CellY}) authored=({entry.WorldPosition.x:F2},{entry.WorldPosition.z:F2}) "
                    + $"world=({position.x:F2},{position.z:F2}) foot={footY:F3} spawnY={position.y:F3}");

                var spawnEntry = new SpawnPlanEntry(
                    entry.TeamIndex, entry.TypeName, entry.Luck, entry.CellX, entry.CellY,
                    position, entry.InitialWeapons);
                CrewBase crew = Instantiate(prefab, position, Quaternion.identity, SpawnRoot(entry.TeamIndex));
                crew.Initialize(_nextCrewId++, spawnEntry);
                crew.AttachBattle(this);
                _allCrews.Add(crew);
                _teams[entry.TeamIndex].Add(crew);
            }

            if (!_teams[0].AnyAlive || !_teams[1].AnyAlive)
            {
                problem = "缺少一个阵营的出战棋子。";
                return false;
            }
            return true;
        }

        Transform SpawnRoot(int teamIndex)
        {
            Transform root = teamIndex == 0 ? team0Root : team1Root;
            return root != null ? root : transform;
        }

        /// <summary>取队伍（teamIndex 0/1）。</summary>
        public BattleTeam GetTeam(int teamIndex)
        {
            if (teamIndex < 0 || teamIndex >= _teams.Length)
                return null;
            return _teams[teamIndex];
        }

        /// <summary>§3.2 startTurn：对本队全部存活角色做重置（行动经济 / evilness / 保底武器）。</summary>
        public void ResetTeamForTurnStart(BattleTeam team)
        {
            if (team == null)
                return;

            IReadOnlyList<CrewBase> characters = team.Characters;
            for (int i = 0; i < characters.Count; i++)
            {
                CrewBase c = characters[i];
                if (c != null && c.Alive)
                    c.ResetForTurnStart();
            }
        }

        CrewBase ActingPlayerForClick()
        {
            var team = CurrentTeam;
            var crew = team?.SelectedCharacter;
            if (team == null || team.AiControlled || crew == null || !crew.Alive || IsMatchOver
                || BattlePause.IsPaused || BattleUiBridge.ConfirmDialogOpen || Supplies?.Busy == true)
                return null;
            return crew;
        }

        internal bool CanClickDetonateBanana
        {
            get
            {
                var crew = ActingPlayerForClick();
                if (crew == null || IsGullDeliveryActive) return false;
                for (int i = 0; i < _projectiles.Count; i++)
                    if (_projectiles[i] != null && _projectiles[i].CanClickBananaFor(crew)) return true;
                return false;
            }
        }

        /// <summary>战场上的人类点击命令，只发给本回合自己的可远爆弹体。</summary>
        public void RequestClickDetonateForCurrentPlayer()
        {
            var crew = ActingPlayerForClick();
            if (crew == null) return;
            for (int i = 0; i < _projectiles.Count; i++)
                if (_projectiles[i] != null) _projectiles[i].RequestClickDetonateFor(crew);
        }

        /// <summary>inactivity 判定：是否有角色/弹体在动，或玩家正在瞄准。</summary>
        public bool IsAnythingActive()
        {
            if (_coinOwner != null || _pendingDice != 0 || Supplies?.Busy == true || IsFieldWeaponActive || IsCherrySplitActive) return true;
            for (int i = 0; i < _allCrews.Count; i++)
            {
                CrewBase crew = _allCrews[i];
                // 竖直跳跃的最高点可能恰好零速，落地前仍需锁住本次行动。
                if (crew != null && crew.Alive && (!crew.IsGrounded || crew.IsMoving()))
                    return true;
            }

            // 弹体飞行期间回合不应推进（§3.1「武器在飞」也算活动）。
            for (int i = 0; i < _projectiles.Count; i++)
            {
                if (_projectiles[i] != null && _projectiles[i].IsInFlight)
                    return true;
            }

            return interaction != null && interaction.IsOperationActive;
        }

        /// <summary>
        /// 选中角色（<see cref="BattleInteractionController"/> 在点选命中后调用）。
        /// 返回是否选中成功（换人合法性由队伍规则把关：未行动可换、动作后锁定——
        /// <see cref="TurnRules.CanSwitchSelection"/>）。
        /// </summary>
        public bool SelectCharacter(CrewBase crew)
        {
            BattleTeam team = CurrentTeam;
            // 动作已耗尽到正式换队之间还有一段稳定等待，重复点自己不能重置这段倒计时。
            if (team == null || team.IsTurnComplete || crew == null || !crew.Alive || crew.TeamIndex != team.TeamIndex)
                return false;

            // 已经选过同一角色（continueTurn）或尚未选人时才允许；换人需未行动。
            bool again = team.SelectedCharacter == crew;
            if (!team.Select(crew, again))
                return false;

            // ActionSelected 频道在真正执行动作（抛自己/用武器/end go）时由交互控制器发布；
            // 这里只清零 inactivity（选择本身也是"有活动"）——点选不再自动移动镜头。
            if (turnManager != null)
                turnManager.NotifyActivity();
            return true;
        }

        /// <summary>广播一次动作选择（BattleInteractionController 在真正执行动作时调用）。</summary>
        public void NotifyActionSelected(CrewBase crew, BattleActionKind kind)
        {
            if (crew == null)
                return;

            EventBus.Publish(BattleEvents.ActionSelected, new ActionSelectedPayload(
                crew.CrewId, crew.TeamIndex, kind));
            if (turnManager != null)
                turnManager.NotifyActivity();
        }

        // ------------------------------------------------------------------
        // §5.3 爆炸结算
        // ------------------------------------------------------------------

        /// <summary>
        /// 一次爆炸结算：用 <see cref="Physics.OverlapSphere"/> 取候选，再全部交给
        /// <see cref="ExplosionResolver.Resolve"/> 算分（半径/衰减/击退/evilness 均为纯逻辑）。
        /// </summary>
        /// <param name="worldCenter">爆心世界坐标（Unity，y 向上）。</param>
        /// <param name="size">爆炸 size（Flash px，radius = size/2 + 20）。</param>
        /// <param name="maxDamage">爆心最大伤害（Flash）。</param>
        /// <param name="caster">施暴者（累加 evilness；可为 null，如炸药桶连锁）。</param>
        public ExplosionResult ResolveExplosion(Vector3 worldCenter, float size, float maxDamage, CrewBase caster)
        {
            return ResolveExplosion(worldCenter, size, maxDamage, caster, null);
        }

        /// <summary>
        /// 一次爆炸结算的完整入口。
        /// </summary>
        /// <param name="source">本次爆炸的弹体自身（连锁扫描时跳过，避免自触发）；可为 null。</param>
        public ExplosionResult ResolveExplosion(
            Vector3 worldCenter, float size, float maxDamage, CrewBase caster, WeaponProjectile source)
        {
            float radiusWorld = LevelGeometry.PixelsToUnits(ExplosionResolver.Radius(size));
            BattleExplosionFx.Spawn(worldCenter, radiusWorld, PhysicsWorld);
            Supplies?.ApplyExplosion(worldCenter, radiusWorld, maxDamage);
            int overlapCount = OverlapSphereScratch(
                ref _explosionOverlapScratch, worldCenter, radiusWorld, crewLayerMask);
            Collider[] overlaps = _explosionOverlapScratch;

            var candidates = new List<CrewBase>(overlapCount);
            var targets = new List<ExplosionTarget>(overlapCount);

            for (int i = 0; i < overlapCount; i++)
            {
                CrewBase crew = overlaps[i] != null ? overlaps[i].GetComponentInParent<CrewBase>() : null;
                if (crew == null || candidates.Contains(crew))
                    continue;

                candidates.Add(crew);
                Vector3 position = crew.transform.position;
                Vector2 px = LevelGeometry.ArenaToPixel(position);
                // 高度也换算到 Flash px 口径，使 3D 距离的平面分量与高度分量同尺度
                // （否则"高度差"会被按米参与、与 px 混算，爆炸范围会失真）。
                targets.Add(new ExplosionTarget(
                    px.x, px.y, LevelGeometry.UnitsToPixels(position.y), crew.Alive));
            }

            Vector2 centerPx = LevelGeometry.ArenaToPixel(worldCenter);
            ExplosionResult result = ExplosionResolver.Resolve(
                size, maxDamage, centerPx.x, centerPx.y,
                LevelGeometry.UnitsToPixels(worldCenter.y), targets);

            for (int i = 0; i < result.Hits.Length; i++)
            {
                ExplosionHit hit = result.Hits[i];
                CrewBase target = candidates[hit.Index];

                // ExplosionResolver 已 3D 泛化（docs/技术/3D空间模型对齐.md §5）：
                // 击退的平面两分量 → 世界 (X, Z)，竖直输出 DeltaVUp（世界 +Y，含固定 6k 抬升）→ 世界 Y。
                // 单位换算仍走 LevelGeometry.FlashSpeedScale（Flash px/帧 → 米/秒）。
                Vector3 deltaV = LevelGeometry.FlashVelocityDeltaToArena(hit.DeltaVx, hit.DeltaVy);
                deltaV.y = hit.DeltaVUp * LevelGeometry.FlashSpeedScale;
                int before = target.Health;
                Vector3 priorVelocity = target.CurrentVelocity;
                target.ApplyImpulseDelta(deltaV, reportPushOnly: hit.Damage < .5f);
                bool pushed = (target.CurrentVelocity - priorVelocity).sqrMagnitude >= .04f;
                target.SubtractHealth(hit.Damage);
                // Count this contact before the chain-reaction pass, not the next nearby event.
                if (source != null)
                    source.CountDirectContact(target.CrewId, before - target.Health, pushed);
            }

            if (caster != null)
                caster.AddEvilness(result.EvilnessGain);

            // §5.3：对箱体以距离判定命中即 box.explode()（炸药桶连锁）。
            // 近似：以爆心球形 OverlapSphere 扫描场上的可连锁弹体（文档为 AABB 最近点距离）。
            PulsePlacedProps(worldCenter, radiusWorld, caster);
            TriggerChainReactions(worldCenter, radiusWorld, source);

            LogExplosionDiagnostics(worldCenter, radiusWorld, result);

            return result;
        }

        /// <summary>扫描爆炸范围内可连锁引爆的弹体（§5.2 gunpowderBarrel），逐个触发。</summary>
        void TriggerChainReactions(Vector3 worldCenter, float radiusWorld, WeaponProjectile source)
        {
            int overlapCount = OverlapSphereScratch(
                ref _explosionOverlapScratch, worldCenter, radiusWorld, ~0);
            Collider[] overlaps = _explosionOverlapScratch;

            // 先快照再触发：连锁引爆会重入爆炸路径并复用同一块 OverlapSphere 缓冲，
            // 边遍历缓冲边引爆会读到被内层调用覆盖的条目。
            var triggers = new List<WeaponProjectile>(overlapCount);
            for (int i = 0; i < overlapCount; i++)
            {
                WeaponProjectile projectile = overlaps[i] != null
                    ? overlaps[i].GetComponentInParent<WeaponProjectile>()
                    : null;
                if (projectile == null || projectile == source || !projectile.TriggersOnBlast)
                    continue;
                if (!triggers.Contains(projectile))
                    triggers.Add(projectile);
            }

            for (int i = 0; i < triggers.Count; i++)
                triggers[i].DetonateFromBlast();
        }

        /// <summary>
        /// 爆炸诊断（一发一条）。[Conditional] 与 <c>Core.Log</c> 同符号——正式构建连调用点带
        /// 字符串构造整体剪除（独立构造语句不受 Log 内部条件编译保护，必须把构造也搬进来）。
        /// 一眼分辨「没炸 / 炸了没命中 / 命中但 0 伤害」；爆心世界坐标 + 半径米 + 每 hit 的候选索引/伤害。
        /// </summary>
        [System.Diagnostics.Conditional("UNITY_EDITOR")]
        [System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
        static void LogExplosionDiagnostics(Vector3 worldCenter, float radiusWorld, ExplosionResult result)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var line = new System.Text.StringBuilder(96);
            line.Append("[Battle] 爆炸结算 center=(")
                .Append(worldCenter.x.ToString("0.00", inv)).Append(", ")
                .Append(worldCenter.y.ToString("0.00", inv)).Append(", ")
                .Append(worldCenter.z.ToString("0.00", inv)).Append(") radius=")
                .Append(radiusWorld.ToString("0.00", inv)).Append("m hits=")
                .Append(result.Hits.Length);
            for (int i = 0; i < result.Hits.Length; i++)
            {
                line.Append(" [idx=").Append(result.Hits[i].Index)
                    .Append(" dmg=").Append(result.Hits[i].Damage.ToString("0.0", inv)).Append(']');
            }
            global::CheckersBrawl.Core.Log.Info(line.ToString());
        }

        /// <summary>
        /// OverlapSphereNonAlloc 写入 grow-only scratch，返回实际命中数（爆炸/范围判定共用范式）。
        /// NonAlloc 装满即视为可能截断（不报错），此时翻倍重查一次；稳态零分配。
        /// </summary>
        static int OverlapSphereScratch(
            ref Collider[] scratch, Vector3 center, float radius, int layerMask)
        {
            const int MaxScratch = 1024;
            Collider[] buffer = scratch;
            int count = Physics.OverlapSphereNonAlloc(
                center, radius, buffer, layerMask, QueryTriggerInteraction.Ignore);
            // 装满 = 可能截断：持续翻倍重查（爆炸候选必须全量，漏一个就是漏判命中），
            // 到上限仍满则吵闹一次——静默截断会把数据侧病根（场上碰撞体过多）藏成漏炸。
            while (count == buffer.Length && buffer.Length < MaxScratch)
            {
                buffer = new Collider[buffer.Length * 2];
                count = Physics.OverlapSphereNonAlloc(
                    center, radius, buffer, layerMask, QueryTriggerInteraction.Ignore);
            }
            scratch = buffer;
            if (count == buffer.Length)
                global::CheckersBrawl.Core.Log.Warn("[Battle] OverlapSphere scratch 达上限 " + buffer.Length
                    + " 仍满，结果可能截断——场上碰撞体数超出预期，请核查。");
            return count;
        }

        // ------------------------------------------------------------------
        // §5.1/§5.2 武器弹体生成
        // ------------------------------------------------------------------

        /// <summary>场上全部弹体（只读，调试/测试用）。</summary>
        public IReadOnlyList<WeaponProjectile> AllProjectiles => _projectiles;

        /// <summary>
        /// 跨回合常驻物注册表（放置物域纯数据，与弹体域 _projectiles 分立）：
        /// 已部署场景物按实体位置登记；回合边界不清理。
        /// </summary>
        public PersistentObjectRegistry PersistentObjects { get; } = new PersistentObjectRegistry();

        /// <summary>
        /// 使用一件武器：按 <see cref="ProjectileSpawnPlanner"/> 生成弹体，
        /// 并接上物理与引爆判定。返回生成的弹体数量。
        ///
        /// 【单一入口】一切武器使用（玩家投掷链）都必须经此生成，避免多条路径各写一套。
        /// </summary>
        /// <param name="stats">武器数值（来自 <see cref="WeaponCatalog"/>）。</param>
        /// <param name="owner">投掷者（累加 evilness；可为 null）。</param>
        /// <param name="originWorld">投掷起点（ThrowOrigin 高度，与预览同源）。</param>
        /// <param name="velocity">米制初速向量（<see cref="StandardThrowRules.LaunchVelocity"/>）。</param>
        public int SpawnWeaponProjectiles(
            WeaponStats stats, CrewBase owner, Vector3 originWorld, Vector3 velocity, DieRoll? roll = null)
        {
            // 地表型动作只能经专用空间判定；避免错误调用把锚/潮浪生成通用炸弹。
            if (FieldWeaponRules.Handles(stats.Id)) return 0;
            IReadOnlyList<ProjectileSpawn> plan = ProjectileSpawnPlanner.Plan(stats, originWorld, velocity);

            for (int i = 0; i < plan.Count; i++)
                CreateProjectile(stats, owner, plan[i], roll?.First);

            if (roll?.Second is DieFace partner && plan.Count == 1)
            {
                StartCoroutine(PlayPartner(stats, owner, plan[0], partner));
                return 2;
            }
            return plan.Count;
        }

        int _pendingDice;

        System.Collections.IEnumerator PlayPartner(WeaponStats stats, CrewBase owner, ProjectileSpawn spawn, DieFace face)
        {
            _pendingDice++;
            try
            {
                yield return new WaitForSeconds(0.18f);
                CreateProjectile(stats, owner, spawn, face);
            }
            finally { _pendingDice--; }
        }

        internal void ResolvePercentile(DieFace roll)
        {
            var live = _allCrews.FindAll(unit => unit != null && unit.Alive);
            if (live.Count == 0 || roll.IsDud) return;
            var chosen = live[UnityEngine.Random.Range(0, live.Count)];
            Vector3 point = chosen.transform.position;
            chosen.SubtractHealth(roll.Score);
            if (roll.GrantsBonus) QueueDiceBonus(point);
        }

        internal void QueueDiceBonus(Vector3 point) => StartCoroutine(PlayDiceBonus(point));

        Sprite _bonusSprite;
        public int DiceBonusesResolved { get; private set; }

        System.Collections.IEnumerator PlayDiceBonus(Vector3 point)
        {
            _pendingDice++;
            SpriteRenderer marker = null;
            try
            {
                if (_bonusSprite == null) _bonusSprite = Resources.Load<Sprite>("UI/wpn_anchor");
                if (_bonusSprite != null)
                {
                    marker = new GameObject("DiceBonus").AddComponent<SpriteRenderer>();
                    marker.transform.SetParent(transform, false);
                    marker.sprite = _bonusSprite;
                    marker.sortingOrder = 1;
                    marker.transform.localScale = Vector3.one * (2f / _bonusSprite.bounds.size.y);
                }
                const float duration = 0.32f;
                Vector3 badge = point + Vector3.up * 5f;
                for (float age = 0; age < duration; age += Time.deltaTime)
                {
                    if (marker != null)
                    {
                        marker.transform.position = badge + Vector3.up * (6f * (1 - age / duration));
                        if (Camera.main != null) marker.transform.rotation = Camera.main.transform.rotation;
                    }
                    yield return null;
                }
                if (marker != null) marker.transform.position = badge;
                var definition = WeaponCatalog.Get(WeaponId.Anchor);
                float radius = LevelGeometry.PixelsToUnits(definition.AabbRadius);
                float height = LevelGeometry.PixelsToUnits(64f);
                foreach (var unit in _allCrews)
                {
                    if (unit == null || !unit.Alive) continue;
                    Vector3 offset = unit.PhysicsCenter - point;
                    if (offset.y < 0 || offset.y >= height) continue;
                    if (offset.x * offset.x + offset.z * offset.z < radius * radius)
                        unit.SubtractHealth(definition.DirectDamage);
                }
                DiceBonusesResolved++;
            }
            finally { _pendingDice--; }

            if (marker == null) yield break;
            yield return new WaitForSeconds(30 * LevelGeometry.FrameSeconds);
            const float fade = 10 * LevelGeometry.FrameSeconds;
            for (float age = 0; age < fade; age += Time.deltaTime)
            {
                marker.color = new Color(1, 1, 1, 1f - age / fade);
                yield return null;
            }
            Destroy(marker.gameObject);
        }

        WeaponProjectile CreateProjectile(WeaponStats stats, CrewBase owner, in ProjectileSpawn spawn, DieFace? roll)
        {
            ProjectileProfile profile = ProjectileProfile.FromStats(stats);

            GameObject go;
            Rigidbody body;
            BoxCollider box;
            Material fallbackMaterial = null;

            var art = roll.HasValue ? ArtFor(roll.Value.Kind) : null;
            GameObject prefab = art == null ? ResolveVisualPrefab(stats.Id) : null;
            if (prefab != null)
            {
                go = Instantiate(prefab, spawn.WorldPosition, Quaternion.identity, transform);
                body = go.GetComponent<Rigidbody>();
                if (body == null)
                    body = go.AddComponent<Rigidbody>();
                box = go.GetComponent<BoxCollider>();
                if (box == null)
                    box = go.AddComponent<BoxCollider>();
            }
            else
            {
                go = new GameObject("WeaponProjectile_" + stats.DisplayName);
                go.transform.SetParent(transform, false);
                go.transform.position = spawn.WorldPosition;

                if (art == null)
                    fallbackMaterial = BuildFallbackVisual(go.transform, profile, stats.Id);

                body = go.AddComponent<Rigidbody>();
                box = go.AddComponent<BoxCollider>();
            }

            box.size = new Vector3(profile.ColliderWidth, profile.ColliderHeight, profile.ColliderDepth);
            box.isTrigger = false;

            WeaponProjectile projectile = go.GetComponent<WeaponProjectile>();
            if (projectile == null)
                projectile = go.AddComponent<WeaponProjectile>();

            projectile.Initialize(stats, this, owner, spawn.Kinematic, spawn.WorldVelocity);
            projectile.Roll = roll;
            if (art != null) projectile.DieVisual = art.Attach(go.transform);
            else ProjectilePropFlightVisuals.TryReplace(stats.Id, projectile, profile, spawn.WorldVelocity);
            // 兜底材质所有权移交弹体（OnDestroy 按播放/编辑分支销毁）。工厂无缓存、每弹一份
            // 独立实例，逐弹销毁不会误伤其他弹体或任何资产材质。
            projectile.AttachOwnedMaterial(fallbackMaterial);

            if (!_projectiles.Contains(projectile))
                _projectiles.Add(projectile);

            if (!spawn.Kinematic && owner != null && !roll.HasValue)
                projectile.BeginFeedback(++_throwToken, owner);
            return projectile;
        }

        int _throwToken;

        // 放置物没有可归因的即时命中；持续演出另在最后一次实际接触之后结账。
        void AnnounceBoardAction(CrewBase owner, WeaponId id) =>
            new BoardActionReceipt(this, owner, id).Resolve(ThrowEndKind.Other);

        sealed class BoardActionReceipt
        {
            readonly ThrowFeedbackPayload _begin;
            int _damage, _victim = -1;
            bool _multipleVictims;
            HashSet<int> _pushes;

            internal BoardActionReceipt(BattleController battle, CrewBase owner, WeaponId weapon)
            {
                _begin = new ThrowFeedbackPayload(++battle._throwToken, owner.CrewId, owner.TeamIndex, weapon);
                EventBus.Publish(BattleEvents.ThrowBegan, _begin);
            }

            internal void Contact(CrewBase pawn, int before, Vector3 previousVelocity)
            {
                int removed = before - pawn.Health;
                if (removed > 0)
                {
                    if (_victim >= 0 && pawn.CrewId != _victim) _multipleVictims = true;
                    _victim = pawn.CrewId;
                    _damage += removed;
                }
                else if ((pawn.CurrentVelocity - previousVelocity).sqrMagnitude >= .04f)
                {
                    _pushes ??= new HashSet<int>();
                    _pushes.Add(pawn.CrewId);
                }
            }

            internal void Resolve(ThrowEndKind end = ThrowEndKind.FieldComplete) =>
                EventBus.Publish(BattleEvents.ThrowResolved, new ThrowFeedbackPayload(
                    _begin.Token, _begin.CrewId, _begin.TeamIndex, _begin.Weapon, end,
                    _damage, _pushes?.Count ?? 0, _multipleVictims ? -1 : _victim));
        }

        /// <summary>
        /// 按武器挑弹体外观 Prefab：八枚金币走大号金币，其余（现阶段只有普通炸弹）走标准小炸弹。
        /// 未接线时回落 <c>projectilePrefab</c>，再空则程序化图元兜底。
        /// </summary>
        GameObject ResolveVisualPrefab(WeaponId id)
        {
            if (id == WeaponId.PiecesOfEight && piecesOfEightPrefab != null)
                return piecesOfEightPrefab;
            return projectilePrefab;
        }

        /// <summary>
        /// 程序化兜底外观：图元 + 颜色（无 Prefab 时仍可区分武器）。返回新建的兜底材质，
        /// 所有权归调用方（随即移交弹体、由其 <c>OnDestroy</c> 释放）；shader 拿不到时
        /// 返回 null（渲染器已禁用）。
        ///
        /// 【为什么走像素化路径】弹体是**不透明**几何，正好由现役前向物体 pass 收（透明件走透明通道）；
        /// 颜色/色带/描边全走 <see cref="PixelartMaterialFactory"/> 的配方，不在调用点写档数。
        /// 【为什么不能混别的材质】URP/Lit（或内置 Standard）的 `material.color` 材质混进本路径的
        /// 物体 pass 会"那片像素花屏、一行报错都没有"（见 PixelartStageKit 类头）。
        /// </summary>
        static Material BuildFallbackVisual(Transform parent, ProjectileProfile profile, WeaponId id)
        {
            GameObject visual = GameObject.CreatePrimitive(
                profile.Shape == ProjectileShape.Box ? PrimitiveType.Cube : PrimitiveType.Sphere);
            visual.name = "Visual";
            visual.transform.SetParent(parent, false);
            visual.transform.localScale = new Vector3(
                profile.ColliderWidth, profile.ColliderHeight, profile.ColliderDepth);

            // 物理碰撞由根节点的 BoxCollider 负责；图元自带碰撞体移除，避免重复。
            Collider primitiveCollider = visual.GetComponent<Collider>();
            if (primitiveCollider != null)
                Destroy(primitiveCollider);

            Renderer renderer = visual.GetComponent<Renderer>();
            if (renderer == null)
                return null;

            Material material = PixelartMaterialFactory.Create("PixelartProjectile", TintFor(id));
            if (material != null)
                renderer.material = material;
            else
                // 物体 shader 拿不到（构建被剔除）时禁用渲染器而不是留着图元默认材质——
                // 播放器构建里 builtin 默认材质会被剥离，渲染成粉色方块。
                renderer.enabled = false;
            return material;
        }

        /// <summary>武器颜色（仅表现，便于在场景里区分弹体）。</summary>
        static Color TintFor(WeaponId id)
        {
            switch (id)
            {
                case WeaponId.Cannonball: return new Color(0.15f, 0.15f, 0.18f);
                case WeaponId.CherryBomb: return new Color(0.85f, 0.1f, 0.12f);
                case WeaponId.Dynamite: return new Color(0.9f, 0.3f, 0.08f);
                case WeaponId.Boulder: return new Color(0.45f, 0.42f, 0.38f);
                case WeaponId.Banana: return new Color(0.95f, 0.85f, 0.15f);
                case WeaponId.Mine: return new Color(0.25f, 0.25f, 0.3f);
                case WeaponId.ParachuteBomb: return new Color(0.2f, 0.35f, 0.8f);
                case WeaponId.RumBottle: return new Color(0.3f, 0.7f, 0.35f);
                case WeaponId.PiecesOfEight: return new Color(0.95f, 0.78f, 0.2f);
                case WeaponId.GunpowderBarrel: return new Color(0.5f, 0.28f, 0.1f);
                case WeaponId.WoodenCrate: return new Color(0.6f, 0.42f, 0.2f);
                default: return Color.white;
            }
        }

        /// <summary>由弹体在 <c>OnDestroy</c> 反注册。</summary>
        public void UnregisterProjectile(WeaponProjectile projectile)
        {
            if (projectile != null)
                _projectiles.Remove(projectile);
        }

        /// <summary>
        /// 半径内的全部角色（三维 <see cref="Physics.OverlapSphere"/>，按实例去重），写入 <paramref name="results"/>。
        /// 范围判定的公共查询口（爆炸表现、表现层辅助查询等共用）——避免各处各写一份
        /// OverlapSphere + GetComponentInParent。
        /// </summary>
        public void CollectCrewsInRadius(Vector3 worldCenter, float radiusWorld, List<CrewBase> results)
        {
            if (results == null)
                return;

            results.Clear();
            int overlapCount = OverlapSphereScratch(
                ref _crewOverlapScratch, worldCenter, radiusWorld, crewLayerMask);
            Collider[] overlaps = _crewOverlapScratch;

            for (int i = 0; i < overlapCount; i++)
            {
                CrewBase crew = overlaps[i] != null
                    ? overlaps[i].GetComponentInParent<CrewBase>()
                    : null;
                if (crew != null && !results.Contains(crew))
                    results.Add(crew);
            }
        }

        // ------------------------------------------------------------------
        // §3.3 胜负与得分
        // ------------------------------------------------------------------

        /// <summary>双方按本场目标判定胜负。无王冠规则时为全灭判定。</summary>
        public void CheckMatchOver()
        {
            // 先兑现已触箱的奖励，避免最后一击与短演出同帧导致已领物品消失。
            if (!_spawned || _spawnFailed || _matchFinished || Supplies?.Busy == true || IsFieldWeaponActive || IsCherrySplitActive)
                return;

            bool team0Alive = PlayerStanding;
            bool team1Alive = RivalStanding;
            if (!TurnRules.IsMatchOver(team0Alive, team1Alive))
                return;

            CommitMatchResult(TurnRules.ComputeOutcome(team0Alive, team1Alive, _teams[1].AiControlled));
        }

        /// <summary>Only an explicit player confirmation may turn an active adventure into a defeat.</summary>
        internal bool TryConcedePlayerRun()
        {
            if (!_spawned || _spawnFailed || _matchFinished || IsMatchOver || !IsPlayerRunBattle)
                return false;

            PlayerConcededRun = true;
            CommitMatchResult(MatchOutcome.LevelFailed);
            return true;
        }

        void CommitMatchResult(MatchOutcome outcome)
        {
            _matchFinished = true;
            FinishCoinBurst();
            if (PlayerConcededRun)
            {
                ClearFieldWeapon();
                ClearCherrySplits();
                foreach (var projectile in _projectiles)
                    if (projectile != null) projectile.enabled = false;
            }
            Supplies?.Dispose();

            // §3.3 / §7.3：1P 才有该得分口径；2P 热座记 0。
            int score = 0;
            if (_teams[1].AiControlled && !PlayerConcededRun)
                score = ScoreRules.LevelScore(_teams[0].AverageHealth, _teams[0].TotalTurnsTaken, LevelNumber);

            if (_runBinding != null)
            {
                var fallen = _runTeam.ConvertAll(crew => crew == null || !crew.Alive);
                if (RoguelikeRunApi.FinishBattle(_runBinding, outcome == MatchOutcome.Team0Win, fallen))
                {
                    if (IsPlayerRunBattle && !RoguelikeUnlockStore.TryFlush(SaveManager.Instance))
                        Log.Warn("[闯关] 解锁进度尚未保存，返回选关时重试。");
                    Debug.Log($"肉鸽结算 {outcome}，剩余复活额度 {RoguelikeRunApi.LastBattle.ReviveQuotaAfter}，路线门 {RoguelikeRunApi.Run.RouteDoors.Count}");
                }
            }

            EventBus.Publish(BattleEvents.MatchFinished, new MatchFinishedPayload(
                (int)outcome, score, _teams[1].AiControlled));
        }
    }
}
