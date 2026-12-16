using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using CheckersBrawl.Data;
using CheckersBrawl.Battle.Terrain;
using CheckersBrawl.SceneArt;
using CheckersBrawl.Data.Levels;

namespace CheckersBrawl.EditorTools.SceneKits
{
    /// <summary>
    /// 套件注册表：找出全部挂了 <see cref="SceneKitBakerAttribute"/> 的烘焙器，烘完写出 kit 资产、
    /// 重建套件清单。装配链第 ② 步（<c>SceneArtBaker.BuildAll</c>）走这里。
    ///
    /// 【注册方式】烘焙器自己就是注册项，没有中央清单——新增一关的场景件 = 新建一个带特性的烘焙器文件，
    /// 运行时、测试名单、Build Settings 都不用动。
    ///
    /// 【失败不写清单】任一烘焙器失败就不动清单（保留上一版绑定），免得装配链后续步骤折叠出一个没有陈设的
    /// BattleRig；全部成功才重建清单，然后读回复检（结构、孤儿 kit、每关摆位件的覆盖）。
    /// </summary>
    public static class SceneKitBakeRegistry
    {
        /// <summary>kit 资产目录（每套件一个 <c>&lt;套件键&gt;.asset</c>）。</summary>
        public const string KitFolder = "Assets/Data/Levels/SceneKits";

        struct Entry
        {
            public Type Baker;
            public SceneKitBakerAttribute Meta;
        }

        [MenuItem("CheckersBrawl/烘焙/套件注册表（全部重烘）")]
        public static void MenuBuildAll()
        {
            BuildAll();
        }

        /// <summary>烘全部已登记的套件，然后重建清单并复检；任何一步失败都抛出。</summary>
        public static void BuildAll()
        {
            // 套件的主模型多半是 Blender 无头脚本刚导出的 FBX：先让资产库看到磁盘上的最新文件，
            // 烘焙器就不必各自记得刷新。
            AssetDatabase.Refresh();

            List<Entry> entries = Discover();
            if (entries.Count == 0)
            {
                throw new InvalidOperationException(
                    "[SceneKitBakeRegistry] 没有发现任何套件烘焙器（挂 SceneKitBakerAttribute 的静态类）。");
            }

            var problems = new List<string>();
            for (int i = 0; i < entries.Count; i++)
            {
                try
                {
                    InvokeBake(entries[i]);
                    WriteKit(entries[i]);
                }
                catch (Exception e)
                {
                    problems.Add(entries[i].Meta.Key + "：" + e.Message);
                }
            }

            if (problems.Count > 0)
            {
                throw new InvalidOperationException(
                    "[SceneKitBakeRegistry] 套件烘焙失败，清单未重建（保留上一版绑定）：\n"
                    + string.Join("\n", problems));
            }

            RebuildCatalog(entries, requireAllKits: true);
            AssetDatabase.SaveAssets();
            Verify();
        }

        /// <summary>
        /// 只烘一个套件（按套件键），然后重建清单并做结构自检。单套件重烘的菜单走这里。
        /// 它只保证「本套件是最新的」：别的套件还没烘过时清单先不含它们；全覆盖由 <see cref="BuildAll"/> 保证。
        /// </summary>
        public static void BuildOne(string key)
        {
            List<Entry> entries = Discover();
            Entry found = default;
            bool hit = false;
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i].Meta.Key == key)
                {
                    found = entries[i];
                    hit = true;
                    break;
                }
            }

            if (!hit)
                throw new InvalidOperationException("[SceneKitBakeRegistry] 没有键为 " + key + " 的套件烘焙器。");

            AssetDatabase.Refresh();
            InvokeBake(found);
            WriteKit(found);
            RebuildCatalog(entries, requireAllKits: false);
            AssetDatabase.SaveAssets();
            Verify(requireCoverage: false);
        }

        /// <summary>取套件清单资产；不存在就建一个空的（装配链第 ① 步接线时清单可以还是空的，第 ② 步再填）。</summary>
        public static LevelSceneKitCatalog EnsureCatalogAsset()
        {
            LevelSceneKitCatalog catalog =
                AssetDatabase.LoadAssetAtPath<LevelSceneKitCatalog>(LevelSceneKitCatalog.AssetPath);
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<LevelSceneKitCatalog>();
                AssetDatabase.CreateAsset(catalog, LevelSceneKitCatalog.AssetPath);
            }

            return catalog;
        }

        /// <summary>
        /// 读回复检：清单结构、孤儿 kit，以及（requireCoverage 时）每关摆位件是否都能解析到 prefab。有问题就抛出。
        /// </summary>
        public static void Verify(bool requireCoverage = true)
        {
            // 只读不建：复检是校验动作，清单缺失就报错，不在这里顺手创建。
            LevelSceneKitCatalog catalog =
                AssetDatabase.LoadAssetAtPath<LevelSceneKitCatalog>(LevelSceneKitCatalog.AssetPath);
            if (catalog == null)
                throw new InvalidOperationException("[SceneKitBakeRegistry] 缺套件清单 " + LevelSceneKitCatalog.AssetPath
                    + "（先跑「套件注册表（全部重烘）」）。");

            List<LevelSceneKitData> dataSet = catalog.DataSet();
            var problems = LevelSceneKitRules.Problems(dataSet);
            for (int k = 0; k < dataSet.Count; k++)
            {
                LevelSceneKitData kit = dataSet[k];
                if (kit.pieces == null)
                    continue;
                for (int i = 0; i < kit.pieces.Count; i++)
                {
                    if (kit.pieces[i].prefab == null)
                        problems.Add("套件 " + kit.suiteKey + "：件 " + kit.pieces[i].pieceId + " 的 prefab 为空");
                }
            }

            List<Entry> entries = Discover();
            var keys = new HashSet<string>();
            for (int i = 0; i < entries.Count; i++)
                keys.Add(entries[i].Meta.Key);
            string[] kitGuids = AssetDatabase.FindAssets("t:LevelSceneKit", new[] { KitFolder });
            for (int i = 0; i < kitGuids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(kitGuids[i]);
                string fileName = Path.GetFileNameWithoutExtension(path);
                if (!keys.Contains(fileName))
                    problems.Add("孤儿 kit（没有对应的套件烘焙器）：" + path);
            }

            IReadOnlyList<LevelAssetPayload> levels = LevelAssetLibrary.Levels;
            if (requireCoverage)
            for (int i = 0; i < levels.Count; i++)
            {
                LevelAssetPayload payload = levels[i];
                if (payload.bakedPieces == null)
                    continue;
                for (int p = 0; p < payload.bakedPieces.Count; p++)
                {
                    BakedPieceEntry piece = payload.bakedPieces[p];
                    GameObject prefab;
                    if (!catalog.TryFindPiece(payload.levelNumber, piece.pieceId, out prefab))
                    {
                        problems.Add("关卡 " + payload.levelNumber + "（" + payload.assetName + "）的摆位件 "
                            + piece.pieceId + "（" + piece.instanceName + "）在套件清单里没有可用的 prefab");
                    }
                }
            }

            if (requireCoverage) problems.AddRange(RuntimeTerrainReadabilityProblems());
            if (problems.Count > 0)
            {
                throw new InvalidOperationException("[SceneKitBakeRegistry] 套件清单自检失败：\n"
                    + string.Join("\n", problems));
            }

            Debug.Log(requireCoverage
                ? "[SceneKitBakeRegistry] 套件清单自检通过：" + dataSet.Count + " 个套件，覆盖 " + levels.Count + " 关的摆位件。"
                : "[SceneKitBakeRegistry] 套件清单结构自检通过：" + dataSet.Count + " 个套件（未检查覆盖）。");
        }

        // ------------------------------------------------------------------
        // 发现与调用
        // ------------------------------------------------------------------

        static List<Entry> Discover()
        {
            var entries = new List<Entry>();
            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int a = 0; a < assemblies.Length; a++)
            {
                Assembly assembly = assemblies[a];
                if (assembly.IsDynamic)
                    continue;

                Type[] types;
                try
                {
                    types = assembly.GetTypes();
                }
                catch (ReflectionTypeLoadException e)
                {
                    types = e.Types;
                }

                for (int i = 0; i < types.Length; i++)
                {
                    Type type = types[i];
                    if (type == null || !type.IsClass || !type.IsAbstract || !type.IsSealed)
                        continue;
                    SceneKitBakerAttribute meta = type.GetCustomAttribute<SceneKitBakerAttribute>();
                    if (meta != null)
                        entries.Add(new Entry { Baker = type, Meta = meta });
                }
            }

            entries.Sort((x, y) =>
            {
                int order = x.Meta.LevelNumber.CompareTo(y.Meta.LevelNumber);
                return order != 0 ? order : string.CompareOrdinal(x.Meta.Key, y.Meta.Key);
            });

            var seen = new HashSet<string>();
            for (int i = 0; i < entries.Count; i++)
            {
                SceneKitBakerAttribute meta = entries[i].Meta;
                string problem = null;
                if (string.IsNullOrEmpty(meta.Key) || meta.Key.IndexOf('/') >= 0)
                    problem = "套件键为空或含非法字符";
                else if (meta.LevelNumber <= 0)
                    problem = "关卡号 " + meta.LevelNumber + " 无效";
                else if (meta.PieceIds.Length == 0)
                    problem = "没有登记任何件 id";
                else if (string.IsNullOrEmpty(meta.PrefabPath))
                    problem = "prefab 路径为空";
                else if (!seen.Add(meta.Key))
                    problem = "套件键 " + meta.Key + " 重复";
                else
                {
                    var ids = new HashSet<int>();
                    for (int p = 0; p < meta.PieceIds.Length; p++)
                    {
                        if (meta.PieceIds[p] <= 0 || !ids.Add(meta.PieceIds[p]))
                            problem = "件 id 列表含非正数或重复值：" + meta.PieceIds[p];
                    }
                }

                if (problem != null)
                {
                    throw new InvalidOperationException("[SceneKitBakeRegistry] 烘焙器 " + entries[i].Baker.FullName
                        + " 的 SceneKitBaker 写错——" + problem);
                }
            }

            return entries;
        }

        static void InvokeBake(Entry entry)
        {
            MethodInfo bake = entry.Baker.GetMethod("Bake", BindingFlags.Public | BindingFlags.Static);
            if (bake == null)
            {
                throw new InvalidOperationException("烘焙器 " + entry.Baker.FullName
                    + " 缺 public static void Bake()");
            }

            try
            {
                bake.Invoke(null, null);
            }
            catch (TargetInvocationException e)
            {
                throw new InvalidOperationException(e.InnerException != null ? e.InnerException.Message : e.Message);
            }
        }

        // ------------------------------------------------------------------
        // 写 kit 与清单
        // ------------------------------------------------------------------

        static void WriteKit(Entry entry)
        {
            SceneKitBakerAttribute meta = entry.Meta;
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(meta.PrefabPath);
            if (prefab == null)
            {
                throw new InvalidOperationException("件载入失败：" + meta.PrefabPath + "（烘焙器没产出，或路径写错）");
            }

            // Only source assets actually referenced by runtime Terrain markers keep a CPU copy.
            // FBX sub-meshes share ModelImporter settings; don't enable read/write on props or laboratory assets.
            KeepRuntimeCollisionMeshesReadable(prefab);
            prefab = AssetDatabase.LoadAssetAtPath<GameObject>(meta.PrefabPath);
            if (prefab == null) throw new InvalidOperationException("碰撞源重导入后件载入失败：" + meta.PrefabPath);

            EnsureFolder(KitFolder);
            string assetPath = KitFolder + "/" + meta.Key + ".asset";
            LevelSceneKit kit = AssetDatabase.LoadAssetAtPath<LevelSceneKit>(assetPath);
            if (kit == null)
            {
                kit = ScriptableObject.CreateInstance<LevelSceneKit>();
                AssetDatabase.CreateAsset(kit, assetPath);
            }

            if (kit.data == null)
                kit.data = new LevelSceneKitData();
            LevelSceneKitData data = kit.data;
            data.levelNumber = meta.LevelNumber;
            data.suiteKey = meta.Key;
            data.modelPath = meta.ModelPath;
            data.blenderSource = meta.BlenderSource;
            data.pieces.Clear();
            for (int i = 0; i < meta.PieceIds.Length; i++)
                data.pieces.Add(new SceneKitPieceBinding { pieceId = meta.PieceIds[i], prefab = prefab });
            EditorUtility.SetDirty(kit);
        }

        static void KeepRuntimeCollisionMeshesReadable(GameObject prefab)
        {
            var visited = new HashSet<string>(StringComparer.Ordinal);
            foreach (TerrainSurfaceMarker marker in prefab.GetComponentsInChildren<TerrainSurfaceMarker>(true))
            {
                Mesh mesh = TerrainSurfaceRules.MeshFor(marker);
                if (mesh == null)
                    throw new InvalidOperationException(prefab.name + "/" + marker.name + " 缺少碰撞网格");
                string path = AssetDatabase.GetAssetPath(mesh);
                if (!string.IsNullOrEmpty(path)) visited.Add(path);
            }
            // One reimport can invalidate the nested FBX prefab objects; collect all paths first.
            foreach (string path in visited)
            {
                if (AssetImporter.GetAtPath(path) is ModelImporter importer && !importer.isReadable)
                {
                    importer.isReadable = true;
                    importer.SaveAndReimport();
                }
            }
        }

        /// <summary>正式关卡独立包预检。编辑器运转并不能替代 FBX 的 Player 读写标志。</summary>
        public static List<string> RuntimeTerrainReadabilityProblems()
        {
            var errors = new List<string>();
            var catalog = AssetDatabase.LoadAssetAtPath<LevelSceneKitCatalog>(LevelSceneKitCatalog.AssetPath);
            if (catalog == null)
            {
                errors.Add("出包缺正式关卡套件清单：" + LevelSceneKitCatalog.AssetPath);
                return errors;
            }
            IReadOnlyList<LevelAssetPayload> levels = LevelAssetLibrary.Levels;
            if (levels.Count == 0)
                errors.Add("正式关卡资产库为空：" + LevelAssetLibrary.Diagnostic);
            var checkedMeshes = new HashSet<Mesh>();
            foreach (LevelAssetPayload level in levels)
            {
                int expectedSurfaces = 0;
                if (level.bakedPieces != null)
                foreach (BakedPieceEntry piece in level.bakedPieces)
                {
                    if (!catalog.TryFindPiece(level.levelNumber, piece.pieceId, out GameObject prefab) || prefab == null)
                    {
                        errors.Add($"关卡 {level.levelNumber}：没有件 {piece.instanceName} ({piece.pieceId})。");
                        continue;
                    }
                    foreach (TerrainSurfaceMarker marker in prefab.GetComponentsInChildren<TerrainSurfaceMarker>(true))
                    {
                        expectedSurfaces++;
                        Mesh mesh = TerrainSurfaceRules.MeshFor(marker);
                        if (mesh == null)
                        {
                            errors.Add($"关卡 {level.levelNumber}：{prefab.name}/{marker.name} 没有碰撞网格。");
                            continue;
                        }
                        if (!checkedMeshes.Add(mesh)) continue;
                        string path = AssetDatabase.GetAssetPath(mesh);
                        bool readable = !string.IsNullOrEmpty(path) && AssetImporter.GetAtPath(path) is ModelImporter model
                            ? model.isReadable : mesh.isReadable;
                        if (!readable)
                            errors.Add($"关卡 {level.levelNumber}：{prefab.name}/{marker.name} 的正式碰撞网格 "
                                + $"'{mesh.name}' 在 Player 不可读（{path}）。开启模型 Read/Write 或重烘套件。");
                    }
                }
                if (expectedSurfaces == 0)
                    errors.Add($"关卡 {level.levelNumber} ({level.assetName}) 没有正式地形碰撞标记。");
            }
            return errors;
        }

        static void RebuildCatalog(List<Entry> entries, bool requireAllKits)
        {
            LevelSceneKitCatalog catalog = EnsureCatalogAsset();
            catalog.kits.Clear();
            for (int i = 0; i < entries.Count; i++)
            {
                string key = entries[i].Meta.Key;
                LevelSceneKit kit = AssetDatabase.LoadAssetAtPath<LevelSceneKit>(KitFolder + "/" + key + ".asset");
                if (kit == null)
                {
                    if (requireAllKits)
                        throw new InvalidOperationException("kit 资产不存在：" + key);
                    Debug.LogWarning("[SceneKitBakeRegistry] 套件 " + key + " 还没烘过，清单暂不含它"
                        + "（跑「套件注册表（全部重烘）」补齐）。");
                    continue;
                }
                catalog.kits.Add(kit);
            }

            EditorUtility.SetDirty(catalog);
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path))
                return;

            int slash = path.LastIndexOf('/');
            if (slash <= 0)
                return;
            EnsureFolder(path.Substring(0, slash));
            if (string.IsNullOrEmpty(AssetDatabase.CreateFolder(path.Substring(0, slash), path.Substring(slash + 1))))
                throw new InvalidOperationException("建不了目录：" + path);
        }
    }
}
