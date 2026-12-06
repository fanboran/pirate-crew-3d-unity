using UnityEngine;
using UnityEngine.SceneManagement;

namespace CheckersBrawl.Core
{
    /// <summary>
    /// 开发/调试场的 Esc 兜底层：**非外壳场景**按 Esc → 回主菜单。
    ///
    /// 【为什么要有它】调试场是一个不断增长的集合（像素试点 / 美术试点 / 水体实验 / UI 陈列…），
    /// 每场各写一份 Esc 处理一定会漏——新加的场景忘了写就没有退路。本层注册在
    /// <see cref="EscapeRouter"/> 的最低优先级：场景自带出口（CharCamDebug / AssetInspect）先处理，
    /// 其余非外壳场景由这里兜底。场景侧零接线，新场景登记即获得退路。
    ///
    /// 【返回路径】从主菜单进来说明返回栈里有主菜单，走 <see cref="SceneLoader.GoBack"/> 弹栈；
    /// 编辑器直接 Play 本场景时栈空，退而直接切主菜单。
    ///
    /// 【只装开发构建】由 <see cref="Bootstrapper.EnsureInstalled"/> 在
    /// <c>UNITY_EDITOR || DEVELOPMENT_BUILD</c> 下安装；正式包不装，正式场景的 Esc 语义
    /// （主菜单浮层、战斗矩阵）保持原样、互不干扰。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DebugSceneExit : MonoBehaviour, IEscapeHandler
    {
        /// <summary>最低优先级：场景自己的出口先处理，兜底层最后动作。</summary>
        public int EscapePriority => 0;

        void OnEnable()
        {
            EscapeRouter.Register(this);
        }

        void OnDisable()
        {
            EscapeRouter.Unregister(this);
        }

        public bool HandleEscape()
        {
            // 外壳场景各有自己的 Esc 语义（主菜单浮层栈 / 战斗矩阵 / 引导场景自跳），
            // 兜底层只在调试场里动作。
            if (SceneNames.IsShellScene(SceneManager.GetActiveScene().name))
                return false;

            ExitToMenu();
            return true;
        }

        static void ExitToMenu()
        {
            SceneLoader loader = SceneLoader.Instance;
            if (loader == null)
            {
                Log.Warn("[DebugSceneExit] SceneLoader 服务不在（脱离 Bootstrapper 运行？），无法返回主菜单。");
                return;
            }

            if (loader.StackDepth > 0)
                loader.GoBack();
            else
                loader.ChangeScene(SceneNames.MainMenu);
        }
    }
}
