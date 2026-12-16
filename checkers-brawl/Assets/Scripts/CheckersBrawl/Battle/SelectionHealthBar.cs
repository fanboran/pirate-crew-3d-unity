using UnityEngine;
using CheckersBrawl.Rendering.Pixelart;
using CheckersBrawl.Visual;

namespace CheckersBrawl.Battle
{
    /// <summary>
    /// 选中单位的**头顶小血条**（替代旧的四角立方体选中框）。
    ///
    /// 【形态】32×4 艺术像素的队色填充 + 1 像素深色外框；始终面向相机、像素吸附，
    /// 只在该单位被选中且存活时显示。血条本身就是选中反馈，不再额外画角框。
    ///
    /// 【为什么独立于单位挂载】血条按世界空间 1 艺术像素固定宽度绘制；改为独立物体，
    /// 每帧跟随单位位置（与旧选中框同一口径）。
    ///
    /// 【材质】走 <c>CheckersBrawl/PostLineTransparent</c>（<see cref="PixelartMaterialFactory.CreateTransparentUnlit"/>）：
    /// 深度测试开、写深度关，被角色/地形遮挡时不穿帮；不参与物体编号，不触发描边。
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CrewBase))]
    public sealed class SelectionHealthBar : MonoBehaviour
    {
        /// <summary>选中覆盖件专用层（ProjectSettings 的 SelectionOverlay）。</summary>
        const int OverlayLayer = 31;

        /// <summary>血条底边离单位头顶的余量（米）。</summary>
        const float Headroom = 0.20f;

        /// <summary>填充相对外框的朝向相机偏移（避免同深度闪烁）。
        /// 根节点朝向与相机一致，局部 +Z 指向画面深处；填充必须取负值才朝相机，
        /// 否则会被外框的深色半透明底压在后面，队色被压暗成低饱和。</summary>
        const float FillDepthOffset = -0.001f;

        static Mesh _sharedQuad;

        /// <summary>
        /// 静态网格跨播放复位：关 Domain Reload 时静态字段不随域卸载，上一场播放懒建的
        /// 四边形会以孤儿资产滞留；播放开始前统一销毁清空。SubsystemRegistration 早于场景加载，
        /// 当时无渲染器引用它，销毁无副作用。
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStaticResources()
        {
            if (_sharedQuad != null)
                Destroy(_sharedQuad);
            _sharedQuad = null;
        }

        CrewBase _crew;
        Camera _camera;
        PixelartCameraRig _pixelRig;

        Transform _root;
        Transform _fill;
        MeshRenderer _fillRenderer;
        Material _backgroundMaterial;
        Material _fillMaterial;
        bool _built;

        void Awake()
        {
            _crew = GetComponent<CrewBase>();
            _camera = Camera.main;
        }

        void Update()
        {
            if (_crew == null)
                return;

            // 出手后选中状态会保留至落定，头顶空间留给离手动画。
            bool visible = _crew.Selected && _crew.Alive && !_crew.WeaponFired;
            if (visible && !_built)
                Build();

            if (!_built || _root == null)
                return;

            if (_root.gameObject.activeSelf != visible)
                _root.gameObject.SetActive(visible);
            if (!visible)
                return;

            Camera cam = ResolveCamera();
            if (cam == null)
            {
                _root.gameObject.SetActive(false);
                return;
            }

            Vector3 position = transform.position
                + Vector3.up * (CameraFraming.UnitVisualHeight + Headroom);
            if (_pixelRig != null)
            {
                Vector3 origin = _pixelRig.SnappedViewOrigin;
                float unit = _pixelRig.UnitSize;
                position = new Vector3(
                    origin.x + Mathf.Round((position.x - origin.x) / unit) * unit,
                    origin.y + Mathf.Round((position.y - origin.y) / unit) * unit,
                    origin.z + Mathf.Round((position.z - origin.z) / unit) * unit);
            }

            _root.position = position;
            _root.rotation = cam.transform.rotation;

            RefreshFill();
        }

        Camera ResolveCamera()
        {
            if (_camera != null)
                return _camera;
            _camera = Camera.main;
            _pixelRig = _camera != null ? _camera.GetComponent<PixelartCameraRig>() : null;
            return _camera;
        }

        void RefreshFill()
        {
            if (_fill == null || _fillRenderer == null)
                return;

            int filled = HealthBarRules.FillPixels(_crew.Health, _crew.MaxHealth);
            float pixel = PixelScaleContract.ArtPixelMeters;
            float innerWidth = HealthBarRules.BarWidthPixels * pixel;
            float fillWidth = filled * pixel;

            _fillRenderer.enabled = filled > 0;
            if (filled <= 0)
                return;

            _fill.localScale = new Vector3(fillWidth, HealthBarRules.BarHeightPixels * pixel, 1f);
            _fill.localPosition = new Vector3(
                (fillWidth - innerWidth) * 0.5f, 0f, FillDepthOffset);
        }

        void Build()
        {
            _built = true;

            var go = new GameObject("SelectionHealthBar");
            go.layer = OverlayLayer;
            _root = go.transform;

            float pixel = PixelScaleContract.ArtPixelMeters;
            float borderWidth = (HealthBarRules.BarWidthPixels + HealthBarRules.BorderPixels * 2) * pixel;
            float borderHeight = (HealthBarRules.BarHeightPixels + HealthBarRules.BorderPixels * 2) * pixel;

            _backgroundMaterial = CreateMaterial("SelectionHp_Back",
                new Color(0.04f, 0.05f, 0.07f, 0.94f));
            _fillMaterial = CreateMaterial(
                _crew.TeamIndex == 0 ? "SelectionHp_Red" : "SelectionHp_Blue",
                _crew.TeamIndex == 0 ? CrewVisualCatalog.TeamRed : CrewVisualCatalog.TeamBlue);

            if (_backgroundMaterial == null || _fillMaterial == null)
            {
                _root.gameObject.SetActive(false);
                return;
            }

            Transform background = CreateQuad("Back", _root, _backgroundMaterial,
                new Vector3(borderWidth, borderHeight, 1f), new Vector3(0f, 0f, 0f));
            background.gameObject.layer = OverlayLayer;

            Transform fill = CreateQuad("Fill", _root, _fillMaterial,
                new Vector3(HealthBarRules.BarWidthPixels * pixel,
                    HealthBarRules.BarHeightPixels * pixel, 1f),
                new Vector3(0f, 0f, FillDepthOffset));
            fill.gameObject.layer = OverlayLayer;
            _fill = fill;
            _fillRenderer = fill.GetComponent<MeshRenderer>();

            RefreshFill();
        }

        static Material CreateMaterial(string name, Color color)
        {
            Material material = PixelartMaterialFactory.CreateTransparentUnlit(name, color, depthTest: true);
            if (material == null)
                global::CheckersBrawl.Core.Log.Error("[SelectionHealthBar] 透明覆盖件材质未创建，血条不会显示。");
            return material;
        }

        static Transform CreateQuad(string name, Transform parent, Material material,
            Vector3 scale, Vector3 localPosition)
        {
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localScale = scale;
            go.transform.localRotation = Quaternion.identity;

            go.GetComponent<MeshFilter>().sharedMesh = SharedQuad();
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return go.transform;
        }

        /// <summary>1×1 面向 +Z 的四边形；两个子件共用，不随实例销毁。</summary>
        static Mesh SharedQuad()
        {
            if (_sharedQuad != null)
                return _sharedQuad;

            var mesh = new Mesh { name = "SelectionHealthBarQuad" };
            mesh.vertices = new[]
            {
                new Vector3(-0.5f, -0.5f, 0f),
                new Vector3(0.5f, -0.5f, 0f),
                new Vector3(0.5f, 0.5f, 0f),
                new Vector3(-0.5f, 0.5f, 0f),
            };
            mesh.uv = new[]
            {
                new Vector2(0f, 0f),
                new Vector2(1f, 0f),
                new Vector2(1f, 1f),
                new Vector2(0f, 1f),
            };
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            mesh.RecalculateBounds();
            _sharedQuad = mesh;
            return _sharedQuad;
        }

        void OnDisable()
        {
            if (_root != null)
                _root.gameObject.SetActive(false);
        }

        void OnDestroy()
        {
            if (_root != null)
            {
                if (Application.isPlaying)
                    Destroy(_root.gameObject);
                else
                    DestroyImmediate(_root.gameObject);
            }

            DestroyMaterial(_backgroundMaterial);
            DestroyMaterial(_fillMaterial);
            _backgroundMaterial = null;
            _fillMaterial = null;
        }

        static void DestroyMaterial(Material material)
        {
            if (material == null)
                return;
            if (Application.isPlaying)
                Destroy(material);
            else
                DestroyImmediate(material);
        }
    }
}
