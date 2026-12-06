// AseDialogLoader 的网格节点分片。
// 入口与契约见 AseDialogLoader.cs。
// 职责：GridNode 的占位与落格（grid.cpp putWidgetInCell / onResize）。

using System.Collections.Generic;
using System.Xml.Linq;
using CheckersBrawl.UI.Stick.Controls;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

using CheckersBrawl.UI.Controls;
using CheckersBrawl.UI.Skin;

namespace CheckersBrawl.UI.DebugUi
{
    public static partial class AseDialogLoader
    {
        /// <summary>网格（grid.cpp 全文移植：Cell 占位 + 条带 + 扩展 + 分配 + 落格）。
        /// 单 span/多 span、cell_align 位标志、distributeStripSize 余数给最后一根可扩展条。</summary>
        internal sealed partial class GridNode : AwNode
        {
            public int Columns = 2;
            public bool SameWidthColumns;
            public int ChildSpacing = DefaultChildSpacing;
            public int Border;
            /// <summary>m_colgap（Style::gap().w）。</summary>
            public int ColGap;
            /// <summary>m_rowgap（Style::gap().h）。</summary>
            public int RowGap;

            public readonly List<AwNode> Cells = new List<AwNode>();
            public readonly List<int> SpanH = new List<int>();
            public readonly List<int> SpanV = new List<int>();
            public readonly List<int> Align2 = new List<int>();

            struct GCell
            {
                public int Child;          // kid index or -1
                public int PRow, PCol;     // parent cell anchor (-1 = 本格/空格)
                public int Hspan, Vspan, Align;
                public float W, H;         // Cell::w/h（calculateStripSize/expandStrip 工作变量）
            }

            List<GCell[]> _rows = new List<GCell[]>();
            int _rowCount;
            float[] _colSize = new float[0];
            int[] _colExpand = new int[0];
            float[] _rowSize = new float[0];
            int[] _rowExpand = new int[0];

            public void AddCell(AwNode node, int hspan, int vspan, int align)
            {
                Cells.Add(node);
                SpanH.Add(Mathf.Max(1, hspan));
                SpanV.Add(Mathf.Max(1, vspan));
                Align2.Add(align);
            }

            // --- putWidgetInCell / expandRows（grid.cpp:497-575） ---

            void GrowRows(int rows)
            {
                while (_rowCount < rows)
                {
                    var row = new GCell[Columns];
                    for (int c = 0; c < Columns; c++)
                        row[c].Child = -1;
                    _rows.Add(row);
                    _rowCount++;
                }
            }

            void PlaceAll()
            {
                _rows = new List<GCell[]>();
                _rowCount = 0;
                for (int i = 0; i < Cells.Count; i++)
                {
                    int hs = SpanH[i], vs = SpanV[i], al = Align2[i];
                    if (!TryPlace(i, hs, vs, al))
                    {
                        GrowRows(_rowCount + 1);
                        TryPlace(i, hs, vs, al);
                    }
                }
            }

            bool TryPlace(int i, int hspan, int vspan, int align)
            {
                for (int r = 0; r < _rowCount; r++)
                {
                    for (int c = 0; c < Columns; c++)
                    {
                        if (_rows[r][c].Child != -1)
                            continue;

                        GCell anchor = _rows[r][c];
                        anchor.Child = i;
                        anchor.PRow = -1;
                        anchor.PCol = -1;
                        anchor.Hspan = hspan;
                        anchor.Vspan = vspan;
                        anchor.Align = align;
                        _rows[r][c] = anchor;

                        int colbeg = c;
                        int colend = Mathf.Min(c + hspan, Columns);
                        int rowend = r + vspan;
                        GrowRows(rowend);

                        for (int cc = c + 1; cc < colend; cc++)
                        {
                            GCell cell = _rows[r][cc];
                            cell.Child = i;
                            cell.PRow = r;
                            cell.PCol = c;
                            cell.Hspan = colend - cc;
                            cell.Vspan = rowend - r;
                            _rows[r][cc] = cell;
                        }
                        for (int rr = r + 1; rr < rowend; rr++)
                            for (int cc = colbeg; cc < colend; cc++)
                            {
                                GCell cell = _rows[rr][cc];
                                cell.Child = i;
                                cell.PRow = r;
                                cell.PCol = c;
                                cell.Hspan = colend - cc;
                                cell.Vspan = rowend - rr;
                                _rows[rr][cc] = cell;
                            }
                        return true;
                    }
                }
                return false;
            }

            // --- onSizeHint / onResize（grid.cpp:157-245） ---

            internal override Vector2 RawMeasure(int fitW, int fitH)
            {
                CalculateSize();
                float w = SumStrip(true) + 2 * Border;
                float h = SumStrip(false) + 2 * Border;
                return new Vector2(w, h);
            }

            public override void Layout(int x, int y, int w, int h)
            {
                // setBounds 落宿主（同 BoxNode——Grid 的 bounds 同样是其真实矩形）
                if (Host != null)
                    UiKit.PlaceTopLeft(Host, x, y, new Vector2(w, h));
                CalculateSize();
                DistributeSize(w, h);
                if (_rowCount == 0)
                    return;

                float posY = Border;   // 格内用盒内相对坐标（宿主已落位，同 BoxNode）
                for (int r = 0; r < _rowCount; r++)
                {
                    float posX = Border;
                    for (int c = 0; c < Columns; c++)
                    {
                        GCell cell = _rows[r][c];
                        if (cell.Child != -1 && cell.PRow < 0 && !Cells[cell.Child].Hidden)
                        {
                            float cx = posX, cy = posY;
                            float cw = CalcCellSize(c, cell.Hspan, true);
                            float ch = CalcCellSize(r, cell.Vspan, false);
                            Vector2 req = Cells[cell.Child].Measure(Mathf.RoundToInt(cw), Mathf.RoundToInt(ch));

                            if ((cell.Align & LEFT) != 0) cw = req.x;
                            else if ((cell.Align & CENTER) != 0) { cx = Center(cx, cw, req.x); cw = req.x; }
                            else if ((cell.Align & RIGHT) != 0) { cx += cw - req.x; cw = req.x; }

                            if ((cell.Align & TOP) != 0) ch = req.y;
                            else if ((cell.Align & MIDDLE) != 0) { cy = Center(cy, ch, req.y); ch = req.y; }
                            else if ((cell.Align & BOTTOM) != 0) { cy += ch - req.y; ch = req.y; }

                            if (cx + cw > x + w - Border)
                                cw = x + w - Border - cx;
                            if (cy + ch > y + h - Border)
                                ch = y + h - Border - cy;

                            if (ColGap < 0 && c + cell.Hspan - 1 < Columns - 1)
                                cw += ColGap;
                            if (RowGap < 0 && r + cell.Vspan - 1 < _rowCount - 1)
                                ch += RowGap;

                            Cells[cell.Child].Layout(Mathf.RoundToInt(cx), Mathf.RoundToInt(cy),
                                Mathf.RoundToInt(cw), Mathf.RoundToInt(ch));
                        }

                        if (_colSize[c] > 0f)
                            posX += _colSize[c] + ChildSpacing + ColGap;
                    }
                    if (_rowSize[r] > 0f)
                        posY += _rowSize[r] + ChildSpacing + RowGap;
                }
            }
        }
    }
}
