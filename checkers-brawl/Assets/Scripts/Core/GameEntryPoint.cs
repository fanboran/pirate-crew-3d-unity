#if PC3D_WIN_ADVENTURE_QA && UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using System.IO;
#endif
using UnityEngine;

namespace CheckersBrawl.Core
{
    /// <summary>
    /// 全工程**唯一的游戏启动入口**：唯一使用
    /// <see cref="RuntimeInitializeLoadType.BeforeSceneLoad"/> 的 <see cref="RuntimeInitializeOnLoadMethodAttribute"/>。
    ///
    /// 【例外登记】除本入口外只允许两类静态注册，且必须在此登记——新增一处就是改契约：
    ///   · <c>SubsystemRegistration</c> 静态资源复位（引擎域重载纪律：不读命令行、不碰场景对象）：
    ///     <c>Battle/SelectionHealthBar.ResetStaticResources</c>、
    ///     <c>UI/Skin/TeamGlyphs.ResetStaticResources</c>、<c>UI/Skin/UiGlyphs.ResetCache</c>；
    ///   · <c>AfterSceneLoad</c> 展示/工具静态发布（无场景对象、失败不阻塞启动）：
    ///     <c>WaterLab/WaterLabReplicaGlobals.Bootstrap</c>（水域 shader 全局）、
    ///     <c>UI/PixelScaleService.Install</c>（订阅 sceneLoaded、应用像素档）。
    /// 其余初始化一律走 <see cref="GameBootstrap"/> 的 ResetStatics / Initialize 阶段，不得自挂回调。
    ///
    /// 【它解决什么问题】隐式初始化若分散在多个程序集里（静态重置、服务自建、
    /// 工具装配各自为政），初始化顺序就"靠执行时机"而不是靠代码——出问题时既不好推理也不好测试。
    /// 进程启动期的动作只有这一处，它按固定顺序做三件事：
    ///   ① <b>清空静态状态</b>（事件总线订阅表 / 服务注册表 /
    ///      命令行快照，再跑一遍各模块的 <see cref="GameBootstrapPhase.ResetStatics"/>）
    ///   ② <b>解析命令行</b>（<see cref="CommandLineOptions.Parse"/>，全程只解析这一次）
    ///   ③ <b>保证服务宿主存在</b>（<see cref="Bootstrapper.EnsureInstalled"/>，
    ///      于是从**任意场景**直接按 Play 也能跑）+ 跑各模块的
    ///      <see cref="GameBootstrapPhase.Initialize"/> 接线（服务创建、事件订阅、工具模式装配）
    ///
    /// 【为什么选 BeforeSceneLoad（论证）】
    ///   · <c>SubsystemRegistration</c> 发生在程序集加载**之前/之中**，而本入口要做的事里
    ///     「发现各模块的接线入口」「命令行工具装配」都需要目标程序集已经加载完毕——
    ///     放在 <c>SubsystemRegistration</c> 会漏掉尚未加载的程序集；
    ///   · <c>AfterSceneLoad</c> 太晚：首个场景的 <c>Awake</c> 已经跑过，而"从任意场景按 Play
    ///     也能拿到服务"这条要求必须早于场景里的消费者 Awake（否则第一个 Awake 里查服务就是空）；
    ///   · <c>BeforeSceneLoad</c> 恰好落在"程序集已全部加载（AfterAssembliesLoaded 之后、
    ///     首个场景 Awake 之前）"这段窗口里，两种情况都满足。
    ///
    /// 【为什么各阶段都在同一个回调里】各 <see cref="GameBootstrapPhase"/> 是**工作分类**
    /// （重置 / 初始化），不是多个引擎时机——拆成多个 <c>[RuntimeInitializeOnLoadMethod]</c>
    /// 就成了新的"时机耦合"。同一个回调里按枚举顺序跑完，顺序由枚举 + Order 决定。
    ///
    /// 【只跑一次】Unity 的 <c>BeforeSceneLoad</c> 回调在每次播放/启动只触发一次
    /// （首个场景加载前），后续场景切换不会重入——所以本入口不加"已跑过"标志：
    /// 那类标志本身会跨播放残留（关闭 Domain Reload 时），反而制造"第二次播放什么也没装配"的事故。
    ///
    /// 【测试】测试**不要**调用本类：它碰 Player 生命周期与真实 argv。
    /// 需要单测的部件各自独立可测（<see cref="EventBus"/> / <see cref="Services"/> /
    /// <see cref="CommandLineOptions"/> / <see cref="GameBootstrap"/>）。
    /// </summary>
    public static class GameEntryPoint
    {
        /// <summary>唯一入口（进入播放前，首个场景加载之前）。</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Enter()
        {
#if PC3D_WIN_ADVENTURE_QA && UNITY_STANDALONE_WIN && !UNITY_EDITOR
            // Quit 是异步退出请求；这里同步切断，不进入 Reset/Initialize 或建保存服务。
            if (!AdventureWinQaGuard.TryPrepare()) return;
#endif
            ResetStatics();
            CommandLineOptions.Parse();
            bool hostCreated = Bootstrapper.EnsureInstalled();
            int initialized = GameBootstrap.RunPhase(GameBootstrapPhase.Initialize);

            Log.Info("[GameEntryPoint] 启动装配完成：接线 " + initialized
                     + " 项" + (hostCreated ? "、新建服务宿主" : "、服务宿主已在位") + "。");
        }

        /// <summary>
        /// 清空静态残留（顺序：Core 自己的状态 → 各模块的 <see cref="GameBootstrapPhase.ResetStatics"/>）。
        /// 关闭 Domain Reload 时静态字段跨播放存活，这一步是"上一局的残留不带进这一局"的唯一保险。
        /// </summary>
        static void ResetStatics()
        {
            EventBus.ResetForNewSession();
            Services.Clear();
            CommandLineOptions.Reset();

            // GameBootstrap 的 _discovered/_methods 反射缓存也跨播放存活，必须一并清掉：
            // 关闭 Domain Reload 时缓存里握着的是上一域程序集的 MethodInfo，原样复用会把
            // 本局的接线调用打到已失效的旧代码上（或直接 TargetInvocationException）。
            // 清后由下面的 RunPhase 重新 Scan，重建的缓存才指向当前域。
            GameBootstrap.ResetDiscovery();

            GameBootstrap.RunPhase(GameBootstrapPhase.ResetStatics);
        }
    }

#if PC3D_WIN_ADVENTURE_QA && UNITY_STANDALONE_WIN && !UNITY_EDITOR
    /// <summary>只在独立 Windows QA 包执行的前置守卫；普通 Player 中不存在。</summary>
    public static class AdventureWinQaGuard
    {
        const string Prefix = "[AdventureWinQA]";
        const string Flag = "-duelAdventureProbe";
        const int GuardExit = 45;
        static bool _quitRequested;

        public static string SaveRoot { get; private set; }
        internal static bool AllowsBootstrap => !_quitRequested && SaveRoot != null;

        internal static bool TryPrepare()
        {
            if (_quitRequested || AllowsBootstrap) return AllowsBootstrap;
            try
            {
                if (!CommandLineOptions.Has(Flag) || !LocalDuel.IsMenuProbe ||
                    !LocalDuel.TryGet(out string key, out int level) || level != 1 ||
                    !key.StartsWith("check-adventure-", StringComparison.Ordinal) ||
                    key.Length == "check-adventure-".Length || CommandLineOptions.Has("-nographics"))
                    throw new InvalidOperationException("requires batch, graphics, -duelProbe -duelFromMenu -duelAdventureProbe -bootBattle 1 and a check-adventure key");

                string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                if (string.IsNullOrWhiteSpace(local)) throw new InvalidOperationException("missing LocalApplicationData");
                string baseDir = Path.GetFullPath(Path.Combine(local, "CheckersBrawl", "Duels"));
                string root = Path.GetFullPath(LocalDuel.Folder(key));
                if (!string.Equals(Path.GetDirectoryName(root), baseDir, StringComparison.OrdinalIgnoreCase) ||
                    !Path.GetFileName(root).StartsWith("match-" + key + "-", StringComparison.Ordinal) ||
                    Directory.Exists(root) || File.Exists(root) || Reparse(baseDir) || Reparse(Path.GetDirectoryName(baseDir)))
                    throw new InvalidOperationException("isolated check root is not a fresh local directory");

                SaveRoot = Path.Combine(root, "saves");
                Debug.Log($"{Prefix} guard=isolated_before_save output={root}");
                return true;
            }
            catch (Exception e)
            {
                Reject("refused_before_save", e.Message);
                return false;
            }
        }

        static bool Reparse(string path) => Directory.Exists(path) &&
            (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;

        public static void Reject(string stage, string reason)
        {
            if (_quitRequested) return;
            // 先撤销资格，再给 Unity 机会关闭 Player；帧末前场景对象 Awake/Start 也不能补装服务。
            _quitRequested = true;
            string line = $"{Prefix} {stage} reason={reason}";
            Debug.LogError(line);
            Application.Quit(GuardExit);
        }
    }
#endif
}
