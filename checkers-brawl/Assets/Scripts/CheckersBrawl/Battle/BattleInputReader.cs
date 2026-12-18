using UnityEngine;

namespace CheckersBrawl.Battle
{
    /// <summary>
    /// 战斗玩家输入的一次采样（纯数据意图帧）。<see cref="BattleInputReader"/> 只读 legacy Input、
    /// 只产出本结构；**战斗键位唯一采样点**（Esc 除外——由 Core/EscapeRouter 统一采样与仲裁，
    /// 见交互操作契约 §C）——交互控制器消费它驱动状态机，相机驱动经控制器的
    /// <c>LastIntent</c> 拉取（交互操作契约不变量 3：禁止绕过采样点直读 Input）。
    ///
    /// 【键位语义】每个键在每个交互状态下的含义由交互操作契约 §B 唯一裁决；本结构只承载
    /// 「原始意图」（按住/边沿/增量），不预设任何状态语义。
    /// </summary>
    public struct BattleIntentFrame
    {
        // ---- 相机意图（自由镜头/环绕共用通道，解释权归相机驱动按模式分派）----

        /// <summary>拖拽方位增量（度）= 真实鼠标像素帧差 × <see cref="CameraOrbitFeel.LookDegreesPerPixel"/>。
        /// **俯仰不参与**——俯角恒 30°（创始人裁决：拖动旋转俯仰角不变）。</summary>
        public float LookYawDelta;

        /// <summary>拖拽已超过阈值（右键按住且位移 &gt; 阈值——区分"点右键"与"拖拽转方位"）。</summary>
        public bool OrbitDragHeld;

        /// <summary>键盘平移（前/后）：W / ↑ = +1，S / ↓ = −1。只采样原始意图，
        /// 状态语义由相机驱动按 <see cref="InteractionRules.CameraPanAllowed"/> 解释。</summary>
        public float PanVertical;

        /// <summary>键盘平移（左/右）：D / → = +1，A / ← = −1。</summary>
        public float PanHorizontal;

        /// <summary>仅方向键平移（前/后）：↑ = +1，↓ = −1；拖拽瞄准 WASD 占用期间仍可用方向键移镜。</summary>
        public float ArrowPanVertical;

        /// <summary>仅方向键平移（左/右）：→ = +1，← = −1。</summary>
        public float ArrowPanHorizontal;

        /// <summary>滚轮增量（格数，向上滚 = +1）。只采样原始意图，
        /// 状态语义由相机驱动按 <see cref="InteractionRules.CameraZoomAllowed"/> 解释。</summary>
        public float ZoomDelta;

        /// <summary>中键拖动的本帧鼠标像素差（px）。只采样原始意图；相机驱动按
        /// <see cref="InteractionRules.CameraPanAllowed"/> 把它换成地面平移。</summary>
        public Vector2 MiddlePanDelta;

        /// <summary>中键是否按住（持续态）。</summary>
        public bool MiddleDragHeld;

        // ---- 交互意图 ----

        /// <summary>左键按下（边沿）。UI 悬停判定在消费方（控制器）做。</summary>
        public bool PrimaryPressed;

        /// <summary>左键按住（持续态，非边沿）。相机驱动用它抑制瞄准期间的震屏
        ///（瞄准输入按住时相机基向量必须稳定）。</summary>
        public bool PrimaryHeld;

        /// <summary>左键松开。飘伞只把执行态内的一次独立短点按当作收伞。</summary>
        public bool PrimaryReleased;

        /// <summary>鼠标指针的屏幕坐标（px，原点左下）。点选/悬停拾取经它取指针位置，
        /// 消费方不得直读 <c>Input.mousePosition</c>（唯一采样点契约）。</summary>
        public Vector2 PointerScreenPosition;

        /// <summary>确认（回车，边沿）。</summary>
        public bool ConfirmPressed;

        /// <summary>对局内切换落点/角度力度瞄准（Q，边沿）。</summary>
        public bool AimModeTogglePressed;

        /// <summary>暂停（P，边沿；全局键，决议见交互操作契约 §B B13）。</summary>
        public bool PausePressed;

        /// <summary>远景切换（V，边沿；非执行中全局可用）。</summary>
        public bool OverviewTogglePressed;

        // 【Tab 无采样】禁多镜头距离（docs/设计/操作与交互.md §恒定取景）：Tab 无相机职责，
        // 意图帧不承载取景换档。

        // ---- 标准投掷模组参数意图（-1/0/+1；只该操作中态消费）----

        /// <summary>方向角输入：A=-1（逆时针）/ D=+1（顺时针）。</summary>
        public int ThrowYawInput;

        /// <summary>仰角输入：S=-1（降）/ W=+1（升）。</summary>
        public int ThrowElevationInput;

        /// <summary>力度输入：Shift=-1（降）/ Space=+1（升）。</summary>
        public int ThrowPowerInput;
    }

    /// <summary>
    /// 战斗输入读取器：**拉模型**——由 <see cref="BattleInteractionController"/> 在自己的 Update 里
    /// 调用 <see cref="Sample"/>（不用 MonoBehaviour.Update，消费顺序确定、无双 Update 帧序抖动）。
    ///
    /// 【规格出处】docs/技术/交互操作契约.md §B（键位表）；灵敏度 = <see cref="CameraOrbitFeel"/>（单源常量）。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BattleInputReader : MonoBehaviour
    {
        [Tooltip("拖拽转方位的灵敏度（度/鼠标像素），自由/环绕两态共用。")]
        [SerializeField] float lookDegreesPerPixel = CameraOrbitFeel.LookDegreesPerPixel;

        [Tooltip("拖拽阈值（px）：右键按住位移超过它才算拖拽（区分点按）。")]
        [SerializeField] float orbitDragThresholdPixels = CameraOrbitFeel.DragThresholdPixels;

        Vector2 _rightPressPosition;
        bool _haveRightPress;
        Vector2 _lastMousePosition;
        bool _haveLastMousePosition;
        Vector2 _lastMiddleMousePosition;
        bool _haveLastMiddleMousePosition;

        /// <summary>采样一次输入，产出意图帧。</summary>
        public BattleIntentFrame Sample()
        {
            var frame = new BattleIntentFrame();

            Vector2 mousePosition = Input.mousePosition;
            bool lookHeld = Input.GetMouseButton(1);
            if (lookHeld)
            {
                if (Input.GetMouseButtonDown(1))
                {
                    _rightPressPosition = mousePosition;
                    _haveRightPress = true;
                    _lastMousePosition = mousePosition;
                    _haveLastMousePosition = true;
                }

                // 用真实像素帧差，不用 GetAxis("Mouse X")——后者被 InputManager 的
                // sensitivity(0.1) 折算过，直接当像素乘 °/像素会让灵敏度缩水 10 倍。
                if (_haveLastMousePosition)
                    frame.LookYawDelta = (mousePosition.x - _lastMousePosition.x) * lookDegreesPerPixel;

                _lastMousePosition = mousePosition;
                _haveLastMousePosition = true;

                frame.OrbitDragHeld = _haveRightPress
                    && Vector2.Distance(mousePosition, _rightPressPosition) >= orbitDragThresholdPixels;
            }
            else
            {
                _haveRightPress = false;
                _haveLastMousePosition = false;
            }

            // 中键拖动平移：与右键环绕独立采样，可以同时按住（先转方位再拖也不算冲突）。
            if (Input.GetMouseButton(2))
            {
                if (Input.GetMouseButtonDown(2) || !_haveLastMiddleMousePosition)
                    _lastMiddleMousePosition = mousePosition;

                frame.MiddlePanDelta = mousePosition - _lastMiddleMousePosition;
                frame.MiddleDragHeld = true;
                _lastMiddleMousePosition = mousePosition;
                _haveLastMiddleMousePosition = true;
            }
            else
            {
                _haveLastMiddleMousePosition = false;
            }

            frame.PrimaryPressed = Input.GetMouseButtonDown(0);
            frame.PrimaryHeld = Input.GetMouseButton(0);
            frame.PrimaryReleased = Input.GetMouseButtonUp(0);
            frame.PointerScreenPosition = Input.mousePosition;
            frame.ConfirmPressed = Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter);
            frame.AimModeTogglePressed = Input.GetKeyDown(KeyCode.Q);
            frame.PausePressed = Input.GetKeyDown(KeyCode.P);
            frame.OverviewTogglePressed = Input.GetKeyDown(KeyCode.V);

            frame.ArrowPanVertical =
                (Input.GetKey(KeyCode.UpArrow) ? 1f : 0f)
                - (Input.GetKey(KeyCode.DownArrow) ? 1f : 0f);
            frame.ArrowPanHorizontal =
                (Input.GetKey(KeyCode.RightArrow) ? 1f : 0f)
                - (Input.GetKey(KeyCode.LeftArrow) ? 1f : 0f);

            frame.PanVertical =
                (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow) ? 1f : 0f)
                - (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow) ? 1f : 0f);
            frame.PanHorizontal =
                (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow) ? 1f : 0f)
                - (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow) ? 1f : 0f);
            frame.ZoomDelta = Input.mouseScrollDelta.y;

            frame.ThrowYawInput =
                (Input.GetKey(KeyCode.D) ? 1 : 0) - (Input.GetKey(KeyCode.A) ? 1 : 0);
            frame.ThrowElevationInput =
                (Input.GetKey(KeyCode.W) ? 1 : 0) - (Input.GetKey(KeyCode.S) ? 1 : 0);
            frame.ThrowPowerInput =
                (Input.GetKey(KeyCode.Space) ? 1 : 0)
                - (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift) ? 1 : 0);

            return frame;
        }
    }
}
