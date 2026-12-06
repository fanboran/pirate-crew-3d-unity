using System.Collections.Generic;
using System.IO;
using CheckersBrawl.Data;
using UnityEditor;
using UnityEngine;
using CheckersBrawl.Data.Levels;

namespace CheckersBrawl.EditorTools
{
    /// <summary>
    /// 关卡资产迁移器：**golden JSON ⇄ `.asset`** 的双向工具。
    ///
    /// 【它是什么】关卡资产的双向迁移工具。唯一真源是 `Assets/Data/**/*.asset`；
    /// `Assets/Data/**/_golden/*.json` 是同一份数据的
    /// 文本锚点（逐字节对拍用，见 <c>Assets/Tests/Battle/LevelAssetTests.cs</c>）。
    ///
    /// 【为什么不是"C# → 资产"的单向脚本】没有 C# 硬编码表，需要能重复跑的是**改数据之后的重新落盘**：
    ///   ① 策划/设计改 golden JSON（或直接改资产的 Inspector）→ 跑迁移器 → 资产重写 + 清单重写；
    ///   ② 反向：资产在 Inspector 里被调过 → 跑「资产 → golden JSON」把文本锚点同步回去。
    /// 两条方向都走同一个 YAML 写出器（<see cref="LevelAssetYaml"/>），所以无论从哪边改，
    /// "资产文本 == golden JSON" 这条门禁都成立。
    ///
    /// 【确定性】写出内容只由载荷决定（字段顺序、缩进、数字格式都固定），重复跑逐字节一致；
    /// 清单里的引用 guid 由资产路径确定性派生（<see cref="LevelAssetYaml.GuidFor"/>），
    /// 不依赖 Unity 的 guid 分配，故一次生成即可入库。
    ///
    /// 【入口】
    ///   菜单: CheckersBrawl/关卡/迁移关卡资产（golden JSON → 资产）
    ///         CheckersBrawl/关卡/回写 golden JSON（资产 → 文本锚点）
    ///   无头: -executeMethod CheckersBrawl.EditorTools.LevelDataMigrator.MigrateAll
    ///         -executeMethod CheckersBrawl.EditorTools.LevelDataMigrator.WriteGoldenFromAssets
    /// </summary>
    public static class LevelDataMigrator
    {
        const string LevelsFolder = "Assets/Data/Levels";
        const string LevelsGolden = LevelsFolder + "/_golden";
        const string CatalogPath = LevelsFolder + "/Resources/LevelCatalog.asset";

        const string LevelScriptPath = "Assets/Scripts/CheckersBrawl/Data/Levels/LevelDefinition.cs";
        const string CatalogScriptPath = "Assets/Scripts/CheckersBrawl/Data/Levels/LevelCatalog.cs";

        // ==================================================================
        // ① golden JSON → 资产
        // ==================================================================

        [MenuItem("CheckersBrawl/关卡/迁移关卡资产（golden JSON → 资产）")]
        public static void MigrateAll()
        {
            EnsureFolder("Assets/Data");
            EnsureFolder(LevelsFolder);
            EnsureFolder(LevelsGolden);
            EnsureFolder(LevelsFolder + "/Resources");

            var payloads = new List<LevelAssetPayload>();
            var levelAssets = new List<LevelDefinition>();
            var problems = new List<string>();

            string[] levelJsons = GoldenFiles(LevelsGolden);
            for (int i = 0; i < levelJsons.Length; i++)
            {
                LevelAssetPayload payload = LevelAssetJson.ReadLevel(File.ReadAllText(levelJsons[i]));
                if (payload == null || string.IsNullOrEmpty(payload.assetName))
                {
                    problems.Add("golden JSON 不是合法关卡载荷：" + levelJsons[i]);
                    continue;
                }
                payloads.Add(payload);
            }

            payloads.Sort((a, b) => a.levelNumber.CompareTo(b.levelNumber));

            for (int i = 0; i < payloads.Count; i++)
            {
                LevelAssetPayload payload = payloads[i];
                string assetPath = LevelsFolder + "/" + payload.assetName + ".asset";

                // EnsureAsset 新建资产时 Unity 会分配随机 guid，而清单引用的是路径派生 guid。
                // 先校准 meta，再写正文并重新取一次引用，清单才不会指向空引用。
                SceneBootstrap.EnsureAsset<LevelDefinition>(assetPath);
                EnsureDeterministicMetaGuid(assetPath);
                WriteAssetText(assetPath, LevelAssetYaml.WriteLevel(
                    payload, payload.assetName, LevelAssetYaml.GuidFor(LevelScriptPath)));

                LevelDefinition asset = AssetDatabase.LoadAssetAtPath<LevelDefinition>(assetPath);
                if (asset == null)
                    problems.Add("资产导入后读不到：" + assetPath);
                else
                    levelAssets.Add(asset);
            }

            LevelCatalog catalog = SceneBootstrap.EnsureAsset<LevelCatalog>(CatalogPath);
            catalog.Apply(levelAssets);
            EnsureDeterministicMetaGuid(CatalogPath);
            WriteAssetText(CatalogPath, LevelAssetYaml.WriteCatalog(
                "LevelCatalog", LevelAssetYaml.GuidFor(CatalogScriptPath),
                AssetGuids(LevelsFolder, LevelAssetNames(levelAssets))));

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            // 不要在这里重入 MigrateAll：`if (problems.Count == 0) MigrateAll();` 是无终止条件的自递归，
            // 迁移写完资产与清单即结束。

            Report("迁移关卡资产", "写 " + levelAssets.Count + " 张关卡 + 1 份清单",
                problems);
        }

        // ==================================================================
        // ② 资产 → golden JSON
        // ==================================================================

        [MenuItem("CheckersBrawl/关卡/回写 golden JSON（资产 → 文本锚点）")]
        public static void WriteGoldenFromAssets()
        {
            var problems = new List<string>();
            int written = 0;

            string[] levelGuids = AssetDatabase.FindAssets("t:LevelDefinition", new[] { LevelsFolder });
            for (int i = 0; i < levelGuids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(levelGuids[i]);
                var asset = AssetDatabase.LoadAssetAtPath<LevelDefinition>(path);
                if (asset == null)
                    continue;

                // 载体守卫（D3）：data 块没写 schema 行的旧载体（回填 0）或代差载体，拒绝回写——
                // 静默按当前 schema 写出会让文本锚点守护一个没人核对过的版本。出路是先跑
                // 「迁移关卡资产」用 golden 重写资产（写出器会带上 schema 行），再回写。
                if (asset.Data.schema != LevelAssetSchema.Version)
                {
                    problems.Add(path + " 的 data.schema=" + asset.Data.schema
                        + (asset.Data.schema == 0 ? "（缺失——旧载体没写 schema 行）" : "（与当前版本代差）")
                        + "，当前版本=" + LevelAssetSchema.Version
                        + "，拒绝回写 golden——先跑「迁移关卡资产」重写资产，再回写");
                    continue;
                }

                WriteText(LevelsGolden + "/" + asset.Data.assetName + ".json", LevelAssetJson.Write(asset.Data));
                written++;
            }

            AssetDatabase.Refresh();
            Report("回写 golden JSON", "写 " + written + " 份 JSON", problems);
        }

        // ==================================================================
        // 辅助
        // ==================================================================

        /// <summary>
        /// 资产正文由本类自己写盘（而不是交给 Unity 序列化）：Unity 的 YAML 写法随版本浮动，
        /// 而"提交进仓库的资产 == golden JSON 的确定性渲染"这条门禁要的是逐字节稳定。
        /// 写完立刻 ImportAsset 让 Unity 认账。
        /// </summary>
        static void WriteAssetText(string assetPath, string text)
        {
            File.WriteAllText(assetPath, text, new System.Text.UTF8Encoding(false));
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
        }

        /// <summary>
        /// 把资产 `.meta` 的 guid 校准成路径派生值。
        ///
        /// 【为什么】<see cref="LevelAssetYaml.WriteCatalog"/> 用 <see cref="LevelAssetYaml.GuidFor"/>
        /// 写引用，但 <c>AssetDatabase.CreateAsset</c> 给新资产分配的是随机 guid；不对齐就会
        /// 出现「清单有 4 条、其中 3 条是空引用」。已存在的存量资产（云海）meta 本来就是派生值，
        /// 校准是幂等的。
        /// </summary>
        static void EnsureDeterministicMetaGuid(string assetPath)
        {
            string metaPath = assetPath + ".meta";
            if (!File.Exists(metaPath))
                return;

            string text = File.ReadAllText(metaPath);
            const string prefix = "guid: ";
            int at = text.IndexOf(prefix, System.StringComparison.Ordinal);
            if (at < 0)
                return;

            int start = at + prefix.Length;
            int end = start;
            while (end < text.Length && text[end] != '\n' && text[end] != '\r')
                end++;

            string desired = LevelAssetYaml.GuidFor(assetPath);
            if (string.Equals(text.Substring(start, end - start).Trim(), desired,
                System.StringComparison.Ordinal))
            {
                return;
            }

            File.WriteAllText(metaPath,
                text.Substring(0, start) + desired + text.Substring(end),
                new System.Text.UTF8Encoding(false));
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
        }

        static void WriteText(string assetPath, string text)
        {
            string dir = Path.GetDirectoryName(assetPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);
            File.WriteAllText(assetPath, text, new System.Text.UTF8Encoding(false));
        }

        static string[] GoldenFiles(string folder)
        {
            if (!Directory.Exists(folder))
                return new string[0];
            string[] files = Directory.GetFiles(folder, "*.json");
            System.Array.Sort(files, System.StringComparer.Ordinal);
            return files;
        }

        static List<string> LevelAssetNames(List<LevelDefinition> assets)
        {
            var names = new List<string>(assets.Count);
            for (int i = 0; i < assets.Count; i++)
                names.Add(assets[i].Data.assetName);
            return names;
        }

        static List<string> AssetGuids(string folder, List<string> names)
        {
            var guids = new List<string>(names.Count);
            for (int i = 0; i < names.Count; i++)
                guids.Add(LevelAssetYaml.GuidFor(folder + "/" + names[i] + ".asset"));
            return guids;
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path))
                return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            string leaf = Path.GetFileName(path);
            if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent))
                EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }

        static void Report(string what, string summary, List<string> problems)
        {
            if (problems.Count == 0)
            {
                Debug.Log("[" + what + "] 完成：" + summary);
                return;
            }
            Debug.LogError("[" + what + "] 完成但有问题 " + problems.Count + " 条：" + summary + "\n"
                + string.Join("\n", problems));
        }
    }
}
