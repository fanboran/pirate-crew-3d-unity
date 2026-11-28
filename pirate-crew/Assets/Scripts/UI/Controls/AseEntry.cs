using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PirateCrew.UI.Controls
{
    /// <summary>
    /// Aseprite <c>ui::Entry</c>（<c>external/aseprite-ref/src/ui/entry.cpp</c> +
    /// <c>entry.h</c>）**编辑路径的逐函数移植**，替代「TMP_InputField 自带编辑语义」
    /// 那套近似实现（<see cref="AseWidgetKit.SunkenEntry"/> 曾经件）。
    ///
    /// 【权威源】
    ///   · <c>entry.h:24-154</c>（Range / 状态字段 m_caret·m_scroll·m_select·m_hidden·
    ///     m_state·m_readonly·m_recent_focused·m_lock_selection·m_persist_selection /
    ///     CharBox / 虚函数面）
    ///   · <c>entry.cpp:46-49</c>（is_word_char）
    ///   · <c>entry.cpp:109-224</c>（showCaret/hideCaret/lastCaretPos/setCaretPos/
    ///     setCaretToEnd/selectText/selectAllText/deselectText/selectedText/selectedRange/
    ///     setSuffix/getSuffix）
    ///   · <c>entry.cpp:272-452</c>（onProcessMessage：timer/focus enter·leave/key down/
    ///     mouse down·move·up/double click/enter·leave）
    ///   · <c>entry.cpp:528-578</c>（onChange / onGetEntryTextBounds / getCaretFromMouse）
    ///   · <c>entry.cpp:580-792</c>（onExecuteCmd 全部 Cmd 分支）
    ///   · <c>entry.cpp:794-942</c>（forwardWord/backwardWord/wordRange/isPosInSelection/
    ///     recalcCharBoxes/deleteRange）
    ///   · <c>entry.cpp:944-958</c>（startTimer/stopTimer：500ms 光标闪烁）
    ///   · <c>textcmd.cpp:21-99</c>（cmdFromKeyMessage 键位→命令映射）
    ///   · <c>skin_theme.cpp:1299-1315</c>（getCaretSize：位图字光标 w=2·guiscale、
    ///     h=textHeight+2·guiscale）
    ///   · <c>skin_theme.cpp:1357-1549</c>（paintEntry/drawEntryText/DrawEntryTextDelegate：
    ///     sunken 底件 / 文本 / 选区底色 / 光标）
    ///   · <c>skin_theme.cpp:1915-1923</c>（drawEntryCaret）
    ///   · <c>theme.xml:1059-1063</c>（style textedit：textbox_face 底、selected 选区、
    ///     textbox_text/selected_text 两色）
    ///
    /// 【为什么不走 TMP_InputField】TMP 自带 caret/clipboard/selection 语义，与源的三条
    /// 核心口径都对不上：①源的字符盒 m_boxes 是**单一几何源**，光标 x、选区范围、鼠标命中
    /// 三路同取它（entry.cpp:263-270/543-578/903-931）；②源的 setText/executeCmd 状态机
    /// 是显式 caret/select/scroll 三整数（entry.cpp:580-792），不发 TMP 的 onValueChanged；
    /// ③源的选区绘制逐字符换 fg/bg（skin_theme.cpp:1412-1446）。故本控件**自建全部编辑
    /// 语义**，显示只用只读 TMP 标签 + 自绘选区/光标 quad。
    ///
    /// 【对外契约】<see cref="AseWidgetKit.SunkenEntry"/> 仍需返回 <c>TMP_InputField</c>
    /// （调用方 AseDialogLoader 注册 id、DebugMenuHost 读写 <c>.text</c>）。该件在根上以
    /// **禁用态**挂一个 <c>TMP_InputField</c> 纯作外向文本模型：程序写 <c>.text</c> 经
    /// onValueChanged/轮询被本控件收养；本控件编辑后回写 <c>.text</c>。参数映射与偏差
    /// 见 <see cref="AseWidgetKit.SunkenEntry"/> 注释与交付报告。
    ///
    /// 【登记偏差】①IME/中文候选窗/dead-key 不在源范围（Aseprite 英文键盘），
    /// <c>setTextInput</c>/dead-key 支路未移植；②源的空闲计时器全员共享（entry.cpp:44），
    /// 本控件每实例独立，闪烁相位不共享；③右键 <c>showEditPopupMenu</c>（Cut/Copy/Paste
    /// 菜单，textcmd.cpp:108-144）未移植，仅置 m_lock_selection。
    /// </summary>
    [RequireComponent(typeof(RectTransform))]
    public partial class AseEntry : MonoBehaviour,
        IPointerDownHandler, IPointerUpHandler,
        IBeginDragHandler, IDragHandler, IEndDragHandler,
        IPointerEnterHandler, IPointerExitHandler,
        ISelectHandler, IDeselectHandler
    {
        // ------------------------------------------------------------------
        // 源数值常量
        // ------------------------------------------------------------------

        /// <summary>光标宽 = getCaretSize().w = 2·guiscale（skin_theme.cpp:1312）。</summary>
        public const int CaretWidthPx = 2;

        /// <summary>光标闪烁周期 500ms（entry.cpp:948 Timer(500, this)）。</summary>
        public const float CaretBlinkSeconds = 0.5f;

        /// <summary>entry.cpp:41 kMaxWidthHintForEntry 的替身（本端布局由装载器算，仅备查）。</summary>
        public const int MaxWidthHintForEntry = 400;

        // 颜色：theme.xml 实值（skin_theme.cpp paintEntry/DrawEntryTextDelegate 取色处）
        static readonly Color32 ColText = PixelSkin.Theme.Text;                 // textbox_text  #c0c0c0
        static readonly Color32 ColSelected = PixelSkin.Theme.Selected;         // selected      #e1b85f
        static readonly Color32 ColSelectedText = PixelSkin.Theme.SelectedText; // selected_text #41444a
        /// <summary>entry_suffix theme.xml:48 #c6c6c6（源 colors.entrySuffix()，skin_theme.cpp:1427）。</summary>
        static readonly Color32 ColSuffix = new Color32(0xC6, 0xC6, 0xC6, 0xFF);

        // ------------------------------------------------------------------
        // 源 entry.h:123-151 的状态字段
        // ------------------------------------------------------------------

        /// <summary>源 <c>Entry::Range</c>（entry.h:25-32）。</summary>
        public struct EntryRange
        {
            public int from;
            public int to;
            public EntryRange(int from, int to) { this.from = from; this.to = to; }
            public bool IsEmpty => from < 0;
            public int Size => to - from;
            public void Reset() { from = to = -1; }
        }

        /// <summary>源 <c>Entry::CharBox</c>（entry.h:123-129）：单字符盒
        /// （from/to = 文本下标，x/width = 文本坐标系像素）。</summary>
        struct CharBox
        {
            public int codepoint;
            public int from;
            public int to;
            public float x;
            public float width;
        }

        readonly List<CharBox> _boxes = new List<CharBox>();

        [SerializeField] int _maxsize = 6;
        [SerializeField] int _caret;
        [SerializeField] int _scroll;
        [SerializeField] int _select;
        bool _hidden;                // m_hidden
        bool _state;                 // m_state：光标当前是否可见（闪烁）
        bool _readonly;              // m_readonly
        bool _recentFocused;         // m_recent_focused
        bool _lockSelection;         // m_lock_selection
        bool _persistSelection;      // m_persist_selection
        bool _translateDeadKeys = true; // m_translate_dead_keys（IME 未移植）
        EntryRange _selectingWords;  // m_selecting_words（双击选词拖动续选）
        string _suffix;              // m_suffix
        string _text = string.Empty;
        string _placeholder = string.Empty;

        /// <summary>源 m_scale（默认 1,1）。本端布局 1:1，保留面供直接换算（entry.cpp:157/558）。</summary>
        public Vector2 Scale { get; set; } = Vector2.one;

        /// <summary>源 <c>obs::signal&lt;void()&gt; Change</c>（entry.h:81）：文本被编辑路径改动时发。</summary>
        public event Action Change;

        // ------------------------------------------------------------------
        // 视觉件（自建：sunken 底 + 文本区 + 选区 quad + 暗色选区字 + 光标 quad）
        // ------------------------------------------------------------------

        RectTransform _textArea;
        Image _face;
        Image _selection;            // 选区高亮 quad（cols.selected()）
        TextMeshProUGUI _lightLabel; // 常态字（cols.text()）
        RectTransform _darkClip;     // 选区裁剪框（RectMask2D）
        TextMeshProUGUI _darkLabel;  // 选区字（cols.selectedText()），被 _darkClip 裁到选区范围
        Image _caretQuad;            // 光标 quad
        TextMeshProUGUI _suffixLabel;
        bool _resolved;

        float _blinkTimer;

        // 鼠标交互
        bool _dragging;
        bool _imeOnByThis;   // 本件曾申领全局 IME On（全局静态状态，多实例并存时只有申领者负责还原）

        // 外向文本模型（禁用态 TMP_InputField）
        TMP_InputField _field;
        bool _syncingField;

        int _fontSize = UiSkin.Font.Tiny;

        // ------------------------------------------------------------------
        // 源 entry.h:39-78 公共面
        // ------------------------------------------------------------------

        public bool IsReadOnly => _readonly;
        public void SetReadOnly(bool state) { _readonly = state; }

        /// <summary>源 <c>caretPos()</c>。</summary>
        public int CaretPos => _caret;

        /// <summary>源 <c>isCaretVisible()</c>（entry.h:51）：!m_hidden &amp;&amp; m_state。</summary>
        public bool IsCaretVisible => !_hidden && _state;

        /// <summary>源 <c>text()/setText()</c>。setText 不触发 <see cref="Change"/>（源同）。</summary>
        public string Text
        {
            get => _text;
            set => SetText(value);
        }

        public void SetMaxTextLength(int maxsize) { _maxsize = Mathf.Max(0, maxsize); }

        public void SetSuffix(string suffix)
        {
            _suffix = suffix;
            if (_suffixLabel != null)
            {
                _suffixLabel.SetText(suffix ?? string.Empty);
                _suffixLabel.gameObject.SetActive(!string.IsNullOrEmpty(suffix));
            }
        }

        public string GetSuffix() => string.IsNullOrEmpty(_suffix) ? string.Empty : _suffix;

        public void SetTranslateDeadKeys(bool state) { _translateDeadKeys = state; }

        /// <summary>源 <c>m_translate_dead_keys</c>（entry.h:144）；IME 未移植，仅保留状态面。</summary>
        public bool TranslateDeadKeys => _translateDeadKeys;

        public void SetPlaceholder(string placeholder) { _placeholder = placeholder ?? string.Empty; Refresh(); }
        public string Placeholder => _placeholder;

        /// <summary>源 <c>setPersistSelection</c>（entry.h:61）。</summary>
        public void SetPersistSelection(bool state) { _persistSelection = state; }

        // ==================================================================
        // 装配
        // ==================================================================

        /// <summary>
        /// 在**本组件所在根**下建齐视觉件并绑定外向文本模型。
        /// 根上须已有 <see cref="Image"/>（sunken 底，raycastTarget）——由
        /// <see cref="AseWidgetKit.SunkenEntry"/> 保证。
        /// </summary>
        public void Build(TMP_InputField model, string initialText, string suffix, int maxsize)
        {
            _field = model;
            _maxsize = maxsize;
            _suffix = suffix;
            _text = initialText ?? string.Empty;
            // 源 ctor（entry.cpp:54-56）：m_caret/m_scroll/m_select 初始 0
            _caret = 0;
            _scroll = 0;
            _select = 0;
            _selectingWords = new EntryRange(-1, -1);

            RectTransform root = (RectTransform)transform;
            _face = GetComponent<Image>();

            // 文本区：源 getEntryTextBounds = clientBounds 内缩 border（左右 4 / 上下 1，
            // 与旧 SunkenEntry 的 textarea 盒一致；即 theme textedit border=2 + 内衬）。
            _textArea = UiKit.CreateRect("TextArea", root);
            _textArea.anchorMin = Vector2.zero;
            _textArea.anchorMax = Vector2.one;
            _textArea.pivot = new Vector2(0.5f, 0.5f);
            _textArea.offsetMin = new Vector2(4f, 1f);
            _textArea.offsetMax = new Vector2(string.IsNullOrEmpty(suffix) ? -4f : -16f, -1f);
            _textArea.gameObject.AddComponent<RectMask2D>();   // 源 drawEntryText 的 IntersectClip(bounds)

            _selection = CreateQuad("Selection", _textArea, ColSelected);
            _lightLabel = CreateLabel("Text", _textArea, ColText);

            _darkClip = UiKit.CreateRect("SelectionClip", _textArea);
            _darkClip.gameObject.AddComponent<RectMask2D>();
            _darkLabel = CreateLabel("TextDark", _darkClip, ColSelectedText);

            _caretQuad = CreateQuad("Caret", _textArea, ColText);

            if (!string.IsNullOrEmpty(suffix))
            {
                // 后缀（源 colors.entrySuffix() 色；旧实现错用了 status_bar_text，这里改回
                // theme.xml:48 的 entry_suffix #c6c6c6）。锚右缘——源是紧接正文追加，
                // 本端沿用既有右锚语义（公共观感不变）。
                _suffixLabel = AseText.PlaceLabel(root, suffix, _fontSize,
                    ColSuffix, 0f, 2f, 10f);
                RectTransform sr = _suffixLabel.rectTransform;
                sr.anchorMin = sr.anchorMax = sr.pivot = new Vector2(1f, 1f);
                sr.anchoredPosition = new Vector2(-3f, -2f);
                _suffixLabel.raycastTarget = false;
            }

            // 外向模型：订阅 onValueChanged（程序写 .text 立即收养），Build 后再写初值。
            if (_field != null)
                _field.onValueChanged.AddListener(AdoptExternalText);
            SetText(_text);

            _resolved = true;
            Refresh();
        }

        static Image CreateQuad(string name, Transform parent, Color32 color)
        {
            Image img = UiKit.CreateRect(name, parent).gameObject.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        TextMeshProUGUI CreateLabel(string name, Transform parent, Color32 color)
        {
            RectTransform rect = UiKit.CreateRect(name, parent);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            var label = rect.gameObject.AddComponent<TextMeshProUGUI>();
            TMP_FontAsset font = UiKit.ResolvePixelFont(_fontSize, AseText.HandFont);
            if (font != null)
                label.font = font;
            label.fontSize = _fontSize;
            label.fontStyle = FontStyles.Normal;          // 位图字禁伪粗
            label.enableWordWrapping = false;             // 源单行
            label.overflowMode = TextOverflowModes.Overflow;
            // 源 SkinTheme::drawText 整数居中口径：本端文本区按左对齐 + 垂直 Middle 摆放，
            // 具体 x 由 m_boxes 决定（选区/光标同取它）。
            label.alignment = TextAlignmentOptions.Left;
            label.margin = Vector4.zero;
            label.richText = false;                       // 选区换色走暗色覆层，不用富文本
            label.color = color;
            label.raycastTarget = false;
            label.gameObject.AddComponent<PixelSnapText>();
            PixelAtlasPointFilter.Ensure(label.font);
            return label;
        }

        /// <summary>件缺失兜底重取（装配只许走 <see cref="Build"/>；同名递归查找同
        /// <c>SketchSlider.Resolve</c>）。</summary>
        bool Resolve()
        {
            if (_resolved)
                return true;
            Transform t = transform;
            if (_textArea == null) _textArea = t.Find("TextArea") as RectTransform;
            if (_textArea == null) return false;
            if (_selection == null) _selection = FindImage(t, "TextArea/Selection");
            if (_lightLabel == null) _lightLabel = FindText(t, "TextArea/Text");
            if (_darkClip == null) _darkClip = t.Find("TextArea/SelectionClip") as RectTransform;
            if (_darkLabel == null) _darkLabel = FindText(t, "TextArea/SelectionClip/TextDark");
            if (_caretQuad == null) _caretQuad = FindImage(t, "TextArea/Caret");
            _resolved = _textArea != null && _lightLabel != null;
            return _resolved;
        }

        static Image FindImage(Transform root, string path)
        {
            Transform child = root.Find(path);
            return child != null ? child.GetComponent<Image>() : null;
        }

        static TextMeshProUGUI FindText(Transform root, string path)
        {
            Transform child = root.Find(path);
            return child != null ? child.GetComponent<TextMeshProUGUI>() : null;
        }

        // ==================================================================
        // 时序（源 entry.cpp:933-958）
        // ==================================================================

        bool ShouldStartTimer(bool hasFocus) => !_hidden && hasFocus && IsEnabled;
        void StartTimer() { _blinkTimer = 0f; }
        void StopTimer() { _blinkTimer = 0f; }

        protected bool IsEnabled => isActiveAndEnabled;

        // ==================================================================
        // 生命周期
        // ==================================================================

        void OnDisable()
        {
            // 选中态可能被 SetActive(false)/销毁直接掐断（不经过 OnDeselect），全局 IME
            // 模式与拖拽态会就此卡死：IME 按申领位还原（没申领过的不去动别人开的），
            // 拖拽位照 OnDeselect 的语义直接复位。
            if (_imeOnByThis)
            {
                Input.imeCompositionMode = IMECompositionMode.Auto;
                _imeOnByThis = false;
            }
            _dragging = false;
        }

        void Update()
        {
            if (!Resolve())
                return;

            // 【已知性能债·Debug 工具】每帧一次 SyncFromField 的 O(n) 串比较不省：外部文本
            // 采纳的兜底靠它——不走 onValueChanged 的写入（SetTextWithoutNotify 等）没有事件，
            // 少了它禁用态输入框与本件的文本就对不上（见 AdoptExternalText 处登记）。行为不动。
            SyncFromField();

            if (!IsEnabled)
                return;

            bool focus = HasFocus;

            // 源 kKeyDownMessage（entry.cpp:320-354）：仅 hasFocus && !isReadOnly
            if (focus && !_readonly)
                HandleKeyboard();

            // 源 kTimerMessage（entry.cpp:275-281）+ startTimer：500ms 翻转 m_state
            if (focus && ShouldStartTimer(true))
            {
                _blinkTimer += Time.unscaledDeltaTime;
                if (_blinkTimer >= CaretBlinkSeconds)
                {
                    _blinkTimer -= CaretBlinkSeconds;
                    _state = !_state;
                    Refresh();
                }
            }
        }

        void OnRectTransformDimensionsChange()
        {
            if (_resolved)
                Refresh();
        }

    }
}
