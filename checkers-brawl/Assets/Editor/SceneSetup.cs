using System.IO;
using CheckersBrawl.Core;
using CheckersBrawl.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using CheckersBrawl.UI.Skin;

namespace CheckersBrawl.EditorTools
{
    /// <summary>
    /// 搭建菜单场景并写入 Build Settings。
    ///
    /// 【入口】
    ///   菜单: CheckersBrawl/Scenes/批量重建 M1 场景
    ///   无头: -batchmode -quit -executeMethod CheckersBrawl.EditorTools.SceneSetup.BuildAll
    ///
    /// 【产物】Assets/Scenes/Game/{Bootstrapper,MainMenu}.unity。
    ///
    /// 【架构口径（UI 烘焙）】MainMenu 场景 = 相机 + EventSystem +
    /// <c>Assets/Prefabs/UI/MainMenuScreen.prefab</c> 实例——页面（含设置面板/退出确认）由
    /// <see cref="UiScreenBuilder"/> 的构建代码在**烘焙期**建成（经 <see cref="MenuScreenPrefab"/>），
    /// 打开场景即见 UI。Bootstrapper 保持手摆规模（组合根 + 视频设置服务）。
    /// Battle 场景归 BattleSceneSetup 全量重建，本类不生成。
    /// </summary>
    public static class SceneSetup
    {
        /// <summary>无头 -executeMethod 入口。</summary>
        [MenuItem("CheckersBrawl/Scenes/批量重建 M1 场景")]
        public static void BuildAll()
        {
            // 确认闸（审计 T2/P1）：下两步各有一次 NewScene(Single)，都会把当前打开的场景
            // 直接顶掉——入口问一次，覆盖整条链。
            if (!EditorDestructiveGuard.ConfirmSceneReplacement("批量重建 M1 场景"))
                return;

            EnsureFolder(SceneNames.GameFolder);

            BuildBootstrapperScene();
            BuildMainMenuScene();
            ScenePrefabCollapse.CollapseScreen(SceneNames.MainMenu);
            RegisterBuildSettings();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log("[SceneSetup] 菜单场景重建完成：Assets/Scenes/Game/{Bootstrapper,MainMenu}.unity"
                + "（MainMenu = Prefab/UI/MainMenuScreen 实例，UI 烘焙可见），Build Settings 登记 6 场景。");
        }

        // ------------------------------------------------------------------
        // 各场景搭建
        // ------------------------------------------------------------------

        static void BuildBootstrapperScene()
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var go = new GameObject("Bootstrapper");
            go.AddComponent<Bootstrapper>();

            // 视频设置服务（全屏 / 画质档切换）：必须持有两份 URP Asset 的序列化引用，
            // 播放器构建才会把它们（及其 Renderer）打进包里，运行时切换才有的换。
            var videoGo = new GameObject("VideoSettings");
            var video = videoGo.AddComponent<global::CheckersBrawl.Settings.VideoSettingsService>();
            var performant = AssetDatabase.LoadAssetAtPath<UnityEngine.Rendering.RenderPipelineAsset>(
                "Assets/Settings/URP/PC_Performant_URPAsset.asset");
            var balanced = AssetDatabase.LoadAssetAtPath<UnityEngine.Rendering.RenderPipelineAsset>(
                "Assets/Settings/URP/PC_Balanced_URPAsset.asset");
            if (performant == null || balanced == null)
                Debug.LogError("[SceneSetup] 未找到 URP 画质资产（Assets/Settings/URP/），视频设置将无法切画质。");
            var videoSo = new SerializedObject(video);
            videoSo.FindProperty("performantPipeline").objectReferenceValue = performant;
            videoSo.FindProperty("balancedPipeline").objectReferenceValue = balanced;
            videoSo.ApplyModifiedPropertiesWithoutUndo();

            SaveScene(scene, SceneNames.Bootstrapper);
        }

        /// <summary>
        /// 只重烘主菜单（场景 + prefab），不碰 Bootstrapper 与 Build Settings——改了
        /// <see cref="UiScreenBuilder"/> 的菜单部分后跑它即可；末尾收口为零覆盖纯实例。
        /// 菜单: CheckersBrawl/Scenes/重烘主菜单；
        /// 无头: -batchmode -quit -executeMethod CheckersBrawl.EditorTools.SceneSetup.RebakeMainMenu
        /// </summary>
        [MenuItem("CheckersBrawl/Scenes/重烘主菜单")]
        public static void RebakeMainMenu()
        {
            if (!EditorDestructiveGuard.ConfirmSceneReplacement("重烘主菜单"))
                return;

            BuildMainMenuScene();
            ScenePrefabCollapse.CollapseScreen(SceneNames.MainMenu);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log("[SceneSetup] 主菜单已重烘（Assets/Scenes/Game/MainMenu.unity + "
                + "Assets/Prefabs/UI/MainMenuScreen.prefab）。");
        }

        static void BuildMainMenuScene()
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // 清屏色 = theme 桌面（window_face #2C2C30），为窗体提供透底。
            SceneBootstrap.CreateCamera(PixelSkin.Theme.Face);
            SceneBootstrap.CreateEventSystem();

            // 烘焙整树（UiScreenBuilder 与运行期同一份构建代码）→ 控制器序列化接线 → 存 prefab。
            Canvas canvas = MenuScreenPrefab.CreateCanvas("MainMenuScreen");
            UiScreenBuilder.MainMenuRefs refs = UiScreenBuilder.BuildMainMenu(canvas.transform);
            MenuScreenPrefab.AttachController<MainMenuController>(
                canvas.transform, "MainMenuController", c => c.Bind(refs));
            MenuScreenPrefab.SaveAsScreenPrefab(canvas.gameObject, "MainMenuScreen");

            SaveScene(scene, SceneNames.MainMenu);
        }

        // ------------------------------------------------------------------
        // 保存与 Build Settings（相机 / EventSystem 在 SceneBootstrap）
        // ------------------------------------------------------------------

        static void SaveScene(Scene scene, string sceneName)
        {
            string path = SceneNames.PathOf(sceneName);
            if (!EditorSceneManager.SaveScene(scene, path))
                Debug.LogError("[SceneSetup] 保存场景失败: " + path);
        }

        static void RegisterBuildSettings()
        {
            // 【单一真源】清单只在 BuildScenes.EditorRegistrationSet 维护（开发集 = 发行集 + 仅开发场景）。
            EditorBuildSettings.scenes = BuildSystem.BuildScenes.EditorRegistrationScenes();
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path))
                return;

            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            string leaf = Path.GetFileName(path);
            AssetDatabase.CreateFolder(parent, leaf);
        }
    }
}
