using UnityEngine;
using MaterialProps = PirateCrew.Rendering.RenderGlobals.MaterialProps;

namespace PirateCrew.Rendering.Pixelart
{
    /// <summary>
    /// **像素化物体材质的唯一配方**（运行时版）：本路径所有"该长什么样"的逐物体参数都在这里，
    /// 编辑器侧的装配器与运行期创建材质的各处（站面 / 海面 / 弹体 / 观察台派生件）**都调它**——
    /// 参数各写一份的后果本仓踩过：场景里是一套色带档数、运行期造的是另一套，
    /// 出图与实机观感对不上还查不出来。
    ///
    /// 【本体 shader】一律 <see cref="RenderGlobals.ToonLitShaderName"/>（全分辨率前向 ToonLit）：
    /// 材质直接带现役配方，运行时不再换装。配方 = 底色 / 色带档数 / 抖动 / 影调乘色 /
    /// 边缘光 / 像素块归属，派生规则见 <see cref="ToonRecipeFor"/> 与 <see cref="ApplyToonRecipe"/>。
    ///
    /// 【为什么放在运行时程序集】游戏本体在**运行期**造材质（`OceanRig` 的海面、弹体），
    /// 编辑器的 SDK 在那里用不了；编辑器侧反过来可以引用运行时，于是配方落在这一侧，两边共用。
    /// </summary>
    public static class PixelartMaterialFactory
    {
        // ------------------------------------------------------------------
        // 配方
        // ------------------------------------------------------------------

        /// <summary>
        /// 色带档数默认值 = **4**（创始人 2026-09-29 裁决，由调试场定档带入正式装配；前值 3）。
        /// 大平面的刻意降档（地面 2 档 / 海面 2 档）由装配器显式传参覆盖，不受本默认影响。
        /// </summary>
        public const float DefaultBandCount = 4f;

        /// <summary>
        /// 抖动默认 = **Bayer 4×4、幅度 0.21**（创始人 2026-09-30 定值：撕边质感保留、压住
        /// 「整个亮面棋盘格」的观感；同日曾定 0.5，但旧施加式下 0.5 实际超过量化边界间距的一半，
        /// 相邻翻转带互相重叠、全表面处处翻档——幅度单位已重定标为「强度 1 = ±0.5 个量化边界
        /// 间距」）。分离观感若再现，逐关/逐材质走面板与装配器参数微调，不再动全仓默认。
        /// </summary>
        public const float DefaultDitherStrength = 0.21f;

        /// <summary>
        /// 云体材质的抖动幅度：云台是大面积白面，默认的 0.21 在近景会读成棋盘格脏点，收到 0.08
        /// （只负责打散色带边界）。配方共用这一个值。
        /// </summary>
        public const float CloudBodyDitherStrength = 0.08f;

        /// <summary>
        /// 描边线宽默认值（**艺术像素**，1 = 1 个艺术像素 = 屏幕上的 `pixelScale` 像素）。
        /// 参数保留在 <see cref="Create"/>/<see cref="Configure"/> 的签名里；
        /// 传 0 表示"本件不出描边"（映射到 ToonLit 的 `_NoOutline`）。
        /// </summary>
        public const float DefaultOutlinePixels = 1f;

        // ---- 描边扩展属性默认（存量材质同步工具与运行时工厂同源）----
        // shader 自带的默认值只管"不带这些属性的材质"；材质一旦显式带值就以材质为准，
        // 所以默认值记在这里、由工具/工厂写进材质，不在两处各抄一份数字。

        /// <summary>
        /// 边缘光**默认关**（强度 0）：只有登记在 <see cref="RimLightAllowedFor"/> 的特定物品才开。
        /// shader 自带默认也是 0（关）——两处一致，运行时现做的材质不显式开就没有边缘光。
        /// </summary>
        public static readonly Color RimLightOff = new Color(1f, 1f, 1f, 0f);

        /// <summary>边缘光开启值（白 × 0.5）：只给 <see cref="RimLightAllowedFor"/> 命中的物品。</summary>
        public static readonly Color RimLightOn = new Color(1f, 1f, 1f, 0.5f);

        /// <summary>
        /// 需要边缘光的**特定物品**登记表（材质名前缀）。空 = 全部物体不画边缘光；
        /// 加一项就是"这件物品开"——工厂 <see cref="Configure"/>、同步工具与换底工具都读它。
        /// </summary>
        static readonly string[] RimLightMarks =
        {
            // 例："PixelartChest"（宝箱）、"PixelartDangerLine"（危险线）——按需登记。
        };

        /// <summary>该材质名的物品是否登记了边缘光。</summary>
        public static bool RimLightAllowedFor(string materialName)
        {
            if (string.IsNullOrEmpty(materialName))
                return false;
            for (int i = 0; i < RimLightMarks.Length; i++)
            {
                if (materialName.StartsWith(RimLightMarks[i], System.StringComparison.Ordinal))
                    return true;
            }
            return false;
        }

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

        /// <summary>棱线自动分档的明度分界：底色明度（最亮分量与最暗分量的平均值，sRGB 分量）不低于它算亮色材质。</summary>
        public const float CreaseBrightLightness = 0.5f;

        /// <summary>
        /// 棱线自动分档（创始人 2026-11-27 定）：亮色材质提亮、暗色材质压暗——亮面上压暗的线
        /// 读作污渍，暗面上提亮的线读作划痕，各取读得顺的那一种。按材质底色判，不按屏幕上的
        /// 明暗判（白云的背光面是暗的，它的棱线仍该是提亮的）。
        ///
        /// 【明度为什么取 (最亮 + 最暗) / 2，不用按绿光加权的亮度】加权亮度会把饱和的红、蓝
        /// 压得很低：纯红的阵营布料按加权亮度只有 0.45，会被划成暗色、棱线压暗成一道暗线——
        /// 大红布直觉上是亮色，它的棱线该提亮。
        /// </summary>
        public static float CreaseModeFor(Color baseColor)
        {
            float brightest = Mathf.Max(baseColor.r, Mathf.Max(baseColor.g, baseColor.b));
            float darkest = Mathf.Min(baseColor.r, Mathf.Min(baseColor.g, baseColor.b));
            float lightness = (brightest + darkest) * 0.5f;
            return lightness >= CreaseBrightLightness ? CreaseModeBrighten : CreaseModeDarken;
        }

        /// <summary>材质名带这些字样 = 大面积表面。</summary>
        static readonly string[] GroundMarks =
        {
            "grass", "dirt", "sand", "soil", "stone", "rock", "concrete", "asphalt", "moss", "sea", "cloud",
        };

        /// <summary>材质名带这些字样 = 细小物体（角色、细线、眼睛这类嵌在别的部件里的小点）。</summary>
        static readonly string[] SmallMarks = { "crew", "head", "bodyred", "dangerline", "eye" };

        /// <summary>
        /// 按材质角色定「不描边」：眼睛这类嵌在别的部件里的小点不描——它靠高优先级在像素块里
        /// 赢过头，再描一圈接触线就糊成黑斑。
        /// </summary>
        public static bool NoOutlineFor(string materialName)
        {
            return (materialName ?? string.Empty).ToLowerInvariant().Contains("eye");
        }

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
        /// <summary>
        /// 角色高光总开关。当前为 **false（全材质哑光）**：金属件是生锈的、岛屿与化工厂不再区分
        /// 材质反光；角色规则（金属 1/0.8、玻璃水晶 0.5、岩石 0.05/0.2）保留在下方，要恢复时改这里。
        /// </summary>
        public static readonly bool EnableRoleSpecular = false;

        public static void PhysicalDefaultsFor(string materialName, out float smoothness, out float metallic)
        {
            smoothness = 0f;
            metallic = 0f;
            if (!EnableRoleSpecular)
                return;
            string lower = (materialName ?? string.Empty).ToLowerInvariant();

            // 云海世界整组哑光：这是**世界级美术规则**，不是名字巧合——
            // Cloud_Silver 是银色鱼、"Cloud_Rock" 是云石、Cloud_Glass 是水泡，金属/玻璃/岩石
            // 角色规则在这里全是误伤；云海要的是软、哑、无镜面。岛屿遗迹（FloatingIsland_*）
            // 与化工厂（PixelartChemPlant*）才按角色给高光。
            // 同时这也排除了云的配色名（PixelartLevel_CloudPaleGold 之类）误命中金属词。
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
            Shader shader = PixelartShaders.Load(RenderGlobals.ToonLitShaderName);
            if (shader == null)
            {
                global::PirateCrew.Core.Log.Error("[PixelartMaterialFactory] 找不到 shader \""
                    + RenderGlobals.ToonLitShaderName + "\"（被剔除/编译失败？），材质 " + name + " 未创建。");
                return null;
            }

            var material = new Material(shader) { name = name };
            Configure(material, albedo, bandCount, outlinePixels, aaScale, priority);
            return material;
        }

        /// <summary>
        /// 半透明覆盖件材质（弹道预览 / 选中框）：<see cref="RenderGlobals.TransparentShaderName"/>，
        /// 最终色 = 贴图 × 顶点色 × <paramref name="color"/>。
        /// <paramref name="depthTest"/> = true 吃深度遮挡（被地形挡住），false = 纯覆盖（永远画在最前）。
        /// shader 摸不到时报错返回 null（不静默拿别的 shader 顶上）。
        /// </summary>
        public static Material CreateTransparentUnlit(string name, Color color, bool depthTest)
        {
            Shader shader = PixelartShaders.Load(RenderGlobals.TransparentShaderName);
            if (shader == null)
            {
                global::PirateCrew.Core.Log.Error("[PixelartMaterialFactory] 找不到 shader \""
                    + RenderGlobals.TransparentShaderName + "\"（被剔除/编译失败？），材质 " + name + " 未创建。");
                return null;
            }

            var material = new Material(shader) { name = name };
            material.SetColor(MaterialProps.BaseColor, color);
            material.SetFloat("_ZTest", depthTest ? 4f : 8f);
            material.SetOverrideTag("RenderType", "Transparent");
            material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            return material;
        }

        /// <summary>
        /// 把配方写进一个已存在的材质（编辑器侧"就地更新资产"与运行期"新建后套参数"共用）。
        ///
        /// 【逐项为什么是这个值】
        /// <list type="bullet">
        ///   <item>`_Cuts` = 色带档数（四舍五入后钳到 1..8，越高越细腻、越低越"平涂"）；</item>
        ///   <item>`_UseDither` / `_DitherStrength` = Bayer 抖动开关与强度，默认开、幅度
        ///         <see cref="DefaultDitherStrength"/>（云体收到 <see cref="CloudBodyDitherStrength"/>）；
        ///         出图脚本用 MaterialPropertyBlock 临时拨档对照；</item>
        ///   <item>`_UseToneColors` + 影调色：云体（暗面冷蓝灰 / 亮面暖白 + 两层噪声斑块）与
        ///         海底自然物（阴影中性冷灰、亮面回原色），其余走光色直乘——见 <see cref="ApplyToonRecipe"/>；</item>
        ///   <item>`_RimLightColor` = 默认关（A = 0）；只有 <see cref="RimLightAllowedFor"/> 登记的特定物品收到白 × 0.5；</item>
        ///   <item>`_OutlinePriority` = 像素块归属优先级（地面让位 / 普通 / 细小物体，
        ///         按材质名见 <see cref="OutlinePriorityFor"/>；<paramref name="priority"/> &lt; 0.5
        ///         按旧链"遮挡物"口径归细小物体档）；</item>
        ///   <item>`_NoOutline` = 1 当材质名命中 <see cref="NoOutlineFor"/> 或
        ///         <paramref name="outlinePixels"/> ≤ 0（旧链用 0 描边宽表达"本件不出线"）；</item>
        ///   <item>`_Smoothness` / `_Metallic` = 传入值，**默认 0（高光关、非金属）**：
        ///         大平面上高光带会随相机方位整档翻面，只给金属件显式传非零值；</item>
        ///   <item>`renderQueue` = 2000（不透明几何，前后只靠深度测试）。</item>
        /// </list>
        /// <paramref name="aaScale"/> 只为保持对外签名而保留：它原是单元着色链的连通域降档门控，
        /// PostLine 没有这条数据通路，不再写入任何属性。
        /// </summary>
        public static void Configure(Material material, Color albedo,
            float bandCount = DefaultBandCount, float outlinePixels = DefaultOutlinePixels,
            float aaScale = 1f, float priority = 1f,
            float smoothness = 0f, float metallic = 0f, Color? rimLightColor = null)
        {
            if (material == null)
                return;

            // 底色 / 档数 / 抖动 / 影调（含云体与海底自然物的乘色）。
            ApplyToonRecipe(material,
                ToonRecipeFor(material.name, albedo, bandCount, DefaultDitherStrength));

            material.SetColor(MaterialProps.RimLightColor, rimLightColor
                ?? (RimLightAllowedFor(material.name) ? RimLightOn : RimLightOff));

            // 旧链 _Priority = 0 是"遮挡物/剪影贴片"，映射到细小物体档。
            material.SetFloat(MaterialProps.OutlinePriority,
                OutlinePriorityFor(material.name, legacyCutout: priority < 0.5f));
            material.SetFloat(MaterialProps.NoOutline,
                NoOutlineFor(material.name) || outlinePixels <= 0f ? 1f : 0f);

            material.SetFloat(MaterialProps.Smoothness, smoothness);
            material.SetFloat(MaterialProps.Metallic, metallic);

            // 队列：几何只靠深度测试分前后（描边在画布上做，与队列无关）。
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

            if (source.HasProperty(MaterialProps.BaseColor))
                albedo = source.GetColor(MaterialProps.BaseColor);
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
        // Toon 换底配方（材质本体 PostLineToonLit：配方烘焙进资产，运行时不再换装。
        // 派生规则：抖动取旧材质的强度，云体收到 CloudBodyDitherStrength；旧强度为 0 的保持关）。
        // ------------------------------------------------------------------

        /// <summary>按材质名定影调：云体 / 海底自然物 / 普通。</summary>
        public static ToonTone ToneFor(string materialName)
        {
            // 云体名单是字符串契约（拼错即静默失效），判定单源在 CloudSeaPath 的 case 表——
            // 不能用 "Cloud" 前缀粗判：海草/岩石/鱼/木/金属也叫 Cloud_*。
            if (CloudSeaPath.IsCloudBodyMaterial(materialName))
                return ToonTone.CloudBody;

            // 云体之外、Cloud_ 前缀 = 海底自然物（海草/岩石/海床的 albedo 本来就深，
            // 不开影调乘色会在暗环境整片压成黑块）。
            if (!string.IsNullOrEmpty(materialName) && materialName.StartsWith("Cloud_"))
                return ToonTone.SeabedNatural;

            return ToonTone.Plain;
        }

        /// <summary>
        /// 由旧参数得出配方（档数 = 四舍五入后钳到 1..8；抖动 = 旧材质的强度，云体一律
        /// <see cref="CloudBodyDitherStrength"/>）。
        /// </summary>
        public static ToonRecipe ToonRecipeFor(string materialName, Color baseColor, float legacyLightLevel,
            float legacyDitherStrength)
        {
            int cuts = Mathf.Clamp(Mathf.RoundToInt(legacyLightLevel), 1, 8);
            ToonTone tone = ToneFor(materialName);
            float dither = tone == ToonTone.CloudBody ? CloudBodyDitherStrength : legacyDitherStrength;
            return new ToonRecipe(baseColor, cuts, tone, dither);
        }

        /// <summary>
        /// 把配方写进一个以 PostLineToonLit 为本体的材质（编辑器换底工具与运行时工厂共用）。
        /// 影调乘色的取值口径：<list type="bullet">
        ///   <item>Plain：`_UseToneColors` 关——光色直乘分支；</item>
        ///   <item>CloudBody（云体）：暗面 = albedo × 冷蓝灰、亮面 = 暖白——白云仍是白的，
        ///         背光面读作天空反射的蓝；另设两层噪声斑块给大面积云顶做极轻冷白偏色
        ///         （噪声图缺失时跳过那一层，"black" 默认图 = 无斑块）；</item>
        ///   <item>SeabedNatural（海底自然物）：阴影取中性冷灰（不是云的冷蓝）、亮面回原色，
        ///         只保证暗面仍有固有色，不改材质 hue。</item>
        /// </list>
        /// 边缘光不写（保留物品自己的开关；默认关见 shader 默认值与 <see cref="RimLightOff"/>）；像素块归属与不描边按材质名
        /// 写默认值（<see cref="OutlinePriorityFor"/> / <see cref="NoOutlineFor"/>）。
        /// </summary>
        public static void ApplyToonRecipe(Material material, ToonRecipe recipe)
        {
            if (material == null)
                return;

            material.SetColor(MaterialProps.BaseColor, recipe.BaseColor);
            material.SetFloat(MaterialProps.Cuts, recipe.Cuts);
            material.SetFloat(MaterialProps.UseDither, recipe.DitherStrength > 0f ? 1f : 0f);
            material.SetFloat(MaterialProps.DitherStrength, recipe.DitherStrength);

            // 边缘光不在这里写：配方/换底路径要保留物品自己的开关（默认关由 shader 默认值与
            // Configure 的 RimLightOff 负责，特定物品见 RimLightAllowedFor）。
            material.SetFloat(MaterialProps.OutlinePriority, OutlinePriorityFor(material.name));
            material.SetFloat(MaterialProps.NoOutline, NoOutlineFor(material.name) ? 1f : 0f);

            if (recipe.Tone == ToonTone.Plain)
            {
                material.SetFloat(MaterialProps.UseToneColors, 0f);
                return;
            }

            material.SetFloat(MaterialProps.UseToneColors, 1f);

            if (recipe.Tone == ToonTone.CloudBody)
            {
                material.SetColor(MaterialProps.ShadowColor, new Color(0.58f, 0.68f, 0.80f, 1f));
                material.SetColor(MaterialProps.HighlightColor, new Color(1f, 0.98f, 0.94f, 1f));

                // 两层噪声只做极轻的冷白偏色，让大片云顶不是一整块死白。噪声图按名从
                // Resources/PixelartNoise 取，缺失时跳过该层不报错。
                Texture2D noise2 = Resources.Load<Texture2D>("PixelartNoise/Albedo2Noise");
                if (noise2 != null)
                {
                    material.SetTexture(MaterialProps.Noise2, noise2);
                    material.SetColor(MaterialProps.Color2, new Color(0.955f, 0.975f, 1f, 1f));
                    material.SetFloat(MaterialProps.Noise2Scale, 0.02f);
                    material.SetFloat(MaterialProps.Noise2Threshold, 0.55f);
                }

                Texture2D noise3 = Resources.Load<Texture2D>("PixelartNoise/Albedo3Noise");
                if (noise3 != null)
                {
                    material.SetTexture(MaterialProps.Noise3, noise3);
                    material.SetColor(MaterialProps.Color3, new Color(0.90f, 0.94f, 0.985f, 1f));
                    material.SetFloat(MaterialProps.Noise3Scale, 0.006f);
                    material.SetFloat(MaterialProps.Noise3Threshold, 0.62f);
                }
            }
            else
            {
                material.SetColor(MaterialProps.ShadowColor, new Color(0.55f, 0.63f, 0.74f, 1f));
                material.SetColor(MaterialProps.HighlightColor, new Color(1.02f, 1f, 0.96f, 1f));
            }
        }

        /// <summary>
        /// sRGB hex → Color：数值解析委托 <see cref="global::PirateCrew.Core.ColorHex"/>（Core 侧共享解析器）。
        ///
        /// 本入口只多两道**失败语义**：只认 6 位（不含透明度）、非法串抛 <see cref="System.ArgumentException"/>
        /// 并带上原始串与出错位置——调用方是编辑器装配器，越早炸越好看；<c>ColorHex</c> 的失败兜底是
        /// 不可见品红（见其类头），不能用来报配置错。合法输入下两者逐值一致。
        /// </summary>
        public static Color Hex(string hex)
        {
            string raw = hex;
            if (!string.IsNullOrEmpty(hex) && hex[0] == '#')
                hex = hex.Substring(1);

            // 守卫：长度/字符不合在这里报，不漏进解析器的静默兜底。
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

            return global::PirateCrew.Core.ColorHex.Parse(hex);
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

        /// <summary>抖动强度（旧材质的 _DitherStrength 原样带入；云体 = CloudBodyDitherStrength；0 = 关）。</summary>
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
