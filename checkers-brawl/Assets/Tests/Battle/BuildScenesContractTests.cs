using System.Collections.Generic;
using NUnit.Framework;
using CheckersBrawl.Core;
using UnityEditor;

namespace CheckersBrawl.Tests
{
    /// <summary>
    /// 编辑器 Build Settings 场景表回归（机制性堵漏）：
    /// 根因是场景装配器各持硬编码清单互写，写表收口到
    /// <c>CheckersBrawl.EditorTools.BuildScenes.EditorRegistrationScenes()</c> 单一真源；
    /// 本测试钉住底线——**任何**写场景表的代码跑完后，全部「运行时按名载入」的场景
    /// 必须都在表内且 enabled。缺一个当场红，而不是等某天发现组件展示又白了。
    /// （要读 <c>EditorBuildSettings.scenes</c>——UnityEditor 域专属，harness 纯 dotnet 域自动 Ignore。）
    /// </summary>
    public class BuildScenesContractTests
    {
        static readonly string[] RequiredSceneNames =
        {
            SceneNames.Bootstrapper,
            SceneNames.MainMenu,
            SceneNames.Battle,
            SceneNames.CrewManagement,
            SceneNames.LevelSelect,
        };

        [Test]
        public void EditorBuildSettings_ContainsAllRuntimeLoadableScenes_Enabled()
        {
            if (!IsUnityRuntimeDomain())
                Assert.Ignore("非 Unity 运行时（无头验证台纯 dotnet）：EditorBuildSettings 要 "
                    + "UnityEditor——本断言由 EditMode 收口。");

            HashSet<string> enabledPaths = CollectEnabledScenePaths();

            foreach (string name in RequiredSceneNames)
            {
                string path = SceneNames.PathOf(name);
                Assert.IsTrue(enabledPaths.Contains(path),
                    "Build Settings 缺少场景 " + path + "——又有代码用自带清单覆盖了场景表"
                    + "（UIShowcase 历史上被这样摘过四次。修复：写表一律走"
                    + " BuildScenes.EditorRegistrationScenes 单一真源）");
            }
        }

        [Test]
        public void ReleaseSceneSet_PassesReleaseValidation()
        {
            if (!IsUnityRuntimeDomain())
                Assert.Ignore("非 Unity 运行时（无头验证台纯 dotnet）：场景集校验要读场景资产——本断言由 EditMode 收口。");

            System.Type buildScenes = BuildScenesType();
            string[] problems = InvokeValidate(buildScenes, InvokeStringArray(buildScenes, "ReleaseSet"), true);

            Assert.IsEmpty(problems, "发行预检必须零问题，否则 Release 出不了包：" + string.Join("；", problems));
        }

        [Test]
        public void DevelopmentSceneSet_PassesValidation()
        {
            if (!IsUnityRuntimeDomain())
                Assert.Ignore("非 Unity 运行时（无头验证台纯 dotnet）：场景集校验要读场景资产——本断言由 EditMode 收口。");

            System.Type buildScenes = BuildScenesType();
            string[] problems = InvokeValidate(buildScenes, InvokeStringArray(buildScenes, "DevelopmentSet"), false);

            Assert.IsEmpty(problems, "开发场景集必须零问题：" + string.Join("；", problems));
        }

        [Test]
        public void Validate_FlagsRuntimeSceneMissingFromSet()
        {
            if (!IsUnityRuntimeDomain())
                Assert.Ignore("非 Unity 运行时（无头验证台纯 dotnet）：场景集校验要读场景资产——本断言由 EditMode 收口。");

            System.Type buildScenes = BuildScenesType();
            var scenes = new List<string>(InvokeStringArray(buildScenes, "ReleaseSet"));
            scenes.Remove(SceneNames.Battle);

            string[] problems = InvokeValidate(buildScenes, scenes.ToArray(), true);

            bool flagged = false;
            foreach (string problem in problems)
                flagged |= problem.Contains(SceneNames.Battle);
            Assert.IsTrue(flagged,
                "发行集漏掉 Battle 时校验必须报出来——仅开发名单的豁免不能把真正的漏场景也放过。");
        }

        [Test]
        public void DemoSceneSet_PassesValidation_WithoutLabOrGallery()
        {
            if (!IsUnityRuntimeDomain())
                Assert.Ignore("读取场景资产需要 Unity 编辑器域。");

            System.Type type = BuildScenesType();
            string[] demo = InvokeStringArray(type, "DemoSet");
            CollectionAssert.AreEqual(RequiredSceneNames, demo);
            var validate = type.GetMethod("ValidateDemo");
            Assert.IsEmpty((List<string>)validate.Invoke(null, new object[] { demo }));

            demo[4] = SceneNames.UIShowcase;
            Assert.IsNotEmpty((List<string>)validate.Invoke(null, new object[] { demo }));
        }

        [Test]
        public void DemoConfig_DefaultsToReleaseWithoutZip_AndRejectsDevelopment()
        {
            if (!IsUnityRuntimeDomain())
                Assert.Ignore("读取场景资产需要 Unity 编辑器域。");

            System.Type type = BuildScenesType().Assembly.GetType("CheckersBrawl.EditorTools.BuildSystem.BuildConfig");
            var parse = type.GetMethod("Parse");
            object[] args = { new[] { "-buildScenes", "demo" }, null };
            object config = parse.Invoke(null, args);
            Assert.IsEmpty((List<string>)args[1]);
            Assert.IsFalse((bool)type.GetField("Zip").GetValue(config));

            args[0] = new[] { "-buildScenes", "demo", "-buildFlavor", "development", "-buildZip", "-buildNoZip" };
            parse.Invoke(null, args);
            var problems = (List<string>)args[1];
            Assert.IsTrue(problems.Exists(problem => problem.Contains("-buildNoZip")));
            Assert.IsTrue(problems.Exists(problem => problem.Contains("release")));
        }

        [Test]
        public void DemoPackedAssets_FlagsLabAndLegacyAudio_ButAllowsSharedPlayPrefab()
        {
            if (!IsUnityRuntimeDomain())
                Assert.Ignore("打包器在 Unity 编辑器程序集。");

            var type = BuildScenesType().Assembly.GetType("CheckersBrawl.EditorTools.BuildSystem.BuildScript");
            var check = type.GetMethod("DemoBlockedPackedAssets",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            string[] paths = { SceneNames.PathOf(SceneNames.Battle), "Assets/Scenes/Lab/GameplayPropGallery.unity",
                "Assets/Resources/CheckersBrawlAudio/SfxExplosion.wav",
                "Assets/Resources/GameplayProps/SupplyBeaconViewArt.asset" };

            CollectionAssert.AreEquivalent(new[] { paths[1], paths[2] },
                (string[])check.Invoke(null, new object[] { paths }));
        }

        /// <summary>
        /// 经反射取 <c>BuildScenes</c>：它在预定义的编辑器程序集里，测试程序集引用不到它，
        /// 直接写类型会让整个测试程序集编译不过。
        /// </summary>
        static System.Type BuildScenesType()
        {
            System.Type type = null;
            System.Reflection.Assembly[] assemblies = System.AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < assemblies.Length && type == null; i++)
                type = assemblies[i].GetType("CheckersBrawl.EditorTools.BuildSystem.BuildScenes");

            Assert.IsNotNull(type, "找不到 BuildScenes 类型。");
            return type;
        }

        static string[] InvokeStringArray(System.Type type, string methodName)
        {
            var method = type.GetMethod(methodName, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
            return (string[])method.Invoke(null, null);
        }

        static string[] InvokeValidate(System.Type type, string[] scenes, bool requireReleaseSafe)
        {
            var method = type.GetMethod("Validate", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
            var problems = (List<string>)method.Invoke(null, new object[] { scenes, requireReleaseSafe });
            return problems.ToArray();
        }
        /// <summary>读 Build Settings 场景表。<c>EditorBuildSettingsScene</c> 在 UnityEditor 程序集里，
        /// 必须独立成方法：缺失程序集的类型让**整个方法体** JIT 失败，守卫语句放在同一个方法里
        /// 会连跑的机会都没有（实测）。</summary>
        static HashSet<string> CollectEnabledScenePaths()
        {
            var enabledPaths = new HashSet<string>();
            foreach (EditorBuildSettingsScene scene in EditorBuildSettings.scenes)
            {
                if (scene.enabled)
                    enabledPaths.Add(scene.path);
            }
            return enabledPaths;
        }

        /// <summary>反射探测是否在 Unity 运行时域（纯 dotnet 域拿不到 Application.dataPath）。</summary>
        static bool IsUnityRuntimeDomain()
        {
            try
            {
                System.Type appType = System.Type.GetType("UnityEngine.Application, UnityEngine.CoreModule");
                System.Reflection.PropertyInfo dataPath = appType?.GetProperty("dataPath",
                    System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                return !string.IsNullOrEmpty(dataPath?.GetValue(null) as string);
            }
            catch
            {
                return false;
            }
        }
    }
}
