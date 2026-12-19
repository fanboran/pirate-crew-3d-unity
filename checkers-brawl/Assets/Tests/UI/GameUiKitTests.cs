using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Xml.Linq;
using NUnit.Framework;
using CheckersBrawl.UI.Skin;

namespace CheckersBrawl.Tests.UI
{
    /// <summary>
    /// 游戏专用双风格九宫格体系（<c>gk_*</c> 原味 + <c>tk_*</c> 战术）的纯 C# 契约测试：
    /// 验证 <see cref="GameUiCatalog"/> 的全部枚举映射、盘上 <c>theme.xml</c> / <c>theme.xml.txt</c>
    /// 同步一致性、<c>Parts/*.png</c> 与 <c>.meta</c> 完备性，以及全部 12 条新增交互样式在
    /// <see cref="AseThemeLayers"/> 中的四态与禁用双层影子字解析。
    /// 不触碰 Unity 运行时对象，可在无头验证台与 Unity EditMode 双域运行。
    /// </summary>
    public sealed class GameUiKitTests
    {
        [Test]
        public void Catalog_AllPartIds_Are176UniqueAndExistInThemeXml()
        {
            GameUiPart[] enumValues = (GameUiPart[])Enum.GetValues(typeof(GameUiPart));
            Assert.AreEqual(GameUiCatalog.PartsPerStyle, enumValues.Length,
                "GameUiPart 枚举条目数必须等于 GameUiCatalog.PartsPerStyle。");

            XDocument doc = LoadThemeDocument();
            Dictionary<string, bool> themeParts = ReadThemePartSlicedMap(doc);

            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (GameUiStyle style in new[] { GameUiStyle.Classic, GameUiStyle.Tactical })
            {
                string expectedPrefix = style == GameUiStyle.Tactical ? "tk_" : "gk_";
                foreach (GameUiPart part in enumValues)
                {
                    string id = GameUiCatalog.PartId(part, style);
                    Assert.IsTrue(id.StartsWith(expectedPrefix, StringComparison.Ordinal),
                        "部件 {0}/{1} 的 id \"{2}\" 缺少预期前缀 {3}。", style, part, id, expectedPrefix);
                    Assert.IsTrue(seen.Add(id), "部件 id 重复：{0}", id);
                    Assert.IsTrue(themeParts.TryGetValue(id, out bool isSliced),
                        "theme.xml <parts> 缺少 GameUiCatalog 声明的部件 \"{0}\"。", id);

                    bool expectedSliced = !GameUiCatalog.IsFixedSize(part);
                    Assert.AreEqual(expectedSliced, isSliced,
                        "部件 \"{0}\" 在 theme.xml 的切片/固定尺寸形态与 GameUiCatalog.IsFixedSize 不一致。", id);
                }
            }

            Assert.AreEqual(GameUiCatalog.PartsPerStyle * 2, seen.Count);
            Assert.AreEqual(seen.Count, GameUiCatalog.AllPartIds().Count);
        }

        [Test]
        public void ThemeXml_MatchesResourcesAseWidgetsMirror()
        {
            string root = FindProjectRoot();
            string srcPath = Path.Combine(root, "Assets", "Art", "Sprites", "UI", "Aseprite", "theme.xml");
            string mirrorPath = Path.Combine(root, "Assets", "Resources", "AseWidgets", "theme.xml.txt");

            Assert.IsTrue(File.Exists(mirrorPath), "Resources 同步副本缺失：" + mirrorPath);
            Assert.AreEqual(File.ReadAllText(srcPath), File.ReadAllText(mirrorPath),
                "Resources/AseWidgets/theme.xml.txt 与 Assets/Art/Sprites/UI/Aseprite/theme.xml 内容不一致。");
        }

        [Test]
        public void Catalog_All12Styles_ResolveValidPartsAndDisabledShadowLayers()
        {
            string xml = File.ReadAllText(ThemeXmlPath());
            Dictionary<string, bool> themeParts = ReadThemePartSlicedMap(XDocument.Parse(xml));
            IReadOnlyDictionary<string, AseThemeStyle> styles = AseThemeLayers.ParseStylesFromText(xml);

            IReadOnlyList<string> styleIds = GameUiCatalog.AllStyleIds();
            Assert.AreEqual(GameUiCatalog.StylesPerTheme * 2, styleIds.Count);

            AseStates[] statesToCheck =
            {
                AseStates.None,
                AseStates.Mouse,
                AseStates.Focus,
                AseStates.Selected,
                AseStates.Selected | AseStates.Capture,
                AseStates.Disabled,
            };

            foreach (string styleId in styleIds)
            {
                Assert.IsTrue(styles.TryGetValue(styleId, out AseThemeStyle style),
                    "theme.xml <styles> 缺少游戏交互样式 \"{0}\"。", styleId);

                foreach (AseStates state in statesToCheck)
                {
                    string partId = AseThemeLayers.ResolveBackgroundPart(style, state);
                    Assert.IsNotEmpty(partId, "样式 \"{0}\" 在状态 {1} 解析不到底皮件。", styleId, state);
                    Assert.IsTrue(themeParts.ContainsKey(partId),
                        "样式 \"{0}\" 在状态 {1} 指向了不存在的部件 \"{2}\"。", styleId, state, partId);
                }

                // 按钮与武器槽在禁用态必须命中双层影子字（background 影子 + disabled 盖面）
                if (!styleId.EndsWith("_dock_tab", StringComparison.Ordinal))
                {
                    List<AseThemeLayer> disabledText = AseThemeLayers.ResolveTextLayers(style, AseStates.Disabled);
                    Assert.AreEqual(2, disabledText.Count,
                        "样式 \"{0}\" 在禁用态应解析出 2 条 text 层（双层影子字），实际 {1} 条。",
                        styleId, disabledText.Count);
                }
            }
        }

        [Test]
        public void Catalog_PartsDirectory_HasPngAndMetaForEveryGameUiPart()
        {
            string partsDir = Path.Combine(FindProjectRoot(), "Assets", "Art", "Sprites", "UI", "Aseprite", "Parts");
            var missing = new List<string>();
            foreach (string id in GameUiCatalog.AllPartIds())
            {
                string png = Path.Combine(partsDir, id + ".png");
                string meta = png + ".meta";
                if (!File.Exists(png))
                    missing.Add(id + ".png");
                if (!File.Exists(meta))
                    missing.Add(id + ".png.meta");
            }
            Assert.IsEmpty(missing, "Aseprite/Parts 缺失游戏拼装件资产：" + string.Join(", ", missing));
        }

        // ------------------------------------------------------------------
        // 工程根与 XML 辅助（纯 C#，与 ThemeColorParityTests 同口径）
        // ------------------------------------------------------------------

        static XDocument LoadThemeDocument()
        {
            return XDocument.Parse(File.ReadAllText(ThemeXmlPath()));
        }

        static string ThemeXmlPath()
        {
            string root = FindProjectRoot();
            if (string.IsNullOrEmpty(root))
                throw new InvalidOperationException("定位不到 Unity 工程根（checkers-brawl/）。");
            return Path.Combine(root, "Assets", "Art", "Sprites", "UI", "Aseprite", "theme.xml");
        }

        static Dictionary<string, bool> ReadThemePartSlicedMap(XDocument doc)
        {
            var map = new Dictionary<string, bool>(StringComparer.Ordinal);
            XElement partsEl = doc.Root?.Element("parts");
            Assert.IsNotNull(partsEl, "theme.xml 缺少 <parts> 段。");
            foreach (XElement p in partsEl.Elements("part"))
            {
                string id = (string)p.Attribute("id");
                if (!string.IsNullOrEmpty(id))
                    map[id] = p.Attribute("w1") != null;
            }
            return map;
        }

        static string FindProjectRoot()
        {
            string env = Environment.GetEnvironmentVariable("CHECKERSBRAWL_PROJECT_ROOT");
            if (!string.IsNullOrEmpty(env) && IsProjectRoot(env))
                return env;

            try
            {
                Type appType = Type.GetType("UnityEngine.Application, UnityEngine.CoreModule");
                PropertyInfo dataPath = appType?.GetProperty("dataPath", BindingFlags.Public | BindingFlags.Static);
                string assets = dataPath?.GetValue(null) as string;
                if (!string.IsNullOrEmpty(assets))
                {
                    string parent = Path.GetDirectoryName(assets.Replace('/', Path.DirectorySeparatorChar));
                    if (IsProjectRoot(parent))
                        return parent;
                }
            }
            catch (Exception)
            {
                // 非 Unity 运行时回落到 BaseDirectory 上溯
            }

            var dir = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            while (dir != null)
            {
                if (IsProjectRoot(dir.FullName))
                    return dir.FullName;
                string nested = Path.Combine(dir.FullName, "checkers-brawl");
                if (IsProjectRoot(nested))
                    return nested;
                dir = dir.Parent;
            }
            return null;
        }

        static bool IsProjectRoot(string path)
        {
            return !string.IsNullOrEmpty(path)
                && File.Exists(Path.Combine(path, "Assets", "Art", "Sprites", "UI", "Aseprite", "theme.xml"));
        }
    }
}
