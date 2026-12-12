using System;
using System.Collections.Generic;
using CheckersBrawl.Data;
using CheckersBrawl.Data.Levels;
using CheckersBrawl.SceneArt;
using CheckersBrawl.SceneArtBake;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace CheckersBrawl.EditorTools
{
    /// <summary>
    /// 站面巡检的入口：逐张关卡比对**逻辑高度场**与**套件网格顶面**（规则体在
    /// <see cref="StandSurfaceAudit"/>，与回归测试共用同一份实现——工具里绿、测试里红这种事不该发生）。
    ///
    /// 【巡检哪些关】套件键登记在 <see cref="StandSurfaceAudit.StandSurfaces"/> 里的关卡。
    ///
    /// 【入口】
    ///   菜单: CheckersBrawl/Audit/站面巡检（逻辑高度场 × 套件顶面）
    ///   无头: -batchmode -nographics -quit -projectPath &lt;P&gt; -logFile - \
    ///         -executeMethod CheckersBrawl.EditorTools.StandSurfaceAuditTool.AuditFromCommandLine
    ///         （未通过时退出码 1）
    ///   装配链: 把 CheckersBrawl.EditorTools.StandSurfaceAuditTool.Gate 写进显式步骤列表
    ///         （未通过时抛异常，HeadlessChain 以非零退出码收口）
    /// </summary>
    public static class StandSurfaceAuditTool
    {
        const string LogTag = "[StandSurfaceAudit]";
        const string CatalogPath = "Assets/Data/Levels/Resources/LevelCatalog.asset";

        [MenuItem("CheckersBrawl/Audit/站面巡检（逻辑高度场 × 套件顶面）")]
        public static void Audit()
        {
            Run(exitWhenDone: false);
        }

        /// <summary>无头入口：逐关打印报告，未通过时退出码 1。</summary>
        public static void AuditFromCommandLine()
        {
            Run(exitWhenDone: Application.isBatchMode);
        }

        /// <summary>装配链的一步：未通过即抛异常（链以非零退出码收口）。</summary>
        public static void Gate()
        {
            List<string> failures = Run(exitWhenDone: false);
            if (failures.Count > 0)
                throw new InvalidOperationException(LogTag + " 站面巡检未通过：\n" + string.Join("\n", failures));
        }

        /// <summary>跑一遍全部登记关卡；返回未通过的行（空 = 全部通过）。</summary>
        static List<string> Run(bool exitWhenDone)
        {
            var failures = new List<string>();
            LevelCatalog catalog = AssetDatabase.LoadAssetAtPath<LevelCatalog>(CatalogPath);
            LevelSceneKitCatalog kits = AssetDatabase.LoadAssetAtPath<LevelSceneKitCatalog>(LevelSceneKitCatalog.AssetPath);
            if (catalog == null || kits == null)
            {
                Debug.LogError(LogTag + " 缺关卡清单或套件清单（" + CatalogPath + " / "
                    + LevelSceneKitCatalog.AssetPath + "）。");
                if (exitWhenDone)
                    EditorApplication.Exit(1);
                return failures;
            }

            int audited = 0;
            foreach (LevelDefinition level in catalog.Levels)
            {
                if (level == null)
                    continue;
                foreach (LevelSceneKitData kit in kits.DataSet())
                {
                    if (kit.levelNumber != level.Data.levelNumber || !StandSurfaceAudit.AuditsKit(kit.suiteKey))
                        continue;
                    audited++;
                    int levelNumber = kit.levelNumber;
                    StandSurfaceAudit.Report report = StandSurfaceAudit.Run(level.Data,
                        pieceId => kits.TryFindPiece(levelNumber, pieceId, out GameObject prefab) ? prefab : null,
                        kit.suiteKey);
                    foreach (string line in StandSurfaceAudit.Describe(report))
                    {
                        if (report.Passed)
                            Debug.Log(line);
                        else
                            Debug.LogError(line);
                        if (!report.Passed)
                            failures.Add(line);
                    }
                }
            }

            if (audited == 0)
            {
                Debug.LogError(LogTag + " 没有任何关卡登记了站面巡检。");
                failures.Add(LogTag + " 没有任何关卡登记了站面巡检。");
            }
            if (exitWhenDone && failures.Count > 0)
                EditorApplication.Exit(1);
            return failures;
        }
    }
}
