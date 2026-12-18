using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace CheckersBrawl.Core
{
    /// <summary>
    /// 场景加载与过渡管理器。
    ///
    /// 【架构定位】
    ///   统一管理场景切换：异步加载 + 黑屏淡入淡出过渡 + 场景栈（前进/后退导航）。
    ///   所有场景切换请求都通过本管理器进行，禁止业务代码直接调用 SceneManager.LoadScene。
    ///
    /// 【核心职责】
    ///   1. 异步场景加载（LoadSceneAsync，避免卡顿）
    ///   2. 过渡动画（代码建全屏黑幕 Canvas，不依赖场景摆放）
    ///   3. 场景栈管理（GoBack 返回上一场景）
    ///   4. 加载阶段通知（本地 event + 转发到 EventBus）
    ///
    /// 【使用方式】
    ///   (a) 直接调用: SceneLoader.Instance.ChangeScene("GameScene")（或经 <see cref="Services"/> 取实例）
    ///   (b) 通过 EventBus 解耦（载荷类型编译期受检，频道声明见 <see cref="SceneEvents"/>）:
    ///       EventBus.Publish(SceneEvents.ChangeScene, "GameScene")
    ///       EventBus.Publish(SceneEvents.GoBack)
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SceneLoader : MonoBehaviour
    {
        /// <summary>过渡遮罩的最小步进（秒）：单帧最长只推进 1/30 秒，防止一次卡顿吃完整段淡入淡出。</summary>
        const float MaxFrameStep = 1f / 30f;

        /// <summary>过渡遮罩 Canvas 的 sortingOrder（128，需高于普通 Canvas 层）。</summary>
        const int OverlaySortingOrder = 128;

        [SerializeField] float transitionDuration = 0.4f;

        readonly Stack<string> _sceneStack = new Stack<string>();
        bool _isLoading;
        Canvas _overlayCanvas;
        Image _overlayImage;
        GameObject _loadingBarRoot;
        RectTransform _loadingBarFill;

        /// <summary>全局访问入口。由 Bootstrapper 创建本组件后可用。</summary>
        public static SceneLoader Instance { get; private set; }

        /// <summary>场景栈深度。</summary>
        public int StackDepth => _sceneStack.Count;

        /// <summary>当前过渡时长（秒）。</summary>
        public float TransitionDuration => transitionDuration;

        /// <summary>是否正在加载中。</summary>
        public bool IsLoading => _isLoading;

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                global::CheckersBrawl.Core.Log.Warn("[SceneLoader] 已存在实例，销毁重复对象: " + name);
                Destroy(gameObject);
                return;
            }

            Instance = this;
            CreateOverlay();

            // 订阅 EventBus 的 change_scene / go_back 请求
            EventBus.Subscribe(SceneEvents.ChangeScene, OnChangeSceneRequest);
            EventBus.Subscribe(SceneEvents.GoBack, OnGoBackRequest);
        }

        void OnDestroy()
        {
            EventBus.Unsubscribe(SceneEvents.ChangeScene, OnChangeSceneRequest);
            EventBus.Unsubscribe(SceneEvents.GoBack, OnGoBackRequest);

            if (Instance == this)
                Instance = null;
        }

        /// <summary>
        /// 切换到指定场景（异步加载 + 可选过渡动画）——**前进导航**：把当前场景压入返回栈。
        /// 目标与当前场景同名时视为「原地重载」，不压栈（「再来一局」不堆历史）。
        /// </summary>
        /// <param name="sceneName">目标场景名或路径（必须在 Build Settings 中）。</param>
        /// <param name="transition">是否使用过渡动画，默认 true。</param>
        public void ChangeScene(string sceneName, bool transition = true)
        {
            RequestSceneChange(sceneName, transition, pushCurrent: true);
        }

        /// <summary>
        /// 返回上一个场景：弹栈加载，**不**把当前场景压回栈——
        /// 否则每次「进二级页 → 返回」都会把已离开的场景残留在栈里，栈永不收敛
        /// （审计 代码审计报告 §一.1）。直达战场的空栈回到主菜单；其他空栈仅告警。
        /// </summary>
        public void GoBack()
        {
            if (_sceneStack.Count == 0)
            {
                // 直接试玩不会把 Bootstrapper 压栈，取消或结算仍必须能回家，而且不能把
                // 已结束的棋局挂到主菜单的返回栈。普通启动有真实上一页时始终走原有链。
                if (SceneManager.GetActiveScene().name == SceneNames.Battle &&
                    CommandLineOptions.Has(ToolFlags.BootBattle))
                {
                    RequestSceneChange(SceneNames.MainMenu, transition: true, pushCurrent: false);
                    return;
                }
                global::CheckersBrawl.Core.Log.Warn("[SceneLoader] 场景栈为空，无法返回");
                return;
            }

            string previousScene = _sceneStack.Peek();
            RequestSceneChange(previousScene, true, pushCurrent: false);
        }

        /// <summary>
        /// 前进导航是否把当前场景记为返回点（纯函数，供无头测试钉口径）：
        /// 当前/目标场景名为空（如编辑器未命名测试场景）无从记录，不压；
        /// 目标与当前同名 = 原地重载（「再来一局」），不压——「先弹再压」在首次重开时会误吃栈顶下方的正确历史。
        /// 目标为 <see cref="SceneNames.Bootstrapper"/> 或当前正从 Bootstrapper 出发，也不压：
        /// Bootstrapper 是会话重置点（只负责装配服务后跳走），不是可返回的页面——
        /// 把它压栈，GoBack 会弹回启动场景又被自动跳走，栈永不收敛。
        /// 栈不变式：栈里只存「要返回去的场景」，当前场景不在栈上。
        /// </summary>
        public static bool ShouldRecordReturnPoint(string currentSceneName, string targetSceneName)
        {
            if (string.IsNullOrEmpty(currentSceneName) || string.IsNullOrEmpty(targetSceneName))
                return false;
            if (currentSceneName == SceneNames.Bootstrapper || targetSceneName == SceneNames.Bootstrapper)
                return false;
            return currentSceneName != targetSceneName;
        }

        /// <summary>装配失败不是胜负。返回前页，直接启动无前页时回主菜单，不把失败关卡压回栈。</summary>
        public bool TryLeaveFailedBattle()
        {
            if (_isLoading || SceneManager.GetActiveScene().name != SceneNames.Battle)
                return false;
            while (_sceneStack.Count > 0 && _sceneStack.Peek() == SceneNames.Battle)
                _sceneStack.Pop();
            string destination = _sceneStack.Count > 0 ? _sceneStack.Peek() : SceneNames.MainMenu;
            return RequestSceneChange(destination, true, pushCurrent: false);
        }

        /// <summary>尝试请求切换场景；回调报告是否成功<b>加载</b>目标场景。</summary>
        public bool TryChangeScene(string sceneName, System.Action<bool> onLoaded)
        {
            return RequestSceneChange(sceneName, true, true, onLoaded);
        }

        bool RequestSceneChange(string sceneName, bool transition, bool pushCurrent,
            System.Action<bool> onLoaded = null)
        {
            if (_isLoading)
            {
                global::CheckersBrawl.Core.Log.Warn("[SceneLoader] 正在加载中，忽略请求: " + sceneName);
                return false;
            }

            if (string.IsNullOrEmpty(sceneName))
            {
                global::CheckersBrawl.Core.Log.Error("[SceneLoader] 场景名为空");
                return false;
            }

            if (!Application.CanStreamedLevelBeLoaded(sceneName))
            {
                global::CheckersBrawl.Core.Log.Error("[SceneLoader] 场景不存在或未加入 Build Settings: " + sceneName);
                return false;
            }

            _isLoading = true;

            string source = SceneManager.GetActiveScene().name;
            RaiseSceneLoadStarted(sceneName);
            StartCoroutine(LoadRoutine(sceneName, transition, source, pushCurrent, onLoaded));
            return true;
        }

        /// <summary>清空场景栈。</summary>
        public void ClearStack()
        {
            _sceneStack.Clear();
        }

        /// <summary>设置过渡动画时长（秒），负值夹到 0。</summary>
        public void SetTransitionDuration(float duration)
        {
            transitionDuration = Mathf.Max(duration, 0f);
        }

        // ------------------------------------------------------------------
        // 内部实现
        // ------------------------------------------------------------------

        /// <summary>代码创建全屏遮罩 Canvas（参照 LightGive TransitionManager 的 CreateCanvas/CreateImage 写法）。</summary>
        void CreateOverlay()
        {
            var canvasGo = new GameObject("SceneLoaderOverlay", typeof(Canvas), typeof(GraphicRaycaster));
            canvasGo.transform.SetParent(transform, false);

            _overlayCanvas = canvasGo.GetComponent<Canvas>();
            _overlayCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _overlayCanvas.sortingOrder = OverlaySortingOrder;

            // 大场景（尤其 WebGL 的 Battle）加载时黑屏会持续数秒，必须给进度反馈。
            // 960×540 参考分辨率与游戏内像素画布同档，2× 显示时条体也保持整数像素观感。
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(960f, 540f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            var imageGo = new GameObject("FadeImage", typeof(Image));
            imageGo.transform.SetParent(canvasGo.transform, false);

            _overlayImage = imageGo.GetComponent<Image>();
            _overlayImage.color = new Color(0f, 0f, 0f, 0f); // 初始透明
            _overlayImage.raycastTarget = false;

            var rect = _overlayImage.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            rect.localPosition = Vector3.zero;
            rect.localScale = Vector3.one;

            CreateLoadingBar(canvasGo.transform);
        }

        /// <summary>转场遮罩上的加载条：金色外框 + 深色槽 + 金色填充，按异步加载进度从左往右长。</summary>
        void CreateLoadingBar(Transform parent)
        {
            var rootGo = new GameObject("LoadingBar", typeof(Image));
            rootGo.transform.SetParent(parent, false);
            var rootRect = rootGo.GetComponent<RectTransform>();
            rootRect.anchorMin = new Vector2(0.5f, 0.5f);
            rootRect.anchorMax = new Vector2(0.5f, 0.5f);
            rootRect.pivot = new Vector2(0.5f, 0.5f);
            rootRect.sizeDelta = new Vector2(320f, 20f);
            rootRect.anchoredPosition = Vector2.zero;
            var frame = rootGo.GetComponent<Image>();
            frame.color = new Color(0.91f, 0.76f, 0.35f, 0.85f);
            frame.raycastTarget = false;
            _loadingBarRoot = rootGo;

            var backGo = new GameObject("Back", typeof(Image));
            backGo.transform.SetParent(rootGo.transform, false);
            var backRect = backGo.GetComponent<RectTransform>();
            backRect.anchorMin = Vector2.zero;
            backRect.anchorMax = Vector2.one;
            backRect.offsetMin = new Vector2(4f, 4f);
            backRect.offsetMax = new Vector2(-4f, -4f);
            var back = backGo.GetComponent<Image>();
            back.color = new Color(0.05f, 0.06f, 0.08f, 0.98f);
            back.raycastTarget = false;

            var fillGo = new GameObject("Fill", typeof(Image));
            fillGo.transform.SetParent(backGo.transform, false);
            var fillRect = fillGo.GetComponent<RectTransform>();
            fillRect.anchorMin = new Vector2(0f, 0f);
            fillRect.anchorMax = new Vector2(0f, 1f);
            fillRect.offsetMin = Vector2.zero;
            fillRect.offsetMax = Vector2.zero;
            var fill = fillGo.GetComponent<Image>();
            fill.color = new Color(1f, 0.86f, 0.45f, 1f);
            fill.raycastTarget = false;
            _loadingBarFill = fillRect;

            _loadingBarRoot.SetActive(false);
        }

        void ShowLoadingBar(bool visible)
        {
            if (_loadingBarRoot != null)
                _loadingBarRoot.SetActive(visible);
        }

        void SetLoadingProgress(float progress)
        {
            if (_loadingBarFill != null)
                _loadingBarFill.anchorMax = new Vector2(Mathf.Clamp01(progress), 1f);
        }

        static void NotifyLoadResult(System.Action<bool> onLoaded, bool success)
        {
            try { onLoaded?.Invoke(success); }
            catch (System.Exception error) { Debug.LogException(error); }
        }

        IEnumerator LoadRoutine(string sceneName, bool transition, string source, bool pushCurrent,
            System.Action<bool> onLoaded)
        {
            // 1. 淡出至全黑，随后显示加载条（黑屏本身不再是无反馈的等待）
            if (transition)
            {
                yield return FadeRoutine(0f, 1f);
                SetLoadingProgress(0f);
                ShowLoadingBar(true);
            }

            // 2. 异步加载（allowSceneActivation 默认 true，不需要门控）
            AsyncOperation operation = null;
            try
            {
                operation = SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Single);
            }
            catch (System.Exception error)
            {
                Debug.LogException(error);
            }
            if (operation == null)
            {
                NotifyLoadResult(onLoaded, false);
                ShowLoadingBar(false);
                global::CheckersBrawl.Core.Log.Error("[SceneLoader] 场景加载失败: " + sceneName);
                if (transition)
                    yield return FadeRoutine(1f, 0f);
                _isLoading = false;
                yield break;
            }

            // allowSceneActivation=true 时 progress 在 0.9 封顶，映射回 0–1 才不会永远差一截。
            while (!operation.isDone)
            {
                SetLoadingProgress(operation.progress / 0.9f);
                yield return null;
            }

            SetLoadingProgress(1f);
            ShowLoadingBar(false);

            // 加载完成后再提交历史，拒绝和失败的请求保持原栈。
            if (sceneName == SceneNames.Bootstrapper)
                _sceneStack.Clear();
            else if (pushCurrent && ShouldRecordReturnPoint(source, sceneName))
                _sceneStack.Push(source);
            else if (!pushCurrent && _sceneStack.Count > 0 && _sceneStack.Peek() == sceneName)
                _sceneStack.Pop();

            NotifyLoadResult(onLoaded, true);
            RaiseSceneLoadCompleted(sceneName);

            // 3. 淡入并收尾
            if (transition)
                yield return FadeRoutine(1f, 0f);

            _isLoading = false;
            RaiseSceneTransitionFinished(sceneName);
        }

        /// <summary>
        /// 淡入淡出。两个要点（参照 mygamedevtools LoadingFader）：
        /// 用 unscaledDeltaTime（暂停时也能推进）、每帧步进夹到 MaxFrameStep（防长帧吃完整段），
        /// 收尾显式置终值而非依赖最后一次插值。
        /// </summary>
        IEnumerator FadeRoutine(float fromAlpha, float toAlpha)
        {
            SetOverlayAlpha(fromAlpha);
            _overlayImage.raycastTarget = true; // 过渡期间挡住输入

            float duration = Mathf.Max(transitionDuration, 0f);
            if (duration > 0f)
            {
                float elapsed = 0f;
                while (elapsed < duration)
                {
                    elapsed += Mathf.Min(Time.unscaledDeltaTime, MaxFrameStep);
                    float t = Mathf.Clamp01(elapsed / duration);
                    SetOverlayAlpha(Mathf.Lerp(fromAlpha, toAlpha, t));
                    yield return null;
                }
            }

            SetOverlayAlpha(toAlpha);
            _overlayImage.raycastTarget = toAlpha > 0f;
        }

        void SetOverlayAlpha(float alpha)
        {
            if (_overlayImage == null)
                return;

            var color = _overlayImage.color;
            color.r = 0f;
            color.g = 0f;
            color.b = 0f;
            color.a = alpha;
            _overlayImage.color = color;
        }

        void RaiseSceneLoadStarted(string sceneName)
        {
            EventBus.Publish(SceneEvents.SceneLoadStarted, sceneName);
        }

        void RaiseSceneLoadCompleted(string sceneName)
        {
            EventBus.Publish(SceneEvents.SceneLoadCompleted, sceneName);
        }

        void RaiseSceneTransitionFinished(string sceneName)
        {
            EventBus.Publish(SceneEvents.SceneTransitionFinished, sceneName);
        }

        // ------------------------------------------------------------------
        // EventBus 请求处理
        // ------------------------------------------------------------------

        /// <summary>
        /// 处理 <c>change_scene</c>：载荷是目标场景名。
        /// 空名直接忽略（不改现状、不报错——发起方可能在场景卸载竞态里发了空值）。
        /// </summary>
        void OnChangeSceneRequest(string sceneName)
        {
            if (string.IsNullOrEmpty(sceneName))
                return;

            ChangeScene(sceneName, true);
        }

        void OnGoBackRequest()
        {
            GoBack();
        }
    }
}
