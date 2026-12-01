using System.Collections;
using System.Collections.Generic;
using PirateCrew.Battle;
using PirateCrew.Battle.Levels;
using PirateCrew.Rendering.Pixelart;
using UnityEngine;
using UnityEngine.UI;

namespace PirateCrew.UI
{
    /// <summary>
    /// 战斗小地图（UGUI）：**实时顶视相机底图 + 单位点 + 相机取景框**。
    ///
    /// 【底图来源】本关陈设（<see cref="RuntimeSceneArt"/> 实例）整棵子树在
    /// <see cref="BattleLayers.MinimapWorld"/> 层；本组件在关卡载入后建一台正上方正交相机，
    /// 只渲这一层到 RenderTexture。世界→纹素按固定比例
    /// <see cref="MinimapFramingRules.PixelsPerMeter"/> 换算，窗体尺寸随本关竞技场自动伸缩。
    /// 不再读 Resources 下的烘焙 PNG，也不再用高度场画格子。
    ///
    /// 【为什么是相机而不是体素/烘焙图】
    ///   · 体素高度场只有 2 m 采样，岸线/平台轮廓与真实陈设对不上；
    ///   · 烘焙 PNG 是另一条出图链，关卡一改就要重跑，且分辨率固定；
    ///   · 顶视相机直接拍真实陈设，布局即地图，固定比例让不同关卡可横向比较。
    ///
    /// 【性能】底图只在关卡载入后渲两帧即销毁相机，之后只有单位点位与取景框逐帧更新；
    /// 单位/水面/UI 不在小地图层，不会被重复绘制。
    ///
    /// 【架构约定】数据来源全部是同场景 <c>[SerializeField]</c> 引用；单位位置每帧直读，
    /// 不走 EventBus。本局关卡跨度/关卡号走 <see cref="LevelSourceResolver.Resolve"/>，
    /// 与 <c>BattleController.Awake</c> 同一解析口。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BattleMinimap : MonoBehaviour
    {
        // ------------------------------------------------------------------
        // 序列化引用（同场景直连，由 HudMinimapSceneSetup 程序化接线）
        // ------------------------------------------------------------------

        [Header("场景引用")]
        [Tooltip("单位根节点（Team0_Red / Team1_Blue 或它们的共同父级）；运行时扫描其下的 PirateBase。")]
        [SerializeField] Transform[] unitRoots = new Transform[0];
        [Tooltip("地形缩略图载体（ugui RawImage）；运行时贴顶视相机渲出的 RenderTexture。")]
        [SerializeField] RawImage topViewImage;
        [Tooltip("点阵/取景框层（ugui RectTransform）；按顶视映射的归一化锚点落位。")]
        [SerializeField] RectTransform dotLayer;
        [Tooltip("HUD 根（小地图变高时把回合徽章/提示盘下移）；留空时向上找。")]
        [SerializeField] BattleHud hud;
        [Tooltip("关卡陈设运行时装配体（等它把本关实例化完再拍底图）；留空时按两帧延迟拍。")]
        [SerializeField] RuntimeSceneArt sceneArt;

        [Header("竞技场范围（米；Start 按本局关卡数据覆盖）")]
        [Tooltip("竞技场横向 X 尺寸（米）。默认值仅布局未生效时的回落口径。")]
        [SerializeField] float arenaWidth = 50f;
        [Tooltip("竞技场纵深 Z 尺寸（米）。")]
        [SerializeField] float arenaDepth = 17f;

        [Header("表现参数")]
        [Tooltip("单位点直径（px）；<=0 时按 MinimapRules.DotSizePixels(每米像素) 推导。")]
        [SerializeField] float dotSizePixels = 0f;

        // ------------------------------------------------------------------
        // 运行时状态
        // ------------------------------------------------------------------

        PirateBase[] _units = new PirateBase[0];
        Image[] _dots = new Image[0];
        float[] _visibility = new float[0];
        bool _built;

        /// <summary>顶视取景/点位映射（跨度 × 图幅长宽比，Start 时重建）。</summary>
        TopViewMapping _topView;
        int _levelNumber = 1;

        /// <summary>顶视相机渲出的底图（本组件持有并负责释放）。</summary>
        RenderTexture _topViewTexture;

        /// <summary>顶视相机临时物体（渲完两帧即销毁）。</summary>
        GameObject _topViewCameraObject;

        /// <summary>取景框四条边（顺序：下、上、左、右）。</summary>
        readonly Image[] _viewportEdges = new Image[4];
        readonly Vector3[] _viewportCorners = new Vector3[4];
        readonly Vector2[] _viewportNormalized = new Vector2[4];
        Sprite _viewportSprite;
        Texture2D _viewportTexture;
        Camera _camera;

        /// <summary>Refresh 上次校准点径时的点层像素宽（漂移 >0.5px 时重设全部点径）。</summary>
        float _dotLayerWidthForSize = -1f;

        /// <summary>TryBuild 未收敛时的重试簿记。</summary>
        int _buildRetryFrameCounter;
        int _buildRetryAttempts;
        bool _buildAbandoned;

        const int BuildRetryIntervalFrames = 60;
        const int BuildRetryMaxAttempts = 10;
        const float ViewportEdgeThickness = 2f;

        /// <summary>顶视相机清屏色：与主相机海面同源（.linear 预补偿防 sRGB 提亮）。</summary>
        static readonly Color SeaColor = new Color(0x35 / 255f, 0x6A / 255f, 0x95 / 255f, 1f).linear;

        /// <summary>有效每米像素 = 点层实际像素宽 / 顶视覆盖跨度（布局未生效时回落 1.75）。</summary>
        float EffectivePixelsPerMeter()
        {
            if (dotLayer != null && dotLayer.rect.width > 1f)
                return dotLayer.rect.width / _topView.CoverX;
            return MinimapFramingRules.PixelsPerMeter;
        }

        /// <summary>接线自检（供 PlayMode 装配测试断言）。</summary>
        public bool HasMinimapWiring =>
            dotLayer != null
            && topViewImage != null
            && unitRoots != null && unitRoots.Length > 0
            && HasAnyRoot()
            && arenaWidth > 0f && arenaDepth > 0f;

        /// <summary>已建点位数（调试/测试用）。</summary>
        public int DotCount => _dots.Length;

        /// <summary>已缓存单位数（调试/测试用）。</summary>
        public int UnitCount => _units.Length;

        /// <summary>点阵层引用（测试用）。</summary>
        public RectTransform DotLayer => dotLayer;

        /// <summary>本关小地图面板高（测试/布局用）。</summary>
        public float PanelHeight => ((RectTransform)transform).rect.height;

        bool HasAnyRoot()
        {
            for (int i = 0; i < unitRoots.Length; i++)
            {
                if (unitRoots[i] != null)
                    return true;
            }
            return false;
        }

        // ------------------------------------------------------------------
        // 生命周期
        // ------------------------------------------------------------------

        // Awake 不做扫描：BattleController 也在 Awake 里 Instantiate 单位，两个 Awake 次序未定义。
        // Start 在所有 Awake 之后执行，此时单位已生成（见 BattleController.Awake → SpawnTeams）。
        void Start()
        {
            ApplyLevelContext();
            EnsureViewportFrame();
            TryBuild();
        }

        void OnDestroy()
        {
            if (_topViewCameraObject != null)
                Destroy(_topViewCameraObject);
            if (_topViewTexture != null)
            {
                _topViewTexture.Release();
                Destroy(_topViewTexture);
            }
            if (_viewportSprite != null)
                Destroy(_viewportSprite);
            if (_viewportTexture != null)
                Destroy(_viewportTexture);
        }

        /// <summary>
        /// 按本局关卡数据定跨度/关卡号，算固定比例布局，重设面板尺寸并启动顶视相机。
        /// <see cref="LevelSourceResolver.Resolve"/> 与 BattleController.Awake 是同一解析口。
        /// </summary>
        void ApplyLevelContext()
        {
            LevelSource source = LevelSourceResolver.Resolve();
            if (source != null)
            {
                arenaWidth = Mathf.Max(1f, source.SpanX);
                arenaDepth = Mathf.Max(1f, source.SpanZ);
                if (source.LevelNumber > 0)
                    _levelNumber = source.LevelNumber;
            }

            MinimapFramingRules.Layout layout = MinimapFramingRules.ForArena(arenaWidth, arenaDepth);
            _topView = layout.Mapping;

            // 面板随内容伸缩：顶部锚点不动，高度向下长；MinimapContent 的固定内缩随面板一起放大。
            ((RectTransform)transform).sizeDelta = new Vector2(layout.PanelWidth, layout.PanelHeight);

            if (hud == null)
                hud = GetComponentInParent<BattleHud>();
            if (hud != null)
                hud.ShiftTopBand(layout.TopBandShift);

            if (topViewImage != null)
            {
                topViewImage.texture = null;
                topViewImage.color = new Color(1f, 1f, 1f, 0f);
            }

            StartCoroutine(RenderTopView(layout));
        }

        /// <summary>
        /// 建一台正上方正交相机，只渲 <see cref="BattleLayers.MinimapWorld"/> 层到 RenderTexture。
        /// 等本关陈设实例化完（<see cref="RuntimeSceneArt.LastLevelNumber"/>）后开始出图；
        /// 之后以 0.5 s 一帧的低频续拍（相机只在这一帧启用），底图能跟上金币/碎屑的移动，
        /// 又不会让第二台相机逐帧重复绘制整套陈设。单位点位/取景框仍逐帧刷新。
        /// </summary>
        IEnumerator RenderTopView(MinimapFramingRules.Layout layout)
        {
            _topViewTexture = new RenderTexture(
                layout.ContentWidth, layout.ContentHeight, 24,
                RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB)
            {
                name = "MinimapTopView_L" + _levelNumber,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
            };
            _topViewTexture.Create();

            var go = new GameObject("MinimapTopViewCamera");
            _topViewCameraObject = go;
            var camera = go.AddComponent<Camera>();
            camera.transform.SetPositionAndRotation(
                new Vector3(layout.Mapping.CenterX, 200f, layout.Mapping.CenterZ),
                Quaternion.LookRotation(Vector3.down, Vector3.back));
            camera.orthographic = true;
            camera.orthographicSize = layout.Mapping.OrthoSize;
            camera.aspect = (float)layout.ContentWidth / layout.ContentHeight;
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 500f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = SeaColor;
            camera.cullingMask = 1 << BattleLayers.MinimapWorld;
            camera.allowHDR = false;
            camera.allowMSAA = false;
            camera.useOcclusionCulling = false;
            camera.depth = 10f;
            camera.targetTexture = _topViewTexture;
            camera.enabled = false;

            // 等本关陈设实例化完（BattleController.Awake 同步重建；正常 Start 时已就绪，
            // 留出超时是防御接线缺失时永远不出图）。
            float deadline = Time.unscaledTime + 5f;
            while (sceneArt != null
                   && sceneArt.LastLevelNumber != _levelNumber
                   && Time.unscaledTime < deadline)
            {
                yield return null;
            }

            if (sceneArt == null)
            {
                global::PirateCrew.Core.Log.Warn("[BattleMinimap] sceneArt 未接线：顶视相机会立即开拍，"
                    + "若拍到半装配场景请跑 HudMinimapSceneSetup 重接线。");
            }
            else if (sceneArt.LastLevelNumber != _levelNumber)
            {
                global::PirateCrew.Core.Log.Warn("[BattleMinimap] 等待关卡 " + _levelNumber
                    + " 陈设超时（实得 " + sceneArt.LastLevelNumber + "），小地图可能为空。");
            }

            bool firstFrame = true;
            while (true)
            {
                // 只在续拍这一帧启用相机：目标纹理保留上一帧内容，主画面不受影响。
                camera.enabled = true;
                yield return null;
                camera.enabled = false;

                if (firstFrame)
                {
                    firstFrame = false;
                    if (topViewImage != null)
                    {
                        topViewImage.texture = _topViewTexture;
                        topViewImage.color = Color.white;
                    }
                }

                yield return new WaitForSecondsRealtime(0.5f);
            }
        }

        /// <summary>当前换算范围 X（测试/调试用）。</summary>
        public float ArenaWidth => arenaWidth;

        /// <summary>当前换算范围 Z（测试/调试用）。</summary>
        public float ArenaDepth => arenaDepth;

        void Update()
        {
            if (!_built)
            {
                // 万一时序变化（例如单位在延迟一帧后生成），限频重试：60 帧一次，
                // 连续多次仍建不出（多为单位根没接线）就放弃 + 警告一次，避免每帧全树扫描。
                if (_buildAbandoned)
                {
                    RefreshViewport();
                    return;
                }
                _buildRetryFrameCounter++;
                if (_buildRetryFrameCounter < BuildRetryIntervalFrames)
                {
                    RefreshViewport();
                    return;
                }
                _buildRetryFrameCounter = 0;
                _buildRetryAttempts++;
                if (!TryBuild())
                {
                    if (_buildRetryAttempts >= BuildRetryMaxAttempts)
                    {
                        _buildAbandoned = true;
                        global::PirateCrew.Core.Log.Error("[BattleMinimap] 连续 " + BuildRetryMaxAttempts
                                         + " 次建点失败（找不到 PirateBase）：unitRoots 接线缺失或单位未生成，"
                                         + "小地图停建。修复：HudMinimapSceneSetup 接线 / 检查单位生成时序。");
                    }
                    RefreshViewport();
                    return;
                }
            }

            Refresh();
            RefreshViewport();
        }

        bool TryBuild()
        {
            if (dotLayer == null)
                return false;

            var found = new List<PirateBase>();
            for (int i = 0; i < unitRoots.Length; i++)
            {
                Transform root = unitRoots[i];
                if (root == null)
                    continue;

                PirateBase[] children = root.GetComponentsInChildren<PirateBase>(includeInactive: true);
                for (int c = 0; c < children.Length; c++)
                {
                    if (children[c] != null && !found.Contains(children[c]))
                        found.Add(children[c]);
                }
            }

            if (found.Count == 0)
                return false;

            float size = dotSizePixels > 0f ? dotSizePixels : MinimapRules.DotSizePixels(EffectivePixelsPerMeter());
            _units = found.ToArray();
            _dots = new Image[_units.Length];
            _visibility = new float[_units.Length];

            for (int i = 0; i < _units.Length; i++)
            {
                _visibility[i] = 1f;

                var go = new GameObject("MinimapDot_" + _units[i].PirateId, typeof(RectTransform), typeof(Image));
                var rect = go.GetComponent<RectTransform>();
                rect.SetParent(dotLayer, false);
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.zero;
                rect.pivot = new Vector2(0.5f, 0.5f);
                rect.sizeDelta = new Vector2(size, size);
                rect.anchoredPosition = Vector2.zero;

                var image = go.GetComponent<Image>();
                image.raycastTarget = false;
                image.color = MinimapRules.DotColor(_units[i].TeamIndex, 1f);
                _dots[i] = image;
            }

            _built = true;
            Refresh();
            return true;
        }

        /// <summary>把每个单位的当前 XZ 位置映射到小地图锚点，并按存活状态推进淡出。</summary>
        void Refresh()
        {
            if (dotLayer == null || _dots.Length == 0)
                return;

            // 点径随面板校准：布局首帧 rect.width 才生效、以及运行时面板尺寸变化时，
            // 把全部点位直径重设一遍（数量 = 单位数，代价可忽略）。
            float layerWidth = dotLayer.rect.width;
            if (layerWidth > 1f && Mathf.Abs(layerWidth - _dotLayerWidthForSize) > 0.5f)
            {
                _dotLayerWidthForSize = layerWidth;
                float size = dotSizePixels > 0f ? dotSizePixels : MinimapRules.DotSizePixels(EffectivePixelsPerMeter());
                for (int i = 0; i < _dots.Length; i++)
                {
                    if (_dots[i] != null)
                        _dots[i].rectTransform.sizeDelta = new Vector2(size, size);
                }
            }

            for (int i = 0; i < _units.Length; i++)
            {
                Image dot = _dots[i];
                PirateBase pirate = _units[i];
                if (dot == null)
                    continue;

                if (pirate == null)
                {
                    dot.enabled = false;
                    continue;
                }

                float vis = pirate.Alive
                    ? 1f
                    : MinimapRules.AdvanceVisibility(_visibility[i], Time.deltaTime);
                _visibility[i] = vis;

                Vector3 world = pirate.transform.position;
                Vector2 normalized = MinimapRules.ClampNormalized(
                    _topView.WorldToNormalized(world.x, world.z));

                RectTransform rect = dot.rectTransform;
                rect.anchorMin = normalized;
                rect.anchorMax = normalized;
                rect.anchoredPosition = Vector2.zero;

                dot.color = MinimapRules.DotColor(pirate.TeamIndex, vis);
                dot.enabled = vis > 0.001f;
            }
        }

        // ------------------------------------------------------------------
        // 相机取景框
        // ------------------------------------------------------------------

        void EnsureViewportFrame()
        {
            if (dotLayer == null)
                return;

            _viewportTexture = new Texture2D(1, 1, TextureFormat.RGBA32, false)
            {
                name = "MinimapViewportPixel",
                filterMode = FilterMode.Point,
            };
            _viewportTexture.SetPixel(0, 0, Color.white);
            _viewportTexture.Apply(false, true);
            _viewportSprite = Sprite.Create(_viewportTexture, new Rect(0f, 0f, 1f, 1f),
                new Vector2(0.5f, 0.5f), 1f);

            var root = new GameObject("ViewportFrame", typeof(RectTransform));
            var rootRect = root.GetComponent<RectTransform>();
            rootRect.SetParent(dotLayer, false);
            rootRect.anchorMin = Vector2.zero;
            rootRect.anchorMax = Vector2.one;
            rootRect.offsetMin = Vector2.zero;
            rootRect.offsetMax = Vector2.zero;

            for (int i = 0; i < _viewportEdges.Length; i++)
            {
                var go = new GameObject("Edge" + i, typeof(RectTransform), typeof(Image));
                var rect = go.GetComponent<RectTransform>();
                rect.SetParent(rootRect, false);
                var image = go.GetComponent<Image>();
                image.sprite = _viewportSprite;
                image.type = Image.Type.Simple;
                image.color = MinimapRules.ViewportColor;
                image.raycastTarget = false;
                _viewportEdges[i] = image;
            }
        }

        /// <summary>把主相机的四个视口角投到地面 y=0，再映射成小地图上的取景矩形。</summary>
        void RefreshViewport()
        {
            if (dotLayer == null || _viewportEdges[0] == null)
                return;

            if (_camera == null)
                _camera = Camera.main;
            if (_camera == null)
            {
                SetViewportVisible(false);
                return;
            }

            var ground = new Plane(Vector3.up, Vector3.zero);
            // 管线缩放是画面中央裁切放大：相机 ortho 本身不变，取景框要按缩放倍数收窄，
            // 否则放大后小地图还显示整屏范围。
            float zoom = Mathf.Max(1f, PixelartZoom.Current);
            float inset = 0.5f - 0.5f / zoom;
            _viewportCorners[0] = GroundCorner(ground, inset, inset);
            _viewportCorners[1] = GroundCorner(ground, 1f - inset, inset);
            _viewportCorners[2] = GroundCorner(ground, 1f - inset, 1f - inset);
            _viewportCorners[3] = GroundCorner(ground, inset, 1f - inset);

            for (int i = 0; i < 4; i++)
            {
                Vector3 point = _viewportCorners[i];
                if (float.IsInfinity(point.x) || float.IsNaN(point.x))
                {
                    SetViewportVisible(false);
                    return;
                }
                _viewportNormalized[i] = MinimapRules.ClampNormalized(
                    _topView.WorldToNormalized(point.x, point.z));
            }

            SetViewportLine(0, _viewportNormalized[0], _viewportNormalized[1]);
            SetViewportLine(1, _viewportNormalized[1], _viewportNormalized[2]);
            SetViewportLine(2, _viewportNormalized[2], _viewportNormalized[3]);
            SetViewportLine(3, _viewportNormalized[3], _viewportNormalized[0]);
            SetViewportVisible(true);
        }

        Vector3 GroundCorner(Plane ground, float viewportX, float viewportY)
        {
            Ray ray = _camera.ViewportPointToRay(new Vector3(viewportX, viewportY, 0f));
            return ground.Raycast(ray, out float enter) ? ray.GetPoint(enter) : new Vector3(float.NaN, 0f, 0f);
        }

        void SetViewportLine(int index, Vector2 a, Vector2 b)
        {
            Image edge = _viewportEdges[index];
            if (edge == null || dotLayer == null)
                return;

            Rect rect = dotLayer.rect;
            if (rect.width <= 1f || rect.height <= 1f)
                return;

            Vector2 localA = new Vector2((a.x - 0.5f) * rect.width, (a.y - 0.5f) * rect.height);
            Vector2 localB = new Vector2((b.x - 0.5f) * rect.width, (b.y - 0.5f) * rect.height);
            Vector2 delta = localB - localA;

            RectTransform edgeRect = edge.rectTransform;
            edgeRect.anchorMin = new Vector2(0.5f, 0.5f);
            edgeRect.anchorMax = new Vector2(0.5f, 0.5f);
            edgeRect.pivot = new Vector2(0.5f, 0.5f);
            edgeRect.sizeDelta = new Vector2(delta.magnitude, ViewportEdgeThickness);
            edgeRect.anchoredPosition = (localA + localB) * 0.5f;
            edgeRect.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg);
        }

        void SetViewportVisible(bool visible)
        {
            for (int i = 0; i < _viewportEdges.Length; i++)
            {
                if (_viewportEdges[i] != null)
                    _viewportEdges[i].enabled = visible;
            }
        }
    }
}
