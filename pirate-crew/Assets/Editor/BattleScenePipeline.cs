using System;
using System.Collections.Generic;
using UnityEngine;

namespace PirateCrew.EditorTools
{
    /// <summary>
    /// **Battle 场景装配子链的唯一入口**：把"只碰 Battle 场景"的六步收成一条有名字、有顺序、
    /// 可单独重跑的函数，链尾是折叠（场景 → `BattleRig.prefab` 的实例）。
    ///
    /// 【为什么把顺序写成代码】顺序是**真实的依赖**——每一步都读写上一步落在场景里的东西——
    /// 所以它应该是一条语句接一条语句，而不是一张要背的表。收进本类之后：
    ///   · 违反顺序不是"可能发生的事故"，而是"把两行代码写反"，改动会在 diff 里显形；
    ///   · 只重跑 Battle 子链变成一条命令，不必跑完整条资产管线（省两分钟的材质/音频/字体重建）；
    ///   · 折叠步骤的位置被代码固定为最后一步——它之后任何往场景写字段的动作都会变成
    ///     "Prefab 实例覆盖"，那是本工程明确要避免的状态（见 <see cref="ScenePrefabCollapse"/>）。
    ///
    /// 【入口】
    ///   菜单: PirateCrew/Scenes/重跑 Battle 装配链
    ///   无头: -batchmode -nographics -quit -projectPath &lt;P&gt;
    ///         -executeMethod PirateCrew.EditorTools.BattleScenePipeline.BuildFromCommandLine
    ///
    /// 【失败处理】与 <see cref="ArtGate"/> 同口径：每步独立 try/catch，能跑的都跑完，
    /// 最后汇总全部失败步骤名 + 异常再抛出（批处理据此拿到非零退出码）。
    /// 唯一例外是折叠步：前序任一步失败就跳过——带病的场景折进 Prefab 会覆盖上一版好产物。
    /// </summary>
    public static class BattleScenePipeline
    {
        /// <summary>一个装配步骤：中文名（日志/错误汇总用）+ 入口委托。</summary>
        public sealed class Step
        {
            public string Name;

            public Action Action;

            /// <summary>折叠步：把场景内容烘进 Prefab 资产，前序任一步失败就不跑（见 <see cref="Build"/>）。</summary>
            public bool IsCollapse;

            public Step(string name, Action action, bool isCollapse = false)
            {
                Name = name;
                Action = action;
                IsCollapse = isCollapse;
            }
        }

        /// <summary>
        /// 装配步骤表：**顺序即依赖**，逐条理由写在每一项上方。
        /// 契约测试（<c>Tests/Battle/SceneAssemblyContractTests</c>）把这份清单与顺序钉死——
        /// 调整顺序或增删步骤会红，必须是有意为之并同步测试。
        /// </summary>
        public static readonly Step[] Steps =
        {
            // ① 全量重建：NewScene(EmptyScene) → 造全部对象 → SaveScene。
            //    它能安全地扔掉旧场景，是因为后面每一步都会把该补的东西补齐；正因如此它必须排第一。
            new Step("① 重建 Battle 场景骨架（BattleSceneSetup.BuildAll）",
                BattleSceneSetup.BuildAll),

            // ② 场景套件烘焙（遍历套件注册表：烘件、写 kit、重建套件清单）。同样依赖 ① 的场景。
            new Step("② 样板场景件烘焙 + 接线（SceneArtBaker.BuildAll）",
                SceneArtBaker.BuildAll),

            // ③ 场景资产总清单：把 SceneKit 的上游资产登记进清单资产（供运行时按名取用）。
            new Step("③ 场景资产总清单（SceneAssetManifestBuilder.BuildAll）",
                SceneAssetManifestBuilder.BuildAll),

            // ④ 小地图增量接线：补 MinimapPanel 的 BattleMinimap 组件与 unitRoots/dotLayer/tileLayer/terrain。
            //    必须在 ① 之后（① 重建场景会洗掉这份接线）。
            new Step("④ 小地图接线（HudMinimapSceneSetup.WireMinimap）",
                HudMinimapSceneSetup.WireMinimap),

            // ⑤ 运行期查找清退的三条显式接线（BattleCameraDriver.interaction /
            //    BattleHud.interaction / WaterSimulationDriver.sunLight）。
            //    同样必须在 ① 之后。**注意**：整条资产管线重跑后若不跑本步，场景会缺这三条线；
            //    运行时的一次性 Find 兜底会掩盖缺陷（表现为"安静地多跑几次全场景查找"而不是报错），
            //    所以本步必须在链内。
            new Step("⑤ 运行期查找接线（BattleLookupWiring.WireScene）", WireLookupsOrThrow),

            // ⑥ 折叠：全部根收进载体根 → 存 BattleRig.prefab → 场景只留一个实例。
            //    **必须是最后一步**：折叠之后任何往场景写字段的动作都会产生 Prefab 实例覆盖。
            //    前序任一步失败即跳过：带病的场景不折进 Prefab（见 IsCollapse）。
            new Step("⑥ 折叠为 BattleRig.prefab 实例（ScenePrefabCollapse.CollapseBattle）",
                ScenePrefabCollapse.CollapseBattle, isCollapse: true),
        };

        /// <summary>
        /// 第 ⑤ 步的包装：<see cref="BattleLookupWiring.WireScene"/> 用"返回问题清单"报告成败，
        /// 这里把它转成异常，交给管线的逐步 try/catch 记成本步失败——批处理据此拿到非零退出码，
        /// 折叠步也据此跳过，接线缺失的场景不会被折进 Prefab。
        /// </summary>
        static void WireLookupsOrThrow()
        {
            List<string> problems = BattleLookupWiring.WireScene();
            if (problems.Count == 0)
                return;

            throw new InvalidOperationException("运行期查找接线失败 " + problems.Count + " 项：\n  · "
                + string.Join("\n  · ", problems));
        }

        /// <summary>步骤名清单（契约测试按它钉顺序；也是 Describe 的输出源）。</summary>
        public static string[] StepNames()
        {
            var names = new string[Steps.Length];
            for (int i = 0; i < Steps.Length; i++)
                names[i] = Steps[i].Name;
            return names;
        }

        /// <summary>
        /// 按 <see cref="Steps"/> 的顺序跑完整条子链。任一步失败不影响其后步骤，最后统一抛出；
        /// 例外是折叠步：前序有失败时跳过并记日志——带病的场景（缺烘焙 / 缺接线）折进 Prefab
        /// 会覆盖上一版好产物。
        /// </summary>
        [UnityEditor.MenuItem("PirateCrew/Scenes/重跑 Battle 装配链", false, 20)]
        public static void Build()
        {
            var failures = new List<string>();
            var sw = System.Diagnostics.Stopwatch.StartNew();

            Debug.Log("[BattleScenePipeline] 开始装配 Battle 子链，共 " + Steps.Length + " 步。");

            for (int i = 0; i < Steps.Length; i++)
            {
                Step step = Steps[i];
                double t0 = sw.Elapsed.TotalSeconds;

                if (step.IsCollapse && failures.Count > 0)
                {
                    // 折叠把场景内容烘进 Prefab 资产：前序有失败时场景是带病的，折进去只会覆盖上一版好产物。
                    string skipped = "前序 " + failures.Count + " 步失败，折叠步跳过——带病场景不折进 "
                                     + "BattleRig.prefab，上一版产物保留，场景留在未折叠态；修好前序步骤后重跑本链";
                    failures.Add(step.Name + " → 已跳过：" + skipped);
                    Debug.LogError("[BattleScenePipeline] ✗ " + step.Name + "\n" + skipped);
                    continue;
                }

                try
                {
                    step.Action();
                    Debug.Log("[BattleScenePipeline] ✓ " + step.Name
                              + "（" + (sw.Elapsed.TotalSeconds - t0).ToString("F1") + "s）");
                }
                catch (Exception e)
                {
                    failures.Add(step.Name + " → " + e.GetType().Name + ": " + e.Message);
                    Debug.LogError("[BattleScenePipeline] ✗ " + step.Name + "\n" + e);
                }
            }

            Debug.Log("[BattleScenePipeline] 子链结束，耗时 "
                      + sw.Elapsed.TotalSeconds.ToString("F1") + "s，失败 " + failures.Count + " 步。");

            if (failures.Count == 0)
                return;

            throw new InvalidOperationException(
                "[BattleScenePipeline] " + failures.Count + " 步失败：\n  · " + string.Join("\n  · ", failures));
        }

        /// <summary>无头入口：跑子链并以退出码报告成败（CI / 协调者脚本据此判成败）。</summary>
        public static void BuildFromCommandLine()
        {
            try
            {
                Build();
            }
            catch (Exception e)
            {
                Debug.LogError(e.ToString());
                if (Application.isBatchMode)
                    UnityEditor.EditorApplication.Exit(1);
                return;
            }

            if (Application.isBatchMode)
                UnityEditor.EditorApplication.Exit(0);
        }

        /// <summary>
        /// **一条龙无头入口**（单次 Unity 进程）：生成单位视觉预制体 → 重烘 Battle 场景 →
        /// 进 Play 抓三档截图后退出。相比"三段独立 -executeMethod"省两次冷启动/编译/资产扫描
        /// （每轮 ≈3 分钟的启动开销只付一次；截图工具自带域重载存活与收尾 Exit）。
        /// 环境变量 <c>PC3D_CAPTURE_SCENE/PC3D_CAPTURE_DIR</c> 语义同截图器。
        /// 【调用铁律】**必须不带 -quit**：出图靠 <c>isPlaying=true</c> 的延迟 Play 切换，
        /// -quit 会抢在切换生效前收掉进程（实测：Library 热时这是必输竞态，
        /// 重烘会在退出拆除段 MonoManager 踩空崩溃）；收口由截图器 Finish 的 Exit(0) 负责。
        /// **必须不带 -nographics**：抓像素需要真 GfxDevice，-nographics 强制 Null Device，
        /// 相机一帧都渲不出、读回均匀灰帧（抓帧实测）；batchmode 隐藏窗口 + Screen.SetResolution
        /// 可以正常建 D3D11 设备，不踩 AGENTS.md 那条 -nographics 铁律（该条针对 open/test 档）。
        /// </summary>
        public static void CrewRebakeCapture()
        {
            try
            {
                CrewVisualPrefabBuilder.BuildAll();
                Build();
            }
            catch (Exception e)
            {
                Debug.LogError(e.ToString());
                if (Application.isBatchMode)
                    UnityEditor.EditorApplication.Exit(1);
                return;
            }
            BattleHudScreenshot.CaptureHeadless();   // 失败/完成都在其内部 Exit
        }
    }
}
