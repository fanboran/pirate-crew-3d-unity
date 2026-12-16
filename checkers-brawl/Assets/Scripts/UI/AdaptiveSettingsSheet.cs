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
                        Mathf.Max(1, content - line.anchoredPosition.x));
            }
            if (_hint != null) _hint.SetActive(!compact);
            int x = Mathf.RoundToInt(width * .24f);
            _back.anchoredPosition = new Vector2(x, compact ? 20f : 26f);
            _restore.anchoredPosition = new Vector2(-x, compact ? 20f : 26f);
            LayoutRebuilder.MarkLayoutForRebuild(_rows);
        }
    }
}
