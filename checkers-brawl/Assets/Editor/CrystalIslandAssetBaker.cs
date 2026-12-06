using System.Collections.Generic;
using CheckersBrawl.Core;
using CheckersBrawl.Rendering;
using CheckersBrawl.Rendering.Pixelart;
using CheckersBrawl.SceneArt;
using CheckersBrawl.SceneArt.CloudSea;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using MaterialProps = CheckersBrawl.Rendering.RenderGlobals.MaterialProps;

namespace CheckersBrawl.EditorTools
{
    /// <summary>
    /// 晶体岛整场件（<c>CrystalIsland.fbx</c> → **自包含** <c>CrystalIsland.prefab</c>）的编辑器烘焙器。
    ///
    /// 【内容来自哪】<c>tools/blender/scene/crystal/assemble_crystal.py</c> 出库的 FBX：
    ///   海床 / 水面直接复用云海套件的建模函数（对象名沿用云海分流契约），晶体件是新套件
    ///   「水里长出来的全晶体小岛」（大型彩色尖晶 + 平顶跳台 + 水下岛基 + 岛缘尖晶），
    ///   小金锭 / 小铁锭是参照库 GoldIngot 网格换材质（金 = Kit_Brass、铁 = Kit_Iron）。
    ///
    /// 【着色路线（按对象名 / 材质名）】
    ///   · <c>Cloud_Sea_Surface</c> → 云海清澈水 shader（复用现成资产 Cloud_WaterSurface.mat）；
    ///   · <c>Cloud_Sea_Bed</c>     → 云海海床 shader（复用 Cloud_Sand_Seabed.mat）；
    ///   · 材质名 <c>Crystal_*</c>  → 本路径新 shader <c>PixelCrystal</c>（云海家族定色画法）；
    ///   · 材质名 <c>Kit_Brass</c> / <c>Kit_Iron</c> → PostLineToonLit 金属配方（金 / 铁锭）。
    ///   水面 / 海床材质直接复用云海材质资产：观感参数归那一侧，改水色/沙纹不必重烘本件。
    ///
    /// 【根组件】<see cref="CloudSeaWater"/>（水面高度 / 岛影波全局下发）与
    ///   <see cref="SceneSunShadow"/>（本关主光硬阴影；与云海同一套岛影口径）。
    ///   预制体根上挂，FBX 重导入不触碰组件层。
    ///
    /// 【入口】
    ///   菜单: CheckersBrawl/烘焙/晶体岛场景件
    ///   无头: -executeMethod CheckersBrawl.EditorTools.CrystalIslandAssetBaker.BuildAll
    ///
    /// 【注意】这是新关卡原型的场景件，**尚未登记为可玩关卡**：没有写进
    ///   <see cref="CheckersBrawl.Battle.RuntimeSceneArt"/>（等关卡数据与样板件号段定案再接）。
    /// </summary>
    public static class CrystalIslandAssetBaker
    {
        const string LogTag = "[CrystalIslandBaker]";

        /// <summary>Blender crystal kit 出库件（assemble_crystal.py 的 FBX 落点）。</summary>
        const string ModelPath = "Assets/Art/Models/SceneKit/CrystalIsland.fbx";

        /// <summary>烘焙产物（自包含 prefab：材质已换好、根挂云海运行时组件）。</summary>
        const string PrefabPath = "Assets/Art/Models/SceneKit/CrystalIsland.prefab";

        /// <summary>晶体材质资产目录（按源材质名一文件，幂等）。</summary>
        const string MaterialFolder = "Assets/Art/Materials/Crystal";

        /// <summary>云海现成材质：清澈海面 / 海床 / 深海底板（观感参数归云海侧）。</summary>
        const string ClearWaterPath = "Assets/Art/Materials/CloudSea/Cloud_WaterSurface.mat";
        const string SeabedPath = "Assets/Art/Materials/CloudSea/Cloud_Sand_Seabed.mat";
        const string SeabedDeepPath = "Assets/Art/Materials/CloudSea/Cloud_SeabedDeep.mat";

        /// <summary>水面材质队列 = Transparent + 1（URP 标准透明档收件下界 3001，云海同口径）。</summary>
        const int TransparentQueueStandard = 3001;

        /// <summary>晶体材质名前缀（Blender 侧 style_tokens 的 Crystal_* 槽）。</summary>
        const string CrystalMaterialPrefix = "Crystal_";

        /// <summary>晶面棱线材质（独立细带；unlit 低 alpha 深色）。</summary>
        const string SeamMaterialName = "Crystal_Seam";

        /// <summary>宝石外轮廓壳材质（反向外扩壳；unlit 近黑）。</summary>
        const string OutlineMaterialName = "Crystal_Outline";

        /// <summary>
        /// 五档色 palettes：原作值（抽帧实测 / 开源工程默认），resolved 后按
        /// [deep, mid, bright, hot, cream] 写入宝石材质。红宝沿用开源工程默认
        /// （与抽帧实测 #540030 / #A8003C / #FCF0D8 同族）。
        /// </summary>
        static readonly Dictionary<string, Color[]> GemPalettes = new Dictionary<string, Color[]>
        {
            { "Crystal_Ruby",     new[] { Hex(0x540030), Hex(0xA8003C), Hex(0xDB1B49), Hex(0xF16A61), Hex(0xFCF0D8) } },
            { "Crystal_Sapphire", new[] { Hex(0x0C0C48), Hex(0x183090), Hex(0x2E5BFF), Hex(0x6FA8FF), Hex(0xF0F0FC) } },
            { "Crystal_Emerald",  new[] { Hex(0x003018), Hex(0x0C603C), Hex(0x14A060), Hex(0x4FD08A), Hex(0xF0FCD8) } },
            { "Crystal_Amethyst", new[] { Hex(0x2A0A48), Hex(0x5A1F9E), Hex(0x8B3FE8), Hex(0xC08CFF), Hex(0xF6ECFF) } },
            { "Crystal_Topaz",    new[] { Hex(0x4A2A00), Hex(0xA86200), Hex(0xF0A32A), Hex(0xFFD06A), Hex(0xFFF4D6) } },
            { "Crystal_Diamond",  new[] { Hex(0x0A1630), Hex(0x2A4568), Hex(0x6F92B8), Hex(0xB8D4E8), Hex(0xF4FAFF) } },
        };

        static Color Hex(int rgb)
        {
            return new Color(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f,
                (rgb & 0xFF) / 255f, 1f);
        }

        /// <summary>
        /// 四色色散（原作 disp_purple / disp_magenta / disp_orange / disp_yellow）。
        /// 值取参考视频成品帧实测（±10 级）。
        /// </summary>
        static readonly Dictionary<string, Color[]> GemDispersion = new Dictionary<string, Color[]>
        {
            { "Crystal_Ruby",     new[] { Hex(0xC06CFC), Hex(0xFC489C), Hex(0xF07800), Hex(0xFFD060) } },
            { "Crystal_Sapphire", new[] { Hex(0x8C7CF0), Hex(0xCCB4FC), Hex(0xC08040), Hex(0xF0FCFC) } },
            { "Crystal_Emerald",  new[] { Hex(0x48E0D0), Hex(0x60F0C0), Hex(0xF0C040), Hex(0xE4FCD8) } },
            { "Crystal_Amethyst", new[] { Hex(0x8454D8), Hex(0xFC60C0), Hex(0xF0A050), Hex(0xF0F0F0) } },
            { "Crystal_Topaz",    new[] { Hex(0xC06CFC), Hex(0xFC60C0), Hex(0xF0A32A), Hex(0xFFD06A) } },
            { "Crystal_Diamond",  new[] { Hex(0xB48CFF), Hex(0xFC6CA8), Hex(0xFCA03C), Hex(0xFCE070) } },
        };

        /// <summary>折射率（原作按宝石种类给；钻石 2.42、祖母绿 1.58）。</summary>
        static readonly Dictionary<string, float> GemIor = new Dictionary<string, float>
        {
            { "Crystal_Ruby", 1.76f },
            { "Crystal_Sapphire", 1.77f },
            { "Crystal_Emerald", 1.58f },
            { "Crystal_Amethyst", 1.54f },
            { "Crystal_Topaz", 1.62f },
            { "Crystal_Diamond", 2.42f },
        };

        /// <summary>表外宝石的兜底：按固有色派生五档（deep/mid/bright 同色相，cream 米白）。</summary>
        static Color[] DerivePalette(Color color)
        {
            return new[]
            {
                new Color(color.r * 0.28f, color.g * 0.20f, color.b * 0.34f, 1f),
                new Color(color.r * 0.55f, color.g * 0.32f, color.b * 0.55f, 1f),
                color,
                Color.Lerp(color, Color.white, 0.42f),
                new Color(0.99f, 0.96f, 0.87f, 1f),
            };
        }

        /// <summary>金属件材质名（金 / 铁锭 = 同一参考网格换材质）。</summary>
        static readonly HashSet<string> MetalNames = new HashSet<string> { "Kit_Brass", "Kit_Iron" };

        [MenuItem("CheckersBrawl/烘焙/晶体岛场景件")]
        public static void BuildAll()
        {
            AssetDatabase.Refresh();
            var problems = new List<string>();

            EnsureModelImporter(problems);
            Shader crystalShader = PixelartShaders.Load(RenderGlobals.CrystalShaderName);
            Shader seamShader = PixelartShaders.Load(RenderGlobals.GemSeamShaderName);
            Shader outlineShader = PixelartShaders.Load(RenderGlobals.GemOutlineShaderName);
            Shader toonLit = PixelartShaders.Load(RenderGlobals.ToonLitShaderName);
            Material clearWater = AssetDatabase.LoadAssetAtPath<Material>(ClearWaterPath);
            Material seabed = AssetDatabase.LoadAssetAtPath<Material>(SeabedPath);
            Material seabedDeep = AssetDatabase.LoadAssetAtPath<Material>(SeabedDeepPath);
            if (crystalShader == null)
                problems.Add("晶体 shader 摸不到：" + RenderGlobals.CrystalShaderName
                    + "（Resources/PixelartShaders/PixelCrystal.shader 未编译？）。");
            if (seamShader == null)
                problems.Add("棱线 shader 摸不到：" + RenderGlobals.GemSeamShaderName);
            if (outlineShader == null)
                problems.Add("轮廓 shader 摸不到：" + RenderGlobals.GemOutlineShaderName);
            if (toonLit == null)
                problems.Add("物体 shader 摸不到：" + RenderGlobals.ToonLitShaderName);
            if (clearWater == null)
                problems.Add("缺海面材质 " + ClearWaterPath + "（先跑过一次云海烘焙？）。");
            if (seabed == null)
                problems.Add("缺海床材质 " + SeabedPath + "（先跑过一次云海烘焙？）。");

            GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            if (model == null)
                problems.Add("缺 " + ModelPath + "（先跑 tools/blender/scene/crystal/assemble_crystal.py 出库）。");

            bool prefabSaved = false;
            int swapped = 0;
            if (problems.Count == 0)
            {
                var root = (GameObject)PrefabUtility.InstantiatePrefab(model);
                root.name = "CrystalIsland";

                if (clearWater.renderQueue < TransparentQueueStandard)
                {
                    clearWater.renderQueue = TransparentQueueStandard;
                    EditorUtility.SetDirty(clearWater);
                }

                swapped = SwapMaterials(root, crystalShader, seamShader, outlineShader, toonLit,
                    clearWater, seabed, seabedDeep, problems);
                EnsureComponent<CloudSeaWater>(root);
                EnsureComponent<SceneSunShadow>(root);

                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath, out prefabSaved);
                Object.DestroyImmediate(root);
                if (!prefabSaved)
                    problems.Add("prefab 保存失败：" + PrefabPath);
            }

            if (prefabSaved)
                VerifySavedPrefab(crystalShader, toonLit, clearWater, seabed, problems);
            AssetDatabase.SaveAssets();
            Debug.Log(LogTag + " 烘焙完成：换装 renderer " + swapped + " 个；prefab → " + PrefabPath + "。");

            if (problems.Count > 0)
            {
                for (int i = 0; i < problems.Count; i++)
                    Debug.LogError(LogTag + " " + problems[i]);
                throw new System.InvalidOperationException(LogTag + " 带 " + problems.Count
                    + " 个问题收口（见上方报错），修完重跑。");
            }
        }

        /// <summary>FBX 导入参数显式化（与云海件同口径：读内嵌材质取色、吃根单位、烘轴向转换）。</summary>
        static void EnsureModelImporter(List<string> problems)
        {
            EnsureModelImporter(ModelPath, problems);
        }

        /// <summary>对任意 FBX 路径套同一套导入参数（宝石板复用）。</summary>
        internal static void EnsureModelImporter(string path, List<string> problems)
        {
            var importer = AssetImporter.GetAtPath(path) as ModelImporter;
            if (importer == null)
            {
                problems.Add("FBX 缺失或不可导入：" + path
                    + "（先跑 tools/blender/scene/crystal/ 下的出库脚本）。");
                return;
            }

            if (importer.materialImportMode != ModelImporterMaterialImportMode.ImportStandard
                || !importer.useFileScale || !importer.bakeAxisConversion || !importer.isReadable)
            {
                importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
                importer.useFileScale = true;
                importer.bakeAxisConversion = true;
                // 宝石 shader 要在烘焙时从网格提取晶面平面表 → 网格必须可读。
                importer.isReadable = true;
                importer.SaveAndReimport();
            }
        }

        /// <summary>逐 renderer 逐槽换装：水/海床按对象名；宝石/棱线/轮廓/沙/金属按材质名分流。</summary>
        internal static int SwapMaterials(GameObject root, Shader crystalShader, Shader seamShader,
            Shader outlineShader, Shader toonLit, Material clearWater, Material seabed,
            Material seabedDeep, List<string> problems)
        {
            EnsureFolder(MaterialFolder);
            int swapped = 0;
            foreach (MeshRenderer renderer in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (renderer.gameObject.name == CloudSeaPath.SeaSurfaceObjectName)
                {
                    renderer.sharedMaterial = clearWater;
                    swapped++;
                    continue;
                }

                if (renderer.gameObject.name == CloudSeaPath.SeaBedObjectName)
                {
                    // 海床渲染器有两个槽：槽 0 = 近处沙床，槽 1 = 细节网格外的深海底板
                    // （mod_sea 的 _flat_frame，材质 Cloud_SeabedDeep）。两槽分别落云海现成材质。
                    Material[] bedSlots = renderer.sharedMaterials;
                    for (int i = 0; i < bedSlots.Length; i++)
                        bedSlots[i] = i == 0 || seabedDeep == null ? seabed : seabedDeep;
                    renderer.sharedMaterials = bedSlots;
                    swapped++;
                    continue;
                }

                Material[] slots = renderer.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < slots.Length; i++)
                {
                    Material source = slots[i];
                    if (source == null)
                    {
                        problems.Add("空材质槽：" + renderer.gameObject.name + "（槽 " + i + "）。");
                        continue;
                    }

                    Material target;
                    if (MetalNames.Contains(source.name))
                        target = EnsureMetalMaterial(source, toonLit, problems);
                    else if (source.name == SeamMaterialName)
                        target = EnsureGemSeamMaterial(source, seamShader, problems);
                    else if (source.name == OutlineMaterialName)
                        target = EnsureGemOutlineMaterial(source, outlineShader, problems);
                    else if (source.name == "Beach_Sand" || source.name == "Beach_WetSand"
                        || source.name == "Cloud_Sand")
                        target = EnsureSandMaterial(source, toonLit, problems);
                    else if (source.name.StartsWith(CrystalMaterialPrefix, System.StringComparison.Ordinal))
                        target = EnsureGemBodyMaterial(renderer, i, source, crystalShader, problems);
                    else
                    {
                        problems.Add("未登记的材质 \"" + source.name + "\"（" + renderer.gameObject.name
                            + "）——本件只认 Crystal_* / Crystal_Seam / Crystal_Outline / Kit_Brass / Kit_Iron"
                            + " 与水面/海床对象名。");
                        continue;
                    }

                    if (target == null || ReferenceEquals(slots[i], target))
                        continue;
                    slots[i] = target;
                    changed = true;
                }

                if (changed)
                {
                    renderer.sharedMaterials = slots;
                    swapped++;
                }
            }
            return swapped;
        }

        /// <summary>
        /// 宝石本体材质：**逐宝石**一份（facet_planes / 物体空间光源都是逐网格数据）。
        /// 移植原作 gem.gdshader 的抛光路径：从网格提取全部晶面平面 → 128×1 浮点纹理；
        /// 光源方向按参考相机写进物体空间。
        /// </summary>
        static Material EnsureGemBodyMaterial(MeshRenderer renderer, int slot, Material source,
            Shader shader, List<string> problems)
        {
            string key = renderer.gameObject.name + "_" + source.name;
            string path = MaterialFolder + "/" + key + ".mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader) { name = key };
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.shader = shader;

            if (!GemPalettes.TryGetValue(source.name, out Color[] ramp))
            {
                if (!PixelartMaterialFactory.TryGetAlbedo(source, out Color color))
                {
                    problems.Add("宝石材质 \"" + source.name + "\" 取不到源色，也没有登记五档色。");
                    return null;
                }
                ramp = DerivePalette(color);
            }
            mat.SetColor("_DeepColor", ramp[0]);
            mat.SetColor("_MidColor", ramp[1]);
            mat.SetColor("_BrightColor", ramp[2]);
            mat.SetColor("_HotColor", ramp[3]);
            mat.SetColor("_CreamColor", ramp[4]);

            Color[] disp = GemDispersion.TryGetValue(source.name, out Color[] d)
                ? d : new[] { Hex(0xB48CFF), Hex(0xFC6CA8), Hex(0xFCA03C), Hex(0xFCE070) };
            mat.SetColor("_DispPurple", disp[0]);
            mat.SetColor("_DispMagenta", disp[1]);
            mat.SetColor("_DispOrange", disp[2]);
            mat.SetColor("_DispYellow", disp[3]);

            // 原作 tanzanite.tscn 的抛光参数档（逐宝石差异后续再调）。
            mat.SetFloat("_Ior", GemIor.TryGetValue(source.name, out float ior) ? ior : 1.76f);
            mat.SetFloat("_PolishContrast", 1.03f);
            mat.SetFloat("_PolishCreamGain", 0.44f);
            mat.SetFloat("_PolishRimGain", 0.75f);
            mat.SetFloat("_FireStrength", 0.20f);
            mat.SetFloat("_InternalContrast", 0.63f);
            mat.SetFloat("_ReturnStrength", 0.55f);
            mat.SetFloat("_ColorCharacter", 0.58f);
            mat.SetFloat("_PavilionDetail", 0.60f);
            mat.SetFloat("_FacetJitter", 0.06f);
            mat.SetFloat("_LightGain", 1.0f);
            mat.SetFloat("_TableGloss", 1.0f);
            mat.SetFloat("_SlabMode", 0f);
            mat.SetFloat(MaterialProps.NoOutline, 1f);

            var filter = renderer.GetComponent<MeshFilter>();
            Mesh mesh = filter != null ? filter.sharedMesh : null;
            if (mesh == null)
            {
                problems.Add("宝石 \"" + renderer.gameObject.name + "\" 没有 MeshFilter/sharedMesh。");
                return null;
            }

            Vector4[] planes = ExtractGemPlanes(mesh, slot, problems);
            Texture2D planeTexture = WritePlaneTexture(renderer.gameObject.name, planes);
            mat.SetTexture("_FacetPlanes", planeTexture);
            mat.SetFloat("_PlaneCount", planes.Length);
            ApplyModelLights(mat, renderer.transform);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        /// <summary>从指定 submesh 提取唯一凸面平面（物体空间，法线朝外）。</summary>
        static Vector4[] ExtractGemPlanes(Mesh mesh, int submesh, List<string> problems)
        {
            Vector3[] verts = mesh.vertices;
            int[] tris;
            try
            {
                tris = mesh.GetTriangles(submesh);
            }
            catch (System.Exception)
            {
                problems.Add("网格不可读，取不到晶面平面：" + mesh.name);
                return new Vector4[0];
            }

            Vector3 inside = Vector3.zero;
            for (int i = 0; i < verts.Length; i++)
                inside += verts[i];
            inside /= Mathf.Max(1, verts.Length);

            var planes = new List<Vector4>(128);
            for (int i = 0; i + 2 < tris.Length; i += 3)
            {
                Vector3 a = verts[tris[i]];
                Vector3 b = verts[tris[i + 1]];
                Vector3 c = verts[tris[i + 2]];
                Vector3 n = Vector3.Cross(b - a, c - a);
                float length = n.magnitude;
                if (length < 1e-6f)
                    continue;
                n /= length;
                float dist = Vector3.Dot(n, a);
                // 保证法线朝外：内部点必须在平面负侧。
                if (Vector3.Dot(n, inside) > dist)
                {
                    n = -n;
                    dist = -dist;
                }

                bool duplicate = false;
                for (int p = 0; p < planes.Count; p++)
                {
                    Vector4 q = planes[p];
                    if (Vector3.Dot(new Vector3(q.x, q.y, q.z), n) > 0.9995f
                        && Mathf.Abs(q.w - dist) < 0.002f)
                    {
                        duplicate = true;
                        break;
                    }
                }
                if (!duplicate)
                    planes.Add(new Vector4(n.x, n.y, n.z, dist));
                if (planes.Count >= 256)
                    break;
            }
            return planes.ToArray();
        }

        /// <summary>把平面表写成 RGBAFloat 128×1（滤镜 Point、Clamp），供 shader 逐行求交。</summary>
        static Texture2D WritePlaneTexture(string gemName, Vector4[] planes)
        {
            string path = MaterialFolder + "/" + gemName + "_Planes.asset";
            AssetDatabase.DeleteAsset(path);
            var texture = new Texture2D(256, 1, TextureFormat.RGBAFloat, false, true)
            {
                name = gemName + "_Planes",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
            };
            for (int i = 0; i < 256; i++)
            {
                Vector4 plane = i < planes.Length ? planes[i] : Vector4.zero;
                texture.SetPixel(i, 0, new Color(plane.x, plane.y, plane.z, plane.w));
            }
            texture.Apply(false, false);
            AssetDatabase.CreateAsset(texture, path);
            return texture;
        }

        /// <summary>
        /// 原作光源是**相机空间**的固定方向（key/fill），逐帧转进物体空间。
        /// 这里按相机契约（30° 俯角 / 45° 方位）一次性写进材质；宝石是静态件。
        /// </summary>
        static void ApplyModelLights(Material mat, Transform gem)
        {
            Vector3 toCamera = PixelartPilotScene.CameraDirection(
                PixelartPilotScene.PitchDegrees, PixelartPilotScene.AzimuthDegrees);
            Quaternion cameraRotation = Quaternion.LookRotation(-toCamera, Vector3.up);
            Vector3 keyWorld = cameraRotation * new Vector3(-0.63f, 0.68f, 0.36f);
            Vector3 fillWorld = cameraRotation * new Vector3(0.71f, 0.20f, -0.68f);
            mat.SetVector("_ModelKey", gem.InverseTransformDirection(keyWorld).normalized);
            mat.SetVector("_ModelFill", gem.InverseTransformDirection(fillWorld).normalized);
            mat.SetVector("_ModelView", gem.InverseTransformDirection(toCamera).normalized);
        }

        /// <summary>晶面棱线：unlit 低 alpha 深色（原作抛光态 seam_dark × seam_scale ≈0.07–0.13，本仓 0.30）。</summary>
        static Material EnsureGemSeamMaterial(Material source, Shader shader, List<string> problems)
        {
            string path = MaterialFolder + "/" + SeamMaterialName + ".mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader) { name = SeamMaterialName };
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.shader = shader;
            mat.SetColor("_Color", new Color(0.30f, 0.0f, 0.19f, 1f));
            mat.SetFloat("_Alpha", 0.30f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        /// <summary>宝石外轮廓壳：unlit 近黑（反向外扩壳在 Blender 侧已翻好绕序）。</summary>
        static Material EnsureGemOutlineMaterial(Material source, Shader shader, List<string> problems)
        {
            string path = MaterialFolder + "/" + OutlineMaterialName + ".mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader) { name = OutlineMaterialName };
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.shader = shader;
            mat.SetColor("_Color", new Color(0.05f, 0.04f, 0.07f, 1f));
            EditorUtility.SetDirty(mat);
            return mat;
        }

        /// <summary>沙滩 / 湿沙：不透明 ToonLit，色取源材质；影调乘色改暖沙档（暗面不发蓝灰）。</summary>
        static Material EnsureSandMaterial(Material source, Shader toonLit, List<string> problems)
        {
            Material mat = EnsureOpaqueMaterial(source, toonLit, problems);
            if (mat == null)
                return null;
            mat.SetFloat(MaterialProps.UseToneColors, 1f);
            mat.SetColor(MaterialProps.ShadowColor, new Color(0.55f, 0.46f, 0.34f, 1f));
            mat.SetColor(MaterialProps.HighlightColor, new Color(1.0f, 0.95f, 0.84f, 1f));
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static Material EnsureOpaqueMaterial(Material source, Shader toonLit, List<string> problems)
        {
            if (!PixelartMaterialFactory.TryGetAlbedo(source, out Color color))
            {
                problems.Add("材质 \"" + source.name + "\" 取不到源色。");
                return null;
            }

            // FBX（ImportStandard）把 Blender 的 sRGB 底色转成线性后序列化进 _BaseColor；
            // 本仓 PostLineToonLit 的材质色按显示值直出（同 Hex() 作者口径），不转回来
            // 沙面会整片发暗金（实测 #EAD6A6 → #C09347）。编码走 Core 的共享工具，与云海烘焙器同口径。
            color = SrgbColorSpace.LinearToSrgb(color);
            color.a = 1f;

            string path = MaterialFolder + "/" + source.name + ".mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(toonLit) { name = source.name };
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.shader = toonLit;
            PixelartMaterialFactory.Configure(mat, color, PixelartMaterialFactory.DefaultBandCount);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        /// <summary>金 / 铁锭：PostLineToonLit 配方 + 金属参数（与云海金属件同一口径：0.8 / 1）。</summary>
        static Material EnsureMetalMaterial(Material source, Shader toonLit, List<string> problems)
        {
            if (!PixelartMaterialFactory.TryGetAlbedo(source, out Color color))
            {
                problems.Add("金属材质 \"" + source.name + "\" 取不到源色。");
                return null;
            }

            // 同 EnsureOpaqueMaterial：FBX 底色是线性值，转回显示值再进 Toon 配方（共享 Core 编码工具）。
            color = SrgbColorSpace.LinearToSrgb(color);
            string path = MaterialFolder + "/" + source.name + ".mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(toonLit) { name = source.name };
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.shader = toonLit;
            color.a = 1f;
            PixelartMaterialFactory.Configure(mat, color, PixelartMaterialFactory.DefaultBandCount);
            mat.SetFloat(MaterialProps.Metallic, 0.8f);
            mat.SetFloat(MaterialProps.Smoothness, 1f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static int EnsureComponent<T>(GameObject root) where T : Component
        {
            if (root.GetComponent<T>() != null)
                return 0;
            root.AddComponent<T>();
            return 1;
        }

        /// <summary>保存后复检：每个槽的 shader 必须是分流后的那支（水面队列 ≥ 透明档下界）。</summary>
        static void VerifySavedPrefab(Shader crystalShader, Shader toonLit, Material clearWater,
            Material seabed, List<string> problems)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (prefab == null)
            {
                problems.Add("prefab 保存后读不回：" + PrefabPath);
                return;
            }

            int total = 0, crystals = 0, seams = 0, outlines = 0, metals = 0, water = 0, bed = 0;
            foreach (MeshRenderer renderer in prefab.GetComponentsInChildren<MeshRenderer>(true))
            {
                foreach (Material mat in renderer.sharedMaterials)
                {
                    if (mat == null || mat.shader == null)
                    {
                        problems.Add("prefab 里有空材质槽 / 空 shader：" + renderer.gameObject.name);
                        continue;
                    }

                    total++;
                    string shaderName = mat.shader.name;
                    if (shaderName == RenderGlobals.CrystalShaderName)
                        crystals++;
                    else if (shaderName == RenderGlobals.GemSeamShaderName
                        && mat.name == SeamMaterialName)
                        seams++;
                    else if (shaderName == RenderGlobals.GemOutlineShaderName
                        && mat.name == OutlineMaterialName)
                        outlines++;
                    else if (shaderName == RenderGlobals.ToonLitShaderName)
                        metals++;
                    else if (renderer.gameObject.name == CloudSeaPath.SeaSurfaceObjectName
                        && shaderName == CloudSeaPath.ClearWaterShaderName
                        && mat.renderQueue >= TransparentQueueStandard)
                        water++;
                    else if (renderer.gameObject.name == CloudSeaPath.SeaBedObjectName
                        && shaderName == CloudSeaPath.SeabedShaderName)
                        bed++;
                    else
                        problems.Add("异物 shader：\"" + renderer.gameObject.name + "\" 挂 \"" + mat.name
                            + "\"（" + shaderName + "）。");
                }
            }

            Debug.Log(LogTag + " 口径复检：" + total + " 个材质槽（晶体 " + crystals + " / 棱线 "
                + seams + " / 轮廓 " + outlines + " / 金属 " + metals + " / 海面 " + water
                + " / 海床 " + bed + "）。");
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path))
                return;
            string parent = path.Substring(0, path.LastIndexOf('/'));
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, path.Substring(parent.Length + 1));
        }
    }
}
