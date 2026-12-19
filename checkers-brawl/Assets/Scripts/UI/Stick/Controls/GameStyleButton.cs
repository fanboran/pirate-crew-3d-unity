using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using CheckersBrawl.UI.Skin;

namespace CheckersBrawl.UI.Stick.Controls
{
    /// <summary>
    /// 通用游戏主题样式按钮——继承 <see cref="AseButtonBase"/>，按可序列化 <c>styleId</c>
    /// 驱动 <c>theme.xml</c> 的任意游戏交互样式（如 <c>gk_btn_blue</c>、<c>tk_btn_gold</c>、
    /// <c>gk_slot_button</c>、<c>tk_dock_tab</c>）。
    ///
    /// 【与 SketchButton 的分工】<see cref="SketchButton"/> 固定绑定原版 Aseprite <c>"button"</c> 样式，
    /// 保留给系统菜单与通用弹窗；本组件服务战斗 HUD、战利品界面与工坊中的语义彩键、深凹槽位与耳翼页签，
    /// 同样通过 <see cref="AseThemeLayers"/> 单一真源完成四态 SpriteSwap 与禁用态双层影子字。
    /// </summary>
    public sealed class GameStyleButton : AseButtonBase
    {
        [SerializeField] private string _styleId = "gk_btn_blue";

        private bool _applied;
        private TextMeshProUGUI _shadowLabel;

        /// <summary>当前绑定的 theme.xml 样式 id（运行期可改以切换风格或语义色，改值自动重挂皮）。</summary>
        public string StyleName
        {
            get => string.IsNullOrEmpty(_styleId) ? "gk_btn_blue" : _styleId;
            set
            {
                string next = string.IsNullOrEmpty(value) ? "gk_btn_blue" : value;
                if (_styleId == next && _applied)
                    return;
                _styleId = next;
                ApplySkin();
            }
        }

        /// <summary>业务选中态（<see cref="AseButtonBase.Active"/> 的别名；如选中武器槽、激活耳翼页签）。</summary>
        public bool Sticky
        {
            get => _active;
            set
            {
                if (_active == value)
                    return;
                _active = value;
                ApplySkin();
            }
        }

        /// <summary>当前生效的 theme.xml 样式 id。</summary>
        protected override string StyleId => StyleName;

        /// <summary>禁用态垫底影子字（若建按钮时启用了文字标签）。</summary>
        private TextMeshProUGUI ShadowLabel
        {
            get
            {
                if (_shadowLabel == null)
                {
                    Transform child = transform.Find("LabelShadow");
                    _shadowLabel = child != null ? child.GetComponent<TextMeshProUGUI>() : null;
                }
                return _shadowLabel;
            }
        }

        /// <summary>
        /// 建一枚游戏样式按钮：挂目标底图、四态 SpriteSwap 与可选居中文字标签（含禁用双层影子字）。
        /// 武器槽这类图标容器可将 <paramref name="withLabel"/> 设为 false，只驱动底皮四态换图。
        /// </summary>
        public static GameStyleButton Create(Transform parent, string name, string styleId,
            Vector2 anchor, Vector2 pivot, Vector2 anchoredPosition, Vector2 size,
            TMP_FontAsset font = null, string label = null, float fontSize = 0f,
            bool withLabel = true, float horizontalPad = 6f)
        {
            RectTransform rect = UiKit.CreateRect(name, parent);
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = pivot;
            rect.sizeDelta = size;
            rect.anchoredPosition = anchoredPosition;

            var image = rect.gameObject.AddComponent<Image>();
            image.raycastTarget = true;

            var button = rect.gameObject.AddComponent<GameStyleButton>();
            button._styleId = string.IsNullOrEmpty(styleId) ? "gk_btn_blue" : styleId;
            button.InitAseSkin(image);

            if (withLabel)
            {
                button._label = AddLabel(rect, label, font, fontSize, horizontalPad, shadowMode: false);
                button._shadowLabel = AddLabel(rect, label, font, fontSize, horizontalPad, shadowMode: true);
                button._shadowLabel.transform.SetSiblingIndex(button._label.transform.GetSiblingIndex());
            }

            button.ApplySkin();
            return button;
        }

        /// <summary>挂 Normal 底皮 + 四态 spriteState + 刷新文字颜色层。</summary>
        public override void ApplySkin()
        {
            _applied = true;
            base.ApplySkin();
        }

        /// <summary>按 <see cref="StyleId"/> 从 theme.xml 解析当前交互态的文字颜色与禁用影子层。</summary>
        protected override void DoStateTransition(SelectionState state, bool instant)
        {
            base.DoStateTransition(state, instant);
            if (!_applied)
                ApplySkin();

            List<AseThemeLayer> layers = AseThemeLayers.ResolveTextLayers(StyleId, FlagsOf(state));

            TextMeshProUGUI label = Label;
            if (label != null)
            {
                Color32 color = layers.Count > 0 ? layers[layers.Count - 1].Color : PixelSkin.Theme.TextSelected;
                label.color = color;
            }

            TextMeshProUGUI shadow = ShadowLabel;
            if (shadow != null)
            {
                bool show = layers.Count >= 2;
                shadow.gameObject.SetActive(show);
                if (show)
                {
                    shadow.color = layers[0].Color;
                    shadow.rectTransform.anchoredPosition =
                        new Vector2(layers[0].Offset.x, -layers[0].Offset.y);
                }
            }
        }

        private static TextMeshProUGUI AddLabel(RectTransform root, string content,
            TMP_FontAsset font, float fontSize, float horizontalPad, bool shadowMode)
        {
            float size = fontSize > 0f ? fontSize : UiSkin.Font.Body;
            TextMeshProUGUI label = UiKit.CreateText(shadowMode ? "LabelShadow" : "Label", root,
                content ?? string.Empty, Mathf.RoundToInt(size),
                TextAlignmentOptions.Center, Color.white, font, wrap: false);
            label.fontSize = size;

            RectTransform rt = label.rectTransform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            // 底部多留 1px 避开 3D 厚度底唇，使字芯落在按键顶面几何中心。
            rt.offsetMin = new Vector2(horizontalPad, 2f);
            rt.offsetMax = new Vector2(-horizontalPad, -1f);

            if (shadowMode)
            {
                label.color = PixelSkin.Theme.Background;
                label.rectTransform.anchoredPosition = new Vector2(1f, -1f);
                label.gameObject.SetActive(false);
            }
            return label;
        }
    }
}
