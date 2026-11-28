using System;
using System.Collections.Generic;
using PirateCrew.Core;
using PirateCrew.Combat;
using PirateCrew.Data;
using PirateCrew.Visual;
using PirateCrew.Battle.Levels;
using PirateCrew.Rendering.Pixelart;
using PirateCrew.SceneArt;
using UnityEngine;

namespace PirateCrew.Battle
{
    /// <summary>
    /// 战斗组装与结算根。
    ///
    /// 【对应章节】§4.3（按布阵坐标/队伍实例化出战单位）、§5.5（水位 = waterTileY*32）、
    ///             §5.3（Physics.OverlapSphere 取候选 → <see cref="ExplosionResolver"/> 纯逻辑算分 →
    ///             应用伤害与击退）、§3.3（胜负 <see cref="TurnRules.ComputeOutcome"/> /
    ///             得分 <see cref="ScoreRules.LevelScore"/>）、§4.4（落水即死）。
    ///
    /// 【3D 化决策】坐标/重力/初速换算全部集中在 <see cref="LevelGeometry"/>；
    /// 全局重力设为 Flash weight=1 的等价连续重力，物理帧率设为原版 25fps，
    /// 保证 <see cref="TrajectoryPreview"/> 与实弹轨迹同源（详见 LevelGeometry 类头）。
    ///
    /// 【爆炸坐标约定】<see cref="ExplosionResolver.Resolve"/> 在 Flash 平面约定下算平面分量（单位 px/帧）；
    /// 本类把世界坐标投到 XZ 平面换成 Flash 像素，再拿回结果：
    /// 平面两分量经 <see cref="LevelGeometry.FlashVelocityDeltaToArena"/> 落到世界 (X, Z)，
    /// 竖直项 <c>DeltaVUp</c>（含原版固定上抛 6k）直接落到世界 +Y。
    ///
    /// 【内容来源】关卡数据全部来自**关卡资产**（<c>Assets/Data/Levels/</c>，关卡=唯一概念，
    /// 创始人 2026-10-23 裁决）。本类**不判定内容来源**——优先级（-artReviewLevel 覆盖 &gt;
    /// 待战关卡 &gt; 兜底关 1）只写在 <see cref="LevelSourceResolver"/> 一处，结果经
    /// <see cref="LevelSource"/> 注入。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BattleController : MonoBehaviour
    {
        [Header("组装引用（场景内直连）")]
        [SerializeField] PirateBase piratePrefab;
        [Tooltip("单位视觉预制体（单一外观档，2026-10-05 职业外观塌缩裁决）：由 CrewVisualPrefabBuilder 生成；"
                 + "为空回落 piratePrefab（方块兜底）。")]
        [SerializeField] PirateBase crewVisualPrefab;
        [SerializeField] Transform team0Root;
        [SerializeField] Transform team1Root;
        [Tooltip("水面物体（承载常驻的 WaterSimulationDriver 水模拟；其 MeshRenderer/WaterTessellator "
                 + "已在装配期禁用，海面渲染统一走 OceanRig）。运行时只把 y 设为水位（§5.5）。")]
        [SerializeField] Transform waterPlane;
        [SerializeField] TurnManager turnManager;
        [SerializeField] BattleInteractionController interaction;
        [SerializeField] BattleCameraDriver battleCamera;

        [Header("武器弹体（可选 Prefab；为空时程序化构建，无需重新装配既有场景）")]
        [Tooltip("弹体 Prefab；需要含 Rigidbody/Collider/WeaponProjectile。为空时用图元 + 颜色兜底构建。")]
        [SerializeField] GameObject projectilePrefab;

        [Header("瓦片地形（可选；为空时竞技场保持平坦地面）")]
        [Tooltip("地形视图；由 BattleSceneSetup 装配。为空时地形系统仍会建网格（供 AI 查询），但不渲染碰撞块。")]
        [SerializeField] BattleTerrainView terrainView;

        [Header("场景美术（可选）")]
        [Tooltip("关卡无关的静态陈设装配器：开局按实际关卡号重建船/岛/道具的合并网格。"
                 + "由 BattleSceneSetup 装配；为空时场景保持无静态陈设（地形与玩法不受影响）。")]
        [SerializeField] RuntimeSceneArt sceneArt;

        [Header("海面（可选）")]
        [Tooltip("战斗海面材质（Ocean_Water.mat）；必须由场景引用入构建包——运行时 Shader.Find "
                 + "在播放器里查不到未引用的 shader（实拍踩坑：海面变纯白兜底盘）。为空时运行时兜底。")]
        [SerializeField] Material worldOceanMaterial;

        [Header("层掩码")]
        [Tooltip("爆炸候选与单位射线用的层。")]
        [SerializeField] LayerMask pirateLayerMask = ~0;
        [Tooltip("瞄准目标点射线用的地面/瓦片层。")]
        [SerializeField] LayerMask groundLayerMask = ~0;

        [Header("模式")]
        [Tooltip("true = 1P（team2 由 AI 控制）；false = 2P 热座。")]
        [SerializeField] bool team1IsAi = true;

        readonly List<PirateBase> _allPirates = new List<PirateBase>();
        readonly List<WeaponProjectile> _projectiles = new List<WeaponProjectile>();
        readonly BattleTeam[] _teams = new BattleTeam[2];

        // ---- 物理查询 scratch（grow-only，稳态零逐帧分配；纪律同 PirateBase 的接触点 scratch）----
        /// <summary>CollectPiratesInRadius 的 OverlapSphere 缓冲：结果在同一次调用内
        /// 全部搬进 results 后即不再读取，复用不影响调用方。</summary>
        Collider[] _pirateOverlapScratch = new Collider[32];
        /// <summary>爆炸路径（ResolveExplosion / TriggerChainReactions）的 OverlapSphere 缓冲：
        /// ResolveExplosion 在调用 TriggerChainReactions 前已读完缓冲；链式引爆会重入本缓冲，
        /// 因此 TriggerChainReactions 先把待引爆弹体快照进局部列表再逐个触发。</summary>
        Collider[] _explosionOverlapScratch = new Collider[32];

        BattlePlan _plan;
        /// <summary>本局的关卡来源（计划/地形/水位/图幅都在它里面；解析只发生在 Battle/Levels）。</summary>
        LevelSource _source;
        bool _spawned;
        bool _matchFinished;
        float _waterWorldY;
        int _nextPirateId;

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

        /// <summary>瓦片地形网格（纯 C#；平坦竞技场时也非 null，只是全部 0 块）。AI 的落点/放置查询用它。</summary>
        public HeightfieldGrid Terrain { get; private set; }

        /// <summary>全部角色。</summary>
        public IReadOnlyList<PirateBase> AllPirates => _allPirates;

        /// <summary>水面世界 Y（Unity 约定，y 向上）。</summary>
        public float WaterWorldY => _waterWorldY;

        /// <summary>爆炸/单位射线层掩码。</summary>
        public LayerMask PirateLayerMask => pirateLayerMask;

        /// <summary>地面/瞄准射线层掩码。</summary>
        public LayerMask GroundLayerMask => groundLayerMask;

        /// <summary>当前回合队伍（由 TurnManager 维护）。</summary>
        public BattleTeam CurrentTeam => turnManager != null ? turnManager.CurrentTeam : _teams[0];

        /// <summary>相机聚焦参考点（用于 panToCharacter 的"离相机中心最近"判定）。</summary>
        public Vector3 CameraFocusPoint => battleCamera != null ? battleCamera.FocusPoint : transform.position;

        /// <summary>对局是否已结束。</summary>
        public bool IsMatchOver => TurnRules.IsMatchOver(_teams[0].AnyAlive, _teams[1].AnyAlive);

        // ------------------------------------------------------------------
        // 生命周期
        // ------------------------------------------------------------------

        void Awake()
        {
            if (!BuildLevelSource())
                return;

            RebuildSceneArt();
            ApplyPhysicsConvention();
            SpawnTeams();
        }

        void Start()
        {
            // Awake 取不到关卡资产时已报错，这里不再往下推进（回合/结算都需要出战计划）。
            if (_plan == null)
                return;

            if (waterPlane != null)
            {
                Vector3 p = waterPlane.position;
                p.y = _waterWorldY;
                waterPlane.position = p;
            }

            SetupBattleEnvironment();

            EventBus.Publish(BattleEvents.BattleStarted, new BattleStartedPayload(LevelNumber, TeamCount));

            if (turnManager != null)
                turnManager.StartBattle();
            else
                global::PirateCrew.Core.Log.Error("[BattleController] 未接线 TurnManager，回合不会推进。");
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
            // 物理口径是本局临时覆写：退出战斗时还原，避免菜单/其它场景继续吃 -30 m/s² 与 25 Hz。
            if (!_physicsConventionApplied)
                return;

            Physics.gravity = _previousGravity;
            Time.fixedDeltaTime = _previousFixedDeltaTime;
            _physicsConventionApplied = false;
        }

        void OnTurnEnded(int teamNumber)
        {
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

        void Update()
        {
            if (!_spawned || _matchFinished)
                return;

            // §4.4 落水即死：全局规则，每帧对所有存活角色判定。
            for (int i = 0; i < _allPirates.Count; i++)
            {
                PirateBase pirate = _allPirates[i];
                if (pirate != null && pirate.Alive)
                    pirate.CheckWaterDeath(_waterWorldY);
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
        /// 解析结果把出战计划、逻辑高度场、水位、图幅、氛围档全部算好，本方法只做两件本地事：
        /// 取出计划/地形（供 <see cref="Plan"/> / <see cref="Terrain"/> 查询），以及给非世界图路径
        /// 建碰撞层（<c>BattleTerrainView</c> 只建隐形 BoxCollider，不建格子渲染层）。
        /// </summary>
        /// <returns>取到关卡内容返回 true；资产缺失（构建配置错误）返回 false 并报错。</returns>
        bool BuildLevelSource()
        {
            _source = LevelSourceResolver.Resolve();
            if (_source == null)
            {
                global::PirateCrew.Core.Log.Error("[BattleController] 取不到任何关卡数据：检查 Assets/Data/Levels/Resources/LevelCatalog.asset "
                    + "是否已生成并列入构建（或开发者机上的 Assets/Data/**/_golden/*.json 是否齐全）。本局不组建战斗。");
                return false;
            }

            if (!string.IsNullOrEmpty(_source.Notice))
                global::PirateCrew.Core.Log.Warn(_source.Notice);

            _plan = _source.Plan;
            Terrain = _source.Terrain;
            _waterWorldY = _source.WaterWorldY;

            _teams[0] = new BattleTeam(1, aiControlled: false);
            _teams[1] = new BattleTeam(2, aiControlled: team1IsAi);

            // 地形只有碰撞层，视觉由烘焙件负责。
            if (terrainView != null)
                terrainView.RenderCollidersOnly(Terrain);

            return true;
        }

        /// <summary>
        /// 按关卡号重建静态陈设：<see cref="RuntimeSceneArt"/> 走烘焙 prefab 装配（云朵/岛壳/危险虚线）。
        /// 只做表现：不触碰地形协议。
        /// </summary>
        void RebuildSceneArt()
        {
            if (sceneArt != null)
                sceneArt.RebuildFor(_source.LevelNumber);
        }

        /// <summary>
        /// 战斗环境接线（Start 调用，**统一走这一条路径**）：
        /// 海面（<see cref="Water.OceanRig"/> 圆盘，按竞技场图幅外扩）、
        /// 水模拟域重配（障碍掩码按本局地形实时烘）。落水死亡仍是纯 Y 阈值判定，不依赖水面碰撞。
        ///
        /// 【退役器为何删除（2026-09-19，管线合并前置）】旧场景靠运行时退役器藏旧残留
        /// （Seabed_* 海床 / 烘焙小地图瓦层 / 旧水面渲染）。场景重烘后：装配器已不产 Seabed_* 与
        /// 烘焙瓦层，旧水面的 Renderer/WaterTessellator 在 <c>BattleSceneSetup.CreateWaterPlane</c>
        /// 烘焙期就置为禁用——渲染退役在场景层落实，运行时不再需要任何"定向隐藏"逻辑。
        ///
        /// 【水模拟契约】<c>Water.WaterSimulationDriver</c> 常驻（其物体失活会触发 OnDisable 清
        /// <c>_WaterSimEnabled</c>，高度场路径整体静默失效，所以驱动必须活跃），模拟域按本局重配：
        /// 域心 = 图心、域边长随最大跨度（<see cref="Water.WaterSimRules.WorldDomainSizeForSpan"/>，
        /// clamp [128, 256]）；地形栅格传入后障碍掩码按站面实时烘，涟漪在岛缘反射、不再穿岛。
        /// 直接组件调用沿用 <c>Water.OceanRig.Create</c> / <c>Water.WaterSimulationDriver.InjectSplash</c>
        /// 的先例，不做 GameObject.Find。
        /// </summary>
        void SetupBattleEnvironment()
        {
            // 域尺寸与环境半径：取竞技场世界尺寸（已在 LevelSource 里算完）。
            float spanX = _source.SpanX;
            float spanZ = _source.SpanZ;
            var arenaCenter = new Vector2(spanX * 0.5f, spanZ * 0.5f);

            // 水模拟域重配（装配期一次）：驱动常驻后其 Awake 推出的默认域仍钉在旧竞技场口径，
            // 需要显式搬到本局图心；Instance 为空（未接线）时静默跳过，不阻塞装配。
            // 地形栅格（Awake → BuildLevelSource 已建）一并传入：障碍掩码按站面实时烘，
            // 涟漪在岛缘反射、不再穿岛（视觉审计 §四.2）。
            if (Water.WaterSimulationDriver.Instance != null)
            {
                Water.WaterSimulationDriver.Instance.ConfigureWorldDomain(
                    arenaCenter,
                    Mathf.Max(spanX, spanZ),
                    Terrain,
                    LevelGeometry.WaterSurfaceY,
                    _source.SpanX,
                    _source.SpanZ);
            }

            // 【云端漫步：场景自带连续海面时不要再铺全局海面】第 1 关的海是 CloudWalk
            // prefab 里的一份**连续浅海**（水面/海床/水下鱼群海草都在场景件内，海面铺到
            // 画面外）。全局 OceanRig 是不透明圆盘、同高度 y=-0.4，会先把海床/鱼群挡在
            // 深度后面，场景内的水下世界永远看不见。判据用"场景件里有没有 CloudSeaWater
            // 组件"，不按关卡号硬编码——别的关将来也可以用自家水体。
            bool hasOwnWater = sceneArt != null
                && sceneArt.GetComponentInChildren<global::PirateCrew.SceneArt.CloudSea.CloudSeaWater>(true) != null;
            if (hasOwnWater)
            {
                global::PirateCrew.Core.Log.Info("[BattleController] 场景自带连续海面（CloudSeaWater）："
                    + "本关不创建全局 OceanRig，水下鱼群/海草由场景自身渲染。");
            }
            else
            {
                Water.OceanRig.Create(
                    Water.OceanConfig.ForArena(
                        arenaCenter, spanX * 0.5f, spanZ * 0.5f),
                    material: worldOceanMaterial,
                    parent: transform,
                    followCamera: battleCamera != null ? battleCamera.GetComponent<Camera>() : null);
            }

            // 远裁剪面经 BattleCameraDriver 的例外口抬高（唯一写入者契约，见 Driver 类头）；
            // 无 Driver 的兜底场景才直写相机。
            // 【按需求推导，不写死大数】需求量 = 本关可达的最松取景档下"可见地面范围"的视线深度上界
            // （见 CameraFraming.MinFarClipForOrthoSize：基准档 ≈42、全景上限 ≈134），
            // SetFarClipForSpan 内部再保底 OrthoFarClip（200）。
            // 档位基准与 Driver 同源：有图幅用图幅，没有则 Driver 沿用 DefaultWorldSpan（全景档 30）。
            // 活海面是"跟随相机、半径 4200"的圆盘，其可见部分恒落在该范围内——按整盘口径
            // （OceanFarClipMin = 4500）抬高会把远裁剪放大 20 余倍，那是出图整盘入画的口径，不用于此处。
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

        void SpawnTeams()
        {
            if (piratePrefab == null && crewVisualPrefab == null)
            {
                global::PirateCrew.Core.Log.Error("[BattleController] 未配置 PirateBase 预制体，无法生成出战单位。");
                return;
            }

            for (int i = 0; i < _plan.Entries.Count; i++)
            {
                SpawnPlanEntry entry = _plan.Entries[i];
                Transform root = entry.TeamIndex == 0 ? team0Root : team1Root;
                if (root == null)
                    root = transform;

                // 单一外观档（2026-10-05 职业外观塌缩裁决）；未接线回落 piratePrefab（方块兜底）。
                PirateBase prefab = crewVisualPrefab != null ? crewVisualPrefab : piratePrefab;
                if (prefab == null)
                    continue;

                // 站面抬升：单位脚底要落在地表上（LevelGeometry 的 WorldPosition 只算基础地面，
                // 站面高度在 BattleController 这一层叠加，避免改 LevelGeometry 的口径）。
                // 枢轴高度按**当前预制体碰撞箱世界半高**算：方块兜底 0.5，Crew 视觉预制体
                // 根缩放 y=0.5 ⇒ 半高 0.25；旧实现固定 0.5 会让 Crew 整队悬空 0.25 m。
                Vector3 spawnPosition = entry.WorldPosition;
                float ground = SpawnGroundWorldY(entry);
                float pivot = UnitPivotHeightFor(prefab);
                spawnPosition.y = ground + pivot;
                Debug.Log($"[SpawnTeams] {entry.TypeName} t{entry.TeamIndex} "
                    + $"cell=({entry.CellX},{entry.CellY}) world=({entry.WorldPosition.x:F2},{entry.WorldPosition.z:F2}) "
                    + $"ground={ground:F2} pivot={pivot:F2} spawnY={spawnPosition.y:F2}");

                var spawnEntry = new SpawnPlanEntry(
                    entry.TeamIndex, entry.TypeName, entry.Luck, entry.CellX, entry.CellY,
                    spawnPosition, entry.InitialWeapons);

                PirateBase pirate = Instantiate(prefab, spawnPosition, Quaternion.identity, root);
                pirate.Initialize(_nextPirateId++, spawnEntry);
                _allPirates.Add(pirate);
                _teams[entry.TeamIndex].Add(pirate);
            }

            // 按关氛围规则：空中关（云端/天空岛）的螃蟹是滩涂生物、出现在云侧读作噪点，
            // 按关移除（规则本体在 AmbientBudget.CrabsAllowedForLevel，纯函数可无头测）。
            FindFirstObjectByType<global::PirateCrew.Ambient.AmbientDirector>()
                ?.ApplyLevelCrabRules(LevelNumber);

            _spawned = true;
        }

        /// <summary>
        /// 单位枢轴离地高度 = 预制体碰撞箱的**世界半高**（脚底贴地）。
        /// 方块兜底 PirateBase 根缩放 y=1 → 0.5；Crew 视觉预制体根缩放 y=0.5 → 0.25。
        /// 旧实现固定用 <see cref="LevelGeometry.UnitPivotHeight"/>（0.5），Crew 单位会悬空
        /// 0.25 m（实拍：脚底与云面之间一条缝）。
        /// </summary>
        static float UnitPivotHeightFor(PirateBase prefab)
        {
            BoxCollider box = prefab.GetComponent<BoxCollider>();
            if (box != null)
                return Mathf.Max(0.01f, box.size.y * prefab.transform.localScale.y * 0.5f);
            CapsuleCollider capsule = prefab.GetComponent<CapsuleCollider>();
            if (capsule != null)
                return Mathf.Max(0.01f, capsule.height * prefab.transform.localScale.y * 0.5f);
            return LevelGeometry.UnitPivotHeight;
        }

        /// <summary>
        /// 出生站面的世界 Y（不含 <see cref="LevelGeometry.UnitPivotHeight"/>，调用方叠加）。
        /// 优先级整块在 <see cref="Levels.SpawnGroundRules"/>（纯 C#，无头可测）：
        ///
        ///   ① 数据优先——岛带逐格高度（v4 类体素，穹顶烘焙进 LevelData）时光栅化后的
        ///      <see cref="Terrain"/> 即站面（blockWorldHeight 量化台阶，判定场与可见穹顶同源）；
        ///   ② 穹顶兜底——数据缺失而空岛根激活（<see cref="RuntimeSceneArt.RebuildFor"/> 按关卡号
        ///      开关，Awake 时序先于出生）时逐点贴 <see cref="FloatingIslandDome"/>
        ///      （短期方案，保留为「场景有穹顶、资产没高度数据」窗口期的回退）；
        ///   ③ 平顶兜底——逻辑高度场平顶；④ 基础地面。
        /// </summary>
        float SpawnGroundWorldY(in SpawnPlanEntry entry)
        {
            GameObject islandRoot = sceneArt != null ? sceneArt.SkyIslandRoot : null;
            bool domeActive = islandRoot != null && islandRoot.activeInHierarchy;

            return Levels.SpawnGroundRules.GroundWorldY(
                _source != null ? _source.Asset : null,
                Terrain,
                entry.WorldPosition.x, entry.WorldPosition.z,
                entry.CellX, entry.CellY,
                domeActive,
                domeActive ? islandRoot.transform.position : Vector3.zero);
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

            IReadOnlyList<PirateBase> characters = team.Characters;
            for (int i = 0; i < characters.Count; i++)
            {
                PirateBase c = characters[i];
                if (c != null && c.Alive)
                    c.ResetForTurnStart();
            }
        }

        /// <summary>inactivity 判定：是否有角色/弹体在动，或玩家正在瞄准。</summary>
        public bool IsAnythingActive()
        {
            for (int i = 0; i < _allPirates.Count; i++)
            {
                PirateBase pirate = _allPirates[i];
                if (pirate != null && pirate.Alive && pirate.IsMoving())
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
        public bool SelectCharacter(PirateBase pirate)
        {
            BattleTeam team = CurrentTeam;
            if (team == null || pirate == null || !pirate.Alive || pirate.TeamIndex != team.TeamIndex)
                return false;

            // 已经选过同一角色（continueTurn）或尚未选人时才允许；换人需未行动。
            bool again = team.SelectedCharacter == pirate;
            if (!team.Select(pirate, again))
                return false;

            // ActionSelected 频道在真正执行动作（抛自己/用武器/end go）时由交互控制器发布；
            // 这里只做镜头聚焦提示与清零 inactivity（选择本身也是"有活动"）。
            EventBus.Publish(BattleEvents.CameraFocusRequested, pirate.transform);
            if (turnManager != null)
                turnManager.NotifyActivity();
            return true;
        }

        /// <summary>广播一次动作选择（BattleInteractionController 在真正执行动作时调用）。</summary>
        public void NotifyActionSelected(PirateBase pirate, BattleActionKind kind)
        {
            if (pirate == null)
                return;

            EventBus.Publish(BattleEvents.ActionSelected, new ActionSelectedPayload(
                pirate.PirateId, pirate.TeamIndex, kind));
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
        /// <param name="caster">施暴者（累加 evilness；可为 null，如火药桶连锁）。</param>
        public ExplosionResult ResolveExplosion(Vector3 worldCenter, float size, float maxDamage, PirateBase caster)
        {
            return ResolveExplosion(worldCenter, size, maxDamage, caster, null);
        }

        /// <summary>
        /// 一次爆炸结算的完整入口。
        /// </summary>
        /// <param name="source">本次爆炸的弹体自身（连锁扫描时跳过，避免自触发）；可为 null。</param>
        public ExplosionResult ResolveExplosion(
            Vector3 worldCenter, float size, float maxDamage, PirateBase caster, WeaponProjectile source)
        {
            float radiusWorld = LevelGeometry.PixelsToUnits(ExplosionResolver.Radius(size));
            int overlapCount = OverlapSphereScratch(
                ref _explosionOverlapScratch, worldCenter, radiusWorld, pirateLayerMask);
            Collider[] overlaps = _explosionOverlapScratch;

            var candidates = new List<PirateBase>(overlapCount);
            var targets = new List<ExplosionTarget>(overlapCount);

            for (int i = 0; i < overlapCount; i++)
            {
                PirateBase pirate = overlaps[i] != null ? overlaps[i].GetComponentInParent<PirateBase>() : null;
                if (pirate == null || candidates.Contains(pirate))
                    continue;

                candidates.Add(pirate);
                Vector3 position = pirate.transform.position;
                Vector2 px = LevelGeometry.ArenaToPixel(position);
                // 高度也换算到 Flash px 口径，使 3D 距离的平面分量与高度分量同尺度
                // （否则"高度差"会被按世界单位参与、与 px 混算，爆炸范围会失真）。
                targets.Add(new ExplosionTarget(
                    px.x, px.y, LevelGeometry.UnitsToPixels(position.y), pirate.Alive));
            }

            Vector2 centerPx = LevelGeometry.ArenaToPixel(worldCenter);
            ExplosionResult result = ExplosionResolver.Resolve(
                size, maxDamage, centerPx.x, centerPx.y,
                LevelGeometry.UnitsToPixels(worldCenter.y), targets);

            for (int i = 0; i < result.Hits.Length; i++)
            {
                ExplosionHit hit = result.Hits[i];
                PirateBase target = candidates[hit.Index];

                // ExplosionResolver 已 3D 泛化（docs/设计/3D空间模型对齐.md §5）：
                // 击退的平面两分量 → 世界 (X, Z)，竖直输出 DeltaVUp（世界 +Y，含固定 6k 抬升）→ 世界 Y。
                // 单位换算仍走 LevelGeometry.FlashSpeedScale（Flash px/帧 → 世界单位/秒）。
                Vector3 deltaV = LevelGeometry.FlashVelocityDeltaToArena(hit.DeltaVx, hit.DeltaVy);
                deltaV.y = hit.DeltaVUp * LevelGeometry.FlashSpeedScale;
                target.ApplyImpulseDelta(deltaV);
                target.SubtractHealth(hit.Damage);
            }

            if (caster != null)
                caster.AddEvilness(result.EvilnessGain);

            // §5.3：对箱体以距离判定命中即 box.explode()（火药桶连锁）。
            // M2 近似：以爆心球形 OverlapSphere 扫描场上的可连锁弹体（文档为 AABB 最近点距离）。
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
            global::PirateCrew.Core.Log.Info(line.ToString());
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
                global::PirateCrew.Core.Log.Warn("[Battle] OverlapSphere scratch 达上限 " + buffer.Length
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
        /// 将来 mine/gunpowderBarrel/woodenCrate/cannon 放置时经
        /// <see cref="PersistentObjectHandle"/> 登记；回合边界不清理（容器语义）。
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
            WeaponStats stats, PirateBase owner, Vector3 originWorld, Vector3 velocity)
        {
            IReadOnlyList<ProjectileSpawn> plan = ProjectileSpawnPlanner.Plan(stats, originWorld, velocity);

            for (int i = 0; i < plan.Count; i++)
                CreateProjectile(stats, owner, plan[i]);

            return plan.Count;
        }

        WeaponProjectile CreateProjectile(WeaponStats stats, PirateBase owner, in ProjectileSpawn spawn)
        {
            ProjectileProfile profile = ProjectileProfile.FromStats(stats);

            GameObject go;
            Rigidbody body;
            BoxCollider box;
            Material fallbackMaterial = null;

            if (projectilePrefab != null)
            {
                go = Instantiate(projectilePrefab, spawn.WorldPosition, Quaternion.identity, transform);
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
            // 兜底材质所有权移交弹体（OnDestroy 按播放/编辑分支销毁）。工厂无缓存、每弹一份
            // 独立实例，逐弹销毁不会误伤其他弹体或任何资产材质。
            projectile.AttachOwnedMaterial(fallbackMaterial);

            if (!_projectiles.Contains(projectile))
                _projectiles.Add(projectile);

            return projectile;
        }

        /// <summary>
        /// 程序化兜底外观：图元 + 颜色（无 Prefab 时仍可区分武器）。返回新建的兜底材质，
        /// 所有权归调用方（随即移交弹体、由其 <c>OnDestroy</c> 释放）；shader 拿不到时
        /// 返回 null（渲染器已禁用）。
        ///
        /// 【为什么走像素化路径】弹体是**不透明**几何，正好由现役前向物体 pass 收（透明件走透明通道）；
        /// 颜色/色带/描边全走 <see cref="PixelartMaterialFactory"/> 的配方，不在调用点写档数。
        /// 旧实现用 URP/Lit（或内置 Standard）的 `material.color`——那是旧前向着色链的材质，
        /// 混进本路径的物体 pass 会"那片像素花屏、一行报错都没有"（见 PixelartStageKit 类头）。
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
        public void CollectPiratesInRadius(Vector3 worldCenter, float radiusWorld, List<PirateBase> results)
        {
            if (results == null)
                return;

            results.Clear();
            int overlapCount = OverlapSphereScratch(
                ref _pirateOverlapScratch, worldCenter, radiusWorld, pirateLayerMask);
            Collider[] overlaps = _pirateOverlapScratch;

            for (int i = 0; i < overlapCount; i++)
            {
                PirateBase pirate = overlaps[i] != null
                    ? overlaps[i].GetComponentInParent<PirateBase>()
                    : null;
                if (pirate != null && !results.Contains(pirate))
                    results.Add(pirate);
            }
        }

        // ------------------------------------------------------------------
        // §3.3 胜负与得分
        // ------------------------------------------------------------------

        /// <summary>检查并结算对局结果（任一方全灭即结束）。幂等。</summary>
        public void CheckMatchOver()
        {
            if (_matchFinished)
                return;

            bool team0Alive = _teams[0].AnyAlive;
            bool team1Alive = _teams[1].AnyAlive;
            if (!TurnRules.IsMatchOver(team0Alive, team1Alive))
                return;

            _matchFinished = true;

            MatchOutcome outcome = TurnRules.ComputeOutcome(team0Alive, team1Alive, _teams[1].AiControlled);

            // §3.3 / §7.3：1P 才有该得分口径；2P 热座记 0。
            int score = 0;
            if (_teams[1].AiControlled)
                score = ScoreRules.LevelScore(_teams[0].AverageHealth, _teams[0].TotalTurnsTaken, LevelNumber);

            EventBus.Publish(BattleEvents.MatchFinished, new MatchFinishedPayload(
                (int)outcome, score, _teams[1].AiControlled));
        }
    }
}
