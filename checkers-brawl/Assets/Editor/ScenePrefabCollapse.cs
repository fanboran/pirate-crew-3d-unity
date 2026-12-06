using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using CheckersBrawl.Core;
using CheckersBrawl.EditorTools.BuildSystem;

namespace CheckersBrawl.EditorTools
{
    /// <summary>
    /// **场景 → Prefab 折叠器**：Battle 把场景里的全部根对象收进一个载体根，存成 Prefab 资产，
    /// 场景只留该 Prefab 的一个实例；三个菜单/管理屏由生成器直接产出「相机 + EventSystem +
    /// 1 个纯 Prefab 实例」形态，本器对它们只做零覆盖校验/收口（<see cref="Entry.ScreenInstance"/>）。
    ///
    /// 【为什么需要它】Battle / MainMenu / LevelSelect / CrewManagement 四个场景都是装配脚本的产物，
    /// 内容全以"裸对象"烤在 .unity 文件里（Battle 折叠前 199 对象 / 18,772 行）：
    ///   · 改一处改不了全部——同一个结构在场景里只有一份，无复用单元；
    ///   · 场景 diff 无法复核——一次改动等于看天书，等价性只能靠转储比对；
    ///   · PlayMode 测试要加载整份场景才能拿到战场结构。
    /// 折叠后场景文件退化成"一个实例 / 实例 + 两个场景级裸根"（几十行），内容落在可按模块定位、
    /// 可在 Prefab 模式里单独打开、可被别的场景复用的 Prefab 资产里。
    ///
    /// 【定位：Prefab 仍是**生成产物**】装配脚本（<see cref="ArtGate.BuildAll"/> 链）才是真源，
    /// 本步骤是链尾的收口变换，每次重跑链都会重新生成 Prefab。
    /// 手改 Prefab 会被下一次重跑覆盖——这是"生成式资产"的固有代价，与场景折叠前一致
    /// （折叠前手改场景同样会被 <c>BattleSceneSetup.BuildAll</c> 的 NewScene 洗掉）。
    /// 要持久化手工调整，改生成器，不改产物。
    ///
    /// 【幂等】已折叠的场景再次折叠 = 先完全解包回裸对象、再重新折叠；结果与一次折叠一致
    /// （不会出现"实例里套实例"）。
    ///
    /// 【入口】
    ///   菜单: CheckersBrawl/Scenes/折叠为 Prefab/…
    ///   无头折叠: -batchmode -nographics -quit -projectPath &lt;P&gt;
    ///             -executeMethod CheckersBrawl.EditorTools.ScenePrefabCollapse.FromCommandLine
    ///             -collapseMode collapse -collapseTargets "Battle;MainMenu"
    ///   无头校验（只读，漂移时退出码 1）: 同上，-collapseMode verify（-collapseTargets 省略 = 全部）
    ///
    /// 【顺序】必须排在被折叠场景的**全部**装配步骤之后：折叠把根对象收进 Prefab，
    /// 之后再往场景里写字段就等于写"Prefab 实例覆盖"（覆盖是本工程明确要避免的状态）。
    /// 链内位置见 <see cref="BattleScenePipeline"/>。
    /// </summary>
    public static class ScenePrefabCollapse
    {
        /// <summary>一个"场景 → Prefab"的折叠目标。</summary>
        public sealed class Entry
        {
            /// <summary>命令行 / 日志用的短名。</summary>
            public string Key;

            public string ScenePath;

            public string PrefabPath;

            /// <summary>载体根名：Prefab 资产的根对象名，也是折叠后场景里唯一的根对象名；
            /// 菜单屏形态下 = Prefab 根名（场景里另有两个裸根：相机 / EventSystem）。</summary>
            public string RootName;

            /// <summary>菜单屏形态：场景 = 相机 + EventSystem + 1 个纯 Prefab 实例。
            /// 折叠/校验都只动那个实例（不把相机与 EventSystem 收进载体根）。</summary>
            public bool ScreenInstance;
        }

        /// <summary>
        /// 折叠目标：Battle 折叠成载体根实例；三个菜单/管理屏由生成器直接产出「相机 + EventSystem
        /// + 1 个纯实例」形态，折叠/校验只负责把实例拉回零覆盖（<see cref="Entry.ScreenInstance"/>）。
        /// Bootstrapper 只有 2 个对象且是入口场景，**有意不折**。
        /// </summary>
        public static readonly Entry[] Targets =
        {
            new Entry
            {
                Key = "Battle",
                ScenePath = BuildScenes.PathOf(SceneNames.Battle),
                PrefabPath = "Assets/Prefabs/CheckersBrawl/Battle/BattleRig.prefab",
                RootName = "BattleRig",
            },
            new Entry
            {
                Key = "MainMenu",
                ScenePath = BuildScenes.PathOf(SceneNames.MainMenu),
                PrefabPath = "Assets/Prefabs/UI/MainMenuScreen.prefab",
                RootName = "MainMenuScreen",
                ScreenInstance = true,
            },
            new Entry
            {
                Key = "LevelSelect",
                ScenePath = BuildScenes.PathOf(SceneNames.LevelSelect),
                PrefabPath = "Assets/Prefabs/UI/LevelSelectScreen.prefab",
                RootName = "LevelSelectScreen",
                ScreenInstance = true,
            },
            new Entry
            {
                Key = "CrewManagement",
                ScenePath = BuildScenes.PathOf(SceneNames.CrewManagement),
                PrefabPath = "Assets/Prefabs/UI/CrewManagementScreen.prefab",
                RootName = "CrewManagementScreen",
                ScreenInstance = true,
            },
        };

        // ------------------------------------------------------------------
        // 装配链入口（失败即抛，不终止进程）/ 菜单 / 命令行
        // ------------------------------------------------------------------

        /// <summary>
        /// 折叠 Battle（<see cref="BattleScenePipeline"/> 的最后一步）。
        /// **失败即抛**：折叠失败还继续往下跑的代价是"场景留在裸对象态"，必须让管线红。
        /// </summary>
        public static void CollapseBattle()
        {
            RunOrThrow(new[] { SceneNames.Battle }, true);
        }

        /// <summary>只收口一个菜单屏场景（生成器单独重烘某屏后调用，避免整条折叠步重跑）。</summary>
        public static void CollapseScreen(string key)
        {
            RunOrThrow(new[] { key }, true);
        }

        [MenuItem("CheckersBrawl/Scenes/折叠为 Prefab/③ 折叠全部目标", false, 42)]
        public static void CollapseAllFromMenu()
        {
            RunAndLog(AllKeys(), true);
        }

        [MenuItem("CheckersBrawl/Scenes/折叠为 Prefab/校验折叠态（只读）", false, 43)]
        public static void VerifyAllFromMenu()
        {
            RunAndLog(AllKeys(), false);
        }

        /// <summary>折叠全部目标（<see cref="ArtGate"/> 的链尾步骤）。任一项失败即抛出。</summary>
        public static void CollapseAll()
        {
            RunOrThrow(AllKeys(), true);
        }

        /// <summary>只读校验全部目标。任一项不合规即抛出。</summary>
        public static void VerifyAll()
        {
            RunOrThrow(AllKeys(), false);
        }

        /// <summary>
        /// 无头总入口。
        /// <c>-collapseMode</c>：collapse（默认）| verify；
        /// <c>-collapseTargets</c>：分号分隔的 Key（省略 = 全部）。
        /// 本方法是**顶层入口**，故由它负责把结果转成进程退出码。
        /// </summary>
        public static void FromCommandLine()
        {
            string mode = ArgValue("-collapseMode") ?? "collapse";
            string targets = ArgValue("-collapseTargets");
            string[] keys = string.IsNullOrEmpty(targets) ? AllKeys() : targets.Split(';');
            List<string> problems = Run(keys, !string.Equals(mode, "verify", System.StringComparison.OrdinalIgnoreCase));
            Finish(problems.Count == 0 ? 0 : 1);
        }

        internal static string[] AllKeys()
        {
            var keys = new string[Targets.Length];
            for (int i = 0; i < Targets.Length; i++)
                keys[i] = Targets[i].Key;
            return keys;
        }

        /// <summary>按 Key 找目标；找不到返回 null 并记错误。</summary>
        internal static Entry Find(string key)
        {
            for (int i = 0; i < Targets.Length; i++)
                if (Targets[i].Key == key)
                    return Targets[i];

            Debug.LogError("[ScenePrefabCollapse] 未知折叠目标: " + key
                           + "（可用: " + string.Join("、", AllKeys()) + "）");
            return null;
        }

        /// <summary>
        /// 跑一批目标，返回问题清单（空 = 全部通过）。**不抛异常、不终止进程**——
        /// 报告方式留给调用方：菜单只打日志、装配链让它抛、CLI 转退出码。
        /// </summary>
        static List<string> Run(string[] keys, bool collapse)
        {
            var problems = new List<string>();
            for (int i = 0; i < keys.Length; i++)
            {
                Entry entry = Find(keys[i]);
                if (entry == null)
                {
                    problems.Add("未知目标 " + keys[i]);
                    continue;
                }

                List<string> result = collapse ? Collapse(entry) : Verify(entry);
                for (int j = 0; j < result.Count; j++)
                    problems.Add(keys[i] + "：" + result[j]);
            }

            if (problems.Count == 0)
            {
                Debug.Log("[ScenePrefabCollapse] " + (collapse ? "折叠" : "校验") + "通过："
                          + string.Join("、", keys));
                return problems;
            }

            for (int i = 0; i < problems.Count; i++)
                Debug.LogError("[ScenePrefabCollapse] " + problems[i]);
            return problems;
        }

        /// <summary>装配链用：失败即抛，让外层管线把它记成管线失败（而不是静默继续）。</summary>
        static void RunOrThrow(string[] keys, bool collapse)
        {
            List<string> problems = Run(keys, collapse);
            if (problems.Count > 0)
                throw new System.InvalidOperationException("[ScenePrefabCollapse] " + (collapse ? "折叠" : "校验")
                    + "失败 " + problems.Count + " 项：\n  · " + string.Join("\n  · ", problems));
        }

        /// <summary>菜单用：失败已在 Console 报错，不抛（菜单里抛异常会弹一堆堆栈，无助于定位）。</summary>
        static void RunAndLog(string[] keys, bool collapse)
        {
            Run(keys, collapse);
        }

        // ------------------------------------------------------------------
        // 折叠
        // ------------------------------------------------------------------

        /// <summary>
        /// 折叠一个场景。返回问题清单（空 = 成功）。
        /// 步骤：开场景 → 解包（若已是折叠态）→ 全部根挂到载体根下 → 存 Prefab →
        /// 销毁载体、实例化 Prefab → 存场景。
        /// </summary>
        public static List<string> Collapse(Entry entry)
        {
            if (entry.ScreenInstance)
                return NormalizeScreenInstance(entry);

            var problems = new List<string>();

            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(entry.ScenePath) == null)
            {
                problems.Add("场景不存在: " + entry.ScenePath);
                return problems;
            }

            Scene scene = EditorSceneManager.OpenScene(entry.ScenePath, OpenSceneMode.Single);
            if (!scene.IsValid())
            {
                problems.Add("打开场景失败: " + entry.ScenePath);
                return problems;
            }

            GameObject[] roots = CollectRoots(scene, entry, problems);
            if (roots.Length == 0)
            {
                problems.Add("场景里没有可折叠的根对象（" + entry.ScenePath + "）");
                return problems;
            }

            var container = new GameObject(entry.RootName);
            for (int i = 0; i < roots.Length; i++)
            {
                // worldPositionStays=true：载体根在原点/单位旋转，故 localPosition 不变，
                // 转储的 localPosition 列在折叠前后应完全一致（等价性判据之一）。
                roots[i].transform.SetParent(container.transform, true);
            }

            EnsureFolder(Path.GetDirectoryName(entry.PrefabPath).Replace('\\', '/'));
            NormalizeTmpMaterials(container.transform);
            GameObject asset = PrefabUtility.SaveAsPrefabAsset(container, entry.PrefabPath, out bool ok);
            if (!ok || asset == null)
            {
                // 存盘失败时**不销毁载体**——场景内存里仍是完整内容，可人工抢救。
                problems.Add("保存 Prefab 失败: " + entry.PrefabPath + "（场景内容仍在内存未销毁）");
                return problems;
            }

            Object.DestroyImmediate(container);
            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(asset, scene);
            if (instance == null)
            {
                problems.Add("实例化 Prefab 失败: " + entry.PrefabPath);
                return problems;
            }

            instance.name = entry.RootName;

            // 【必须回退一次覆盖】实例化不是"纯拷贝"：有些组件会在挂载时把**运行期解析出来的值**写进实例
            // （实测 TMP 的 <c>m_sharedMaterial</c> —— 它从字体资产解析出材质并落到实例上）。
            // 这些值和源 Prefab 存储的值不同，引擎就会把它记成"Prefab 实例覆盖"，
            // 于是场景不满足折叠态的纯实例契约（校验会红，且场景文件里多出一串没人写过的 diff）。
            // 回退后取的就是 Prefab 自己的值；运行期该解析的照样解析（TMP 仍会从字体取材质）。
            PrefabUtility.RevertPrefabInstance(instance, InteractionMode.AutomatedAction);

            if (!EditorSceneManager.MarkSceneDirty(scene) && scene.isDirty == false)
                EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene, entry.ScenePath))
            {
                problems.Add("保存场景失败: " + entry.ScenePath);
                return problems;
            }

            AssetDatabase.SaveAssets();
            Debug.Log("[ScenePrefabCollapse] " + entry.Key + " 折叠完成："
                      + roots.Length + " 个根 → " + entry.PrefabPath
                      + "；场景只剩一个实例（" + entry.ScenePath + "）");
            return problems;
        }

        /// <summary>
        /// 菜单屏的折叠态收口：只把场景里的 Prefab 实例回退到零覆盖（相机 / EventSystem 是场景级
        /// 裸根，保持不变）。回退同时把实例根名与根 RectTransform 拉回 Prefab 值。
        /// </summary>
        static List<string> NormalizeScreenInstance(Entry entry)
        {
            var problems = new List<string>();

            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(entry.ScenePath) == null)
            {
                problems.Add("场景不存在: " + entry.ScenePath);
                return problems;
            }

            Scene scene = EditorSceneManager.OpenScene(entry.ScenePath, OpenSceneMode.Single);
            if (!scene.IsValid())
            {
                problems.Add("打开场景失败: " + entry.ScenePath);
                return problems;
            }

            GameObject instance = FindScreenInstance(scene, entry.PrefabPath);
            if (instance == null)
            {
                problems.Add("场景里找不到 " + entry.PrefabPath + " 的 Prefab 实例（" + entry.ScenePath + "）");
                return problems;
            }

            PrefabUtility.RevertPrefabInstance(instance, InteractionMode.AutomatedAction);

            if (!EditorSceneManager.MarkSceneDirty(scene) && scene.isDirty == false)
                EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene, entry.ScenePath))
            {
                problems.Add("保存场景失败: " + entry.ScenePath);
                return problems;
            }

            AssetDatabase.SaveAssets();

            // 从磁盘重新打开再校验：收口是否成立以落盘的为准（根名覆盖整实例回退不会动，
            // 所以生成器给画布起的名字必须与 Prefab 根名一致，否则这里会红）。
            problems.AddRange(VerifyScreenInstance(entry));
            if (problems.Count > 0)
                return problems;

            Debug.Log("[ScenePrefabCollapse] " + entry.Key + " 收口完成：Prefab 实例已回到零覆盖"
                      + "（" + entry.ScenePath + "）。");
            return problems;
        }

        /// <summary>找场景中源 Prefab 为 <paramref name="prefabPath"/> 的根实例；找不到返回 null。</summary>
        static GameObject FindScreenInstance(Scene scene, string prefabPath)
        {
            GameObject[] roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                if (!PrefabUtility.IsPartOfPrefabInstance(roots[i]))
                    continue;

                Object source = PrefabUtility.GetCorrespondingObjectFromSource(roots[i]);
                if (source != null && AssetDatabase.GetAssetPath(source) == prefabPath)
                    return roots[i];
            }

            return null;
        }

        /// <summary>
        /// 把所有 TMP 文本的 <c>m_sharedMaterial</c> 显式钉到其字体资产的材质上，再存 Prefab。
        ///
        /// 【为什么】TMP 在实例化/序列化时会**懒解析**字体材质：若源 Prefab 里存的是 null 或
        /// 陈旧引用（换字体/重烘字体资产后常见），实例一落地就解析出正确材质 → 被引擎记成
        /// "Prefab 覆盖" → 折叠态的纯实例契约（<c>HasPrefabInstanceAnyOverrides</c>）红，
        /// 且场景文件里多出一串没人写过的 diff。存盘前显式归一，两边（Prefab 与实例）
        /// 取同一个材质引用，覆盖自然消失；运行期 TMP 照样从字体资产解析，行为不变。
        /// </summary>
        static void NormalizeTmpMaterials(Transform root)
        {
            var texts = root.GetComponentsInChildren<TMPro.TMP_Text>(true);
            for (int i = 0; i < texts.Length; i++)
            {
                var text = texts[i];
                if (text.font != null)
                    text.fontSharedMaterial = text.font.material;
            }
        }

        /// <summary>
        /// 取"待折叠的根集合"。
        /// 正常情况 = 场景全部根；若场景**已经是折叠态**，先完全解包回裸对象再取，
        /// 保证"折叠 → 再折叠"幂等（见类头）。
        /// </summary>
        static GameObject[] CollectRoots(Scene scene, Entry entry, List<string> problems)
        {
            GameObject[] roots = scene.GetRootGameObjects();

            if (roots.Length == 1 && PrefabUtility.IsPartOfPrefabInstance(roots[0]))
            {
                PrefabUtility.UnpackPrefabInstance(roots[0], PrefabUnpackMode.Completely,
                    InteractionMode.AutomatedAction);
                roots = scene.GetRootGameObjects();
            }

            // 解包后可能剩下一个同名空载体（只有 Transform）——把它的子对象提为根，避免载体套载体。
            if (roots.Length == 1 && roots[0].name == entry.RootName
                && roots[0].GetComponents<Component>().Length == 1)
            {
                Transform shell = roots[0].transform;
                var promoted = new List<GameObject>();
                while (shell.childCount > 0)
                {
                    Transform child = shell.GetChild(0);
                    child.SetParent(null, true);
                    promoted.Add(child.gameObject);
                }

                Object.DestroyImmediate(shell.gameObject);
                return promoted.ToArray();
            }

            return roots;
        }

        // ------------------------------------------------------------------
        // 校验（只读）
        // ------------------------------------------------------------------

        /// <summary>
        /// 校验一个场景处于"纯折叠态"：恰好一个根、是目标 Prefab 的实例、且**没有任何实例覆盖**。
        /// 返回问题清单（空 = 通过）。只读，不保存。
        /// </summary>
        public static List<string> Verify(Entry entry)
        {
            if (entry.ScreenInstance)
                return VerifyScreenInstance(entry);

            var problems = new List<string>();

            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(entry.ScenePath) == null)
            {
                problems.Add("场景不存在: " + entry.ScenePath);
                return problems;
            }

            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(entry.PrefabPath);
            if (prefab == null)
            {
                problems.Add("Prefab 不存在: " + entry.PrefabPath);
                return problems;
            }
            if (prefab.name != entry.RootName)
                problems.Add("Prefab 根名应为 " + entry.RootName + "，实为 " + prefab.name);

            Scene scene = EditorSceneManager.OpenScene(entry.ScenePath, OpenSceneMode.Single);
            GameObject[] roots = scene.GetRootGameObjects();

            if (roots.Length != 1)
            {
                problems.Add("场景根对象数应为 1（载体根 " + entry.RootName + "），实为 " + roots.Length
                             + "：折叠态被破坏（有人往场景里手摆对象，或装配链尾没跑折叠步骤）。");
                return problems;
            }

            GameObject root = roots[0];
            if (root.name != entry.RootName)
                problems.Add("场景唯一根名应为 " + entry.RootName + "，实为 " + root.name);

            if (!PrefabUtility.IsPartOfPrefabInstance(root))
            {
                problems.Add("场景唯一根不是 Prefab 实例（折叠态被解包了）。");
                return problems;
            }

            Object source = PrefabUtility.GetCorrespondingObjectFromSource(root);
            string sourcePath = source == null ? null : AssetDatabase.GetAssetPath(source);
            if (sourcePath != entry.PrefabPath)
                problems.Add("场景实例的源 Prefab 应为 " + entry.PrefabPath + "，实为 "
                             + (sourcePath ?? "<null>"));

            if (PrefabUtility.HasPrefabInstanceAnyOverrides(root, false))
            {
                problems.Add("场景实例带有 Prefab 覆盖——折叠态应是纯实例（覆盖会散落接线知识，"
                             + "是本工程明确要避免的状态）。请把改动落到生成器 "
                             + "或 Prefab 资产上，再重跑装配链。");
            }

            return problems;
        }

        /// <summary>
        /// 校验菜单屏处于「相机 + EventSystem + 1 个零覆盖 Prefab 实例」态：
        /// 恰好一个 Prefab 实例根（源指向目标 Prefab、根名对、无覆盖），其余根只允许
        /// <c>Main Camera</c> 与 <c>EventSystem</c> 两个场景级裸对象。返回问题清单（空 = 通过）。
        /// </summary>
        static List<string> VerifyScreenInstance(Entry entry)
        {
            var problems = new List<string>();

            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(entry.ScenePath) == null)
            {
                problems.Add("场景不存在: " + entry.ScenePath);
                return problems;
            }

            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(entry.PrefabPath);
            if (prefab == null)
            {
                problems.Add("Prefab 不存在: " + entry.PrefabPath);
                return problems;
            }
            if (prefab.name != entry.RootName)
                problems.Add("Prefab 根名应为 " + entry.RootName + "，实为 " + prefab.name);

            Scene scene = EditorSceneManager.OpenScene(entry.ScenePath, OpenSceneMode.Single);
            GameObject[] roots = scene.GetRootGameObjects();

            GameObject instance = null;
            var naked = new List<string>();
            for (int i = 0; i < roots.Length; i++)
            {
                if (PrefabUtility.IsPartOfPrefabInstance(roots[i]))
                {
                    if (instance != null)
                    {
                        problems.Add("场景里有多于一个 Prefab 实例根（第二枚：" + roots[i].name + "）。");
                        continue;
                    }

                    instance = roots[i];
                }
                else
                {
                    naked.Add(roots[i].name);
                }
            }

            if (instance == null)
            {
                problems.Add("场景里没有 Prefab 实例——" + entry.RootName + " 被解包了。");
                return problems;
            }

            if (instance.name != entry.RootName)
                problems.Add("实例根名应为 " + entry.RootName + "，实为 " + instance.name);

            Object source = PrefabUtility.GetCorrespondingObjectFromSource(instance);
            string sourcePath = source == null ? null : AssetDatabase.GetAssetPath(source);
            if (sourcePath != entry.PrefabPath)
                problems.Add("实例的源 Prefab 应为 " + entry.PrefabPath + "，实为 " + (sourcePath ?? "<null>"));

            if (PrefabUtility.HasPrefabInstanceAnyOverrides(instance, false))
            {
                problems.Add("实例带有 Prefab 覆盖——菜单屏契约是纯实例（相机 + EventSystem + 1 实例）。"
                             + "请把改动落到 Prefab 或生成器，再重跑装配链。");
            }

            naked.Sort(System.StringComparer.Ordinal);
            if (naked.Count != 2 || naked[0] != "EventSystem" || naked[1] != "Main Camera")
            {
                problems.Add("除实例外的场景根应恰好是 EventSystem 与 Main Camera，实为 "
                             + (naked.Count == 0 ? "<无>" : string.Join("、", naked)));
            }

            return problems;
        }

        // ------------------------------------------------------------------
        // 辅助
        // ------------------------------------------------------------------

        static string ArgValue(string flag)
        {
            string[] args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == flag)
                    return args[i + 1];
            return null;
        }

        static void EnsureFolder(string path)
        {
            if (string.IsNullOrEmpty(path) || AssetDatabase.IsValidFolder(path))
                return;

            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            string leaf = Path.GetFileName(path);
            if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent))
                EnsureFolder(parent);

            AssetDatabase.CreateFolder(parent, leaf);
        }

        static void Finish(int exitCode)
        {
            if (Application.isBatchMode)
                EditorApplication.Exit(exitCode);
        }
    }
}
