using System.Collections;
using System.Collections.Generic;
using System.IO;
using CheckersBrawl.Battle;
using CheckersBrawl.Core;
using CheckersBrawl.Rendering;
using CheckersBrawl.Rendering.Pixelart;
using UnityEngine;

namespace CheckersBrawl.CrewProbe
{
    /// <summary>
    /// **角色像素探针场**（`Assets/Scenes/Pixelart/PixelartCrewProbe.unity`）的运行时控制器。
    ///
    /// 【这个场是干什么的】把同一个单位几何单独放到绿幕前，用**与实机同一套取景/像素档**
    /// 放大观察：改变方位角、地面形态、角色相对像素格的整数相位，逐角度抓图对照观感。
    /// 渲染就是现役的 PostLine 单相机前向链（<see cref="PixelartCameraRig"/> 只负责取景与
    /// 尺寸/光照全局），没有第二条渲染路径，也不落任何 G-buffer/中间缓冲。
    ///
    /// 【和战斗同源的部分】（不要在这里另写一份近似口径）
    ///   · 角色：`Assets/Prefabs/CheckersBrawl/Crew/Crew.prefab` 的两件式几何，材质用队伍红 +
    ///     木色头；与战斗单位同一份网格/材质配方。
    ///   · 取景：可见 15 米（960×540 画布 × 1/36 米）、2×、俯角 30°、方位 45°
    ///     （战斗 yaw 0 的基准机位）、相机焦点抬高 `CameraFraming.LookAtHeight`。
    ///   · 光照：运行时正午档 `#FFF4E0 / 1.55 / Euler(48,140)` + 环境色（AmbientDirector
    ///     每局开场应用的那一组），主光不投影（与战斗一致）。
    ///
    /// 【操作】
    ///   · 编辑态：Game 视图直接是实机取景（rig 的 `runInEditMode` 打开）。选中本对象，在
    ///     Inspector 改 `azimuthDegrees` / `groundVariant`，`OnValidate` 即时应用。
    ///   · 播放态：F1 面板、F8 角度扫描、F9 抓当前帧、F12 抓图；右键拖拽转方位。
    ///   · 产物：`<仓库根>/export/crew-probe/<时间戳>/`，含 `result.png` 与 `probe.txt`。
    ///
    /// 【为什么抓图只在播放态】成图读回走 <see cref="ScreenCapture"/>（上屏画面，完整分辨率）；
    /// 没有低分辨率结果缓冲可读。编辑态请直接看 Game 视图。
    /// </summary>
    [ExecuteAlways]
    [DefaultExecutionOrder(100)]
    public sealed class CrewProbeController : MonoBehaviour
    {
        public const string SceneName = "PixelartCrewProbe";

        /// <summary>战斗实际可见米数：960×540 画布 × 1/36 米 = 15 米。</summary>
        public const float BattleVisibleMeters = PixelScaleContract.ReferenceVisibleMeters;

        /// <summary>战斗 prefab 的像素档。</summary>
        public const int BattlePixelScale = PixelScaleContract.PixelScaleDefault;

        /// <summary>俯角（与战斗/出图同一常量 30°）。</summary>
        public const float PitchDegrees = 30f;

        /// <summary>战斗 yaw 0 的基准方位（CameraFraming.OffsetDirectionForPitch 的 45°）。</summary>
        public const float BaseAzimuthDegrees = 45f;

        /// <summary>正交相机下只影响裁剪面；与战斗 BaseDistance 一致。</summary>
        public const float CameraDistance = 30f;

        public enum GroundVariant
        {
            None = 0,
            Flat = 1,
            SlopeTowardCamera = 2,
            SlopeAwayFromCamera = 3,
            Ridge = 4,
        }

        public enum ProbeBackground
        {
            Green = 0,
            White = 1,
            Black = 2,
        }

        /// <summary>
        /// 调试档位（中间缓冲视图）。PostLine 没有 G-buffer 可看，
        /// 本枚举只为场景装配器的序列化字段保留；除 <see cref="DebugView.Final"/> 外不生效。
        /// </summary>
        public enum DebugView
        {
            Final = 0,
            Albedo = 1,
            Normal = 2,
            Palette = 3,
            OutlineMarker = 4,
            Connectivity = 5,
            OutlineGate = 6,
            Coverage = 7,
            OutlineBranches = 8,
        }

        [Header("场景引用（装配器接线）")]
        public PixelartCameraRig rig;
        public Transform cameraTransform;
        public Light sun;
        public GameObject subject;
        public GameObject groundFlat;
        public GameObject groundSlopeTowardCamera;
        public GameObject groundSlopeAwayFromCamera;
        public GameObject groundRidge;

        [Header("取景（默认 = 战斗同源）")]
        [Tooltip("相机方位角（度）。45 = 战斗 yaw 0 的基准机位；扫一圈可观察光照/网格相位。")]
        [Range(0f, 360f)] public float azimuthDegrees = BaseAzimuthDegrees;

        [Header("地面 / 背景")]
        [Tooltip("地面变体：平地把接触线摊平；坡/屋脊用来触发法线不连续的接触门控。")]
        public GroundVariant groundVariant = GroundVariant.Flat;

        [Tooltip("背景：绿幕 / 白 / 黑。绿幕用于抠图与一眼看剪影；灰地面与角色红形成对比。")]
        public ProbeBackground background = ProbeBackground.Green;

        [Header("对称校准（按艺术像素步进）")]
        [Tooltip("把角色沿相机 right 方向挪 N 个艺术像素（整数步进）。用来测“只差一格相位”的对称问题。")]
        [Range(-4, 4)] public int screenOffsetXPixels;

        [Tooltip("沿相机 up 方向挪 N 个艺术像素（会改变脚底与地面的接触，慎用）。")]
        [Range(-4, 4)] public int screenOffsetYPixels;

        [Header("头/身相对校准（按艺术像素步进）")]
        [Tooltip("只挪 HeadPivot（不动身体）：测头部底缘丢格透出身体红，是头/身两套原点各自吸附的相位差。")]
        [Range(-4, 4)] public int headOffsetXPixels;

        [Tooltip("只挪 HeadPivot 的屏幕 y；会改头颈重叠，慎用。")]
        [Range(-4, 4)] public int headOffsetYPixels;

        [Tooltip("历史调试档位（PostLine 下不生效，只为场景装配器字段保留）。")]
        public DebugView debugView = DebugView.Final;

        [Tooltip("主体材质的描边开关（关掉 = 抓“无墨填充帧”，用于离线核对色带）。")]
        public bool subjectOutline = true;

        [Tooltip("播放态是否显示 IMGUI 面板（F1 切换）。编辑态用 Inspector + ContextMenu。")]
        public bool showPanel = true;

        [Header("导出")]
        [Tooltip("相对路径按仓库根解析（Application.dataPath/../..）。")]
        public string outputRoot = "export/crew-probe";

        [Tooltip("角度扫描步长（度）。5° = 72 帧；只在播放态跑。")]
        [Range(1f, 30f)] public float sweepStepDegrees = 5f;

        [Tooltip("单次抓图时同时用 ScreenCapture 存一份上屏图（播放态）。")]
        public bool captureScreenPng = true;

        // ---- 运行期 ----
        Camera _camera;
        bool _sweepRunning;
        string _status = "待命";
        Vector3 _subjectBaseLocalPosition;
        bool _subjectBaseCaptured;
        Transform _headPivot;
        Vector3 _headBaseLocalPosition;
        bool _headBaseCaptured;
        readonly List<string> _logLines = new List<string>();

        // ---- 自由镜头（与战斗同源：右键方位 / WASD 平移 / 滚轮裁剪缩放）----
        Vector3 _focusPoint;
        bool _focusInitialized;
        Vector2 _lastMousePosition;
        bool _haveLastMousePosition;

        // ------------------------------------------------------------------
        // 生命周期
        // ------------------------------------------------------------------

        void OnEnable()
        {
            _camera = cameraTransform != null ? cameraTransform.GetComponent<Camera>() : GetComponent<Camera>();
            ApplyAll();
        }

        void OnDisable()
        {
            StopSweep();
        }

        void OnValidate()
        {
            // 编辑态滑杆/枚举一改就生效；播放态也允许在 Inspector 里调。
            ApplyAll();
        }

        void Start()
        {
            // 场景资产以 rig 禁用态保存（避免把运行期相机索引写进资产）；Play 里由这里启用。
            if (rig != null && !rig.enabled)
                rig.enabled = true;
            ApplyAll();
        }

        void LateUpdate()
        {
            if (!Application.isPlaying)
                return;

            EnsureFocusInitialized();

            Vector2 mousePosition = Input.mousePosition;
            if (Input.GetMouseButton(1))
            {
                if (Input.GetMouseButtonDown(1))
                {
                    _lastMousePosition = mousePosition;
                    _haveLastMousePosition = true;
                }

                // 真实像素帧差（GetAxis("Mouse X") 已被 InputManager 的 0.1 灵敏度折算过）。
                if (_haveLastMousePosition)
                {
                    float dxPixels = mousePosition.x - _lastMousePosition.x;
                    if (Mathf.Abs(dxPixels) > 1e-5f)
                    {
                        azimuthDegrees = Mathf.Repeat(
                            azimuthDegrees + dxPixels * CameraOrbitFeel.LookDegreesPerPixel, 360f);
                        ApplyCamera();
                    }
                }

                _lastMousePosition = mousePosition;
                _haveLastMousePosition = true;
            }
            else
            {
                _haveLastMousePosition = false;
            }

            float horizontal =
                (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow) ? 1f : 0f)
                - (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow) ? 1f : 0f);
            float vertical =
                (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow) ? 1f : 0f)
                - (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow) ? 1f : 0f);
            if (Mathf.Abs(horizontal) > 0.01f || Mathf.Abs(vertical) > 0.01f)
            {
                _focusPoint += CameraFraming.PanDelta(
                    new Vector2(horizontal, vertical),
                    azimuthDegrees - PixelartPilotScene.AzimuthDegrees,
                    CameraOrbitFeel.PanMetersPerSecond * PixelartZoom.Current,
                    Time.deltaTime);
                ApplyCamera();
            }

            PixelartZoom.Scroll(Input.mouseScrollDelta.y);
        }

        void Update()
        {
            if (!Application.isPlaying)
                return;

            if (Input.GetKeyDown(KeyCode.F1))
                showPanel = !showPanel;
            if (Input.GetKeyDown(KeyCode.F8))
            {
                if (_sweepRunning)
                    StopSweep();
                else
                    StartSweep();
            }
            if (Input.GetKeyDown(KeyCode.F9) || Input.GetKeyDown(KeyCode.F12))
                CaptureNow();
        }

        // ------------------------------------------------------------------
        // 应用
        // ------------------------------------------------------------------

        /// <summary>把面板/Inspector 的参数写进 rig、相机、地面与材质覆盖。</summary>
        public void ApplyAll()
        {
            if (rig == null)
                return;

            // 显示倍数由 PixelScaleService 按玩家所选像素比例档写 PixelScaleState.Unit；探针只对齐，不改档。
            rig.pixelScale = Mathf.Max(1, PixelScaleState.Unit);

            ApplyBackground();
            ApplyGround();
            ApplyCamera();
        }

        void ApplyBackground()
        {
            if (_camera == null)
                return;

            Color color;
            switch (background)
            {
                case ProbeBackground.White:
                    color = Color.white;
                    break;
                case ProbeBackground.Black:
                    color = Color.black;
                    break;
                default:
                    color = new Color(0f, 1f, 0f, 1f);
                    break;
            }

            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = color;
        }

        void ApplyGround()
        {
            SetActive(groundFlat, groundVariant == GroundVariant.Flat);
            SetActive(groundSlopeTowardCamera, groundVariant == GroundVariant.SlopeTowardCamera);
            SetActive(groundSlopeAwayFromCamera, groundVariant == GroundVariant.SlopeAwayFromCamera);
            SetActive(groundRidge, groundVariant == GroundVariant.Ridge);
        }

        static void SetActive(GameObject go, bool active)
        {
            if (go != null && go.activeSelf != active)
                go.SetActive(active);
        }

        /// <summary>默认焦点 = 单位胸/头高度；之后由 WASD 平移推动。</summary>
        void EnsureFocusInitialized()
        {
            if (_focusInitialized)
                return;
            _focusPoint = new Vector3(0f, CameraFraming.LookAtHeight, 0f);
            _focusInitialized = true;
        }

        void ApplyCamera()
        {
            if (cameraTransform == null)
                return;

            EnsureFocusInitialized();

            // 与战斗同源：焦点 = 单位位置 + LookAtHeight；正交下相机距离只影响裁剪。
            Vector3 target = _focusPoint;
            Vector3 direction = PixelartPilotScene.CameraDirection(PitchDegrees, azimuthDegrees);
            Vector3 position = target + direction * CameraDistance;
            Quaternion rotation = Quaternion.LookRotation(target - position, Vector3.up);

            if ((cameraTransform.position - position).sqrMagnitude > 1e-12f)
                cameraTransform.position = position;
            if (Quaternion.Angle(cameraTransform.rotation, rotation) > 1e-4f)
                cameraTransform.rotation = rotation;

            if (_camera == null)
                _camera = cameraTransform.GetComponent<Camera>();
            if (_camera != null)
            {
                // rig 的 deriveOrthographicSize 会在它自己的 Update 里按画布高 × 1/36 米
                // 重算；这里给编辑态/首帧一个同式兜底，避免 rig 尚未 Update 时视锥是旧的。
                _camera.orthographic = true;
                float derived = PixelScaleContract.ReferenceVisibleMeters * 0.5f;
                if (_camera.orthographicSize <= 0f || !Application.isPlaying)
                    _camera.orthographicSize = derived;

                // 与战斗相机逐参对齐（BattleCameraDriver 同源）：近 0.1 / 远 200。
                _camera.nearClipPlane = CameraFraming.OrthoNearClip;
                _camera.farClipPlane = CameraFraming.OrthoFarClip;
            }

            ApplySubjectOffset();
        }

        /// <summary>
        /// 把角色沿相机 right/up 挪 N 个**艺术像素**（整数步进 = 换一格相位）；
        /// 头/身两套 renderer 另做相对相位。
        /// </summary>
        void ApplySubjectOffset()
        {
            if (subject == null || cameraTransform == null)
                return;

            if (!_subjectBaseCaptured)
            {
                _subjectBaseLocalPosition = subject.transform.localPosition;
                _subjectBaseCaptured = true;
            }

            float unit = rig != null && rig.UnitSize > 0f
                ? rig.UnitSize
                : PixelScaleContract.ArtPixelMeters;
            Vector3 offset =
                cameraTransform.right * (screenOffsetXPixels * unit)
                + cameraTransform.up * (screenOffsetYPixels * unit);
            subject.transform.localPosition = _subjectBaseLocalPosition + offset;
            ApplyOutlineFlag();

            if (_headPivot == null)
            {
                MeshRenderer head = FindHeadRenderer();
                if (head != null)
                    _headPivot = head.transform.parent;
            }
            if (_headPivot != null)
            {
                if (!_headBaseCaptured)
                {
                    _headBaseLocalPosition = _headPivot.localPosition;
                    _headBaseCaptured = true;
                }
                Vector3 headOffset =
                    cameraTransform.right * (headOffsetXPixels * unit)
                    + cameraTransform.up * (headOffsetYPixels * unit);
                _headPivot.localPosition = _headBaseLocalPosition + headOffset;
            }
        }

        static readonly int NoOutlineId = Shader.PropertyToID(RenderGlobals.MaterialProps.NoOutline);

        /// <summary>逐 renderer 覆盖「不描边」（MPB，不克隆/不弄脏共享材质）。</summary>
        void ApplyOutlineFlag()
        {
            if (subject == null)
                return;

            float noOutline = subjectOutline ? 0f : 1f;
            MeshRenderer[] renderers = subject.GetComponentsInChildren<MeshRenderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                var block = new MaterialPropertyBlock();
                renderers[i].GetPropertyBlock(block);
                block.SetFloat(NoOutlineId, noOutline);
                renderers[i].SetPropertyBlock(block);
            }
        }

        MeshRenderer FindHeadRenderer()
        {
            if (subject == null)
                return null;
            MeshRenderer[] renderers = subject.GetComponentsInChildren<MeshRenderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i].name == "Head")
                    return renderers[i];
            }
            return null;
        }

        // ------------------------------------------------------------------
        // 抓图 / 导出
        // ------------------------------------------------------------------

        [ContextMenu("抓当前帧")]
        public void CaptureNow()
        {
            if (!Application.isPlaying)
            {
                Log.Warn("[CrewProbe] 抓图需要 Play（成图读回走上屏画面）。编辑态请直接看 Game 视图。");
                return;
            }
            string dir = NewSessionDir("capture");
            Capture(dir);
        }

        [ContextMenu("开始角度扫描（仅播放态）")]
        public void StartSweep()
        {
            if (!Application.isPlaying)
            {
                Log.Warn("[CrewProbe] 角度扫描需要 Play（编辑态请拖 azimuth 滑杆逐角度看，或按 F9 抓当前帧）。");
                return;
            }
            if (_sweepRunning)
                return;
            StartCoroutine(RunSweep());
        }

        [ContextMenu("停止扫描")]
        public void StopSweep()
        {
            if (!_sweepRunning)
                return;
            StopAllCoroutines();
            _sweepRunning = false;
            _status = "扫描已停止";
            Log.Info("[CrewProbe] 扫描已停止。");
        }

        /// <summary>给编辑器桥/菜单调的静态入口：抓当前帧。</summary>
        public static void CaptureNowInScene()
        {
            CrewProbeController controller = Object.FindFirstObjectByType<CrewProbeController>();
            if (controller == null)
            {
                Log.Error("[CrewProbe] 场景里没有 CrewProbeController，无法抓帧。");
                return;
            }
            controller.CaptureNow();
        }

        /// <summary>抓一张“无墨填充帧”（主体 _NoOutline=1），用于离线核对色带。</summary>
        public static void CaptureNoOutlineInScene()
        {
            CrewProbeController controller = Object.FindFirstObjectByType<CrewProbeController>();
            if (controller == null)
            {
                Log.Error("[CrewProbe] 场景里没有 CrewProbeController，无法抓帧。");
                return;
            }
            controller.subjectOutline = false;
            controller.ApplyAll();
            // MPB 只影响下一帧的渲染；必须等一帧再抓。
            controller.StartCoroutine(controller.CaptureNoOutlineRoutine());
        }

        IEnumerator CaptureNoOutlineRoutine()
        {
            yield return null;
            yield return new WaitForEndOfFrame();
            CaptureNow();
            subjectOutline = true;
            ApplyAll();
        }

        IEnumerator RunSweep()
        {
            _sweepRunning = true;
            float originalAzimuth = azimuthDegrees;
            string root = NewSessionDir("sweep");
            int frames = 0;

            float step = Mathf.Max(1f, sweepStepDegrees);
            for (float az = 0f; az < 360f && _sweepRunning; az += step)
            {
                azimuthDegrees = az;
                ApplyCamera();
                yield return null;
                yield return new WaitForEndOfFrame();
                Capture(root, "az" + Mathf.RoundToInt(az).ToString("000"));
                frames++;
                yield return null;
            }

            if (_sweepRunning)
            {
                azimuthDegrees = originalAzimuth;
                ApplyCamera();
                _status = "扫描完成：" + frames + " 帧";
                Log.Info("[CrewProbe] 角度扫描完成：" + frames + " 帧，产物 " + root);
            }
            _sweepRunning = false;
        }

        /// <summary>抓一张上屏画面（完整分辨率）到会话目录；文件名默认 result。</summary>
        void Capture(string dir, string fileName = "result")
        {
            Texture2D image = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(dir, fileName + ".png"), image.EncodeToPNG());
            Destroy(image);

            if (captureScreenPng && fileName == "result")
                ScreenCapture.CaptureScreenshot(Path.Combine(dir, "screen.png"));

            WriteReport(dir, fileName);
        }

        void WriteReport(string dir, string fileName)
        {
            _logLines.Clear();
            _logLines.Add("CrewProbe 抓帧");
            _logLines.Add("time       = " + Stamp());
            _logLines.Add("image      = " + fileName + ".png");
            _logLines.Add("visibleM   = " + BattleVisibleMeters.ToString("0.####"));
            _logLines.Add("pixelScale = " + Mathf.Max(1, PixelScaleState.Unit));
            _logLines.Add("artPixelM  = " + PixelScaleContract.ArtPixelMeters.ToString("0.######"));
            _logLines.Add("pitch      = " + PitchDegrees);
            _logLines.Add("azimuth    = " + azimuthDegrees.ToString("0.###"));
            _logLines.Add("ground     = " + groundVariant);
            _logLines.Add("background = " + background);
            _logLines.Add("offsetPx   = " + screenOffsetXPixels + ", " + screenOffsetYPixels);
            _logLines.Add("headOffset = " + headOffsetXPixels + ", " + headOffsetYPixels);
            _logLines.Add("outline    = " + subjectOutline);
            File.WriteAllLines(Path.Combine(dir, "probe.txt"), _logLines);
        }

        string NewSessionDir(string prefix)
        {
            string dir = Path.Combine(OutputRootAbsolute(), prefix + "-" + Stamp());
            Directory.CreateDirectory(dir);
            return dir;
        }

        string OutputRootAbsolute()
        {
            string repoRoot = Directory.GetParent(Application.dataPath).Parent.FullName;
            return Path.Combine(repoRoot, outputRoot);
        }

        static string Stamp()
        {
            return System.DateTime.Now.ToString("yyyy-MM-dd-HHmmss-fff");
        }

        // ------------------------------------------------------------------
        // IMGUI 面板（调试工具不走游戏 UI 三层：一次性、零资产依赖）
        // ------------------------------------------------------------------

        void OnGUI()
        {
            if (!Application.isPlaying || !showPanel)
                return;

            GUILayout.BeginArea(new Rect(12f, 12f, 360f, 420f), GUI.skin.box);
            GUILayout.Label("CrewProbe（F1 隐藏 / F8 扫描 / F9 抓帧 / 右键转方位）");
            GUILayout.Label("状态：" + _status);

            GUILayout.Label("方位 " + azimuthDegrees.ToString("0"));
            float newAzimuth = GUILayout.HorizontalSlider(azimuthDegrees, 0f, 360f);
            if (!Mathf.Approximately(newAzimuth, azimuthDegrees))
            {
                azimuthDegrees = newAzimuth;
                ApplyCamera();
            }

            GUILayout.Label("屏幕偏移 X " + screenOffsetXPixels);
            int newOffsetX = Mathf.RoundToInt(GUILayout.HorizontalSlider(screenOffsetXPixels, -4f, 4f));
            if (newOffsetX != screenOffsetXPixels)
            {
                screenOffsetXPixels = newOffsetX;
                ApplyAll();
            }

            GUILayout.Label("头偏移 X " + headOffsetXPixels);
            int newHeadX = Mathf.RoundToInt(GUILayout.HorizontalSlider(headOffsetXPixels, -4f, 4f));
            if (newHeadX != headOffsetXPixels)
            {
                headOffsetXPixels = newHeadX;
                ApplyAll();
            }

            if (GUILayout.Button("抓当前帧（F9）"))
                CaptureNow();
            if (GUILayout.Button(_sweepRunning ? "停止扫描（F8）" : "角度扫描（F8）"))
            {
                if (_sweepRunning)
                    StopSweep();
                else
                    StartSweep();
            }

            GUILayout.EndArea();
        }
    }
}
