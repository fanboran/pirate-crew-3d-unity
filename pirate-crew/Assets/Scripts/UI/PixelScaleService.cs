using PirateCrew.Core;
using PirateCrew.Settings;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace PirateCrew.UI
{
    /// <summary>
    /// 显示倍数的运行时应用层：UI 画布密度与像素化 rig 读同一个真值。
    ///
    /// 【唯一口径】倍数 = <see cref="PixelScaleStore.AutoUnit"/>（屏高 ÷ 540，钳 2–4）。
    /// 没有玩家可选档、没有存档字段；旧存档里的 <c>video.pixelScale</c> 不再读。
    ///
    /// 【应用范围】画布侧遍历 <see cref="CanvasScaler"/> 写 scaleFactor（场景里的画布都是
    /// 恒定像素密度栈，逐台覆盖即全量）；渲染侧只写 <see cref="PixelScaleState.Unit"/>，
    /// rig 在自己的 Update 里读取（避免本类反向依赖渲染程序集的细节）。
    /// </summary>
    public static class PixelScaleService
    {
        /// <summary>当前已应用的整数倍（UI/测试读数用）。</summary>
        public static int AppliedUnit { get; private set; } = PixelScaleStore.ScaleDefault;

        /// <summary>上次应用时的屏幕宽高：哨兵逐帧比对，变了才重跑 <see cref="ApplyAll"/>。</summary>
        static int _appliedWidth;
        static int _appliedHeight;

        /// <summary>运行期安装（播放器与 PlayMode 自动触发；重复安装安全）。</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        public static void Install()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;   // 域重载/PlayMode 重入防重复订阅
            SceneManager.sceneLoaded += OnSceneLoaded;
            Application.onBeforeRender -= TrackScreenSize;
            Application.onBeforeRender += TrackScreenSize;
            ApplyAll();
        }

        /// <summary>
        /// 全量重应用：向 <see cref="PixelScaleStore"/> 取当前生效的倍数（运行期唯一的取档处，
        /// 口径见 <see cref="PixelScaleStore.AutoUnit"/>）→ 写运行期真值 → 全部画布。
        /// 切场景后新加载的画布靠 sceneLoaded 重放本方法；分辨率变化靠 <see cref="TrackScreenSize"/>。
        /// </summary>
        public static void ApplyAll()
        {
            AppliedUnit = PixelScaleStore.AutoUnit(Screen.height);
            PixelScaleState.Unit = AppliedUnit;
            _appliedWidth = Screen.width;
            _appliedHeight = Screen.height;

            foreach (CanvasScaler scaler in Object.FindObjectsByType<CanvasScaler>(FindObjectsSortMode.None))
                scaler.scaleFactor = AppliedUnit;
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            // 半路场景（Battle 等）的画布带着烘焙出厂档进来，按当前显示倍数重写。
            ApplyAll();
        }

        /// <summary>
        /// 屏幕尺寸哨兵（每帧渲染前）：分辨率切换（设置页 / 启动读档）时 <c>Screen.SetResolution</c>
        /// 到帧末才生效、也不发事件，只能逐帧比对宽高——变了就重跑 <see cref="ApplyAll"/>。
        /// 哨兵只管时机：倍数仍只向 <see cref="PixelScaleStore"/> 取，这里不另算。
        /// 纯静态订阅，本入口不建场景对象。
        /// </summary>
        static void TrackScreenSize()
        {
            if (Screen.width == _appliedWidth && Screen.height == _appliedHeight)
                return;

            // 编辑态不动场景：关闭 Domain Reload 时订阅会跨播放残留，而本回调并不保证只在播放期触发——
            // 放行会改写正在编辑的场景里的画布。
            if (!Application.isPlaying)
                return;

            ApplyAll();
        }
    }
}
