using CheckersBrawl.UI.Skin;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace CheckersBrawl.UI
{
    /// <summary>设置窗的标题、恢复和返回常驻；小窗口滚动内容区，不再切掉音量或瞄准模式。</summary>
    internal sealed class AdaptiveSettingsSheet : MonoBehaviour
    {
        RectTransform _panel, _frame, _rows, _restore, _back;
        ScrollRect _scroll;
        GameObject _hint, _focused;
        Vector2 _lastSize;
        Canvas _canvas;
        float _lastUnit;
        const int ContentHeight = 324;

        static readonly (string RowName, string IconKey)[] RowIconBindings =
        {
            ("Row0", "ui_audio"),
            ("Row1", "ui_sfx"),
            ("Row2", "ui_music"),
            ("Row3", "ui_ambient"),
            ("Row4", "ui_video"),
            ("Row5", "ui_window"),
            ("Row6", "ui_pixel_scale"),
            ("Row7", "ui_resolution"),
            ("Row8", "ui_aim"),
        };

        static readonly (string GroupName, string IconKey)[] GroupIconBindings =
        {
            ("GroupAudio", "ui_audio"),
            ("GroupVideo", "ui_video"),
            ("GroupGameplay", "ui_aim"),
        };

        internal static void Install(RectTransform card, Button restore, Button back)
        {
            if (card == null || restore == null || back == null) return;
            var rows = card.Find("Rows") as RectTransform;
            if (rows == null || card.GetComponent<AdaptiveSettingsSheet>() != null) return;
            var self = card.gameObject.AddComponent<AdaptiveSettingsSheet>();
            self._frame = card;
            self._rows = rows;
            self._canvas = card.GetComponentInParent<Canvas>(true);
            self._panel = (RectTransform)card.parent;
            self._restore = (RectTransform)restore.transform;
            self._back = (RectTransform)back.transform;
            self._hint = card.Find("SaveHint")?.gameObject;

            DecorateSettingsIcons(rows, restore, back);

            // 沿用同一组控件和持久设置。战斗调整时就近找到能立即试用的瞄准方式。
            rows.Find("Row8")?.SetAsFirstSibling();
            rows.Find("GroupGameplay")?.SetAsFirstSibling();
            var clip = RuntimeUiBuilder.CreateRect("SettingsViewport", card);
            clip.anchorMin = clip.anchorMax = clip.pivot = new Vector2(.5f, 1f);
            clip.gameObject.AddComponent<Image>().color = Color.clear;
            clip.gameObject.AddComponent<RectMask2D>();
            self._scroll = clip.gameObject.AddComponent<ScrollRect>();
            self._scroll.horizontal = false;
            self._scroll.movementType = ScrollRect.MovementType.Clamped;
            self._scroll.scrollSensitivity = 31f;
            self._scroll.viewport = clip;
            rows.SetParent(clip, false);
            rows.anchoredPosition = Vector2.zero;
            self._scroll.content = rows;
            self.Arrange();
        }

        /// <summary>
        /// 幂等挂载全部设置分组/行头/底钮 12×12 图标，并就地修正已烘焙 Prefab 里
        /// 分组标签误居中导致分隔线穿字的历史排版问题。
        /// </summary>
        static void DecorateSettingsIcons(RectTransform rows, Button restore, Button back)
        {
            foreach (var binding in GroupIconBindings)
            {
                if (!(rows.Find(binding.GroupName) is RectTransform groupRow)) continue;
                float leftX = AseLayout.Px(AseLayout.SeparatorTextX);
                UiIcons.PlaceFixedLeftIcon(groupRow, "GroupIcon", binding.IconKey, leftX, 12);
                float textX = leftX + 16f;
                int textW = 28;
                if (groupRow.Find("Label") is RectTransform labelRect
                    && labelRect.TryGetComponent(out TextMeshProUGUI label))
                {
                    label.alignment = TextAlignmentOptions.Left;
                    label.enableWordWrapping = false;
                    textW = UiIcons.EstimateTextWidth(label);
                    RuntimeUiBuilder.SetAnchored(labelRect, new Vector2(0f, 0.5f),
                        new Vector2(Mathf.Max(28f, textW + 4f), groupRow.sizeDelta.y > 0f ? groupRow.sizeDelta.y : 13f),
                        new Vector2(textX, 0f));
                }
                if (groupRow.Find("Line") is RectTransform line)
                {
                    float lineX = textX + textW + AseLayout.Px(AseLayout.SeparatorBorder) + 2f;
                    line.anchorMin = line.anchorMax = new Vector2(0f, 0.5f);
                    line.pivot = new Vector2(0f, 0.5f);
                    line.anchoredPosition = new Vector2(lineX, 0f);
                }
            }

            foreach (var binding in RowIconBindings)
            {
                if (!(rows.Find(binding.RowName) is RectTransform row)) continue;
                UiIcons.PlaceFixedLeftIcon(row, "RowIcon", binding.IconKey, 8f, 12);
                if (row.Find("Field") is RectTransform fieldRect)
                {
                    fieldRect.anchorMin = fieldRect.anchorMax = new Vector2(0f, 0.5f);
                    fieldRect.pivot = new Vector2(0f, 0.5f);
                    fieldRect.anchoredPosition = new Vector2(24f, 0f);
                    fieldRect.sizeDelta = new Vector2(60f, 15f);
                }
            }

            UiIcons.ApplyButtonIcon(restore, "ui_reset", 12);
            UiIcons.ApplyButtonIcon(back, "ui_back", 12);
        }

        void OnEnable()
        {
            if (_rows == null) return;
            _focused = null;
            _scroll.StopMovement();
            _rows.anchoredPosition = Vector2.zero;
            Arrange();
        }

        void LateUpdate()
        {
            if (_rows == null) return;
            Arrange();
            GameObject next = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            if (_focused == next) return;
            _focused = next;
            if (next == null || !next.transform.IsChildOf(_rows) || !_scroll.vertical) return;
            Transform row = next.transform;
            while (row != _rows && row.parent != _rows) row = row.parent;
            if (row == _rows || !(row is RectTransform target)) return;
            // Tab 跳到被遮住的一行，滚动到刚好能读，玩家主动滚轮不被抢回。
            Bounds item = RectTransformUtility.CalculateRelativeRectTransformBounds(_scroll.viewport, target);
            Rect view = _scroll.viewport.rect;
            float dy = item.min.y < view.yMin ? view.yMin - item.min.y :
                item.max.y > view.yMax ? view.yMax - item.max.y : 0;
            if (Mathf.Abs(dy) > .5f)
            {
                _scroll.StopMovement();
                _rows.anchoredPosition = new Vector2(0f, Mathf.Round(_rows.anchoredPosition.y + dy));
            }
        }

        void Arrange()
        {
            if (_panel == null) return;
            Vector2 size = _panel.rect.size;
            float unit = _canvas == null ? 1f : Mathf.Max(1f, _canvas.scaleFactor);
            if (_lastSize == size && Mathf.Approximately(_lastUnit, unit)) return;
            if (size.x < 1f || size.y < 1f) return;
            _lastSize = size;
            _lastUnit = unit;
            // 仅在窗口窄到连 300 格都没有时缩小设置窗；实际屏幕仍为每设计格整数像素。
            int physical = Mathf.Max(1, Mathf.FloorToInt(Mathf.Min(unit,
                Mathf.Min(size.x * unit / 300f, size.y * unit / 160f))));
            float scale = physical / unit;
            _frame.localScale = Vector3.one * scale;
            int width = Mathf.Min(426, Mathf.FloorToInt((size.x / scale - 8f) * .5f) * 2);
            int height = Mathf.Min(434, Mathf.FloorToInt((size.y / scale - 8f) * .5f) * 2);
            bool compact = height < 434 || width < 426;
            int top = compact ? 26 : 40;
            int bottom = compact ? 40 : 70;
            int content = Mathf.Min(384, width - 20);
            int available = Mathf.Min(ContentHeight, height - top - bottom);
            _frame.sizeDelta = new Vector2(width, height);
            _frame.anchoredPosition = Vector2.zero;
            _scroll.viewport.anchoredPosition = new Vector2(0f, -top);
            _scroll.viewport.sizeDelta = new Vector2(content, available);
            _scroll.vertical = available < ContentHeight;
            _rows.sizeDelta = new Vector2(content, ContentHeight);
            int y = Mathf.RoundToInt(Mathf.Clamp(_rows.anchoredPosition.y, 0f, ContentHeight - available));
            _rows.anchoredPosition = new Vector2(0f, y);
            foreach (RectTransform row in _rows)
            {
                row.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, content);
                if (row.Find("Line") is RectTransform line)
                    line.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal,
                        Mathf.Max(1, content - line.anchoredPosition.x - 4f));
            }
            if (_hint != null) _hint.SetActive(!compact);
            float halfGap = Mathf.Max(
                Mathf.Ceil((_restore.sizeDelta.x + _back.sizeDelta.x) * 0.25f) + 6f,
                Mathf.RoundToInt(width * .24f));
            float maxOffset = Mathf.Max(halfGap, width * 0.5f - Mathf.Max(_restore.sizeDelta.x, _back.sizeDelta.x) * 0.5f - 10f);
            int x = Mathf.RoundToInt(Mathf.Min(halfGap, maxOffset));
            _back.anchoredPosition = new Vector2(x, compact ? 20f : 26f);
            _restore.anchoredPosition = new Vector2(-x, compact ? 20f : 26f);
            LayoutRebuilder.MarkLayoutForRebuild(_rows);
        }
    }
}
