using CheckersBrawl.Battle;
using CheckersBrawl.UI.Skin;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CheckersBrawl.UI
{
    public sealed partial class BattleHud
    {
        // 视口、关卡形状、双方编制均可变。四个角和中央地图均保留原来的交互入口。
        readonly int[] _fieldCount = new int[2];
        readonly Image[] _sideStripes = new Image[2];
        readonly FieldPiece[,] _portraits = new FieldPiece[2, MaxSegmentsPerTeam];
        RectTransform _mapFrame, _legend;
        Vector2 _lastFieldSize, _nativeMapSize;
        int _round = 1;
        TextMeshProUGUI _hpNumber;
        FieldPiece _orderPawn, _aimPawn;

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
                _legend.gameObject.AddComponent<CanvasGroup>().blocksRaycasts = false;
                sideHint.transform.SetParent(_legend, false);
                UiKit.Stretch(sideHint.rectTransform, 4f);
                if (sideHint is TextMeshProUGUI guide)
                {
                    guide.alignment = TextAlignmentOptions.Center;
                    guide.color = PixelSkin.PaperWhite;
                    guide.lineSpacing = 4;
                    guide.text = "左键选棋   /   右键旋转\nWASD 移动   /   滚轮缩放";
                }
            }

            _orderPawn = Portrait(weaponPortrait);
            _aimPawn = Portrait(operationPortrait);
            if (weaponPanelRoot == null) return;
            var panel = (RectTransform)weaponPanelRoot.transform;
            UiKit.EnsurePanel(panel, PixelTone.Frame);
            var label = UiKit.TitleLabelOf(panel);
            if (label != null) label.gameObject.SetActive(false);
            panel.anchoredPosition = new Vector2(8, 8);
            if (operationPanelRoot != null)
                ((RectTransform)operationPanelRoot.transform).anchoredPosition = panel.anchoredPosition;
            if (weaponPortrait != null)
                UiKit.PlaceTopLeft((RectTransform)weaponPortrait.transform.parent, 7, 7, new Vector2(60, 60));
            if (unitNameText != null) UiKit.PlaceTopLeft(unitNameText.rectTransform, 75, 8, new Vector2(41, 14));
            if (unitHpBar?.track != null)
                UiKit.PlaceTopLeft(unitHpBar.track.rectTransform, 117, 9, new Vector2(67, 12));
            _hpNumber = UiKit.CreateText("Vitality", panel, "", UiSkin.Font.Hint, TextAlignmentOptions.Left,
                PixelSkin.PaperWhite, null, wrap: false);
            UiKit.PlaceTopLeft(_hpNumber.rectTransform, 189, 8, new Vector2(52, 14));
        }

        static FieldPiece Portrait(PawnPortraitAnimator old)
        {
            if (old == null) return null;
            // 只关闭旧动画图层，不改变原场景的挂载、遮罩或输入区。
            old.gameObject.SetActive(false);
            var view = UiKit.CreateRect("LivePawn", old.transform.parent);
            UiKit.Stretch(view, 3);
            view.gameObject.AddComponent<RectMask2D>();
            var art = UiKit.CreateRect("Shape", view);
            UiKit.Stretch(art);
            var piece = art.gameObject.AddComponent<FieldPiece>();
            piece.ShowPortrait(0);
            return piece;
        }

        void FitOrders()
        {
            if (weaponPanelRoot == null || weaponButtons == null || weaponButtons.Length == 0 ||
                weaponButtons[0] == null || _hpNumber == null) return;
            var panel = (RectTransform)weaponPanelRoot.transform;
            var grid = (RectTransform)weaponButtons[0].transform.parent;
            int actions = 0;
            foreach (var button in weaponButtons)
                if (button != null && button.gameObject.activeSelf) actions++;
            bool dice = BattleApi.CurrentDiceSet != null;
            float width = Mathf.Max(dice ? 296f : 232f, 144f + 30f * actions);
            panel.sizeDelta = new Vector2(width, 74f);
            UiKit.PlaceTopLeft(grid, 75, 32, new Vector2(width - 146, 28));
            if (throwSelfButton != null)
                UiKit.PlaceTopLeft((RectTransform)throwSelfButton.transform, width - 66, 32, new Vector2(28, 28));
            if (endGoButton != null)
                UiKit.PlaceTopLeft((RectTransform)endGoButton.transform, width - 36, 32, new Vector2(28, 28));
            if (weaponNameText != null)
                UiKit.PlaceTopLeft(weaponNameText.rectTransform, 232, 8, new Vector2(56f, 14f));
            if (weaponDescText != null) weaponDescText.gameObject.SetActive(false);
            if (weaponNameText != null) weaponNameText.gameObject.SetActive(width >= 296);
            var split = panel.Find("OrderDivider") as RectTransform;
            if (split == null)
            {
                split = UiKit.CreateRect("OrderDivider", panel);
                var shade = split.gameObject.AddComponent<Image>();
                shade.color = PixelSkin.Ink;
                shade.raycastTarget = false;
            }
            UiKit.PlaceTopLeft(split, 75, 25, new Vector2(width - 83, 1));
        }

        void LayoutField(float width, float height)
        {
            if (_mapFrame != null)
            {
                if (_nativeMapSize == Vector2.zero) _nativeMapSize = _mapFrame.sizeDelta;
                var inside = _nativeMapSize - new Vector2(12f, 14f);
                // 相机贴图和碰撞映射不变。小视口只缩可见窗口，留出实际作战空间。
                float factor = Mathf.Min(1f, Mathf.Max(48f, height * .24f - 14f) / Mathf.Max(inside.y, 1f));
                _mapFrame.sizeDelta = new Vector2(Mathf.Round(inside.x * factor * .5f) * 2f + 12f,
                    Mathf.Round(inside.y * factor) + 14f);
            }
            ArrangeSide(teamBarRed, 0);
            ArrangeSide(teamBarBlue, 1);

            bool showHint = _legend != null && width >= 520f && height >= ShortCanvasHeight;
            if (_legend != null) _legend.gameObject.SetActive(showHint);
            float right = showHint ? -174f : -8f;
            if (centerButton != null)
                UiKit.SetAnchored((RectTransform)centerButton.transform, Vector2.right,
                    new Vector2(32, 25), new Vector2(right, 8));
            if (overviewButton != null)
                UiKit.SetAnchored((RectTransform)overviewButton.transform, Vector2.right,
                    new Vector2(32, 25), new Vector2(right, 35));
        }

        void ArrangeSide(TeamBarView bar, int side)
        {
            int count = _fieldCount[side];
            if (bar?.segmentRoot == null || count == 0 || bar.segments == null) return;
            RectTransform root = bar.segmentRoot;
            float mapEdge = _mapFrame == null ? 68 : Mathf.Round(_mapFrame.rect.width * .5f);
            float span = _canvasRect == null || _canvasRect.rect.width <= 0 ? 960 : _canvasRect.rect.width;
            float unit = Mathf.Clamp(Mathf.Floor((span * .5f - mapEdge - 16) / count), 21f, 48f);
            float h = unit < 35f || (_canvasRect != null && _canvasRect.rect.height < 340) ? 38 : 52;
            root.anchoredPosition = new Vector2((side == 0 ? -1f : 1f) * (mapEdge - 1), -11f);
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
                if (_portraits[side, i] != null) continue;
                var plate = UiKit.CreateRect("Seat", rect);
                UiKit.Stretch(plate);
                _portraits[side, i] = plate.gameObject.AddComponent<FieldPiece>();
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
                    var art = _portraits[team, i];
                    if (art == null || !_unitBySegment.TryGetValue(SegmentKey(team, i), out var pawn)) continue;
                    art.ShowSlot(pawn.Alive, selected.IsValid && selected.Equals(pawn), BattleApi.HasCrown(pawn));
                }
            }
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
            _objectiveRibbon.sizeDelta = new Vector2(w, 22);
            _objectiveCaption.text = status;
        }
    }
}
