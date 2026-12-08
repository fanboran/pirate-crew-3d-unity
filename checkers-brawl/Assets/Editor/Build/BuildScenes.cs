using System.Collections.Generic;
using System.Reflection;
using CheckersBrawl.Core;
using CheckersBrawl.Rendering.Pixelart;
using UnityEditor;

namespace CheckersBrawl.EditorTools.BuildSystem
{
    /// <summary>
    /// 场景清单的**单一真源**：哪些场景进发行包、哪些只属于开发/测试。
    ///
    /// 【为什么是静态表而不是 <c>Assets/Scenes/ScenesManifest.asset</c>】
    /// 选静态表是因为这三条要求它必须满足：
    /// <list type="number">
    ///   <item><b>能被编译期校验</b>：<see cref="Validate"/> 要拿 <see cref="SceneNames"/> 的常量做交叉比对，
    ///         而 <see cref="SceneNames"/> 是 C# 常量——静态表是唯一能直接引用它的形式。</item>
    ///   <item><b>不含 GUID</b>：SO 资产要引用 <c>SceneAsset</c>，场景改名/移动就断引用且断链是静默的；
    ///         静态表用字符串路径，改名会在 <see cref="Validate"/> 里变成一条明确的报错。</item>
    ///   <item><b>可 diff、可 review</b>：清单是发行范围的一部分，应该出现在代码评审的 diff 里，
    ///         而不是藏在一个二进制式 YAML 资产里。</item>
    /// </list>
    /// 代价是清单改动要重编译——对「一版加几个场景」的频率来说可以忽略。
    ///
    /// 【与 Build Settings 的关系】<b>构建时不读写 <c>EditorBuildSettings</c></b>：场景列表经
    /// <c>BuildPlayerOptions.scenes</c> 显式传给 <c>BuildPipeline.BuildPlayer</c>。这样做的两个理由：
    /// ① 本机 batchmode 下 <c>EditorBuildSettings.scenes</c> 的 API 写入不落盘（已有事故记录，
    /// 显式传参天然绕开这个坑）；
    /// ② Build Settings 是「编辑器里按 Play 想看什么」的列表，而发行包范围由这里单独裁决——
    /// 两者诉求可以不同，所以不该共用一个列表。
    /// 想让 Build Settings 与这里一致时用菜单 <c>CheckersBrawl/Build/同步 Build Settings…</c>（显式动作，不是副作用）。
    ///
    /// 【编辑器登记集单一真源】三个场景装配器
    /// （SceneSetup / ManagementSceneSetup / BattleSceneSetup）一律经
    /// <see cref="EditorRegistrationScenes"/> 写 Build Settings，不许自带清单——
    /// 三处硬编码互写会互相覆盖，把 UIShowcase 剔出。由
    /// <c>Assets/Tests/Battle/BuildScenesContractTests</c> 钉住。
    /// </summary>
    public static class BuildScenes
    {
        /// <summary>游戏场景目录（Bootstrapper/MainMenu/LevelSelect/CrewManagement/Battle/UIShowcase）。</summary>
        public const string GameFolder = CheckersBrawl.Core.SceneNames.GameFolder;

        /// <summary>
        /// 像素化试点/验收/探针场景目录（Pixelart 前缀 + GeometryProbe / GemAtelierShowcase
        /// 两个历史遗留名；开发/测试专用，不进发行包）。
        /// </summary>
        public const string PixelartFolder = CheckersBrawl.Core.SceneNames.PixelartFolder;

        /// <summary>【兼容旧名】游戏场景目录——存量代码引用它；新代码请用 <see cref="PathOf"/>。</summary>
        public const string Folder = GameFolder;

        /// <summary>场景资产扩展名。</summary>
        public const string Extension = ".unity";

        /// <summary>
        /// 像素化渲染的试点场景：开发/测试专用，**不进发行包**。
        /// 它是 <c>-pixelartOut</c> 出图入口的载体（PostLine：物体全分辨率前向着色 →
        /// 后处理降采/描边/合成/锐利上采样 → 上屏）。
        /// </summary>
        public const string PixelartPilot = "PixelartPilot";

        /// <summary>
        /// 角色/镜头参数调试场（创始人量取景/体格参数的台子）：开发专用，**不进发行包**。
        /// 场景资产由 <c>PixelartCharCamDebugSetup</c> 烘焙（菜单/无头），运行时控制器在
        /// <c>CharCamDebug</c> 域；调试菜单「角色镜头调试场」按名载入 ⇒ Build Settings 须含它。
        /// </summary>
        public const string PixelartCharCamDebug = "PixelartCharCamDebug";

        /// <summary>
        /// 资产特写观察调试场（单件资产上台环绕/缩放/灯光档观察 + 截图）：开发专用，**不进发行包**。
        /// 场景资产由 <c>AssetInspectSceneSetup</c> 烘焙（菜单/无头），运行时控制器在
        /// <c>AssetInspect</c> 域；调试菜单「资产特写观察」按名载入 ⇒ Build Settings 须含它。
        /// </summary>
        public const string PixelartAssetInspect = "PixelartAssetInspect";

        /// <summary>
        /// 关卡像素化试点场景（取景表的全部行：可玩关卡试点 + 美术试点）：开发/测试专用，**不进发行包**。
        /// 名字与顺序取自 <see cref="PixelartLevelScene.All"/>（唯一真源，本文件不手抄）——
        /// 取景表加一行就自动进本表。它们是 <c>-pixelartOut -pixelartLevel &lt;N&gt;</c> 出图入口的载体，
        /// 装配器按用途分：可玩段走 <c>PixelartLevelPilotSetup</c>，美术试点段按各行的装配器登记；
        /// 只影响观感裁决与宣传图，不影响主战斗场景。
        /// 【世界图试点场景】关卡 101–108 的世界图已删除待重做；重做时在取景表补行即可自动进入本表
        /// （出图链按场景名 LoadScene，必须进**播放器**场景集）。
        /// </summary>
        public static readonly string[] PixelartLevelScenes = PixelartLevelSceneNames();

        static string[] PixelartLevelSceneNames()
        {
            PixelartLevelScene.View[] views = PixelartLevelScene.All;
            var names = new string[views.Length];
            for (int i = 0; i < views.Length; i++)
                names[i] = views[i].SceneName;
            return names;
        }

        /// <summary>
        /// 发行场景集（顺序即包内 index，必须 <c>[0] = Bootstrapper</c>）。
        /// 名字一律取自 <see cref="SceneNames"/>——那些常量是运行时 <c>SceneLoader.ChangeScene</c> 的入参，
        /// 只有共用同一批常量，<see cref="Validate"/> 才能证明「运行时会切到的场景都在包里」。
        /// </summary>
        static readonly string[] _releaseSceneNames =
        {
            SceneNames.Bootstrapper,   // index 0：播放器第一个场景，必须存在
            SceneNames.MainMenu,
            SceneNames.Battle,
            SceneNames.CrewManagement,
            SceneNames.LevelSelect,
        };

        /// <summary>
        /// <see cref="SceneNames"/> 里登记、但只在编辑器里打开的场景（组件展示、水体实验、海报摄影、几何/角色探针、
        /// 宝石出图与宝石板/金币岛展示场）。运行时没有任何入口会切过去，所以它们进开发集、
        /// 不进发行包，<see cref="Validate"/> 也不要求它们出现在发行集里。
        /// </summary>
        static readonly string[] _editorOnlyDeclaredSceneNames =
        {
            SceneNames.UIShowcase,
            SceneNames.WaterLab,
            SceneNames.PosterStudio,
            SceneNames.MotifLab,
            SceneNames.GeometryProbe,
            SceneNames.PixelartCrewProbe,
            SceneNames.GemAtelierShowcase,
            SceneNames.PixelartGemSlab,
            SceneNames.PixelartGemMap,
        };

        /// <summary>仅开发/测试集：发行包不含，Build Settings 需要含（播放器出图入口依赖）。</summary>
        static readonly string[] _developmentOnlySceneNames = BuildDevelopmentOnlySet();

        /// <summary>仅开发场景集 = 像素化试点 + 角色镜头调试场 + 资产特写观察场 + 只在编辑器打开的登记场景 + <see cref="PixelartLevelScenes"/>（表在别处，避免两处维护）。</summary>
        static string[] BuildDevelopmentOnlySet()
        {
            var set = new string[3 + _editorOnlyDeclaredSceneNames.Length + PixelartLevelScenes.Length];
            set[0] = PixelartPilot;
            set[1] = PixelartCharCamDebug;
            set[2] = PixelartAssetInspect;
            _editorOnlyDeclaredSceneNames.CopyTo(set, 3);
            PixelartLevelScenes.CopyTo(set, 3 + _editorOnlyDeclaredSceneNames.Length);
            return set;
        }

        /// <summary>发行场景集的场景名（只读视图，顺序即包内 index）。</summary>
        public static IReadOnlyList<string> ReleaseSceneSet
        {
            get { return _releaseSceneNames; }
        }

        /// <summary>仅开发/测试的场景名。</summary>
        public static IReadOnlyList<string> DevelopmentOnlySceneSet
        {
            get { return _developmentOnlySceneNames; }
        }

        /// <summary>发行场景集的新副本（调用方可安全改动）。</summary>
        public static string[] ReleaseSet()
        {
            return (string[])_releaseSceneNames.Clone();
        }

        /// <summary>开发场景集的新副本 = 发行集 + 仅开发集（Build Settings 的期望内容）。</summary>
        public static string[] DevelopmentSet()
        {
            var all = new string[_releaseSceneNames.Length + _developmentOnlySceneNames.Length];
            _releaseSceneNames.CopyTo(all, 0);
            _developmentOnlySceneNames.CopyTo(all, _releaseSceneNames.Length);
            return all;
        }

        /// <summary>
        /// 编辑器 Build Settings 登记集 = **开发集**（发行集 + 仅开发场景）：编辑器里按 Play
        /// 要能进调试场与出图试点；发行包范围与此无关——构建期经 <c>BuildPlayerOptions.scenes</c>
        /// 显式传 <see cref="ReleaseSet"/>，不读 EditorBuildSettings。
        /// **场景装配器的唯一写表出口**：SceneSetup / ManagementSceneSetup / BattleSceneSetup
        /// 的 RegisterBuildSettings 一律调 <see cref="EditorRegistrationScenes"/>，不许自带清单
        /// （否则三处硬编码互相覆盖会把 UIShowcase 剔出）。
        /// 必须登记开发集而非仅发行集：装配链每次重建都会重写 Build Settings，只登记发行集会把
        /// 调试场/出图试点剔掉，「角色镜头调试场」启动器会报「场景不存在或未加入 Build Settings」。
        /// </summary>
        public static string[] EditorRegistrationSet()
        {
            return DevelopmentSet();
        }

        /// <summary><see cref="EditorRegistrationSet"/> 的 EditorBuildSettingsScene 形态（全部 enabled）。</summary>
        public static UnityEditor.EditorBuildSettingsScene[] EditorRegistrationScenes()
        {
            string[] names = EditorRegistrationSet();
            var scenes = new UnityEditor.EditorBuildSettingsScene[names.Length];
            for (int i = 0; i < names.Length; i++)
                scenes[i] = new UnityEditor.EditorBuildSettingsScene(
                    PathOf(names[i]), true);
            return scenes;
        }

        /// <summary>场景名 → 场景资产路径（推导规则见 <see cref="CheckersBrawl.Core.SceneNames.PathOf"/>）。</summary>
        public static string PathOf(string sceneName) => CheckersBrawl.Core.SceneNames.PathOf(sceneName);

        /// <summary>
        /// 按清单名解析场景集：<c>release</c> / <c>development</c> / <c>a,b,c</c>（逗号分隔的自定义场景名）。
        /// 自定义列表供一次性排查用，仍会走 <see cref="Validate"/>。
        /// </summary>
        public static bool TryResolveSet(string setName, out string[] scenes, out string error)
        {
            error = null;

            if (string.IsNullOrWhiteSpace(setName))
            {
                scenes = ReleaseSet();
                return true;
            }

            if (string.Equals(setName, "release", System.StringComparison.OrdinalIgnoreCase))
            {
                scenes = ReleaseSet();
                return true;
            }

            if (string.Equals(setName, "development", System.StringComparison.OrdinalIgnoreCase)
                || string.Equals(setName, "dev", System.StringComparison.OrdinalIgnoreCase))
            {
                scenes = DevelopmentSet();
                return true;
            }

            string[] custom = setName.Split(',');
            var trimmed = new List<string>(custom.Length);
            for (int i = 0; i < custom.Length; i++)
            {
                string name = custom[i].Trim();
                if (name.Length > 0)
                    trimmed.Add(name);
            }

            if (trimmed.Count == 0)
            {
                scenes = null;
                error = "无法解析场景集 \"" + setName + "\"。可用: release | development | 逗号分隔的场景名";
                return false;
            }

            scenes = trimmed.ToArray();
            return true;
        }

        /// <summary>
        /// 校验一份场景集。返回问题清单（空 = 通过）。检查项：
        /// <list type="number">
        ///   <item>非空，元素非空，且是「场景名」而不是路径（禁止传 <c>Assets/Scenes/Game/Battle.unity</c>）</item>
        ///   <item>无重复项（重复会让包内出现同名场景，加载行为依赖顺序，属静默故障）</item>
        ///   <item>场景资产真实存在（<c>LoadAssetAtPath&lt;SceneAsset&gt;</c> 非空）</item>
        ///   <item><c>[0]</c> 必须是 <see cref="SceneNames.Bootstrapper"/>——播放器启动场景</item>
        ///   <item>覆盖 <see cref="SceneNames"/> 声明的全部场景——仅开发名单里的除外：运行时会 ChangeScene 到的场景
        ///         若不在包里，会在玩家手里 <c>LoadScene</c> 失败；这是本表最有价值的一条断言</item>
        ///   <item><paramref name="requireReleaseSafe"/> 为 true 时，禁止出现仅开发场景（试点/像素化试点场景）</item>
        /// </list>
        /// </summary>
        public static List<string> Validate(string[] scenes, bool requireReleaseSafe)
        {
            var problems = new List<string>();

            if (scenes == null || scenes.Length == 0)
            {
                problems.Add("场景集为空。");
                return problems;
            }

            var seen = new HashSet<string>();
            for (int i = 0; i < scenes.Length; i++)
            {
                string name = scenes[i];

                if (string.IsNullOrWhiteSpace(name))
                {
                    problems.Add("第 " + i + " 项场景名为空。");
                    continue;
                }

                if (name.IndexOf('/') >= 0 || name.EndsWith(Extension))
                {
                    problems.Add("第 " + i + " 项 \"" + name + "\" 是路径或含扩展名；场景集只写场景名（例: Battle）。");
                    continue;
                }

                if (!seen.Add(name))
                {
                    problems.Add("场景重复出现: " + name);
                    continue;
                }

                string path = PathOf(name);
                if (AssetDatabase.LoadAssetAtPath<SceneAsset>(path) == null)
                    problems.Add("场景资产不存在: " + path);
            }

            if (scenes[0] != SceneNames.Bootstrapper)
            {
                problems.Add("第 0 项必须是 " + SceneNames.Bootstrapper
                    + "（播放器启动场景），实际是 \"" + scenes[0] + "\"。");
            }

            foreach (string declared in DeclaredRuntimeSceneNames())
            {
                // 仅开发名单里的场景按定义不进发行包（它们只在编辑器里打开），不在这里查。
                if (System.Array.IndexOf(_developmentOnlySceneNames, declared) >= 0)
                    continue;

                if (!seen.Contains(declared))
                {
                    problems.Add("运行时 SceneNames." + declared + " 已声明，但不在场景集里——"
                        + "打包后 LoadScene 会失败，请把它加进 BuildScenes。");
                }
            }

            if (requireReleaseSafe)
            {
                for (int i = 0; i < _developmentOnlySceneNames.Length; i++)
                {
                    string devOnly = _developmentOnlySceneNames[i];
                    if (seen.Contains(devOnly))
                        problems.Add("发行集里出现仅开发场景 " + devOnly + "（它属于 Build Settings 的开发集）。");
                }
            }

            return problems;
        }

        /// <summary>
        /// 反射列出 <see cref="SceneNames"/> 里声明的全部 <c>public const string</c> 场景名。
        /// 用反射而不是手抄一遍，是为了让「新增场景常量忘了进发行集」自动变成一条报错——
        /// 手抄的清单会随常量一起漂移，等于没校验。
        /// 目录常量（*Folder 后缀）不是场景名，跳过——它们永远不该进场景集。
        /// </summary>
        public static List<string> DeclaredRuntimeSceneNames()
        {
            var names = new List<string>();

            FieldInfo[] fields = typeof(SceneNames).GetFields(BindingFlags.Public | BindingFlags.Static);
            for (int i = 0; i < fields.Length; i++)
            {
                FieldInfo field = fields[i];
                if (!field.IsLiteral || field.FieldType != typeof(string))
                    continue;
                if (field.Name.EndsWith("Folder"))
                    continue;

                var value = field.GetRawConstantValue() as string;
                if (!string.IsNullOrEmpty(value) && !names.Contains(value))
                    names.Add(value);
            }

            names.Sort(System.StringComparer.Ordinal);
            return names;
        }
    }
}
