using CheckersBrawl.UI.Skin;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static CheckersBrawl.UI.FormationPiece;

namespace CheckersBrawl.UI
{
    /// <summary>
    /// 顶栏保留席位与状态；图格中心有意留空，金色只标记本局需要保护或夺取的棋。
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class FieldPiece : MaskableGraphic, IPointerEnterHandler, IPointerExitHandler
    {
        bool _alive, _selected, _crowned, _hover;


        protected override void Awake()
        {
            useLegacyMeshGeneration = false;
            base.Awake();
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

            if (!_alive || !_crowned) return;
            var gold = new Color32(255, 209, 91, 255);
            float cx = left + width - 12, by = bottom + height - 9;
            Box(vh, cx, by, 9, 3, gold);
            Box(vh, cx, by + 3, 2, 2, gold);
            Box(vh, cx + 3, by + 3, 3, 3, gold);
            Box(vh, cx + 7, by + 3, 2, 2, gold);
        }
    }
}
