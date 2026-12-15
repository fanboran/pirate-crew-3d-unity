using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace CheckersBrawl.UI
{
    /// <summary>
    /// 整屏纵排栈的落位执行件：把 <see cref="ScreenStackRules"/> 的解写到各块节点上。
    /// 挂在栈根上（画布，或清单窗这类自带整屏根的面板）。
    ///
    /// 【运行期】挂在栈根、不入 Prefab——由各屏控制器的 Awake 调 <see cref="Ensure"/>，与
    /// <see cref="UiModalStack"/> 同一手法。每帧只比对画布宽高与各文字块的文案引用，变了才重解重写；
    /// 文字盒被画布夹窄折成多行时，块跟着长高再解一次，不压到下一块。
    ///
    /// 【烘焙期】<see cref="UiScreenBuilder"/> 建完节点后调 <see cref="Arrange"/>，按设计高摆一次——
    /// 编辑态预览与运行期读的是同一张表（<see cref="ScreenStacks"/>）。
    ///
    /// 【写什么】只写纵向：各块的纵锚统一成顶锚，落点 = 顶边距画布顶；弹性块另写高（列表窗随画布伸缩）；
    /// 块宽超过画布时夹到「画布宽 − 两侧边距」。横向锚点、兄弟序、内容一概不动。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ScreenStackLayout : MonoBehaviour
    {
        [SerializeField] ScreenStackId id;
        [Tooltip("块所在节点（栈根的直接子节点按名对应声明里的块）。")]
        [SerializeField] RectTransform blocksRoot;

        readonly List<RectTransform> _blocks = new List<RectTransform>();
        readonly List<TextMeshProUGUI> _texts = new List<TextMeshProUGUI>();
        readonly List<string> _lastTexts = new List<string>();
        int[] _heights = new int[0];
        int[] _tops = new int[0];
        int[] _gaps = new int[0];

        /// <summary>画布（量宽高用）；栈根是画布自己时同一节点。</summary>
        RectTransform _viewport;
        int _lastWidth = int.MinValue;
        int _lastHeight = int.MinValue;
        bool _bound;
        int _listRows;

        public void SetListRows(int rows)
        {
            _listRows = Mathf.Max(ScreenStackRules.ListMinRows, rows);
            ApplyNow();
        }

        /// <summary>
        /// 给栈根挂落位件并立刻按当前画布落一次位（重复调用安全）。<paramref name="root"/> 上的直接子节点
        /// 按名对应 <see cref="ScreenStacks.For"/> 里声明的块。
        /// </summary>
        public static ScreenStackLayout Ensure(RectTransform root, ScreenStackId stackId)
        {
            if (root == null)
                return null;

            if (!root.gameObject.TryGetComponent(out ScreenStackLayout layout))
                layout = root.gameObject.AddComponent<ScreenStackLayout>();

            layout.id = stackId;
            layout.blocksRoot = root;
            layout.Bind();
            layout.ApplyNow();
            return layout;
        }

        /// <summary>
        /// 按给定画布尺寸落一次位（不挂组件）——烘焙期摆设计高预览用；运行期落位走 <see cref="Ensure"/>。
        /// <paramref name="measureText"/> = 是否按文字实际折行量高（烘焙期文字还没填，取声明高）。
        /// </summary>
        public static void Arrange(RectTransform root, ScreenStackId stackId, int viewportWidth, int viewportHeight,
            bool measureText)
        {
            if (root == null)
                return;

            ScreenStack stack = ScreenStacks.For(stackId);
            var blocks = new List<RectTransform>();
            var texts = new List<TextMeshProUGUI>();
            Resolve(stack, root, blocks, texts);

            Layout(stack, blocks, texts, viewportWidth, viewportHeight,
                new int[blocks.Count], new int[blocks.Count], new int[blocks.Count + 1], measureText);
        }

        void Awake()
        {
            // AddComponent 当场触发：此时字段还没由 Ensure 填上，等 Ensure 来绑。
            if (!_bound && blocksRoot != null)
            {
                Bind();
                ApplyNow();
            }
        }

        void OnEnable()
        {
            if (_bound)
                ApplyNow();   // 关着的时候画布可能变过（清单窗关着切了分辨率）
        }

        void LateUpdate()
        {
            if (!_bound || _viewport == null)
                return;

            int width = Mathf.RoundToInt(_viewport.rect.width);
            int height = Mathf.RoundToInt(_viewport.rect.height);
            if (width == _lastWidth && height == _lastHeight && !TextChanged())
                return;

            Apply(width, height);
        }

        void Bind()
        {
            ScreenStack stack = ScreenStacks.For(id);
            _blocks.Clear();
            _texts.Clear();
            _lastTexts.Clear();
            Resolve(stack, blocksRoot, _blocks, _texts);
            for (int i = 0; i < _texts.Count; i++)
                _lastTexts.Add(null);

            int count = stack.Blocks.Count;
            if (_heights.Length != count)
            {
                _heights = new int[count];
                _tops = new int[count];
                _gaps = new int[count + 1];
            }

            _viewport = blocksRoot != null
                ? blocksRoot.GetComponentInParent<Canvas>(true)?.rootCanvas.transform as RectTransform
                : null;
            _lastWidth = int.MinValue;
            _lastHeight = int.MinValue;
            _bound = true;
        }

        public void ApplyNow()
        {
            if (!_bound || _viewport == null)
                return;

            int height = Mathf.RoundToInt(_viewport.rect.height);
            if (height <= 0f)
                return;   // 画布尺寸还没就绪：留给 LateUpdate

            Apply(Mathf.RoundToInt(_viewport.rect.width), height);
        }

        bool TextChanged()
        {
            for (int i = 0; i < _texts.Count; i++)
            {
                if (_texts[i] != null && !ReferenceEquals(_texts[i].text, _lastTexts[i]))
                    return true;
            }

            return false;
        }

        void Apply(int viewportWidth, int viewportHeight)
        {
            ScreenStack stack = ScreenStacks.For(id);
            Layout(stack, _blocks, _texts, viewportWidth, viewportHeight, _heights, _tops, _gaps, measureText: true, listRows: _listRows);

            for (int i = 0; i < _texts.Count; i++)
                _lastTexts[i] = _texts[i] != null ? _texts[i].text : null;

            _lastWidth = viewportWidth;
            _lastHeight = viewportHeight;
        }

        /// <summary>按声明把块节点与节点上的文字找齐；缺节点记错误——名对不上要在第一次落位就暴露。</summary>
        static void Resolve(ScreenStack stack, RectTransform root, List<RectTransform> blocks,
            List<TextMeshProUGUI> texts)
        {
            for (int i = 0; i < stack.Blocks.Count; i++)
            {
                string name = stack.Blocks[i].Name;
                RectTransform rect = root.Find(name) as RectTransform;
                if (rect == null)
                    global::CheckersBrawl.Core.Log.Error("[ScreenStackLayout] " + root.name + " 下找不到节点 " + name
                        + "——块名与 " + nameof(ScreenStacks) + " 里的声明对不上");

                blocks.Add(rect);
                texts.Add(rect != null ? rect.GetComponent<TextMeshProUGUI>() : null);
            }
        }

        /// <summary>求解并写到节点上。缓冲数组由调用方给（运行期复用，不逐次分配）。</summary>
        static void Layout(ScreenStack stack, List<RectTransform> blocks, List<TextMeshProUGUI> texts,
            int viewportWidth, int viewportHeight, int[] heights, int[] tops, int[] gaps, bool measureText, int listRows = 0)
        {
            int count = stack.Blocks.Count;
            int maxWidth = viewportWidth - 2 * ScreenStackRules.EdgeCompact;

            for (int i = 0; i < count; i++)
            {
                ScreenStack.Block block = stack.Blocks[i];
                RectTransform rect = blocks[i];
                heights[i] = block.IsFlex && listRows > 0
                    ? Mathf.Min(block.Height, ScreenStackRules.ListMinPanelHeight(listRows))
                    : block.Height;
                if (rect == null)
                    continue;

                // 块比画布宽 → 夹到画布内（文字在画布里折行）；先夹宽再量高。画布变宽后还原自然宽。
                if (block.Width > 0 && maxWidth > 0)
                {
                    int width = Mathf.Min(block.Width, maxWidth);
                    if (Mathf.RoundToInt(rect.sizeDelta.x) != width)
                        rect.sizeDelta = new Vector2(width, rect.sizeDelta.y);
                }

                if (measureText && texts[i] != null)
                {
                    heights[i] = ScreenStackRules.WrappedHeight(block.Height, texts[i].preferredHeight,
                        LineHeight(texts[i]));
                }
            }

            ScreenStackRules.Solve(stack, viewportHeight, heights, tops, gaps);

            for (int i = 0; i < count; i++)
            {
                RectTransform rect = blocks[i];
                if (rect == null)
                    continue;

                // 纵向统一顶锚：落点只跟「顶边距画布顶」走，画布变高变矮都不漂。
                rect.anchorMin = new Vector2(rect.anchorMin.x, 1f);
                rect.anchorMax = new Vector2(rect.anchorMax.x, 1f);
                rect.pivot = new Vector2(rect.pivot.x, 1f);

                Vector2 position = rect.anchoredPosition;
                position.y = -tops[i];
                rect.anchoredPosition = position;

                if (stack.Blocks[i].IsFlex)
                {
                    Vector2 size = rect.sizeDelta;
                    size.y = heights[i];
                    rect.sizeDelta = size;
                }
            }
        }

        /// <summary>文字一行的行高（字体原生行高按显示档折算；与窗体内容顶的量法同口径）。</summary>
        static float LineHeight(TextMeshProUGUI text)
        {
            TMP_FontAsset font = text != null ? text.font : null;
            if (font == null || font.faceInfo.pointSize <= 0f)
                return 0f;

            return font.faceInfo.lineHeight * (text.fontSize / font.faceInfo.pointSize);
        }
    }
}
