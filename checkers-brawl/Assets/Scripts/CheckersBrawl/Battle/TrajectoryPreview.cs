using System.Collections.Generic;
using CheckersBrawl.Rendering.Pixelart;
using UnityEngine;
using UnityEngine.Rendering;
using MaterialProps = CheckersBrawl.Rendering.RenderGlobals.MaterialProps;
using CheckersBrawl.Battle.Terrain;

namespace CheckersBrawl.Battle
{
    /// <summary>
    /// 轨迹预览。跳跃由 JumpRules 采样，其余轨迹由 ThrowTrajectory 采样。
    ///
    /// 【预览规格（投掷行为契约 #9）】可判定行为：
    ///   1. **落点终止**：跳跃沿碰撞后的路径继续至实际落点、落水或出界；
    ///   2. **不入地**：写入的全部采样点 y ≥ 地面（穿地点按 y 插值收在地面）；
    ///   3. **落点标记恒显**：兜底步数内穿地必显示标记；
    ///   4. **方向可读**：整条弧线连续可见，落点用高对比度准星标出。
    ///
    /// 【视觉形态 — 变体 A「磁轨光带」· 像素块状版】
    ///   所有视觉元素都先换算到**相机平面艺术像素网格**（1 格 = <see cref="PixelScaleContract.ArtPixelMeters"/>，
    ///   1080p 下 = 2 屏幕像素），再用 1×1 艺术像素的小方块拼出来——没有 LineRenderer、
    ///   没有连续丝带、没有任意角度的斜边，边缘与场景同颗粒：
    ///   · **光带**：1 px 亮青核心 + 1 px 半透明青色晕边，沿弧线逐像素光栅化（阶梯状）；
    ///   · **刻度**：每 10 art px 一条 1×3 px 深青横档，读成扫描测距轨；
    ///   · **脉冲**：3 颗 3×3 px 菱形像素光点沿弧线逐像素移动；
    ///   · **落点准星**：深墨底衬的像素十字，准星和范围圈在场景特效之后绘制；
    ///   · **起手**：角色根部（transform.position）放 5×5 px 空心圆环锚点（外一圈 1 px 晕边），
    ///     并用 1 px 虚线引线连到实际出手点（手部）——视觉从脚下起弧，物理弹道仍严格从手部起算。
    ///   起手圆环/引线是 UI 语义的覆盖标记（`_ZTest = 8`，纯覆盖），保证不被角色本体盖住；
    ///   光带本体吃深度遮挡（`_ZTest = 4`，被地形挡住）。
    ///
    /// 【材质】本件走 <c>CheckersBrawl/PostLineTransparent</c>（标准前向透明，颜色 = 贴图 × 顶点色 ×
    /// _BaseColor）：颜色全烘在网格顶点色里，材质只当通道。组件上序列化了源材质
    /// （预制件 LineRenderer 的 sharedMaterial）时以它为源克隆；没有时现造一份
    /// （<see cref="BuildFallbackMaterial"/>）。
    ///
    /// 【预览 = 实弹】初速与重力由调用方（<see cref="BattleInteractionController"/>）从
    /// <see cref="StandardThrowRules"/> 取**与执行同源**的值传入；本类不自算任何弹道参数。
    /// 视觉下移到根部只画“根部圆环 + 根部→出手点引线”，不改采样起点、不改落点。
    /// </summary>
    [DefaultExecutionOrder(50)]
    public sealed class TrajectoryPreview : MonoBehaviour
    {
        /// <summary>落点标记的抬高（米，防与地面 z-fight）。</summary>
        public const float ImpactMarkerLift = 0.06f;

        // ------------------------------------------------------------------
        // 调参（长度单位一律 = 艺术像素，1 art px = PixelScaleContract.ArtPixelMeters）
        // ------------------------------------------------------------------

        [Header("光带（单位：艺术像素）")]
        [Tooltip("亮芯宽度（艺术像素，1 = 单像素线）。")]
        [SerializeField] int railCorePixels = 1;

        [Tooltip("亮芯两侧的晕边宽度（艺术像素）。")]
        [SerializeField] int railHaloPixels = 1;

        [Tooltip("刻度间隔（沿弧线的艺术像素数）。")]
        [SerializeField] int tickEveryPixels = 10;

        [Tooltip("刻度长度（艺术像素）。")]
        [SerializeField] int tickLengthPixels = 3;

        [Header("流动脉冲（单位：艺术像素）")]
        [Tooltip("沿光带循环飞行的像素光点数。")]
        [SerializeField] int pulseCount = 3;

        [Tooltip("脉冲沿整条弧线循环一次的频率（次/秒）。")]
        [SerializeField] float pulseTravelsPerSecond = 0.55f;

        [Tooltip("脉冲菱形边长（艺术像素，奇数）。")]
        [SerializeField] int pulseSizePixels = 3;

        [Header("落点准星（单位：艺术像素）")]
        [Tooltip("是否显示预测落点准星。")]
        [SerializeField] bool showImpactMarker = true;

        [Tooltip("准星外框半径（艺术像素，17×17 对应 8）。")]
        [SerializeField] int reticleRadiusPixels = 8;

        [Tooltip("预制体上自带的轨迹 LineRenderer；Awake 时禁用。")]
        [SerializeField] LineRenderer legacyLine;

        // ------------------------------------------------------------------
        // 像素格累积（键 = (x,y)，value 保留最高优先级的颜色）
        // ------------------------------------------------------------------

        struct PixelCell
        {
            public int Priority;
            public Vector3 Center;
            public Color32 Color;
        }

        struct PixelPoint
        {
            public int X;
            public int Y;
            public float Z;
        }

        const int PriorityHalo = 0;
        const int PriorityCore = 1;
        const int PriorityTick = 2;

        readonly Dictionary<long, PixelCell> _cells = new Dictionary<long, PixelCell>(4096);
        readonly List<PixelCell> _cellList = new List<PixelCell>(4096);

        // 起手件的 grow-only 复用缓冲（Show/LateUpdate 在瞄准与相机平滑期逐帧重建，零分配——
        // 口径同 BattleController 的 _crewOverlapScratch）
        readonly List<Vector3> _originVerts = new List<Vector3>(64);
        readonly List<Color32> _originColors = new List<Color32>(64);
        readonly List<int> _originTris = new List<int>(96);

        Mesh _arcMesh;
        MeshFilter _arcFilter;
        Vector3[] _vertices;
        Color32[] _colors;
        int[] _triangles;

        /// <summary>弹道预测与预览指示的完整选项（纯数据）。</summary>
        public struct PreviewOptions
        {
            public BattlePhysicsWorld PhysicsWorld;
            public Vector3 HalfExtents;
            public float GravityY;
            public bool StopOnContact;
            public float Friction;
            public float Bounce;
            public int MaxBounces;
            public int IgnoreObstacleId;
            public float BlastRadiusMeters;
            public bool Clamped;
            public bool BlockedByObstacle;
            public bool Jump;
            public bool Boulder;
            public BattleController DyeBoard;
            public int ParasolLevel;
            public Vector3? DesiredTarget;
            public bool DrawOriginLeadIn;
            public Color? RingColorOverride;
        }

        Mesh _originMesh;
        MeshFilter _originFilter;
        Mesh _blastRingMesh;
        MeshFilter _blastRingFilter;
        Material _blastRingMaterial;

        Transform[] _pulses;
        Material _pulseMaterial;

        Transform _reticle;
        Transform _ringA;
        Transform _ringB;
        Transform _brackets;

        // 运行期资源登记（OnDestroy 逐项释放，见其注释）：子件 GO 随本物体销毁，
        // Mesh/Material 是孤儿资产、必须显式销毁。共享件（脉冲材质、环材质）只登记一份、只销毁一次。
        Mesh _pulseMesh;
        Mesh _ringMeshA;
        Mesh _ringMeshB;
        Mesh _bracketMesh;
        Material _arcMaterial;
        Material _originMaterial;
        Material _ringMaterial;
        Material _bracketMaterial;
        /// <summary>仅当源材质是兜底新建（<see cref="FallbackPreviewMaterial"/>）时非空；资产材质不登记不销毁。</summary>
        Material _fallbackBaseMaterial;

        Camera _camera;
        /// <summary>像素管线 rig 缓存（格网相位锚与粒度的来源；与 _camera 同生命周期重取）。</summary>
        Rendering.Pixelart.PixelartCameraRig _pixelRig;
        readonly Vector3[] _samples = new Vector3[StandardThrowRules.PreviewMaxSteps];
        int _sampleCount;
        readonly BoulderRoll.Forecast _roll = new BoulderRoll.Forecast();
        bool _sigBoulder, _sigDye;
        readonly List<Vector3> _dyeViolet = new(BoardFieldRules.DyeStepsPerArm + 1);
        readonly List<Vector3> _dyeCyan = new(BoardFieldRules.DyeStepsPerArm + 1);
        public int DyePreviewSamples => _dyeViolet.Count + _dyeCyan.Count;
        bool _visible;
        Vector3 _lastImpact;
        internal Vector3 ImpactMarkerPoint => _lastImpact;
        bool _hasImpact;
        BallisticHit _lastHit;
        bool _exitWater;
        float _lastBlastRadius;
        bool _lastClamped;
        bool _lastBlocked;
        bool _lastDrawLeadIn = true;
        Color? _lastRingColorOverride;

        // 重建时的相机基（光栅化与方块落点共用）
        Vector3 _camPos;
        Vector3 _camRight;
        Vector3 _camUp;
        Vector3 _camForward;
        float _unit;

        // 重建签名（同一次瞄准内相机不动、参数不变时跳过重建）
        bool _hasSignature;
        Vector3 _sigOrigin;
        Vector3 _sigVelocity;
        Vector3 _sigCamPos;
        Quaternion _sigCamRot;
        float _sigUnit;
        float _sigBlastRadius;
        bool _sigDrawLeadIn;
        bool _sigClamped;
        bool _sigBlocked;
        BallisticHitKind _sigHitKind;
        Color? _sigRingColorOverride;
        ITerrainCollision _sigTerrain;

        ITerrainCollision _samplerTerrain;
        BattlePhysicsWorld _fallbackWorld;

        // 高可读像素珠配色（全不依赖白底冲淡，外圈统一 1 px 深墨衬底）
        static readonly Color32 kHalo = new Color32(0x14, 0x10, 0x1A, 0xEC);
        static readonly Color32 kCoreGold = new Color32(0xFF, 0xD2, 0x3F, 0xFF);
        static readonly Color32 kCoreGoldTip = new Color32(0xFF, 0x9F, 0x1C, 0xFF);
        static readonly Color32 kCoreClampedRed = new Color32(0xFF, 0x3B, 0x30, 0xFF);
        static readonly Color32 kCoreBlockedOrange = new Color32(0xFF, 0x8A, 0x24, 0xFF);
        static readonly Color32 kCoreWaterCyan = new Color32(0x38, 0xCF, 0xFF, 0xFF);
        static readonly Color32 kPulse = new Color32(0xFF, 0xFF, 0xFF, 0xFF);
        static readonly Color32 kReticle = new Color32(0xFF, 0xFF, 0xFF, 0xFF);
        static readonly Color32 kReticleBright = new Color32(0xFF, 0xFF, 0xFF, 0xFF);

        static readonly Color TintGold = new Color(1.00f, 0.82f, 0.25f, 1.00f);
        static readonly Color TintClampedRed = new Color(1.00f, 0.23f, 0.19f, 1.00f);
        static readonly Color TintBlockedOrange = new Color(1.00f, 0.54f, 0.14f, 1.00f);
        static readonly Color TintWaterCyan = new Color(0.22f, 0.81f, 1.00f, 1.00f);

        void Awake()
        {
            if (legacyLine == null)
                legacyLine = GetComponent<LineRenderer>();
            if (legacyLine != null)
                legacyLine.enabled = false;   // 遗留的连续细线：直接禁用（现役预览不用它）

            ResolveCamera();
            EnsureVisuals();
        }

        /// <summary>兼容简化入口：按默认炸弹半径与地形碰撞刷新轨迹预览。</summary>
        public void Show(Vector3 originWorld, Vector3 velocity, ITerrainCollision terrain = null)
        {
            BattlePhysicsWorld world = ResolveFallbackWorld(terrain);
            Show(originWorld, velocity, new PreviewOptions
            {
                PhysicsWorld = world,
                HalfExtents = Vector3.one * LevelGeometry.PixelsToUnits(Combat.StandardBombRules.HalfSizePixels),
                GravityY = StandardThrowRules.LaunchGravityY,
                StopOnContact = true,
                Friction = Combat.ProjectileContactRules.DefaultFriction,
                Bounce = Combat.ProjectileContactRules.DefaultBounce,
                MaxBounces = 0,
                IgnoreObstacleId = int.MinValue,
                BlastRadiusMeters = 0f,
                Clamped = false,
                BlockedByObstacle = false,
                DrawOriginLeadIn = true,
            });
        }

        /// <summary>
        /// 完整确定性预览入口：使用与实弹同一 <see cref="BattlePhysicsWorld"/>、碰撞半尺寸、
        /// 超距夹取标红与地面杀伤范围圈。返回仿真命中结果与飞行时长供 HUD 显示。
        /// </summary>
        public BallisticHit Show(
            Vector3 originWorld, Vector3 velocity, in PreviewOptions options, out float flightSeconds)
        {
            return Show(originWorld, velocity, options, out flightSeconds, out _);
        }

        public BallisticHit Show(Vector3 originWorld, Vector3 velocity, in PreviewOptions options,
            out float flightSeconds, out bool obstructed)
        {
            int count;
            BallisticHit hit;
            bool blocked = false;
            bool landed = options.Jump
                ? JumpRules.PredictLanding(options.PhysicsWorld, originWorld, velocity, options.HalfExtents,
                    options.IgnoreObstacleId, _samples, out count, out hit, out flightSeconds, out blocked)
                : options.ParasolLevel > 0
                    ? ParasolGlideRules.PredictLanding(options.PhysicsWorld, originWorld, velocity, options.HalfExtents,
                        options.ParasolLevel, options.GravityY, options.Friction, options.Bounce, options.IgnoreObstacleId,
                        _samples, out count, out hit, out flightSeconds, out blocked)
                    : ThrowTrajectory.Simulate(options.PhysicsWorld, originWorld, velocity, options.HalfExtents,
                        options.GravityY, options.StopOnContact, options.Friction, options.Bounce,
                        options.MaxBounces, options.IgnoreObstacleId, _samples, out count, out hit, out flightSeconds);
            obstructed = options.BlockedByObstacle || blocked;
            if (landed && options.ParasolLevel == 0 && options.DesiredTarget is Vector3 target
                && hit.Kind != BallisticHitKind.Water)
            {
                float intended = new Vector2(target.x - originWorld.x, target.z - originWorld.z).magnitude;
                float reached = new Vector2(hit.SurfacePoint.x - originWorld.x, hit.SurfacePoint.z - originWorld.z).magnitude;
                obstructed |= Vector3.Distance(hit.SurfacePoint, target) > 1.75f && reached < intended - 1.25f;
                if (options.Jump) obstructed |= PointAimRules.MissedJumpLayer(target, hit);
            }

            if (!landed || count < 1)
            {
                HideVisuals();
                return BallisticHit.None;
            }

            Camera cam = ResolveCamera();
            if (cam == null)
            {
                HideVisuals();
                return BallisticHit.None;
            }

            EnsureVisuals();
            if (_arcFilter == null)
            {
                HideVisuals();
                return BallisticHit.None;
            }

            // 跳跃时弧线、流光和落脚圈共用脚底基准，碰撞与外部查询仍保留棋子中心。
            if (options.Jump)
            {
                Vector3 offset = Vector3.up * options.HalfExtents.y;
                originWorld -= offset;
                for (int i = 0; i < count; i++)
                    _samples[i] -= offset;
                _samples[count - 1] = hit.SurfacePoint;
            }
            ITerrainCollision terrain = options.PhysicsWorld?.TerrainCollision;
            Vector3 impact = options.Jump ? hit.SurfacePoint :
                PointAimRules.PreviewSurface(terrain, hit, options.HalfExtents);
            bool changedLanding = _sampleCount != count || _lastImpact != impact;
            _sampleCount = count;
            _visible = true;
            _lastImpact = impact;
            _hasImpact = true;
            _lastHit = hit;
            _exitWater = options.PhysicsWorld?.HasExitWater == true;
            _lastBlastRadius = Mathf.Max(0f, options.BlastRadiusMeters);
            _lastClamped = options.Clamped;
            _lastBlocked = obstructed;
            _lastDrawLeadIn = options.DrawOriginLeadIn;
            _lastRingColorOverride = options.RingColorOverride;

            float unitNow = ScreenArtPixelWorldSize();

            bool dirty = !_hasSignature || changedLanding
                || _sigOrigin != originWorld
                || _sigVelocity != velocity
                || !ReferenceEquals(_sigTerrain, terrain)
                || _sigCamPos != cam.transform.position
                || _sigCamRot != cam.transform.rotation
                || !Mathf.Approximately(_sigUnit, unitNow)
                || !Mathf.Approximately(_sigBlastRadius, _lastBlastRadius)
                || _sigBoulder != options.Boulder || _sigDye != (options.DyeBoard != null)
                || _sigDrawLeadIn != _lastDrawLeadIn
                || _sigClamped != _lastClamped
                || _sigBlocked != _lastBlocked
                || _sigHitKind != _lastHit.Kind
                || _sigRingColorOverride != _lastRingColorOverride;

            if (dirty)
            {
                CacheCamera(cam);
                _sigBoulder = options.Boulder;
                _sigDye = options.DyeBoard != null;
                _dyeViolet.Clear();
                _dyeCyan.Clear();
                if (_sigDye && BoardFieldRules.TryDyeContact(options.DyeBoard, hit, out _, out var foot))
                {
                    var axis = BoardFieldRules.DyeSplitAxis(velocity);
                    BoardFieldRules.TraceDyeArm(options.PhysicsWorld, foot, axis, _dyeViolet);
                    BoardFieldRules.TraceDyeArm(options.PhysicsWorld, foot, -axis, _dyeCyan);
                }
                _roll.Clear();
                if (options.Boulder && hit.Kind == BallisticHitKind.Floor)
                    _roll.Predict(options.PhysicsWorld, count > 1 ? _samples[count - 2] : originWorld,
                        velocity, options.HalfExtents, options.GravityY, options.IgnoreObstacleId, count - 1);
                RebuildArc(originWorld, count);
                RebuildOrigin(originWorld);
                RebuildBlastRing(impact, _lastBlastRadius, terrain);
                _sigOrigin = originWorld;
                _sigVelocity = velocity;
                _sigTerrain = terrain;
                _sigCamPos = cam.transform.position;
                _sigCamRot = cam.transform.rotation;
                _sigUnit = _unit;
                _sigBlastRadius = _lastBlastRadius;
                _sigDrawLeadIn = _lastDrawLeadIn;
                _sigClamped = _lastClamped;
                _sigBlocked = _lastBlocked;
                _sigHitKind = _lastHit.Kind;
                _sigRingColorOverride = _lastRingColorOverride;
                _hasSignature = true;
            }

            _arcFilter.gameObject.SetActive(true);
            _originFilter.gameObject.SetActive(_lastDrawLeadIn);
            bool nearSelfBlocked = _lastBlocked && Vector3.Distance(originWorld, impact) < 0.75f;
            if (_blastRingFilter != null)
                _blastRingFilter.gameObject.SetActive(_lastBlastRadius > 0.05f && !nearSelfBlocked);

            if (showImpactMarker)
                PlaceReticle(impact, cam);
            else if (_reticle != null)
                _reticle.gameObject.SetActive(false);

            ApplyIndicatorTint();

            for (int i = 0; i < _pulses.Length; i++)
                _pulses[i].gameObject.SetActive(true);

            Animate(Time.time);
            return hit;
        }

        public BallisticHit Show(Vector3 originWorld, Vector3 velocity, in PreviewOptions options)
        {
            return Show(originWorld, velocity, options, out _);
        }

        /// <summary>隐藏轨迹。</summary>
        public void Hide()
        {
            HideVisuals();
        }

        void HideVisuals()
        {
            _visible = false;
            _sampleCount = 0;
            _roll.Clear();
            _dyeViolet.Clear();
            _dyeCyan.Clear();
            _hasSignature = false;
            _hasImpact = false;

            if (_arcFilter != null)
                _arcFilter.gameObject.SetActive(false);
            if (_originFilter != null)
                _originFilter.gameObject.SetActive(false);
            if (_blastRingFilter != null)
                _blastRingFilter.gameObject.SetActive(false);
            if (_reticle != null)
                _reticle.gameObject.SetActive(false);
            if (_pulses != null)
            {
                for (int i = 0; i < _pulses.Length; i++)
                {
                    if (_pulses[i] != null && _pulses[i].gameObject.activeSelf)
                        _pulses[i].gameObject.SetActive(false);
                }
            }
        }

        /// <summary>
        /// 运行期资源释放：本类懒建的 Mesh/Material 全是运行期 new 的孤儿资产，不随场景卸载
        /// 自动回收，销毁时显式逐个释放——播放期 Destroy、编辑器 DestroyImmediate
        /// （与工程内其它运行期资源登记同一条口径）。每件只登记一份、只销毁一次：
        /// 脉冲材质被全部脉冲渲染器共享、环材质被两帧虚线环共享，销毁一次即全体失效；
        /// 兜底源材质只在它是新建件（<see cref="_fallbackBaseMaterial"/>）时销毁，
        /// 来自资产（legacyLine.sharedMaterial）的不在此列。子件 GO 播放期随本物体销毁，
        /// 仅编辑器下单独移除本组件时需要显式拆，防场景留孤儿。
        /// </summary>
        void OnDestroy()
        {
            if (_arcFilter != null)
                DestroyRuntimeObject(_arcFilter.gameObject);
            if (_originFilter != null)
                DestroyRuntimeObject(_originFilter.gameObject);
            if (_blastRingFilter != null)
                DestroyRuntimeObject(_blastRingFilter.gameObject);
            if (_pulses != null)
            {
                for (int i = 0; i < _pulses.Length; i++)
                {
                    if (_pulses[i] != null)
                        DestroyRuntimeObject(_pulses[i].gameObject);
                }
            }
            if (_reticle != null)
                DestroyRuntimeObject(_reticle.gameObject);

            DestroyRuntimeObject(_arcMesh);
            DestroyRuntimeObject(_originMesh);
            DestroyRuntimeObject(_blastRingMesh);
            DestroyRuntimeObject(_pulseMesh);
            DestroyRuntimeObject(_ringMeshA);
            DestroyRuntimeObject(_ringMeshB);
            DestroyRuntimeObject(_bracketMesh);
            DestroyRuntimeObject(_arcMaterial);
            DestroyRuntimeObject(_originMaterial);
            DestroyRuntimeObject(_blastRingMaterial);
            DestroyRuntimeObject(_pulseMaterial);
            DestroyRuntimeObject(_ringMaterial);
            DestroyRuntimeObject(_bracketMaterial);
            DestroyRuntimeObject(_fallbackBaseMaterial);
        }

        /// <summary>播放期 Destroy、编辑器 DestroyImmediate；空与假 null（已销毁）直接跳过。</summary>
        void DestroyRuntimeObject(Object obj)
        {
            if (obj == null)
                return;
            if (Application.isPlaying)
                Destroy(obj);
            else
                DestroyImmediate(obj);
        }

        /// <summary>
        /// 取渲染相机：优先用缓存，仅缓存失效（被销毁，Unity 假 null）时重取 <c>Camera.main</c>——
        /// Show/LateUpdate 在瞄准期逐帧走这里，不能帧帧打 Camera.main。主相机被销毁重建
        /// （战斗相机重摆）由空判兜底自然重取。
        /// </summary>
        Camera ResolveCamera()
        {
            if (_camera == null)
                _camera = Camera.main;
            if (_pixelRig == null)
            {
                _pixelRig = Rendering.RenderGlobals.ActiveRig != null
                    ? Rendering.RenderGlobals.ActiveRig
                    : (_camera != null ? _camera.GetComponent<Rendering.Pixelart.PixelartCameraRig>() : null);
            }
            return _camera;
        }

        /// <summary>
        /// 按地形取地表采样器；地形引用变化时才重建 fallback world。
        /// </summary>
        BattlePhysicsWorld ResolveFallbackWorld(ITerrainCollision terrain)
        {
            if (terrain == null)
                return null;
            if (_fallbackWorld == null || !ReferenceEquals(_samplerTerrain, terrain))
            {
                _samplerTerrain = terrain;
                _fallbackWorld = _fallbackWorld ?? new BattlePhysicsWorld();
                _fallbackWorld.Configure(terrain, LevelGeometry.WaterSurfaceY, 0f, 0f);
            }
            return _fallbackWorld;
        }

        void LateUpdate()
        {
            if (!_visible || _sampleCount < 1)
                return;

            Camera cam = ResolveCamera();
            if (cam == null)
                return;

            float unitNow = ScreenArtPixelWorldSize();
            if (_sigCamPos != cam.transform.position
                || _sigCamRot != cam.transform.rotation
                || !Mathf.Approximately(_sigUnit, unitNow))
            {
                CacheCamera(cam);
                RebuildArc(_sigOrigin, _sampleCount);
                RebuildOrigin(_sigOrigin);
                RebuildBlastRing(_lastImpact, _lastBlastRadius, _sigTerrain);
                _sigCamPos = cam.transform.position;
                _sigCamRot = cam.transform.rotation;
                _sigUnit = _unit;
                if (showImpactMarker && _hasImpact)
                    PlaceReticle(_lastImpact, cam);
            }

            Animate(Time.time);
        }

        // ------------------------------------------------------------------
        // 每帧动画：像素脉冲游走 + 准星帧交替
        // ------------------------------------------------------------------

        void Animate(float time)
        {
            Camera cam = _camera;
            if (cam == null)
                return;

            // 脉冲：按采样索引推进（采样 = 等时间步，走速与实弹同源）；
            // 位置吸附到艺术像素格，端点缩放不变（避免亚像素边），只做透明度呼吸。
            if (_pulses != null)
            {
                int n = Mathf.Max(1, pulseCount);
                float pulseScale = _unit / PixelScaleContract.ArtPixelMeters;
                Vector3 pulseScaleVec = new Vector3(pulseScale, pulseScale, 1f);
                for (int i = 0; i < _pulses.Length; i++)
                {
                    float t = Mathf.Repeat(time * pulseTravelsPerSecond + (float)i / n, 1f);
                    Vector3 p = SnapToPixelGrid(SampleAt(t));
                    _pulses[i].position = p;
                    _pulses[i].rotation = cam.transform.rotation;
                    _pulses[i].localScale = pulseScaleVec;
                }
                if (_pulseMaterial != null)
                {
                    float a = 0.80f + 0.20f * Mathf.Sin(time * 8f);
                    _pulseMaterial.SetColor(MaterialProps.BaseColor, new Color(1f, 1f, 1f, a));
                }
            }

            // 准星：紧凑十字准星 + 深墨底衬（无杂乱双圈）。
            if (_reticle != null && _reticle.gameObject.activeSelf)
            {
                if (_ringA != null && !_ringA.gameObject.activeSelf)
                    _ringA.gameObject.SetActive(true);
                if (_ringB != null && _ringB.gameObject.activeSelf)
                    _ringB.gameObject.SetActive(false);
            }
        }

        /// <summary>按归一化弧长索引取样点（线性插值，t ∈ [0,1]）。</summary>
        Vector3 SampleAt(float t)
        {
            int last = _sampleCount - 1;
            float f = Mathf.Clamp01(t) * last;
            int i = Mathf.Clamp(Mathf.FloorToInt(f), 0, last);
            int j = Mathf.Min(i + 1, last);
            return Vector3.Lerp(_samples[i], _samples[j], f - i);
        }

        // ------------------------------------------------------------------
        // 相机平面像素网格
        // ------------------------------------------------------------------

        /// <summary>
        /// 恒定屏幕比例尺：1 个屏幕艺术像素在当前视野与滚轮缩放下的世界米数。
        /// 无论切换远景（_orthoScaleMultiplier）还是滚轮缩放（PixelartZoom），
        /// 抛物线珠串、脉冲与准星在屏幕上的像素粗细与大小保持恒定。
        /// </summary>
        float ScreenArtPixelWorldSize()
        {
            float baseUnit = _pixelRig != null
                ? _pixelRig.UnitSize
                : (_camera != null && _camera.orthographic
                    ? (_camera.orthographicSize * 2f) / Mathf.Max(1f, PixelScaleContract.ReferenceCanvasHeight)
                    : PixelScaleContract.ArtPixelMeters);
            float zoom = Mathf.Max(1f, PixelartZoom.Current);
            return baseUnit / zoom;
        }

        void CacheCamera(Camera cam)
        {
            Transform t = cam.transform;
            _camRight = t.right;
            _camUp = t.up;
            _camForward = t.forward;
            _unit = ScreenArtPixelWorldSize();
            _camPos = _pixelRig != null ? _pixelRig.SnappedViewOrigin : t.position;
        }

        PixelPoint ToPixel(Vector3 world)
        {
            Vector3 local = world - _camPos;
            return new PixelPoint
            {
                X = Mathf.RoundToInt(Vector3.Dot(local, _camRight) / _unit),
                Y = Mathf.RoundToInt(Vector3.Dot(local, _camUp) / _unit),
                Z = Vector3.Dot(local, _camForward),
            };
        }

        Vector3 CellCenter(int x, int y, float z)
        {
            return _camPos
                + _camRight * (x * _unit)
                + _camUp * (y * _unit)
                + _camForward * z;
        }

        /// <summary>
        /// 世界坐标在相机平面内吸附到艺术像素网格；深度沿视线保持不变。
        /// 与 <see cref="ToPixel"/>/<see cref="CellCenter"/> 同一套相位锚
        /// （<see cref="CacheCamera"/> 缓存的已吸附取景原点），不各自取相机位。
        /// </summary>
        Vector3 SnapToPixelGrid(Vector3 world)
        {
            Vector3 right = _camRight;
            Vector3 up = _camUp;
            Vector3 forward = _camForward;
            Vector3 origin = _camPos;
            Vector3 local = world - origin;
            float unit = _unit;
            float x = Mathf.Round(Vector3.Dot(local, right) / unit) * unit;
            float y = Mathf.Round(Vector3.Dot(local, up) / unit) * unit;
            float z = Vector3.Dot(local, forward);
            return origin + right * x + up * y + forward * z;
        }

        // ------------------------------------------------------------------
        // 像素珠串抛物线（2×2 饱和核心 + 1 px 深墨外边，浅白/深水背景均一眼可读）
        // ------------------------------------------------------------------

        void RebuildArc(Vector3 originWorld, int count)
        {
            _cells.Clear();

            float arcAccum = 0f;
            float nextBeadAt = 0f;
            if (count > 0)
                RasterizeBeadSegment(originWorld, _samples[0], 0f, count > 1 ? 1f / count : 1f, ref arcAccum, ref nextBeadAt);
            for (int i = 0; i < count - 1; i++)
            {
                float ta = (float)(i + 1) / count;
                float tb = (float)(i + 2) / count;
                RasterizeBeadSegment(_samples[i], _samples[i + 1], ta, tb, ref arcAccum, ref nextBeadAt);
            }

            if (_roll.Count > 0) RasterizeRoll();
            if (_dyeViolet.Count > 0) DrawDyeRoute(_dyeViolet, new Color32(214, 140, 255, 255));
            if (_dyeCyan.Count > 0) DrawDyeRoute(_dyeCyan, new Color32(75, 246, 244, 255));
            BuildArcMesh();
        }

        // 与落地染料同向、同一地表截断；两色短划标出占地，不能把污迹画成普通爆圈。
        void DrawDyeRoute(List<Vector3> samples, Color32 ink)
        {
            for (int i = 0; i < samples.Count; i++)
            {
                var point = ToPixel(samples[i] + Vector3.up * .09f);
                int x = Mathf.RoundToInt(point.X), y = Mathf.RoundToInt(point.Y);
                int span = i == samples.Count - 1 ? 1 : 0;
                for (int d = -span; d <= span; d++)
                {
                    AddCell(x + d, y, point.Z, ink, PriorityTick);
                    AddCell(x, y + d, point.Z, ink, PriorityTick);
                }
                AddCell(x - span - 1, y, point.Z, kHalo, PriorityHalo);
                AddCell(x + span + 1, y, point.Z, kHalo, PriorityHalo);
                AddCell(x, y - span - 1, point.Z, kHalo, PriorityHalo);
                AddCell(x, y + span + 1, point.Z, kHalo, PriorityHalo);
            }
        }

        // 白色箭羽与飞行珠串共用像素格和深度。棋子受推后局面会变，预告收在接触前。
        void RasterizeRoll()
        {
            Vector3 down = Vector3.up * (ProjectileProfile.BoulderHalfSize - .12f);
            PixelPoint prev = ToPixel(_lastImpact + Vector3.up * .12f);
            float next = 7f;
            for (int i = 0; i < _roll.Count; i++)
            {
                PixelPoint p = ToPixel(_roll[i] - down);
                Vector2 delta = new Vector2(p.X - prev.X, p.Y - prev.Y);
                float length = delta.magnitude;
                if (length <= .01f) continue;
                Vector2 dir = delta / length;
                Vector2 normal = new Vector2(-dir.y, dir.x);
                for (; next <= length; next += 9f)
                {
                    Vector2 tip = new Vector2(prev.X, prev.Y) + dir * next;
                    float z = Mathf.Lerp(prev.Z, p.Z, next / length);
                    for (int d = -2; d <= 2; d++)
                    {
                        Vector2 point = tip - dir * Mathf.Abs(d) + normal * d;
                        int x = Mathf.RoundToInt(point.x), y = Mathf.RoundToInt(point.y);
                        AddCell(x, y, z, kPulse, PriorityTick);
                        AddCell(x - 1, y, z, kHalo, PriorityHalo);
                        AddCell(x + 1, y, z, kHalo, PriorityHalo);
                        AddCell(x, y - 1, z, kHalo, PriorityHalo);
                        AddCell(x, y + 1, z, kHalo, PriorityHalo);
                    }
                }
                next -= length;
                prev = p;
            }
        }

        void RasterizeBeadSegment(Vector3 a, Vector3 b, float ta, float tb, ref float arcAccum, ref float nextBeadAt)
        {
            PixelPoint p0 = ToPixel(a);
            PixelPoint p1 = ToPixel(b);

            float dx = p1.X - p0.X;
            float dy = p1.Y - p0.Y;
            float segLen = Mathf.Sqrt(dx * dx + dy * dy);
            const float BeadIntervalPx = 4.5f;

            if (segLen < 0.5f)
                return;

            int steps = Mathf.Max(1, Mathf.CeilToInt(segLen));
            float stepLen = segLen / steps;
            for (int s = 0; s <= steps; s++)
            {
                float dist = arcAccum + s * stepLen;
                if (dist + 0.01f >= nextBeadAt)
                {
                    float k = (float)s / steps;
                    int x = Mathf.RoundToInt(Mathf.Lerp(p0.X, p1.X, k));
                    int y = Mathf.RoundToInt(Mathf.Lerp(p0.Y, p1.Y, k));
                    float z = Mathf.Lerp(p0.Z, p1.Z, k);
                    float t = Mathf.Lerp(ta, tb, k);
                    AddArcBead(x, y, z, t);
                    nextBeadAt = dist + BeadIntervalPx;
                }
            }
            arcAccum += segLen;
        }

        void AddArcBead(int x, int y, float z, float t)
        {
            Color32 core = ArcColor(t);
            for (int ox = 0; ox <= 1; ox++)
            {
                for (int oy = 0; oy <= 1; oy++)
                    AddCell(x + ox, y + oy, z, core, PriorityCore);
            }

            for (int ox = -1; ox <= 2; ox++)
            {
                for (int oy = -1; oy <= 2; oy++)
                {
                    bool corner = (ox == -1 || ox == 2) && (oy == -1 || oy == 2);
                    if (corner)
                        continue;
                    AddCell(x + ox, y + oy, z, kHalo, PriorityHalo);
                }
            }
        }

        void AddCell(int x, int y, float z, Color32 color, int priority)
        {
            long key = ((long)x << 32) | (uint)y;
            if (_cells.TryGetValue(key, out PixelCell cell))
            {
                if (cell.Priority >= priority)
                    return;
                cell.Priority = priority;
                cell.Color = color;
                cell.Center = CellCenter(x, y, z);
                _cells[key] = cell;
                return;
            }

            _cells[key] = new PixelCell
            {
                Priority = priority,
                Color = color,
                Center = CellCenter(x, y, z),
            };
        }

        Color32 ArcColor(float t)
        {
            if (_lastClamped)
                return kCoreClampedRed;
            if (_lastBlocked)
                return kCoreBlockedOrange;
            if (_lastHit.Kind == BallisticHitKind.Water)
                return _exitWater ? kCoreWaterCyan : kCoreClampedRed;
            if (_lastRingColorOverride.HasValue)
                return _lastRingColorOverride.Value;
            return t < 0.65f ? kCoreGold : kCoreGoldTip;
        }

        void BuildArcMesh()
        {
            _cellList.Clear();
            foreach (KeyValuePair<long, PixelCell> pair in _cells)
                _cellList.Add(pair.Value);

            int count = _cellList.Count;
            if (count == 0)
            {
                _arcFilter.gameObject.SetActive(false);
                return;
            }

            EnsureCapacity(count);
            float half = _unit * 0.5f;
            Vector3 rx = _camRight * half;
            Vector3 uy = _camUp * half;
            Matrix4x4 toLocal = transform.worldToLocalMatrix;

            int v = 0;
            int t = 0;
            for (int i = 0; i < count; i++)
            {
                PixelCell cell = _cellList[i];
                Vector3 c = cell.Center;

                _vertices[v] = toLocal.MultiplyPoint3x4(c - rx - uy);
                _vertices[v + 1] = toLocal.MultiplyPoint3x4(c + rx - uy);
                _vertices[v + 2] = toLocal.MultiplyPoint3x4(c + rx + uy);
                _vertices[v + 3] = toLocal.MultiplyPoint3x4(c - rx + uy);
                _colors[v] = cell.Color;
                _colors[v + 1] = cell.Color;
                _colors[v + 2] = cell.Color;
                _colors[v + 3] = cell.Color;

                _triangles[t] = v;
                _triangles[t + 1] = v + 1;
                _triangles[t + 2] = v + 2;
                _triangles[t + 3] = v;
                _triangles[t + 4] = v + 2;
                _triangles[t + 5] = v + 3;

                v += 4;
                t += 6;
            }

            _arcMesh.Clear();
            _arcMesh.SetVertices(_vertices, 0, v);
            _arcMesh.SetColors(_colors, 0, v);
            _arcMesh.SetTriangles(_triangles, 0, t, 0, true);
        }

        void EnsureCapacity(int cells)
        {
            int need = cells * 4;
            if (_vertices != null && _vertices.Length >= need)
                return;

            int capacity = Mathf.NextPowerOfTwo(Mathf.Max(4, need));
            _vertices = new Vector3[capacity];
            _colors = new Color32[capacity];
            _triangles = new int[capacity / 4 * 6];
        }

        // ------------------------------------------------------------------
        // 起手垂线（角色枢轴 5×5 空心圆环 + 枢轴→出手点虚线引线，覆盖层，不画菱形）
        // ------------------------------------------------------------------

        void RebuildOrigin(Vector3 handWorld)
        {
            if (_originMesh == null)
                return;

            if (!_lastDrawLeadIn)
            {
                _originMesh.Clear();
                return;
            }

            Vector3 root = handWorld - Vector3.up * StandardThrowRules.ThrowOriginHeight;
            PixelPoint rootPx = ToPixel(root);
            PixelPoint handPx = ToPixel(handWorld);

            _originVerts.Clear();
            _originColors.Clear();
            _originTris.Clear();

            Color32 core = ArcColor(0f);

            // 垂线底端 5×5 圆角空心圆点（非菱形：切掉四角，中空 3×3 透出角色底色）。
            for (int dx = -3; dx <= 3; dx++)
            {
                for (int dy = -3; dy <= 3; dy++)
                {
                    int ax = Mathf.Abs(dx);
                    int ay = Mathf.Abs(dy);
                    bool isRing = (ax == 2 && ay <= 1) || (ay == 2 && ax <= 1);
                    if (isRing)
                    {
                        AddPixelCellQuad(_originVerts, _originColors, _originTris,
                            rootPx.X + dx, rootPx.Y + dy, rootPx.Z, core);
                    }
                    else
                    {
                        bool isOuterHalo = (ax == 3 && ay <= 1) || (ay == 3 && ax <= 1) || (ax == 2 && ay == 2);
                        if (isOuterHalo)
                            AddPixelCellQuad(_originVerts, _originColors, _originTris,
                                rootPx.X + dx, rootPx.Y + dy, rootPx.Z, kHalo);
                    }
                }
            }

            int steps = Mathf.Max(
                Mathf.Abs(handPx.X - rootPx.X),
                Mathf.Abs(handPx.Y - rootPx.Y));
            if (steps > 0)
            {
                for (int s = 3; s < steps; s += 3)
                {
                    float k = (float)s / steps;
                    int x = Mathf.RoundToInt(Mathf.Lerp(rootPx.X, handPx.X, k));
                    int y = Mathf.RoundToInt(Mathf.Lerp(rootPx.Y, handPx.Y, k));
                    float z = Mathf.Lerp(rootPx.Z, handPx.Z, k);
                    AddPixelCellQuad(_originVerts, _originColors, _originTris, x - 1, y, z, kHalo);
                    AddPixelCellQuad(_originVerts, _originColors, _originTris, x + 1, y, z, kHalo);
                    AddPixelCellQuad(_originVerts, _originColors, _originTris, x, y, z, core);
                }
            }

            Matrix4x4 toLocal = transform.worldToLocalMatrix;
            for (int i = 0; i < _originVerts.Count; i++)
                _originVerts[i] = toLocal.MultiplyPoint3x4(_originVerts[i]);

            _originMesh.Clear();
            _originMesh.SetVertices(_originVerts);
            _originMesh.SetColors(_originColors);
            _originMesh.SetTriangles(_originTris, 0);
            _originMesh.RecalculateBounds();
        }

        // ------------------------------------------------------------------
        // 落点贴地像素范围环（爆炸杀伤圈 / 跳跃着陆脚圈）
        // ------------------------------------------------------------------

        void RebuildBlastRing(Vector3 impact, float radiusMeters, ITerrainCollision terrain)
        {
            if (_blastRingMesh == null)
                return;

            _blastRingMesh.Clear();
            if (radiusMeters <= 0.05f)
                return;

            _cells.Clear();
            const int Segments = 64;
            Vector3 prev = SampleRingPoint(impact, radiusMeters, 0f, terrain);

            for (int i = 1; i <= Segments; i++)
            {
                float angle = (float)i / Segments * (Mathf.PI * 2f);
                Vector3 next = SampleRingPoint(impact, radiusMeters, angle, terrain);
                // 虚实相间（每 2 段画 1 段，避免太厚挡住地形细节）
                if ((i & 1) == 1)
                    RasterizeBlastRingSegment(prev, next);
                prev = next;
            }

            _cellList.Clear();
            foreach (KeyValuePair<long, PixelCell> pair in _cells)
                _cellList.Add(pair.Value);

            int count = _cellList.Count;
            if (count == 0)
                return;

            EnsureCapacity(count);
            float half = _unit * 0.5f;
            Vector3 rx = _camRight * half;
            Vector3 uy = _camUp * half;
            Matrix4x4 toLocal = transform.worldToLocalMatrix;

            int v = 0;
            int t = 0;
            for (int i = 0; i < count; i++)
            {
                PixelCell cell = _cellList[i];
                Vector3 c = cell.Center;
                _vertices[v] = toLocal.MultiplyPoint3x4(c - rx - uy);
                _vertices[v + 1] = toLocal.MultiplyPoint3x4(c + rx - uy);
                _vertices[v + 2] = toLocal.MultiplyPoint3x4(c + rx + uy);
                _vertices[v + 3] = toLocal.MultiplyPoint3x4(c - rx + uy);
                _colors[v] = cell.Color;
                _colors[v + 1] = cell.Color;
                _colors[v + 2] = cell.Color;
                _colors[v + 3] = cell.Color;

                _triangles[t] = v;
                _triangles[t + 1] = v + 1;
                _triangles[t + 2] = v + 2;
                _triangles[t + 3] = v;
                _triangles[t + 4] = v + 2;
                _triangles[t + 5] = v + 3;
                v += 4;
                t += 6;
            }

            _blastRingMesh.SetVertices(_vertices, 0, v);
            _blastRingMesh.SetColors(_colors, 0, v);
            _blastRingMesh.SetTriangles(_triangles, 0, t, 0, true);
        }

        static Vector3 SampleRingPoint(Vector3 impact, float radius, float angleRad, ITerrainCollision terrain)
        {
            float wx = impact.x + Mathf.Cos(angleRad) * radius;
            float wz = impact.z + Mathf.Sin(angleRad) * radius;
            float wy = impact.y;
            if (terrain != null)
            {
                float fromY = Mathf.Max(terrain.MaxHeight, impact.y) + 5f;
                if (terrain.SampleTopY(wx, wz, fromY, out float surf)
                    && surf > LevelGeometry.WaterSurfaceY && Mathf.Abs(surf - impact.y) <= 1.6f)
                    wy = surf;
            }
            return new Vector3(wx, wy + ImpactMarkerLift, wz);
        }

        void RasterizeBlastRingSegment(Vector3 a, Vector3 b)
        {
            PixelPoint p0 = ToPixel(a);
            PixelPoint p1 = ToPixel(b);
            int dx = p1.X - p0.X;
            int dy = p1.Y - p0.Y;
            int steps = Mathf.Max(1, Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy)));
            Color32 core = ArcColor(0.5f);

            for (int s = 0; s <= steps; s++)
            {
                float k = (float)s / steps;
                int x = Mathf.RoundToInt(Mathf.Lerp(p0.X, p1.X, k));
                int y = Mathf.RoundToInt(Mathf.Lerp(p0.Y, p1.Y, k));
                float z = Mathf.Lerp(p0.Z, p1.Z, k);
                AddCell(x, y, z, core, PriorityCore);
                AddCell(x + 1, y, z, kHalo, PriorityHalo);
                AddCell(x - 1, y, z, kHalo, PriorityHalo);
                AddCell(x, y + 1, z, kHalo, PriorityHalo);
                AddCell(x, y - 1, z, kHalo, PriorityHalo);
            }
        }

        /// <summary>把一格像素（世界空间中心）展开成面向相机的 1×1 方块。</summary>
        void AddPixelCellQuad(List<Vector3> vertices, List<Color32> colors, List<int> triangles,
            int x, int y, float z, Color32 color)
        {
            float half = _unit * 0.5f;
            Vector3 c = CellCenter(x, y, z);
            AddQuad(vertices, colors, triangles,
                c - _camRight * half - _camUp * half,
                c + _camRight * half - _camUp * half,
                c + _camRight * half + _camUp * half,
                c - _camRight * half + _camUp * half,
                color);
        }

        // ------------------------------------------------------------------
        // 装配（懒建一次）
        // ------------------------------------------------------------------

        void EnsureVisuals()
        {
            if (_arcFilter != null)
                return;

            // 源材质：优先预制 LineRenderer 上的资产材质（只当配方源，不登记不销毁）；
            // 没有时兜底新建，新建件登记进 _fallbackBaseMaterial 随本物体释放。
            Material baseMaterial;
            if (legacyLine != null && legacyLine.sharedMaterial != null)
            {
                baseMaterial = legacyLine.sharedMaterial;
                _fallbackBaseMaterial = null;
            }
            else
            {
                baseMaterial = FallbackPreviewMaterial();
                _fallbackBaseMaterial = baseMaterial;
            }

            if (baseMaterial == null)
            {
                // 兜底 shader 取不到（构建包丢资源）：不再往下走——new Material(null) 会抛异常，
                // 而工厂已经响亮报过错，这里只补一句"预览不显示"。
                global::CheckersBrawl.Core.Log.Error(
                    "[TrajectoryPreview] 源材质为空（PostLineTransparent 不可用？），弹道预览不显示。");
                return;
            }

            _arcMesh = new Mesh { name = "TrajectoryArc" };
            _arcMesh.MarkDynamic();
            var arcGo = new GameObject("TrajectoryArc");
            arcGo.transform.SetParent(transform, false);
            _arcFilter = arcGo.AddComponent<MeshFilter>();
            _arcFilter.sharedMesh = _arcMesh;
            var arcRenderer = arcGo.AddComponent<MeshRenderer>();
            _arcMaterial = EffectMaterial(baseMaterial, "TrajectoryArc", depthTest: true);
            arcRenderer.sharedMaterial = _arcMaterial;
            arcRenderer.shadowCastingMode = ShadowCastingMode.Off;
            arcRenderer.receiveShadows = false;
            arcGo.SetActive(false);

            _originMesh = new Mesh { name = "TrajectoryOrigin" };
            _originMesh.MarkDynamic();
            var originGo = new GameObject("TrajectoryOrigin");
            originGo.transform.SetParent(transform, false);
            _originFilter = originGo.AddComponent<MeshFilter>();
            _originFilter.sharedMesh = _originMesh;
            var originRenderer = originGo.AddComponent<MeshRenderer>();
            _originMaterial = EffectMaterial(baseMaterial, "TrajectoryOrigin", depthTest: false);
            originRenderer.sharedMaterial = _originMaterial;
            originRenderer.shadowCastingMode = ShadowCastingMode.Off;
            originRenderer.receiveShadows = false;
            originGo.SetActive(false);

            _blastRingMesh = new Mesh { name = "TrajectoryBlastRing" };
            _blastRingMesh.MarkDynamic();
            var blastGo = new GameObject("TrajectoryBlastRing");
            blastGo.transform.SetParent(transform, false);
            _blastRingFilter = blastGo.AddComponent<MeshFilter>();
            _blastRingFilter.sharedMesh = _blastRingMesh;
            var blastRenderer = blastGo.AddComponent<MeshRenderer>();
            // 范围圈是与准星配套的操作提示。台面上凸的装饰不能抹掉它；飞行弧本身仍吃深度。
            _blastRingMaterial = EffectMaterial(baseMaterial, "TrajectoryBlastRing", depthTest: false);
            _blastRingMaterial.renderQueue = (int)RenderQueue.Overlay - 2;
            blastRenderer.sharedMaterial = _blastRingMaterial;
            blastRenderer.shadowCastingMode = ShadowCastingMode.Off;
            blastRenderer.receiveShadows = false;
            blastGo.SetActive(false);

            EnsurePulses(baseMaterial);
            EnsureReticle(baseMaterial);
        }

        void ApplyIndicatorTint()
        {
            Color reticleTint = TintGold;

            if (_lastClamped)
                reticleTint = TintClampedRed;
            else if (_lastBlocked)
                reticleTint = TintBlockedOrange;
            else if (_lastHit.Kind == BallisticHitKind.Water)
                reticleTint = _exitWater ? TintWaterCyan : TintClampedRed;

            if (_bracketMaterial != null && _bracketMaterial.HasProperty(MaterialProps.BaseColor))
                _bracketMaterial.SetColor(MaterialProps.BaseColor, reticleTint);
            if (_ringMaterial != null && _ringMaterial.HasProperty(MaterialProps.BaseColor))
                _ringMaterial.SetColor(MaterialProps.BaseColor, Color.white);
            if (_blastRingMaterial != null && _blastRingMaterial.HasProperty(MaterialProps.BaseColor))
                _blastRingMaterial.SetColor(MaterialProps.BaseColor, Color.white);
        }

        void EnsurePulses(Material baseMaterial)
        {
            int n = Mathf.Max(1, pulseCount);
            _pulses = new Transform[n];
            _pulseMaterial = EffectMaterial(baseMaterial, "TrajectoryPulse", depthTest: true);
            _pulseMesh = CreatePixelDiamondMesh(pulseSizePixels);

            for (int i = 0; i < n; i++)
            {
                var go = new GameObject("TrajectoryPulse" + i);
                go.transform.SetParent(transform, false);
                var filter = go.AddComponent<MeshFilter>();
                filter.sharedMesh = _pulseMesh;
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = _pulseMaterial;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                go.SetActive(false);
                _pulses[i] = go.transform;
            }
        }

        void EnsureReticle(Material baseMaterial)
        {
            var root = new GameObject("TrajectoryReticle");
            root.transform.SetParent(transform, false);

            _ringMaterial = EffectMaterial(baseMaterial, "TrajectoryReticleRing", depthTest: false);
            _bracketMaterial = EffectMaterial(baseMaterial, "TrajectoryReticleBrackets", depthTest: false);
            _ringMaterial.renderQueue = (int)RenderQueue.Overlay - 1;
            _bracketMaterial.renderQueue = (int)RenderQueue.Overlay;
            int radius = Mathf.Max(4, reticleRadiusPixels);

            _ringMeshA = CreateReticleHaloMesh(radius);
            _ringMeshB = CreateReticleRingMesh(radius, 1);
            _bracketMesh = CreateReticleCrosshairMesh(radius);
            _ringA = MakeReticleChild(root.transform, "RingHalo", _ringMeshA, _ringMaterial);
            _ringB = MakeReticleChild(root.transform, "RingB", _ringMeshB, _ringMaterial);
            _brackets = MakeReticleChild(root.transform, "Crosshair", _bracketMesh, _bracketMaterial);

            _ringB.gameObject.SetActive(false);
            root.SetActive(false);
            _reticle = root.transform;
        }

        static Transform MakeReticleChild(Transform parent, string name, Mesh mesh, Material material)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var filter = go.AddComponent<MeshFilter>();
            filter.sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return go.transform;
        }

        void PlaceReticle(Vector3 impact, Camera cam)
        {
            if (_reticle == null)
                return;
            Vector3 position = impact + Vector3.up * ImpactMarkerLift;
            _reticle.position = SnapToPixelGrid(position);
            _reticle.rotation = cam.transform.rotation;
            float scale = _unit / PixelScaleContract.ArtPixelMeters;
            _reticle.localScale = new Vector3(scale, scale, 1f);
            _reticle.gameObject.SetActive(true);
        }

        Material EffectMaterial(Material source, string name, bool depthTest)
        {
            var material = new Material(source) { name = name };
            if (material.HasProperty(MaterialProps.BaseColor))
                material.SetColor(MaterialProps.BaseColor, Color.white);
            if (material.HasProperty("_ZTest"))
                material.SetFloat("_ZTest", depthTest ? 4f : 8f);
            return material;
        }

        Material FallbackPreviewMaterial()
        {
            // 无序列化材质时的兜底（正常装配链都带 Trajectory.mat）；着色全靠顶点色，材质保白。
            // 本件新建材质的所有权由调用方（EnsureVisuals）登记进 _fallbackBaseMaterial 随本物体释放。
            return BuildFallbackMaterial(Color.white);
        }

        /// <summary>
        /// 弹道预览的独立材质（供本类兜底与编辑器工具复用）：<c>CheckersBrawl/PostLineTransparent</c>，
        /// 基色 <paramref name="baseColor"/>、深度测试开（吃地形遮挡）。颜色主体在网格顶点色里，
        /// 基色只做整体乘色（白色 = 顶点色原样）。
        /// </summary>
        public static Material BuildFallbackMaterial(Color baseColor)
        {
            return global::CheckersBrawl.Rendering.Pixelart.PixelartMaterialFactory.CreateTransparentUnlit(
                "Trajectory", baseColor, depthTest: true);
        }

        // ------------------------------------------------------------------
        // 网格构造（全部以艺术像素为单位）
        // ------------------------------------------------------------------

        /// <summary>菱形像素光点：|dx|+|dy| ≤ r 的格子拼成块状菱形。</summary>
        static Mesh CreatePixelDiamondMesh(int sizePixels)
        {
            int r = Mathf.Max(1, sizePixels / 2);
            var vertices = new List<Vector3>();
            var colors = new List<Color32>();
            var triangles = new List<int>();

            float u = PixelScaleContract.ArtPixelMeters;
            for (int dx = -r; dx <= r; dx++)
            {
                for (int dy = -r; dy <= r; dy++)
                {
                    if (Mathf.Abs(dx) + Mathf.Abs(dy) > r)
                        continue;
                    AddPixelQuad(vertices, colors, triangles, dx * u, dy * u, u * 0.5f, kPulse);
                }
            }
            return Finish(vertices, colors, triangles, "TrajectoryPulse");
        }

        /// <summary>紧凑落点十字准星（7×7 像素十字，中心留空读地面）。</summary>
        static Mesh CreateReticleCrosshairMesh(int radiusPixels)
        {
            var vertices = new List<Vector3>();
            var colors = new List<Color32>();
            var triangles = new List<int>();
            float u = PixelScaleContract.ArtPixelMeters;
            int r = Mathf.Clamp(radiusPixels, 3, 5);

            AddPixelQuad(vertices, colors, triangles, 0f, 0f, u * 0.5f, kReticleBright);
            for (int d = 2; d <= r; d++)
            {
                AddPixelQuad(vertices, colors, triangles, d * u, 0f, u * 0.5f, kReticle);
                AddPixelQuad(vertices, colors, triangles, -d * u, 0f, u * 0.5f, kReticle);
                AddPixelQuad(vertices, colors, triangles, 0f, d * u, u * 0.5f, kReticle);
                AddPixelQuad(vertices, colors, triangles, 0f, -d * u, u * 0.5f, kReticle);
            }

            return Finish(vertices, colors, triangles, "TrajectoryReticleCrosshair");
        }

        /// <summary>准星深墨 1 px 外廓（保证任意浅白背景上准星锐利可读）。</summary>
        static Mesh CreateReticleHaloMesh(int radiusPixels)
        {
            var vertices = new List<Vector3>();
            var colors = new List<Color32>();
            var triangles = new List<int>();
            float u = PixelScaleContract.ArtPixelMeters;
            int r = Mathf.Clamp(radiusPixels, 3, 5);

            for (int d = 2; d <= r; d++)
            {
                AddPixelQuad(vertices, colors, triangles, d * u, u, u * 0.5f, kHalo);
                AddPixelQuad(vertices, colors, triangles, d * u, -u, u * 0.5f, kHalo);
                AddPixelQuad(vertices, colors, triangles, -d * u, u, u * 0.5f, kHalo);
                AddPixelQuad(vertices, colors, triangles, -d * u, -u, u * 0.5f, kHalo);

                AddPixelQuad(vertices, colors, triangles, u, d * u, u * 0.5f, kHalo);
                AddPixelQuad(vertices, colors, triangles, -u, d * u, u * 0.5f, kHalo);
                AddPixelQuad(vertices, colors, triangles, u, -d * u, u * 0.5f, kHalo);
                AddPixelQuad(vertices, colors, triangles, -u, -d * u, u * 0.5f, kHalo);
            }
            AddPixelQuad(vertices, colors, triangles, (r + 1) * u, 0f, u * 0.5f, kHalo);
            AddPixelQuad(vertices, colors, triangles, -(r + 1) * u, 0f, u * 0.5f, kHalo);
            AddPixelQuad(vertices, colors, triangles, 0f, (r + 1) * u, u * 0.5f, kHalo);
            AddPixelQuad(vertices, colors, triangles, 0f, -(r + 1) * u, u * 0.5f, kHalo);

            return Finish(vertices, colors, triangles, "TrajectoryReticleHalo");
        }

        /// <summary>虚线菱形环：|x|+|y| = r-3，按 x 奇偶拆成两帧交替。</summary>
        static Mesh CreateReticleRingMesh(int radiusPixels, int parity)
        {
            var vertices = new List<Vector3>();
            var colors = new List<Color32>();
            var triangles = new List<int>();
            float u = PixelScaleContract.ArtPixelMeters;
            int r = Mathf.Max(3, radiusPixels - 3);

            for (int x = -r; x <= r; x++)
            {
                for (int y = -r; y <= r; y++)
                {
                    if (Mathf.Abs(x) + Mathf.Abs(y) != r)
                        continue;
                    if ((x & 1) != parity)
                        continue;
                    AddPixelQuad(vertices, colors, triangles, x * u, y * u, u * 0.5f, kReticle);
                }
            }

            return Finish(vertices, colors, triangles, "TrajectoryReticleRing");
        }

        /// <summary>世界空间（相机平面）的 1×1 方块。</summary>
        static void AddPixelQuad(List<Vector3> vertices, List<Color32> colors, List<int> triangles,
            float x, float y, float half, Color32 color)
        {
            vertices.Add(new Vector3(x - half, y - half, 0f));
            vertices.Add(new Vector3(x + half, y - half, 0f));
            vertices.Add(new Vector3(x + half, y + half, 0f));
            vertices.Add(new Vector3(x - half, y + half, 0f));
            for (int i = 0; i < 4; i++)
                colors.Add(color);
            int v = vertices.Count - 4;
            AddTriangles(triangles, v);
        }

        static void AddQuad(List<Vector3> vertices, List<Color32> colors, List<int> triangles,
            Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color32 color)
        {
            int v = vertices.Count;
            vertices.Add(a);
            vertices.Add(b);
            vertices.Add(c);
            vertices.Add(d);
            colors.Add(color);
            colors.Add(color);
            colors.Add(color);
            colors.Add(color);
            AddTriangles(triangles, v);
        }

        static void AddTriangles(List<int> triangles, int v)
        {
            triangles.Add(v);
            triangles.Add(v + 1);
            triangles.Add(v + 2);
            triangles.Add(v);
            triangles.Add(v + 2);
            triangles.Add(v + 3);
        }

        static Mesh Finish(List<Vector3> vertices, List<Color32> colors, List<int> triangles, string name)
        {
            var mesh = new Mesh { name = name };
            mesh.vertices = vertices.ToArray();
            mesh.colors32 = colors.ToArray();
            mesh.triangles = triangles.ToArray();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
