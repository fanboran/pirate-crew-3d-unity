using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace PirateCrew.Rendering.Pixelart
{
    /// <summary>
    /// **像素化路径**的相机装配（挂在本场景的相机上，一场景一个）。本仓只有一条渲染路径
    /// （PostLine，屏后描边线），本组件只负责这条路需要的相机侧职责：
    /// <list type="bullet">
    ///   <item><b>画布尺寸</b>：按「锁 pixelScale 整数倍」从实际屏幕反推艺术画布
    ///         （<see cref="ComputeTargetSize"/>），并把尺寸/单元尺寸全局下发给 shader；</item>
    ///   <item><b>取景</b>：由「一个艺术像素的世界尺寸」（<see cref="worldPerPixel"/>）反推
    ///         正交 size（<see cref="deriveOrthographicSize"/>）；</item>
    ///   <item><b>主光</b>：把主光方向/颜色/环境色下发成全局（<see cref="PushLightGlobals"/>）；</item>
    ///   <item><b>渲染器</b>：运行时按名在当前 URP 资产的渲染器列表里找 PostLine 渲染器并设给相机
    ///         （不再依赖场景里序列化的下标数字）。</item>
    /// </list>
    ///
    /// 【像素密度口径】`worldPerPixel = 可见米数 × pixelScale ÷ 1080`（<see cref="WorldPerPixelFor"/>，
    /// 唯一换算式）：可见米数是**美术锚**、不随 pixelScale 变；wpp 内嵌档数后，
    /// 取景推导「可见高度 = (屏幕高 ÷ k) × wpp」在屏高恒定时与 k 无关——
    /// 换档取景不动、只是颗粒变细（渲染管线.md §3.1）；而**屏幕分辨率越高、可见范围越大**
    /// （1080p 28m → 1440p 37m），因为艺术画布随屏幕变大。
    ///
    /// 【为什么不在这里建缓冲/子相机】PostLine 是单相机全分辨率前向 + 后处理链：
    /// 场景由主相机直接画，像素化与描边全部发生在后处理（<see cref="PostLine.PostLineRendererFeature"/>），
    /// 不需要第二台相机，也不需要任何中间 G-buffer。本组件只提供尺寸与光照真值。
    /// </summary>
    [ExecuteAlways]
    [RequireComponent(typeof(Camera))]
    [DisallowMultipleComponent]
    public sealed class PixelartCameraRig : MonoBehaviour
    {
        [Header("低分辨率域")]
        [Tooltip("像素化档位 = 一个艺术像素占几个**屏幕**像素（整数放大倍数，锁死）。2 = 1920×1080 下 960×540。")]
        [Min(1)] public int pixelScale = PixelScaleDefault;

        [Tooltip("编辑态也初始化并下发全局（默认关）。只给专用观察场用："
            + "打开后 Game 视图不按 Play 也是实机取景；正式场景保持关闭，播放时照常运行。")]
        public bool runInEditMode;

        // 档位域与换算的**唯一实现**在 PixelScaleContract（纯 C#，无头可测）；
        // 这里的同名常量/方法保留为对外入口，外部调用方与既有测试不用改签名。

        /// <summary>像素比例档下限（1:2）——创始人 2026-09-24 裁决：滚轮只在 1:2–1:5 间步进。</summary>
        public const int PixelScaleMin = PixelScaleContract.PixelScaleMin;
        /// <summary>像素比例档上限（1:5）。</summary>
        public const int PixelScaleMax = PixelScaleContract.PixelScaleMax;
        /// <summary>默认档（1:2）。</summary>
        public const int PixelScaleDefault = PixelScaleContract.PixelScaleDefault;   // 2×+拉远超采样口径(见 PixelScaleStore.ScaleDefault 同源注释);CharCamDebugController 的调试档独立于本默认

        /// <summary>
        /// 像素比例档步进（委托 <see cref="PixelScaleContract.StepPixelScale"/>）：当前档 ±1 步，钳在
        /// [<see cref="PixelScaleMin"/>, <see cref="PixelScaleMax"/>]；已在端点再同向步进返回原值。
        /// </summary>
        public static int SteppedPixelScale(int current, int direction)
        {
            return PixelScaleContract.StepPixelScale(current, direction);
        }

        /// <summary>
        /// 运行时换档入口（滚轮输入，创始人 2026-09-24 裁决）：档位变化返回 true。
        /// 派生尺寸由 <see cref="ComputeTargetSize"/> 在下一帧 Update 自动重算——
        /// worldPerPixel 的**口径**不随档位变（仍是「可见米数 × 档数 ÷ 1080」，见
        /// <see cref="WorldPerPixelFor"/>），值由下方按 k新/k旧 就地重写补齐，
        /// **取景不动、只变颗粒粗细**（渲染域开关，不是相机缩放）。
        /// </summary>
        public bool TryStepPixelScale(int direction)
        {
            int next = SteppedPixelScale(pixelScale, direction);
            if (next == pixelScale)
                return false;
            RescaleWorldPerPixelForScaleChange(pixelScale, next);
            pixelScale = next;
            Core.PixelScaleState.Unit = next;   // 滚轮与设置页写同一运行期真值（两入口同源）
            return true;
        }

        /// <summary>worldPerPixel 换算的参考屏幕高（1080p 口径；<see cref="PixelScaleContract.ReferenceScreenHeight"/> 的别名）。</summary>
        public const int ReferenceScreenHeight = PixelScaleContract.ReferenceScreenHeight;

        /// <summary>
        /// 「可见多少米 → 一个艺术像素多少米」的换算（委托 <see cref="PixelScaleContract.WorldPerPixelFor"/>，
        /// 全仓唯一换算式）：<c>wpp = 可见米数 × pixelScale ÷ 1080</c>。
        ///
        /// 【为什么 wpp 要内嵌档数】本 rig 的取景推导是「可见世界高度 = (屏幕高 ÷ k) × wpp」。
        /// wpp 按上式带上 k 之后，屏高恒定时可见高度 = 可见米数 × 屏幕高 ÷ 1080——
        /// **与 k 无关**：换档（滚轮/设置页）取景不动、只变颗粒粗细（渲染管线.md §3.1，审计 R2）。
        /// 反过来若 wpp 是「÷(1080÷k) 的死值」，k 2→3 时可见高度 32m→21.3m，镜头被凭空拉近。
        /// 档位变化处的 worldPerPixel 重写见 <see cref="RescaleWorldPerPixelForScaleChange"/>。
        /// </summary>
        public static float WorldPerPixelFor(float visibleMeters, int pixelScale)
        {
            return PixelScaleContract.WorldPerPixelFor(visibleMeters, pixelScale);
        }

        /// <summary>
        /// 换档时把已序列化的 <see cref="worldPerPixel"/> 从旧档形状重写到新档形状（乘 k新/k旧），
        /// 保证推导出的可见世界高度不变。**只在 derive 模式下做**：取景归外部（如 battle 的
        /// BattleCameraDriver）时 wpp 是外部视角的镜像值，这里动它会跟外部打架。
        /// </summary>
        void RescaleWorldPerPixelForScaleChange(int oldScale, int newScale)
        {
            if (!deriveOrthographicSize || worldPerPixel <= 0f)
                return;
            worldPerPixel = worldPerPixel * Mathf.Max(1, newScale) / Mathf.Max(1, oldScale);
        }

        [Tooltip("一个艺术像素的世界尺寸（米），口径 = 可见米数 × pixelScale ÷ 1080（见 WorldPerPixelFor）。"
            + "它与艺术画布高一起决定可见世界范围 = 艺术像素数 × 本值；换档时由 rig 按 k新/k旧 重写，"
            + "取景不动、只变颗粒粗细。0.07778 = 1080p·3× 下可见 28m 高（= 广角机位）。")]
        [Min(0.0001f)] public float worldPerPixel = 0.07778f;

        [Tooltip("由 pixelScale/worldPerPixel 反推正交 size 并写进相机。"
            + "关掉 = 相机自己管取景（本路径只保证像素网格整数倍，不保证范围随分辨率变大）。")]
        public bool deriveOrthographicSize = true;

        [Header("光")]
        [Tooltip("主光。留空则用 RenderSettings.sun（场景的烘焙主光）。")]
        public Light sun;

        [Tooltip("主光强度乘数（色带亮度整体的美术旋钮）。")]
        [Range(0f, 4f)] public float lightIntensity = 1f;

        Camera _screenCamera;

        /// <summary>
        /// OnEnable 是否真的走完了初始化。`[ExecuteAlways]` 下编辑态也会触发 OnEnable/OnDisable，
        /// 但只有 <see cref="runInEditMode"/> 打开（或正在播放）才初始化；OnDisable 必须据此判断，
        /// 否则会把未初始化的 saved 字段写回相机。
        /// </summary>
        bool _initialized;

        // 屏幕 → 像素网格的映射（日志与整数性判断用）。
        int _chosenScale = PixelScaleDefault;
        int _screenWidth;
        int _screenHeight;
        int _residualX;
        int _residualY;
        bool _exactScale = true;
        string _loggedMappingKey;

        // 主相机被本组件改掉的设置（OnDisable 还原）。
        bool _savedPostProcessing;

        /// <summary>主相机被钉到 PostLine 渲染器**之前**的渲染器索引（-1 = 未读到，OnDisable 不还原）。</summary>
        int _savedRendererIndex = -1;

        /// <summary>运行时按名解析出的 PostLine 渲染器索引（-1 = 未找到）。</summary>
        int _postLineRendererIndex = -1;

        /// <summary>上次解析索引所依据的管线资产（画质档切换会换资产，换了就重解析）。</summary>
        UniversalRenderPipelineAsset _indexedPipelineAsset;

        /// <summary>「PostLine 渲染器找不到」只告警一次。</summary>
        bool _postLineMissingLogged;

        static System.Reflection.FieldInfo s_RendererListField;
        static System.Reflection.FieldInfo s_RendererIndexField;

        /// <summary>上屏相机（主相机；本组件的宿主）。</summary>
        public Camera ScreenCamera { get { return _screenCamera; } }

        /// <summary>艺术画布宽（像素）。</summary>
        public int RenderWidth { get; private set; }
        /// <summary>艺术画布高（像素）。</summary>
        public int RenderHeight { get; private set; }
        /// <summary>本帧采用的像素化档位。</summary>
        public int PixelScale { get { return _chosenScale; } }

        /// <summary>1 艺术像素的世界长度（= 2×正交size ÷ 艺术画布高，算式见
        /// <see cref="PixelScaleContract.WorldPerPixelForCanvas"/>）。物体级吸附也用它。</summary>
        public float UnitSize
        {
            get
            {
                if (_screenCamera == null || RenderHeight <= 0)
                    return 0f;
                return PixelScaleContract.WorldPerPixelForCanvas(RenderHeight, _screenCamera.orthographicSize);
            }
        }

        /// <summary>
        /// 已对齐艺术像素格的**取景原点**（世界坐标）：取景框（屏幕左下角）沿相机 right/up
        /// 反向平移出的世界点，再**逐分量**向 −∞ 取整到 <see cref="UnitSize"/> 的整数倍——
        /// 即「世界坐标 = UnitSize × 整数」这张全局格网里、包住取景左下角的那一格点。
        ///
        /// 【给谁用】世界空间叠加件（弹道预览 / 选择框这类按艺术像素粒度画线画框的）：
        /// 把要画的世界点先按 <c>origin + Round((p − origin) ÷ UnitSize) × UnitSize</c>
        /// （逐分量）snap 到本格网，其屏幕投影才与像素网格**同相位**——不 snap 的话镜头
        /// 一平移，线框相对像素格就会半像素游走。格距用 <see cref="UnitSize"/>
        /// （1 艺术像素的世界长度，随档位/取景走），别拿 worldPerPixel 自己算。
        ///
        /// 【口径】逐世界轴分量取整（不是沿相机轴）：叠加件都活在世界 XZ 平面上，
        /// 只有世界轴格网对它们才可复用；本原点已含当前机位的全部相位信息，
        /// 相机每帧动它就每帧变，使用方当帧读当帧用。
        /// </summary>
        public Vector3 SnappedViewOrigin
        {
            get
            {
                if (_screenCamera == null || RenderHeight <= 0)
                    return Vector3.zero;
                float unit = UnitSize;
                if (unit <= 0f)
                    return Vector3.zero;
                float halfHeight = _screenCamera.orthographicSize;
                float halfWidth = halfHeight * _screenCamera.aspect;
                Transform transform = _screenCamera.transform;
                Vector3 corner = transform.position
                    - transform.right * halfWidth
                    - transform.up * halfHeight;
                return new Vector3(
                    Mathf.Floor(corner.x / unit) * unit,
                    Mathf.Floor(corner.y / unit) * unit,
                    Mathf.Floor(corner.z / unit) * unit);
            }
        }

        /// <summary>
        /// 本装配是否已就绪（屏幕相机在、目标尺寸已算出；未就绪时 PostLine feature 走自推兜底）。
        /// 不再依赖任何缓冲——PostLine 链只有相机与后处理 RT。
        /// </summary>
        public bool IsReady
        {
            get { return _screenCamera != null && RenderWidth > 1 && RenderHeight > 1; }
        }

        void OnEnable()
        {
            // 编辑态只在显式打开 runInEditMode 的观察场里跑；正式场景（含 Battle/试点/调试场）
            // 保持"进 Play 才初始化"的原行为，避免编辑态改相机设置。
            if (!Application.isPlaying && !runInEditMode)
                return;
            if (_initialized)
                return;

            _screenCamera = GetComponent<Camera>();
            if (_screenCamera == null)
            {
                global::PirateCrew.Core.Log.Error("[PixelartCameraRig] 本组件必须挂在相机上。");
                enabled = false;
                return;
            }

            // 关掉主相机的后处理：像素化与描边链自己就是后处理，别人再叠一层会作用在
            // 上采样之后的画面上（"上采样后再做颜色操作"这条红线的现成入口）。
            UniversalAdditionalCameraData screenData = _screenCamera.GetUniversalAdditionalCameraData();
            if (screenData != null)
            {
                _savedPostProcessing = screenData.renderPostProcessing;
                screenData.renderPostProcessing = false;
            }

            // 渲染器按名解析（旧实现靠场景里序列化的下标，删除 CellShade 后索引会移位）。
            _savedRendererIndex = ReadRendererIndex(_screenCamera);
            ApplyPostLineRenderer();

            ComputeTargetSize(out int width, out int height);
            SetCanvasSize(width, height);

            RenderGlobals.ActiveRig = this;
            _initialized = true;
        }

        void OnDisable()
        {
            // `[ExecuteAlways]` 下编辑态禁用/切场景也会进这里；没初始化过就不能回写 saved 字段。
            if (!_initialized)
                return;
            _initialized = false;

            if (RenderGlobals.ActiveRig == this)
                RenderGlobals.ActiveRig = null;

            if (_screenCamera != null)
            {
                if (_savedRendererIndex >= 0)
                    ApplyRendererIndex(_screenCamera, _savedRendererIndex);

                UniversalAdditionalCameraData screenData = _screenCamera.GetUniversalAdditionalCameraData();
                if (screenData != null)
                    screenData.renderPostProcessing = _savedPostProcessing;
            }

            RenderWidth = 0;
            RenderHeight = 0;
        }

        void Update()
        {
            if (!Application.isPlaying && !runInEditMode)
                return;
            if (_screenCamera == null)
                return;

            // 设置页改档 → 运行期真值（PixelScaleState）→ 本 rig 自适应对齐
            // （真值被钳在本 rig 契约域内；滚轮步进也会回写真值，两个入口不打架）。
            // 【换档保取景（审计 R2）】wpp 内嵌档数（口径 = 可见米数 × 档数 ÷ 1080，见
            // WorldPerPixelFor），档位一变旧值就带着旧档的形状，直接推导会拉近/拉远
            // （k 2→3 时可见 32m→21.3m）——按 k新/k旧 就地重写补齐。只在 derive 模式下做
            // （见 RescaleWorldPerPixelForScaleChange）；域外写点（调试场/出图脚本）改档时
            // 本来就按新档重写 wpp，不走这条分支，不会二次补偿。
            int contractScale = PixelScaleContract.ClampPixelScale(Core.PixelScaleState.Unit);
            if (pixelScale != contractScale)
            {
                RescaleWorldPerPixelForScaleChange(pixelScale, contractScale);
                pixelScale = contractScale;
            }

            // 画质档切换会换掉管线资产，渲染器下标按名重解析（资产没换就是一次引用比较）。
            UniversalRenderPipelineAsset pipeline = CurrentPipelineAsset();
            if (pipeline != _indexedPipelineAsset)
                ApplyPostLineRenderer();

            // 屏幕尺寸变化（窗口拉伸/分辨率切换）→ 画布尺寸重算并重新下发。
            ComputeTargetSize(out int wantWidth, out int wantHeight);
            if (wantWidth != RenderWidth || wantHeight != RenderHeight)
                SetCanvasSize(wantWidth, wantHeight);

            // 由"一个艺术像素的世界尺寸"反推正交 size：可见世界 = 艺术像素数 × worldPerPixel。
            // 【不变量】wpp 内嵌档数（WorldPerPixelFor）⇒ 可见高度 = 可见米数 × 屏幕高 ÷ 1080，
            // 与 k 无关（换档取景不动，见 RescaleWorldPerPixelForScaleChange）。
            // 【RenderHeight>0 守卫】尺寸算不出来时推导会得出 0 正交、视锥退化，
            // 引擎鼠标探测逐帧报 "Screen position out of view frustum"。
            if (deriveOrthographicSize && RenderHeight > 0)
                _screenCamera.orthographicSize =
                    PixelScaleContract.OrthographicSizeForCanvas(RenderHeight, worldPerPixel);

            LogScaleMapping();
            PushLightGlobals();
        }

        /// <summary>
        /// 按**实际屏幕**反推画布尺寸：**锁"一个艺术像素占几个屏幕像素"这个整数倍数**（pixelScale）。
        ///
        /// 【为什么口径是"锁倍数"而不是"锁画布高"】曾经是"高锁 216、宽随宽高比"，那套只在
        /// **屏幕高恰好是 216 的整数倍**时成立：1920×1080 → 384×216、块 5（✓），
        /// 但 2560×1440 → 2560÷384 = 6.67（**非整数 ✗**）。非整数放大让块边长在 6/7 之间混排——
        /// **全屏看着"像素不齐"、放大到 1:1 或整数倍看却是干净的**（创始人报过这个症状）。
        ///
        /// 【画布 = 屏幕 ÷ pixelScale】取法确定，不依赖屏幕是否被整除——于是上采样做整数倍放大时
        /// "屏幕块中心"与"画布像素中心"是同一个点。算式本体在
        /// <see cref="PixelScaleContract.TargetCanvas"/>（本方法只负责取目标尺寸与记日志字段）。
        /// </summary>
        public void ComputeTargetSize(out int width, out int height)
        {
            // 【口径】"屏幕"= 相机的**实际像素目标**：运行时无 targetTexture，pixelWidth/Height
            // 就是后台缓冲；相机被渲到固定 RT 时（离线抓帧等）网格跟 RT 尺寸走——否则小后台缓冲
            // 反推的网格被拉伸到大 RT 上，块凭空粗化（抓帧实测 9×6）。
            RenderTexture pixelTarget = _screenCamera != null ? _screenCamera.targetTexture : null;
            int targetWidth = pixelTarget != null ? pixelTarget.width : Screen.width;
            int targetHeight = pixelTarget != null ? pixelTarget.height : Screen.height;

            CanvasMetrics canvas = PixelScaleContract.TargetCanvas(targetWidth, targetHeight, pixelScale);

            _chosenScale = canvas.Scale;
            _screenWidth = canvas.SourceWidth;
            _screenHeight = canvas.SourceHeight;
            _residualX = canvas.ResidualX;
            _residualY = canvas.ResidualY;
            _exactScale = canvas.IsExact;

            width = canvas.Width;
            height = canvas.Height;
        }

        void SetCanvasSize(int width, int height)
        {
            RenderWidth = width;
            RenderHeight = height;
            PushSizeGlobals();
        }

        /// <summary>
        /// 把"屏幕 ↔ 像素网格"的映射打一行日志（映射变化时打一次）。
        /// 【为什么要打】"像素不齐"这种症状只能靠这组数判断：屏幕宽高、放大倍数、画布尺寸、
        /// 以及**残余像素**（不能被倍数整除时那几像素会落在一条边上）。静默的整数性失效
        /// 正是这条路径最难发现的一类问题。
        /// </summary>
        void LogScaleMapping()
        {
            string key = _screenWidth + "x" + _screenHeight + "@" + _chosenScale;
            if (key == _loggedMappingKey)
                return;
            _loggedMappingKey = key;

            string line = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "[PixelartCameraRig] 像素网格：屏幕 {0}×{1} → 放大 {2}× → 艺术画布 {3}×{4}"
                + "（块 {2} 屏幕像素，可见 {5:F1}m 高，每艺术像素 {6:F4}m）",
                _screenWidth, _screenHeight, _chosenScale, RenderWidth, RenderHeight,
                RenderHeight * worldPerPixel, worldPerPixel);

            if (_exactScale)
                global::PirateCrew.Core.Log.Info(line + " —— 整数映射严格成立。");
            else
                global::PirateCrew.Core.Log.Warn(line + " —— **非严格整数映射**：右/下残余 "
                    + _residualX + "×" + _residualY + " 屏幕像素（落在一条边上）。"
                    + "屏幕宽高同时能被 " + _chosenScale + " 整除时才会完全对齐。");
        }

        static UniversalRenderPipelineAsset CurrentPipelineAsset()
        {
            return QualitySettings.renderPipeline as UniversalRenderPipelineAsset
                ?? GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        }

        /// <summary>
        /// 在当前 URP 资产的渲染器列表里按名找 PostLine 渲染器，找到就设给主相机；
        /// 找不到就不设并**只警告一次**（装配器没装 / 资产被改名）。
        /// URP14 的 <see cref="UniversalRenderPipelineAsset"/> 没有公开的列表读取口，
        /// 与 <see cref="ReadRendererIndex"/> 同法走私有字段反射；找不到返回 false，不抛。
        /// </summary>
        void ApplyPostLineRenderer()
        {
            UniversalRenderPipelineAsset asset = CurrentPipelineAsset();
            _indexedPipelineAsset = asset;
            _postLineRendererIndex = FindRendererIndex(asset, RenderGlobals.PostLineRendererName);

            if (_postLineRendererIndex < 0)
            {
                if (!_postLineMissingLogged)
                {
                    _postLineMissingLogged = true;
                    global::PirateCrew.Core.Log.Warn("[PixelartCameraRig] 当前管线资产里找不到渲染器 \""
                        + RenderGlobals.PostLineRendererName + "\"，主相机的渲染器下标保持原值（画面可能没描边）。");
                }
                return;
            }

            ApplyRendererIndex(_screenCamera, _postLineRendererIndex);
        }

        /// <summary>按名在渲染器列表里找下标（名字契约见 <see cref="RenderGlobals.PostLineRendererName"/>）。</summary>
        static int FindRendererIndex(UniversalRenderPipelineAsset asset, string rendererName)
        {
            if (asset == null || string.IsNullOrEmpty(rendererName))
                return -1;

            if (s_RendererListField == null)
            {
                s_RendererListField = typeof(UniversalRenderPipelineAsset).GetField(
                    "m_RendererDataList",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            }
            if (s_RendererListField == null
                || !(s_RendererListField.GetValue(asset) is ScriptableRendererData[] list))
                return -1;

            for (int i = 0; i < list.Length; i++)
            {
                if (list[i] != null && list[i].name == rendererName)
                    return i;
            }
            return -1;
        }

        static void ApplyRendererIndex(Camera camera, int index)
        {
            if (camera == null || index < 0)
                return;

            UniversalAdditionalCameraData data = camera.GetUniversalAdditionalCameraData();
            if (data == null)
                return;

            data.SetRenderer(index);
        }

        /// <summary>
        /// 读相机当前的渲染器索引。URP 14 的 <see cref="UniversalAdditionalCameraData"/> 只有
        /// <c>SetRenderer(int)</c>，没有索引的公开读取口（<c>scriptableRenderer</c> 给的是渲染器对象，
        /// 且索引无效时还会回落默认渲染器并刷警告），所以走序列化字段 <c>m_RendererIndex</c> 的反射。
        /// 读不到返回 -1（与"未改写"同义，OnDisable 便不会执行还原）。
        /// </summary>
        static int ReadRendererIndex(Camera camera)
        {
            if (camera == null)
                return -1;

            UniversalAdditionalCameraData data = camera.GetUniversalAdditionalCameraData();
            if (data == null)
                return -1;

            if (s_RendererIndexField == null)
            {
                s_RendererIndexField = typeof(UniversalAdditionalCameraData).GetField("m_RendererIndex",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            }

            if (s_RendererIndexField == null)
                return -1;

            object value = s_RendererIndexField.GetValue(data);
            return value is int index ? index : -1;
        }

        /// <summary>下发与尺寸相关的全局量（尺寸变化时调一次）。</summary>
        void PushSizeGlobals()
        {
            Shader.SetGlobalFloat(RenderGlobals.RTHeightId, RenderHeight);
            Shader.SetGlobalFloat(RenderGlobals.RTWidthId, RenderWidth);
            Shader.SetGlobalFloat(RenderGlobals.UnitSizeId, UnitSize);
            Shader.SetGlobalFloat(RenderGlobals.SamplingScaleId, _chosenScale);
        }

        /// <summary>
        /// 主光方向与颜色的**唯一推导**（rig 每帧下发、feature 的无 rig 兜底共用同一份算式）：
        /// 方向 = 指向光源（Unity 的 forward 是光行进方向，取反）；颜色 = 光色 × (光强 × 亮度倍率)。
        /// <paramref name="sunSource"/> 为空（含被销毁）时退回 <see cref="RenderSettings.sun"/>；
        /// 仍为空则给「向上 + 白」，与旧兜底值一致。
        /// </summary>
        public static void MainLightFor(Light sunSource, float intensityMultiplier,
            out Vector3 direction, out Color color)
        {
            direction = Vector3.up;
            color = Color.white;

            Light light = sunSource != null ? sunSource : RenderSettings.sun;
            if (light == null)
                return;

            direction = -light.transform.forward;
            color = light.color * (light.intensity * intensityMultiplier);
        }

        /// <summary>下发主光/环境光（每帧；色带数学只有这几个光照量）。</summary>
        public void PushLightGlobals()
        {
            MainLightFor(sun, lightIntensity, out Vector3 lightDir, out Color lightColor);

            // 【环境色 = RenderSettings.ambientLight × ambientIntensity，不再读烘焙三色】
            // AmbientDirector 的档位预设把"暗面亮度旋钮"写在 ambientLight（见
            // AmbientTimeOfDayCatalog：正午 #9BABB8 / 强度 0.85），并注明场景烘焙的 Trilight
            // 三色只是装配期占位；读烘焙三色会让预设色永远进不了着色器。
            Color ambient = RenderSettings.ambientLight * RenderSettings.ambientIntensity;

            // 【颜色一律显式 .linear + SetGlobalVector】材质 Color 属性（albedo 那一侧）在线性工程里会被
            // 自动做 sRGB→线性，而 shader **全局**颜色的转换行为是另一条路径、口径不明确。
            // 本路径不赌它：所有颜色全局全部显式 .linear 下发。
            Shader.SetGlobalVector(RenderGlobals.LightDirId, new Vector4(lightDir.x, lightDir.y, lightDir.z, 0f));
            Shader.SetGlobalVector(RenderGlobals.LightColorId, ToLinear(lightColor));

            PushSizeGlobals();
            LogPushedValuesOnce(lightDir, lightColor, ambient);
        }

        static Vector4 ToLinear(Color color)
        {
            Color linear = color.linear;
            return new Vector4(linear.r, linear.g, linear.b, linear.a);
        }

        /// <summary>
        /// 把实际下发的光照量打一行日志。
        /// 【为什么值得专门打】"某面色号跟 albedo 逐位相同"这类症状可以来自三个完全不同的根因
        /// （着色被旁路 / 光色是白的 / 线性-伽马错一层），只看出图分不清；把下发值打出来，
        /// 判据脚本就能按期望式算出**期望值**去对，颜色管线有没有错一层立刻可判。
        /// </summary>
        void LogPushedValuesOnce(Vector3 lightDir, Color lightColor, Color ambient)
        {
            if (_pushedValuesLogged)
                return;
            _pushedValuesLogged = true;

            Color lightLinear = lightColor.linear;
            Color ambientLinear = ambient.linear;
            global::PirateCrew.Core.Log.Info(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "[PixelartCameraRig] 下发值：lightDir=({0:F4},{1:F4},{2:F4}) "
                + "lightColorLinear=({3:F4},{4:F4},{5:F4}) ambientLinear=({6:F4},{7:F4},{8:F4}) "
                + "unitSize={9:F6} rt={10}x{11} k={12}",
                lightDir.x, lightDir.y, lightDir.z,
                lightLinear.r, lightLinear.g, lightLinear.b,
                ambientLinear.r, ambientLinear.g, ambientLinear.b,
                UnitSize, RenderWidth, RenderHeight, _chosenScale));
        }

        bool _pushedValuesLogged;
    }
}
