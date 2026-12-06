#if UNITY_EDITOR
using System.Collections.Generic;
using NUnit.Framework;
using CheckersBrawl.Data;
using UnityEditor;
using UnityEngine;
using CheckersBrawl.Data.Levels;

namespace CheckersBrawl.Battle.Tests
{
    /// <summary>
    /// 关卡数据资产的 **Unity 侧内容门禁**（EditMode）：只有真正在编辑器里加载得到的资产才算数。
    ///
    /// 【为什么单独一个文件 + #if UNITY_EDITOR】它必须用 <c>AssetDatabase</c>/<c>Resources</c>，而
    /// 无头验证台把 <c>Assets/Tests/Battle/*.cs</c> 编进不引用 UnityEditor 的域——不加条件会
    /// 直接把主控的 Battle 域门禁打成编译错误（同 <c>Assets/Art/Tests/PixelArtTextureImportTests</c>
    /// 的处置）。加条件后：Unity 侧照常发现并执行；无头侧该文件编译为空。
    ///
    /// 【它多验了什么（无头侧验不到的）】
    ///   ① 手写/generated 的 `.asset` YAML 真能被 Unity 反序列化成 <see cref="LevelDefinition"/> /
    ///   ② <c>Resources.Load("LevelCatalog")</c> 能取到清单，且清单把资产目录里的**全部**关卡资产带进来
    ///      （清单条数与 <c>AssetDatabase</c> 找到的关卡资产数自洽比较，不写死关数）；
    ///   ③ 校验器（<see cref="CheckersBrawl.EditorTools.LevelAssetValidator"/>）在同一批资产上零错误。
    ///
    /// 跑法：Test Runner → EditMode；无头跑法见 AGENTS.md「调试规范」。
    /// </summary>
    [TestFixture]
    public class LevelAssetGateTests
    {
        const string LevelsFolder = "Assets/Data/Levels";

        [Test]
        public void Catalog_LoadsFromResources_WithEveryLevelAsset()
        {
            var catalog = Resources.Load<LevelCatalog>(LevelAssetSchema.CatalogResourcePath);
            Assert.That(catalog, Is.Not.Null,
                "Resources.Load(\"" + LevelAssetSchema.CatalogResourcePath + "\") 取不到清单——"
                + "清单必须落在 Assets/Data/Levels/Resources/ 下才会进构建包");

            int levelAssets = AssetDatabase.FindAssets("t:LevelDefinition", new[] { LevelsFolder }).Length;
            Assert.That(levelAssets, Is.GreaterThan(0),
                "关卡资产目录里没有任何关卡资产——门禁拒绝空跑");
            Assert.That(catalog.Levels.Count, Is.EqualTo(levelAssets),
                "清单里的关卡数应等于资产目录里的关卡资产数（新增关卡要登记进 LevelCatalog）");

            for (int i = 0; i < catalog.Levels.Count; i++)
                Assert.That(catalog.Levels[i], Is.Not.Null, "清单 levels[" + i + "] 是空引用");
        }

        [Test]
        public void Assets_DeserializeIntoPayloads_EqualToGoldenJson()
        {
            int checkedAssets = 0;

            // 关卡资产：反序列化出的载荷必须与 golden JSON 解析出的载荷逐字段一致
            // （字段顺序/名字对不上、m_Script guid 指错脚本，都会在这里现形）。
            string[] levelGuids = AssetDatabase.FindAssets("t:LevelDefinition", new[] { LevelsFolder });
            for (int i = 0; i < levelGuids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(levelGuids[i]);
                var asset = AssetDatabase.LoadAssetAtPath<LevelDefinition>(path);
                Assert.That(asset, Is.Not.Null, path + " 加载失败（m_Script guid 不对？）");

                string goldenPath = LevelsFolder + "/_golden/" + asset.Data.assetName + ".json";
                LevelAssetPayload expected =
                    LevelAssetJson.ReadLevel(System.IO.File.ReadAllText(goldenPath));
                Assert.That(expected, Is.Not.Null, goldenPath + " 解析失败");

                Assert.That(LevelAssetJson.Write(asset.Data), Is.EqualTo(LevelAssetJson.Write(expected)),
                    path + " 反序列化出的数据与 golden JSON 不一致");
                checkedAssets++;
            }

            // 计数 = 上面循环实际对过的资产数：必须等于资产目录里的关卡资产数，且非空
            //（0 == 0 的空跑不能算绿灯）。
            Assert.That(levelGuids.Length, Is.GreaterThan(0), "关卡资产目录里没有任何关卡资产");
            Assert.That(checkedAssets, Is.EqualTo(levelGuids.Length),
                "应逐个对过资产目录里的全部关卡资产");
        }

        [Test]
        public void LevelAssetValidator_ReportsNoErrors()
        {
            object report = RunValidator();
            Assert.That(report, Is.Not.Null);

            var errors = (System.Collections.IList)report.GetType()
                .GetField("Errors", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance)
                .GetValue(report);

            Assert.That(errors.Count, Is.EqualTo(0),
                "关卡资产校验失败：\n" + JoinToList(errors));
        }

         const string ValidatorTypeName =
            "CheckersBrawl.EditorTools.LevelAssetValidator, Assembly-CSharp-Editor";

        static object RunValidator()
        {
            System.Type type = System.Type.GetType(ValidatorTypeName, throwOnError: false);
            if (type == null)
            {
                // 单汇编工具链（无头验证台把全工程源码编进一个程序集）下兜底按类型名找。
                System.Reflection.Assembly[] assemblies = System.AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < assemblies.Length && type == null; i++)
                    type = assemblies[i].GetType("CheckersBrawl.EditorTools.LevelAssetValidator", false);
            }

            Assert.That(type, Is.Not.Null,
                "找不到关卡资产校验器（CheckersBrawl.EditorTools.LevelAssetValidator）——被改名或删了？");

            System.Reflection.MethodInfo validate = type.GetMethod(
                "Validate", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
            Assert.That(validate, Is.Not.Null, "校验器缺少静态 Validate()");
            return validate.Invoke(null, null);
        }

        static string JoinToList(System.Collections.IList items)
        {
            var lines = new List<string>(items.Count);
            for (int i = 0; i < items.Count; i++)
                lines.Add(System.Convert.ToString(items[i]));
            return string.Join("\n", lines);
        }
    }
}
#endif