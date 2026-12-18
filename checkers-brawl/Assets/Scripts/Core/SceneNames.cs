using System;

namespace CheckersBrawl.Core
{
    /// <summary>
    /// 场景名常量与场景资产路径解析（集中登记的唯一真源）。
    ///
    /// 【约定】
    ///   字符串必须与 Build Settings 中注册的场景资产名一致（不含路径与扩展名），
    ///   供 <see cref="SceneLoader.ChangeScene"/> 与 EventBus "change_scene" 载荷使用。
    ///   新增场景时在此登记，禁止在业务代码里散落魔法字符串。
    ///   场景**资产路径**一律经 <see cref="PathOf"/> 推导，禁止手拼
    ///   "Assets/Scenes/…"（目录布局只在此处知晓）。
    /// </summary>
    public static class SceneNames
    {
        /// <summary>游戏场景目录（Bootstrapper/MainMenu/Battle/CrewManagement/LevelSelect/UIShowcase）。</summary>
        public const string GameFolder = "Assets/Scenes/Game";

        /// <summary>像素化试点/验收/探针场景目录（含名字不带 Pixelart 前缀的 GeometryProbe、GemAtelierShowcase）。</summary>
        public const string PixelartFolder = "Assets/Scenes/Pixelart";

        /// <summary>实验场景目录（WaterLab 等）。</summary>
        public const string LabFolder = "Assets/Scenes/Lab";

        /// <summary>实验水体场景（浅水方程海浪 + 湿沙 + 泡沫，开发验证专用）。</summary>
        public const string WaterLab = "WaterLab";

        /// <summary>海报摄影场景（由 <c>PosterStudioSetup</c> 派生，商店图出图用）。</summary>
        public const string PosterStudio = "PosterStudio";

        /// <summary>多母题表现力合集实验场。</summary>
        public const string MotifLab = "MotifLab";

        /// <summary>独立开发展台：逐物件状态描边、材质皮肤与指示层。</summary>
        public const string OutlineLab = "OutlineLab";

        /// <summary>入口/引导场景（Build Settings index 0）：只负责创建全局服务后跳主菜单。</summary>
        public const string Bootstrapper = "Bootstrapper";

        /// <summary>主菜单场景（index 1）。</summary>
        public const string MainMenu = "MainMenu";

        /// <summary>战斗场景（index 2，完整战斗与 HUD）。</summary>
        public const string Battle = "Battle";

        /// <summary>单位管理场景（index 3；招募 / 编成）。</summary>
        public const string CrewManagement = "CrewManagement";

        /// <summary>关卡选择场景（index 4；选关 → 进 Battle）。</summary>
        public const string LevelSelect = "LevelSelect";

        /// <summary>组件展示场景（UI 部件的实机调试窗口）。</summary>
        public const string UIShowcase = "UIShowcase";

        /// <summary>几何基元转台探针场（Pixelart 目录内，名字不带 Pixelart 前缀）。</summary>
        public const string GeometryProbe = "GeometryProbe";

        /// <summary>角色像素探针场（绿幕、漏缝、镜像、相位）。</summary>
        /// <summary>像素化渲染试点场景（图元几何）。</summary>
        public const string PixelartPilot = "PixelartPilot";

        /// <summary>角色/镜头参数调试场。</summary>
        public const string PixelartCharCamDebug = "PixelartCharCamDebug";

        /// <summary>资产特写观察调试场。</summary>
        public const string PixelartAssetInspect = "PixelartAssetInspect";

        /// <summary>云端漫步关卡试点场景（可玩试点）。</summary>
        public const string PixelartCloud = "PixelartCloud";
        public const string PixelartFlywheel = "PixelartFlywheel";

        /// <summary>熔日天炉的独立取景场景；对局从正式关卡入口加载。</summary>
        public const string PixelartSunfall = "PixelartSunfall";

        /// <summary>极夜星仪的独立取景场景；对局从正式关卡入口加载。</summary>
        public const string PixelartPolarOrrery = "PixelartPolarOrrery";

        /// <summary>零号交换机：直接进入战斗的独立关卡场景。</summary>
        public const string PixelartSwitchyard = "PixelartSwitchyard";

        /// <summary>千嶂飞练：可直接进入战斗的独立关卡场景。</summary>
        public const string PixelartInkPass = "PixelartInkPass";

        /// <summary>鸣沙悬日的独立关卡场景。</summary>
        public const string PixelartSandRift = "PixelartSandRift";

        /// <summary>机械标准件示范场景。</summary>
        public const string PixelartMechDemo = "PixelartMechDemo";

        /// <summary>机械机关展示场景。</summary>
        public const string PixelartMechAnim = "PixelartMechAnim";
        public const string PixelartCrewProbe = "PixelartCrewProbe";

        /// <summary>2D 宝石切工 shader 复刻出图场（Pixelart 目录内，名字不带 Pixelart 前缀）。</summary>
        public const string GemAtelierShowcase = "GemAtelierShowcase";

        /// <summary>宝石板宝藏展示场。</summary>
        public const string PixelartGemSlab = "PixelartGemSlab";

        /// <summary>巨宝石金币岛（画风试验场场景）。</summary>
        public const string PixelartGemMap = "PixelartGemMap";

        /// <summary>
        /// 是否为应用外壳场景：入口 / 主菜单 / 战斗 / 单位管理 / 选关。
        /// 它们是流程节点、各有自己的 ESC 语义，不是"进去看看再退出来"的调试场——
        /// 调试场景清单不列它们（<c>DebugSceneCatalog</c> 复用本判定），
        /// 调试场统一 ESC 出口也不在它们里面动作（<see cref="DebugSceneExit"/>）。
        /// </summary>
        public static bool IsShellScene(string sceneName)
        {
            return sceneName == Bootstrapper
                || sceneName == MainMenu
                || sceneName == Battle
                || sceneName == CrewManagement
                || sceneName == LevelSelect;
        }

        /// <summary>
        /// 场景名 → 场景资产路径（<c>Battle</c> → <c>Assets/Scenes/Game/Battle.unity</c>；
        /// <c>Pixelart*</c> 前缀 → <see cref="PixelartFolder"/>）。目录布局的唯一出处，
        /// 编辑器装配/构建链与契约测试共用本方法。
        /// null / 空白场景名直接抛参数异常——拼出的 <c>Assets/Scenes/Game/.unity</c> 不是任何
        /// 已登记场景，静默放行只会把"忘传场景名"推迟到加载失败的运行期才现形。
        /// </summary>
        public static string PathOf(string sceneName)
        {
            if (string.IsNullOrWhiteSpace(sceneName))
                throw new ArgumentException("场景名不能为 null / 空白；可用值见 SceneNames 的常量登记表。", nameof(sceneName));

            // 目录判定：Pixelart* 前缀 + 两个历史遗留（在 Pixelart 目录但名字不带前缀）的探针/出图场。
            bool pixelartFolder = sceneName.StartsWith("Pixelart")
                || sceneName == GeometryProbe
                || sceneName == GemAtelierShowcase;

            // Lab 目录：实验场与派生的海报摄影场。
            bool labFolder = sceneName.StartsWith("WaterLab")
                || sceneName == PosterStudio
                || sceneName == MotifLab
                || sceneName == OutlineLab;

            var folder = pixelartFolder
                ? PixelartFolder
                : labFolder
                    ? LabFolder
                    : GameFolder;
            return folder + "/" + sceneName + ".unity";
        }
    }
}
