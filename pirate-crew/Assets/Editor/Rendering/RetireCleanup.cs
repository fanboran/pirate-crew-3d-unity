using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using PirateCrew.Battle;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace PirateCrew.EditorTools
{
    /// <summary>
    /// CellShade 线物理退役的**资产清理工具**（编辑器专用，batchmode 可直接 -executeMethod 调用）。
    ///
    /// 【只做五件事，每件都是独立入口】
    ///   1. <see cref="StripRetiredComponents"/>：清掉预制体上的「丢失脚本」组件、重存挂了
    ///      <c>PixelartCameraRig</c>（或有丢失脚本）的场景，把已不存在的序列化字段洗掉；
    ///   2. <see cref="FixTrajectoryMaterial"/>：把 <c>Trajectory.mat</c> 就地换到
    ///      <c>PirateCrew/PostLineTransparent</c>（保留 guid）；
    ///   3. <see cref="CensusAssets"/>：全 Assets 引用普查，把没被引用的 .mat / 贴图 / 网格 /
    ///      .asset 清单写到 <c>%TEMP%/render-unify/dead-assets.txt</c>（**只输出，不删**）；
    ///   4. <see cref="DeleteDeadMaterials"/>：按 <c>%TEMP%/render-unify/dead-materials-allow.txt</c>
    ///      白名单逐个删材质（清单外的绝不删）；
    ///   5. <see cref="StripNullRendererFeatures"/>：清掉 URP 渲染器数据资产里的空特性槽
    ///      （<c>m_RendererFeatures</c> 的 <c>fileID: 0</c> 项，含 <c>m_RendererFeatureMap</c>）。
    /// <see cref="RunAll"/> 串起 1→2→3→5（协调者的单次 Unity 冷启动入口）。
    ///
    /// 【为什么不重存全工程】整工程重存会改写大量无关资产的序列化（diff 噪声、丢本地改动）。
    /// 预制体只在真有丢失脚本时另存；场景只在挂了本 rig 脚本或真有丢失脚本时打开再存。
    /// </summary>
    public static class RetireCleanup
    {
        const string TrajectoryMaterialPath = "Assets/Prefabs/PirateCrew/Materials/Trajectory.mat";
        const string DeadAssetsFileName = "dead-assets.txt";
        const string AllowListFileName = "dead-materials-allow.txt";

        /// <summary>总入口：清组件 → 修弹道材质 → 资产普查 → 清渲染器空特性槽 → 落盘。</summary>
        public static void RunAll()
        {
            StripRetiredComponents();
            FixTrajectoryMaterial();
            CensusAssets();
            StripNullRendererFeatures();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[RetireCleanup] RunAll 完成。");
        }

        // ==================================================================
        // a) 清丢失脚本 / 重存受影响资产
        // ==================================================================

        /// <summary>
        /// 预制体：移除「丢失脚本」组件并另存；场景：只对挂了 <c>PixelartCameraRig</c> 或存在
        /// 丢失脚本的场景打开再保存（清掉已删除脚本留下的序列化字段）。
        /// 结束时恢复开始前打开的场景配置（原来没打开场景就不恢复）。
        /// </summary>
        public static void StripRetiredComponents()
        {
            int prefabsScanned = 0, prefabsSaved = 0, prefabComponentsRemoved = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Prefabs" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (string.IsNullOrEmpty(path))
                    continue;
                prefabsScanned++;

                GameObject contents = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    // 逐层查：丢失脚本可能挂在子物体上（BattleRig 的内容换装器就在子物体），
                    // GameObjectUtility 的计数/移除都只作用在传入的这一个 GameObject。
                    int missing = 0;
                    foreach (Transform child in contents.GetComponentsInChildren<Transform>(true))
                        missing += GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(child.gameObject);
                    if (missing <= 0)
                        continue;

                    int removed = 0;
                    foreach (Transform child in contents.GetComponentsInChildren<Transform>(true))
                        removed += GameObjectUtility.RemoveMonoBehavioursWithMissingScript(child.gameObject);
                    if (removed > 0)
                    {
                        PrefabUtility.SaveAsPrefabAsset(contents, path);
                        prefabsSaved++;
                        prefabComponentsRemoved += removed;
                        Debug.Log("[RetireCleanup] 预制体已清丢失脚本：" + path + "（移除 " + removed + " 个组件）");
                    }
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(contents);
                }
            }

            // 全限定：本命名空间有自己的 SceneSetup 类（Assets/Editor/SceneSetup.cs），会挡住 Unity 的同名类型。
            UnityEditor.SceneManagement.SceneSetup[] originalSetup = EditorSceneManager.GetSceneManagerSetup();
            int scenesScanned = 0, scenesSaved = 0;
            string rigGuid = FindScriptGuid("PixelartCameraRig");
            foreach (string guid in AssetDatabase.FindAssets("t:Scene", new[] { "Assets/Scenes" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (string.IsNullOrEmpty(path))
                    continue;
                scenesScanned++;

                bool needsSave = SceneMentionsGuid(path, rigGuid) || SceneHasMissingScript(path);
                if (!needsSave)
                    continue;

                Scene scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                EditorSceneManager.SaveScene(scene);
                scenesSaved++;
                Debug.Log("[RetireCleanup] 场景已重存（洗掉已删除脚本的序列化字段）：" + path);
            }

            // 恢复开始前打开的场景（batchmode 下通常为空 → 不恢复，保持空编辑器）。
            if (originalSetup != null && originalSetup.Length > 0)
                EditorSceneManager.RestoreSceneManagerSetup(originalSetup);

            AssetDatabase.SaveAssets();
            Debug.Log("[RetireCleanup] StripRetiredComponents：预制体扫 " + prefabsScanned
                + "（改 " + prefabsSaved + "，移除组件 " + prefabComponentsRemoved + " 个）；场景扫 "
                + scenesScanned + "（改 " + scenesSaved + "）。");
        }

        static string FindScriptGuid(string scriptName)
        {
            foreach (string guid in AssetDatabase.FindAssets(scriptName + " t:Script"))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (path.EndsWith("/" + scriptName + ".cs"))
                    return guid;
            }
            return null;
        }

        static bool SceneMentionsGuid(string scenePath, string guid)
        {
            if (string.IsNullOrEmpty(guid))
                return false;
            try
            {
                return File.ReadAllText(scenePath).Contains("guid: " + guid);
            }
            catch (IOException)
            {
                return false;
            }
        }

        static readonly Regex ScriptRefRegex = new Regex(
            @"m_Script:\s*\{fileID:\s*-?\d+,\s*guid:\s*([0-9a-fA-F]{32})", RegexOptions.Compiled);

        /// <summary>场景文本里是否引用了已不存在的脚本 GUID（丢失脚本）。</summary>
        static bool SceneHasMissingScript(string scenePath)
        {
            string text;
            try
            {
                text = File.ReadAllText(scenePath);
            }
            catch (IOException)
            {
                return false;
            }

            foreach (Match match in ScriptRefRegex.Matches(text))
            {
                string guid = match.Groups[1].Value;
                if (string.IsNullOrEmpty(AssetDatabase.GUIDToAssetPath(guid)))
                    return true;
            }
            return false;
        }

        // ==================================================================
        // b) 弹道材质换到 PostLineTransparent
        // ==================================================================

        /// <summary>
        /// 把 <c>Trajectory.mat</c> 的内容换成 <see cref="TrajectoryPreview.BuildFallbackMaterial"/>
        /// 的结果，**保留原 guid**（场景/预制体的引用不断）。旧属性名是 <c>_Color</c> 与
        /// <c>_MainTex</c>：旧贴图非空时接到新材质的 <c>_BaseMap</c>。
        /// </summary>
        public static void FixTrajectoryMaterial()
        {
            Material asset = AssetDatabase.LoadAssetAtPath<Material>(TrajectoryMaterialPath);
            if (asset == null)
            {
                Debug.LogError("[RetireCleanup] 找不到 " + TrajectoryMaterialPath + "，未修弹道材质。");
                return;
            }

            // 旧 shader 已删 → material.shader 为 null，HasProperty/GetColor 读不到旧值；
            // 旧属性存在 m_SavedProperties 里，走 SerializedObject 直接读（不依赖 shader）。
            Color baseColor = ReadSavedColor(asset, "_Color", Color.white);
            Texture legacyTexture = ReadSavedTexture(asset, "_MainTex");
            string assetName = asset.name;

            Material tmp = TrajectoryPreview.BuildFallbackMaterial(baseColor);
            if (tmp == null)
            {
                Debug.LogError("[RetireCleanup] TrajectoryPreview.BuildFallbackMaterial 返回 null"
                    + "（PostLineTransparent 取不到？），未修弹道材质。");
                return;
            }

            if (legacyTexture != null)
                tmp.SetTexture("_BaseMap", legacyTexture);

            asset.shader = tmp.shader;
            asset.CopyPropertiesFromMaterial(tmp);
            asset.name = assetName;
            EditorUtility.SetDirty(asset);
            Object.DestroyImmediate(tmp);

            Debug.Log("[RetireCleanup] Trajectory.mat 已换到 " + asset.shader.name
                + "（基色 " + baseColor + "，旧贴图 " + (legacyTexture != null ? "已接 _BaseMap" : "无") + "）。");
        }

        /// <summary>从材质的 m_SavedProperties 里读旧颜色（shader 丢失时 HasProperty/GetColor 不可用）。</summary>
        static Color ReadSavedColor(Material material, string propertyName, Color fallback)
        {
            var serialized = new SerializedObject(material);
            SerializedProperty colors = serialized.FindProperty("m_SavedProperties.m_Colors");
            if (colors == null)
                return fallback;
            for (int i = 0; i < colors.arraySize; i++)
            {
                SerializedProperty entry = colors.GetArrayElementAtIndex(i);
                SerializedProperty key = entry.FindPropertyRelative("first");
                if (key == null || key.stringValue != propertyName)
                    continue;
                SerializedProperty value = entry.FindPropertyRelative("second");
                if (value == null)
                    continue;
                return new Color(
                    value.FindPropertyRelative("r").floatValue,
                    value.FindPropertyRelative("g").floatValue,
                    value.FindPropertyRelative("b").floatValue,
                    value.FindPropertyRelative("a").floatValue);
            }
            return fallback;
        }

        /// <summary>从材质的 m_SavedProperties 里读旧贴图（同上，不依赖 shader 声明）。</summary>
        static Texture ReadSavedTexture(Material material, string propertyName)
        {
            var serialized = new SerializedObject(material);
            SerializedProperty texEnvs = serialized.FindProperty("m_SavedProperties.m_TexEnvs");
            if (texEnvs == null)
                return null;
            for (int i = 0; i < texEnvs.arraySize; i++)
            {
                SerializedProperty entry = texEnvs.GetArrayElementAtIndex(i);
                SerializedProperty key = entry.FindPropertyRelative("first");
                if (key == null || key.stringValue != propertyName)
                    continue;
                SerializedProperty value = entry.FindPropertyRelative("second");
                SerializedProperty texture = value != null
                    ? value.FindPropertyRelative("m_Texture") : null;
                return texture != null ? texture.objectReferenceValue as Texture : null;
            }
            return null;
        }

        // ==================================================================
        // c) 资产引用普查（只输出）
        // ==================================================================

        static readonly string[] ModelExtensions = { ".fbx", ".blend", ".obj", ".dae", ".3ds", ".dxf", ".max", ".ma", ".mb" };

        static readonly string[] TextureExtensions =
            { ".png", ".tga", ".psd", ".jpg", ".jpeg", ".exr", ".hdr", ".tif", ".tiff", ".bmp", ".gif" };

        static readonly string[] RootExtensions =
        {
            ".unity", ".prefab", ".asset", ".mat", ".controller", ".overrideController", ".playable",
            ".spriteatlas", ".spriteatlasv2", ".lighting", ".preset", ".renderTexture", ".cubemap", ".mixer",
            ".anim", ".mask", ".physicMaterial", ".physicsMaterial2D", ".guiskin", ".shadergraph",
            ".shadersubgraph", ".vfx", ".terrainlayer", ".brush", ".flare", ".fontsettings", ".giparams",
        };

        static readonly Regex ResourcesLoadRegex = new Regex(
            @"Resources\.(?:Load|LoadAsync|LoadAll)\s*(?:<[^>]*>)?\s*\(\s*""([^""]+)""",
            RegexOptions.Compiled);

        /// <summary>
        /// 引用普查：被引用集合 = 全部序列化资产的 <see cref="AssetDatabase.GetDependencies(string, bool)"/>
        /// （排除自身）∪ 模型导入产物上 Renderer 的 sharedMaterials ∪ 代码里
        /// <c>Resources.Load*</c> 字面路径命中的 Resources 资产。未被任何一条命中的
        /// .mat / 贴图 / 网格 / .asset 写到 <c>%TEMP%/render-unify/dead-assets.txt</c>。
        /// 每行格式：<c>Assets 相对路径 | 类型 | 备注</c>。只输出，不删。
        /// </summary>
        public static void CensusAssets()
        {
            string root = Path.Combine(Application.dataPath);   // <工程>/Assets
            string projectRoot = Path.GetDirectoryName(root);
            List<string> allFiles = CollectFiles(root);

            var referenced = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);

            // 1) 序列化资产的反查（排除自身）。
            int rootCount = 0;
            foreach (string path in allFiles)
            {
                if (!HasExtension(path, RootExtensions))
                    continue;
                rootCount++;
                string assetPath = ToAssetPath(path, projectRoot);
                string[] deps = AssetDatabase.GetDependencies(assetPath, true);
                foreach (string dep in deps)
                {
                    if (!string.Equals(Normalize(dep), Normalize(assetPath), System.StringComparison.OrdinalIgnoreCase))
                        referenced.Add(Normalize(dep));
                }
            }

            // 2) 模型导入产物上的 Renderer 材质（按名外挂的引用 grep 不到，必须 Load 后看对象）。
            int modelCount = 0;
            foreach (string path in allFiles)
            {
                if (!HasExtension(path, ModelExtensions))
                    continue;
                modelCount++;
                string assetPath = ToAssetPath(path, projectRoot);
                GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
                if (model == null)
                    continue;
                foreach (Renderer renderer in model.GetComponentsInChildren<Renderer>(true))
                {
                    foreach (Material material in renderer.sharedMaterials)
                    {
                        if (material == null)
                            continue;
                        string materialPath = AssetDatabase.GetAssetPath(material);
                        if (!string.IsNullOrEmpty(materialPath))
                            referenced.Add(Normalize(materialPath));
                    }
                }
            }

            // 3) 代码里的 Resources.Load* 字面路径 → Resources 下资产。
            int resourcesHits = 0;
            foreach (string path in allFiles)
            {
                if (!path.EndsWith(".cs", System.StringComparison.OrdinalIgnoreCase))
                    continue;
                string text;
                try
                {
                    text = File.ReadAllText(path);
                }
                catch (IOException)
                {
                    continue;
                }

                foreach (Match match in ResourcesLoadRegex.Matches(text))
                {
                    string resourcePath = match.Groups[1].Value;
                    resourcesHits += AddResourceReferences(resourcePath, projectRoot, referenced);
                }
            }

            // 4) 候选项判定 + 输出。
            var lines = new List<string>();
            int candidates = 0, dead = 0;
            foreach (string path in allFiles)
            {
                string extension = Path.GetExtension(path).ToLowerInvariant();
                string type = ClassifyCandidate(path, extension);
                if (type == null)
                    continue;
                candidates++;

                string assetPath = Normalize(ToAssetPath(path, projectRoot));
                if (referenced.Contains(assetPath))
                    continue;

                dead++;
                string note;
                if (assetPath.StartsWith("Assets/TextMesh Pro/", System.StringComparison.OrdinalIgnoreCase))
                    note = "TMP 自带资源（不计本仓死内容）";
                else if (assetPath.Contains("/Editor/") && assetPath.EndsWith(".asset", System.StringComparison.OrdinalIgnoreCase))
                    note = "编辑器工具配置（未被引用，人工确认）";
                else
                    note = "序列化引用与 Resources 路径均未命中";
                lines.Add(assetPath + " | " + type + " | " + note);
            }

            lines.Sort(System.StringComparer.OrdinalIgnoreCase);
            string outDir = TempDir();
            string outFile = Path.Combine(outDir, DeadAssetsFileName);
            File.WriteAllLines(outFile, lines, new UTF8Encoding(false));

            Debug.Log("[RetireCleanup] CensusAssets：序列化资产 " + rootCount + "、模型 " + modelCount
                + "、Resources 字面命中 " + resourcesHits + "；候选 " + candidates + "、未引用 " + dead
                + "。清单 → " + outFile);
            Debug.Log("[RetireCleanup] 未覆盖：运行时拼出来的 Resources 路径（字符串拼接）与"
                + " Resources.LoadAll 的目录语义只按字面前缀命中，清单末尾请人工复核。");
        }

        static int AddResourceReferences(string resourcePath, string projectRoot, HashSet<string> referenced)
        {
            string relative = resourcePath.Replace('\\', '/').Trim('/');
            string basePath = Path.Combine(projectRoot, "Assets", "Resources", relative);
            int added = 0;

            if (File.Exists(basePath))
            {
                referenced.Add(Normalize(ToAssetPath(basePath, projectRoot)));
                return 1;
            }

            if (Directory.Exists(basePath))
            {
                foreach (string file in Directory.GetFiles(basePath, "*", SearchOption.AllDirectories))
                {
                    if (file.EndsWith(".meta", System.StringComparison.OrdinalIgnoreCase))
                        continue;
                    referenced.Add(Normalize(ToAssetPath(file, projectRoot)));
                    added++;
                }
                return added;
            }

            // Resources.Load 可以省略扩展名：逐个常见扩展名试。
            foreach (string extension in new[] { ".mat", ".asset", ".png", ".prefab", ".shader", ".compute",
                         ".txt", ".json", ".tga", ".psd", ".fbx", ".controller", ".anim", ".wav", ".mp3" })
            {
                string candidate = basePath + extension;
                if (!File.Exists(candidate))
                    continue;
                referenced.Add(Normalize(ToAssetPath(candidate, projectRoot)));
                added++;
            }
            return added;
        }

        static string ClassifyCandidate(string path, string extension)
        {
            if (extension == ".mat")
                return "Material";
            if (HasExtension(path, TextureExtensions))
                return "Texture2D";
            if (extension == ".asset")
            {
                Object asset = AssetDatabase.LoadMainAssetAtPath(ToAssetPath(path, Path.GetDirectoryName(Application.dataPath)));
                return asset != null ? asset.GetType().Name : "ScriptableObject";
            }
            return null;
        }

        static List<string> CollectFiles(string root)
        {
            var files = new List<string>();
            foreach (string file in Directory.GetFiles(root, "*", SearchOption.AllDirectories))
            {
                if (file.EndsWith(".meta", System.StringComparison.OrdinalIgnoreCase))
                    continue;
                files.Add(file.Replace('\\', '/'));
            }
            return files;
        }

        static bool HasExtension(string path, string[] extensions)
        {
            string extension = Path.GetExtension(path).ToLowerInvariant();
            foreach (string candidate in extensions)
            {
                if (extension == candidate)
                    return true;
            }
            return false;
        }

        static string ToAssetPath(string absolutePath, string projectRoot)
        {
            string normalized = absolutePath.Replace('\\', '/');
            string normalizedRoot = projectRoot.Replace('\\', '/');
            if (normalized.StartsWith(normalizedRoot + "/", System.StringComparison.OrdinalIgnoreCase))
                return normalized.Substring(normalizedRoot.Length + 1);
            return normalized;
        }

        static string Normalize(string assetPath)
        {
            return (assetPath ?? string.Empty).Replace('\\', '/');
        }

        static string TempDir()
        {
            string dir = Path.Combine(Path.GetTempPath(), "render-unify");
            Directory.CreateDirectory(dir);
            return dir;
        }

        // ==================================================================
        // d) 按白名单删材质
        // ==================================================================

        /// <summary>
        /// 读 <c>%TEMP%/render-unify/dead-materials-allow.txt</c>（每行一个 Assets 相对路径），
        /// 逐个 <see cref="AssetDatabase.DeleteAsset"/>。清单外的绝不删；文件不存在直接报错返回。
        /// </summary>
        public static void DeleteDeadMaterials()
        {
            string allowFile = Path.Combine(TempDir(), AllowListFileName);
            if (!File.Exists(allowFile))
            {
                Debug.LogError("[RetireCleanup] 白名单不存在：" + allowFile + "（先人工复核 dead-assets.txt）");
                return;
            }

            int deleted = 0, failed = 0;
            foreach (string raw in File.ReadAllLines(allowFile))
            {
                string path = raw.Trim().Replace('\\', '/');
                if (path.Length == 0 || path.StartsWith("#"))
                    continue;
                if (!path.StartsWith("Assets/", System.StringComparison.OrdinalIgnoreCase))
                {
                    Debug.LogError("[RetireCleanup] 跳过非 Assets 路径：" + raw);
                    failed++;
                    continue;
                }

                if (AssetDatabase.LoadAssetAtPath<Object>(path) == null)
                {
                    Debug.LogError("[RetireCleanup] 资产不存在，跳过：" + path);
                    failed++;
                    continue;
                }

                if (AssetDatabase.DeleteAsset(path))
                {
                    deleted++;
                    Debug.Log("[RetireCleanup] 已删：" + path);
                }
                else
                {
                    failed++;
                    Debug.LogError("[RetireCleanup] 删除失败：" + path);
                }
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[RetireCleanup] DeleteDeadMaterials：删 " + deleted + " 个，失败/跳过 " + failed + " 个。");
        }

        // ==================================================================
        // e) 清渲染器数据资产里的空特性槽
        // ==================================================================

        const string UrpSettingsFolder = "Assets/Settings/URP";

        /// <summary>
        /// 清掉渲染器数据资产 <c>m_RendererFeatures</c> 里的空槽（序列化后是 <c>{fileID: 0}</c>）。
        ///
        /// 【为什么要清】特性被删/脚本丢失后，列表项会退化成 null 槽且没人回收；URP 的
        /// <c>ScriptableRendererData.ValidateRendererFeatures</c> 在编辑器启用时发现列表仍含 null，
        /// 就每次启动都报「&lt;渲染器名&gt; is missing RendererFeatures」。这不是运行时错误，
        /// 但会持续污染日志、掩盖真正的接线问题。
        ///
        /// 【feature map 同步】<c>m_RendererFeatureMap</c> 与 <c>m_RendererFeatures</c> 按下标一一对应
        /// （值是特性子资产的 localId，空槽为 0）。删空槽必须删同一 map 下标，否则 map 与列表错位，
        /// URP 会判定 map 失效并重新映射。两侧原本就不同长（map 无效）时只清列表，交给 URP 重建 map。
        ///
        /// 【不删子资产】只清列表槽位；游离的特性子资产仍留在 .asset 里（可能被人工恢复），
        /// 需要时另行按引用普查处理。
        /// </summary>
        public static void StripNullRendererFeatures()
        {
            string[] guids = AssetDatabase.FindAssets("t:ScriptableRendererData", new[] { UrpSettingsFolder });
            int scanned = 0, cleaned = 0, removed = 0;

            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var data = AssetDatabase.LoadAssetAtPath<ScriptableRendererData>(path);
                if (data == null)
                    continue;
                scanned++;

                var so = new SerializedObject(data);
                so.Update();
                SerializedProperty features = so.FindProperty("m_RendererFeatures");
                if (features == null)
                {
                    Debug.LogError("[RetireCleanup] " + path + " 找不到 m_RendererFeatures，未清空槽。");
                    continue;
                }

                SerializedProperty map = so.FindProperty("m_RendererFeatureMap");
                bool mapInSync = map != null && map.arraySize == features.arraySize;

                // 倒序删：下标不受后续删除影响。
                int removedHere = 0;
                for (int i = features.arraySize - 1; i >= 0; i--)
                {
                    if (features.GetArrayElementAtIndex(i).objectReferenceValue != null)
                        continue;

                    int removedNow = DeleteArrayElement(features, i);
                    if (removedNow == 0)
                        continue;
                    removedHere += removedNow;
                    if (mapInSync)
                        DeleteArrayElement(map, i);
                }

                if (removedHere == 0)
                    continue;

                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(data);
                cleaned++;
                removed += removedHere;
                Debug.Log("[RetireCleanup] 渲染器空特性槽已清：" + path + "（移除 " + removedHere + " 个）");
            }

            AssetDatabase.SaveAssets();
            Debug.Log("[RetireCleanup] StripNullRendererFeatures：渲染器扫 " + scanned
                + "（改 " + cleaned + "，移除空槽 " + removed + " 个）。");
        }

        /// <summary>
        /// 删序列化数组的一项，返回实际删掉的条数。
        /// 对象引用项的 <c>DeleteArrayElementAtIndex</c> 可能只把引用置空而不缩表（Unity 的既定行为），
        /// 故按 arraySize 是否变化兜底再删一次；值类型项一次即删。
        /// </summary>
        static int DeleteArrayElement(SerializedProperty array, int index)
        {
            int before = array.arraySize;
            array.DeleteArrayElementAtIndex(index);
            if (array.arraySize == before)
                array.DeleteArrayElementAtIndex(index);
            return before - array.arraySize;
        }
    }
}
