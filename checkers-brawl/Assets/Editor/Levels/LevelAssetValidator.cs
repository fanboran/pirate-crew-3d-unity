using System.Collections.Generic;
using System.IO;
using CheckersBrawl.Battle.Levels;
using CheckersBrawl.Battle.Terrain;
using CheckersBrawl.Data;
using CheckersBrawl.SceneArt;
using UnityEditor;
using UnityEngine;
using CheckersBrawl.Data.Levels;

namespace CheckersBrawl.EditorTools
{
    /// <summary>
    /// 关卡资产校验器：遍历工程里的全部关卡资产，逐条判「能不能进包」。
    ///
    /// 【判什么】（失败的判据一律报错；标【告警】的只报数）
    ///   ① 文件层：golden JSON 是否存在、**资产正文是否等于 golden JSON 的确定性渲染**
    ///      （这条保证"资产与文本锚点永不漂移"）；
    ///   ② 清单层：全部资产都已登记进 <see cref="LevelCatalog"/>、无空引用、assetName 与关卡号不重复；
    ///   ③ 语义层：出生点落位与重叠 / 地形高度范围 / 武器 id 是否在 WeaponCatalog /
    ///      站位是否在实心格 / 出战名单双方非空 / 摆位件是否在场地内——规则体在 <see cref="LevelAssetRules"/>，
    ///      与内容门禁测试（<c>Assets/Tests/Battle/LevelAssetTests.cs</c>）**共用同一份实现**；
    ///   ④ 尺度：【告警】双方出生质心间距超 120 m（不阻断）；
    ///   ⑤ 套件层：<see cref="LevelSceneKitCatalog"/> 的结构自检、件 prefab 非空、
    ///      每关每个摆位件都能按「关卡号 + 件 id」解析到 prefab（套件清单只读，不在校验里重建）。
    ///
    /// 【入口】
    ///   菜单: CheckersBrawl/关卡/校验关卡资产
    ///   无头: -executeMethod CheckersBrawl.EditorTools.LevelAssetValidator.ValidateAll
    ///         （有错时写 Console Error；硬门禁是 EditMode 的内容门禁用例）
    /// </summary>
    public static class LevelAssetValidator
    {
        const string LevelsFolder = "Assets/Data/Levels";
        const string LevelsGolden = LevelsFolder + "/_golden";
        const string CatalogPath = LevelsFolder + "/Resources/LevelCatalog.asset";
        const string LevelScriptPath = "Assets/Scripts/CheckersBrawl/Data/Levels/LevelDefinition.cs";

        [MenuItem("CheckersBrawl/关卡/校验关卡资产")]
        public static void ValidateAll()
        {
            Report report = Validate();
            if (report.Errors.Count == 0)
            {
                Debug.Log("[LevelAssetValidator] 全部通过。" + report.Summary
                    + (report.Warnings.Count > 0 ? "（告警 " + report.Warnings.Count + " 条）" : string.Empty)
                    + (report.Warnings.Count > 0 ? "\n" + string.Join("\n", report.Warnings) : string.Empty));
                return;
            }

            Debug.LogError("[LevelAssetValidator] " + report.Summary + " —— 失败 " + report.Errors.Count
                + " 条：\n" + string.Join("\n", report.Errors)
                + (report.Warnings.Count > 0
                    ? "\n告警 " + report.Warnings.Count + " 条：\n" + string.Join("\n", report.Warnings)
                    : string.Empty));
        }

        /// <summary>校验结果（无副作用，供 EditMode 内容门禁用例直接断言）。</summary>
        public sealed class Report
        {
            /// <summary>硬失败项（必须修，否则不允许进包）。</summary>
            public readonly List<string> Errors = new List<string>();

            /// <summary>【告警】项（尺度告警，不阻断）。</summary>
            public readonly List<string> Warnings = new List<string>();

            /// <summary>一句话摘要（关卡张数 / 登记张数 / 套件数）。</summary>
            public string Summary;
        }

        /// <summary>
        /// 遍历全部关卡资产做完整校验。用例与菜单走同一条实现——工具里绿、测试里红这种事不该发生。
        /// </summary>
        public static Report Validate()
        {
            var report = new Report();
            List<string> errors = report.Errors;
            List<string> warnings = report.Warnings;

            var catalog = AssetDatabase.LoadAssetAtPath<LevelCatalog>(CatalogPath);
            if (catalog == null)
            {
                errors.Add("缺资源清单 " + CatalogPath + "（跑迁移器生成）");
            }

            // ---- 关卡 ----
            var registeredAssetNames = new HashSet<string>();
            var seenNames = new HashSet<string>();
            var seenLevelNumbers = new HashSet<int>();
            var payloads = new List<LevelAssetPayload>();
            string[] levelGuids = AssetDatabase.FindAssets("t:LevelDefinition", new[] { LevelsFolder });
            for (int i = 0; i < levelGuids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(levelGuids[i]);
                var asset = AssetDatabase.LoadAssetAtPath<LevelDefinition>(path);
                if (asset == null)
                    continue;

                LevelAssetPayload payload = asset.Data;
                payloads.Add(payload);
                if (!seenLevelNumbers.Add(payload.levelNumber))
                    errors.Add(path + " 的关卡号与另一张关卡重复：" + payload.levelNumber);

                string name = payload.assetName;
                if (string.IsNullOrEmpty(name))
                {
                    errors.Add(path + " 的载荷缺 assetName");
                    continue;
                }
                if (!seenNames.Add(name))
                    errors.Add(path + " 的 assetName 与另一张关卡重复：" + name);

                GoldenAndTextChecks(errors,
                    LevelsGolden + "/" + name + ".json", path,
                    LevelAssetYaml.WriteLevel(payload, name, LevelAssetYaml.GuidFor(LevelScriptPath)));

                Collect(errors, warnings, path, LevelAssetRules.Problems(payload));
                // 出生落地投影：运行时按 floor(x/cell) 取格定站面，格心必须在轮廓内且实心。
                Collect(errors, warnings, path, TerrainAlignmentRules.SpawnProjectionProblems(payload));

                if (catalog != null && !Contains(catalog.Levels, asset))
                    errors.Add(path + " 没有登记进 " + CatalogPath);
                registeredAssetNames.Add(name);
            }

            // ---- 清单里的空引用与漏项 ----
            if (catalog != null)
            {
                for (int i = 0; i < catalog.Levels.Count; i++)
                {
                    LevelDefinition asset = catalog.Levels[i];
                    if (asset == null)
                        errors.Add(CatalogPath + " 的 levels[" + i + "] 是空引用");
                    else if (!seenNames.Contains(asset.Data.assetName))
                        errors.Add(CatalogPath + " 登记了不存在的关卡 " + asset.Data.assetName);
                }
            }

            // ---- 场景套件（结构与摆位件覆盖）----
            int kitCount = SceneKitChecks(errors, payloads);

            report.Summary = string.Format(
                "关卡 {0} 张；登记 {1} 张关卡；套件 {2} 个",
                seenNames.Count, registeredAssetNames.Count, kitCount);
            return report;
        }

        /// <summary>
        /// 场景套件检查：清单结构（<see cref="LevelSceneKitRules.Problems"/>）、件的 prefab 是否为空、
        /// 以及每关每个摆位件能否按「关卡号 + 件 id」解析到 prefab。
        /// **只读**：清单资产不存在时报错，不顺手创建（校验器不该有副作用；创建/重建走套件烘焙菜单）。
        /// 返回清单里的套件数（读不到时为 0），供摘要使用。
        /// </summary>
        static int SceneKitChecks(List<string> errors, List<LevelAssetPayload> payloads)
        {
            LevelSceneKitCatalog kitCatalog =
                AssetDatabase.LoadAssetAtPath<LevelSceneKitCatalog>(LevelSceneKitCatalog.AssetPath);
            if (kitCatalog == null)
            {
                errors.Add("缺套件清单 " + LevelSceneKitCatalog.AssetPath
                    + "（跑「CheckersBrawl/烘焙/套件注册表（全部重烘）」重建）");
                return 0;
            }

            List<LevelSceneKitData> dataSet = kitCatalog.DataSet();
            errors.AddRange(LevelSceneKitRules.Problems(dataSet));
            for (int k = 0; k < dataSet.Count; k++)
            {
                LevelSceneKitData kit = dataSet[k];
                if (kit.pieces == null)
                    continue;
                for (int i = 0; i < kit.pieces.Count; i++)
                {
                    if (kit.pieces[i].prefab == null)
                        errors.Add("套件 " + kit.suiteKey + "：件 " + kit.pieces[i].pieceId + " 的 prefab 为空");
                }
            }

            for (int l = 0; l < payloads.Count; l++)
            {
                LevelAssetPayload payload = payloads[l];
                if (payload.bakedPieces == null)
                    continue;
                for (int p = 0; p < payload.bakedPieces.Count; p++)
                {
                    BakedPieceEntry piece = payload.bakedPieces[p];
                    if (!kitCatalog.TryFindPiece(payload.levelNumber, piece.pieceId, out _))
                    {
                        errors.Add("关卡 " + payload.levelNumber + "（" + payload.assetName + "）的摆位件 "
                            + piece.pieceId + "（" + piece.instanceName + "）在套件清单里没有可用的 prefab");
                    }
                }
            }

            return dataSet.Count;
        }

        /// <summary>golden JSON 存在 + 资产正文 == golden JSON 的确定性渲染。</summary>
        static void GoldenAndTextChecks(List<string> errors, string goldenPath, string assetPath, string expectedText)
        {
            if (!File.Exists(goldenPath))
            {
                errors.Add(assetPath + " 缺 golden JSON（" + goldenPath + "）");
                return;
            }

            string actual = File.ReadAllText(assetPath);
            // 行尾归一化：仓库对 .asset 钉了 eol=lf，但有人手工保存成 CRLF 时不该误报"内容不同"。
            if (Normalize(actual) != Normalize(expectedText))
            {
                errors.Add(assetPath + " 正文与 golden JSON 的确定性渲染不一致"
                    + "（在 Inspector 里手改过资产？改完请跑「回写 golden JSON」）");
            }
        }

        static string Normalize(string text) => text.Replace("\r\n", "\n");

        static void Collect(List<string> errors, List<string> warnings, string path, List<string> problems)
        {
            for (int i = 0; i < problems.Count; i++)
            {
                string message = path + " " + problems[i];
                if (problems[i].StartsWith("【告警】", System.StringComparison.Ordinal))
                    warnings.Add(message);
                else
                    errors.Add(message);
            }
        }

        static bool Contains<T>(IReadOnlyList<T> list, T value) where T : Object
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] == value)
                    return true;
            }
            return false;
        }
    }
}
