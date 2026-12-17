using System.Collections.Generic;
using CheckersBrawl.Battle;
using CheckersBrawl.Data;
using CheckersBrawl.Roguelike;
using CheckersBrawl.UI.Controls;
using CheckersBrawl.UI.Skin;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CheckersBrawl.UI
{
    public sealed partial class LevelSelectController
    {
        RectTransform _formationPreview;
        TextMeshProUGUI _formationPreviewText;
        FormationPiece _examinedPiece;
        float _formationPreviewWidth = -1, _formationPreviewHeight;

        // 棋子的自绘图沿用鼠标拖拽；无状态 Selectable 只把它交给现有 Tab/方向键焦点导航。
        void EnableFormationInspection(FormationPiece item, int id, int slot, int count)
        {
            var focus = item.gameObject.AddComponent<Selectable>();
            focus.transition = Selectable.Transition.None;
            focus.targetGraphic = item;
            item.Inspect = (source, visible) =>
            {
                if (visible) ShowFormationPreview(source, id, slot, count);
                else if (_examinedPiece == source) HideFormationPreview();
            };
        }

        static string FormationPreviewText(int id, int slot, int widthInSeats)
        {
            var weapons = new List<string>();
            foreach (var weapon in BattleOpeningKit.ForSeat(slot, widthInSeats))
                weapons.Add(UiTextRules.WeaponName(weapon));
            string contents = weapons.Count == 0 ? "本席只用战场常备道具" : string.Join("、", weapons);
            if (RoguelikeRunApi.HasPlayerRun && !RoguelikeRunApi.Run.RunComplete &&
                RoguelikeRunApi.Run.TryGetPiece(id, out var pawn) && pawn.HasAttachment(AttachmentId.PersonalAnchor))
                contents += "\n贴身重锚：" + UiTextRules.PersonalAnchorAmmo(RoguelikeRunApi.PersonalAnchorCharges) + "，换席不移交。";
            return $"{id} 号 · 第 {slot + 1} 席\n{contents}\n换席换道具，挂件跟棋子。";
        }

        void ShowFormationPreview(FormationPiece source, int id, int slot, int count)
        {
            if (InputBlocked || HotSeatSession.Active || chapterContainer == null) return;
            if (_formationPreview == null)
            {
                var parent = _lobby != null ? _lobby : transform.parent as RectTransform;
                if (parent == null) return;
                _formationPreview = UiKit.CreateRect("FormationSeatPreview", parent);
                _formationPreview.anchorMin = _formationPreview.anchorMax = _formationPreview.pivot = Vector2.zero;
                var bg = _formationPreview.gameObject.AddComponent<Image>();
                AseUi.SetRawPart(bg, "tooltip");
                bg.raycastTarget = false;
                var group = _formationPreview.gameObject.AddComponent<CanvasGroup>();
                group.blocksRaycasts = group.interactable = false;
                _formationPreviewText = UiKit.CreateText("Role", _formationPreview, "", UiSkin.Font.Hint,
                    TextAlignmentOptions.TopLeft, PixelSkin.Theme.TextSelected, bodyFont);
            }
            _examinedPiece = source;
            _formationPreviewText.text = FormationPreviewText(id, slot, count);
            _formationPreviewWidth = -1;
            _formationPreview.gameObject.SetActive(true);
            _formationPreview.SetAsLastSibling();
            UpdateFormationPreview();
        }

        void HideFormationPreview()
        {
            _examinedPiece = null;
            if (_formationPreview != null) _formationPreview.gameObject.SetActive(false);
        }

        void UpdateFormationPreview()
        {
            if (_formationPreview == null || !_formationPreview.gameObject.activeSelf) return;
            if (_examinedPiece == null || !_examinedPiece.IsActive() || InputBlocked || HotSeatSession.Active)
            {
                HideFormationPreview();
                return;
            }
            const float margin = 6, pad = 8;
            var parent = (RectTransform)_formationPreview.parent;
            var bounds = parent.rect;
            var source = _examinedPiece.rectTransform;
            bool besideFormation = _wide && _inset != null;
            float width = Mathf.Floor(Mathf.Min(264f, besideFormation
                ? _inset.rect.width - 20 : bounds.width - margin * 2f));
            float textWidth = width - pad * 2f;
            if (textWidth < 32) return;
            int fontSize = _micro ? UiSkin.Font.Tiny : UiSkin.Font.Hint;
            if (!Mathf.Approximately(_formationPreviewText.fontSize, fontSize))
            {
                _formationPreviewText.font = UiKit.ResolvePixelFont(fontSize, bodyFont);
                _formationPreviewText.fontSize = fontSize;
                _formationPreviewWidth = -1;
            }
            if (width != _formationPreviewWidth)
            {
                float textHeight = Mathf.Ceil(_formationPreviewText.GetPreferredValues(
                    _formationPreviewText.text, textWidth, 4096f).y) + 2f;
                _formationPreviewWidth = width;
                _formationPreviewHeight = textHeight + pad * 2f;
                _formationPreview.sizeDelta = new Vector2(width, _formationPreviewHeight);
                UiKit.PlaceTopLeft(_formationPreviewText.rectTransform, pad, pad, new Vector2(textWidth, textHeight));
            }
            float height = _formationPreviewHeight;

            var under = (Vector2)parent.InverseTransformPoint(source.TransformPoint(new Vector3(source.rect.center.x, source.rect.yMin)));
            var over = (Vector2)parent.InverseTransformPoint(source.TransformPoint(new Vector3(source.rect.center.x, source.rect.yMax)));
            float x, y;
            if (besideFormation)
            {
                // 展览页右侧画框可以叠悬浮信息；左侧的护冠身份与出战按钮须一直露出。
                var frame = parent.InverseTransformPoint(_inset.TransformPoint(_inset.rect.center));
                x = frame.x - width * .5f;
                y = frame.y - height * .5f;
            }
            else
            {
                x = under.x - width * .5f;
                y = under.y - height - 3;
                float above = over.y + 3;
                if (above + height <= bounds.yMax - margin || y < bounds.yMin + margin) y = above;
            }
            x = Mathf.Clamp(x, bounds.xMin + margin, bounds.xMax - width - margin);
            y = Mathf.Clamp(y, bounds.yMin + margin, Mathf.Max(bounds.yMin + margin, bounds.yMax - height - margin));
            _formationPreview.anchoredPosition = new Vector2(Mathf.Round(x - bounds.xMin), Mathf.Round(y - bounds.yMin));
        }
    }
}
