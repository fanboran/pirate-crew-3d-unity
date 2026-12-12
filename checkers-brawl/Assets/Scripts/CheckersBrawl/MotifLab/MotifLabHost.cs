using System;
using CheckersBrawl.Battle;
using CheckersBrawl.Debugging;
using CheckersBrawl.MotifLab.Demos;
using CheckersBrawl.Rendering;
using CheckersBrawl.Rendering.Pixelart;
using CheckersBrawl.Rendering.PostLine;
using UnityEngine;
using UnityEngine.Rendering;

namespace CheckersBrawl.MotifLab
{
    /// <summary>
    /// 多母题表现力合集（MotifLab）的运行时切换宿主：
    /// 统一驱动已登记的 3D 母题与表现力示例，维护标准正交像素相机、光照/云影氛围与紧凑调试面板。
    /// 全部场景引用由装配器显式序列化注入，不包含任何运行期查找。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MotifLabHost : MonoBehaviour
    {
        [Header("Scene Wiring")]
        [SerializeField] PixelartCameraRig rig;
        [SerializeField] DebugOrbitCamera orbitCamera;
        [SerializeField] Camera mainCamera;
        [SerializeField] Light sun;
        [SerializeField] Transform stageRoot;
        [SerializeField] GameObject autumnToriiModel;
        [SerializeField] GameObject auroraGlacierModel;
        [SerializeField] GameObject desertSandseaModel;
        [SerializeField] GameObject inkShanshuiModel;

        readonly IMotifDemo[] _demos =
        {
            new CyberGridDemo(),
            new GelBioDemo(),
            new GeothermalAshDemo(),
            new StainedAtriumDemo(),
            new AuroraGlacierDemo(),
            new AutumnToriiDemo(),
            new InkShanshuiDemo(),
            new DesertSandseaDemo(),
        };

        int _currentIndex = -1;
        float _simTime;
        bool _showHud = true;
        bool _externalDriven;

        GUIStyle _panelStyle;
        GUIStyle _titleStyle;
        GUIStyle _bodyStyle;

        public int DemoCount => _demos.Length;
        public int CurrentIndex => _currentIndex;
        public IMotifDemo CurrentDemo => _currentIndex >= 0 && _currentIndex < _demos.Length ? _demos[_currentIndex] : null;
        public Camera MainCamera => mainCamera;
        public PixelartCameraRig Rig => rig;
        public DebugOrbitCamera OrbitCamera => orbitCamera;
        public Light Sun => sun;

        public bool ShowHud
        {
            get => _showHud;
            set => _showHud = value;
        }

        public bool ExternalDriven
        {
            get => _externalDriven;
            set => _externalDriven = value;
        }

        /// <summary>由编辑器装配器显式注入引用。</summary>
        public void Wire(
            PixelartCameraRig pixelartRig,
            DebugOrbitCamera orbit,
            Camera cam,
            Light sunLight,
            Transform root,
            GameObject autumnModel = null,
            GameObject auroraModel = null,
            GameObject desertModel = null,
            GameObject inkModel = null)
        {
            rig = pixelartRig;
            orbitCamera = orbit;
            mainCamera = cam;
            sun = sunLight;
            stageRoot = root;
            autumnToriiModel = autumnModel;
            auroraGlacierModel = auroraModel;
            desertSandseaModel = desertModel;
            inkShanshuiModel = inkModel;
        }

        void Start()
        {
            if (_currentIndex < 0)
                SelectDemo(0, applyOrbitPose: true);
        }

        void OnDestroy()
        {
            Shader.SetGlobalVector("_CyberOutlineTint", Vector4.zero);
            Shader.SetGlobalFloat("_AuroraYawOffset", 0f);
            CleanupCurrent();
        }

        void Update()
        {
            if (_externalDriven)
                return;

            HandleInput();

            float dt = Time.deltaTime;
            _simTime += dt;
            StepSimulation(_simTime, dt);
        }

        void LateUpdate()
        {
            IMotifDemo current = CurrentDemo;
            if (current != null && !current.Atmosphere.UseCloudShadow)
                Shader.SetGlobalFloat(RenderGlobals.CloudScaleId, 0f);
        }

        void HandleInput()
        {
            if (Input.GetKeyDown(KeyCode.F1))
                _showHud = !_showHud;

            if (Input.GetKeyDown(KeyCode.Alpha1)) SelectDemo(0, true);
            else if (Input.GetKeyDown(KeyCode.Alpha2)) SelectDemo(1, true);
            else if (Input.GetKeyDown(KeyCode.Alpha3)) SelectDemo(2, true);
            else if (Input.GetKeyDown(KeyCode.Alpha4)) SelectDemo(3, true);
            else if (Input.GetKeyDown(KeyCode.Alpha5)) SelectDemo(4, true);
            else if (Input.GetKeyDown(KeyCode.Alpha6)) SelectDemo(5, true);
            else if (Input.GetKeyDown(KeyCode.Alpha7)) SelectDemo(6, true);
            else if (Input.GetKeyDown(KeyCode.Alpha8)) SelectDemo(7, true);
            else if (Input.GetKeyDown(KeyCode.Alpha9)) SelectDemo(8, true);
            else if (Input.GetKeyDown(KeyCode.Alpha0)) SelectDemo(9, true);
            else if (Input.GetKeyDown(KeyCode.RightBracket) || Input.GetKeyDown(KeyCode.Tab))
                SelectDemo(_currentIndex + 1, true);
            else if (Input.GetKeyDown(KeyCode.LeftBracket))
                SelectDemo(_currentIndex - 1, true);

            if (Input.GetKeyDown(KeyCode.Space))
                TriggerAction();

            if (Input.GetKeyDown(KeyCode.R))
                ResetDemo();
        }

        /// <summary>按 Id 切换到指定母题示例；找不到则返回 false。</summary>
        public bool SelectDemo(string id, bool applyOrbitPose = true)
        {
            int idx = MotifLabCatalog.IndexOf(id);
            if (idx < 0)
                return false;
            SelectDemo(idx, applyOrbitPose);
            return true;
        }

        /// <summary>按序号切换到指定母题示例。</summary>
        public void SelectDemo(int index, bool applyOrbitPose = true)
        {
            if (_demos.Length == 0)
                return;

            int wrapped = ((index % _demos.Length) + _demos.Length) % _demos.Length;
            CleanupCurrent();
            ClearStageChildren();

            _currentIndex = wrapped;
            _simTime = 0f;

            IMotifDemo demo = _demos[_currentIndex];
            ApplyAtmosphere(demo.Atmosphere, applyOrbitPose);

            if (demo is MotifDemoBase demoBase)
            {
                if (mainCamera != null)
                    demoBase.SetCameraTransform(mainCamera.transform);
                if (demo.Id == "autumn-torii")
                    demoBase.SetSourceModel(autumnToriiModel);
                else if (demo.Id == "aurora-glacier")
                    demoBase.SetSourceModel(auroraGlacierModel);
                else if (demo.Id == "desert-sandsea")
                    demoBase.SetSourceModel(desertSandseaModel);
                else if (demo.Id == "ink-shanshui")
                    demoBase.SetSourceModel(inkShanshuiModel);
            }

            if (stageRoot != null)
                demo.Build(stageRoot, sun);

            demo.Step(0f, 0f);
            if (rig != null)
                rig.PushLightGlobals();

            OutlineIdRegistry.Invalidate();
        }

        /// <summary>触发当前示例专属交互脉冲。</summary>
        public void TriggerAction()
        {
            CurrentDemo?.TriggerAction();
        }

        /// <summary>重置当前示例状态与相机。</summary>
        public void ResetDemo()
        {
            if (CurrentDemo == null)
                return;

            _simTime = 0f;
            CurrentDemo.ResetState();
            ApplyAtmosphere(CurrentDemo.Atmosphere, applyOrbitPose: true);
            CurrentDemo.Step(0f, 0f);
            rig?.PushLightGlobals();
        }

        /// <summary>供外部或无头抓帧使用的确定性推进入口。</summary>
        public void StepSimulation(float simTime, float deltaTime)
        {
            _simTime = simTime;
            CurrentDemo?.Step(simTime, deltaTime);
            rig?.PushLightGlobals();
        }

        /// <summary>设置抓帧/观察用环绕姿态。</summary>
        public void SetOrbitPose(Vector3 focus, float yawDegrees, float pitchDegrees = 30f, float distanceMeters = 60f)
        {
            if (orbitCamera != null)
                orbitCamera.Configure(focus, yawDegrees, pitchDegrees, distanceMeters);
            rig?.PushLightGlobals();
        }

        void CleanupCurrent()
        {
            if (_currentIndex >= 0 && _currentIndex < _demos.Length)
                _demos[_currentIndex].Cleanup();
        }

        void ClearStageChildren()
        {
            if (stageRoot == null)
                return;

            for (int i = stageRoot.childCount - 1; i >= 0; i--)
            {
                GameObject child = stageRoot.GetChild(i).gameObject;
                // 先失活脱离父树，确保同一帧立即 cam.Render() 时不会画出旧示例残影。
                child.SetActive(false);
                child.transform.SetParent(null, false);
                if (Application.isPlaying)
                    Destroy(child);
                else
                    DestroyImmediate(child);
            }
        }

        void ApplyAtmosphere(MotifAtmosphere atm, bool applyOrbitPose)
        {
            Shader.SetGlobalVector("_CyberOutlineTint", Vector4.zero);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = atm.AmbientColor;
            RenderSettings.fog = false;

            if (mainCamera != null)
            {
                mainCamera.clearFlags = CameraClearFlags.SolidColor;
                mainCamera.backgroundColor = atm.BackgroundColor;
            }

            if (sun != null)
            {
                sun.color = atm.SunColor;
                sun.intensity = atm.SunIntensity;
                sun.transform.eulerAngles = atm.SunEuler;
                sun.shadows = atm.CastShadows ? LightShadows.Hard : LightShadows.None;
                sun.shadowStrength = atm.ShadowStrength;
                sun.shadowBias = 0.06f;
                sun.shadowNormalBias = 0.65f;
                RenderSettings.sun = sun;
            }

            if (rig != null)
            {
                rig.sun = sun;
                rig.PushLightGlobals();
            }

            if (atm.UseCloudShadow)
                PostLineEnvironment.PushCloudShadowGlobals();
            else
                Shader.SetGlobalFloat(RenderGlobals.CloudScaleId, 0f);

            PixelartZoom.SetImmediate(1f);
            Shader.SetGlobalFloat(RenderGlobals.PixelartZoomId, 1f);

            if (applyOrbitPose && orbitCamera != null)
                orbitCamera.Configure(atm.DefaultFocus, atm.DefaultYaw, CameraFraming.BasePitchDegrees, CameraFraming.BaseDistance);
        }

        void EnsureGuiStyles()
        {
            if (_panelStyle != null)
                return;

            _panelStyle = new GUIStyle(GUI.skin.box);
            _titleStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 15,
                fontStyle = FontStyle.Bold,
                richText = false,
            };
            _titleStyle.normal.textColor = new Color(0.96f, 0.98f, 1f, 1f);

            _bodyStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 12,
                wordWrap = true,
                richText = false,
            };
            _bodyStyle.normal.textColor = new Color(0.84f, 0.89f, 0.95f, 1f);
        }

        void OnGUI()
        {
            if (!_showHud || CurrentDemo == null)
                return;

            EnsureGuiStyles();

            int idx = _currentIndex;
            MotifLabCatalog.Entry entry = idx >= 0 && idx < MotifLabCatalog.Entries.Length
                ? MotifLabCatalog.Entries[idx]
                : new MotifLabCatalog.Entry(CurrentDemo.Id, CurrentDemo.Id, string.Empty, string.Empty);

            const float width = 470f;
            const float height = 104f;
            GUILayout.BeginArea(new Rect(14f, 14f, width, height), _panelStyle);
            GUILayout.Label($"[{(idx + 1)}/{_demos.Length}] {entry.Title} · {entry.MotifName}  ({entry.Id})", _titleStyle);
            GUILayout.Label(entry.Summary, _bodyStyle);
            GUILayout.Label("[1-8 / Tab] 切换母题  [Space] 脉冲交互  [R] 重置  [右键] 360°环看  [F1] 隐藏", _bodyStyle);
            GUILayout.EndArea();
        }
    }
}
