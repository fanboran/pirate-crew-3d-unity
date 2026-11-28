using System;

namespace PirateCrew.Core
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

        /// <summary>像素化试点/验收场景目录（Pixelart* 前缀的 10 个，开发/测试专用不进发行包）。</summary>
        public const string PixelartFolder = "Assets/Scenes/Pixelart";

        /// <summary>实验场景目录（WaterLab 等，技术验证专用不进发行包）。</summary>
        public const string LabFolder = "Assets/Scenes/Lab";

        /// <summary>实验水体场景（浅水方程海浪 + 湿沙 + 泡沫，开发验证专用）。</summary>
        public const string WaterLab = "WaterLab";

        /// <summary>入口/引导场景（Build Settings index 0）：只负责创建全局服务后跳主菜单。</summary>
        public const string Bootstrapper = "Bootstrapper";

        /// <summary>主菜单场景（index 1）。</summary>
        public const string MainMenu = "MainMenu";

        /// <summary>战斗场景（index 2，完整战斗与 HUD）。</summary>
        public const string Battle = "Battle";

        /// <summary>单位管理场景（index 3；招募 / 编成，M3）。</summary>
        public const string CrewManagement = "CrewManagement";

        /// <summary>关卡选择场景（index 4；选关 → 进 Battle，M3）。</summary>
        public const string LevelSelect = "LevelSelect";

        /// <summary>组件展示场景（运行时部件陈列廊 + 旧演示页；主菜单「组件展示」钮进入）。</summary>
        public const string UIShowcase = "UIShowcase";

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

            var folder = sceneName.StartsWith("Pixelart")
                ? PixelartFolder
                : sceneName.StartsWith("WaterLab")
                    ? LabFolder
                    : GameFolder;
            return folder + "/" + sceneName + ".unity";
        }
    }
}
