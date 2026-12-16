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
        Func<string> _actionDescription, _compactActionDescription;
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

        bool CanShow => _source != null && _source.IsActive() &&
            (_actionDescription != null || _source.IsInteractable()) && _canvas != null && _viewport != null && BattleApi.Selection.IsSelectedIdle &&
            !BattleApi.IsPaused && !BattleUiBridge.ConfirmDialogOpen;

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (CanShow && _delay == null && _tip == null) _delay = StartCoroutine(ShowAfterDelay());
        }

        public void OnPointerExit(PointerEventData eventData) => Hide();
        public void OnPointerDown(PointerEventData eventData) => Hide();
        void OnDisable() => Hide();

        void Update()
        {
            if (_tip == null) return;
            if (!CanShow) Hide();
            else PlaceCard();
        }

        IEnumerator ShowAfterDelay()
        {
            yield return new WaitForSecondsRealtime(.3f);
            _delay = null;
            if (!CanShow) yield break;

            _tip = UiKit.CreateRect("BattleWeaponTooltip", _canvas);
            _tip.anchorMin = _tip.anchorMax = _tip.pivot = Vector2.zero;
            var bg = _tip.gameObject.AddComponent<Image>();
            AseUi.SetRawPart(bg, "tooltip");
            bg.raycastTarget = false;
            var group = _tip.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.interactable = false;

            _title = UiKit.CreateText("Name", _tip, _actionName ?? UiTextRules.WeaponName(_id), UiSkin.Font.Body,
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
            Vector2 at = _canvas.InverseTransformPoint(target.TransformPoint(
                new Vector3(target.rect.center.x, target.rect.yMax)));
            if (!force && at == _lastTarget && low == _lastBoundsMin && high == _lastBoundsMax) return;

            if (force || low != _lastBoundsMin || high != _lastBoundsMax)
            {
                _hint.text = _actionDescription?.Invoke() ?? UiTextRules.WeaponDescription(_id);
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

                _tip.sizeDelta = new Vector2(w, (compact ? 23f : 25f) + bodyH);
                UiKit.PlaceTopLeft(_title.rectTransform, 7f, compact ? 4f : 5f, new Vector2(bodyW, 16f));
                UiKit.PlaceTopLeft(_hint.rectTransform, 7f, 20f, new Vector2(bodyW, bodyH));
            }

            float x = Mathf.Clamp(at.x - _tip.rect.width * .5f, low.x + Inset,
                high.x - Inset - _tip.rect.width);
            float y = Mathf.Clamp(at.y + 4f, low.y + Inset,
                Mathf.Max(low.y + Inset, high.y - Inset - _tip.rect.height));
            _tip.anchoredPosition = new Vector2(Mathf.Round(x - _canvas.rect.xMin),
                Mathf.Round(y - _canvas.rect.yMin));
            _lastTarget = at;
            _lastBoundsMin = low;
            _lastBoundsMax = high;
        }

        void Hide()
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
