using UnityEngine;

namespace CheckersBrawl.Battle
{
    /// <summary>
    /// 自由镜头拖拽手感的**单源常量**：战斗相机（<see cref="BattleInputReader"/> /
    /// <see cref="BattleCameraDriver"/>）与各调试场的镜头控制器共用，避免每处各写一份
    /// 灵敏度/阈值/速度后手感漂移。
    ///
    /// 【度/像素的口径】一律按**真实鼠标像素帧差**（<c>Input.mousePosition</c> 差值）计。
    /// 不要用 <c>Input.GetAxis("Mouse X")</c>——该轴在 InputManager 里 sensitivity = 0.1，
    /// 返回的是「像素 × 0.1」，直接乘 °/像素会让实际灵敏度缩水 10 倍。
    /// </summary>
    public static class CameraOrbitFeel
    {
        /// <summary>右键拖拽转方位的灵敏度（度/鼠标像素）。0.14 ⇒ 1920px 横扫约 269°，兼顾可控性与防晕眩。</summary>
        public const float LookDegreesPerPixel = 0.14f;

        /// <summary>拖拽判定阈值（像素）：右键按住位移超过它才算「拖拽转方位」，过滤轻触微晃。</summary>
        public const float DragThresholdPixels = 8f;

        /// <summary>键盘平移速度（米/秒，屏幕上的移动速度 = 本值 × 当前缩放倍数 × 视野倍率）。</summary>
        public const float PanMetersPerSecond = 10f;

        /// <summary>方位/焦点的指数平滑速度（1/s）：柔和阻尼滤除高频手抖，避免等距旋转发晕。</summary>
        public const float SmoothingPerSecond = 6.5f;

        /// <summary>最大旋转角速度（度/秒）：限制极速甩鼠标时的画面切向流速，防止视觉眩晕。</summary>
        public const float MaxOrbitDegreesPerSecond = 180f;

        /// <summary>单帧最大旋转增量（度）：防止低帧率卡顿帧后单帧大幅甩转。</summary>
        public const float MaxOrbitStepDegrees = 18f;

        /// <summary>
        /// 对单帧右键拖拽方位角增量施加防晕眩限幅：同时受最大角速度与单帧硬顶约束。
        /// </summary>
        public static float ClampOrbitYawDelta(float rawDeltaDegrees, float deltaTime)
        {
            if (float.IsNaN(rawDeltaDegrees) || float.IsInfinity(rawDeltaDegrees))
                return 0f;

            float maxStep = deltaTime > 0f
                ? Mathf.Min(MaxOrbitStepDegrees, MaxOrbitDegreesPerSecond * deltaTime)
                : MaxOrbitStepDegrees;
            return Mathf.Clamp(rawDeltaDegrees, -maxStep, maxStep);
        }
    }
}
