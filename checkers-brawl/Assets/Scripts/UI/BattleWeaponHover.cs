using System;
using System.Collections;
using CheckersBrawl.Battle;
using CheckersBrawl.Data;
using CheckersBrawl.UI.Controls;
using CheckersBrawl.UI.Skin;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace CheckersBrawl.UI
{
    /// <summary>实际库存格的名称和用法。浮层不抢战场射线，离开、翻页或进入操作当场收起。</summary>
    [DisallowMultipleComponent]
    public sealed class BattleWeaponHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler,
        IPointerDownHandler
    {
        const float Inset = 5f;
        const float MaxWidth = 232f;
        readonly Vector3[] _corners = new Vector3[4];
        WeaponId _id;
        string _actionName;
        Func<string> _actionDescription, _compactActionDescription, _contextTitle;
        Func<bool> _contextAllowed;
        string _lastTitle, _lastCopy, _lastCompactCopy;
        Button _source;
        RectTransform _canvas, _viewport;
        RectTransform _tip;
        TextMeshProUGUI _title, _hint;
        Coroutine _delay;
        Vector2 _lastTarget, _lastBoundsMin, _lastBoundsMax;

        public void Bind(Button source, WeaponId id, RectTransform canvas, RectTransform viewport)
        {
            _id = id;
            _source = source;
            _canvas = canvas;
            _viewport = viewport != null ? viewport : canvas;
        }

        public void BindAction(Button source, string title, Func<string> describe, RectTransform canvas,
            RectTransform viewport, Func<string> describeCompact = null)
        {
            Bind(source, default, canvas, viewport);
            _actionName = title;
            _actionDescription = describe;
            _compactActionDescription = describeCompact;
        }

        // 同一张像素提示卡：顶栏从按钮下沿弹出，库存和命令仍从上方弹出。
        public void BindTopSeat(Button source, Func<string> title, Func<string> describe,
            Func<string> compact, Func<bool> allowed, RectTransform canvas, RectTransform viewport)
        {
            BindAction(source, null, describe, canvas, viewport, compact);
            _contextTitle = title;
            _contextAllowed = allowed;
        }

        bool CanShow => _source != null && _source.IsActive() && _canvas != null && _viewport != null &&
            !BattleApi.IsPaused && !BattleUiBridge.ConfirmDialogOpen &&
            (_contextAllowed?.Invoke() ?? ((_actionDescription != null || _source.IsInteractable()) &&
                BattleApi.Selection.IsSelectedIdle));

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (CanShow && _delay == null && _tip == null) _delay = StartCoroutine(ShowAfterDelay());
        }

        public void OnPointerExit(PointerEventData eventData) => Hide();
        public void OnPointerDown(PointerEventData eventData) => Hide();
        void OnDisable() => Hide();

        void Update()
        {
            if (_tip == null && _delay == null) return;
            if (!CanShow) Hide();
            else if (_tip != null) PlaceCard();
        }

        IEnumerator ShowAfterDelay()
        {
            yield return new WaitForSecondsRealtime(.3f);
            _delay = null;
            if (!CanShow) yield break;

            _tip = UiKit.CreateRect(_contextTitle != null ? "BattleTeamSeatTooltip" : "BattleWeaponTooltip", _canvas);
            _tip.anchorMin = _tip.anchorMax = _tip.pivot = Vector2.zero;
            var bg = _tip.gameObject.AddComponent<Image>();
            AseUi.SetRawPart(bg, "tooltip");
            bg.raycastTarget = false;
            var group = _tip.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.interactable = false;

            _title = UiKit.CreateText("Name", _tip, _contextTitle?.Invoke() ?? _actionName ??
                UiTextRules.WeaponName(_id), _contextTitle != null ? UiSkin.Font.Hint : UiSkin.Font.Body,
                TextAlignmentOptions.TopLeft, PixelSkin.Theme.TextSelected, null, wrap: false);
            _hint = UiKit.CreateText("Use", _tip, "", UiSkin.Font.Hint,
                TextAlignmentOptions.TopLeft, PixelSkin.Theme.TextSelected, null, wrap: true);
            _title.raycastTarget = _hint.raycastTarget = false;
            _tip.SetAsLastSibling();
            PlaceCard(force: true);
        }

        void PlaceCard(bool force = false)
        {
            _viewport.GetWorldCorners(_corners);
            Vector2 low = _canvas.InverseTransformPoint(_corners[0]);
            Vector2 high = _canvas.InverseTransformPoint(_corners[2]);
            var target = (RectTransform)_source.transform;
            bool below = _contextTitle != null;
            Vector2 at = _canvas.InverseTransformPoint(target.TransformPoint(
                new Vector3(target.rect.center.x, below ? target.rect.yMin : target.rect.yMax)));
            string title = _contextTitle?.Invoke();
            string copy = below ? _actionDescription() : null;
            string compactCopy = below ? _compactActionDescription() : null;
            bool newText = below && (title != _lastTitle || copy != _lastCopy || compactCopy != _lastCompactCopy);
            bool newBounds = low != _lastBoundsMin || high != _lastBoundsMax;
            if (!force && !newText && !newBounds && at == _lastTarget) return;

            if (force || newBounds || newText)
            {
                if (below) _title.text = title;
                bool smallSeat = below && (high.x - low.x < 220f || high.y - low.y < 162f);
                _hint.text = (smallSeat ? compactCopy : copy) ??
                    _actionDescription?.Invoke() ?? UiTextRules.WeaponDescription(_id);
                float usableW = Mathf.Min(MaxWidth, Mathf.Max(20f, high.x - low.x - Inset * 2f));
                float preferred = Mathf.Max(_title.preferredWidth, _hint.preferredWidth) + 16f;
                float w = Mathf.Floor(Mathf.Min(Mathf.Max(preferred, 110f), usableW));
                float bodyW = w - 14f;
                float MeasureBody() => Mathf.Ceil(_hint.GetPreferredValues(_hint.text, bodyW, Mathf.Infinity).y);
                float bodyH = MeasureBody() + 2f;
                bool compact = _compactActionDescription != null && 25f + bodyH > high.y - low.y - Inset * 2f;
                if (compact)
                {
                    // 按实际换行选择短稿，保留整格字体；不用裁切、滚动或缩字号硬塞。
                    _hint.text = _compactActionDescription();
                    w = Mathf.Floor(usableW);
                    bodyW = w - 14f;
                    bodyH = MeasureBody() + 1f;
                }

                _tip.sizeDelta = new Vector2(w, (below ? 20f : compact ? 23f : 25f) + bodyH);
                UiKit.PlaceTopLeft(_title.rectTransform, 7f, below || compact ? 4f : 5f, new Vector2(bodyW, 16f));
                UiKit.PlaceTopLeft(_hint.rectTransform, 7f, below ? 15f : 20f, new Vector2(bodyW, bodyH));
                _lastTitle = title;
                _lastCopy = copy;
                _lastCompactCopy = compactCopy;
            }

            float x = Mathf.Clamp(at.x - _tip.rect.width * .5f, low.x + Inset,
                high.x - Inset - _tip.rect.width);
            float y = Mathf.Clamp(below ? at.y - _tip.rect.height - 4f : at.y + 4f, low.y + Inset,
                Mathf.Max(low.y + Inset, high.y - Inset - _tip.rect.height));
            _tip.anchoredPosition = new Vector2(Mathf.Round(x - _canvas.rect.xMin),
                Mathf.Round(y - _canvas.rect.yMin));
            _lastTarget = at;
            _lastBoundsMin = low;
            _lastBoundsMax = high;
        }

        public void Hide()
        {
            if (_delay != null)
            {
                StopCoroutine(_delay);
                _delay = null;
            }
            if (_tip == null) return;
            _tip.gameObject.SetActive(false);
            Destroy(_tip.gameObject);
            _tip = null;
        }
    }
}
