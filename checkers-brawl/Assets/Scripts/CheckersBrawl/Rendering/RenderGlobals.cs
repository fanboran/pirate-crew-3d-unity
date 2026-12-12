using CheckersBrawl.Rendering.Pixelart;
using UnityEngine;

namespace CheckersBrawl.Rendering
{
    /// <summary>
    /// **渲染名字契约的唯一字面量登记处**：shader 全局名 + 材质属性名 + shader 名 + 渲染器名。
    ///
    /// 【为什么集中在这里】这些名字全是字符串契约，拼错即**静默失效**：shader 读不到全局就退回
    /// 常量（环境变黑、云影消失），材质设到不存在的属性就无声丢弃，两边都不报错。纪律同
    /// EventBus 事件名：**只有这一处写字面量**，其余全部走常量。每个被 shader 消费的全局量
    /// 成对登记——<c>XxxName</c>（字面量）与 <c>XxxId</c>（<see cref="Shader.PropertyToID"/> 缓存）。
    ///
    /// 【这条渲染路径的形状】本仓只有一条渲染路径（PostLine，屏后描边线）：几何与着色都在
    /// 全分辨率正常跑（标准 URP 前向），后处理链把颜色**点采样**降到低分辨率画布
    /// （= 屏幕 ÷ 档位），在这一档上做屏幕空间描边（剪影 = 最近邻色压暗、棱线 = 方向对比度
    /// 提亮），合成后用 fwidth + smoothstep 锐利放大上屏。描边在画布上算，线宽恒等于 1 个
    /// 画布像素。本类登记这条链的全部名字：画布尺寸 / 采样档位 / 单元尺寸 / 主光 / 水位、
    /// 描边参数族、环境 / 云影 / 边缘光全局、物体 shader 的材质属性名，以及运行期相机装配注册表。
    ///
    /// 【别名为什么不另起全局】主光、画布尺寸、1 画布像素的世界尺寸、上采样 UV 补偿、采样档位
    /// 这些量 rig 与后处理链两侧都有人读。各起一套名字就会出现"同一个物理量两个全局"：一边推了
    /// 另一边没推、shader 读错一套都不报错。所以同一全局只有一个名字、一个字面量：
    /// <c>CanvasWidthId</c>/<c>CanvasHeightId</c> 只是 <c>RTWidthId</c>/<c>RTHeightId</c> 的别名。
    /// 【推送归属】rig 在场且渲染的就是它自己的相机时由 rig 单推（Update 每帧下发）；SceneView /
    /// 无 rig 镜头由后处理链兜底——兜底写的是同一组全局，不另起名字，也不在两侧各留一份推导。
    /// </summary>
    public static class RenderGlobals
    {
        // ==================== 渲染器资产 ====================

        /// <summary>渲染器资产所在目录（装配器创建，本路径专用）。</summary>
        public const string RendererFolder = "Assets/Settings/URP";

        /// <summary>屏后描边线（PostLine）渲染器资产的固定名。装配器按此名创建，rig 运行时按名解析索引。</summary>
        public const string PostLineRendererName = "PostLine_Renderer";

        // ==================== shader 名 ====================
        // 持有于 Resources/PixelartShaders/，文件名 = 内部名末段；取用一律走 PixelartShaders.Load。

        /// <summary>描边遮罩 shader（Pass2：剪影 + 棱线 → RGBA 遮罩，RGB = 线色，A = 强度）。</summary>
        public const string OutlineShaderName = "Hidden/CheckersBrawl/PostLineOutline";

        /// <summary>合成 shader（Pass3：<c>lerp(画布色, 遮罩色, 遮罩 alpha)</c>）。</summary>
        public const string CompositeShaderName = "Hidden/CheckersBrawl/PostLineComposite";

        /// <summary>锐利放大 shader（Pass4：fwidth + smoothstep 的"数学上平滑的锐利边"）。</summary>
        public const string SharpUpscaleShaderName = "Hidden/CheckersBrawl/PostLineSharpUpscale";

        /// <summary>物体全分辨率着色 shader（本路径的物体材质都用它；材质配方见
        /// <see cref="PixelartMaterialFactory"/>）。</summary>
        public const string ToonLitShaderName = "CheckersBrawl/PostLineToonLit";

        /// <summary>Pass1 降采样 shader（优先级像素块归属开关 + 与 Outline 共用的代表纹素判据）。</summary>
        public const string DownsampleShaderName = "Hidden/CheckersBrawl/PostLineDownsample";

        /// <summary>
        /// 晶体 shader（晶体岛原型的晶体件）：云海家族定色画法 + 面片色带/内透光/反光，
        /// 四 pass 齐全（含 DepthNormals 的编号通道），由 PostLine 链统一像素化与描边。
        /// </summary>
        public const string CrystalShaderName = "CheckersBrawl/PixelCrystal";

        /// <summary>宝石晶面棱线 shader（独立细带网格，unlit 低 alpha）。</summary>
        public const string GemSeamShaderName = "CheckersBrawl/PixelGemSeam";

        /// <summary>宝石外轮廓壳 shader（反向外扩壳，unlit 近黑）。</summary>
        public const string GemOutlineShaderName = "CheckersBrawl/PixelGemOutline";

        /// <summary>
        /// 金属 shader（参考库 Gold/Silver 的 Sloane 金属画法：金属高光 + 棱边 + 抖动）。
        /// 四 pass 齐全（含 DepthNormals 的编号通道）；现役金属材质 `_NoOutline=1` 不画线，
        /// 需要描边的材质（海报变体）把它设 0 即可。
        /// </summary>
        public const string MetalShaderName = "CheckersBrawl/PixelMetal";

        /// <summary>
        /// 半透明覆盖件 shader（弹道预览 / 选中框这类按艺术像素画线画框的件）：
        /// 标准前向透明、乘顶点色、可关深度测试（<c>_ZTest = 8</c> 表示纯覆盖）。
        /// 只带一个 Forward 通道，没有 DepthOnly / DepthNormals / ShadowCaster——覆盖层语义。
        /// </summary>
        public const string TransparentShaderName = "CheckersBrawl/PostLineTransparent";

        /// <summary>
        /// 像素核爆多簇火球 shader（4 档热力硬色带 + 像素网格式 4x4 Bayer 溶解 + 同步裁剪描边）：
        /// 走 ForwardLit + DepthOnly + DepthNormals 三 pass，供战斗爆炸火球集群使用。
        /// </summary>
        public const string ExplosionShaderName = "CheckersBrawl/PixelExplosionLit";

        // ==================== 画布 / 主光 / 水位全局 ====================

        /// <summary>主光方向（世界空间，**指向光源**；着色用 <c>saturate(dot(L, N))</c>）。</summary>
        public const string LightDirName = "_PixelartLightDirWS";
        public static readonly int LightDirId = Shader.PropertyToID(LightDirName);

        /// <summary>主光颜色（线性）。</summary>
        public const string LightColorName = "_PixelartLightColor";
        public static readonly int LightColorId = Shader.PropertyToID(LightColorName);

        /// <summary>1 **艺术**像素的世界尺寸（= 2×正交size ÷ 艺术画布高）。物体级吸附也用它。</summary>
        public const string UnitSizeName = "_PixelartUnitSize";
        public static readonly int UnitSizeId = Shader.PropertyToID(UnitSizeName);

        /// <summary>艺术画布宽（像素）。</summary>
        public const string RTWidthName = "_PixelartRTWidth";
        public static readonly int RTWidthId = Shader.PropertyToID(RTWidthName);

        /// <summary>艺术画布高（像素）。</summary>
        public const string RTHeightName = "_PixelartRTHeight";
        public static readonly int RTHeightId = Shader.PropertyToID(RTHeightName);

        /// <summary>一个艺术像素占几个细像素（= pixelScale；Bayer 抖动索引与上采样步长都读它）。</summary>
        public const string SamplingScaleName = "_PixelartSamplingScale";
        public static readonly int SamplingScaleId = Shader.PropertyToID(SamplingScaleName);

        /// <summary>运行时滚轮缩放倍数（1 = 基准画面；Pass4 采样前把屏幕 UV 裁到中央 1/z 子矩形）。</summary>
        public const string PixelartZoomName = "_PixelartZoom";
        public static readonly int PixelartZoomId = Shader.PropertyToID(PixelartZoomName);

        /// <summary>上屏 UV 补偿量（xy）——相机 snap 的第二步。</summary>
        public const string SnapOffsetUvName = "_PixelartSnapOffsetUv";
        public static readonly int SnapOffsetUvId = Shader.PropertyToID(SnapOffsetUvName);

        /// <summary>
        /// 水面的世界高度：云海家族的岛影探点沿光线把查点推到光线入水的那一点时用
        /// （<c>CloudSeaCommon.hlsl</c>），由 <c>CloudSeaWater</c> 下发。
        /// </summary>
        public const string WaterYName = "_PixelartWaterY";
        public static readonly int WaterYId = Shader.PropertyToID(WaterYName);

        // ==================== 描边参数族（材质属性；feature 每帧 SetFloat）====================
        // 【只有 9 个】参照库另有 _DepthDiffLow/High（算出后未被使用）与 _LineTint/_CreaseTint/
        // _FlipPalettes/_LineOverlay/_CreaseOverlay/_ConvexCutoff/_CreaseFeather/_ConcaveCutoff/
        // _ConcaveZCutoff（声明了但不参与计算）——全是死参数，按规格 §9 坑 11 一律不搬；
        // 参照的 _KernelRadius 也不搬：步长写死为 1 画布纹素（§9 坑 10，理由见 Outline shader 头注）。

        /// <summary>剪影线色压暗倍率：线色 = 最近邻像素色 × 本值（线自带物体固有色，不是固定墨色）。</summary>
        public const string LineDarkenName = "_LineDarken";
        public static readonly int LineDarkenId = Shader.PropertyToID(LineDarkenName);

        /// <summary>棱线提亮倍率：棱线色 = 中心像素色 × (1 + 本值)。</summary>
        public const string CreaseBrightenName = "_CreaseBrighten";
        public static readonly int CreaseBrightenId = Shader.PropertyToID(CreaseBrightenName);

        /// <summary>剪影线遮罩 alpha（合成时即混合因子）。</summary>
        public const string LineAlphaName = "_LineAlpha";
        public static readonly int LineAlphaId = Shader.PropertyToID(LineAlphaName);

        /// <summary>棱线遮罩 alpha 系数：最终 alpha = 棱线权重 × 本值。</summary>
        public const string CreaseAlphaName = "_CreaseAlpha";
        public static readonly int CreaseAlphaId = Shader.PropertyToID(CreaseAlphaName);

        /// <summary>剪影深度跳变阈值（**视图空间米**，正对相机时的基准值；与分辨率无关）。</summary>
        public const string ZDeltaCutoffName = "_ZDeltaCutoff";
        public static readonly int ZDeltaCutoffId = Shader.PropertyToID(ZDeltaCutoffName);

        /// <summary>掠射起点：中心法线的 <c>1 - 视图 z</c> 超过它才开始放大剪影阈值。</summary>
        public const string AngleZCutoffName = "_AngleZCutoff";
        public static readonly int AngleZCutoffId = Shader.PropertyToID(AngleZCutoffName);

        /// <summary>掠射面阈值放大倍数（防斜坡沿全长出剪影线）。</summary>
        public const string AngleZScaleName = "_AngleZScale";
        public static readonly int AngleZScaleId = Shader.PropertyToID(AngleZScaleName);

        /// <summary>棱线方向对比度 smoothstep 下限。</summary>
        public const string NormalSmoothLowName = "_NormalSmoothLow";
        public static readonly int NormalSmoothLowId = Shader.PropertyToID(NormalSmoothLowName);

        /// <summary>棱线方向对比度 smoothstep 上限。</summary>
        public const string NormalSmoothHighName = "_NormalSmoothHigh";
        public static readonly int NormalSmoothHighId = Shader.PropertyToID(NormalSmoothHighName);

        // ==================== PostLine 链内部全局 ====================

        /// <summary>像素块优先级归属开关（降采样与描边两趟共用同一全局，才会选中同一枚纹素）。</summary>
        public const string PriorityDownsampleName = "_PriorityDownsample";
        public static readonly int PriorityDownsampleId = Shader.PropertyToID(PriorityDownsampleName);

        /// <summary>物体感知开关（接触线 / 边缘光 / 棱线同物体判据；只有描边趟消费）。</summary>
        public const string ObjectAwareName = "_PostLineObjectAware";
        public static readonly int ObjectAwareId = Shader.PropertyToID(ObjectAwareName);

        /// <summary>边缘光开关（独立于物体感知；只有描边趟消费）。</summary>
        public const string RimLightSwitchName = "_PostLineRimLight";
        public static readonly int RimLightSwitchId = Shader.PropertyToID(RimLightSwitchName);

        /// <summary>棱线压暗量（遮罩材质属性；棱线模式 1 的线色 = 中心色 × (1 − 本值)）。</summary>
        public const string CreaseDarkenName = "_CreaseDarken";
        public static readonly int CreaseDarkenId = Shader.PropertyToID(CreaseDarkenName);

        /// <summary>蓝噪声阈值纹理（抖动用；Point + Repeat + sRGB 关 + 不压缩）。</summary>
        public const string BlueNoiseName = "_PixelartBlueNoise";
        public static readonly int BlueNoiseId = Shader.PropertyToID(BlueNoiseName);

        /// <summary>抖动阈值源（1 = 蓝噪声，0 = 4×4 Bayer；纹理缺失时下发 0 回退）。</summary>
        public const string DitherNoiseName = "_PixelartDitherNoise";
        public static readonly int DitherNoiseId = Shader.PropertyToID(DitherNoiseName);

        /// <summary>全分辨率源宽（源色、深度、法线、编号四张纹理同一尺寸；代表纹素→uv 用）。</summary>
        public const string SourceWidthName = "_PostLineSourceWidth";
        public static readonly int SourceWidthId = Shader.PropertyToID(SourceWidthName);

        /// <summary>全分辨率源高（同上）。</summary>
        public const string SourceHeightName = "_PostLineSourceHeight";
        public static readonly int SourceHeightId = Shader.PropertyToID(SourceHeightName);

        // ==================== 描边编号全局 ====================
        // 读取端是 PostLineOutlineCommon.hlsl 与 ToonLit 的 DepthNormals 通道；下发方是
        // OutlineIdRegistry。

        /// <summary>逐渲染器的编号码点（编号 − 127；shader 只做 <c>/ 127</c> 写进法线 alpha）。</summary>
        public const string OutlineIdName = "_OutlineId";
        public static readonly int OutlineIdId = Shader.PropertyToID(OutlineIdName);

        /// <summary>逐编号的像素块归属优先级 / 棱线模式 / 不描边标记（全局 Vector4 数组）。</summary>
        public const string OutlinePropsName = "_OutlineProps";
        public static readonly int OutlinePropsId = Shader.PropertyToID(OutlinePropsName);

        /// <summary>逐编号的边缘光色与强度（全局 Vector4 数组）。</summary>
        public const string OutlineRimName = "_OutlineRim";
        public static readonly int OutlineRimId = Shader.PropertyToID(OutlineRimName);

        // ==================== 纹理全局 ====================

        /// <summary>
        /// 描边遮罩（画布尺寸，Point）：Pass2 写、Pass3 读。经 <c>cmd.SetGlobalTexture</c> 注入——
        /// 两趟在同一个 <c>Execute</c> 里顺序录制，读必然晚于写（规格 §2.0 ⚠ 的 URP14 等价约束）。
        /// </summary>
        public const string OutlineTextureName = "_PostLineOutlineTexture";
        public static readonly int OutlineTextureId = Shader.PropertyToID(OutlineTextureName);

        // ==================== 环境 / 云影全局（参照库同名）====================
        // 参照库把这组量交给 DayNightCycleManager / CloudShadowManager 每帧 SetGlobal*；
        // 本仓固定光照，不搬昼夜系统，但**公式读的就是这些实名全局**，缺一个就静默退回常量。
        // 参照库实测（external/ref/unity-isometric-pixel-pipeline）：
        //   DayNightCycleManager.cs:131  SetGlobalColor(_GlobalAmbientColor)
        //   CloudShadowManager.cs:65-78  其余 10 个云影量

        /// <summary>
        /// 环境光（线性加数）。参照库 DayNightCycleManager 每帧下发；本仓由
        /// <see cref="PostLine.PostLineEnvironment"/> 每帧兜底。ToonLit 只认这个实名全局。
        /// </summary>
        public const string GlobalAmbientColorName = "_GlobalAmbientColor";
        public static readonly int GlobalAmbientColorId = Shader.PropertyToID(GlobalAmbientColorName);

        /// <summary>云噪声图（灰度，sRGB+Bilinear+Repeat）。</summary>
        public const string CloudNoiseName = "_CloudNoise";
        public static readonly int CloudNoiseId = Shader.PropertyToID(CloudNoiseName);

        /// <summary>噪声世界尺度（世界米 / 一次平铺；参照默认 50）。</summary>
        public const string CloudScaleName = "_CloudScale";
        public static readonly int CloudScaleId = Shader.PropertyToID(CloudScaleName);

        /// <summary>云层平面高度（世界 Y；参照默认 20）。</summary>
        public const string CloudWorldYName = "_CloudWorldY";
        public static readonly int CloudWorldYId = Shader.PropertyToID(CloudWorldYName);

        /// <summary>云层漂移速度（UV/秒；由下发方按天时长标定）。</summary>
        public const string CloudSpeedName = "_CloudSpeed";
        public static readonly int CloudSpeedId = Shader.PropertyToID(CloudSpeedName);

        /// <summary>云影对比度（参照默认 2；现行取值在 <c>PostLineEnvironment</c>，以它为准）。</summary>
        public const string CloudContrastName = "_CloudContrast";
        public static readonly int CloudContrastId = Shader.PropertyToID(CloudContrastName);

        /// <summary>云影阈值（参照默认 0.3；现行取值在 <c>PostLineEnvironment</c>，以它为准）。</summary>
        public const string CloudThresholdName = "_CloudThreshold";
        public static readonly int CloudThresholdId = Shader.PropertyToID(CloudThresholdName);

        /// <summary>云影漂移方向（xy；参照默认 (1,0)）。</summary>
        public const string CloudDirectionName = "_CloudDirection";
        public static readonly int CloudDirectionId = Shader.PropertyToID(CloudDirectionName);

        /// <summary>云影最暗处的亮度下限（参照默认 0.3；现行取值在 <c>PostLineEnvironment</c>，以它为准）。</summary>
        public const string CloudShadowMinName = "_CloudShadowMin";
        public static readonly int CloudShadowMinId = Shader.PropertyToID(CloudShadowMinName);

        /// <summary>两层噪声采样方向的散开角（度；参照默认 10）。</summary>
        public const string CloudDivergeAngleName = "_CloudDivergeAngle";
        public static readonly int CloudDivergeAngleId = Shader.PropertyToID(CloudDivergeAngleName);

        /// <summary>云影投影方向（世界空间，**指向云层**；参照默认 (0.2,-1,0.2) 归一化）。</summary>
        public const string CloudLightDirectionName = "_CloudLightDirection";
        public static readonly int CloudLightDirectionId = Shader.PropertyToID(CloudLightDirectionName);

        /// <summary>云影对比度幂次（参照默认 1）。</summary>
        public const string CloudPowerName = "_CloudPower";
        public static readonly int CloudPowerId = Shader.PropertyToID(CloudPowerName);

        // ==================== ToonLit 扩展着色全局（三段环境 / 掠射亮环 / 边缘光）====================
        // 同上面的纪律：shader 只认这些实名全局，缺一个就静默退化（三段全 0 回退
        // _GlobalAmbientColor、掠射环乘 0、边缘光循环 0 次），全部由
        // <see cref="PostLine.PostLineEnvironment"/> 每帧下发。

        /// <summary>环境三段之一：天色（线性；朝上的面权重最高）。</summary>
        public const string AmbientSkyName = "_PixelartAmbientSky";
        public static readonly int AmbientSkyId = Shader.PropertyToID(AmbientSkyName);

        /// <summary>环境三段之二：中间色（线性；水平面附近）。</summary>
        public const string AmbientEquatorName = "_PixelartAmbientEquator";
        public static readonly int AmbientEquatorId = Shader.PropertyToID(AmbientEquatorName);

        /// <summary>环境三段之三：地色（线性；朝下的面权重最高）。</summary>
        public const string AmbientGroundName = "_PixelartAmbientGround";
        public static readonly int AmbientGroundId = Shader.PropertyToID(AmbientGroundName);

        /// <summary>掠射亮环起点：1 - N·V 超过它才进最外圈亮环。</summary>
        public const string RingThresholdName = "_RingThreshold";
        public static readonly int RingThresholdId = Shader.PropertyToID(RingThresholdName);

        /// <summary>掠射亮环幅度。</summary>
        public const string RingStrengthName = "_RingStrength";
        public static readonly int RingStrengthId = Shader.PropertyToID(RingStrengthName);

        // 边缘光方向灯族：消费端是屏后描边趟（PostLineOutline.shader，按参照 RimLight.hlsl
        // 画在轮廓线内侧）——判据要看邻域，物体 shader 里做不了。
        /// <summary>边缘光方向灯数量（shader 循环上限取 min(本值, <see cref="RimLightCapacity"/>)）。</summary>
        public const string RimLightCountName = "_RimLightCount";
        public static readonly int RimLightCountId = Shader.PropertyToID(RimLightCountName);

        /// <summary>边缘光方向灯方向数组（xyz = 指向灯的方向，世界空间已归一；容量 = <see cref="RimLightCapacity"/>）。</summary>
        public const string RimLightDirsName = "_RimLightDirs";
        public static readonly int RimLightDirsId = Shader.PropertyToID(RimLightDirsName);

        /// <summary>边缘光方向灯颜色数组（线性；下标与 <see cref="RimLightDirsId"/> 对齐）。</summary>
        public const string RimLightColorsName = "_RimLightColors";
        public static readonly int RimLightColorsId = Shader.PropertyToID(RimLightColorsName);

        /// <summary>边缘光方向灯数组容量（shader 数组声明尺寸与下发数组长度都按它，两处一致勿单边改）。</summary>
        public const int RimLightCapacity = 8;

        // ==================== 共用契约全局的别名（见类注释）====================

        /// <summary>低分辨率画布宽（像素）。Outline / SharpUpscale 的纹素步长从它推。</summary>
        public static readonly int CanvasWidthId = RTWidthId;

        /// <summary>低分辨率画布高（像素）。</summary>
        public static readonly int CanvasHeightId = RTHeightId;

        // ==================== 运行期注册表 ====================

        /// <summary>
        /// 当前活跃的相机装配（同一时刻只允许一个：本路径是单场景单相机的试点形状，
        /// 多装配并存会互相覆盖 shader 全局——故后启用者接管、先启用者让位并在 OnDisable 时不回写）。
        /// </summary>
        public static PixelartCameraRig ActiveRig { get; internal set; }

        /// <summary>
        /// **PostLineToonLit（<see cref="ToonLitShaderName"/>）的现役材质属性名**。
        ///
        /// 全量照 <c>Resources/PixelartShaders/PostLineToonLit.shader</c> 的 Properties 块登记：
        /// 少一项 = 该属性在 C# 侧只能写裸字面量，拼错就静默丢弃。新增/删减材质属性时
        /// shader 与这里同步改（守护测试 <c>RenderGlobalsContractTests</c> 会按
        /// <see cref="Shader.HasProperty"/> 逐个验）。
        ///
        /// 不属于现役契约的留档属性（<c>_MainLightLevel</c> 等）不要往这里加。
        /// </summary>
        public static class MaterialProps
        {
            // ---- 底色 / 影调乘色 ----

            /// <summary>固有色（无贴图，纯色）。</summary>
            public const string BaseColor = "_BaseColor";

            /// <summary>影调乘色的高光色。</summary>
            public const string HighlightColor = "_HighlightColor";

            /// <summary>影调乘色的阴影色。</summary>
            public const string ShadowColor = "_ShadowColor";

            /// <summary>使用影调乘色（0 = 光色直乘分支）。</summary>
            public const string UseToneColors = "_UseToneColors";

            // ---- 色带 ----

            /// <summary>色带档数。</summary>
            public const string Cuts = "_Cuts";

            /// <summary>光照斜率。</summary>
            public const string Steepness = "_Steepness";

            /// <summary>半兰伯特偏移。</summary>
            public const string Wrap = "_Wrap";

            /// <summary>色带边界平滑带（占一档的比例；0 = 硬边）。</summary>
            public const string ThresholdGradientSize = "_ThresholdGradientSize";

            // ---- 抖动 ----

            /// <summary>Bayer 抖动开关。</summary>
            public const string UseDither = "_UseDither";

            /// <summary>抖动强度（1 = 满幅 ±0.5 个档间距）。</summary>
            public const string DitherStrength = "_DitherStrength";

            // ---- 噪声斑块层 1 ----

            /// <summary>斑块色 2。</summary>
            public const string Color2 = "_Color2";

            /// <summary>斑块噪声 2（灰度；须 sRGB+Repeat 导入）。</summary>
            public const string Noise2 = "_Noise2";

            /// <summary>噪声 2 世界尺度。</summary>
            public const string Noise2Scale = "_Noise2Scale";

            /// <summary>噪声 2 阈值（线性域）。</summary>
            public const string Noise2Threshold = "_Noise2Threshold";

            // ---- 噪声斑块层 2 ----

            /// <summary>斑块色 3（后判优先，覆盖色 2）。</summary>
            public const string Color3 = "_Color3";

            /// <summary>斑块噪声 3（灰度；须 sRGB+Repeat 导入）。</summary>
            public const string Noise3 = "_Noise3";

            /// <summary>噪声 3 世界尺度。</summary>
            public const string Noise3Scale = "_Noise3Scale";

            /// <summary>噪声 3 阈值（线性域）。</summary>
            public const string Noise3Threshold = "_Noise3Threshold";

            // ---- 表面 ----

            /// <summary>高光大小（指数 = exp2(5×本值+1)）。</summary>
            public const string Smoothness = "_Smoothness";

            /// <summary>金属度（漫反射压低、高光取固有色）。</summary>
            public const string Metallic = "_Metallic";

            /// <summary>向光面高光衰减（0 = 不衰减，1 = 正面全灭）。</summary>
            public const string SpecFacingFalloff = "_SpecFacingFalloff";

            /// <summary>边缘光色（A = 强度，0 = 关；屏后描边趟画在轮廓线内侧）。</summary>
            public const string RimLightColor = "_RimLightColor";

            // ---- 描边 ----

            /// <summary>像素块归属优先级（描边用）。</summary>
            public const string OutlinePriority = "_OutlinePriority";

            /// <summary>棱线模式（0 关 / 1 压暗 / 2 提亮 / 3 按底色明暗自动）。</summary>
            public const string CreaseMode = "_CreaseMode";

            /// <summary>不描边（1 = 本材质物体跳过描边）。</summary>
            public const string NoOutline = "_NoOutline";
        }
    }
}
