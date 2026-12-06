using System.IO;
using PirateCrew.Rendering.Pixelart;
using PirateCrew.Rendering;
using MaterialProps = PirateCrew.Rendering.RenderGlobals.MaterialProps;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;   // AmbientMode（RenderSettings.ambientMode 的枚举）

namespace PirateCrew.EditorTools
{
    /// <summary>
    /// 像素化路径**试点场景装配的共用件**：物体材质配方 / 单位摆放 / Build Settings 登记。
    ///
    /// 【为什么要有这一份】这条路径现在有两个试点场景——`PixelartPilot`（图元几何，验证机制）
    /// 与 `PixelartCloud`（云彩关 L01 真实内容，验证"这一套管线的观感用在真关卡上是什么样"）。
    /// 两者必须**用同一份材质配方与同一套单位摆放口径**，否则"云场画面和试点画面不一样"时
    /// 分不清是内容差异还是装配差异。两处各写一份常量必然漂——机位口径若在场景与
    /// 出图脚本各写一份（35.264° vs 30°），对照图根本不是同一机位（`PixelartPilotScene` 类头），
    /// 故材质/摆放/登记三件事都只留这一个实现。
    ///
    /// 【材质是这条路径的硬约束，不是"建议统一"】本路径的物体材质统一走 PostLine 的物体
    /// shader（<see cref="RenderGlobals.ToonLitShaderName"/>）：混进旧渲染线的材质会让这张场景
    /// 的画面口径与其余像素场景劈叉，且不会有任何报错。所以装配器收尾必须跑
    /// <see cref="AssertObjectShaderOnly"/>。
    /// </summary>
    public static class PixelartStageKit
    {
        /// <summary>本路径的材质目录（装配器创建，调色板种子也从这里扫）。</summary>
        public const string MaterialFolder = "Assets/Pixelart/Materials";

        /// <summary>
        /// 单位预制体（角色几何的唯一来源）。用它是为了**试点的角色就是游戏里的角色**——
        /// 造型口径是两件式 = 圆球 + 圆台柱（见 `CrewVisualPrefabBuilder` 类头），
        /// 自己拼图元必然走样。职业外观只有单一 `Crew.prefab`；路径写错的症状是 `PlaceCrew`
        /// 静默少摆角色（四个装配器在调用）。
        /// </summary>
        public const string CrewPrefabPath = "Assets/Prefabs/PirateCrew/Crew/Crew.prefab";

        /// <summary>
        /// 预制体根原点到脚底的距离（米）。**不是猜的**：根缩放 y 0.5 × Visual.localPosition.y −0.5
        /// = −0.25，Body 圆台柱底面正落在世界 −0.25 ⇒ 根原点在脚底上方 0.25。
        /// 于是"脚底落在 surfaceY" = 实例根放在 <c>surfaceY + 0.25</c>。总高 2.0321m
        /// （<see cref="PirateCrew.Visual.CrewMeshLibrary"/> 实测；1.85 是已退役的旧归一基准）。
        /// </summary>
        public const float CrewRootToFeetOffset = 0.25f;

        // ------------------------------------------------------------------
        // 共用配色（两个场景同一份）
        // ------------------------------------------------------------------

        /// <summary>
        /// 红队衣色（像素化口径）。**与 <c>CrewVisualCatalog.TeamRed</c> #FF3A29 不同**——
        /// 那是另一条渲染链（PirateToon + 描边壳）的原色；本路径经 3 档色带量化，原色会顶到最亮档、
        /// 与高光/描边挤在一起，故取一档更柔的红。
        /// </summary>
        public static Material CrewRed() => EnsureMaterial("PixelartCrew_Red", Hex("#DE524D"), 3f);

        /// <summary>蓝队衣色（像素化口径；见 <see cref="CrewRed"/> 的说明）。</summary>
        public static Material CrewBlue() => EnsureMaterial("PixelartCrew_Blue", Hex("#598CD9"), 3f);

        /// <summary>球头木色 = 单位自己的木色 <c>#D4A76A</c>（与 `CrewVisualPrefabBuilder` 同值）。</summary>
        public static Material CrewHead() => EnsureMaterial("PixelartCrew_Head", Hex("#D4A76A"), 3f);

        // ------------------------------------------------------------------
        // 材质配方
        // ------------------------------------------------------------------

        /// <summary>
        /// 新建/就地更新物体材质（幂等：重跑覆盖，常量表是唯一调色入口）。
        /// 只设"这个物体该长什么样"的逐物体参数；着色数学全在走 shader 全局的那一趟里。
        ///
        /// 【描边线宽为什么是 1】渲染篇 §5 的起步值是"RT 空间 1px"，旧链实测要 2px 的原因是
        /// **旧架构**"全分辨率渲染 → 3× 点降采"会把 1px 线欠采掉；本路径几何**直接渲进
        /// 低分辨率 RT**，1 低分辨率像素在 1920 宽屏上是 3 屏幕像素，1px 是实打实可见的。
        /// 所以这里**不要**把旧链的 2px 当基准搬过来。
        /// </summary>
        public static Material EnsureMaterial(string name, Color albedo, float bandCount,
            float outlinePixels = 1.0f, float aaScale = 1.0f)
        {
            string path = MaterialFolder + "/" + name + ".mat";
            Shader shader = PixelartShaders.Load(RenderGlobals.ToonLitShaderName);
            if (shader == null)
            {
                Debug.LogError("[PixelartStageKit] 找不到 shader \"" + RenderGlobals.ToonLitShaderName
                    + "\"（编译失败？），材质 " + name + " 未创建。");
                return null;
            }

            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader) { name = name };
                AssetDatabase.CreateAsset(mat, path);
            }

            mat.shader = shader;

            // 配方只有一份：运行期的 `PixelartMaterialFactory`（游戏本体在运行期造材质也要用它）。
            // 本类只负责"把它落成资产"。
            PixelartMaterialFactory.Configure(mat, albedo, bandCount, outlinePixels, aaScale);

            EditorUtility.SetDirty(mat);
            return mat;
        }

        /// <summary>
        /// 从**关卡自己的材质**派生一个本路径材质：取原材质的 <c>_BaseColor</c>（没有就 <c>_Color</c>）
        /// 作 albedo，其余按本路径的配方走。资产落在 `Assets/Pixelart/Materials/PixelartDerived_<原名>.mat`
        /// （幂等：重跑覆盖）。
        ///
        /// 【为什么要有派生档】关卡 2/3 的岛体有十几个材质槽（岩三档 / 草三档 / 土 / 石 / 木 / 水 / 沫 /
        /// 云 / 晶 / 光 / 旗），逐个在手写表里挑色号既慢又会让"岛还是那座岛的颜色"这件事失去保证。
        /// 派生保证**色相与明度关系取自关卡自身**（草比岩亮、岩暗档比亮档暗），观感差异只来自
        /// 本路径的色带量化——这正是要看的东西。
        ///
        /// 【与"不许静默"的边界】派生本身不静默：每个材质打一行"从 X 派生，取色 #RRGGBB"；
        /// 拿不到色值时**报错并返回 null**（而不是拿白色顶上）；装配收尾还有
        /// <see cref="AssertObjectShaderOnly"/> 保证没有漏网的旧 shader。
        /// </summary>
        public static Material EnsureDerivedMaterial(Material source, string logTag)
        {
            if (source == null)
                return null;

            // 取色优先 _BaseColor（URP Lit / PirateSurface 都写它），
            // 其次 _Color（内置着色器），最后 **_BaseColorA**——本仓的 `PirateCrew/PirateSurface`
            // 把三档色写成 `_BaseColorA/B/C`（`LowpolyStageBuilder.ColorOf` 的落点），
            // 多材质槽整场件的岩/草/土/石/木九个槽位都在这一档上（实测：只看 _BaseColor 时它们全部"取不到色"，
            // 报错 9 行、材质一个都没换——这类"字段名选错⇒整类材质落空"是这一层的典型坑）。
            Color albedo;
            if (source.HasProperty(MaterialProps.BaseColor))
                albedo = source.GetColor(MaterialProps.BaseColor);
            else if (source.HasProperty("_Color"))
                albedo = source.GetColor("_Color");
            else if (source.HasProperty("_BaseColorA"))
                albedo = source.GetColor("_BaseColorA");
            else
            {
                Debug.LogError(logTag + " 材质 \"" + source.name
                    + "\" 既没有 _BaseColor / _Color 也没有 _BaseColorA，无法派生——"
                    + "请手工在映射表里给它一条。");
                return null;
            }

            // 命名口径与运行期转换器同源（`PixelartMaterialFactory.DerivedName`）：同一个源材质在
            // "编辑器装配"与"运行期补扫"两条路上必须落到同一个名字，否则同一件东西会有两份材质。
            string name = PixelartMaterialFactory.DerivedName(source.name);
            Material derived = EnsureMaterial(name, albedo, 3f);            if (derived != null)
            {
                Debug.Log(logTag + " 派生材质：" + name + " ← 原材质 \"" + source.name
                    + "\" 的取色 #" + ColorUtility.ToHtmlStringRGB(albedo) + "。");
            }

            return derived;
        }

        /// <summary>
        /// 把一整棵子树（含预制体实例）上的 renderer 全部换成**按材质名映射**的本路径材质，
        /// 并按 <see cref="AssertObjectShaderOnly"/> 的判据收口。
        ///
        /// 【为什么必须逐 renderer 换而不是"给预制体换一次"】预制体是共享资产：直接改它的
        /// 材质会把主战斗场景（旧链）一起改掉——那正是"读 prefab → 装配 → 换材质"这条路的
        /// 唯一正确粒度。返回换掉的 renderer 数，供装配器打日志与断言。
        /// </summary>
        public static int SwapMaterials(
            GameObject root,
            System.Collections.Generic.Dictionary<string, Material> byOriginalMaterialName,
            string logTag,
            bool deriveMissing = false)
        {
            int swapped = 0;
            int unmapped = 0;

            foreach (MeshRenderer renderer in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                Material original = renderer.sharedMaterial;
                string key = original != null ? original.name : string.Empty;
                Material replacement;
                if (original != null && byOriginalMaterialName.TryGetValue(key, out replacement))
                {
                    renderer.sharedMaterial = replacement;
                    swapped++;
                }
                else if (deriveMissing && original != null)
                {
                    // 【派生档】关卡 2/3 的岛体有十几个材质槽（岩/草/土/木/水/云/晶…），逐个手挑色号
                    // 既慢又容易漂；这里从**关卡自己的材质色**派生（帧级调色板的同一条口径：
                    // "从场景材质色自动生成"）。派生是显式的：每个材质一行日志说清
                    // "从谁派生、取了什么色"，装配完还有 AssertObjectShaderOnly 兜底。
                    Material derived = EnsureDerivedMaterial(original, logTag);
                    if (derived != null)
                    {
                        renderer.sharedMaterial = derived;
                        swapped++;
                    }
                    else
                    {
                        unmapped++;
                    }
                }
                else
                {
                    unmapped++;
                    Debug.LogError(logTag + " 材质未登记：物体 \"" + renderer.name + "\" 挂的是 \""
                        + (original != null ? original.name : "<无>") + "\"（不在映射表里）——"
                        + "它不会走本路径的物体材质配方，场景口径会与其余像素场景不一致。"
                        + "要么在本装配器的映射表里补一条，要么用 deriveMissing: true 走派生档。");
                }
            }

            Debug.Log(logTag + " 材质换装：" + swapped + " 个 renderer 已换成本路径材质"
                + (unmapped > 0 ? "，" + unmapped + " 个未登记（见上面的报错）" : "，无未登记项") + "。");
            return swapped;
        }

        /// <summary>
        /// 断言场景里**所有启用的 renderer 都挂本路径的物体 shader**。
        ///
        /// 这条是硬门禁：材质口径必须全场景统一走本路径的物体 shader，混进旧渲染线的
        /// 材质会让这张场景与其余像素场景的口径劈叉。装在装配期，出图前就红。
        /// </summary>
        public static void AssertObjectShaderOnly(GameObject root, string logTag)
        {
            int total = 0;
            int foreign = 0;
            foreach (MeshRenderer renderer in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                Material mat = renderer.sharedMaterial;
                string shaderName = mat != null && mat.shader != null ? mat.shader.name : "<无>";
                total++;
                if (shaderName != RenderGlobals.ToonLitShaderName)
                {
                    foreign++;
                    Debug.LogError(logTag + " 异物 shader：\"" + renderer.name + "\" 挂的是 \""
                        + shaderName + "\"（应为 " + RenderGlobals.ToonLitShaderName + "）——"
                        + "它不是本路径的物体材质，场景口径与其余像素场景不一致。");
                }
            }

            if (foreign == 0)
                Debug.Log(logTag + " 材质口径通过：" + total + " 个 renderer 全部是本路径物体 shader。");
            else
                Debug.LogError(logTag + " 有 " + foreign + "/" + total + " 个 renderer 不属于本路径。");
        }

        // ------------------------------------------------------------------
        // 图元与光照（两个场景同一份）
        // ------------------------------------------------------------------

        /// <summary>建一个内置图元（**剥掉自带 Collider**：本路径只画几何，物理不参与这个试点）。</summary>
        public static GameObject NewPrimitive(PrimitiveType type, string name, Transform parent,
            Material material)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent);
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
            return go;
        }

        /// <summary>图元方块（位置/尺寸写在 transform 上）。</summary>
        public static void AddBox(Transform parent, string name, Vector3 position, Vector3 scale,
            Material material)
        {
            GameObject go = NewPrimitive(PrimitiveType.Cube, name, parent, material);
            go.transform.localPosition = position;
            go.transform.localScale = scale;
        }

        /// <summary>
        /// 建太阳 + 环境光，返回太阳（装配器把它接给 <c>PixelartCameraRig.sun</c>）。
        ///
        /// 【太阳高度 58° 是算出来的，不是随手给的】3 档色带下"顶面 / 朝光立面 / 背光立面"
        /// 必须落进三个不同档，否则**台面会读成一块平面**（实测：仰角 48° 时顶面与朝光立面的
        /// ndotl 只差 0.23、量化后同档 ⇒ 所有台面糊成一整块菱形）。58° 时三者 ≈ 0.85 / 0.41 / 0.0，
        /// 恰好三档。方位角沿用本仓"左上光"惯例 140°。
        ///
        /// 【实时阴影：机制接通、场景暂时关掉】机制侧已经齐（URP 主光阴影开关、
        /// 着色 shader 的 shadow 关键字族与 <c>GetMainLight(shadowCoord)</c>、URP 资产的开关）。
        /// 但出图实测：**铺满画面的大平面整片被判在阴影里**——判据是解析式核对过的（地面 albedo
        /// 实测色 ≈ 纯环境项 albedo × 环境色的 sRGB 值，而台面顶面是受光的）⇒ 不是"没画"而是
        /// "阴影贴图自遮挡"。那是**阴影覆盖范围/偏移量级的调参问题**（160m 大平面 + 正交 cast 相机 +
        /// 阴影距离），不是架构问题；调准之前先关掉，避免整屏发暗掩盖其它机制的验收。
        /// 打开它：把这里改成 <c>LightShadows.Soft</c>，并同步调 URP 资产的阴影距离/级联与光源 bias。
        ///
        /// 【环境光 = 本路径的"暗部色"】口径：渲染篇 §4.6"单平行光 + 单环境光"、蓝本 §7.2 第 5 条
        /// "GI 用扁平环境光"（本路径暗面来自 SH）。**不能给太小**：暗面 = albedo × 环境色，
        /// 压到 #1A1E28 时暗面与墨线几乎同值、轮廓线和暗面糊成一片（替换式暗部色方案下
        /// #1A1E28 有材质上的 `_ShadowColor` 配套，本路径没有）。**也不能给太大**：
        /// 加法环境光会抬平明暗跨度。#313D57 让暗面落在 sRGB 0.16 上下——明显暗于亮面、又明显亮于墨线；
        /// 它相对中性 #3A4760 只做**同明度的蓝移**（亮度权重差 &lt;1%）：暗面带一点天光冷调，
        /// 与暖主光拉开"亮暖暗冷"，是美术旋钮（改这里即整体调暗部色相/亮度），不是机制。
        /// </summary>
        /// <param name="castShadows">
        /// 是否打开实时投影。**默认关**（关它的原因是"160 m 大平面在阴影贴图里自遮挡"）：
        /// 像素化路径的着色里 `light.shadowAttenuation` 早已接上了（DiffuseShading 乘它），
        /// 所以打开只是"改一处开关 + 给承接面留偏置"。**没有投影时画面只有三档明暗、没有任何落地影**，
        /// 观感上就是"没光影"。
        /// </param>
        public static Light CreateSunAndAmbient(Transform parent, bool castShadows = false)
        {
            var sunGo = new GameObject("PixelartSun");
            sunGo.transform.SetParent(parent);
            // 光照取值是**装配契约常量**（运行时侧 PixelartSceneContract 单一真源）：
            // 契约测试按它比对场景序列化值，别在这里另写一份字面量。
            sunGo.transform.rotation = Quaternion.Euler(PixelartSceneContract.SunEulerDegrees);
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = PixelartSceneContract.SunColor;
            sun.intensity = 1.1f;
            // 大平面自遮挡用偏置压：normalBias 抬一点最有效（沿法线推采样点，平铺面不再自吃）。
            sun.shadows = castShadows ? LightShadows.Hard : LightShadows.None;
            sun.shadowStrength = 0.65f;
            sun.shadowBias = 0.06f;
            sun.shadowNormalBias = 0.65f;
            RenderSettings.sun = sun;

            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = PixelartSceneContract.AmbientColor;
            return sun;
        }

        // ------------------------------------------------------------------
        // 单位摆放
        // ------------------------------------------------------------------

        /// <summary>
        /// 摆一个单位：**直接用游戏里那个单位预制体的几何**（只换材质），脚底落在
        /// <paramref name="feetPosition"/>。
        ///
        /// 【为什么要剥组件】单位预制体的根上带 **Rigidbody + BoxCollider**。
        /// 编辑态不跑物理 ⇒ 编辑器里量到的世界包围盒完全正确（脚底 y=1.0），
        /// 进播放器后 Rigidbody 带重力自由落体，而采集发生在载入后约 1.5 秒，
        /// 下落距离 ½·9.81·1.5² ≈ **11m** —— 与实测"角色比场景低 11.441m、被地面挡住看不见"逐位对上。
        /// 症状是"编辑器里对、播放器里没有角色"，且一行报错都没有。
        /// ⇒ 口径是**白名单**（只留 Transform / MeshFilter / MeshRenderer），并且**多轮清扫 + 残留断言**。
        /// </summary>
        public static GameObject PlaceCrew(Transform parent, string name, Vector3 feetPosition,
            float yawDegrees, Material bodyMaterial, Material headMaterial, string logTag,
            Color? bodyTint = null)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CrewPrefabPath);
            if (prefab == null)
            {
                Debug.LogError(logTag + " 找不到单位预制体 " + CrewPrefabPath
                    + "（跑过一次 PirateCrew/角色/生成职业视觉预制体 吗？），角色 " + name + " 未摆放。");
                return null;
            }

            var crewRoot = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            crewRoot.name = name;
            crewRoot.transform.SetParent(parent);
            crewRoot.transform.localPosition = feetPosition + new Vector3(0f, CrewRootToFeetOffset, 0f);
            crewRoot.transform.localRotation = Quaternion.Euler(0f, yawDegrees, 0f);
            crewRoot.transform.localScale = prefab.transform.localScale;   // 预制体的根缩放口径照搬

            // 先**完全解包**成普通场景对象：对预制体实例直接 DestroyImmediate 组件，
            // 实测**删不掉 Rigidbody 与 PirateBase**（场景里 m_RemovedComponents 只记下了
            // BoxCollider 与三个 MonoBehaviour，那两个悄悄留了下来——`[RequireComponent]`
            // 关系下的组件会被 Unity 重新补回来）。解包成普通对象后，删组件就是普通的场景操作。
            if (PrefabUtility.IsPartOfPrefabInstance(crewRoot))
                PrefabUtility.UnpackPrefabInstance(crewRoot, PrefabUnpackMode.Completely,
                    InteractionMode.AutomatedAction);

            for (int pass = 0; pass < 3; pass++)
            {
                int removed = 0;
                foreach (Component component in crewRoot.GetComponentsInChildren<Component>(true))
                {
                    if (component is Transform || component is MeshFilter || component is MeshRenderer)
                        continue;
                    Object.DestroyImmediate(component);
                    removed++;
                }
                if (removed == 0)
                    break;
            }

            // 残留断言：这条路的失效方式是"场景在编辑器里看着对、进播放器才露馅"，
            // 所以剥完当场核一遍——有残留就报错点名，别等到出图看不见角色再回头查。
            var leftovers = new System.Collections.Generic.List<string>();
            foreach (Component component in crewRoot.GetComponentsInChildren<Component>(true))
            {
                if (component is Transform || component is MeshFilter || component is MeshRenderer)
                    continue;
                leftovers.Add(component.GetType().Name + "@" + component.gameObject.name);
            }
            if (leftovers.Count > 0)
            {
                Debug.LogError(logTag + " 角色 " + name + " 剥组件后仍有残留："
                    + string.Join("、", leftovers) + " —— 这些组件会在播放器里动这个物体"
                    + "（Rigidbody 会自由落体、PirateBase 会按战斗网格重摆设），必须清掉。");
            }

            // 接触阴影面片是半透明的，本路径的物体材质不参与混合，索性删掉。
            Transform contactShadow = crewRoot.transform.Find("Visual/ContactShadow");
            if (contactShadow == null)
                contactShadow = crewRoot.transform.Find("ContactShadow");
            if (contactShadow != null)
                Object.DestroyImmediate(contactShadow.gameObject);

            // 换材质：Body（圆台柱）→ 阵营色，Head（圆球）→ 木色。
            // 传 null = 保留预制体自己的游戏材质（与云海/战斗关单位同一份）；
            // bodyTint 走 MPB 只盖 _BaseColor，红/蓝两队共用同一份材质资产。
            int swapped = 0;
            foreach (MeshRenderer renderer in crewRoot.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (renderer.name == "Body")
                {
                    if (bodyMaterial != null)
                    {
                        renderer.sharedMaterial = bodyMaterial;
                        swapped++;
                    }
                    if (bodyTint.HasValue)
                    {
                        var block = new MaterialPropertyBlock();
                        renderer.GetPropertyBlock(block);
                        block.SetColor(MaterialProps.BaseColor, bodyTint.Value);
                        renderer.SetPropertyBlock(block);
                    }
                }
                else if (renderer.name == "Head" && headMaterial != null)
                {
                    renderer.sharedMaterial = headMaterial;
                    swapped++;
                }
            }

            if (bodyMaterial != null && headMaterial != null && swapped < 2)
            {
                Debug.LogError(logTag + " 单位预制体的 Body/Head renderer 没有认全（只换了 "
                    + swapped + " 个）——本路径的材质没挂上，角色会以旧材质出现在试点里。"
                    + " 请核对预制体层级是否仍为 Visual/BodyPivot/TorsoPivot/Body + HeadPivot/Head。");
            }

            LogCrewPlacement(crewRoot, name, feetPosition, logTag);
            return crewRoot;
        }

        /// <summary>
        /// 角色摆放自检（每个角色打一行）。**为什么要打**：预制体实例化 + 剥组件这条路上，
        /// "材质换了但画面上没有"这类问题只能靠世界包围盒判断——是位置错了、缩放到 0 了，
        /// 还是 renderer 被禁用了，一行日志就分得清（光看图分不清）。
        /// </summary>
        static void LogCrewPlacement(GameObject crewRoot, string name, Vector3 feetPosition, string logTag)
        {
            var report = new System.Text.StringBuilder();
            report.Append(logTag).Append(" 角色 ").Append(name)
                .Append("：意图脚底 y=").Append(feetPosition.y.ToString("0.###"));

            foreach (MeshRenderer renderer in crewRoot.GetComponentsInChildren<MeshRenderer>(true))
            {
                Bounds b = renderer.bounds;
                report.Append("\n    ").Append(renderer.name)
                    .Append(" 启用=").Append(renderer.enabled)
                    .Append(" 活动=").Append(renderer.gameObject.activeInHierarchy)
                    .Append(" 材质=").Append(renderer.sharedMaterial != null ? renderer.sharedMaterial.name : "<无>")
                    .Append(" 网格=").Append(renderer.GetComponent<MeshFilter>() != null
                        && renderer.GetComponent<MeshFilter>().sharedMesh != null
                        ? renderer.GetComponent<MeshFilter>().sharedMesh.name : "<无>")
                    .Append(" 世界包围盒 中心=").Append(b.center.ToString("0.###"))
                    .Append(" 尺寸=").Append(b.size.ToString("0.###"));
            }

            Debug.Log(report.ToString());
        }

        // ------------------------------------------------------------------
        // 调试场自由镜头
        // ------------------------------------------------------------------

        /// <summary>调试场显示相机的裁剪面（与战斗主相机同源，统一口径）。</summary>
        public const float DebugCameraNearClip = PirateCrew.Battle.CameraFraming.OrthoNearClip;

        /// <summary>调试场显示相机的远裁剪（与战斗主相机同源）。</summary>
        public const float DebugCameraFarClip = PirateCrew.Battle.CameraFraming.OrthoFarClip;

        /// <summary>
        /// 给调试场显示相机挂**统一自由镜头**（<see cref="PirateCrew.Debugging.DebugOrbitCamera"/>）：
        /// 右键方位 / WASD 平移 / 滚轮裁剪缩放，手感与战斗自由镜头同源。
        /// <paramref name="yawDegrees"/> 省略（NaN）时按当前机位反推，保持装配出的初始构图；
        /// 传 0 = 实机基准方位 45°（Mech 两场从镜像对角线对齐回实机视角）。
        /// </summary>
        public static PirateCrew.Debugging.DebugOrbitCamera AttachDebugOrbit(
            GameObject cameraGo, Vector3 focusPoint, float yawDegrees = float.NaN)
        {
            var orbit = cameraGo.GetComponent<PirateCrew.Debugging.DebugOrbitCamera>();
            if (orbit == null)
                orbit = cameraGo.AddComponent<PirateCrew.Debugging.DebugOrbitCamera>();

            Vector3 offset = cameraGo.transform.position - focusPoint;
            float distance = Mathf.Max(1f, offset.magnitude);
            float yaw = float.IsNaN(yawDegrees) ? YawOf(offset) : yawDegrees;
            orbit.Configure(focusPoint, yaw, PixelartPilotScene.PitchDegrees, distance);
            return orbit;
        }

        /// <summary>机位偏移（焦点→相机）→ 战斗口径 yaw（0 = 实机基准方位 45°）。</summary>
        static float YawOf(Vector3 offset)
        {
            float worldAzimuth = Mathf.Atan2(offset.x, offset.z) * Mathf.Rad2Deg;
            return Mathf.Repeat(worldAzimuth - PixelartPilotScene.AzimuthDegrees + 180f, 360f) - 180f;
        }

        // ------------------------------------------------------------------
        // Build Settings 登记
        // ------------------------------------------------------------------

        /// <summary>
        /// 把场景写进 Build Settings（编辑器里 Play / 按名 LoadScene 用）。
        ///
        /// 【为什么走文本直改而不是 SerializedObject】`EditorBuildSettingsScene.guid` 在 2022.3 是
        /// <c>GUID</c> **结构体**而不是字符串——用 <c>SerializedProperty.stringValue</c> 读它直接抛
        /// "type is not a supported string value"，而异常发生在写完 path 之前，于是**插进去了半条脏记录**
        /// （旧条目变成两条、新场景反而没进去，且只在日志里留一行异常）。这类"默默不生效"的活走 YAML 直改。
        ///
        /// 【实现口径】先找**最后一条 guid 行**（每个场景条目的末行），在它之后插入完整的三行条目；
        /// 幂等靠"文本里已有该 path 就跳过"；写完**读文件回验**并把条数打进日志——
        /// 注册这类"默默不生效"的活，不读回等于没做。
        /// 播放器出包不受本文件影响：`BuildScript` 是显式把场景集传给 <c>BuildPlayerOptions</c> 的。
        /// </summary>
        public static void RegisterScene(string scenePath, string logTag)
        {
            // 【不要无条件 ImportAsset】场景是装配器刚 `SaveScene` 保存、且**仍在编辑器里打开**的
            // 同一个资产。真编辑器里对打开的场景强制重导，会让 Unity 的外部修改自检把这次导入
            // 判成「磁盘被外部改了」，弹模态框 `The open scene(s) have been modified externally`
            // 并卡死主线程——命令桥轮询也在主线程，后续命令全堵。batchmode 不弹对话框，所以
            // 无头路径看不出来。guid 在 SaveScene 后通常已由 AssetDatabase 登记；只有首次新建
            // 场景（.meta 还不存在）才补一次同步导入。
            string guid = AssetDatabase.AssetPathToGUID(scenePath);
            if (string.IsNullOrEmpty(guid))
            {
                AssetDatabase.ImportAsset(scenePath);
                guid = AssetDatabase.AssetPathToGUID(scenePath);
            }

            if (string.IsNullOrEmpty(guid))
            {
                Debug.LogError(logTag + " 场景 guid 解析失败：" + scenePath);
                return;
            }

            // File IO 必须绝对路径（batchmode 下相对路径按进程 CWD 解析）。
            string abs = Path.GetFullPath(Path.Combine(
                Application.dataPath, "..", "ProjectSettings/EditorBuildSettings.asset")).Replace('\\', '/');

            string text;
            try
            {
                text = File.ReadAllText(abs);
            }
            catch (System.Exception e)
            {
                Debug.LogError(logTag + " 读 EditorBuildSettings.asset 失败：" + e.Message);
                return;
            }

            if (!text.Contains("path: " + scenePath))
            {
                string newline = text.Contains("\r\n") ? "\r\n" : "\n";
                System.Text.RegularExpressions.MatchCollection guids =
                    System.Text.RegularExpressions.Regex.Matches(text, @"guid: [0-9a-f]{32}");
                if (guids.Count == 0)
                {
                    Debug.LogError(logTag + " EditorBuildSettings 里找不到任何场景条目，未注册。");
                    return;
                }

                System.Text.RegularExpressions.Match last = guids[guids.Count - 1];
                string entry = newline + "  - enabled: 1" + newline + "    path: " + scenePath
                    + newline + "    guid: " + guid;
                text = text.Insert(last.Index + last.Length, entry);
                File.WriteAllText(abs, text);
            }

            // 读回验证。
            string[] verify = File.ReadAllLines(abs);
            int registered = 0;
            bool found = false;
            foreach (string line in verify)
            {
                if (!line.TrimStart().StartsWith("path:", System.StringComparison.Ordinal))
                    continue;
                registered++;
                if (line.Contains(scenePath))
                    found = true;
            }

            if (!found)
            {
                Debug.LogError(logTag + " 注册回验失败：Build Settings 里没有 " + scenePath
                    + "（现有 " + registered + " 条）。请手工核对 ProjectSettings/EditorBuildSettings.asset。");
            }
            else
            {
                Debug.Log(logTag + " Build Settings 注册回验通过：" + scenePath
                    + "，共 " + registered + " 条场景。");
            }

            // 【不要在这里 Refresh】EditorBuildSettings.asset 在 ProjectSettings/ 下，不属于
            // AssetDatabase 的 Assets 域——刷新不会导入它，只会把刚保存的打开场景再导入一遍
            // （同一份日志里能数到该场景连续两次 `Start importing`，就是本次导入 + 上一次
            // ImportAsset 各一次）。ProjectSettings 的改动由编辑器自身的文件监控生效。
        }

        // ------------------------------------------------------------------
        // 小工具
        // ------------------------------------------------------------------

        /// <summary>
        /// sRGB hex（Gamma 空间直存）→ Color，口径同 SceneArtPalette。
        /// **带不带 `#` 都收**：文档里写色值几乎都带 `#`（`#DE524D`），装配代码里不带——
        /// 两种写法混用时 `int.Parse(HexNumber)` 会抛 FormatException 并把整条装配打断
        /// （实测踩过：`CrewRed` 在文档里抄了带 `#` 的写法，装配在材质那一步整条挂掉，
        /// 报错是 `FormatException: Input string was not in a correct format`）。
        /// </summary>
        public static Color Hex(string hex)
        {
            if (string.IsNullOrEmpty(hex))
            {
                Debug.LogError("[PixelartStageKit] Hex 收到空串，返回白色占位。");
                return Color.white;
            }

            // 解析口径落在运行时的工厂里（游戏本体与编辑器侧必须同一个读法），这里只补空串这道闸。
            return PixelartMaterialFactory.Hex(hex);
        }

        public static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path))
                return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
