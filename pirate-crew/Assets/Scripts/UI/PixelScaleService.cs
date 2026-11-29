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

        /// <summary>运行期安装（播放器与 PlayMode 自动触发；重复安装安全）。</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        public static void Install()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;   // 域重载/PlayMode 重入防重复订阅
            SceneManager.sceneLoaded += OnSceneLoaded;
            ApplyAll();
        }

        /// <summary>
        /// 全量重应用：按当前屏高解析整数倍 → 写运行期真值 → 全部画布。
        /// 切场景后新加载的画布靠 sceneLoaded 重放本方法。
        /// </summary>
        public static void ApplyAll()
        {
            AppliedUnit = PixelScaleStore.AutoUnit(Screen.height);
            PixelScaleState.Unit = AppliedUnit;

            foreach (CanvasScaler scaler in Object.FindObjectsByType<CanvasScaler>(FindObjectsSortMode.None))
                scaler.scaleFactor = AppliedUnit;
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            // 半路场景（Battle 等）的画布带着烘焙出厂档进来，按当前显示倍数重写。
            ApplyAll();
        }
    }
}
