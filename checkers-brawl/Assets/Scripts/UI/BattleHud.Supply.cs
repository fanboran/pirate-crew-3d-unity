using System.Collections.Generic;
using CheckersBrawl.Battle;
using CheckersBrawl.Data;
using CheckersBrawl.Rendering.Pixelart;
using CheckersBrawl.UI.Skin;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CheckersBrawl.UI
{
    public sealed partial class BattleHud
    {
        const float SupplyBeatSeconds = .61f;
        const float SupplyReadSeconds = .39f;
        const float SupplyMoveSeconds = .17f;

        struct SupplyShownItem
        {
            public WeaponId Id;
            public int Number, Total, CopiesSoFar;
        }

        sealed class SupplyReceipt
        {
            public BattleUnitView Receiver;
            public int Team;
            public readonly List<SupplyShownItem> Items = new List<SupplyShownItem>(3);
            public RectTransform Root, Face, Caption, Trail;
            public CanvasGroup Fade;
            public TextMeshProUGUI Name, Order;
            public Image Icon, Glint, Tail;
            public int Index = -1;
            public float Age;
            public Vector2 Head, Start, End;
            public bool World, Departed, OwnWeaponSlot;
        }

        readonly List<SupplyReceipt> _supplyReceipts = new List<SupplyReceipt>(2);
        RectTransform _supplyLayer;
        Camera _supplyView;

        /// <summary>只播放接触时已确定的武器顺序；包括重复项。入库时间与表现无关。</summary>
        void RevealSupply(BattleUnitView collector, IReadOnlyList<WeaponId> items)
        {
            if (_canvasRect == null || !collector.IsValid || items == null || items.Count == 0)
                return;

            SupplyReceipt receipt = null;
            foreach (var active in _supplyReceipts)
                if (active.Receiver.Equals(collector)) { receipt = active; break; }

            if (receipt == null)
            {
                EnsureSupplyLayer();
                receipt = CreateSupplyReceipt(collector);
                _supplyReceipts.Add(receipt);
            }

            for (int i = 0; i < items.Count; i++)
            {
                int count = 1;
                for (int prev = 0; prev < i; prev++)
                    if (items[prev] == items[i]) count++;
                receipt.Items.Add(new SupplyShownItem
                {
                    Id = items[i], Number = i + 1, Total = items.Count, CopiesSoFar = count
                });
            }
            if (receipt.Index < 0 && !SupplyPresentationCovered())
                DrawSupplyReceipt(receipt);
        }

        void UpdateSupply()
        {
            if (_supplyReceipts.Count == 0 || _supplyLayer == null) return;
            bool covered = SupplyPresentationCovered();
            if (_supplyLayer.gameObject.activeSelf == covered)
                _supplyLayer.gameObject.SetActive(!covered);
            if (covered) return;

            for (int i = _supplyReceipts.Count - 1; i >= 0; i--)
            {
                var r = _supplyReceipts[i];
                r.Age += Time.deltaTime;
                if (r.Age >= r.Items.Count * SupplyBeatSeconds)
                {
                    r.Root.gameObject.SetActive(false);
                    Destroy(r.Root.gameObject);
                    _supplyReceipts.RemoveAt(i);
                    continue;
                }
                DrawSupplyReceipt(r);
            }
        }

        bool SupplyPresentationCovered() =>
            BattleApi.IsPaused || BattleUiBridge.ConfirmDialogOpen ||
            (pausePanelRoot != null && pausePanelRoot.activeInHierarchy) ||
            (confirmDialogRoot != null && confirmDialogRoot.activeInHierarchy) ||
            (settlementPanelRoot != null && settlementPanelRoot.activeInHierarchy);

        void EnsureSupplyLayer()
        {
            if (_supplyLayer != null) return;
            _supplyLayer = UiKit.CreateRect("SupplyPickupReadout", _canvasRect);
            UiKit.Stretch(_supplyLayer);
            var transparent = _supplyLayer.gameObject.AddComponent<CanvasGroup>();
            transparent.interactable = false;
            transparent.blocksRaycasts = false;
            int order = _supplyLayer.GetSiblingIndex();
            SupplyBelowModal(pausePanelRoot, ref order);
            SupplyBelowModal(confirmDialogRoot, ref order);
            SupplyBelowModal(settlementPanelRoot, ref order);
            _supplyLayer.SetSiblingIndex(order);
        }

        void SupplyBelowModal(GameObject modal, ref int order)
        {
            if (modal == null) return;
            Transform t = modal.transform;
            while (t.parent != null && t.parent != _canvasRect) t = t.parent;
            if (t.parent == _canvasRect) order = Mathf.Min(order, t.GetSiblingIndex());
        }

        SupplyReceipt CreateSupplyReceipt(BattleUnitView collector)
        {
            var r = new SupplyReceipt { Receiver = collector, Team = collector.TeamIndex };
            r.Root = UiKit.CreateRect("Collected_" + collector.CrewId, _supplyLayer);
            r.Root.anchorMin = r.Root.anchorMax = Vector2.zero;
            r.Root.pivot = Vector2.one * .5f;
            r.Root.sizeDelta = new Vector2(34, 32);
            r.Fade = r.Root.gameObject.AddComponent<CanvasGroup>();
            r.Fade.alpha = 0;
            r.Trail = UiKit.CreateRect("PickupTrailingPixel", r.Root);
            r.Tail = SupplyImage(r.Trail, UiSkin.TeamText(r.Team));
            r.Tail.enabled = false;

            r.Face = UiKit.CreateRect("OpenLootFace", r.Root);
            UiKit.Stretch(r.Face);
            UiKit.EnsurePanel(r.Face, PixelTone.Frame).raycastTarget = false;
            r.Glint = UiKit.CreateFocusRing("PocketGlint", r.Face);
            var mark = UiKit.CreateRect("PickerAccent", r.Face);
            UiKit.PlaceTopLeft(mark, 5, 3, new Vector2(10, 2));
            SupplyImage(mark, UiSkin.TeamText(r.Team));
            var icon = UiKit.CreateRect("InventoryIcon", r.Face);
            UiKit.SetAnchored(icon, Vector2.one * .5f, new Vector2(20, 20), new Vector2(0, -1));
            r.Icon = SupplyImage(icon, Color.white);
            r.Icon.preserveAspect = true;

            r.Caption = UiKit.CreateRect("Caption", r.Root);
            UiKit.SetAnchored(r.Caption, Vector2.one * .5f, new Vector2(56, 11), new Vector2(0, -21));
            SupplyImage(r.Caption, PixelSkin.Ink);
            r.Name = SupplyInkText(r.Caption, "RealItemName");
            var serial = UiKit.CreateRect("SerialStamp", r.Face);
            UiKit.PlaceTopLeft(serial, 24, 0, new Vector2(17, 11));
            SupplyImage(serial, PixelSkin.Ink);
            r.Order = SupplyInkText(serial, "ShowPosition");
            return r;
        }

        static Image SupplyImage(RectTransform rect, Color color)
        {
            var image = rect.gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        static TextMeshProUGUI SupplyInkText(RectTransform parent, string name)
        {
            var t = UiKit.CreateText(name, parent, "", UiSkin.Font.Tiny, TextAlignmentOptions.Center,
                PixelSkin.PaperWhite, null, wrap: false);
            t.overflowMode = TextOverflowModes.Ellipsis;
            UiKit.Stretch(t.rectTransform);
            return t;
        }

        void DrawSupplyReceipt(SupplyReceipt r)
        {
            Vector2 size = _canvasRect.rect.size;
            if (size.x < 60f || size.y < 74f) return;
            int index = Mathf.Min(r.Items.Count - 1, Mathf.FloorToInt(r.Age / SupplyBeatSeconds));
            if (index < 0) return;
            SupplyShownItem item = r.Items[index];
            float t = r.Age - index * SupplyBeatSeconds;
            if (index != r.Index)
            {
                r.Index = index;
                r.Departed = false;
                r.Tail.enabled = false;
                r.Glint.gameObject.SetActive(false);
                r.Caption.gameObject.SetActive(true);
                var sprite = item.Id == WeaponId.Dynamite ? Resources.Load<Sprite>("UI/wpn_dynamite") : null;
                r.Icon.sprite = sprite != null ? sprite : PawnPortraitAnimator.GetOrCreateWeaponIconSprite(item.Id);
                r.Icon.enabled = r.Icon.sprite != null;
                r.Name.text = UiTextRules.WeaponName(item.Id) + (item.CopiesSoFar > 1 ? " ×" + item.CopiesSoFar : "");
                r.Order.text = item.Total > 1 ? item.Number + "/" + item.Total : "";
                r.Order.transform.parent.gameObject.SetActive(item.Total > 1);
            }

            if (t < SupplyReadSeconds || !r.Departed)
                PositionSupplyHead(r, size);
            if (t < SupplyReadSeconds)
            {
                // 头顶短抬后停读。每件从相同的视觉锚逐个显露，重复件也完成自己的节拍。
                float enter = Mathf.Clamp01(t / .115f);
                float lift = 1f - (1f - enter) * (1f - enter);
                r.Root.anchoredPosition = SnapSupply(r.Head + Vector2.up *
                    (14f + 11f * lift + 3f * Mathf.Sin(enter * Mathf.PI)));
                r.Fade.alpha = Mathf.Clamp01(t / .054f);
                return;
            }
            if (!r.Departed)
            {
                r.Departed = true;
                r.Caption.gameObject.SetActive(false);
                r.Order.transform.parent.gameObject.SetActive(false);
                r.Start = SnapSupply(r.Head + Vector2.up * 25f);
                r.OwnWeaponSlot = SupplyOwnWeaponSlot(r, item.Id, out r.End);
                if (!r.OwnWeaponSlot)
                {
                    // 无可见自己武器栏（对方 AI 或另一名棋子）就仍在头顶收回，不穿过棋身。
                    r.End = r.Start + new Vector2(r.Team == 0 ? -11f : 11f, 13f);
                    if (!r.World && SupplyRoster(r, out Vector2 tag)) r.End = tag;
                }
                r.End = ClampSupply(r.End, size, 19f);
            }

            float travel = Mathf.Clamp01((t - SupplyReadSeconds) / SupplyMoveSeconds);
            float ease = travel * travel * (3f - 2f * travel);
            if (r.OwnWeaponSlot)
            {
                if (SupplyOwnWeaponSlot(r, item.Id, out var live))
                    r.End = ClampSupply(live, size, 19f);
                else
                {
                    // 过渡中改选了别的棋子或回合换边：相同屏幕位置已不再是领取人的栏。
                    r.OwnWeaponSlot = false;
                    r.End = ClampSupply(r.Start + Vector2.up * 14f, size, 19f);
                }
            }
            var guide = new Vector2(Mathf.Lerp(r.Start.x, r.End.x, .57f),
                Mathf.Min(size.y - 16f, Mathf.Max(r.Start.y, r.End.y) + (r.OwnWeaponSlot ? 26f : 12f)));
            r.Root.anchoredPosition = SnapSupply(SupplyArc(r.Start, guide, r.End, ease));
            r.Fade.alpha = r.OwnWeaponSlot
                ? 1f - Mathf.Clamp01((t - SupplyReadSeconds - SupplyMoveSeconds) / .045f)
                : 1f - ease;
            r.Glint.gameObject.SetActive(r.OwnWeaponSlot && travel > .79f);
            r.Tail.enabled = r.OwnWeaponSlot && ease > .17f && travel < .95f;
            if (r.Tail.enabled)
            {
                Vector2 lag = SupplyArc(r.Start, guide, r.End, ease - .17f) - r.Root.anchoredPosition;
                UiKit.SetAnchored(r.Trail, Vector2.one * .5f, new Vector2(6, 2), SnapSupply(lag));
            }
        }

        void PositionSupplyHead(SupplyReceipt receipt, Vector2 size)
        {
            if (_supplyView == null) _supplyView = Camera.main;
            if (receipt.Receiver.IsValid && receipt.Receiver.Alive && _supplyView != null)
            {
                var p = _supplyView.WorldToViewportPoint(receipt.Receiver.Position + Vector3.up * 1.50f);
                var uv = PixelScaleContract.ViewToZoomed(new Vector2(p.x, p.y), Vector2.one * .5f,
                    Mathf.Max(1f, PixelartZoom.Current));
                if (p.z > 0f && uv.x >= 0f && uv.x <= 1f && uv.y >= 0f && uv.y * size.y <= size.y - 54f)
                {
                    receipt.Head = ClampSupply(Vector2.Scale(uv, size), size, 29f);
                    receipt.World = true;
                    return;
                }
            }
            receipt.World = false;
            if (SupplyRoster(receipt, out Vector2 at))
                receipt.Head = ClampSupply(at - Vector2.up * 55f, size, 28f);
            else
                receipt.Head = new Vector2(size.x * (receipt.Team == 0 ? .29f : .71f), size.y - 60f);
        }

        bool SupplyOwnWeaponSlot(SupplyReceipt receipt, WeaponId id, out Vector2 at)
        {
            at = default;
            if (!receipt.Receiver.Equals(BattleApi.Selection.Unit) || BattleApi.Team(receipt.Team).AiControlled ||
                weaponPanelRoot == null || !weaponPanelRoot.activeInHierarchy)
                return false;
            int index = (int)id;
            return weaponButtons != null && index >= 0 && index < weaponButtons.Length &&
                weaponButtons[index] != null && weaponButtons[index].gameObject.activeInHierarchy &&
                SupplyUiCenter(weaponButtons[index].transform as RectTransform, out at);
        }

        bool SupplyRoster(SupplyReceipt receipt, out Vector2 at)
        {
            at = default;
            int seat = BattleApi.Team(receipt.Team).IndexOf(receipt.Receiver);
            var bar = receipt.Team == 0 ? teamBarRed : teamBarBlue;
            if (bar == null || bar.segments == null || seat < 0 || seat >= bar.segments.Length) return false;
            var segment = bar.segments[seat];
            return segment != null && segment.root != null && segment.root.activeInHierarchy &&
                SupplyUiCenter(segment.root.transform as RectTransform, out at);
        }

        bool SupplyUiCenter(RectTransform rect, out Vector2 at)
        {
            at = default;
            if (rect == null) return false;
            Vector3 p = _canvasRect.InverseTransformPoint(rect.TransformPoint(rect.rect.center));
            at = new Vector2(p.x - _canvasRect.rect.xMin, p.y - _canvasRect.rect.yMin);
            return true;
        }

        static Vector2 ClampSupply(Vector2 pos, Vector2 size, float margin) =>
            new Vector2(Mathf.Clamp(pos.x, margin, size.x - margin), Mathf.Clamp(pos.y, margin, size.y - margin));
        static Vector2 SnapSupply(Vector2 p) => new Vector2(Mathf.Round(p.x), Mathf.Round(p.y));
        static Vector2 SupplyArc(Vector2 a, Vector2 b, Vector2 c, float t) =>
            Vector2.Lerp(Vector2.Lerp(a, b, t), Vector2.Lerp(b, c, t), t);
    }
}
