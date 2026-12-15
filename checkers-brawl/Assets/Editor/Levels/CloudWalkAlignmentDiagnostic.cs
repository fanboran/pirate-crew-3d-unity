using System;
using System.Collections.Generic;
using CheckersBrawl.Battle.Terrain;
using CheckersBrawl.Data.Levels;
using CheckersBrawl.SceneArt;
using CheckersBrawl.SceneArtBake;
using UnityEditor;
using UnityEngine;

namespace CheckersBrawl.EditorTools
{
    /// <summary>
    /// 云端漫步三类高度 + 出生投影的完整诊断入口。规则体都在纯 C# 侧
    /// （<see cref="TerrainAlignmentRules"/> 管声明高度 / 逻辑高度场 / 碰撞柱顶面与出生投影，
    /// <see cref="StandSurfaceAudit"/> 管视觉云台网格顶面），本类只负责按云端漫步装配数据并汇总输出，
    /// 与回归测试共用同一份实现。
    ///
    /// 【入口】
    ///   菜单: CheckersBrawl/Audit/云海关高度对齐诊断（逻辑 × 碰撞 × 云台 × 出生）
    ///   无头: -batchmode -nographics -quit -projectPath &lt;P&gt; -logFile - \
    ///         -executeMethod CheckersBrawl.EditorTools.CloudWalkAlignmentDiagnostic.RunFromCommandLine
    ///         （未通过时退出码 1）
    ///   装配链: 可把 Gate 写进显式步骤列表（未通过抛异常，HeadlessChain 以非零退出码收口）
    /// </summary>
    public static class CloudWalkAlignmentDiagnostic
    {
        const string LogTag = "[CloudWalkAlignment]";
        const string CloudWalk = "cloud_walk";
        const string LevelAssetPath = "Assets/Data/Levels/cloud_walk.asset";

        [MenuItem("CheckersBrawl/Audit/云海关高度对齐诊断（逻辑 × 碰撞 × 云台 × 出生）")]
        public static void Audit()
        {
            Run(exitWhenDone: false);
        }

        /// <summary>无头入口：汇总打印，未通过时退出码 1。</summary>
        public static void RunFromCommandLine()
        {
            Run(exitWhenDone: Application.isBatchMode);
        }

        /// <summary>装配链的一步：未通过即抛异常。</summary>
        public static void Gate()
        {
            List<string> failures = Run(exitWhenDone: false);
            if (failures.Count > 0)
                throw new InvalidOperationException(LogTag + " 高度对齐诊断未通过：\n" + string.Join("\n", failures));
        }

        /// <summary>跑一遍完整诊断；返回未通过的行（空 = 全部通过）。</summary>
        static List<string> Run(bool exitWhenDone)
        {
            var failures = new List<string>();
            var level = AssetDatabase.LoadAssetAtPath<LevelDefinition>(LevelAssetPath);
            if (level == null)
            {
                string message = LogTag + " 缺关卡资产 " + LevelAssetPath;
                Debug.LogError(message);
                failures.Add(message);
                if (exitWhenDone)
                    EditorApplication.Exit(1);
                return failures;
            }

            LevelAssetPayload payload = level.Data;

            // ① 声明高度 / 逻辑高度场 / 碰撞柱顶面 / 出生投影（纯 C#）
            TerrainAlignmentRules.Report logic = TerrainAlignmentRules.Audit(payload);
            foreach (string line in TerrainAlignmentRules.Describe(logic))
            {
                if (logic.Passed)
                    Debug.Log(LogTag + " " + line);
                else
                    Debug.LogError(LogTag + " " + line);
            }
            if (!logic.Passed)
            {
                failures.Add(LogTag + " 逻辑/碰撞/出生对齐未通过（" + logic.Problems.Count
                    + " 条问题，" + logic.FailingCells + " 格超阈）");
            }

            // ② 视觉云台网格顶面（Unity 读盘巡检，含摆位变换）
            LevelSceneKitCatalog kits = AssetDatabase.LoadAssetAtPath<LevelSceneKitCatalog>(
                LevelSceneKitCatalog.AssetPath);
            LevelSceneKitData kit = FindKit(kits, CloudWalk);
            if (kit == null)
            {
                string message = LogTag + " 套件清单里没有 " + CloudWalk + "，视觉云台顶面未比对。";
                Debug.LogError(message);
                failures.Add(message);
            }
            else
            {
                StandSurfaceAudit.Report mesh = StandSurfaceAudit.Run(payload,
                    pieceId => kits.TryFindPiece(kit.levelNumber, pieceId, out GameObject prefab) ? prefab : null,
                    kit.suiteKey);
                foreach (string line in StandSurfaceAudit.Describe(mesh))
                {
                    if (mesh.Passed)
                        Debug.Log(LogTag + " " + line);
                    else
                        Debug.LogError(LogTag + " " + line);
                }
                if (!mesh.Passed)
                    failures.Add(LogTag + " 视觉云台顶面巡检未通过（" + mesh.FailingCells
                        + " 格不合格，" + mesh.FlatOnlySamples + " 个假平顶采样点）");
            }

            if (exitWhenDone && failures.Count > 0)
                EditorApplication.Exit(1);
            return failures;
        }

        static LevelSceneKitData FindKit(LevelSceneKitCatalog kits, string suiteKey)
        {
            if (kits == null)
                return null;
            foreach (LevelSceneKitData kit in kits.DataSet())
            {
                if (kit != null && kit.suiteKey == suiteKey)
                    return kit;
            }
            return null;
        }
    }
}
