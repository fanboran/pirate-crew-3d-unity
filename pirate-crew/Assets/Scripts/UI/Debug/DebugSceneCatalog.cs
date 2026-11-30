using System;
using System.Collections.Generic;
using System.IO;
using PirateCrew.Core;
using PirateCrew.Data;

namespace PirateCrew.UI.DebugUi
{
    /// <summary>
    /// 主菜单「调试场景」清单的数据：关卡一组（关卡资产表）+ 独立场景一组（Build Settings 里
    /// 登记、但不是应用外壳的场景）。
    ///
    /// 【为什么场景按登记表取】清单不另维护一份场景名单——新场景登记进 Build Settings 就自动
    /// 出现在这里（场景清单的唯一真源是编辑器侧的 BuildScenes）。清单只列**当前登记**的场景：
    /// 没登记的切不过去，也不该出现在「可进」列表里。
    ///
    /// 【纯数据】不碰 UnityEngine（登记表读取在控制器里），无头验证台可直接断言分组 / 排除 / 命名。
    /// </summary>
    public static class DebugSceneCatalog
    {
        /// <summary>条目类型（清单按此分组，同组连续）。</summary>
        public enum Kind
        {
            /// <summary>关卡资产：点行进 Battle，关卡号经待战槽传。</summary>
            Level = 0,

            /// <summary>独立场景：点行直接切场景名。</summary>
            Scene = 1,
        }

        /// <summary>清单一行。</summary>
        public readonly struct Entry
        {
            public readonly Kind Kind;

            /// <summary>关卡号（仅 <see cref="Kind.Level"/> 有效）。</summary>
            public readonly int LevelNumber;

            /// <summary>场景名（仅 <see cref="Kind.Scene"/> 有效；= 切场景事件的载荷）。</summary>
            public readonly string SceneName;

            /// <summary>行标签（列表项的唯一一条左对齐文本）。</summary>
            public readonly string Label;

            Entry(Kind kind, int levelNumber, string sceneName, string label)
            {
                Kind = kind;
                LevelNumber = levelNumber;
                SceneName = sceneName;
                Label = label;
            }

            /// <summary>关卡行：标签带关卡号（与出图参数 -pixelartLevel 的编号对得上）。</summary>
            public static Entry ForLevel(int levelNumber, string displayName)
            {
                return new Entry(Kind.Level, levelNumber, null, levelNumber + ". " + displayName);
            }

            /// <summary>场景行。</summary>
            public static Entry ForScene(string sceneName)
            {
                return new Entry(Kind.Scene, 0, sceneName, SceneLabel(sceneName));
            }
        }

        /// <summary>
        /// 应用外壳场景：入口 / 主菜单 / 战斗容器 / 管理屏。它们是流程节点不是「可进的地方」，
        /// 也不该从主菜单直接跳（Battle 要带待战关卡、管理屏有自己的返回路径）。
        /// </summary>
        static readonly string[] ShellScenes =
        {
            SceneNames.Bootstrapper,
            SceneNames.MainMenu,
            SceneNames.Battle,
            SceneNames.CrewManagement,
            SceneNames.LevelSelect,
        };

        /// <summary>场景名 → 中文说明（调试清单专用；未登记的场景直接显示原名）。</summary>
        static readonly Dictionary<string, string> DisplayNames = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "PixelartPilot", "像素化试点" },
            { "PixelartCharCamDebug", "角色镜头调试场" },
            { "PixelartAssetInspect", "资产特写观察" },
            { "PixelartCloud", "云端漫步（像素）" },
            { "PixelartSkyIsland", "天空之岛（像素）" },
            { "PixelartChemPlant", "废弃化工厂（美术件试点）" },
            { "PixelartChemPlantTeam", "废弃化工厂·六件并行" },
            { "PixelartChemPlantMerged", "废弃化工厂·两关合并" },
            { "PixelartMechDemo", "机械标准件示范" },
            { "PixelartMechAnim", "机械机关展示场" },
            { "UIShowcase", "UI 组件展示" },
            { "WaterLab", "水体实验场" },
        };

        /// <summary>是否为应用外壳场景（外壳场景不进清单）。</summary>
        public static bool IsShellScene(string sceneName)
        {
            return Array.IndexOf(ShellScenes, sceneName) >= 0;
        }

        /// <summary>场景名 → 行标签：中文说明 + 原名（原名是调试要用的那个键）；无说明的只出原名。</summary>
        public static string SceneLabel(string sceneName)
        {
            return DisplayNames.TryGetValue(sceneName, out string display)
                ? display + "  " + sceneName
                : sceneName;
        }

        /// <summary>
        /// 建清单：先关卡（按关卡号升序），再独立场景（保持传入顺序 = Build Settings 登记顺序）。
        /// 传入的是场景**资产路径**，只取文件名；外壳场景与空路径跳过；同一场景重复登记只列一次。
        /// </summary>
        public static List<Entry> Build(IReadOnlyList<LevelAssetPayload> levels,
            IEnumerable<string> registeredScenePaths)
        {
            var entries = new List<Entry>();

            if (levels != null)
            {
                var ordered = new List<LevelAssetPayload>(levels);
                ordered.Sort((a, b) => a.levelNumber.CompareTo(b.levelNumber));
                foreach (LevelAssetPayload level in ordered)
                    entries.Add(Entry.ForLevel(level.levelNumber, level.displayName));
            }

            if (registeredScenePaths != null)
            {
                var seen = new HashSet<string>(StringComparer.Ordinal);
                foreach (string path in registeredScenePaths)
                {
                    string sceneName = string.IsNullOrEmpty(path)
                        ? null
                        : Path.GetFileNameWithoutExtension(path);
                    if (string.IsNullOrEmpty(sceneName) || IsShellScene(sceneName) || !seen.Add(sceneName))
                        continue;

                    entries.Add(Entry.ForScene(sceneName));
                }
            }

            return entries;
        }
    }
}
