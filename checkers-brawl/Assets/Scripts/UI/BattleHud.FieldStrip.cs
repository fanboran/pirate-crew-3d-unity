using CheckersBrawl.Battle;
using CheckersBrawl.UI.Skin;
using CheckersBrawl.UI.Stick.Controls;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace CheckersBrawl.UI
{
    public sealed partial class BattleHud
    {
        // 视口、关卡形状、双方编制均可变。四个角和中央地图均保留原来的交互入口。
        readonly int[] _fieldCount = new int[2];
        readonly Image[] _sideStripes = new Image[2];
        readonly FieldPiece[,] _seatStates = new FieldPiece[2, MaxSegmentsPerTeam];
        RectTransform _mapFrame, _legend, _fieldViewport;
        Vector2 _lastFieldSize, _nativeMapSize;
        int _round = 1;
        TextMeshProUGUI _hpNumber;


        void EquipField()
        {
            if (badgeRing != null)
            {
                _mapFrame = badgeRing.transform.parent as RectTransform;
                var badge = badgeRing.rectTransform;
                badge.sizeDelta = new Vector2(0f, 4f);
                badge.anchoredPosition = new Vector2(0f, 1f);
                _objectiveRibbon = UiKit.CreatePanel("Round", _mapFrame, new Vector2(.5f, 0f),
                    new Vector2(.5f, 1f), new Vector2(0f, -2f), new Vector2(78f, 22f));
                _objectiveRibbon.gameObject.AddComponent<CanvasGroup>().blocksRaycasts = false;
                _objectiveCaption = UiKit.CreateText("Goal", _objectiveRibbon, "", UiSkin.Font.Body,
                    TextAlignmentOptions.Center, PixelSkin.PaperWhite, null, wrap: false);
                UiKit.Stretch(_objectiveCaption.rectTransform);
            }

            if (sideHint != null)
            {
                _legend = UiKit.CreatePanel("ControlLegend", sideHint.transform.parent, Vector2.right,
                    Vector2.right, new Vector2(-8f, 8f), new Vector2(162f, 52f));
                _legend.SetSiblingIndex(sideHint.transform.GetSiblingIndex());
                var gate = _legend.gameObject.AddComponent<CanvasGroup>();
                gate.blocksRaycasts = false;
                gate.interactable = false;
                sideHint.transform.SetParent(_legend, false);
                sideHint.raycastTarget = false;
                UiKit.Stretch(sideHint.rectTransform, 6f);
                if (sideHint is TextMeshProUGUI guide)
                {
                    guide.alignment = TextAlignmentOptions.Left;
                    guide.color = PixelSkin.PaperWhite;
                    guide.enableWordWrapping = true;
                    guide.overflowMode = TextOverflowModes.Overflow;
                    guide.lineSpacing = 2f;
                    guide.text = string.Empty;
                }
                _legend.gameObject.SetActive(false);
            }

            HideBattlePortrait(weaponPortrait);
            HideBattlePortrait(operationPortrait);
            if (weaponPanelRoot == null) return;
            var panel = (RectTransform)weaponPanelRoot.transform;
            _fieldViewport = panel.parent as RectTransform;
            UiKit.EnsurePanel(panel, PixelTone.Frame);
            var label = UiKit.TitleLabelOf(panel);
            if (label != null) label.gameObject.SetActive(false);
            panel.anchoredPosition = new Vector2(8, 8);
            if (operationPanelRoot != null)
            {
                var operation = (RectTransform)operationPanelRoot.transform;
                operation.anchoredPosition = panel.anchoredPosition;

            }
            _hpNumber = UiKit.CreateText("Vitality", panel, "", UiSkin.Font.Hint, TextAlignmentOptions.Left,
                PixelSkin.PaperWhite, null, wrap: false);

            // 战斗六枚方钮统一替换为主库 1:1 原生像素图标（14×14 行动/相机、12×12 确认/取消）。
            UiIcons.SetButtonGlyph(throwSelfButton, "cmd_jump", 14);
            UiIcons.SetButtonGlyph(endGoButton, "cmd_end_turn", 14);
            UiIcons.SetButtonGlyph(centerButton, "cmd_center", 14);
            UiIcons.SetButtonGlyph(overviewButton, "cmd_overview", 14);
            UiIcons.SetButtonGlyph(confirmOperationButton, "cmd_confirm", 12);
            UiIcons.SetButtonGlyph(cancelOperationButton, "cmd_cancel", 12);
            RefreshConfirmDialogButtons();
        }

        void RefreshConfirmDialogButtons()
        {
            UiIcons.ApplyButtonIcon(confirmOkButton, "cmd_confirm", 12);
            UiIcons.ApplyButtonIcon(confirmCancelButton, "cmd_cancel", 12);
            if (confirmOkButton != null && confirmOkButton.transform.parent is RectTransform row)
            {
                float rowW = UiIcons.FitHorizontalButtonRow(row, minWidth: 134f);
                if (confirmCard != null && confirmCard.sizeDelta.x < rowW + 26f)
                    confirmCard.sizeDelta = new Vector2(Mathf.Ceil((rowW + 26f) * 0.5f) * 2f, confirmCard.sizeDelta.y);
            }
        }

        static void HideBattlePortrait(PawnPortraitAnimator portrait)
        {
            // 真棋子仍在战场中。战术坞不生成替代图，也不为旧头像匣预留空宽。
            if (portrait != null && portrait.transform.parent != null)
                portrait.transform.parent.gameObject.SetActive(false);
        }

        const float RackSlotHeight = 38f;
        const float RackGap = 2f;
        const float RackPagerWidth = 16f;
        readonly System.Collections.Generic.List<RackEntry> _rackItems =
            new System.Collections.Generic.List<RackEntry>(24);
        BattleUnitView _rackOwner;
        int _rackPage;
        RectTransform _rackGrid;
        Button _rackPrevious, _rackNext;
        CanvasGroup _rackPreviousGate, _rackNextGate;
        TextMeshProUGUI _rackPageText;

        readonly struct RackEntry
        {
            public readonly Button Button;
            public readonly int WeaponIndex;
            public RackEntry(Button button, int weaponIndex)
            {
                Button = button;
                WeaponIndex = weaponIndex;
            }
        }

        readonly struct RackPlan
        {
            public readonly float Width, Height, RowLeft, RowTop, RowWidth, Slot;
            public readonly bool Compact, Paged;
            public readonly int Capacity, Pages;
            public RackPlan(float width, float height, float rowLeft, float rowTop, float rowWidth,
                float slot, bool compact, bool paged, int capacity, int pages)
            {
                Width = width; Height = height; RowLeft = rowLeft; RowTop = rowTop; RowWidth = rowWidth;
                Slot = slot; Compact = compact; Paged = paged; Capacity = capacity; Pages = pages;
            }
        }

        // 仅消费实际画布与当前库存；缩放档变化没有第二套固定宽度。
        static RackPlan PlanRack(float canvasWidth, float canvasHeight, float commandReserve, bool dice, int entries)
        {
            float limit = CommandWidthBudget(canvasWidth, commandReserve);
            bool compact = limit < 158f || canvasHeight < 160f;
            const float rowLeft = 5f;
            float rowTop = compact ? 32f : 24f;
            float right = compact ? 5f : 57f;
            float slot = dice ? 38f : 28f;
            float filled = Mathf.Max(1, entries) * (slot + RackGap) - RackGap;
            // 空库存不把外框拉满，所有道具都拿齐时才用到完整行。
            float width = Mathf.Min(limit, Mathf.Max(compact ? 106f : 149f, rowLeft + filled + right));
            float rowWidth = width - rowLeft - right;
            int plain = Mathf.Max(1, Mathf.FloorToInt((rowWidth + RackGap) / (slot + RackGap)));
            bool paged = entries > plain;
            float available = rowWidth - (paged ? 2f * (RackPagerWidth + RackGap) : 0f);
            int capacity = Mathf.Max(1, Mathf.FloorToInt((available + RackGap) / (slot + RackGap)));
            int pages = Mathf.Max(1, (entries + capacity - 1) / capacity);
            return new RackPlan(width, rowTop + RackSlotHeight + 5f, rowLeft, rowTop, rowWidth,
                slot, compact, paged, capacity, pages);
        }

        static float CommandWidthBudget(float canvasWidth, float commandReserve) =>
            Mathf.Min(588f, Mathf.Max(66f, Mathf.Floor(canvasWidth - 8f - commandReserve)));

        void CacheRack(BattleUnitView unit)
        {
            if (!_rackOwner.Equals(unit))
            {
                _rackOwner = unit;
                _rackPage = 0;
            }
            _rackItems.Clear();
            for (int i = 0; i < weaponButtons.Length; i++)
            {
                var button = weaponButtons[i];
                if (button != null && button.gameObject.activeSelf && button.interactable)
                    _rackItems.Add(new RackEntry(button, i));
            }
            foreach (var die in _diceButtons)
                if (die != null && die.gameObject.activeSelf && die.interactable)
                    _rackItems.Add(new RackEntry(die, -1));
        }

        void EnsureRackControls(RectTransform panel, RectTransform grid)
        {
            if (_rackPrevious != null) return;
            var box = grid.GetComponent<HorizontalLayoutGroup>();
            if (box != null) box.enabled = false;
            var stamp = UiKit.CreateRect("OrderDivider", panel);
            var image = stamp.gameObject.AddComponent<Image>();
            image.color = PixelSkin.Ink;
            image.raycastTarget = false;

            Button PageArrow(string name, string iconKey, int step, out CanvasGroup gate)
            {
                var button = SketchButton.Create(panel, name, Vector2.up, Vector2.up,
                    Vector2.zero, new Vector2(RackPagerWidth, 28f), null, string.Empty, UiSkin.Font.Body);
                gate = button.gameObject.AddComponent<CanvasGroup>();
                // 单页隐藏是视觉/输入态，不拆卸 Graphic。换回窄画布的首帧也得能立即点。
                button.image.canvasRenderer.cullTransparentMesh = false;
                UiIcons.SetButtonGlyph(button, iconKey, 10);
                button.onClick.AddListener(() => { _rackPage += step; FitOrders(); });
                return button;
            }
            _rackPrevious = PageArrow("InventoryPrevious", "cmd_prev", -1, out _rackPreviousGate);
            _rackNext = PageArrow("InventoryNext", "cmd_next", 1, out _rackNextGate);
            _rackPageText = UiKit.CreateText("InventoryPage", panel, "", UiSkin.Font.Hint,
                TextAlignmentOptions.Center, PixelSkin.PaperWhite, null, wrap: false);
        }

        void FitOrders()
        {
            if (weaponPanelRoot == null || weaponButtons == null || weaponButtons.Length == 0 ||
                weaponButtons[0] == null || _hpNumber == null) return;
            var panel = (RectTransform)weaponPanelRoot.transform;
            if (_rackGrid == null) _rackGrid = weaponButtons[0].transform.parent as RectTransform;
            if (_rackGrid == null) return;
            EnsureRackControls(panel, _rackGrid);

            Vector2 size = FieldSize;
            if (size.x <= 0 || size.y <= 0) return;
            float reserved = _legend != null ? BattleGuideRules.PlaceAt(size.x, size.y).CommandReserve : 45f;
            var plan = PlanRack(size.x, size.y, reserved, BattleApi.CurrentDiceSet != null, _rackItems.Count);
            _rackPage = Mathf.Clamp(_rackPage, 0, plan.Pages - 1);
            panel.sizeDelta = new Vector2(plan.Width, plan.Height);
            LayoutRackHeader(panel, plan);

            float inset = plan.Paged ? RackPagerWidth + RackGap : 0f;
            UiKit.PlaceTopLeft(_rackGrid, plan.RowLeft + inset, plan.RowTop,
                new Vector2(plan.RowWidth - inset * 2f, RackSlotHeight));

            foreach (var button in weaponButtons)
                if (button != null) button.gameObject.SetActive(false);
            foreach (var button in _diceButtons)
                if (button != null) button.gameObject.SetActive(false);
            int first = _rackPage * plan.Capacity;
            int last = Mathf.Min(_rackItems.Count, first + plan.Capacity);
            for (int i = first; i < last; i++)
            {
                var entry = _rackItems[i];
                var slot = (RectTransform)entry.Button.transform;
                if (slot.parent != _rackGrid) slot.SetParent(_rackGrid, false);
                UiKit.PlaceTopLeft(slot, (i - first) * (plan.Slot + RackGap), 0f,
                    new Vector2(plan.Slot, RackSlotHeight));
                entry.Button.gameObject.SetActive(true);
                if (entry.WeaponIndex >= 0)
                    LayoutRackItem(slot, entry.WeaponIndex, plan.Slot);
            }

            UiKit.PlaceTopLeft((RectTransform)_rackPrevious.transform, plan.RowLeft, plan.RowTop + 4f,
                new Vector2(RackPagerWidth, 28f));
            UiKit.PlaceTopLeft((RectTransform)_rackNext.transform, plan.RowLeft + plan.RowWidth - RackPagerWidth,
                plan.RowTop + 4f, new Vector2(RackPagerWidth, 28f));
            SetRackArrow(_rackPrevious, _rackPreviousGate, plan.Paged, _rackPage > 0);
            SetRackArrow(_rackNext, _rackNextGate, plan.Paged, _rackPage + 1 < plan.Pages);
            bool showPage = plan.Paged && !plan.Compact && plan.Width >= 212f;
            _rackPageText.gameObject.SetActive(showPage);
            if (showPage)
            {
                _rackPageText.text = $"{_rackPage + 1}/{plan.Pages}";
                UiKit.PlaceTopLeft(_rackPageText.rectTransform,
                    plan.Width - 38f, 3f, new Vector2(34f, 14f));
            }

            FitRackDiceTabs(plan.Width);
        }

        static void SetRackArrow(Button button, CanvasGroup gate, bool shown, bool canStep)
        {
            gate.alpha = shown ? 1f : 0f;
            gate.blocksRaycasts = shown;
            gate.interactable = shown;
            button.interactable = shown && canStep;
            if (!shown && EventSystem.current != null && EventSystem.current.currentSelectedGameObject == button.gameObject)
                EventSystem.current.SetSelectedGameObject(null);
        }

        void LayoutRackItem(RectTransform slot, int index, float width)
        {
            if (slot.Find("WeaponIcon") is RectTransform icon)
                UiKit.PlaceTopLeft(icon, Mathf.Floor((width - 20f) * .5f), 3f, new Vector2(20, 20));
            if (weaponAmmoTexts == null || index >= weaponAmmoTexts.Length ||
                !(weaponAmmoTexts[index] is TextMeshProUGUI ammo)) return;
            int size = ammo.text.Length > 2 ? UiSkin.Font.Tiny : UiSkin.Font.Hint;
            if (ammo.fontSize != size)
            {
                ammo.font = UiKit.ResolvePixelFont(size, ammo.font);
                ammo.fontSize = size;
            }
            ammo.alignment = TextAlignmentOptions.Center;
            ammo.overflowMode = TextOverflowModes.Overflow;
            UiKit.PlaceTopLeft(ammo.rectTransform, 1f, 23f, new Vector2(width - 2f, 11f));
        }


        void LayoutRackHeader(RectTransform panel, RackPlan plan)
        {
            float width = plan.Width;
            float action = plan.Compact ? 20f : 22f;
            float end = width - action - 5f;
            float jump = end - action - 2f;
            float actionTop = plan.Compact ? 4f : plan.RowTop + 6f;
            if (unitNameText != null)
                UiKit.PlaceTopLeft(unitNameText.rectTransform, 6f, 3f, new Vector2(44f, 14f));
            if (unitHpBar?.track != null)
                UiKit.PlaceTopLeft(unitHpBar.track.rectTransform, plan.Compact ? 6f : 51f,
                    plan.Compact ? 18f : 6f, new Vector2(plan.Compact ? 19f : 41f, 9f));
            int hpSize = plan.Compact ? UiSkin.Font.Tiny : UiSkin.Font.Hint;
            if (_hpNumber.fontSize != hpSize)
            {
                _hpNumber.font = UiKit.ResolvePixelFont(hpSize, _hpNumber.font);
                _hpNumber.fontSize = hpSize;
            }
            UiKit.PlaceTopLeft(_hpNumber.rectTransform, plan.Compact ? 27f : 96f,
                plan.Compact ? 14f : 3f, new Vector2(plan.Compact ? 32f : 44f, 14f));
            if (throwSelfButton != null)
                UiKit.PlaceTopLeft((RectTransform)throwSelfButton.transform, jump, actionTop, new Vector2(action, action));
            if (endGoButton != null)
                UiKit.PlaceTopLeft((RectTransform)endGoButton.transform, end, actionTop, new Vector2(action, action));
            if (weaponNameText != null)
            {
                weaponNameText.gameObject.SetActive(!plan.Compact && width >= 212f);
                UiKit.PlaceTopLeft(weaponNameText.rectTransform, 146f, 3f,
                    new Vector2(Mathf.Max(56f, width - 201f), 14f));
            }
            if (weaponDescText != null) weaponDescText.gameObject.SetActive(false);
            if (panel.Find("OrderDivider") is RectTransform split)
                UiKit.PlaceTopLeft(split, plan.RowLeft, plan.RowTop - 3f,
                    new Vector2(width - plan.RowLeft - 4f, 1f));
        }

        bool _rackNarrowDiceTabs;
        void FitRackDiceTabs(float width)
        {
            bool compact = width < 298f;
            bool pairing = _pairPrompt != null && _pairPrompt.gameObject.activeSelf;
            if (!compact)
            {
                if (_rackNarrowDiceTabs) RefreshSetTabs(pairing);
                if (pairing)
                {
                    var rect = (RectTransform)_pairPrompt.transform;
                    UiKit.SetAnchored(rect, new Vector2(0f, 1f), new Vector2(292f, 20f), new Vector2(2f, 37f));
                    var choice = BattleApi.SelectedDie;
                    if (choice != null) UiTextUtil.SetText(_pairPrompt.Label, $"已选 {DieLabel(choice.Kind)}    选第二颗    点此取消");
                }
                _rackNarrowDiceTabs = false;
                return;
            }
            _rackNarrowDiceTabs = true;
            if (pairing)
            {
                var rect = (RectTransform)_pairPrompt.transform;
                UiKit.PlaceTopLeft(rect, 2f, -22f, new Vector2(width - 4f, 20f));
                UiTextUtil.SetText(_pairPrompt.Label, "选第二颗 · 取消");
            }
            int count = 0;
            foreach (var tab in _setTabs)
                if (tab != null && tab.gameObject.activeSelf) count++;
            if (count == 0) return;
            float stride = Mathf.Floor((width - 4f) / count);
            int n = 0;
            for (int i = 0; i < _setTabs.Length; i++)
            {
                var tab = _setTabs[i];
                if (tab == null || !tab.gameObject.activeSelf) continue;
                UiKit.PlaceTopLeft((RectTransform)tab.transform, 2f + n++ * stride, -22f,
                    new Vector2(stride - 1f, 20f));
                int number = i + 1;
                foreach (var set in BattleApi.DiceSets)
                    if (set.InstanceId == _setIds[i]) { number = set.DiceSetNumber; break; }
                UiTextUtil.SetText(tab.Label, $"骰{number}");
            }
        }

        // 战斗框本身占用的区域与相机 HUD 可以不同；下单、翻页、操作窗共用这道边界。
        Vector2 FieldSize => _fieldViewport != null ? _fieldViewport.rect.size
            : _canvasRect != null ? _canvasRect.rect.size : new Vector2(960f, 540f);

        void FitOperationWindow(float width, float height, float commandReserve)
        {
            if (operationPanelRoot == null) return;
            var window = (RectTransform)operationPanelRoot.transform;
            float w = Mathf.Min(217f, CommandWidthBudget(width, commandReserve));
            // A short one-column HUD needs the second row of readouts, not extra padding.
            // Leave room directly above it for the same guide without moving the upper HUD.
            bool compactRows = width < 284f && height < 162f;
            window.sizeDelta = new Vector2(w, compactRows ? 59f : 76f);
            // 瞄准在窄画幅内换行而不是缩放整窗：图标边缘与文字仍落在同一个原生像素格。
            window.localScale = Vector3.one;
            void Put(MaskableGraphic part, float x, float y, float pw, float ph)
            {
                if (part != null) UiKit.PlaceTopLeft(part.rectTransform, x, y, new Vector2(pw, ph));
            }
            float half = Mathf.Floor(w * .5f);
            float row1 = compactRows ? 15f : 21f;
            float row2 = compactRows ? 28f : 37f;
            float actionRow = compactRows ? 36f : 51f;
            Put(operationPrimaryIcon, 6f, row1, 12f, 12f);
            Put(powerReadoutText, 21f, row1 - 2f, w - 42f, 15f);
            Put(operationStatusIcon, w - 21f, row1, 12f, 12f);
            Put(operationSecondaryIcon, 6f, row2, 12f, 12f);
            Put(elevationReadoutText, 21f, row2 - 2f, Mathf.Max(38f, half - 19f), 15f);
            Put(operationTertiaryIcon, half + 4f, row2, 12f, 12f);
            Put(yawReadoutText, half + 18f, row2 - 2f, Mathf.Max(23f, w - half - 21f), 15f);

            int count = operationGaugeSegments?.Length ?? 0;
            if (count > 0)
            {
                float segment = Mathf.Clamp(Mathf.Floor((w - 56f) / count) - 1f, 3f, 12f);
                for (int i = 0; i < count; i++)
                    if (operationGaugeSegments[i] != null &&
                        operationGaugeSegments[i].transform.parent is RectTransform gauge)
                        UiKit.PlaceTopLeft(gauge, 6f + i * (segment + 1f), actionRow + 6f, new Vector2(segment, 8f));
            }
            if (cancelOperationButton != null)
                UiKit.PlaceTopLeft((RectTransform)cancelOperationButton.transform, w - 48f, actionRow, new Vector2(20f, 20f));
            if (confirmOperationButton != null)
                UiKit.PlaceTopLeft((RectTransform)confirmOperationButton.transform, w - 26f, actionRow, new Vector2(20f, 20f));
        }

        bool _topMapCollapsed;
        const float ObjectiveNormalHeight = 22f;
        const float ObjectiveCompactHeight = 14f;

        void FitTopMap(float width, float height, bool showLegend)
        {
            if (_mapFrame == null) return;
            if (_nativeMapSize == Vector2.zero) _nativeMapSize = _mapFrame.sizeDelta;
            var inside = _nativeMapSize - new Vector2(12f, 14f);
            var rack = PlanRack(width, height, showLegend ? 211f : 45f, false, 0);
            // 顶部图框和回合条不得占用底部下单热区。空间不够显示有用底图时，
            // 利用原远景按钮查看战场，顶部仍显示回合、目标和双方棋列。
            float rackTop = 8f + Mathf.Max(76f, rack.Height);
            float available = height + _mapFrame.anchoredPosition.y - rackTop - 4f;
            float mapHeight = available - ObjectiveNormalHeight - 2f;
            _topMapCollapsed = mapHeight < 38f;
            if (_topMapCollapsed)
                _mapFrame.sizeDelta = Vector2.zero;
            else
            {
                float contentHeight = Mathf.Min(mapHeight - 14f, Mathf.Max(48f, height * .24f - 14f));
                float factor = Mathf.Min(1f, contentHeight / Mathf.Max(inside.y, 1f));
                _mapFrame.sizeDelta = new Vector2(Mathf.Round(inside.x * factor * .5f) * 2f + 12f,
                    Mathf.Round(inside.y * factor) + 14f);
            }
            SetMapPart("Plate", !_topMapCollapsed);
            SetMapPart("MinimapContent", !_topMapCollapsed);
            // 独立的徽条随实际小地图收折，不把回合/目标读数一起隐藏。
            if (badgeRing != null) badgeRing.gameObject.SetActive(!_topMapCollapsed);
            if (_objectiveCaption != null)
            {
                int size = _topMapCollapsed ? UiSkin.Font.Hint : UiSkin.Font.Body;
                if (_objectiveCaption.fontSize != size)
                {
                    _objectiveCaption.font = UiKit.ResolvePixelFont(size, _objectiveCaption.font);
                    _objectiveCaption.fontSize = size;
                }
                LayoutObjectiveRibbon(width);
            }
        }

        void SetMapPart(string name, bool visible)
        {
            Transform part = _mapFrame.Find(name);
            if (part != null && part.gameObject.activeSelf != visible) part.gameObject.SetActive(visible);
        }

        void LayoutField(float width, float height)
        {
            bool showHint = _legend != null && width >= 520f && height >= ShortCanvasHeight;
            FitTopMap(width, height, showHint);
            ArrangeSide(teamBarRed, 0);
            ArrangeSide(teamBarBlue, 1);
            var dock = BattleGuideRules.PlaceAt(width, height);
            FitOperationWindow(width, height, _legend != null ? dock.CommandReserve : 45f);
            float right = _legend != null ? dock.CameraRight : -8f;
            RefreshBattleGuide(force: true);
            if (centerButton != null)
                UiKit.SetAnchored((RectTransform)centerButton.transform, Vector2.right,
                    new Vector2(24, 24), new Vector2(right, 8));
            if (overviewButton != null)
                UiKit.SetAnchored((RectTransform)overviewButton.transform, Vector2.right,
                    new Vector2(24, 24), new Vector2(right, 34));
            FitOrders();
        }

        void ArrangeSide(TeamBarView bar, int side)
        {
            int count = _fieldCount[side];
            if (bar?.segmentRoot == null || count == 0 || bar.segments == null) return;
            RectTransform root = bar.segmentRoot;
            float mapEdge = _topMapCollapsed ? 4f : _mapFrame == null ? 68f : Mathf.Round(_mapFrame.rect.width * .5f);
            Vector2 field = FieldSize;
            float span = field.x <= 0 ? 960 : field.x;
            float unit = Mathf.Clamp(Mathf.Floor((span * .5f - mapEdge - 16) / count), _topMapCollapsed ? 9f : 21f, 48f);
            float h = _topMapCollapsed ? 13f : unit < 35f || field.y < 340 ? 38f : 52f;
            root.anchoredPosition = new Vector2((side == 0 ? -1f : 1f) * (mapEdge - 1), _topMapCollapsed ? -21f : -11f);
            root.sizeDelta = new Vector2(unit * count + 8f, h);
            if (_sideStripes[side] == null)
            {
                var stripe = UiKit.CreateRect("TurnEdge", root);
                var edge = stripe.gameObject.AddComponent<Image>();
                edge.raycastTarget = false;
                _sideStripes[side] = edge;
            }
            UiKit.PlaceTopLeft(_sideStripes[side].rectTransform, side == 0 ? 1f : root.sizeDelta.x - 5,
                2f, new Vector2(4f, h - 4f));
            for (int i = 0; i < count; i++)
            {
                var slot = bar.segments[i];
                if (slot?.root == null) continue;
                var rect = (RectTransform)slot.root.transform;
                UiKit.PlaceTopLeft(rect, (side == 0 ? 6f : 2f) + i * unit, 3f, new Vector2(unit, h - 6f));
                if (_seatStates[side, i] != null) continue;
                var plate = UiKit.CreateRect("Seat", rect);
                UiKit.Stretch(plate);
                _seatStates[side, i] = plate.gameObject.AddComponent<FieldPiece>();
                var meter = UiKit.CreateRect("Vitality", rect);
                meter.anchorMin = Vector2.zero;
                meter.anchorMax = Vector2.right;
                meter.pivot = new Vector2(.5f, 0f);
                meter.sizeDelta = new Vector2(-8f, 5f);
                meter.anchoredPosition = new Vector2(0, 4);
                if (slot.ghost != null) slot.ghost.transform.SetParent(meter, false);
                if (slot.fill != null) slot.fill.transform.SetParent(meter, false);
            }
        }

        void RefreshSeats()
        {
            var selected = BattleApi.Selection.Unit;
            var activeTeam = BattleApi.CurrentTeam;
            for (int team = 0; team < 2; team++)
            {
                if (_sideStripes[team] != null)
                    _sideStripes[team].color = activeTeam.IsBound && activeTeam.TeamIndex == team
                        ? UiSkin.TeamFill(team) : PixelSkin.Theme.Face;
                for (int i = 0; i < _fieldCount[team]; i++)
                {
                    var art = _seatStates[team, i];
                    if (art == null || !_unitBySegment.TryGetValue(SegmentKey(team, i), out var pawn)) continue;
                    art.ShowSlot(pawn.Alive, selected.IsValid && selected.Equals(pawn), BattleApi.HasCrown(pawn));
                }
            }
        }

        int _objectiveRibbonWidth = 78;

        void LayoutObjectiveRibbon(float width)
        {
            if (_objectiveRibbon == null) return;
            _objectiveRibbon.sizeDelta = new Vector2(_topMapCollapsed ? Mathf.Min(_objectiveRibbonWidth, width - 8f)
                : _objectiveRibbonWidth, _topMapCollapsed ? ObjectiveCompactHeight : ObjectiveNormalHeight);
        }

        void RefreshObjective()
        {
            if (_objectiveCaption == null) return;
            var goal = BattleApi.Objective;
            string status = $"回合  {_round:D2}";
            int w = 78;
            if (goal.GuardFirst) { status += "   保红冠"; w += 48; }
            if (goal.EnemyCrowns > 0)
            {
                status += $"   夺蓝冠 {goal.EnemyCrowns - BattleApi.CrownsLeft}/{goal.EnemyCrowns}";
                w += 70;
            }
            _objectiveRibbonWidth = w;
            LayoutObjectiveRibbon(FieldSize.x);
            _objectiveCaption.text = status;
        }
    }
}
