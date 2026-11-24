using PirateCrew.Rendering.Pixelart;
using UnityEngine;

namespace PirateCrew.EditorTools
{
    /// <summary>
    /// **游戏内像素化相机的装配口径**（Battle 与像素化试点场景共用，观感以 Battle 为准）。
    ///
    /// 【为什么要有这一份】像素密度、底色、墨线这些量是在 Battle 里调出来的。各场景的装配器
    /// 各写一份的后果是：同一个船员在 Battle 里 1 米约 36 艺术像素、在试点里约 19 像素——
    /// 描边的相对粗细、色带的切分全不是一回事，在试点里看着对的观感搬不进游戏。
    /// 口径只留这一份实现，Battle 装配器（<see cref="BattleSceneSetup"/>）与试点装配器
    /// （<see cref="PixelartPilotSetup"/>）都调它；两边场景里的序列化值由契约测试逐值比对
    /// （<c>PixelartSceneContractTests</c>）。
    ///
    /// 【主光 / 环境色不在这里】那两项的单一来源是 Battle 自己的那份：主光 = 
    /// <see cref="BattleSceneLighting.CreateDirectionalLight"/>，环境色 = 默认关卡实际下发的
    /// <c>AmbientDirector.ApplySkyLevelAmbient</c>（像素化 rig 读的是 <c>ambientLight × 强度</c>，
    /// 不是场景烘焙的三色）。试点装配器直接调同一对入口。
    /// </summary>
    public static class PixelartGameCamera
    {
        /// <summary>
        /// 3D 侧墨色：中性近黑 `#0D0D0F`。与 UI 令牌的 INK（`#120C14`，带一点紫）**故意不同**——
        /// 那个色在面板底色上稳，画在 3D 的蓝灰地面上会读成紫（创始人 2026-09-22 报的就是这个）。
        /// 值与 <see cref="PixelartCameraRig.inkColor"/> 的默认值同源，这里显式写一遍是为了
        /// "装配器写死、看得到"。
        /// </summary>
        public static readonly Color InkColor = new Color(0.050980f, 0.050980f, 0.058824f, 1f);

        /// <summary>
        /// 相机背景色 = 深钢蓝 `#356A95`（调试关出图里背景的实测值：海面替身 #2E5F84 受光后）。
        /// 像素管线清屏用的是主相机的 <c>backgroundColor</c>（天空盒进不了这条路径）——
        /// 镜头看空处时画面底色就是这一笔。
        ///
        /// 【必须 .linear】Cast 颜色目标是**线性** RT，清屏色按原始值写进去、末尾再做 linear→sRGB，
        /// 直接给 sRGB 值会被整体提亮一档（实测 #2E5F84→#76A4BE、旧值 #87B8E0→#C0DDF1，逐值吻合）。
        /// 预补偿后落地才是目标色；漏掉这一步就会"代码改了、颜色还是浅的"。
        /// </summary>
        public static readonly Color BackgroundColor =
            new Color(0x35 / 255f, 0x6A / 255f, 0x95 / 255f, 1f).linear;

        /// <summary>
        /// 把一台主相机接上像素化着色路径：rig 参数按游戏内口径写，并挂上内容转换器。
        /// 调用方负责先建好相机与主光、查好三个渲染器索引（装配器查出——**写死数字会在别的机器上错位**）。
        ///
        /// 【恒定距离（创始人 2026-10-07 裁决禁多镜头距离）】rig 按 <see cref="Battle.CameraFraming.WorldPerPixel"/>
        /// 自反推 ortho（<c>deriveOrthographicSize</c>），相机距离自此恒定——驱动只管位置/朝向，
        /// 取景/聚焦/全景一律不改距离；特写 = 大图裁切。
        /// 【像素档位】烘创始人习惯档（调试场同源）；进 Play 后由设置页的运行期真值接管，
        /// rig 换档时同比重写 <c>worldPerPixel</c>，可见米数不动、只变颗粒粗细。
        /// 【叠加渲染器】本路径放不下混合，少了它 FX / 接触阴影 / 弹道预览会**整类消失**。
        /// 【内容转换器】内容成型后按源材质取色，把还不在本路径上的不透明件就地换成本路径材质
        /// （幂等、低频补扫）。
        /// </summary>
        public static void ConfigureRig(
            PixelartCameraRig rig, Light sun, int castIndex, int screenIndex, int overlayIndex)
        {
            rig.pixelScale = PirateCrew.CharCamDebug.CharCamDebugController.DefaultPixelScale;
            rig.worldPerPixel = Battle.CameraFraming.WorldPerPixel;
            rig.deriveOrthographicSize = true;
            rig.castRendererIndex = castIndex;
            rig.screenRendererIndex = screenIndex;
            rig.overlayRendererIndex = overlayIndex;
            rig.sun = sun;
            rig.inkColor = InkColor;

            if (rig.GetComponent<PixelartContentConverter>() == null)
                rig.gameObject.AddComponent<PixelartContentConverter>();
        }

        /// <summary>
        /// 游戏内 1080p 下的可见世界高度（米）= 艺术画布高 × 米每像素。rig 以
        /// <c>deriveOrthographicSize</c> 按它反推正交 size，换像素档时同比重写
        /// <c>worldPerPixel</c>，所以这个数不随档位变。给"场地件必须落在默认取景内"这类装配断言用。
        /// </summary>
        public static float VisibleMetersAt1080p
        {
            get
            {
                int scale = PirateCrew.CharCamDebug.CharCamDebugController.DefaultPixelScale;
                return (float)PixelartCameraRig.ReferenceScreenHeight / scale * Battle.CameraFraming.WorldPerPixel;
            }
        }
    }
}
