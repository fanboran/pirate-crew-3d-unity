using CheckersBrawl.UI.Skin;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static CheckersBrawl.UI.FormationPiece;

namespace CheckersBrawl.UI
{
    /// <summary>
    /// 顶栏用有轮廓的灰度简影；指令窗用编成页的棋子投影。这里不再给棋子虚构一张人脸。
    /// 队色留给真实血量和行动方；金色只标记本局需要保护或夺取的棋子。
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class FieldPiece : MaskableGraphic, IPointerEnterHandler, IPointerExitHandler
    {
        bool _portrait, _alive, _selected, _crowned, _hover;
        int _team;

        protected override void Awake()
        {
            useLegacyMeshGeneration = false;
            base.Awake();
        }

        public void ShowPortrait(int team)
        {
            if (_portrait && _team == team) return;
            _portrait = true;
            _team = team;
            raycastTarget = false;
            SetVerticesDirty();
        }

        public void ShowSlot(bool alive, bool selected, bool crowned)
        {
            if (_alive == alive && _selected == selected && _crowned == crowned) return;
            _alive = alive;
            _selected = selected;
            _crowned = crowned;
            SetVerticesDirty();
        }

        public void OnPointerEnter(PointerEventData e) { _hover = true; SetVerticesDirty(); }
        public void OnPointerExit(PointerEventData e) { _hover = false; SetVerticesDirty(); }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Rect rect = rectTransform.rect;
            if (_portrait)
            {
                float scale = Mathf.Min(rect.width, rect.height) / 36f;
                DrawPawn(vh, -Mathf.Round(4f * scale), scale, UiSkin.TeamFill(_team),
                    new Color32(233, 180, 111, 255), PixelSkin.Ink);
                return;
            }

            float left = Mathf.Round(rect.xMin), bottom = Mathf.Round(rect.yMin);
            float width = Mathf.Round(rect.width), height = Mathf.Round(rect.height);
            Color32 ink = new Color32(16, 17, 21, 255);
            var baseTone = new Color32(41, 44, 50, 255);
            var raised = new Color32(57, 62, 70, 255);
            var rim = new Color32(77, 81, 89, 255);
            bool highlighted = _selected || _hover;
            Box(vh, left, bottom, width, height, ink);
            Box(vh, left + 1, bottom + 1, width - 2, height - 2, highlighted ? raised : baseTone);
            Box(vh, left + 1, bottom + height - 2, width - 2, 1, highlighted ? (Color32)UiSkin.FocusOutline : rim);
            Box(vh, left + 1, bottom + 1, 1, height - 3, highlighted ? rim : raised);
            Box(vh, left + 3, bottom + 3, width - 6, 7, ink);
            Box(vh, left + 4, bottom + 4, width - 8, 5, new Color32(29, 32, 38, 255));

            // 简影不随矩形非整数拉伸。可见的两个轮廓是圆柱和球，阵亡时留下空位。
            if (!_alive) return;
            int x = Mathf.RoundToInt(rect.center.x);
            int y = Mathf.RoundToInt(bottom + (height + 10) * 0.5f);
            int r = height >= 39 && width >= 28 ? 5 : 4;
            Color32 fill = highlighted ? new Color32(212, 217, 221, 255) : new Color32(111, 117, 126, 255);
            Color32 light = highlighted ? new Color32(245, 247, 250, 255) : new Color32(148, 155, 162, 255);
            Color32 dark = highlighted ? new Color32(149, 156, 165, 255) : new Color32(81, 86, 95, 255);
            Box(vh, x - r, y - r * 2, 2 * r, r * 3, ink);
            Box(vh, x - r - 1, y - r * 2 + 1, 2 * r + 2, 3 * r - 2, ink);
            Box(vh, x - r, y - r * 2 + 1, 2 * r, 3 * r - 2, fill);
            Box(vh, x - r, y - r * 2 + 2, 1, r * 3 - 4, light);
            Box(vh, x + r - 2, y - r * 2 + 1, 2, r * 3 - 3, dark);
            int cy = y + r;
            for (int i = -r; i < r; i++)
            {
                int span = Mathf.RoundToInt(Mathf.Sqrt(r * r - (i + .5f) * (i + .5f)));
                Box(vh, x - span, cy + i, span * 2, 1, ink);
                if (i > -r && i < r - 1)
                    Box(vh, x - span + 1, cy + i, span * 2 - 2, 1, i > r - 3 ? light : i < 1 - r / 2 ? dark : fill);
            }
            if (!_crowned) return;
            var gold = new Color32(255, 209, 91, 255);
            float cx = left + width - 12, by = bottom + height - 9;
            Box(vh, cx, by, 9, 3, gold);
            Box(vh, cx, by + 3, 2, 2, gold);
            Box(vh, cx + 3, by + 3, 3, 3, gold);
            Box(vh, cx + 7, by + 3, 2, 2, gold);
        }
    }
}
