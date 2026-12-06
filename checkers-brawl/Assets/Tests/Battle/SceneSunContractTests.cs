using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using NUnit.Framework;
using CheckersBrawl.Battle;
using CheckersBrawl.Rendering;
using CheckersBrawl.Rendering.Pixelart;
using UnityEngine;

namespace CheckersBrawl.Tests
{
    /// <summary>
    /// 场景主光的**序列化契约**：<see cref="SceneSunProfile"/> 的默认值、BattleRig 预制体里
    /// 烘进去的那盏主光、<see cref="CheckersBrawl.SceneArt.SceneSunShadow"/> 在场景件预制体上的
    /// 目标值，以及两档 URP 资产的主光阴影预算，逐字段钉住。
    ///
    /// 【为什么要读盘上的资产】主光由工厂创建、再被预制体保存成序列化副本——常量改了而预制体
    /// 没重跑装配，画面会停在旧值且不报错。本测试把「契约值 vs 盘上值」的漂移变成当场红；
    /// 修法一律是重跑对应装配/烘焙，不是改测试。
    ///
    /// 【无头可跑】只读资产文本 + 正则，不打开场景、不实例化 MonoBehaviour；UnityEngine
    /// 只用纯数据（Color/Vector3/Quaternion/Sun enum/Mathf 常量函数），不触发原生 ECall。
    /// 工程根解析顺序：环境变量 → 本测试源文件位置（CallerFilePath）→ 测试程序集 BaseDirectory 上溯。
    /// </summary>
    [TestFixture]
    public class SceneSunContractTests
    {
        const string BattleRigPrefab = "Assets/Prefabs/CheckersBrawl/Battle/BattleRig.prefab";
        const string CloudWalkPrefab = "Assets/Art/Models/SceneKit/CloudWalk.prefab";
        const string CrystalIslandPrefab = "Assets/Art/Models/SceneKit/CrystalIsland.prefab";
        const string AmbientDirectorScript = "Assets/Scripts/CheckersBrawl/Ambient/AmbientDirector.cs";
        const string SceneSunShadowScript = "Assets/Scripts/CheckersBrawl/SceneArt/SceneSunShadow.cs";
        const string BalancedUrpAsset = "Assets/Settings/URP/PC_Balanced_URPAsset.asset";
        const string PerformantUrpAsset = "Assets/Settings/URP/PC_Performant_URPAsset.asset";

        // ------------------------------------------------------------------
        // ① 契约常量
        // ------------------------------------------------------------------

        [Test]
        public void SceneSunProfile_LocksBattleFactoryDefaults()
        {
            Assert.AreEqual(PixelartSceneContract.SunColorHex, SceneSunProfile.SunColorHex,
                "主光色必须与像素化装配契约同源。");
            Assert.AreEqual(1.1f, SceneSunProfile.SunIntensity, 1e-6f);
            Assert.AreEqual(58f, SceneSunProfile.SunEuler.x, 1e-6f);
            Assert.AreEqual(140f, SceneSunProfile.SunEuler.y, 1e-6f);
            Assert.AreEqual(0f, SceneSunProfile.SunEuler.z, 1e-6f);

            Color color = SceneSunProfile.SunColor;
            Assert.AreEqual(1f, color.r, 1e-6f);
            Assert.AreEqual(1f, color.g, 1e-6f);
            Assert.AreEqual(1f, color.b, 1e-6f);
            Assert.AreEqual(1f, color.a, 1e-6f);

            // 四元数是 Euler(58,140,0) 的逐分量字面量；这里锁住它，防止只改欧拉角忘了同步。
            Quaternion q = SceneSunProfile.SunRotation;
            Assert.AreEqual(0.16581465f, q.x, 1e-6f);
            Assert.AreEqual(0.8218737f, q.y, 1e-6f);
            Assert.AreEqual(-0.455572f, q.z, 1e-6f);
            Assert.AreEqual(0.29913756f, q.w, 1e-6f);

            Assert.AreEqual(LightShadows.None, SceneSunProfile.ShadowMode,
                "战斗默认主光不投影；要投影的关卡由 SceneSunShadow 显式开。");
            Assert.AreEqual(0.65f, SceneSunProfile.ShadowStrength, 1e-6f);
            Assert.AreEqual(0.05f, SceneSunProfile.ShadowBias, 1e-6f);
            Assert.AreEqual(0.4f, SceneSunProfile.ShadowNormalBias, 1e-6f);
        }

        // ------------------------------------------------------------------
        // ② BattleRig 预制体：主光逐字段 + 场景太阳登记接线
        // ------------------------------------------------------------------

        [Test]
        public void BattleRigPrefab_DirectionalLight_MatchesProfile()
        {
            List<YamlDoc> docs = SplitDocuments(ReadAssetText(BattleRigPrefab));

            YamlDoc lightObject = FindByName(docs, "Directional Light");
            Assert.IsNotNull(lightObject, BattleRigPrefab + " 里找不到名为 Directional Light 的物体。");

            YamlDoc transform = FindComponent(docs, "4", lightObject.FileId);
            YamlDoc light = FindComponent(docs, "108", lightObject.FileId);
            Assert.IsNotNull(transform, "Directional Light 缺 Transform。");
            Assert.IsNotNull(light, "Directional Light 缺 Light 组件。");

            Assert.AreEqual("1", Field(light.Text, "m_Type"), "Directional Light 必须是平行光。");

            Vector4 color = ParseVector4(Field(light.Text, "m_Color"), "m_Color");
            Color expected = SceneSunProfile.SunColor;
            Assert.AreEqual(expected.r, color.x, 1e-5f, "预制体主光色漂移。");
            Assert.AreEqual(expected.g, color.y, 1e-5f, "预制体主光色漂移。");
            Assert.AreEqual(expected.b, color.z, 1e-5f, "预制体主光色漂移。");
            Assert.AreEqual(expected.a, color.w, 1e-5f, "预制体主光色漂移。");

            Assert.AreEqual(SceneSunProfile.SunIntensity, ParseFloat(Field(light.Text, "m_Intensity")), 1e-5f,
                "预制体主光强度漂移。");

            Quaternion rotation = ParseQuaternion(Field(transform.Text, "m_LocalRotation"));
            Quaternion expectedRotation = SceneSunProfile.SunRotation;
            Assert.AreEqual(expectedRotation.x, rotation.x, 1e-5f, "预制体主光姿态漂移。");
            Assert.AreEqual(expectedRotation.y, rotation.y, 1e-5f, "预制体主光姿态漂移。");
            Assert.AreEqual(expectedRotation.z, rotation.z, 1e-5f, "预制体主光姿态漂移。");
            Assert.AreEqual(expectedRotation.w, rotation.w, 1e-5f, "预制体主光姿态漂移。");

            Assert.AreEqual(((int)SceneSunProfile.ShadowMode).ToString(CultureInfo.InvariantCulture),
                NestedField(light.Text, "m_Type"), "预制体主光阴影模式漂移。");
            Assert.AreEqual(SceneSunProfile.ShadowStrength, ParseFloat(NestedField(light.Text, "m_Strength")), 1e-5f,
                "预制体主光阴影强度漂移。");
            Assert.AreEqual(SceneSunProfile.ShadowBias, ParseFloat(NestedField(light.Text, "m_Bias")), 1e-5f,
                "预制体主光深度偏置漂移。");
            Assert.AreEqual(SceneSunProfile.ShadowNormalBias, ParseFloat(NestedField(light.Text, "m_NormalBias")), 1e-5f,
                "预制体主光法线偏置漂移。");
        }

        [Test]
        public void BattleRigPrefab_AmbientDirector_RegistersSceneSun()
        {
            string scriptGuid = ReadScriptGuid(AmbientDirectorScript);
            List<YamlDoc> docs = SplitDocuments(ReadAssetText(BattleRigPrefab));

            var director = FindByScript(docs, scriptGuid);
            Assert.IsNotNull(director, BattleRigPrefab + " 里找不到 AmbientDirector（场景太阳登记者）。");

            Match sun = Regex.Match(director.Text, @"(?m)^  sunLight: \{fileID: (-?\d+)\}$");
            Assert.IsTrue(sun.Success, "AmbientDirector.sunLight 字段缺失——运行时无法登记 RenderSettings.sun。");
            Assert.AreNotEqual("0", sun.Groups[1].Value,
                "AmbientDirector.sunLight 未接线：战斗关 RenderSettings.sun 的第一环会重新变空。");

            // 战斗关的预设应用是关的；太阳登记必须走 Awake 的无条件路径，而不是 applyPresetOnStart。
            Assert.AreEqual("0", Field(director.Text, "applyPresetOnStart"),
                "BattleRig 的 applyPresetOnStart 应为 0（默认光由工厂/SceneSunProfile 定）；"
                + "若打开，正午档会覆盖战斗默认光，需同步改光照契约与测试。");

            // 接线目标必须真的是那盏 Directional Light（防止指向别的灯或空对象）。
            YamlDoc lightObject = FindByName(docs, "Directional Light");
            YamlDoc light = FindComponent(docs, "108", lightObject.FileId);
            Assert.AreEqual(light.FileId, sun.Groups[1].Value,
                "AmbientDirector.sunLight 没有指向 Directional Light。");
        }

        // ------------------------------------------------------------------
        // ③ 场景件：SceneSunShadow 的目标模式/强度
        // ------------------------------------------------------------------

        [Test]
        public void SceneSunShadowPrefabs_PinHardStrengthOne()
        {
            string scriptGuid = ReadScriptGuid(SceneSunShadowScript);

            foreach (string prefab in new[] { CloudWalkPrefab, CrystalIslandPrefab })
            {
                List<YamlDoc> docs = SplitDocuments(ReadAssetText(prefab));
                var matches = new List<YamlDoc>();
                for (int i = 0; i < docs.Count; i++)
                {
                    if (docs[i].ClassId == "114" && docs[i].Text.Contains("guid: " + scriptGuid + ","))
                        matches.Add(docs[i]);
                }

                Assert.AreEqual(1, matches.Count, prefab + " 应恰好挂 1 个 SceneSunShadow，实为 "
                    + matches.Count + "（重跑套件烘焙）。");
                YamlDoc shadow = matches[0];

                Assert.AreEqual("1", Field(shadow.Text, "targetShadows"),
                    prefab + " 的 SceneSunShadow.targetShadows 必须是 Hard（1）。");
                Assert.AreEqual("1", Field(shadow.Text, "shadowStrength"),
                    prefab + " 的 SceneSunShadow.shadowStrength 必须是 1（岛影两档按衰减硬切）。");
            }
        }

        // ------------------------------------------------------------------
        // ④ URP 主光阴影预算：单级级联 + 覆盖全场视深
        // ------------------------------------------------------------------

        [Test]
        public void UrpAssets_UseSingleCascadeShadowBudget()
        {
            foreach (string asset in new[] { BalancedUrpAsset, PerformantUrpAsset })
            {
                string text = ReadAssetText(asset);

                Assert.AreEqual(1, IntField(text, "m_MainLightShadowsSupported"),
                    asset + " 必须支持主光阴影。");
                Assert.AreEqual(SceneShadowBudget.CascadeCount, IntField(text, "m_ShadowCascadeCount"),
                    asset + " 的级联数必须等于 SceneShadowBudget（正交相机下多级是错级来源）。");
                Assert.AreEqual(SceneShadowBudget.Distance, FloatField(text, "m_ShadowDistance"), 1e-4f,
                    asset + " 的阴影距离必须等于 SceneShadowBudget（要覆盖全场视深）。");
                Assert.AreEqual(SceneShadowBudget.MainLightShadowmapResolution,
                    IntField(text, "m_MainLightShadowmapResolution"),
                    asset + " 的主光阴影图分辨率必须等于 SceneShadowBudget。");
            }
        }

        [Test]
        public void ShadowBudget_CoversFullFieldCameraDepth()
        {
            // 正交相机每个像素共享同一视线方向：屏顶地面点的视深 = 机位距离 + 正交半高 / tan(俯角)。
            // 装配基准取景是全场档（CameraFraming.FullFieldOrthoSize），它比运行时 15 m 窗更宽，
            // 是阴影距离必须覆盖的最坏情况。
            float required = CameraFraming.MinFarClipForOrthoSize(CameraFraming.FullFieldOrthoSize);
            Assert.LessOrEqual(required, SceneShadowBudget.Distance,
                "阴影距离 " + SceneShadowBudget.Distance + " 小于全场档屏顶视深 " + required
                + "——画面外缘会落到所有级联之外，收不到影子。");

            // 只有一个级联：正交相机没有「近处小、远处大」的透视收益，切多级只会按视深错位。
            Assert.AreEqual(1, SceneShadowBudget.CascadeCount, "正交相机主光应使用单级级联。");

            // 阴影距离不得超过相机远裁剪：超出的部分不会被渲染，等于白算一段阴影预算。
            Assert.LessOrEqual(SceneShadowBudget.Distance, CameraFraming.OrthoFarClip,
                "阴影距离超过相机远裁剪（CameraFraming.OrthoFarClip）——要同步远裁剪或缩小阴影距离。");
        }

        // ------------------------------------------------------------------
        // 资产文本解析（纯 C#，不依赖 UnityEditor）
        // ------------------------------------------------------------------

        sealed class YamlDoc
        {
            public string ClassId;
            public string FileId;
            public string Text;

            public override string ToString()
            {
                return "!u!" + ClassId + " &" + FileId;
            }
        }

        static List<YamlDoc> SplitDocuments(string text)
        {
            var docs = new List<YamlDoc>();
            MatchCollection headers = Regex.Matches(text, @"(?m)^--- !u!(\d+) &(-?\d+)\r?\n");
            for (int i = 0; i < headers.Count; i++)
            {
                int start = headers[i].Index + headers[i].Length;
                int end = i + 1 < headers.Count ? headers[i + 1].Index : text.Length;
                docs.Add(new YamlDoc
                {
                    ClassId = headers[i].Groups[1].Value,
                    FileId = headers[i].Groups[2].Value,
                    Text = text.Substring(start, end - start),
                });
            }
            return docs;
        }

        static YamlDoc FindByName(List<YamlDoc> docs, string name)
        {
            for (int i = 0; i < docs.Count; i++)
            {
                if (docs[i].ClassId == "1" && Field(docs[i].Text, "m_Name") == name)
                    return docs[i];
            }
            return null;
        }

        static YamlDoc FindComponent(List<YamlDoc> docs, string classId, string gameObjectFileId)
        {
            for (int i = 0; i < docs.Count; i++)
            {
                if (docs[i].ClassId != classId)
                    continue;
                Match owner = Regex.Match(docs[i].Text, @"(?m)^  m_GameObject: \{fileID: (-?\d+)\}$");
                if (owner.Success && owner.Groups[1].Value == gameObjectFileId)
                    return docs[i];
            }
            return null;
        }

        static YamlDoc FindByScript(List<YamlDoc> docs, string scriptGuid)
        {
            for (int i = 0; i < docs.Count; i++)
            {
                if (docs[i].ClassId == "114" && docs[i].Text.Contains("guid: " + scriptGuid + ","))
                    return docs[i];
            }
            return null;
        }

        /// <summary>顶层字段（2 空格缩进）。</summary>
        static string Field(string text, string name)
        {
            Match m = Regex.Match(text, @"(?m)^  " + Regex.Escape(name) + @": (.*)$");
            return m.Success ? m.Groups[1].Value.Trim() : null;
        }

        /// <summary>嵌套字段（4 空格缩进，例如 Light.m_Shadows 里的 m_Type）。</summary>
        static string NestedField(string text, string name)
        {
            Match m = Regex.Match(text, @"(?m)^    " + Regex.Escape(name) + @": (.*)$");
            return m.Success ? m.Groups[1].Value.Trim() : null;
        }

        static int IntField(string text, string name)
        {
            string raw = Field(text, name);
            Assert.IsNotNull(raw, "找不到整数字段 " + name);
            return int.Parse(raw, CultureInfo.InvariantCulture);
        }

        static float FloatField(string text, string name)
        {
            string raw = Field(text, name);
            Assert.IsNotNull(raw, "找不到浮点字段 " + name);
            return ParseFloat(raw);
        }

        static float ParseFloat(string raw)
        {
            Assert.IsNotNull(raw, "缺少数值字段。");
            return float.Parse(raw, NumberStyles.Float, CultureInfo.InvariantCulture);
        }

        static Vector4 ParseVector4(string raw, string field)
        {
            Match m = Regex.Match(raw ?? "",
                @"^\{r: ([^,]+), g: ([^,]+), b: ([^,]+), a: ([^}]+)\}$");
            Assert.IsTrue(m.Success, field + " 解析失败: " + raw);
            return new Vector4(
                float.Parse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture),
                float.Parse(m.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture),
                float.Parse(m.Groups[3].Value, NumberStyles.Float, CultureInfo.InvariantCulture),
                float.Parse(m.Groups[4].Value, NumberStyles.Float, CultureInfo.InvariantCulture));
        }

        static Quaternion ParseQuaternion(string raw)
        {
            Match m = Regex.Match(raw ?? "",
                @"^\{x: ([^,]+), y: ([^,]+), z: ([^,]+), w: ([^}]+)\}$");
            Assert.IsTrue(m.Success, "m_LocalRotation 解析失败: " + raw);
            return new Quaternion(
                float.Parse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture),
                float.Parse(m.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture),
                float.Parse(m.Groups[3].Value, NumberStyles.Float, CultureInfo.InvariantCulture),
                float.Parse(m.Groups[4].Value, NumberStyles.Float, CultureInfo.InvariantCulture));
        }

        static string ReadScriptGuid(string scriptPath)
        {
            string meta = ReadAssetText(scriptPath + ".meta");
            Match m = Regex.Match(meta, @"(?m)^guid: ([0-9a-f]{32})$");
            Assert.IsTrue(m.Success, scriptPath + ".meta 里找不到 guid。");
            return m.Groups[1].Value;
        }

        static string ReadAssetText(string relativePath, [CallerFilePath] string sourceFile = "")
        {
            string root = FindProjectRoot(sourceFile);
            string path = Path.Combine(root, relativePath.Replace('/', Path.DirectorySeparatorChar));
            Assert.IsTrue(File.Exists(path), "资产缺失: " + path);
            return File.ReadAllText(path);
        }

        /// <summary>
        /// 工程根（含 checkers-brawl/Assets/Scenes/Game/Battle.unity 的目录）定位：
        /// ① 环境变量 CHECKERSBRAWL_PROJECT_ROOT；
        /// ② 本测试源文件位置（CallerFilePath，worktree / Unity 编辑器编译时都是绝对路径）；
        /// ③ 测试程序集 BaseDirectory 逐级上溯（含仓库根下的 checkers-brawl/）。
        /// </summary>
        static string FindProjectRoot([CallerFilePath] string sourceFile = "")
        {
            string env = Environment.GetEnvironmentVariable("CHECKERSBRAWL_PROJECT_ROOT");
            if (IsProjectRoot(env))
                return env;

            if (!string.IsNullOrEmpty(sourceFile))
            {
                string rooted = TryFromSourcePath(sourceFile);
                if (rooted != null)
                    return rooted;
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

            Assert.Fail("定位不到 Unity 工程根（含 Assets/Scenes/Game/Battle.unity）："
                + "可设 CHECKERSBRAWL_PROJECT_ROOT 指向 worktree 的 checkers-brawl/。");
            return null;
        }

        static string TryFromSourcePath(string sourceFile)
        {
            string full;
            try
            {
                full = Path.IsPathRooted(sourceFile)
                    ? sourceFile
                    : Path.GetFullPath(sourceFile);
            }
            catch (Exception)
            {
                return null;
            }

            var dir = new DirectoryInfo(Path.GetDirectoryName(full));
            while (dir != null)
            {
                if (IsProjectRoot(dir.FullName))
                    return dir.FullName;
                dir = dir.Parent;
            }
            return null;
        }

        static bool IsProjectRoot(string path)
        {
            return !string.IsNullOrEmpty(path)
                   && File.Exists(Path.Combine(path, "Assets", "Scenes", "Game", "Battle.unity"));
        }
    }
}
