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
    /// 【唯一口径】倍数 = 玩家在设置页选的像素比例档（<see cref="PixelScaleStore"/>：{2, 3, 4}，
    /// 默认 2，存在设置槽 9）。**不看屏高**——不随分辨率自动升档；分辨率变化只是把当前档重放一遍。
    ///
    /// 【应用范围】画布侧遍历 <see cref="CanvasScaler"/> 写 scaleFactor（场景里的画布都是
    /// 恒定像素密度栈，逐台覆盖即全量）；渲染侧只写 <see cref="PixelScaleState.Unit"/>，
    /// rig 在自己的 Update 里读取（避免本类反向依赖渲染程序集的细节）。
    /// </summary>
    public static class PixelScaleService
    {
        /// <summary>当前已应用的像素比例档 = 整数倍（UI / 测试读数用）。</summary>
        public static int AppliedUnit { get; private set; } = PixelScaleStore.ScaleDefault;

        /// <summary>运行期安装（播放器与 PlayMode 自动触发；重复安装安全）。</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        public static void Install()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;   // 域重载/PlayMode 重入防重复订阅
            SceneManager.sceneLoaded += OnSceneLoaded;
            LoadFromSave();
            ApplyAll();
        }

        /// <summary>
        /// 从设置槽读档并记为当前档（不应用——启动路径由 <see cref="Install"/> 统一应用）。
        /// 读不到合法档位时保持当前档；启动时当前档就是默认档，旧档里的非法值于是按 2× 处理。
        /// </summary>
        public static void LoadFromSave()
        {
            if (PixelScaleStore.TryLoad(out int scale))
                AppliedUnit = scale;
        }

        /// <summary>改档并立即重应用（不落盘）；非可选档忽略并返回 false。</summary>
        public static bool SetScale(int scale)
        {
            if (!PixelScaleStore.IsSelectable(scale))
                return false;

            AppliedUnit = scale;
            ApplyAll();
            return true;
        }

        /// <summary>
        /// 改档 + 重应用 + 落盘——设置页改像素比例的唯一入口。每条改档路径（倒计时还原、恢复默认
        /// 也一样）都立即落盘：高倍档会把设置卡裁出画布，「关面板时统一落盘」在这条路径上不可靠。
        /// 非可选档不动作并返回 false。
        /// </summary>
        public static bool ApplyAndSave(int scale)
        {
            return SetScale(scale) && PixelScaleStore.TrySave(scale);
        }

        /// <summary>
        /// 全量重应用：当前档 → 运行期真值 → 全部画布（与屏高无关）。
        /// 切场景后新加载的画布靠 sceneLoaded 重放本方法。
        /// </summary>
        public static void ApplyAll()
        {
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
