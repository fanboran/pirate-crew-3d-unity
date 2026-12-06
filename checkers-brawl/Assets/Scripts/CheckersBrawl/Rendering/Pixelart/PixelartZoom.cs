using UnityEngine;

namespace CheckersBrawl.Rendering.Pixelart
{
    /// <summary>
    /// **运行时滚轮缩放**的唯一状态（纯静态、无 GameObject）：目标倍数 + 指数平滑的现实倍数。
    ///
    /// 【归属】本类只存数字：滚轮把 <see cref="Target"/> 乘步进，<see cref="PixelartCameraRig"/>
    /// 每帧调 <see cref="Update"/> 并把 <see cref="Current"/> 作为 shader 全局下发；相机正交、
    /// 画布尺寸与每艺术像素米数都不变——缩放是 2× 画面上的裁切放大
    /// （<see cref="PixelScaleContract.ZoomToView"/> 的同一套数学）。
    ///
    /// 【生命周期】场景加载（rig OnEnable）与对局开始（BattleStarted）各 <see cref="Reset"/>
    /// 一次；缩放状态不进存档，每局从 1 开始。出图路径用 <see cref="SetImmediate"/> 跳过平滑。
    /// </summary>
    public static class PixelartZoom
    {
        /// <summary>目标倍数（滚轮写它；域 [1, <see cref="PixelScaleContract.MaxZoom"/>]）。</summary>
        public static float Target = PixelScaleContract.CropZoomMin;

        /// <summary>平滑后的现实倍数（shader 与键盘平移速度读它）。</summary>
        public static float Current = PixelScaleContract.CropZoomMin;

        /// <summary>指数平滑一步（时间常数 <see cref="PixelScaleContract.ZoomSmoothingSeconds"/>）。</summary>
        public static void Update(float deltaTime)
        {
            Target = PixelScaleContract.ClampZoom(Target);
            Current = PixelScaleContract.ZoomTowards(Current, Target, deltaTime);
            if (Mathf.Abs(Current - Target) < 1e-4f)
                Current = Target;
        }

        /// <summary>滚轮一格的缩放：目标倍数乘 <see cref="PixelScaleContract.ZoomStep"/> 的格数次方并钳域。
        /// 战斗相机与调试场自由镜头共用这一条口径。</summary>
        public static void Scroll(float steps)
        {
            if (Mathf.Abs(steps) < 1e-4f)
                return;
            Target = PixelScaleContract.ClampZoom(
                Target * Mathf.Pow(PixelScaleContract.ZoomStep, steps));
        }

        /// <summary>回基准画面（z = 1）。</summary>
        public static void Reset()
        {
            Target = PixelScaleContract.CropZoomMin;
            Current = PixelScaleContract.CropZoomMin;
        }

        /// <summary>【出图专用】直接落到指定倍数（目标与现实同值，不走平滑）。</summary>
        public static void SetImmediate(float zoom)
        {
            float z = PixelScaleContract.ClampZoom(zoom);
            Target = z;
            Current = z;
        }
    }
}
