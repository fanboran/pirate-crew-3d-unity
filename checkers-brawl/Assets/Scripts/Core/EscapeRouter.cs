using System.Collections.Generic;
using UnityEngine;

namespace CheckersBrawl.Core
{
    /// <summary>
    /// 全工程唯一的 Esc 采样与仲裁入口。
    ///
    /// 【为什么需要它】Esc 的动作按上下文不同（菜单关浮层、战斗逐层退、调试场回主菜单），
    /// 但"谁读这个键、谁先处理"必须只有一个答案。各处自行 <c>Input.GetKeyDown(Escape)</c>
    /// 会带来两个后果：新场景漏接（按了没反应）与同一次按键被多处消费（弹两层栈）。
    /// 本路由每帧只读一次 Esc，按注册优先级依次询问 handler，第一个返回 true 即止。
    ///
    /// 【handler 优先级】数值大的先问；同值按注册先后。现役：
    ///   · Aseprite 菜单演示 300（最上层弹层）
    ///   · <c>UiModalStack</c> 200（菜单场景模态浮层）
    ///   · 菜单返回层 150（选关 / 单位管理的返回）
    ///   · <c>BattleInteractionController</c> 100（战斗 Esc 矩阵）
    ///   · 场景自带出口 50（CharCamDebug / AssetInspect）
    ///   · <see cref="DebugSceneExit"/> 0（开发构建的调试场兜底：非外壳场景回主菜单）
    ///
    /// 【生命周期】挂在服务宿主（DontDestroyOnLoad）上；场景对象在 OnEnable/OnDisable
    /// 成对注册/注销。关闭 Domain Reload 时静态列表跨播放存活，由唯一入口
    /// <see cref="GameEntryPoint"/> 在 ResetStatics 阶段清空。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class EscapeRouter : MonoBehaviour
    {
        readonly struct Registration
        {
            public readonly IEscapeHandler Handler;
            public readonly long Sequence;

            public Registration(IEscapeHandler handler, long sequence)
            {
                Handler = handler;
                Sequence = sequence;
            }
        }

        static readonly List<Registration> _handlers = new List<Registration>(8);
        static readonly List<IEscapeHandler> _dispatch = new List<IEscapeHandler>(8);
        static long _sequence;
        static EscapeRouter _instance;

        /// <summary>路由是否已安装（由 <see cref="Bootstrapper.EnsureInstalled"/> 统一装配）。</summary>
        public static bool Installed => _instance != null;

        /// <summary>注册一个 Esc 处理层；同一对象重复注册忽略。</summary>
        public static void Register(IEscapeHandler handler)
        {
            if (handler == null)
                return;

            for (int i = 0; i < _handlers.Count; i++)
            {
                if (ReferenceEquals(_handlers[i].Handler, handler))
                    return;
            }

            _handlers.Add(new Registration(handler, ++_sequence));
            _handlers.Sort(Compare);
        }

        /// <summary>注销处理层（场景对象 OnDisable 必须成对调用）。</summary>
        public static void Unregister(IEscapeHandler handler)
        {
            if (handler == null)
                return;

            for (int i = 0; i < _handlers.Count; i++)
            {
                if (!ReferenceEquals(_handlers[i].Handler, handler))
                    continue;

                _handlers.RemoveAt(i);
                return;
            }
        }

        static int Compare(Registration a, Registration b)
        {
            int byPriority = b.Handler.EscapePriority.CompareTo(a.Handler.EscapePriority);
            return byPriority != 0 ? byPriority : a.Sequence.CompareTo(b.Sequence);
        }

        void Awake()
        {
            if (_instance != null && _instance != this)
            {
                // 只销毁重复组件，不销毁宿主对象（宿主上还挂着 SceneLoader / SaveManager）。
                Destroy(this);
                return;
            }

            _instance = this;
        }

        void OnDestroy()
        {
            if (_instance == this)
                _instance = null;
        }

        void Update()
        {
            if (!Input.GetKeyDown(KeyCode.Escape))
                return;

            // 快照后再分发：handler 在处理中增删注册不会破坏本轮遍历。
            _dispatch.Clear();
            for (int i = 0; i < _handlers.Count; i++)
                _dispatch.Add(_handlers[i].Handler);

            for (int i = 0; i < _dispatch.Count; i++)
            {
                IEscapeHandler handler = _dispatch[i];
                // 漏注销的 Unity 对象会在场景卸载后留成 fake-null；跳过，避免调到已销毁的组件。
                if (handler is Object unityObject && unityObject == null)
                    continue;
                if (handler.HandleEscape())
                    return;
            }
        }

        /// <summary>清空跨播放残留的静态注册表（关闭 Domain Reload 时必需）。</summary>
        [GameBootstrap(GameBootstrapPhase.ResetStatics, order: 5)]
        internal static void ResetStatics()
        {
            _handlers.Clear();
            _dispatch.Clear();
            _sequence = 0;
        }
    }

    /// <summary>Esc 处理层：按 <see cref="EscapePriority"/> 排序，返回 true 表示已消费本次按键。</summary>
    public interface IEscapeHandler
    {
        /// <summary>优先级：数值大的先处理（同值按注册先后）。</summary>
        int EscapePriority { get; }

        /// <summary>处理一次 Esc；返回 true = 本次按键到此为止。</summary>
        bool HandleEscape();
    }
}
