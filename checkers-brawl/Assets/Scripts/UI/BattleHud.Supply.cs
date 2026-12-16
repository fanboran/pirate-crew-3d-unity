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
        const float SupplyLift = 6f;
        const float SupplyGap = 5f;
        // 仅冒险里的人类队伍需要区分本场补给与战后战利品；不是新的奖励种类。
        const string TemporarySupply = "仅本场";

        struct SupplyShownItem
        {
            public WeaponId Id;
            public int Number, Total, CopiesSoFar;
        }

        sealed class SupplyReceipt
        {
            public BattleUnitView Receiver;
            public bool ShowLifetime;
            public Vector2 Plate;
            public Vector2 IconOffset => new Vector2(18f - Plate.x * .5f, 0f);
            public int Team;
            public readonly List<SupplyShownItem> Items = new List<SupplyShownItem>(3);
            public RectTransform Root, Face, IconDock, Trail;
            public CanvasGroup Fade;
            public TextMeshProUGUI Name, Order;
            public Image Icon, Glint, Tail;
            public int Index = -1;
            public float Age;
            public Vector2 Head, Start, End;
            public Rect CrewSpace;
            public Renderer[] PawnMeshes;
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
            r.ShowLifetime = BattleApi.IsPlayerRunBattle && collector.TeamIndex == 0;
            r.Plate = new Vector2(r.ShowLifetime ? 110f : 86f, 34f);
            r.Root.sizeDelta = r.Plate;
            if (collector.Focus != null)
                r.PawnMeshes = collector.Focus.GetComponentsInChildren<Renderer>(true);
            r.Fade = r.Root.gameObject.AddComponent<CanvasGroup>();
            r.Fade.alpha = 0;
            r.Trail = UiKit.CreateRect("PickupTrailingPixel", r.Root);
            r.Tail = SupplyImage(r.Trail, UiSkin.TeamText(r.Team));
            r.Tail.enabled = false;

            r.Face = UiKit.CreateRect("OpenLootFace", r.Root);
            UiKit.Stretch(r.Face);
            UiKit.EnsurePanel(r.Face, PixelTone.Frame).raycastTarget = false;
            var notch = UiKit.CreateRect("PickerAccent", r.Face);
            UiKit.PlaceTopLeft(notch, 32, 3, new Vector2(11, 2));
            SupplyImage(notch, UiSkin.TeamText(r.Team));

            r.IconDock = UiKit.CreateRect("LightArtWell", r.Root);
            SupplyImage(r.IconDock, new Color32(234, 210, 158, 255));
            var icon = UiKit.CreateRect("InventoryIcon", r.IconDock);
            UiKit.SetAnchored(icon, Vector2.one * .5f, new Vector2(20, 20), Vector2.zero);
            r.Icon = SupplyImage(icon, Color.white);
            r.Icon.preserveAspect = true;
            r.Glint = UiKit.CreateFocusRing("PocketGlint", r.IconDock);

            r.Name = SupplyInkText(r.Face, "RealItemName", UiSkin.Font.Body);
            r.Order = SupplyInkText(r.Face, "ShowPosition", UiSkin.Font.Hint);
            UiKit.PlaceTopLeft(r.Name.rectTransform, 32, 5, new Vector2(50, 18));
            UiKit.PlaceTopLeft(r.Order.rectTransform, 32, 19, new Vector2(r.Plate.x - 36f, 14));
            return r;
        }

        static Image SupplyImage(RectTransform rect, Color color)
        {
            var image = rect.gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        static TextMeshProUGUI SupplyInkText(RectTransform parent, string name, int size)
        {
            var t = UiKit.CreateText(name, parent, "", size, TextAlignmentOptions.Left,
                PixelSkin.PaperWhite, null, wrap: false);
            // 短字条按原生行高留足；不能让 Ellipsis 因盒子过矮裁空整行。
            t.overflowMode = TextOverflowModes.Overflow;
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
                r.Face.gameObject.SetActive(true);
                UiKit.SetAnchored(r.IconDock, Vector2.one * .5f, new Vector2(25, 25), r.IconOffset);
                r.Icon.sprite = PawnPortraitAnimator.GetOrCreateWeaponIconSprite(item.Id);
                r.Icon.enabled = r.Icon.sprite != null;
                r.Name.text = UiTextRules.WeaponName(item.Id);
                string order = item.Total > 1 ? $"{item.Number}/{item.Total}" : "";
                if (r.ShowLifetime) order = order.Length == 0 ? TemporarySupply : TemporarySupply + " " + order;
                if (order.Length == 0) order = "拾获";
                if (item.CopiesSoFar > 1) order += (r.ShowLifetime ? " ×" : "  ×") + item.CopiesSoFar;
                r.Order.text = order;
            }

            PositionSupplyHead(r, size);
            if (t < SupplyReadSeconds)
            {
                // 头顶短抬后停读。每件从相同的视觉锚逐个显露，重复件也完成自己的节拍。
                float enter = Mathf.Clamp01(t / .115f);
                float lift = 1f - (1f - enter) * (1f - enter);
                r.Root.anchoredPosition = SnapSupply(r.Head + Vector2.up * (SupplyLift * (1f - lift)));
                var plate = SupplyAt(r.Root.anchoredPosition, r.Plate);
                r.Fade.alpha = r.World && r.CrewSpace.Overlaps(plate) ? 0f : Mathf.Clamp01(t / .054f);
                return;
            }
            if (!r.Departed)
            {
                r.Departed = true;
                r.Face.gameObject.SetActive(false);
                UiKit.SetAnchored(r.IconDock, Vector2.one * .5f, new Vector2(25, 25), Vector2.zero);
                r.Start = SnapSupply(r.Head + r.IconOffset);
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
            // 屏幕移交像在棋子后面飞过，不用无深度 UI 贴到棋子或血条上。
            bool behindPawn = r.World &&
                r.CrewSpace.Overlaps(SupplyAt(r.Root.anchoredPosition, new Vector2(26, 26)));
            r.Fade.alpha = behindPawn ? 0f : r.OwnWeaponSlot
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
            receipt.World = receipt.Receiver.IsValid && receipt.Receiver.Alive && _supplyView != null &&
                TrySupplyCrewSpace(receipt, size, out receipt.CrewSpace);
            var drawable = Rect.MinMaxRect(9f, 23f, size.x - 9f, size.y - 48f);
            if (receipt.World && TrySupplyPlate(drawable, receipt.CrewSpace, receipt.Plate, out receipt.Head))
                return;

            // 视野夹不起整块标牌就移到己方棋列下，不把“头上”钳成挡在头上。
            if (!SupplyRoster(receipt, out Vector2 tag))
                tag = new Vector2(size.x * (receipt.Team == 0 ? .25f : .75f), size.y - 30f);
            var dock = tag - Vector2.up * 53f;
            float margin = receipt.Plate.x * .5f + 6f;
            receipt.Head = SnapSupply(new Vector2(
                Mathf.Clamp(dock.x, margin, size.x - margin), Mathf.Clamp(dock.y, 24f, size.y - 33f)));
        }

        bool TrySupplyCrewSpace(SupplyReceipt r, Vector2 size, out Rect occupied)
        {
            occupied = default;
            Vector3 root = r.Receiver.Position;
            if (!SupplyProject(root, size, out var anchor) || anchor.x < 0 || anchor.x > size.x ||
                anchor.y < 0 || anchor.y > size.y)
                return false;

            var body = new Bounds(root + Vector3.up * .55f, new Vector3(1f, 1.7f, 1f));
            bool found = false;
            if (r.PawnMeshes != null)
                foreach (var m in r.PawnMeshes)
                {
                    if (m == null || !m.enabled || !m.gameObject.activeInHierarchy ||
                        !(m is MeshRenderer || m is SkinnedMeshRenderer) || m.bounds.size.sqrMagnitude > 22f)
                        continue;
                    if (!found) body = m.bounds; else body.Encapsulate(m.bounds);
                    found = true;
                }

            var low = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
            var high = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
            for (int x = -1; x <= 1; x += 2)
            for (int y = -1; y <= 1; y += 2)
            for (int z = -1; z <= 1; z += 2)
                IncludeSupplyPoint(body.center + Vector3.Scale(body.extents, new Vector3(x, y, z)),
                    size, ref low, ref high);

            // 头顶血条是独立世界物件，不在单位 Renderer 子树。按 SelectionHealthBar 的
            // 同一视觉高度、宽高和相机朝向投影；顶冠及像素吸附也预留空间。
            float pixel = PixelScaleContract.ArtPixelMeters;
            var hp = root + Vector3.up * (CameraFraming.UnitVisualHeight + .20f);
            var dx = _supplyView.transform.right * ((HealthBarRules.BarWidthPixels * .5f + 2f) * pixel);
            var dy = _supplyView.transform.up * ((HealthBarRules.BarHeightPixels * .5f + 2f) * pixel);
            IncludeSupplyPoint(hp - dx - dy, size, ref low, ref high);
            IncludeSupplyPoint(hp + dx + dy + _supplyView.transform.up * (19f * pixel), size, ref low, ref high);
            if (float.IsInfinity(low.x)) return false;
            occupied = Rect.MinMaxRect(low.x - 3f, low.y - 3f, high.x + 3f, high.y + 3f);
            return true;
        }

        void IncludeSupplyPoint(Vector3 world, Vector2 size, ref Vector2 low, ref Vector2 high)
        {
            if (!SupplyProject(world, size, out var p)) return;
            low = Vector2.Min(low, p);
            high = Vector2.Max(high, p);
        }

        bool SupplyProject(Vector3 world, Vector2 size, out Vector2 point)
        {
            var p = _supplyView.WorldToViewportPoint(world);
            var uv = PixelScaleContract.ViewToZoomed(new Vector2(p.x, p.y), Vector2.one * .5f,
                Mathf.Max(1f, PixelartZoom.Current));
            point = Vector2.Scale(uv, size);
            return p.z > 0f;
        }

        // 可离线执行的纯布局约束：正上放不下才取头侧；整张牌与上抬扫过区均须与血条/棋体留空。
        static bool TrySupplyPlate(Rect drawable, Rect blocked, Vector2 plate, out Vector2 center)
        {
            Vector2 half = plate * .5f;
            if (drawable.width < plate.x || drawable.height < plate.y + SupplyLift)
            {
                center = default;
                return false;
            }
            float x = Mathf.Clamp(blocked.center.x, drawable.xMin + half.x, drawable.xMax - half.x);
            center = SnapSupply(new Vector2(x, blocked.yMax + SupplyGap + half.y));
            if (SupplyFits(drawable, blocked, plate, center)) return true;
            float y = Mathf.Clamp(blocked.yMax + half.y * .45f,
                drawable.yMin + half.y, drawable.yMax - half.y - SupplyLift);
            float left = blocked.xMin - SupplyGap - half.x;
            float right = blocked.xMax + SupplyGap + half.x;
            bool rightFirst = drawable.xMax - blocked.xMax >= blocked.xMin - drawable.xMin;
            center = SnapSupply(new Vector2(rightFirst ? right : left, y));
            if (SupplyFits(drawable, blocked, plate, center)) return true;
            center = SnapSupply(new Vector2(rightFirst ? left : right, y));
            return SupplyFits(drawable, blocked, plate, center);
        }

        static Rect SupplyAt(Vector2 center, Vector2 size) => new Rect(center - size * .5f, size);

        static bool SupplyFits(Rect drawable, Rect blocked, Vector2 plate, Vector2 center)
        {
            var swept = SupplyAt(center, plate);
            swept.yMax += SupplyLift;
            return swept.xMin >= drawable.xMin && swept.xMax <= drawable.xMax &&
                swept.yMin >= drawable.yMin && swept.yMax <= drawable.yMax && !swept.Overlaps(blocked);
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
