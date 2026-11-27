using UnityEngine;

namespace PirateCrew.Rendering.Pixelart
{
    /// <summary>
    /// **像素化物体材质的唯一配方**（运行时版）：本路径所有"该长什么样"的逐物体参数都在这里，
    /// 编辑器侧的装配器（<c>PixelartStageKit.EnsureMaterial</c>）与运行期创建材质的各处
    /// （站面 / 海面 / 弹体兜底 / 内容转换器）**都调它**——参数各写一份的后果本仓踩过：
    /// 场景里是一套色带档数、运行期造的是另一套，出图与实机观感对不上还查不出来。
    ///
    /// 【为什么放在运行时程序集】游戏本体在**运行期**造材质（
    /// `OceanRig` 的海面、弹体兜底），编辑器的 SDK 在那里用不了；编辑器侧反过来可以引用运行时，
    /// 于是配方落在这一侧，两边共用。
    ///
    /// 【着色数学不在这里】色带/描边/调色板全在走 shader 全局的那几趟里（见 <see cref="PixelartCameraRig"/>
    /// 每帧下发的光照与尺寸全局）；本类只写"这个物体该长什么样"。
    ///
    /// 【抖动图案为什么要外部传】`_DitherPattern` 是工程内的 png（`Assets/Pixelart/Textures/Dither`），
    /// 运行期没有按路径加载的入口，也没有 `Resources` 副本，本类 <c>Create</c> 挂不上它。
    /// 运行期要抖动靠**继承**：`PixelartContentConverter.InheritPerMaterialTuning` 派生时从源材质
    /// （编辑器装配、图案已挂）拷贝图案与档数——不继承则抖动项退化成硬边色带，战斗场景与
    /// 试点场景观感分裂（2026-10-06 修复）；编辑器侧直接装配的材质由装配路径自行挂上。
    /// </summary>
    public static class PixelartMaterialFactory
    {
        // ------------------------------------------------------------------
        // 共用配色（游戏本体与试点场景同一份）
        // ------------------------------------------------------------------

        /// <summary>
        /// 站面三档的顶面主色（旧海图 Terrain 材质口径，
        /// 逐值来自 GDD §10.4 中档）。运行期站面材质与试点场景的显式映射表共用这一组，
        /// 站面在"游戏本体"与"观感图"里才是同一个色。
        /// </summary>
        public static readonly Color StandSand = Hex("C4A76A");
        /// <summary>站面中档（草）。</summary>
        public static readonly Color StandGrass = Hex("4A8C4A");
        /// <summary>站面高档（岩）。</summary>
        public static readonly Color StandRock = Hex("8C7B6A");

        /// <summary>
        /// 海面色（2 档、不出描边）。**与海图试点场景的替身海面同值**——本路径的 G-buffer 没有混合，
        /// 半透明活水面（`PirateCrew/Ocean`）进不来，海面一律是"平色 + 色带"的这一档；
        /// 3D 波浪观感留给"像素海面方案"那条待定项（色带波纹 + 量化泡沫 + 岸线带）。
        /// </summary>
        public static readonly Color Sea = Hex("2E5F84");

        /// <summary>海面的色带档数（与试点替身一致：2 档足够读出水天分界，不会把平色打成条纹）。</summary>
        public const float SeaBandCount = 2f;

        // ------------------------------------------------------------------
        // 配方
        // ------------------------------------------------------------------

        /// <summary>
        /// 色带档数默认值 = **4**（创始人 2026-09-29 裁决，由调试场定档带入正式装配；前值 3）。
        /// 大平面的刻意降档（地面 2 档 / 海面 2 档）由装配器显式传参覆盖，不受本默认影响。
        /// </summary>
        public const float DefaultBandCount = 4f;

        /// <summary>
        /// 抖动默认 = **Bayer 4×4、幅度 0.008**（创始人 2026-11-26 定值）。幅度单位是
        /// 「强度 1 = ±0.5 个量化边界间距」：实际施加量 = 强度 × 0.5 / 档数（见
        /// `PixelartShading.shader` 的 DiffuseShading 与 `PostLineToonLit.shader` 的抖动趟），
        /// 默认幅度只打散色带边界、远不到翻档量级。逐关 / 逐材质要更强的抖动走参数覆盖
        /// （面板 / 装配器显式传参），不动全仓默认。
        /// </summary>
        public const float DefaultDitherStrength = 0.008f;

        /// <summary>
        /// 法线边加成档（**负 = 压暗**）。口径照参考库的 `_EdgeLevel` 默认值与演示非金属件 = -1：
        /// 面转折处**压暗一档**成内墨线（v3 的 `DiffuseShading` 里这一项就是 `ndotl += singleLevel * 本值`，
        /// 负值即减一档）。
        /// ⚠ shader 属性必须声明成 `Range(-1, 1)`——`Range(0, 1)` 会把 -1 夹成 0，本项静默失效。
        /// </summary>
        public const float NormalEdgeLevel = -1f;

        /// <summary>
        /// 法线边阈值（连通域 `Result.b` = 单元内最大法线差 = 两个单位法线之差的模长，值域 0..2）。
        /// 口径照参考库默认值与演示非金属件 = 1.0：`diff > 1.0` ⇔ 面夹角 &gt; 60°，
        /// 于是内墨线只在**硬转折**上出现（参考库演示里这一项对多数材质等同关闭）。
        /// </summary>
        public const float NormalEdgeThreshold = 1f;

        /// <summary>
        /// 描边线宽默认值（**艺术像素**，1 = 1 个艺术像素 = 屏幕上的 `pixelScale` 像素）。
        /// 【为什么不是旧链的 2px】旧链"全分辨率渲染 → 3× 点降采"会把 1px 线欠采掉才需要 2；
        /// 本路径几何直接渲进低分辨率域，1 是实打实可见的（渲染篇 §5）。
        /// </summary>
        public const float DefaultOutlinePixels = 1f;

        // ---- 描边扩展属性默认（存量材质同步工具与运行时换装器同源）----
        // shader 自带的默认值只管"不带这些属性的材质"；材质一旦显式带值就以材质为准，
        // 所以默认值记在这里、由工具/换装器写进材质，不在两处各抄一份数字。

        /// <summary>
        /// 边缘光默认 = 白 × 强度 0.5。shader 自带的默认强度是 0（关）——运行时现做的材质
        /// 不显式写这一项就吃不到边缘光。
        /// </summary>
        public static readonly Color DefaultRimLight = new Color(1f, 1f, 1f, 0.5f);

        /// <summary>像素块归属：大面积表面让位（k×k 块里有别的物体就归别人）。</summary>
        public const float OutlinePriorityGround = 64f;

        /// <summary>像素块归属：道具等普通物体。</summary>
        public const float OutlinePriorityDefault = 128f;

        /// <summary>像素块归属：细小物体（少半个画布像素就认不出的那种）。</summary>
        public const float OutlinePrioritySmall = 192f;

        // ---- 棱线模式（材质 _CreaseMode；屏后描边趟按它定线色）----
        /// <summary>不出棱线。</summary>
        public const float CreaseModeOff = 0f;
        /// <summary>线色 = 中心色 × (1 − 压暗量)。</summary>
        public const float CreaseModeDarken = 1f;
        /// <summary>线色 = 中心色 × (1 + 提亮量)。</summary>
        public const float CreaseModeBrighten = 2f;
        /// <summary>按底色明暗自动（shader 默认）：亮色材质提亮、暗色材质压暗，见 <see cref="CreaseModeFor"/>。</summary>
        public const float CreaseModeAuto = 3f;

        /// <summary>棱线自动分档的亮度分界：底色亮度（sRGB 分量按 Rec.709 加权）不低于它算亮色材质。</summary>
        public const float CreaseBrightLuma = 0.5f;

        /// <summary>
        /// 棱线自动分档（创始人 2026-11-27 定）：亮色材质提亮、暗色材质压暗——亮面上压暗的线
        /// 读作污渍，暗面上提亮的线读作划痕，各取读得顺的那一种。按材质底色判，不按屏幕上的
        /// 明暗判（白 cloud 的背光面是暗的，它的棱线仍该是提亮的）。
        /// </summary>
        public static float CreaseModeFor(Color baseColor)
        {
            float luma = 0.2126f * baseColor.r + 0.7152f * baseColor.g + 0.1142f * baseColor.b;
            return luma >= CreaseBrightLuma ? CreaseModeBrighten : CreaseModeDarken;
        }

        /// <summary>材质名带这些字样 = 大面积表面。</summary>
        static readonly string[] GroundMarks =
        {
            "grass", "dirt", "sand", "soil", "stone", "rock", "concrete", "asphalt", "moss", "sea", "cloud",
        };

        /// <summary>材质名带这些字样 = 细小物体。</summary>
        static readonly string[] SmallMarks = { "crew", "head", "bodyred", "dangerline" };

        /// <summary>
        /// 按材质角色定像素块归属优先级（<see cref="OutlinePriorityGround"/> /
        /// <see cref="OutlinePriorityDefault"/> / <see cref="OutlinePrioritySmall"/>）。
        /// 旧链留档的 <c>_Priority</c> 不能当依据——工厂给所有材质默认填 1（"可行走地面"），
        /// 从没真分过地面；唯一有信息量的是 0（剪影贴片），由调用方经
        /// <paramref name="legacyCutout"/> 传入。角色按材质名判（美术命名约定），
        /// 判错的逐材质在面板改 <c>_OutlinePriority</c> 覆盖即可。
        /// </summary>
        public static float OutlinePriorityFor(string materialName, bool legacyCutout = false)
        {
            string lower = (materialName ?? string.Empty).ToLowerInvariant();

            // 以 Ground / GroundFar 收尾的先认地面——名字里可能同时带 Crew/Probe 之类的场景前缀。
            if (lower.EndsWith("ground") || lower.EndsWith("groundfar"))
                return OutlinePriorityGround;

            if (legacyCutout)
                return OutlinePrioritySmall;
            foreach (string mark in SmallMarks)
            {
                if (lower.Contains(mark))
                    return OutlinePrioritySmall;
            }

            foreach (string mark in GroundMarks)
            {
                if (lower.Contains(mark))
                    return OutlinePriorityGround;
            }

            return OutlinePriorityDefault;
        }

        /// <summary>材质名带这些字样 = 金属件。</summary>
        static readonly string[] MetalMarks = { "brass", "iron", "steel", "silver", "copper", "gold" };

        /// <summary>材质名带这些字样 = 玻璃 / 水晶这类光滑非金属。</summary>
        static readonly string[] GlossMarks = { "crystal", "glass" };

        /// <summary>
        /// 按材质角色定光滑度 / 金属度，哑光 = 0 / 0。取值照参照库自己材质的配对：
        /// 金属（金、银）= 光滑度 1、金属度 0.8；岩石 = 0.05 / 0.2；光滑非金属取参照示范球的 0.5。
        /// 光滑度一身二任（高光大小 + 强度，光滑度 0 = 无高光），所以这一项也是"要不要高光"的开关。
        /// </summary>
        public static void PhysicalDefaultsFor(string materialName, out float smoothness, out float metallic)
        {
            smoothness = 0f;
            metallic = 0f;
            string lower = (materialName ?? string.Empty).ToLowerInvariant();

            // 云团先排除——"PaleGold" 之类是云的配色名，不是金子。
            if (lower.Contains("cloud"))
                return;

            foreach (string mark in MetalMarks)
            {
                if (lower.Contains(mark))
                {
                    smoothness = 1f;
                    metallic = 0.8f;
                    return;
                }
            }

            foreach (string mark in GlossMarks)
            {
                if (lower.Contains(mark))
                {
                    smoothness = 0.5f;
                    return;
                }
            }

            if (lower.Contains("rock") || lower.Contains("stone"))
            {
                smoothness = 0.05f;
                metallic = 0.2f;
            }
        }

        /// <summary>
        /// 用本路径的物体 shader 造一个材质并套上配方。shader 摸不到时**报错返回 null**
        /// （调用方各自决定兜底，但绝不静默拿品红顶上）。shader 走 <see cref="PixelartShaders"/>
        /// 取用口：Resources 持有为主路径、按名回退兜底，丢失必有响亮报错（不静默）。
        /// </summary>
        public static Material Create(string name, Color albedo,
            float bandCount = DefaultBandCount, float outlinePixels = DefaultOutlinePixels,
            float aaScale = 1f, float priority = 1f)
        {
            Shader shader = PixelartShaders.Load(PixelartPath.ObjectShaderName);
            if (shader == null)
            {
                global::PirateCrew.Core.Log.Error("[PixelartMaterialFactory] 找不到 shader \""
                    + PixelartPath.ObjectShaderName + "\"（被剔除/编译失败？），材质 " + name + " 未创建。");
                return null;
            }

            var material = new Material(shader) { name = name };
            Configure(material, albedo, bandCount, outlinePixels, aaScale, priority);
            return material;
        }

        /// <summary>
        /// 剪影 sprite 版（t3ssel8r 草坪口径，参照 external/ref/unity-isometric-pixel-pipeline 的
        /// GrassBlade.shader："贴图只管形状、颜色全在调色板"——<paramref name="mask"/> 是**像素画剪影
        /// 遮罩**，物体 pass 只采样它的 alpha 裁切形状（<c>clip(a - _Cutoff)</c>），颜色仍是
        /// <paramref name="albedo"/> 纯色。开 `_SPRITE` 关键字后连通域/描边/着色对裁掉的部分
        /// 一无所知 ⇒ 等价于"这些像素不存在"。描边恒关（草叶不该有墨线，r17/r18 实拍教训）。
        /// 贴图导入口径：**Point / Clamp / 无 mip / 不压缩**（像素 mask 任何过滤都会糊边）。
        /// </summary>
        public static Material CreateSprite(string name, Color albedo, Texture2D mask,
            float bandCount = DefaultBandCount, float cutoff = 0.5f, float aaScale = 1f)
        {
            // 贴片（草叶等）是**遮挡物**：priority=0（Shape.r），描边不与它出接触线。
            Material material = Create(name, albedo, bandCount, outlinePixels: 0f, aaScale: aaScale,
                priority: 0f);
            if (material == null)
                return null;

            material.EnableKeyword("_SPRITE");
            material.SetTexture("_BaseMap", mask);
            material.SetFloat("_Cutoff", cutoff);
            return material;
        }

        /// <summary>
        /// 把配方写进一个已存在的材质（编辑器侧"就地更新资产"与运行期"新建后套参数"共用）。
        ///
        /// 【逐项为什么是这个值】
        /// <list type="bullet">
        ///   <item>`_MainLightLevel` = 色带档数（越高越细腻、越低越"平涂"）；</item>
        ///   <item>`_DitherMode` = 0（Bayer 4×4）/ `_DitherStrength` = <see cref="DefaultDitherStrength"/>：
        ///         抖动默认**开**（2026-09-29 创始人裁决，渐变态半幅）；出图脚本用
        ///         MaterialPropertyBlock 临时拨档对照；</item>
        ///   <item>`_NormalEdgeLevel` = **-1（压暗）** / `_NormalEdgeThreshold` = **1.0**：连通域判出
        ///         "单元内法线差超阈值"时给该像素**降**一档——面转折处压出一条内墨线。
        ///         口径照参考库：它的 `_EdgeLevel` 默认值与演示非金属件都是 -1，阈值默认值与演示
        ///         非金属件都是 1.0（两个单位法线之差 &gt; 1 ⇒ 面夹角 &gt; 60° 才触发，于是只在硬转折上出现）。
        ///         ⚠ **负值能表达的前提是 shader 属性声明成 `Range(-1, 1)`**：`Range(0, 1)` 会把 -1 夹成 0，
        ///         这一项就静默变成"永不触发"（表面看是"没效果"，实则参数根本没传进去）。</item>
        ///   <item>`_AAScale` = 1：连通域降档门控不缩放（v3 的 `_AAScale` 同义）；**0 = 整体关闭降档**
        ///         （草坪口径：降档的聚合窗格跨到物体剪影上时，物体旁的地面像素被误判成"面转折"
        ///         而压暗一档，观感是描边外圈忽有忽无的深色毛边——r25 逐像素定位。草地/大平面这类
        ///         "自身没有合法内线"的材质置 0，角色/道具保持 1）；</item>
        ///   <item>`_Smoothness` / `_Metallic` = <paramref name="smoothness"/> / <paramref name="metallic"/>，
        ///         **默认 0（高光关、非金属）**：本路径高光趟对 `pow(NdotH, exp)` 做两档量化后乘
        ///         `_Smoothness`——地面/海面这类大平面上，相机方位一转 NdotH 就扫过量化的 floor 边界，
        ///         高光带整档翻面（创始人报的"地面反太阳光、旋转时颜色骤变"）。
        ///         **这不是本仓的偏离**：参考库 `SpecularShading`（`ShadingPass.hlsl:117-126`）逐行同式、
        ///         `level` 也硬编码 2.0 ⇒ 跳变是参考实现自带的行为。高光趟已在翻档边界加了与漫反射
        ///         同源的抖动偏移（`PixelartShading.shader` 的 SpecularShading），但大平面的取舍仍是
        ///         裁决项：**只给金属件（铁锭/黄铜/钢）显式传非零值**，大平面保持默认 0。
        ///         `_Metallic` 0 = 无金属反射色（与参考库非金属件一致）；非零时 GI 趟补掠射反射项，
        ///         抵消漫反射趟 `× (1 − metallic)` 的变暗。</item>
        ///   <item>`_RimLightColor` = <paramref name="rimLightColor"/>，**默认黑**：本物体不出边缘光
        ///         （改画面要有理由，验证通路才拨亮）。`.a` 是逐物体开关（0 = 整件无边缘光，
        ///         v3 `DefaultPass.hlsl:85` 同义），默认黑的 a = 1；</item>
        ///   <item>`_SnapToPixelGrid` = 1：物体级像素吸附（v3 CommonPass 的第二层）。</item>
        /// </list>
        /// </summary>
        public static void Configure(Material material, Color albedo,
            float bandCount = DefaultBandCount, float outlinePixels = DefaultOutlinePixels,
            float aaScale = 1f, float priority = 1f,
            float smoothness = 0f, float metallic = 0f, Color? rimLightColor = null)
        {
            if (material == null)
                return;

            // 【Shape.r 优先级】1 = 可行走地面（描边接触线落在地面侧，见 PixelartOutline
            // 出线规则 ① 的 ground 分支）；0 = 遮挡物（草叶/贴片/道具——纯遮挡，不出接触线）。
            material.SetFloat("_Priority", priority);
            material.SetColor("_BaseColor", albedo);
            material.SetFloat("_MainLightLevel", bandCount);
            material.SetFloat("_DitherMode", 0f);
            material.SetFloat("_DitherStrength", DefaultDitherStrength);
            material.SetFloat("_NormalEdgeLevel", NormalEdgeLevel);
            material.SetFloat("_NormalEdgeThreshold", NormalEdgeThreshold);
            material.SetFloat("_AAScale", aaScale);
            material.SetFloat("_Smoothness", smoothness);
            material.SetFloat("_Metallic", metallic);
            material.SetColor("_RimLightColor", rimLightColor ?? Color.black);
            material.SetFloat("_OutlinePixels", outlinePixels);
            material.SetFloat("_SnapToPixelGrid", 1f);

            // 队列：几何只靠深度测试分前后（描边已改成艺术画布上的屏幕空间膨胀，与队列无关）。
            material.renderQueue = 2000;
        }

        /// <summary>
        /// 从源材质里取一个"当 albedo 用"的颜色。优先 `_BaseColor`（URP Lit / PirateSurface / 本路径），
        /// 其次 `_Color`（内置着色器），最后 `_BaseColorA`——本仓的 `PirateCrew/PirateSurface` 把三档色
        /// 写在 `_BaseColorA/B/C` 上，只看第一个会整类落空（这是实测踩过的坑）。
        /// </summary>
        public static bool TryGetAlbedo(Material source, out Color albedo)
        {
            albedo = Color.white;
            if (source == null)
                return false;

            if (source.HasProperty("_BaseColor"))
                albedo = source.GetColor("_BaseColor");
            else if (source.HasProperty("_Color"))
                albedo = source.GetColor("_Color");
            else if (source.HasProperty("_BaseColorA"))
                albedo = source.GetColor("_BaseColorA");
            else
                return false;

            return true;
        }

        /// <summary>
        /// 本路径的材质名（派生材质的命名口径）：`PixelartDerived_<源材质名>`。
        /// 【为什么要统一命名】运行期"同一源材质只派生一次"的缓存键、以及出问题时肉眼查资产，
        /// 都靠这个名字。
        /// </summary>
        public static string DerivedName(string sourceMaterialName)
        {
            return "PixelartDerived_" + sourceMaterialName;
        }

        // ------------------------------------------------------------------
        // Toon 换底配方（材质底座换到 PostLineToonLit：配方烘焙进资产，运行时不再换装。
        // 派生规则与 PostLineMaterialSwapper.GetOrCreate 同源，唯一不同的是抖动——
        // 不取源材质的值、无云体特例，全部统一 DefaultDitherStrength，_UseDither 恒开）。
        // ------------------------------------------------------------------

        /// <summary>按材质名定影调：云体 / 海底自然物 / 普通。</summary>
        public static ToonTone ToneFor(string materialName)
        {
            // 云体名单是字符串契约（拼错即静默失效），判定单源在 CloudSeaPath 的 case 表——
            // 不能用 "Cloud" 前缀粗判：海草/岩石/鱼/木/金属也叫 Cloud_*（换装器同款口径）。
            if (CloudSeaPath.IsCloudBodyMaterial(materialName))
                return ToonTone.CloudBody;

            // 云体之外、Cloud_ 前缀 = 海底自然物（海草/岩石/海床的 albedo 本来就深，
            // 不开影调乘色会在暗环境整片压成黑块）。
            if (!string.IsNullOrEmpty(materialName) && materialName.StartsWith("Cloud_"))
                return ToonTone.SeabedNatural;

            return ToonTone.Plain;
        }

        /// <summary>由旧参数得出配方（档数 = 四舍五入后钳到 1..8；抖动 = DefaultDitherStrength）。</summary>
        public static ToonRecipe ToonRecipeFor(string materialName, Color baseColor, float legacyLightLevel)
        {
            int cuts = Mathf.Clamp(Mathf.RoundToInt(legacyLightLevel), 1, 8);
            return new ToonRecipe(baseColor, cuts, ToneFor(materialName), DefaultDitherStrength);
        }

        /// <summary>
        /// 把配方写进一个以 PostLineToonLit 为本体的材质（编辑器换底工具与运行时派生共用）。
        /// 影调乘色的取值口径：<list type="bullet">
        ///   <item>Plain：`_UseToneColors` 关——光色直乘分支；</item>
        ///   <item>CloudBody（云体）：暗面 = albedo × 冷蓝灰、亮面 = 暖白——白云仍是白的，
        ///         背光面读作天空反射的蓝；另设两层噪声斑块给大面积云顶做极轻冷白偏色
        ///         （噪声图缺失时跳过那一层，"black" 默认图 = 无斑块）；</item>
        ///   <item>SeabedNatural（海底自然物）：阴影取中性冷灰（不是云的冷蓝）、亮面回原色，
        ///         只保证暗面仍有固有色，不改材质 hue。</item>
        /// </list>
        /// </summary>
        public static void ApplyToonRecipe(Material material, ToonRecipe recipe)
        {
            if (material == null)
                return;

            material.SetColor("_BaseColor", recipe.BaseColor);
            material.SetFloat("_Cuts", recipe.Cuts);
            material.SetFloat("_UseDither", 1f);
            material.SetFloat("_DitherStrength", recipe.DitherStrength);

            if (recipe.Tone == ToonTone.Plain)
            {
                material.SetFloat("_UseToneColors", 0f);
                return;
            }

            material.SetFloat("_UseToneColors", 1f);

            if (recipe.Tone == ToonTone.CloudBody)
            {
                material.SetColor("_ShadowColor", new Color(0.58f, 0.68f, 0.80f, 1f));
                material.SetColor("_HighlightColor", new Color(1f, 0.98f, 0.94f, 1f));

                // 两层噪声只做极轻的冷白偏色，让大片云顶不是一整块死白（PostLineMaterialSwapper
                // 云体分支同值）。噪声图按名从 Resources/PixelartNoise 取，缺失时跳过该层不报错。
                Texture2D noise2 = Resources.Load<Texture2D>("PixelartNoise/Albedo2Noise");
                if (noise2 != null)
                {
                    material.SetTexture("_Noise2", noise2);
                    material.SetColor("_Color2", new Color(0.955f, 0.975f, 1f, 1f));
                    material.SetFloat("_Noise2Scale", 0.02f);
                    material.SetFloat("_Noise2Threshold", 0.55f);
                }

                Texture2D noise3 = Resources.Load<Texture2D>("PixelartNoise/Albedo3Noise");
                if (noise3 != null)
                {
                    material.SetTexture("_Noise3", noise3);
                    material.SetColor("_Color3", new Color(0.90f, 0.94f, 0.985f, 1f));
                    material.SetFloat("_Noise3Scale", 0.006f);
                    material.SetFloat("_Noise3Threshold", 0.62f);
                }
            }
            else
            {
                material.SetColor("_ShadowColor", new Color(0.55f, 0.63f, 0.74f, 1f));
                material.SetColor("_HighlightColor", new Color(1.02f, 1f, 0.96f, 1f));
            }
        }

        /// <summary>sRGB hex → Color（口径同 `SceneArtPalette` / 编辑器侧的 `PixelartStageKit.Hex`）。</summary>
        public static Color Hex(string hex)
        {
            string raw = hex;
            if (!string.IsNullOrEmpty(hex) && hex[0] == '#')
                hex = hex.Substring(1);

            // 守卫：非法串在这里就带着原始串与期望格式报 ArgumentException，不漏进
            // Substring/int.Parse 变成深处的越界/FormatException——失败语义不变，失败原因说人话。
            if (hex == null || hex.Length != 6)
                throw new System.ArgumentException(
                    "sRGB hex 期望 \"RRGGBB\"（可选 # 前缀、6 位十六进制），收到 \"" + raw + "\"。", nameof(hex));
            for (int i = 0; i < hex.Length; i++)
            {
                char c = hex[i];
                bool isHex = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
                if (!isHex)
                    throw new System.ArgumentException(
                        "sRGB hex 期望 \"RRGGBB\"（可选 # 前缀、6 位十六进制），收到 \""
                        + raw + "\"（第 " + (i + 1) + " 位 \"" + c + "\" 不是十六进制位）。", nameof(hex));
            }

            return new Color(
                int.Parse(hex.Substring(0, 2), System.Globalization.NumberStyles.HexNumber) / 255f,
                int.Parse(hex.Substring(2, 2), System.Globalization.NumberStyles.HexNumber) / 255f,
                int.Parse(hex.Substring(4, 2), System.Globalization.NumberStyles.HexNumber) / 255f,
                1f);
        }
    }

    /// <summary>Toon 换底配方的影调类别（按材质名判定，见 <see cref="PixelartMaterialFactory.ToneFor"/>）。</summary>
    public enum ToonTone
    {
        /// <summary>普通：光色直乘分支（影调乘色关）。</summary>
        Plain,
        /// <summary>云体：暗面冷蓝灰 / 亮面暖白 + 两层噪声斑块（名单在 CloudSeaPath 的 case 表）。</summary>
        CloudBody,
        /// <summary>海底自然物：阴影中性冷灰、亮面回原色（Cloud_ 前缀但不在云体名单）。</summary>
        SeabedNatural,
    }

    /// <summary>
    /// Toon 换底配方（不可变值对象）：底色 / 色带档数 / 影调类别 / 抖动强度四项，
    /// 由 <see cref="PixelartMaterialFactory.ToonRecipeFor"/> 从旧材质参数派生，
    /// 由 <see cref="PixelartMaterialFactory.ApplyToonRecipe"/> 写进材质。
    /// </summary>
    public readonly struct ToonRecipe
    {
        /// <summary>固有色（旧材质的 _BaseColor 原样带入）。</summary>
        public readonly Color BaseColor;

        /// <summary>色带档数（旧 _MainLightLevel 四舍五入后钳到 1..8）。</summary>
        public readonly int Cuts;

        /// <summary>影调类别（按材质名判定）。</summary>
        public readonly ToonTone Tone;

        /// <summary>抖动强度（全仓统一 DefaultDitherStrength，不随影调与源材质漂移）。</summary>
        public readonly float DitherStrength;

        public ToonRecipe(Color baseColor, int cuts, ToonTone tone, float ditherStrength)
        {
            BaseColor = baseColor;
            Cuts = cuts;
            Tone = tone;
            DitherStrength = ditherStrength;
        }
    }
}
