using System.Collections.Generic;
using System.Reflection;
using CheckersBrawl.Core;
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
        /// 像素化试点/调参/出图场景目录（Pixelart 前缀 + GeometryProbe / GemAtelierShowcase
        /// 两个历史遗留名）。
        /// </summary>
        public const string PixelartFolder = CheckersBrawl.Core.SceneNames.PixelartFolder;

        /// <summary>【兼容旧名】游戏场景目录——存量代码引用它；新代码请用 <see cref="PathOf"/>。</summary>
        public const string Folder = GameFolder;

        /// <summary>场景资产扩展名。</summary>
        public const string Extension = ".unity";

        /// <summary>
        /// 发行场景集（顺序即包内 index，必须 <c>[0] = Bootstrapper</c>）：五个外壳场景 + 主菜单
        /// 调试场景清单能点到的全部场景（组件展示 / 实验场 / 像素化试点与探针 / 关卡试点）。
        /// 清单的场景行取自播放器场景登记表——包里有什么就列什么，所以清单可达的场景都必须在这里。
        /// 像素化试点与关卡试点同时是 <c>-pixelartOut</c> 出图入口的载体（出图链按场景名 LoadScene）；
        /// 关卡试点与取景表 <c>PixelartLevelScene.All</c> 的场景名一一对应，取景表加行时要在这里补常量。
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
            // 主菜单调试场景清单可达的非外壳场景
            SceneNames.UIShowcase,
            SceneNames.WaterLab,
            SceneNames.MotifLab,
            SceneNames.PixelartPilot,
            SceneNames.PixelartCharCamDebug,
            SceneNames.PixelartAssetInspect,
            SceneNames.GeometryProbe,
            SceneNames.PixelartCrewProbe,
            SceneNames.GemAtelierShowcase,
            SceneNames.PixelartGemSlab,
            SceneNames.PixelartGemMap,
            SceneNames.PixelartCloud,
            SceneNames.PixelartSunfall,
            SceneNames.PixelartPolarOrrery,
            SceneNames.PixelartSwitchyard,
            SceneNames.PixelartInkPass,
            SceneNames.PixelartFlywheel,
            SceneNames.PixelartSandRift,
            SceneNames.PixelartMechDemo,
            SceneNames.PixelartMechAnim,
        };

        /// <summary>
        /// 登记在 <see cref="SceneNames"/>、但不进发行集的场景（发行档校验对它们豁免，Build Settings 仍登记）。
        /// 准则：运行时确实没有入口、且是**生产工具**的场景才可以登记到这里。主菜单调试场景清单在正式包里
        /// 同样可达，清单能点到的场景不许摘出发行集——摘掉的场景不会出现在清单里（清单行取自包内场景表）。
        /// </summary>
        static readonly string[] _editorOnlyDeclaredSceneNames =
        {
            SceneNames.PosterStudio,   // 海报流水线的摄影棚，出图工具而非可玩实验场
            SceneNames.OutlineLab,     // 从编辑器打开验收，不进入发行包或关卡清单
        };

        /// <summary>仅开发场景集 = <see cref="_editorOnlyDeclaredSceneNames"/>（发行包不含；Build Settings 的期望内容 = 发行集 + 本集）。</summary>
        static readonly string[] _developmentOnlySceneNames = _editorOnlyDeclaredSceneNames;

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

        /// <summary>Demo 只打包正式游戏外壳。选关按编号在同一个 Battle 场景装配正式套件。</summary>
        public static string[] DemoSet()
        {
            return new[] { SceneNames.Bootstrapper, SceneNames.MainMenu, SceneNames.Battle,
                SceneNames.CrewManagement, SceneNames.LevelSelect };
        }

        /// <summary>Demo 的固定场景集拒绝缺项、重排和任何调试/独立出图场景。</summary>
        public static List<string> ValidateDemo(string[] scenes)
        {
            string[] expected = DemoSet();
            if (scenes == null || scenes.Length != expected.Length)
                return new List<string> { "Demo 场景集必须且只能包含：" + string.Join(" → ", expected) + "。" };

            var problems = new List<string>();
            for (int i = 0; i < scenes.Length; i++)
            {
                if (scenes[i] != expected[i])
                    problems.Add("Demo 场景第 " + i + " 项必须是 " + expected[i] + "，实际为 " + scenes[i] + "。");
            }
            if (problems.Count == 0)
                problems.AddRange(Validate(scenes, true, validateAllDeclaredScenes: false));
            return problems;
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

            if (string.Equals(setName, "demo", System.StringComparison.OrdinalIgnoreCase))
            {
                scenes = DemoSet();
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
                error = "无法解析场景集 \"" + setName + "\"。可用: release | development | demo | 逗号分隔的场景名";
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
        ///   <item><paramref name="requireReleaseSafe"/> 为 true 时，禁止出现仅开发名单里的场景</item>
        /// </list>
        /// </summary>
        public static List<string> Validate(string[] scenes, bool requireReleaseSafe)
            => Validate(scenes, requireReleaseSafe, validateAllDeclaredScenes: true);

        // 普通版继续校验所有出图入口；Demo 以固定外壳列表代替。
        static List<string> Validate(string[] scenes, bool requireReleaseSafe, bool validateAllDeclaredScenes)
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

            if (validateAllDeclaredScenes)
            {
                foreach (string declared in DeclaredRuntimeSceneNames())
                {
                    if (System.Array.IndexOf(_developmentOnlySceneNames, declared) >= 0)
                        continue;

                    if (!seen.Contains(declared))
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
