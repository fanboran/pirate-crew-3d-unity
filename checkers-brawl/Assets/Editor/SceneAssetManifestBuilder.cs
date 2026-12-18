using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace CheckersBrawl.EditorTools
{
    /// <summary>
    /// 场景资产**总清单生成器**（糖豆人式资产架构）：
    /// 扫描 <c>Assets/Art/Models/</c> 全树（SceneKit 场景件），
    /// 按「程序化 = 配方 + 种子 / 手作 = Blender 脚本路径」登记每件资产的上游，
    /// 落一份 <c>scene-assets.json</c>——一份 manifest 覆盖全部场景资产。
    ///
    /// 【为什么需要】烘焙 prefab 与 Blender FBX 从此同目录共存，"这件东西哪来的、
    /// 改哪个源头能再生"必须有一个可核对的登记处，否则改配方不知道要重烘、改脚本
    /// 不知道产物在哪。上游表是**本文件内的登记表**（代码即真源）；manifest 本体是
    /// 生成产物——手工编辑会被下次生成覆盖。
    ///
    /// 【幂等】输出按路径排序、无时间戳——同输入必得逐字节一致的 JSON。
    ///
    /// 【格式】【提案/待定】manifestVersion 1：assets[] 条目 = path / kind / origin / source。
    ///
    /// 【入口】菜单 CheckersBrawl/烘焙/场景资产总清单；无头 -executeMethod
    /// CheckersBrawl.EditorTools.SceneAssetManifestBuilder.BuildAll。ArtGate ⑦.7 在烘焙后调用。
    /// </summary>
    public static class SceneAssetManifestBuilder
    {
        const string ModelsRoot = "Assets/Art/Models";
        const string ManifestPath = ModelsRoot + "/scene-assets.json";

        /// <summary>一条上游登记：该目录/文件下的场景资产从哪来（kind 分流）。</summary>
        class UpstreamEntry
        {
            public string PathInModels;   // 相对 Assets/Art/Models 的目录或文件
            public string Origin;         // programmatic（C# 直接生成）| handmade（Blender 脚本）| generated（C# 烘焙器由模型烘出）
            public string Source;         // 配方/种子或 Blender 脚本路径
        }

        /// <summary>
        /// 上游登记表（**代码即真源**）。前缀匹配最长者优先；新增资产目录先来这里登记，
        /// 未登记的条目按 unknown 落盘并在日志告警。
        /// </summary>
        static readonly UpstreamEntry[] Upstreams =
        {
            // ---- SceneKit：C# 烘焙件（程序化，输入 = 固定输出）----
            new UpstreamEntry { PathInModels = "SceneKit/CloudField.prefab", Origin = "programmatic",
                Source = "PixelartLevelPilotSetup 的像素试点云场样件（LowpolyStageBuilder.BuildCloudField, Seed=26091401）" },
            new UpstreamEntry { PathInModels = "SceneKit/Baked", Origin = "programmatic",
                Source = "早期程序化烘焙的网格资产（被旧试点云场件 CloudField.prefab 引用，不单独摆放）" },

            // ---- SceneKit：第 1 关云场岛体（C# 程序化几何的 Blender 忠实翻译，观感与 C# 版一致）----
            new UpstreamEntry { PathInModels = "SceneKit/CloudWalk.fbx", Origin = "handmade",
                Source = "tools/blender/scene/cloudsea/assemble_cloudsea.py（Blender 无头总装；件 prefab 由 CloudSeaAssetBaker 烘焙）" },
            new UpstreamEntry { PathInModels = "SceneKit/CloudWalk.prefab", Origin = "generated",
                Source = "Assets/Editor/CloudSeaAssetBaker.cs（由 CloudWalk.fbx 烘焙）" },
            new UpstreamEntry { PathInModels = "SceneKit/Switchyard.fbx", Origin = "handmade",
                Source = "tools/blender/scene/switchyard/assemble.py" },
            new UpstreamEntry { PathInModels = "SceneKit/Switchyard.prefab", Origin = "generated",
                Source = "Assets/Editor/SceneKits/SwitchyardBaker.cs" },

            new UpstreamEntry { PathInModels = "SceneKit/InkPass.fbx", Origin = "handmade",
                Source = "tools/blender/scene/ink_pass/assemble.py" },
            new UpstreamEntry { PathInModels = "SceneKit/InkPass.prefab", Origin = "generated",
                Source = "Assets/Editor/SceneKits/InkPassBaker.cs" },

            new UpstreamEntry { PathInModels = "SceneKit/Flywheel.fbx", Origin = "handmade",
                Source = "tools/blender/scene/flywheel/assemble.py" },
            new UpstreamEntry { PathInModels = "SceneKit/Flywheel.prefab", Origin = "generated",
                Source = "Assets/Editor/SceneKits/FlywheelBaker.cs" },

            new UpstreamEntry { PathInModels = "SceneKit/PolarOrrery.fbx", Origin = "handmade",
                Source = "tools/blender/scene/polar/assemble.py" },
            new UpstreamEntry { PathInModels = "SceneKit/PolarOrrery.prefab", Origin = "generated",
                Source = "Assets/Editor/PolarOrreryBaker.cs" },

            new UpstreamEntry { PathInModels = "SceneKit/SandRift.fbx", Origin = "handmade",
                Source = "tools/blender/scene/sand_rift/assemble.py" },
            new UpstreamEntry { PathInModels = "SceneKit/SandRift.prefab", Origin = "generated",
                Source = "Assets/Editor/SceneKits/SandRiftBaker.cs" },

            // ---- SceneKit：Blender 手作主件（§19 样板）----
            new UpstreamEntry { PathInModels = "SceneKit/Flagship.fbx", Origin = "handmade",
                Source = "tools/blender/scene/build_scene_kit.py（Blender 无头）" },
            new UpstreamEntry { PathInModels = "SceneKit/Dock.fbx", Origin = "handmade",
                Source = "tools/blender/scene/build_scene_kit.py（Blender 无头）" },

            // ---- SceneKit：宝石件（三套 FBX 与各自的烘焙产物）----
            new UpstreamEntry { PathInModels = "SceneKit/GemMap.fbx", Origin = "handmade",
                Source = "tools/blender/scene/crystal/gem_map.py（Blender 无头；巨宝石金币岛）" },
            new UpstreamEntry { PathInModels = "SceneKit/GemMap.prefab", Origin = "generated",
                Source = "Assets/Editor/GemMapAssetBaker.cs（由 GemMap.fbx 烘焙）" },
            new UpstreamEntry { PathInModels = "SceneKit/GemSlab.fbx", Origin = "handmade",
                Source = "tools/blender/scene/crystal/gem_slab.py（Blender 无头；中央 16×10 台面）" },
            new UpstreamEntry { PathInModels = "SceneKit/GemSlabSideA.fbx", Origin = "handmade",
                Source = "tools/blender/scene/crystal/gem_slab.py（Blender 无头；侧台 8×6 台面）" },
            new UpstreamEntry { PathInModels = "SceneKit/GemSlabSideB.fbx", Origin = "handmade",
                Source = "tools/blender/scene/crystal/gem_slab.py（Blender 无头；侧台 6×4 台面）" },
            new UpstreamEntry { PathInModels = "SceneKit/GemSlab.prefab", Origin = "generated",
                Source = "Assets/Editor/GemSlabAssetBaker.cs（由 GemSlab.fbx 烘焙）" },
            new UpstreamEntry { PathInModels = "SceneKit/GemSlabSideA.prefab", Origin = "generated",
                Source = "Assets/Editor/GemSlabAssetBaker.cs（由 GemSlabSideA.fbx 烘焙）" },
            new UpstreamEntry { PathInModels = "SceneKit/GemSlabSideB.prefab", Origin = "generated",
                Source = "Assets/Editor/GemSlabAssetBaker.cs（由 GemSlabSideB.fbx 烘焙）" },
            new UpstreamEntry { PathInModels = "SceneKit/CrystalIsland.fbx", Origin = "handmade",
                Source = "tools/blender/scene/crystal/assemble_crystal.py（Blender 无头；晶体岛原型）" },
            new UpstreamEntry { PathInModels = "SceneKit/CrystalIsland.prefab", Origin = "generated",
                Source = "Assets/Editor/CrystalIslandAssetBaker.cs（由 CrystalIsland.fbx 烘焙）" },
            new UpstreamEntry { PathInModels = "SceneKit/GoldIngot.fbx", Origin = "handmade",
                Source = "参照工程 SL0ANE 的 Blockbench 金锭网格（MIT；原件在 tools/blender/scene/crystal/ref/）" },

            // ---- SceneKit：机械标准件 ----
            new UpstreamEntry { PathInModels = "SceneKit/MechDemo.fbx", Origin = "handmade",
                Source = "tools/blender/scene/mechdemo/build_demo.py（Blender 无头）" },
            new UpstreamEntry { PathInModels = "SceneKit/MechAnim.fbx", Origin = "handmade",
                Source = "tools/blender/scene/mechdemo/build_anim.py（Blender 无头；并重写 MechDemoRig.cs 与姿态快照）" },

            // ---- SceneKit：弹体模型 ----
            new UpstreamEntry { PathInModels = "SceneKit/Prop_StandardBomb.fbx", Origin = "handmade",
                Source = "tools/blender/scene/props/build_props.py（Blender 无头）" },
            new UpstreamEntry { PathInModels = "SceneKit/Prop_BigCoin.fbx", Origin = "handmade",
                Source = "tools/blender/scene/props/build_props.py（Blender 无头）" },

            // ---- SceneKit：海报标题字骨 ----
            new UpstreamEntry { PathInModels = "SceneKit/PosterTitleLetters.fbx", Origin = "handmade",
                Source = "tools/blender/poster/build_title_letters.py（Blender 无头；跳/棋/乱/斗 四字，字骨包围盒在同名 .json）" },
            new UpstreamEntry { PathInModels = "SceneKit/PosterTitleLettersEn.fbx", Origin = "handmade",
                Source = "tools/blender/poster/build_title_letters_en.py（Blender 无头；CHECKERS / BRAWL 两行）" },

            // ---- SceneKit：艺术试验场可玩套件（已随关卡数据移出正式关卡，prefab 仍作试验场资产保留）----
            new UpstreamEntry { PathInModels = "SceneKit/GemMapLevel.prefab", Origin = "generated",
                Source = "艺术试验场套件烘焙（gem_map；上游 GemMap.prefab）" },
            new UpstreamEntry { PathInModels = "SceneKit/MechDemoLevel.prefab", Origin = "generated",
                Source = "艺术试验场套件烘焙（mech_demo；上游 MechDemo.fbx）" },
            new UpstreamEntry { PathInModels = "SceneKit/MechAnimLevel.prefab", Origin = "generated",
                Source = "艺术试验场套件烘焙（mech_anim；上游 MechAnim.fbx）" },

            // ---- SceneKit：多母题表现力实验场（画风试验场，Blender 有机建形）----
            new UpstreamEntry { PathInModels = "SceneKit/MotifLab/Motif_AuroraGlacier.fbx", Origin = "handmade",
                Source = "tools/blender/scene/motif_aurora/build_aurora.py（Blender 无头）" },
            new UpstreamEntry { PathInModels = "SceneKit/MotifLab/Motif_AutumnTorii.fbx", Origin = "handmade",
                Source = "tools/blender/scene/motif_autumn/build_autumn.py（Blender 无头）" },
            new UpstreamEntry { PathInModels = "SceneKit/MotifLab/Motif_DesertSandsea.fbx", Origin = "handmade",
                Source = "tools/blender/scene/motif_desert/build_desert.py（Blender 无头）" },
            new UpstreamEntry { PathInModels = "SceneKit/MotifLab/Motif_InkShanshui.fbx", Origin = "handmade",
                Source = "tools/blender/scene/motif_ink/build_ink.py（Blender 无头）" },
        };

        [MenuItem("CheckersBrawl/烘焙/场景资产总清单")]
        public static void BuildAll()
        {
            var assets = new List<string>();
            Collect(ModelsRoot, assets);
            assets.Sort();

            var json = new StringBuilder();
            json.Append("{\n");
            json.Append("  \"manifestVersion\": 1,\n");
            json.Append("  \"note\": \"场景资产总清单（生成器 SceneAssetManifestBuilder.BuildAll；手工编辑会被覆盖）。"
                + "格式为提案/待定。\",\n");
            json.AppendFormat("  \"assetCount\": {0},\n", assets.Count);
            json.Append("  \"assets\": [\n");

            int unknown = 0;
            for (int i = 0; i < assets.Count; i++)
            {
                string path = assets[i];
                string relative = path.Substring(ModelsRoot.Length + 1).Replace('\\', '/');
                string origin, source;
                ResolveUpstream(relative, out origin, out source);
                if (origin == "unknown")
                {
                    unknown++;
                    Debug.LogWarning("[SceneAssetManifestBuilder] 未登记上游的场景资产: " + relative
                        + "——请把它的来源补进 Upstreams 登记表。");
                }

                json.AppendFormat("    {{ \"path\": \"{0}\", \"kind\": \"{1}\", \"origin\": \"{2}\", \"source\": \"{3}\" }}{4}\n",
                    Escape(relative), KindOf(relative), origin, Escape(source),
                    i < assets.Count - 1 ? "," : "");
            }

            json.Append("  ]\n}\n");

            File.WriteAllText(ManifestPath, json.ToString(), new UTF8Encoding(false));
            AssetDatabase.ImportAsset(ManifestPath);

            Debug.Log("[SceneAssetManifestBuilder] 场景资产总清单已生成: " + ManifestPath
                + "（" + assets.Count + " 件，未登记 " + unknown + " 件）。");
        }

        // ------------------------------------------------------------------
        // 内部
        // ------------------------------------------------------------------

        /// <summary>递归收集场景资产（fbx / prefab / Baked 网格 .asset / standable.json；跳过 .meta）。</summary>
        static void Collect(string folder, List<string> assets)
        {
            foreach (string file in Directory.GetFiles(folder))
            {
                string name = Path.GetFileName(file);
                if (name.EndsWith(".meta", System.StringComparison.Ordinal))
                    continue;
                bool relevant = name.EndsWith(".fbx", System.StringComparison.Ordinal)
                    || name.EndsWith(".prefab", System.StringComparison.Ordinal)
                    || name.EndsWith(".standable.json", System.StringComparison.Ordinal)
                    || (name.EndsWith(".asset", System.StringComparison.Ordinal)
                        && file.Replace('\\', '/').Contains(ModelsRoot + "/SceneKit/Baked"));
                if (relevant)
                    assets.Add(file.Replace('\\', '/'));
            }

            foreach (string sub in Directory.GetDirectories(folder))
                Collect(sub.Replace('\\', '/'), assets);
        }

        /// <summary>最长前缀匹配上游登记表。</summary>
        static void ResolveUpstream(string relative, out string origin, out string source)
        {
            UpstreamEntry best = null;
            for (int i = 0; i < Upstreams.Length; i++)
            {
                string prefix = Upstreams[i].PathInModels;
                bool match = relative == prefix
                    || relative.StartsWith(prefix + "/", System.StringComparison.Ordinal);
                if (match && (best == null || prefix.Length > best.PathInModels.Length))
                    best = Upstreams[i];
            }

            if (best == null)
            {
                origin = "unknown";
                source = "未登记";
                return;
            }

            origin = best.Origin;
            source = best.Source;
        }

        static string KindOf(string relative)
        {
            if (relative.EndsWith(".prefab", System.StringComparison.Ordinal))
                return "prefab";
            if (relative.EndsWith(".fbx", System.StringComparison.Ordinal))
                return "fbx";
            if (relative.EndsWith(".standable.json", System.StringComparison.Ordinal))
                return "standable";
            return "mesh";
        }

        static string Escape(string text)
        {
            return text.Replace("\\", "\\\\").Replace("\"", "\\\"");
        }
    }
}
