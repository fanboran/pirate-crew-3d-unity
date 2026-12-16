using System;
using System.Collections.Generic;
using CheckersBrawl.Roguelike;
using CheckersBrawl.UI.Skin;
using CheckersBrawl.Visual;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace CheckersBrawl.UI
{
    /// <summary>将战斗单位的两个凸网格正交投影到画布，按面着色。编成页无需额外相机。</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class FormationPiece : MaskableGraphic, IPointerClickHandler, IBeginDragHandler,
        IDragHandler, IEndDragHandler, IPointerEnterHandler, IPointerExitHandler,
        ISelectHandler, IDeselectHandler, ISubmitHandler
    {
        protected override void Awake()
        {
            useLegacyMeshGeneration = false;
            base.Awake();
        }

        public const int Step = 48;
        static readonly MeshData Body = CrewMeshFactory.Frustum(CrewMeshLibrary.BodyTopRadius,
            CrewMeshLibrary.BodyBottomRadius, CrewMeshLibrary.BodyHeight, CrewMeshLibrary.BodySides);
        static readonly MeshData Head = CrewMeshFactory.LowPolySphere(CrewMeshLibrary.HeadSphereRadius,
            CrewMeshLibrary.HeadSegments, CrewMeshLibrary.HeadRings);
        static readonly Quaternion View = Quaternion.AngleAxis(-26f, Vector3.right) * Quaternion.AngleAxis(24f, Vector3.up);
        static readonly Vector3 Light = new Vector3(-0.55f, 0.68f, -0.48f).normalized;
        static readonly Vector3[] OutlineOffsets = { Vector3.left, Vector3.up, Vector3.right, Vector3.down };
        static readonly Color32 Mint = new Color32(111, 237, 191, 255);
        static readonly Color32 Amber = new Color32(255, 209, 104, 255);
        int _slot, _count;
        IReadOnlyList<AttachmentId> _items;
        bool _canSwap, _selected, _hover, _focused, _mouseFocus, _dragging;
        Vector2 _home, _press;
        int _step = Step;
        Action<int> _choose;
        Action<int, int> _swap;
        internal Action<FormationPiece, bool> Inspect;

        public static float Offset(int slot, int count) => (slot - (count - 1) * 0.5f) * Step;

        public void Bind(int slot, int count, IReadOnlyList<AttachmentId> items, bool canSwap, Action<int> choose, Action<int, int> swap)
        {
            _slot = slot;
            _count = count;
            _items = items;
            _canSwap = canSwap;
            _choose = choose;
            _swap = swap;
            Arrange(Step, 50);
            raycastTarget = choose != null;
            SetVerticesDirty();
        }

        internal void Arrange(int step, int height)
        {
            _step = step;
            _home = new Vector2(Mathf.Round((_slot - (_count - 1) * .5f) * step), -height / 2f);
            if (!_dragging) rectTransform.anchoredPosition = _home;
            rectTransform.sizeDelta = new Vector2(Mathf.Min(36, step), height);
            SetVerticesDirty();
        }

        public void Select(bool selected)
        {
            _selected = selected;
            SetVerticesDirty();
        }

        public void OnPointerEnter(PointerEventData e) { _hover = true; RefreshInspection(); }
        public void OnPointerExit(PointerEventData e) { _hover = false; RefreshInspection(); }
        public void OnSelect(BaseEventData e)
        {
            _focused = true;
            _mouseFocus = e is PointerEventData;
            RefreshInspection();
        }
        public void OnDeselect(BaseEventData e) { _focused = _mouseFocus = false; RefreshInspection(); }

        bool Inspected => _hover || (_focused && !_mouseFocus);

        public void OnSubmit(BaseEventData e)
        {
            if (_canSwap && !_dragging) _choose?.Invoke(_slot);
        }

        void RefreshInspection()
        {
            SetVerticesDirty();
            Inspect?.Invoke(this, !_dragging && Inspected);
        }

        public void OnPointerClick(PointerEventData e)
        {
            if (e.button == PointerEventData.InputButton.Left && e.eligibleForClick)
                _choose?.Invoke(_slot);
        }

        bool Local(PointerEventData e, Vector2 screen, out Vector2 point) =>
            RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)transform.parent,
                screen, e.pressEventCamera, out point);

        public void OnBeginDrag(PointerEventData e)
        {
            if (!_canSwap || e.button != PointerEventData.InputButton.Left || !Local(e, e.pressPosition, out _press))
                return;
            e.eligibleForClick = false;
            _dragging = true;
            rectTransform.SetAsLastSibling();
            RefreshInspection();
        }

        public void OnDrag(PointerEventData e)
        {
            if (_dragging && Local(e, e.position, out var p))
                rectTransform.anchoredPosition = _home + p - _press;
        }

        public void OnEndDrag(PointerEventData e)
        {
            if (!_dragging) return;
            _dragging = false;
            rectTransform.anchoredPosition = _home;
            RefreshInspection();
            if (!Local(e, e.position, out var p) ||
                Mathf.Abs(p.y - _home.y) > rectTransform.rect.height * .5f) return;
            int target = Mathf.RoundToInt(p.x / _step + (_count - 1) * .5f);
            if (target >= 0 && target < _count && target != _slot)
                _swap?.Invoke(_slot, target);
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Color32 ink = new Color32(24, 23, 33, 255);
            bool compact = rectTransform.rect.height < 40;
            int baseY = compact ? -12 : -21;
            Box(vh, -10, baseY, 20, 3, ink);
            Box(vh, -7, baseY - 1, 14, 5, ink);
            if (_selected || Inspected || _dragging)
                Box(vh, -9, baseY - 1, 18, 2, _selected || _dragging ? Amber : Mint);
            float lift = _selected || _dragging ? 4f : Inspected ? 2f : 0f;
            DrawPawn(vh, compact ? lift + 1 : lift, compact ? .58f : 1f, UiSkin.TeamRed, new Color32(255, 204, 143, 255), ink);

            if (_items == null) return;
            for (int i = 0; i < _items.Count; i++)
            {
                float y = compact ? 4 - i * 7 : lift + 5 - i * 7;
                Box(vh, 10, y - 1, 7, 7, ink);
                switch (_items[i])
                {
                    case AttachmentId.FirstAidKit:
                        Box(vh, 11, y + 2, 5, 1, Mint);
                        Box(vh, 13, y, 1, 5, Mint);
                        break;
                    case AttachmentId.ArmorShell:
                        var blue = new Color32(119, 203, 255, 255);
                        Box(vh, 11, y + 2, 5, 3, blue);
                        Box(vh, 12, y + 1, 3, 1, blue);
                        Box(vh, 13, y, 1, 1, blue);
                        break;
                    case AttachmentId.SpringBoots:
                        Box(vh, 11, y, 5, 2, Amber);
                        Box(vh, 11, y + 2, 3, 3, Amber);
                        break;
                }
            }
        }

        /// <summary>编成页、战斗队列和当前棋子共用实物投影，缩小时仍在最终画布格对齐，不缩放贴图。</summary>
        internal static void DrawPawn(VertexHelper vh, float lift, float scale, Color body, Color head, Color32 ink)
        {
            int start = vh.currentVertCount;
            DrawPart(vh, Body, CrewMeshLibrary.BodyHeight * 0.5f, lift, scale, body);
            DrawPart(vh, Head, CrewMeshLibrary.HeadSphereCenterY, lift, scale, head);
            // 两个部件共用底色轮廓，先提交四向偏移的三角形，再覆盖原色，交界处保持干净。
            int end = vh.currentVertCount;
            var vertex = default(UIVertex);
            foreach (var offset in OutlineOffsets)
            {
                int outline = vh.currentVertCount;
                for (int i = start; i < end; i++)
                {
                    vh.PopulateUIVertex(ref vertex, i);
                    vh.AddVert(vertex.position + offset, ink, Vector2.zero);
                }
                DrawTriangles(vh, outline, vh.currentVertCount);
            }
            DrawTriangles(vh, start, end);
        }

        internal static void Box(VertexHelper vh, float x, float y, float w, float h, Color32 tint)
        {
            int i = vh.currentVertCount;
            vh.AddVert(new Vector3(x, y), tint, Vector2.zero);
            vh.AddVert(new Vector3(x, y + h), tint, Vector2.zero);
            vh.AddVert(new Vector3(x + w, y + h), tint, Vector2.zero);
            vh.AddVert(new Vector3(x + w, y), tint, Vector2.zero);
            vh.AddTriangle(i, i + 1, i + 2);
            vh.AddTriangle(i, i + 2, i + 3);
        }

        static void DrawTriangles(VertexHelper vh, int start, int end)
        {
            for (int i = start; i < end; i += 3)
                vh.AddTriangle(i, i + 1, i + 2);
        }

        static void DrawPart(VertexHelper vh, MeshData mesh, float height, float lift, float scale, Color tint)
        {
            for (int i = 0; i < mesh.Triangles.Length; i += 3)
            {
                int a = mesh.Triangles[i], b = mesh.Triangles[i + 1], c = mesh.Triangles[i + 2];
                Vector3 n = View * (mesh.Normals[a] + mesh.Normals[b] + mesh.Normals[c]).normalized;
                if (n.z >= 0f) continue;
                float light = Vector3.Dot(n, Light);
                Color32 shade = light > 0.91f ? Color.Lerp(tint, Color.white, 0.54f)
                    : light > 0.59f ? Color.Lerp(tint, Color.white, 0.14f)
                    : light > 0.18f ? tint : Color.Lerp(tint, new Color32(53, 23, 57, 255), light > -0.26f ? 0.35f : 0.62f);
                for (int j = 0; j < 3; j++)
                {
                    Vector3 point = View * (mesh.Vertices[mesh.Triangles[i + j]] + Vector3.up * height);
                    vh.AddVert(new Vector3(Mathf.Round(point.x * 22f * scale), Mathf.Round((point.y * 22f - 18f) * scale + lift)),
                        shade, Vector2.zero);
                }
            }
        }
    }
}
