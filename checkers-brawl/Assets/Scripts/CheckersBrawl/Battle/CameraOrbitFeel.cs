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
        /// <summary>右键拖拽转方位的灵敏度（度/鼠标像素）。0.2 ⇒ 1920px 横扫约 384°。</summary>
        public const float LookDegreesPerPixel = 0.2f;

        /// <summary>拖拽判定阈值（像素）：右键按住位移超过它才算「拖拽转方位」，否则视为点按。</summary>
        public const float DragThresholdPixels = 6f;

        /// <summary>键盘平移速度（米/秒，屏幕上的移动速度 = 本值 × 当前缩放倍数）。</summary>
        public const float PanMetersPerSecond = 10f;

        /// <summary>方位/焦点的指数平滑速度（1/s）：与战斗驱动同一条手感曲线。</summary>
        public const float SmoothingPerSecond = 10f;
    }
}
