using System;
using System.Collections.Generic;
using System.IO;
using CheckersBrawl.Core;
using CheckersBrawl.Data;
using CheckersBrawl.Data.Levels;

namespace CheckersBrawl.UI.DebugUi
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

            /// <summary>场景行：标签带场景组序号（S01、S02…，与关卡号区分）。</summary>
            public static Entry ForScene(string sceneName, int sceneNumber)
            {
                return new Entry(Kind.Scene, 0, sceneName,
                    "S" + sceneNumber.ToString("00") + ". " + SceneLabel(sceneName));
            }
        }

        /// <summary>场景名 → 中文说明（调试清单专用；未登记的场景直接显示原名）。</summary>
        static readonly Dictionary<string, string> DisplayNames = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "PixelartPilot", "像素化试点" },
            { "PixelartCharCamDebug", "角色镜头调试场" },
            { "PixelartAssetInspect", "资产特写观察" },
            { "PixelartCloud", "云端漫步（像素）" },
            { "GeometryProbe", "几何基元探针" },
            { "PixelartCrewProbe", "角色像素探针" },
            { "GemAtelierShowcase", "宝石切工出图" },
            { "PixelartGemSlab", "宝石板宝藏" },
            { "PixelartGemMap", "巨宝石金币岛" },
            { "PixelartMechDemo", "机械标准件示范" },
            { "PixelartMechAnim", "机械机关展示场" },
            { "UIShowcase", "UI 组件展示" },
            { "WaterLab", "水体实验场" },
            { "MotifLab", "多母题表现力合集" },
            { SceneNames.OutlineLab, "状态描边与物件指示实验室" },
        };

        /// <summary>
        /// 已补成可玩关卡的展示场：它们由关卡资产库出「关卡」行，不再在「场景」组重复列。
        /// 场景资产仍留在 Build Settings（编辑器里可直接打开做美术）。
        /// </summary>
        static readonly HashSet<string> PlayableLevelScenes = new HashSet<string>(StringComparer.Ordinal)
        {
            "PixelartGemMap",
            "PixelartMechDemo",
            "PixelartMechAnim",
        };

        /// <summary>
        /// 是否为应用外壳场景（外壳场景不进清单）。名单唯一真源在
        /// <see cref="SceneNames.IsShellScene"/>——调试清单的排除与调试场 ESC 出口的排除
        /// 必须是同一份，否则会出现"清单里能进、ESC 却退不回来"的错位。
        /// </summary>
        public static bool IsShellScene(string sceneName)
        {
            return SceneNames.IsShellScene(sceneName);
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
                int sceneNumber = 1;
                foreach (string path in registeredScenePaths)
                {
                    string sceneName = string.IsNullOrEmpty(path)
                        ? null
                        : Path.GetFileNameWithoutExtension(path);
                    if (string.IsNullOrEmpty(sceneName) || IsShellScene(sceneName) || !seen.Add(sceneName))
                        continue;
                    if (PlayableLevelScenes.Contains(sceneName))
                        continue;

                    entries.Add(Entry.ForScene(sceneName, sceneNumber++));
                }
            }

            return entries;
        }
    }
}
