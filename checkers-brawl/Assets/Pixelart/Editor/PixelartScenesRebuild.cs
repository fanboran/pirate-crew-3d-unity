using UnityEditor;
using UnityEngine;

namespace CheckersBrawl.EditorTools
{
    /// <summary>
    /// **像素口径全仓收敛**：把渲染配方默认值（色带档数 / 抖动 / 内线阈值 / 角色造型常量——
    /// 真源在 <see cref="CheckersBrawl.Rendering.Pixelart.PixelartMaterialFactory"/>、
    /// <see cref="CheckersBrawl.Rendering.Pixelart.PixelartCameraRig"/> 与 <c>CrewVisualPrefabBuilder</c>）
    /// 推平到全部资产与场景。配方改档后跑一次本类即全仓收敛，幂等可重跑。
    ///
    /// 【两段做什么】
    /// ① 角色网格 / 材质 / 预制体重建（<c>CrewVisualPrefabBuilder.BuildAll</c>）：
    ///    网格资产**就地刷新**（ApplyToMesh 不换 GUID）——所有已烘场景里剥好的角色
    ///    引用跟着自动变新几何，不需要重烘那些场景的角色；
    /// ② 像素场景装配器重跑：rig 的序列化值回到当前常量。
    ///
    /// 入口：菜单 <c>CheckersBrawl/Pixelart/重烘角色与全部像素场景</c>；
    /// 无头 <c>-executeMethod CheckersBrawl.EditorTools.PixelartScenesRebuild.FromCommandLine</c>。
    /// （Battle 及菜单/管理场景不在本类范围——走 ArtGate.BuildAll 整链。）
    /// </summary>
    public static class PixelartScenesRebuild
    {
        const string LogTag = "[PixelartScenesRebuild]";

        [MenuItem("CheckersBrawl/Pixelart/重烘角色与全部像素场景")]
        public static void BuildAll()
        {
            int failed = 0;
            Failed("角色网格 / 材质 / 7 职业预制体", () => CrewVisualPrefabBuilder.BuildAll(), ref failed);
            Failed("PixelartPilotSetup（试点）", () => PixelartPilotSetup.BuildAll(), ref failed);
            // PixelartLevelPilotSetup 只遍历取景表的可玩段（关 1/2）；美术试点 201–203
            // （化工厂三版）由各自的装配器单独烘，本链不覆盖。
            Failed("PixelartLevelPilotSetup（云场）", () => PixelartLevelPilotSetup.BuildAll(), ref failed);
            Failed("PixelartCharCamDebugSetup（调试场）", () => PixelartCharCamDebugSetup.BuildAll(), ref failed);

            if (failed > 0)
                Debug.LogError(LogTag + " 完成，" + failed + " 步报错（见上方逐条 Error）。");
            else
                Debug.Log(LogTag + " 全部收敛完成。");
        }

        /// <summary>命令行入口（batchmode 一次只能一个 executeMethod，用本方法串全部）。</summary>
        public static void FromCommandLine()
        {
            BuildAll();
        }

        static void Failed(string name, System.Action action, ref int failed)
        {
            try
            {
                Debug.Log(LogTag + " → " + name);
                action();
            }
            catch (System.Exception e)
            {
                failed++;
                Debug.LogError(LogTag + " " + name + " 抛异常：" + e);
            }
        }
    }
}
