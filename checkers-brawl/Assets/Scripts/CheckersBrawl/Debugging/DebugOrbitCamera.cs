using CheckersBrawl.Battle;
using CheckersBrawl.Rendering.Pixelart;
using UnityEngine;

namespace CheckersBrawl.Debugging
{
    /// <summary>
    /// 调试场共用的**自由镜头**：右键拖拽绕焦点转方位、WASD/方向键平移、滚轮裁剪缩放，
    /// 手感常量与战斗自由镜头同源（<see cref="CameraOrbitFeel"/>），俯角默认锁 30°。
    ///
    /// 【为什么不用 BattleCameraDriver】那个 Driver 是战斗主相机的唯一写入者，和交互状态机
    /// （FreeCamera / SelectedIdle / OpLock / Follow）深度耦合；调试场没有战斗状态，直接复用会
    /// 把状态机一起拖进来。本组件只保留自由镜头那一段手感数学，装配脚本挂到调试场显示相机上。
    ///
    /// 【取景口径】与战斗一致：正交相机、俯角 30°、可见高度 15 m 由 <see cref="PixelartCameraRig"/>
    /// 按 960×540 画布 × 1/36 米反推；本组件只写位姿，不写 orthoSize / near / far。
    ///
    /// 【编辑态】默认只在 Play 里接管位姿；装配器调用 <see cref="Configure"/> 时立即落位，
    /// 不靠 Awake（普通 MonoBehaviour 在编辑态不会走 OnEnable）。
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Camera))]
    public sealed class DebugOrbitCamera : MonoBehaviour
    {
        [Header("取景（装配器写入）")]
        [Tooltip("轨道焦点（世界坐标）。拖拽绕它转方位。")]
        [SerializeField] Vector3 focusPoint;

        [Tooltip("方位角（度，战斗口径）：0 = 实机基准方位 45°；正值绕 Y 顺时针。")]
        [SerializeField] float yawDegrees;

        [Tooltip("俯角（度）；默认 30° = 实机等距口径。")]
        [SerializeField] float pitchDegrees = CameraFraming.BasePitchDegrees;

        [Tooltip("机位到焦点的距离（正交下只影响裁剪，不影响观感大小）。")]
        [SerializeField] float distance = CameraFraming.BaseDistance;

        [Tooltip("是否把轨道位姿写回相机。关掉 = 只采样输入，供全屏 shader 展示场的外部驱动器消费。")]
        [SerializeField] bool driveCameraTransform = true;

        [Header("手感（与战斗自由镜头同源）")]
        [Tooltip("拖拽转方位的灵敏度（度/鼠标像素）。")]
        [SerializeField] float lookDegreesPerPixel = CameraOrbitFeel.LookDegreesPerPixel;

        [Tooltip("拖拽阈值（px）：右键按住位移超过它才算拖拽。")]
        [SerializeField] float dragThresholdPixels = CameraOrbitFeel.DragThresholdPixels;

        [Tooltip("键盘平移速度（米/秒，屏幕速度 = 本值 × 当前缩放倍数）。")]
        [SerializeField] float panMetersPerSecond = CameraOrbitFeel.PanMetersPerSecond;

        [Tooltip("方位/焦点的指数平滑速度（1/s）。")]
        [SerializeField] float smoothingPerSecond = CameraOrbitFeel.SmoothingPerSecond;

        [Tooltip("焦点平移半径（米）：0 = 不限；>0 时焦点钳在初始焦点的这个半径内，防止把镜头推丢。")]
        [SerializeField] float panRadiusMeters;

        Camera _camera;
        Vector3 _focus;
        Vector3 _targetFocus;
        Vector3 _homeFocus;
        float _yaw;
        float _targetYaw;
        float _pitch;
        Vector2 _lastMousePosition;
        Vector2 _pressPosition;
        bool _havePress;
        bool _haveLastMousePosition;
        bool _initialized;

        /// <summary>平滑后的当前方位角（度，战斗口径）。</summary>
        public float YawDegrees { get { return _yaw; } }

        /// <summary>当前俯角（度）。</summary>
        public float PitchDegrees { get { return _pitch; } }

        /// <summary>平滑后的当前焦点（世界坐标）。</summary>
        public Vector3 FocusPoint { get { return _focus; } }

        /// <summary>是否把轨道位姿写回相机（见 <c>driveCameraTransform</c> 字段注释）。</summary>
        public bool DriveCameraTransform
        {
            get { return driveCameraTransform; }
            set { driveCameraTransform = value; }
        }

        void Awake()
        {
            Initialize();
        }

        void OnEnable()
        {
            Initialize();
        }

        void Initialize()
        {
            if (_initialized)
                return;

            _camera = GetComponent<Camera>();
            _focus = _targetFocus = _homeFocus = focusPoint;
            _yaw = _targetYaw = yawDegrees;
            _pitch = pitchDegrees;
            _initialized = true;

            // 没配置过焦点（全零）时，把当前视线正前方的 BaseDistance 处当焦点，
            // 保证装配器漏填也能转起来而不是绕世界原点甩。
            if (_focus == Vector3.zero && _camera != null)
            {
                _focus = _targetFocus = _homeFocus =
                    _camera.transform.position + _camera.transform.forward * distance;
            }
        }

        /// <summary>装配器/控制器写入取景并立即落位（编辑态也生效）。</summary>
        public void Configure(Vector3 focus, float yaw, float pitch, float distanceMeters)
        {
            _camera = GetComponent<Camera>();
            _focus = _targetFocus = _homeFocus = focus;
            focusPoint = focus;
            _yaw = _targetYaw = yawDegrees = yaw;
            _pitch = pitchDegrees = pitch;
            distance = Mathf.Max(1f, distanceMeters);
            _initialized = true;
            if (driveCameraTransform)
                ApplyPose();
        }

        void LateUpdate()
        {
            if (!Application.isPlaying)
                return;

            Initialize();
            float deltaTime = Time.deltaTime;
            SampleInput(deltaTime);
            Smooth(deltaTime);
            if (driveCameraTransform)
                ApplyPose();
        }

        void SampleInput(float deltaTime)
        {
            Vector2 mousePosition = Input.mousePosition;
            if (Input.GetMouseButton(1))
            {
                if (Input.GetMouseButtonDown(1))
                {
                    _pressPosition = mousePosition;
                    _lastMousePosition = mousePosition;
                    _havePress = true;
                    _haveLastMousePosition = true;
                }

                // 真实像素帧差（GetAxis("Mouse X") 已被 InputManager 的 0.1 灵敏度折算过）。
                if (_haveLastMousePosition)
                {
                    bool dragging = _havePress
                        && Vector2.Distance(mousePosition, _pressPosition) >= dragThresholdPixels;
                    if (dragging)
                        _targetYaw += (mousePosition.x - _lastMousePosition.x) * lookDegreesPerPixel;
                }

                _lastMousePosition = mousePosition;
                _haveLastMousePosition = true;
            }
            else
            {
                _havePress = false;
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
                _targetFocus += CameraFraming.PanDelta(
                    new Vector2(horizontal, vertical),
                    _targetYaw,
                    panMetersPerSecond * PixelartZoom.Current,
                    deltaTime);

                if (panRadiusMeters > 0f)
                {
                    _targetFocus = _homeFocus
                        + Vector3.ClampMagnitude(_targetFocus - _homeFocus, panRadiusMeters);
                }
            }

            float scroll = Input.mouseScrollDelta.y;
            if (Mathf.Abs(scroll) > 1e-4f)
                PixelartZoom.Scroll(scroll);
        }

        void Smooth(float deltaTime)
        {
            float t = CameraFeelRules.ApproachAlpha(smoothingPerSecond, deltaTime);
            _yaw = Mathf.Lerp(_yaw, _targetYaw, t);
            _focus = Vector3.Lerp(_focus, _targetFocus, t);
        }

        void ApplyPose()
        {
            Vector3 position = CameraFraming.ComputePosition(_focus, _yaw, _pitch, distance);
            Quaternion rotation = CameraFraming.ComputeRotationLooking((_focus - position).normalized, 0f);
            transform.SetPositionAndRotation(position, rotation);
        }
    }
}
