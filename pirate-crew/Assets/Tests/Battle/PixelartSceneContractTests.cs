using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using NUnit.Framework;
using PirateCrew.Ambient;
using PirateCrew.Core;
using PirateCrew.Rendering.Pixelart;
using UnityEngine;

namespace PirateCrew.Tests
{
    /// <summary>
    /// 像素化场景**序列化契约**，两条：
    /// <list type="number">
    ///   <item><b>试点场景（PixelartPilot）的默认观感 = 游戏内 Battle 的观感</b>：两边场景里烘焙的
    ///         rig / 相机 / 主光 / 环境光逐值相等（<see cref="PixelartPilot_MatchesBattleLook"/>）。
    ///         观感一直是在 Battle 里调的；试点各写一份时，同一个船员在两边是两种像素密度、
    ///         两种暗部色，在试点里看着对的结论搬不进游戏。</item>
    ///   <item>仍按试点契约的像素场景（样板关）里烘焙的 <c>rig.pixelScale</c> 与环境光，必须等于
    ///         <see cref="PixelartSceneContract"/> 的常量（<see cref="PixelartScenes_MatchAssemblingContract"/>）。</item>
    /// </list>
    ///
    /// 【为什么要有它】常量改档后场景里的序列化副本没人重跑装配器就静默漂移——出图判据（读常量算期望）
    /// 与实机画面（读序列化值渲染）劈叉，而且不报错。这两条测试把漂移变成当场红；
    /// 修法一律是**重跑该场景的装配器**（或按常量手改场景后由装配器幂等确认），不是改测试。
    ///
    /// 【海图试点场景：当前 0 张】八张海图（101–108）已删除待重做，其场景名从下表移除；
    /// （旧海图试点已随 WorldMap 双轨退役删除，重做口径见 docs/项目/待办/地图重做.md。）
    ///
    /// 【实现口径】只读场景/预制体/渲染器资产的 YAML 文本、正则提取（场景全用 EditorSceneManager
    /// 打开太慢）；契约常量住在运行时程序集（<see cref="PixelartSceneContract"/> / 
    /// <see cref="PixelartMaterialFactory"/>），本测试因此不需要引用编辑器程序集类型。
    /// 非 Unity 环境（无头 harness）下场景目录不存在，跳过。
    /// </summary>
    public class PixelartSceneContractTests
    {
        /// <summary>仍按试点契约（<see cref="PixelartSceneContract"/>）的像素场景；试点场景本身已改为跟随 Battle。</summary>
        static readonly string[] PixelartSceneNames =
        {
            "PixelartCloud",
            "PixelartSkyIsland",
            // 海图试点场景（PixelartMap101…108）随海图删除，重做后补回。
        };

        [Test]
        public void PixelartScenes_MatchAssemblingContract()
        {
            try
            {
                RunContractCheck();
            }
            catch (System.Security.SecurityException)
            {
                // 无头 harness 环境走不到 Unity 原生 API（Application.dataPath 等原生 ECall
                // 必抛 SecurityException，AGENTS 调试规范的已知边界）——本测试只在 Unity
                // EditMode 下有意义。守卫必须包住**整个**检查体：除 dataPath 外，Unity 类型
                // （Color/Mathf 等）在脱离 Unity 运行时的程序集里同样可能触发原生绑定。
                Assert.Ignore("无头 harness 环境调不到 Unity 原生 API——跳过（Unity EditMode 下照常执行）。");
            }
        }

        static void RunContractCheck()
        {
            string scenesDir = Path.Combine(Application.dataPath, "Scenes");
            if (!Directory.Exists(scenesDir))
            {
                Assert.Ignore("场景目录不存在——跳过场景契约检查。");
                return;
            }

            var problems = new List<string>();
            Color ambient = PixelartSceneContract.AmbientColor;

            foreach (string name in PixelartSceneNames)
            {
                // 场景已分两级目录（Game/ / Pixelart/）——路径一律经 SceneNames.PathOf 推导。
                string path = Path.GetFullPath(Path.Combine(
                    Application.dataPath, "..", SceneNames.PathOf(name)));
                if (!File.Exists(path))
                {
                    problems.Add(name + ": 场景资产缺失 " + path);
                    continue;
                }

                string text = File.ReadAllText(path);

                // ---- 像素档位：场景里每一个 pixelScale: N 都必须是契约值（rig 恰好一台）----
                foreach (Match m in Regex.Matches(text, @"pixelScale:\s*(\d+)"))
                {
                    int serialized = int.Parse(m.Groups[1].Value,
                        System.Globalization.CultureInfo.InvariantCulture);
                    if (serialized != PixelartSceneContract.PixelScale)
                        problems.Add(name + ": 序列化 pixelScale " + serialized + " ≠ 契约 "
                            + PixelartSceneContract.PixelScale + "（重跑像素场景装配器）");
                }

                // ---- 环境光（Flat 模式存进 m_AmbientSkyColor）：逐通道比对契约色 ----
                Match amb = Regex.Match(text,
                    @"m_AmbientSkyColor: \{r: ([-\d.eE]+), g: ([-\d.eE]+), b: ([-\d.eE]+)");
                if (!amb.Success)
                {
                    problems.Add(name + ": 找不到 m_AmbientSkyColor");
                }
                else
                {
                    float r = ParseInvariant(amb.Groups[1].Value);
                    float g = ParseInvariant(amb.Groups[2].Value);
                    float b = ParseInvariant(amb.Groups[3].Value);
                    if (Mathf.Abs(r - ambient.r) > 1e-5f || Mathf.Abs(g - ambient.g) > 1e-5f
                        || Mathf.Abs(b - ambient.b) > 1e-5f)
                        problems.Add(name + ": 环境光 (" + r + "," + g + "," + b + ") ≠ 契约 "
                            + PixelartSceneContract.AmbientHex + " (" + ambient.r + "," + ambient.g
                            + "," + ambient.b + ")（重跑像素场景装配器）");
                }
            }

            Assert.IsEmpty(problems, "像素场景序列化与契约漂移：\n" + string.Join("\n", problems));
        }

        static float ParseInvariant(string value)
        {
            return float.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
        }

        // ------------------------------------------------------------------
        // 试点场景 vs Battle 观感契约：PixelartPilot 的默认观感 = 游戏内 Battle 的观感
        //（同一套读法：只读 YAML 文本，不开 Unity 原生 API）
        // ------------------------------------------------------------------

        const string BattleRigPrefabPath = "Assets/Prefabs/PirateCrew/Battle/BattleRig.prefab";
        const string CrewPrefabPath = "Assets/Prefabs/PirateCrew/Crew/Crew.prefab";
        const string PilotMaterialFolder = "Assets/Pixelart/Materials";

        [Test]
        public void PixelartPilot_MatchesBattleLook()
        {
            try
            {
                RunBattleParityCheck();
            }
            catch (System.Security.SecurityException)
            {
                Assert.Ignore("无头 harness 环境调不到 Unity 原生 API——跳过（Unity EditMode 下照常执行）。");
            }
        }

        /// <summary>
        /// 逐值比对：rig（像素档 / 米每像素 / 墨线 / 三个渲染器索引 / 光强乘数）、主相机（底色 / 近裁剪）、
        /// 主光（色 / 强度 / 投影 / 姿态）、场景环境光（实际下发的环境色与强度 / 模式 / 雾）；
        /// 另外钉住三件"跟游戏走"的装配事实：内容转换器在、船员穿的是游戏里那两件材质、
        /// 场地件色带档数 = 工厂默认。
        /// </summary>
        static void RunBattleParityCheck()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string Read(string assetPath)
            {
                string full = Path.Combine(projectRoot, assetPath);
                Assert.IsTrue(File.Exists(full), "资产缺失：" + assetPath);
                return File.ReadAllText(full);
            }

            UnityYaml pilot = UnityYaml.Parse(Read(SceneNames.PathOf("PixelartPilot")));
            UnityYaml battleScene = UnityYaml.Parse(Read(SceneNames.PathOf("Battle")));
            UnityYaml battleRig = UnityYaml.Parse(Read(BattleRigPrefabPath));

            var problems = new List<string>();

            void SameText(string what, string pilotValue, string battleValue)
            {
                if (!string.Equals(pilotValue, battleValue, System.StringComparison.Ordinal))
                    problems.Add(what + "：试点 \"" + pilotValue + "\" ≠ Battle \"" + battleValue + "\"");
            }

            // 数值串逐个数比对（"{r: .., g: .., b: .., a: ..}" 与标量共用；个数不等直接判不等）。
            void SameNumbers(string what, string pilotValue, string battleValue)
            {
                MatchCollection a = Regex.Matches(pilotValue ?? string.Empty, NumberPattern);
                MatchCollection b = Regex.Matches(battleValue ?? string.Empty, NumberPattern);
                if (a.Count == 0 || a.Count != b.Count)
                {
                    problems.Add(what + "：试点 \"" + pilotValue + "\" ≠ Battle \"" + battleValue + "\"");
                    return;
                }

                for (int i = 0; i < a.Count; i++)
                {
                    if (Mathf.Abs(ParseInvariant(a[i].Value) - ParseInvariant(b[i].Value)) > 1e-5f)
                    {
                        problems.Add(what + "：试点 \"" + pilotValue + "\" ≠ Battle \"" + battleValue + "\"");
                        return;
                    }
                }
            }

            // ---- rig：两边各恰好一台 ----
            UnityYaml.Doc pilotRig = SingleRig(pilot, "试点场景", problems);
            UnityYaml.Doc battleRigDoc = SingleRig(battleRig, "BattleRig", problems);
            if (pilotRig != null && battleRigDoc != null)
            {
                // 脚本里后加的字段在旧序列化里可能缺席：缺席按脚本默认值读（与加载时的行为一致）。
                SameText("rig.pixelScale", pilotRig.Field("pixelScale"), battleRigDoc.Field("pixelScale"));
                SameNumbers("rig.worldPerPixel", pilotRig.Field("worldPerPixel"), battleRigDoc.Field("worldPerPixel"));
                SameText("rig.deriveOrthographicSize", pilotRig.Field("deriveOrthographicSize", "1"), battleRigDoc.Field("deriveOrthographicSize", "1"));
                SameNumbers("rig.aaScaler", pilotRig.Field("aaScaler", "1.5"), battleRigDoc.Field("aaScaler", "1.5"));
                SameNumbers("rig.inkColor", pilotRig.Field("inkColor"), battleRigDoc.Field("inkColor"));
                SameText("rig.castRendererIndex", pilotRig.Field("castRendererIndex", "-1"), battleRigDoc.Field("castRendererIndex", "-1"));
                SameText("rig.screenRendererIndex", pilotRig.Field("screenRendererIndex", "-1"), battleRigDoc.Field("screenRendererIndex", "-1"));
                SameText("rig.overlayRendererIndex", pilotRig.Field("overlayRendererIndex", "-1"), battleRigDoc.Field("overlayRendererIndex", "-1"));
                SameText("rig.postLineRendererIndex", pilotRig.Field("postLineRendererIndex", "-1"), battleRigDoc.Field("postLineRendererIndex", "-1"));
                SameNumbers("rig.lightIntensity", pilotRig.Field("lightIntensity", "1"), battleRigDoc.Field("lightIntensity", "1"));

                // 叠加渲染器必须装上（-1 = 半透明件整类不画）。
                if (ParseInvariant(pilotRig.Field("overlayRendererIndex", "-1")) < 0f)
                    problems.Add("rig.overlayRendererIndex：试点是 -1（半透明内容会整类不画），应与 Battle 一样装上叠加渲染器。");

                // ---- 主相机（rig 所在的那台）----
                UnityYaml.Doc pilotCamera = SingleOn(pilot, "Camera", pilotRig.GameObjectId, "试点场景的主相机", problems);
                UnityYaml.Doc battleCamera = SingleOn(battleRig, "Camera", battleRigDoc.GameObjectId, "BattleRig 的主相机", problems);
                if (pilotCamera != null && battleCamera != null)
                {
                    SameNumbers("相机底色 m_BackGroundColor", pilotCamera.Field("m_BackGroundColor"), battleCamera.Field("m_BackGroundColor"));
                    SameNumbers("相机近裁剪 near clip plane", pilotCamera.Field("near clip plane"), battleCamera.Field("near clip plane"));
                    SameText("相机正交 orthographic", pilotCamera.Field("orthographic", "0"), battleCamera.Field("orthographic", "0"));
                }

                // ---- 内容转换器（与 rig 同物体）----
                if (SingleOn(pilot, "MonoBehaviour", pilotRig.GameObjectId, "试点场景", problems, IsConverter) == null)
                    problems.Add("试点场景的主相机上没有 PixelartContentConverter（Battle 有：内容成型后就地换成本路径材质）。");
                if (SingleOn(battleRig, "MonoBehaviour", battleRigDoc.GameObjectId, "BattleRig", problems, IsConverter) == null)
                    problems.Add("BattleRig 的主相机上没有 PixelartContentConverter——Battle 装配链变了？请同步本契约。");
            }

            // ---- 主光（方向光）：色 / 强度 / 投影 / 姿态 ----
            UnityYaml.Doc pilotSun = Single(pilot, "试点场景的方向光", problems, IsDirectionalLight);
            UnityYaml.Doc battleSun = Single(battleRig, "BattleRig 的方向光", problems, IsDirectionalLight);
            if (pilotSun != null && battleSun != null)
            {
                SameNumbers("主光颜色 m_Color", pilotSun.Field("m_Color"), battleSun.Field("m_Color"));
                SameNumbers("主光强度 m_Intensity", pilotSun.Field("m_Intensity"), battleSun.Field("m_Intensity"));
                SameText("主光投影 m_Shadows.m_Type", ShadowType(pilotSun.Body), ShadowType(battleSun.Body));
                UnityYaml.Doc pilotSunTransform = SingleOn(pilot, "Transform", pilotSun.GameObjectId, "试点场景的方向光", problems);
                UnityYaml.Doc battleSunTransform = SingleOn(battleRig, "Transform", battleSun.GameObjectId, "BattleRig 的方向光", problems);
                if (pilotSunTransform != null && battleSunTransform != null)
                    SameNumbers("主光姿态 m_LocalRotation", pilotSunTransform.Field("m_LocalRotation"), battleSunTransform.Field("m_LocalRotation"));
            }

            // 试点默认观感里不许有附加光（游戏内默认没有）：所有点光/聚光必须关着。
            foreach (UnityYaml.Doc light in pilot.Docs)
            {
                if (light.Type != "Light" || light.Field("m_Type") == "0" || light.Field("m_Type") == "1")
                    continue;
                if (light.Field("m_Enabled", "1") != "0")
                    problems.Add("试点场景里有一盏开着的附加光（type " + light.Field("m_Type") + "）——游戏内默认没有，默认观感不一致。");
            }

            // ---- 环境光 / 雾（场景级 RenderSettings）----
            UnityYaml.Doc pilotRender = Single(pilot, "试点场景的 RenderSettings", problems, d => d.Type == "RenderSettings");
            UnityYaml.Doc battleRender = Single(battleScene, "Battle 场景的 RenderSettings", problems, d => d.Type == "RenderSettings");
            if (pilotRender != null && battleRender != null)
            {
                SameText("雾 m_Fog", pilotRender.Field("m_Fog", "0"), battleRender.Field("m_Fog", "0"));
                SameText("环境光模式 m_AmbientMode", pilotRender.Field("m_AmbientMode", "3"), battleRender.Field("m_AmbientMode", "3"));
                // 实际下发给着色的环境色 = ambientLight（序列化在 m_AmbientSkyColor）× 强度，不是烘焙三色。
                // Battle 进 Play 默认跑第 1 关，AmbientDirector 在运行期把它换成空中关那一档——场景 YAML 里
                // 看不到，所以这一项不比 Battle 场景文件，直接比那一档的单一来源。
                SameNumbers("环境色 ambientLight（m_AmbientSkyColor）", pilotRender.Field("m_AmbientSkyColor"),
                    ColorText(AmbientDirector.SkyLevelAmbientColor));
                SameNumbers("环境光强度 m_AmbientIntensity", pilotRender.Field("m_AmbientIntensity", "1"),
                    AmbientDirector.SkyLevelAmbientIntensity.ToString(System.Globalization.CultureInfo.InvariantCulture));
                // 赤道 / 地面两色是场景基线占位（像素化 rig 不读），与 Battle 场景保持同一份。
                SameNumbers("环境光·赤道 m_AmbientEquatorColor", pilotRender.Field("m_AmbientEquatorColor"), battleRender.Field("m_AmbientEquatorColor"));
                SameNumbers("环境光·地面 m_AmbientGroundColor", pilotRender.Field("m_AmbientGroundColor"), battleRender.Field("m_AmbientGroundColor"));
            }

            // ---- 船员穿的就是游戏里那两件材质（Crew 预制体的 Body / Head）----
            UnityYaml crewPrefab = UnityYaml.Parse(Read(CrewPrefabPath));
            string bodyGuid = FirstMaterialGuid(crewPrefab, "Body");
            string headGuid = FirstMaterialGuid(crewPrefab, "Head");
            if (bodyGuid == null || headGuid == null)
            {
                problems.Add("Crew 预制体里认不出 Body / Head 的材质——请核对预制体层级，并同步本契约。");
            }
            else
            {
                if (CountMaterialReferences(pilot, bodyGuid) < 1)
                    problems.Add("试点场景里没有船员引用游戏里的 Body 材质（guid " + bodyGuid + "）——试点船员应直接穿预制体自带材质。");
                if (CountMaterialReferences(pilot, headGuid) < 1)
                    problems.Add("试点场景里没有船员引用游戏里的 Head 材质（guid " + headGuid + "）。");

                // 蓝队变体：整体随源材质，只换阵营色。
                string clothPath = FindAssetByGuid(projectRoot, "Assets/Art/Materials/Crew", bodyGuid);
                if (clothPath == null)
                {
                    problems.Add("按 guid " + bodyGuid + " 找不到游戏里的船员衣料材质资产。");
                }
                else
                {
                    UnityYaml.Doc sourceMaterial = Single(UnityYaml.Parse(Read(clothPath)),
                        "游戏船员衣料材质 " + clothPath, problems, d => d.Type == "Material");
                    UnityYaml.Doc variantMaterial = Single(UnityYaml.Parse(Read(PilotMaterialFolder + "/PixelartPilot_CrewBlue.mat")),
                        "试点蓝队衣料材质", problems, d => d.Type == "Material");
                    if (sourceMaterial != null && variantMaterial != null)
                    {
                        foreach (string property in new[] { "_MainLightLevel", "_DitherMode", "_DitherStrength", "_OutlinePixels", "_AAScale", "_Priority", "_NormalEdgeLevel" })
                            SameNumbers("蓝队衣料变体 " + property, variantMaterial.Field(property), sourceMaterial.Field(property));
                    }
                }
            }

            // ---- 场地件色带档数 = 游戏内默认（工厂配方）----
            foreach (string name in new[] { "PixelartPilot_Rock", "PixelartPilot_Pillar", "PixelartPilot_Crate" })
            {
                UnityYaml material = UnityYaml.Parse(Read(PilotMaterialFolder + "/" + name + ".mat"));
                UnityYaml.Doc doc = Single(material, "试点材质 " + name, problems, d => d.Type == "Material");
                if (doc != null)
                    SameNumbers("试点材质 " + name + " 的色带档数 _MainLightLevel",
                        doc.Field("_MainLightLevel"), PixelartMaterialFactory.DefaultBandCount.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }

            Assert.IsEmpty(problems, "试点场景的默认观感与 Battle 漂移：\n" + string.Join("\n", problems));
        }

        const string NumberPattern = @"[-+]?(?:\d+\.?\d*|\.\d+)(?:[eE][-+]?\d+)?";

        /// <summary>颜色 → Unity YAML 的向量写法（`{r: 1, g: 0.5, b: 0.25, a: 1}`），给 <c>SameNumbers</c> 逐数比对用。</summary>
        static string ColorText(Color color)
        {
            return "{r: " + color.r.ToString("R", System.Globalization.CultureInfo.InvariantCulture)
                + ", g: " + color.g.ToString("R", System.Globalization.CultureInfo.InvariantCulture)
                + ", b: " + color.b.ToString("R", System.Globalization.CultureInfo.InvariantCulture)
                + ", a: " + color.a.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + "}";
        }

        static bool IsRig(UnityYaml.Doc doc)
        {
            return doc.Type == "MonoBehaviour" && doc.Field("pixelScale") != null && doc.Field("worldPerPixel") != null;
        }

        static bool IsConverter(UnityYaml.Doc doc)
        {
            return doc.Type == "MonoBehaviour" && doc.Field("rescanIntervalSeconds") != null;
        }

        static bool IsDirectionalLight(UnityYaml.Doc doc)
        {
            return doc.Type == "Light" && doc.Field("m_Type") == "1";
        }

        static UnityYaml.Doc SingleRig(UnityYaml yaml, string where, List<string> problems)
        {
            return Single(yaml, where + "的 PixelartCameraRig", problems, IsRig);
        }

        static string ShadowType(string lightBody)
        {
            Match block = Regex.Match(lightBody, @"m_Shadows:\s*\r?\n\s*m_Type:\s*(\d+)");
            return block.Success ? block.Groups[1].Value : null;
        }

        /// <summary>某物体的第一个材质 guid（按物体名找 GameObject → 它的 MeshRenderer）。</summary>
        static string FirstMaterialGuid(UnityYaml yaml, string gameObjectName)
        {
            foreach (UnityYaml.Doc gameObject in yaml.Docs)
            {
                if (gameObject.Type != "GameObject" || gameObject.Field("m_Name") != gameObjectName)
                    continue;

                foreach (UnityYaml.Doc renderer in yaml.Docs)
                {
                    if (renderer.Type != "MeshRenderer" || renderer.GameObjectId != gameObject.Id)
                        continue;

                    Match materials = Regex.Match(renderer.Body, @"m_Materials:\s*\r?\n\s*-\s*\{fileID:\s*\d+,\s*guid:\s*(\w+)");
                    return materials.Success ? materials.Groups[1].Value : null;
                }
            }

            return null;
        }

        static int CountMaterialReferences(UnityYaml yaml, string guid)
        {
            return Regex.Matches(yaml.Text, "guid: " + guid).Count;
        }

        /// <summary>按 guid 在目录里找资产（读各 .meta 的首行 guid；不依赖编辑器 API）。</summary>
        static string FindAssetByGuid(string projectRoot, string folder, string guid)
        {
            string fullFolder = Path.Combine(projectRoot, folder);
            if (!Directory.Exists(fullFolder))
                return null;

            foreach (string meta in Directory.GetFiles(fullFolder, "*.mat.meta"))
            {
                if (Regex.IsMatch(File.ReadAllText(meta), @"^guid: " + guid + @"\s*$", RegexOptions.Multiline))
                    return folder + "/" + Path.GetFileNameWithoutExtension(meta);
            }

            return null;
        }

        /// <summary>取满足条件的唯一文档；零个或多个都记进问题表并返回 null。</summary>
        static UnityYaml.Doc Single(UnityYaml yaml, string what, List<string> problems,
            System.Predicate<UnityYaml.Doc> predicate)
        {
            UnityYaml.Doc found = null;
            int count = 0;
            foreach (UnityYaml.Doc doc in yaml.Docs)
            {
                if (!predicate(doc))
                    continue;
                found = doc;
                count++;
            }

            if (count != 1)
            {
                problems.Add(what + "：应恰好 1 个，实到 " + count + " 个。");
                return null;
            }

            return found;
        }

        /// <summary>取挂在某 GameObject 上、满足条件的唯一组件文档。</summary>
        static UnityYaml.Doc SingleOn(UnityYaml yaml, string type, string gameObjectId, string what,
            List<string> problems, System.Predicate<UnityYaml.Doc> predicate = null)
        {
            return Single(yaml, what + "上的 " + type, problems,
                d => d.Type == type && d.GameObjectId == gameObjectId && (predicate == null || predicate(d)));
        }

        /// <summary>Unity YAML 资产的轻量文本视图：按 `--- !u!类号 &amp;文件号` 拆文档，字段一律正则取。</summary>
        sealed class UnityYaml
        {
            public readonly string Text;
            public readonly List<Doc> Docs = new List<Doc>();

            public sealed class Doc
            {
                /// <summary>本文档在资产里的文件号（`&amp;文件号`；被别的文档按 fileID 引用）。</summary>
                public string Id;
                public string Type;
                public string Body;
                public string GameObjectId;

                /// <summary>取标量字段的原文（如 `0.0416667` / `{r: 1, g: 1, b: 1, a: 1}`）；缺席返回 <paramref name="fallback"/>。</summary>
                public string Field(string name, string fallback = null)
                {
                    Match match = Regex.Match(Body, @"(?m)^[ \t]*(?:- )?" + Regex.Escape(name) + @":[ \t]*(.*?)[ \t]*\r?$");
                    return match.Success ? match.Groups[1].Value : fallback;
                }
            }

            UnityYaml(string text)
            {
                Text = text;
            }

            public static UnityYaml Parse(string text)
            {
                var yaml = new UnityYaml(text);
                // 按文档头切分；捕获组取文件号 ⇒ 切出来是「头、文件号、文档体、文件号、文档体…」交替。
                string[] parts = Regex.Split(text, @"(?m)^--- !u!\d+ &(-?\d+)(?: stripped)?\r?\n");
                for (int i = 1; i + 1 < parts.Length; i += 2)
                {
                    string body = parts[i + 1];
                    Match type = Regex.Match(body, @"\A\s*(\w+):");
                    if (!type.Success)
                        continue;

                    Match gameObject = Regex.Match(body, @"m_GameObject: \{fileID: (-?\d+)\}");
                    yaml.Docs.Add(new Doc
                    {
                        Id = parts[i],
                        Type = type.Groups[1].Value,
                        Body = body,
                        GameObjectId = gameObject.Success ? gameObject.Groups[1].Value : "0",
                    });
                }

                return yaml;
            }
        }

        // ------------------------------------------------------------------
        // Cast 渲染器资产契约：特征顺序是冻结契约 + 不许有孤儿子资产块
        //（同场景契约一个读法：只读资产 YAML 文本、正则提取，不开 Unity 原生 API）
        // ------------------------------------------------------------------

        /// <summary>
        /// Cast 渲染器的**冻结特征顺序**（PixelartTransparentFeature 类头：前七位顺序是冻结契约，
        /// 透明趟必须第 8 位——它要画在着色合成与水景画布写完的成图之上；
        /// PixelartWaterLabSceneFeature 在透明趟前一帧输出水体实验的场景画布）。
        /// </summary>
        static readonly string[] ExpectedCastFeatureOrder =
        {
            "PixelartBeforeRenderFeature",
            "PixelartObjectFeature",
            "PixelartConnectivityFeature",
            "PixelartOutlineFeature",
            "PixelartRimLightFeature",
            "PixelartShadingFeature",
            "PixelartWaterLabSceneFeature",
            "PixelartTransparentFeature",
        };

        [Test]
        public void CastRenderer_FeatureOrderAndBlocks_MatchFrozenContract()
        {
            try
            {
                RunCastRendererOrderCheck();
            }
            catch (System.Security.SecurityException)
            {
                Assert.Ignore("无头 harness 环境调不到 Unity 原生 API——跳过（Unity EditMode 下照常执行）。");
            }
        }

        static void RunCastRendererOrderCheck()
        {
            string path = Path.GetFullPath(Path.Combine(
                Application.dataPath, "..", PixelartPath.RendererFolder,
                PixelartPath.CastRendererName + ".asset"));
            if (!File.Exists(path))
            {
                Assert.Ignore("Cast 渲染器资产不存在——跳过（重跑装配器后才有）。");
                return;
            }

            string text = File.ReadAllText(path);

            // 块表：fileID → (m_Name, 块体)。块在文件里的排布顺序与特征列表无关，只能反查。
            var nameByFileId = new Dictionary<string, string>();
            var activeByName = new Dictionary<string, bool>();
            foreach (Match block in Regex.Matches(text,
                @"--- !u!114 &(-?\d+)(.*?)(?=--- !u!114 &|\z)", RegexOptions.Singleline))
            {
                string body = block.Groups[2].Value;
                Match name = Regex.Match(body, @"m_Name: (\S+)");
                if (!name.Success)
                    continue;
                nameByFileId[block.Groups[1].Value] = name.Groups[1].Value;
                activeByName[name.Groups[1].Value] = Regex.IsMatch(body, @"m_Active: 1");
            }

            // 特征列表：m_RendererFeatures: 行之后连续的 `- {fileID: N}` 项。
            Match list = Regex.Match(text, @"m_RendererFeatures:\r?\n((?:\s*- \{fileID: -?\d+\}\r?\n)+)");
            Assert.True(list.Success, "渲染器资产里找不到 m_RendererFeatures 列表");
            var listedNames = new List<string>();
            foreach (Match id in Regex.Matches(list.Groups[1].Value, @"fileID: (-?\d+)"))
            {
                string fileId = id.Groups[1].Value;
                Assert.True(nameByFileId.TryGetValue(fileId, out string featureName),
                    "m_RendererFeatures 引用了没有对应块的 fileID " + fileId);
                listedNames.Add(featureName);
            }

            Assert.That(listedNames, Is.EqualTo(ExpectedCastFeatureOrder),
                "Cast 渲染器特征顺序漂了（透明趟类头：前七位顺序是冻结契约，透明趟必须第 8 位）");

            var problems = new List<string>();

            // 在册特征必须 m_Active: 1——序列化时被关掉的 feature 是"整趟静默不生效"的点。
            foreach (string name in listedNames)
                if (!activeByName.TryGetValue(name, out bool active) || !active)
                    problems.Add(name + ": m_Active ≠ 1（特征被序列化关闭）");

            // 死子资产看守（审计 R8）：除主资产与八个在册特征外，不许再出现任何 Pixelart*
            // 块。曾留有 PixelartColorCorrectionFeature 死块（m_Script/shader 的 guid 全仓无
            // 对应资产、不在特征列表里），手工 YAML 删除才清掉——再混进来说明装配器/人手
            // 又写了孤儿块，当场红。
            var expected = new HashSet<string>(ExpectedCastFeatureOrder) { PixelartPath.CastRendererName };
            foreach (KeyValuePair<string, string> entry in nameByFileId)
                if (entry.Value.StartsWith("Pixelart", System.StringComparison.Ordinal)
                    && !expected.Contains(entry.Value))
                    problems.Add(entry.Value + ": 孤儿子资产块（有 m_Name 块但不在 m_RendererFeatures 列表）");

            Assert.IsEmpty(problems, "Cast 渲染器特征契约漂移：\n" + string.Join("\n", problems));
        }
    }
}
