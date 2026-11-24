using UnityEngine;

namespace PirateCrew.Rendering.Pixelart
{
    /// <summary>
    /// **像素化试点场景**的场景名与取景口径（唯一来源）。
    ///
    /// 【为什么单独一个类】这些量同时被三方读：编辑器侧的装配器（`PixelartPilotSetup` 造场景）、
    /// 运行时的出图脚本（`PlayerArtCapture` 摆机位）与判据脚本（`judge_pixelart_pilot.py` 算期望值）。
    /// 各写一份的后果实测过——装配器写 35.264°、出图脚本写 30°，于是"30° 那张对照图"根本不是
    /// 同一个场景的机位，比对结论全是错的。**凡是跨"编辑器装配 / 运行时采集 / 判据"的常量都放这里。**
    ///
    /// 【像素口径：锁"放大倍数"，不锁"画布高度"】见 <see cref="PixelScale"/> 的注释——
    /// 锁画布高度只在屏幕高是它的整数倍时成立，非整数放大就是"全屏像素不齐、放大看却正常"。
    ///
    /// 【俯角 30° 是裁决结果】地面轴的屏幕斜率 = sinθ：30° 恰为 0.5 = 横移 2 像素 / 下降 1 像素，
    /// 栅格化出的像素阶梯才是手绘像素等距那种**规则网格**；真等距 35.264°（= 等分 (1,1,1)/√3）
    /// 的斜率是 0.5773，与像素网格无整数比 ⇒ 阶梯长度逐段变化。
    ///
    /// 【这里的档位与机位梯子是"出图口径"，不是场景的默认观感】场景打开/进 Play 的默认观感
    /// （像素密度、底色、光）跟随游戏内 Battle 的口径，落在编辑器侧的装配器
    /// （`PixelartGameCamera` / `BattleSceneLighting`），本类的 <see cref="PixelScale"/> 与
    /// 宽/中/近三档只供出图脚本摆评审机位、判据脚本算期望块边长。
    /// </summary>
    public static class PixelartPilotScene
    {
        /// <summary>场景名（Build Settings 里的名字，也是装配器保存的资产名）。</summary>
        public const string SceneName = "PixelartPilot";

        /// <summary>
        /// **像素化档位 = 一个艺术像素占几个屏幕像素（锁死的整数放大倍数）**。
        ///
        /// 当前值 **2**：1920×1080 → 960×540。常见分辨率下非整数倍（如 2560×1440）
        /// 会"像素不齐"（块边长混排），所以这个数一旦定下就不要按分辨率去改它。
        ///
        /// 【沿革】2026-09-22 裁决全局锁 3×（640×360）；2026-09-24 深夜低清画布栈切换
        /// 改为 2×。`PixelSkin.Unit` 与 `BeveledPixelSpriteBuilder` 的 u 对齐判据与本值
        /// 保持一致（三处现值均为 2）。
        /// </summary>
        public const int PixelScale = 2;   // 与 PixelScaleStore.ScaleDefault 同源(2×+拉远超采样口径)

        /// <summary>
        /// 参考画布高（1080p ÷ 2 = 540 艺术像素）。**只用于把"看得见多少米"换算成
        /// "每艺术像素多少米"**——真实画布尺寸由屏幕和 <see cref="PixelScale"/> 反推。
        /// </summary>
        public const int ReferenceRenderHeight = 540;

        /// <summary>俯角（度）。30° = 规则像素阶梯（2 像素横移 / 1 像素下降）。</summary>
        public const float PitchDegrees = 30f;

        /// <summary>方位角（度）：固定 45°，只有它给出对称菱形。</summary>
        public const float AzimuthDegrees = 45f;

        /// <summary>机位到构图中心的距离（正交相机下只影响裁剪，不影响观感）。</summary>
        public const float CameraDistance = 60f;

        /// <summary>构图中心：一级台阶的腰高（0.25m）。按它取景时，18m 的台体在游戏内默认取景里
        /// 上下居中（上下各留约 6% 画面）；对着地面会把台体压到画面下沿、底角贴边。</summary>
        public static readonly Vector3 Target = new Vector3(0f, 0.25f, 0f);

        // ---------------- 机位梯子（按"可见多少米高"给，与分辨率解耦）----------------
        // 一个艺术像素的世界尺寸 = 可见高度 × 档位 ÷ 1080（= 可见高度 ÷ 参考画布高；
        // 1080p·2× 下参考画布高 540）。**可见米数是美术锚、不随 PixelScale 变**：
        // 5×→3× 时取景不动、只是颗粒变细（换算式见 PixelartCameraRig.WorldPerPixelFor，
        // wpp 内嵌档数是取景与档位解耦的一半）；而屏幕分辨率越高、艺术像素越多 ⇒
        // 可见范围越大（1080p 看 28m、1440p 看 37m）。

        /// <summary>宽机位：可见 28m 高（1080p 下正交 size 14）——评审取景，出图脚本摆机位用。</summary>
        public const float WideVisibleMeters = 28f;

        /// <summary>中机位：可见 18m 高（正交 size 9）。</summary>
        public const float MidVisibleMeters = 18f;

        /// <summary>近机位：可见 8m 高（正交 size 4），用来看角色与描边的细节。</summary>
        public const float CloseVisibleMeters = 8f;

        /// <summary>
        /// 把"可见多少米高"换算成一个艺术像素的世界尺寸（米），按本场景锁定的
        /// <see cref="PixelScale"/>（2×）档：口径 = 可见米数 × 档位 ÷ 1080
        /// （<see cref="PixelartCameraRig.WorldPerPixelFor"/> 同源）。**别写成裸的「÷540」**——
        /// 那会把档数焊死在分母里，将来改档必漂（审计 R2 的另一半）；参考画布高
        /// <see cref="ReferenceRenderHeight"/>（540）只是 1080p·2× 下这条式的等价读法。
        /// </summary>
        public static float WorldPerPixel(float visibleMeters)
        {
            return WorldPerPixel(visibleMeters, PixelScale);
        }

        /// <summary>按显式档位换算（口径同 <see cref="PixelartCameraRig.WorldPerPixelFor"/>；
        /// 跑非 2× 档的场景/脚本用这个口，别拿 1 参版硬算）。</summary>
        public static float WorldPerPixel(float visibleMeters, int pixelScale)
        {
            return PixelartCameraRig.WorldPerPixelFor(visibleMeters, pixelScale);
        }

        /// <summary>
        /// 相机相对构图中心的方向（单位向量）：俯角 θ、方位 φ 时 =
        /// <c>(cosθ·sinφ, sinθ, cosθ·cosφ)</c>（θ=30°、φ=45° ⇒ (0.6124, 0.5, 0.6124)）。
        /// 装配器与出图脚本共用它，保证"俯角"两边是同一个定义。
        /// </summary>
        public static Vector3 CameraDirection(float pitchDegrees, float azimuthDegrees)
        {
            float pitch = pitchDegrees * Mathf.Deg2Rad;
            float azim = azimuthDegrees * Mathf.Deg2Rad;
            return new Vector3(
                Mathf.Cos(pitch) * Mathf.Sin(azim),
                Mathf.Sin(pitch),
                Mathf.Cos(pitch) * Mathf.Cos(azim));
        }
    }
}
