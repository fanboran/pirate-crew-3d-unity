// AseDialogLoader 的网格条带分片。
// 入口与契约见 AseDialogLoader.cs。
// 职责：GridNode 的条带尺寸计算与分配（calculateStripSize / expandStrip / distributeStripSize）。

using System.Collections.Generic;
using System.Xml.Linq;
using CheckersBrawl.UI.Stick.Controls;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

using CheckersBrawl.UI.Controls;

namespace CheckersBrawl.UI.DebugUi
{
    public static partial class AseDialogLoader
    {
        internal sealed partial class GridNode
        {
            // --- calculateSize / calculateStripSize / expandStrip（grid.cpp:279-424） ---

            void CalculateSize()
            {
                PlaceAll();
                _colSize = new float[Columns];
                _colExpand = new int[Columns];
                _rowSize = new float[_rowCount];
                _rowExpand = new int[_rowCount];
                if (_rowCount == 0)
                    return;
                CalcStrip(true);
                CalcStrip(false);
                ExpandStrip(true);
                ExpandStrip(false);

                if (SameWidthColumns)
                {
                    float maxW = 0f;
                    for (int c = 0; c < Columns; c++)
                        maxW = Mathf.Max(maxW, _colSize[c]);
                    for (int c = 0; c < Columns; c++)
                        _colSize[c] = maxW;
                }
            }

            void CalcStrip(bool forCols)
            {
                int outer = forCols ? Columns : _rowCount;   // colstrip.size
                int inner = forCols ? _rowCount : Columns;   // rowstrip.size
                int alignFlag = forCols ? HORIZONTAL : VERTICAL;

                for (int a = 0; a < outer; a++)
                {
                    int expand = 0;
                    int b = 0;
                    while (b < inner)
                    {
                        GCell cell = forCols ? _rows[b][a] : _rows[a][b];
                        if (cell.Child != -1)
                        {
                            if (cell.PRow < 0)
                            {
                                if (!Cells[cell.Child].Hidden)
                                {
                                    Vector2 req = Cells[cell.Child].Measure();   // sizeHint()
                                    cell.W = req.x - (cell.Hspan - 1) * (ChildSpacing + ColGap);
                                    cell.H = req.y - (cell.Vspan - 1) * (ChildSpacing + RowGap);
                                    if ((cell.Align & alignFlag) == alignFlag)
                                        expand++;
                                }
                                else
                                    cell.W = cell.H = 0f;
                            }
                            else
                            {
                                if (!Cells[cell.Child].Hidden)
                                {
                                    int pa = _rows[cell.PRow][cell.PCol].Align;
                                    if ((pa & alignFlag) == alignFlag)
                                        expand++;
                                }
                            }
                            if (forCols) _rows[b][a] = cell;
                            else _rows[a][b] = cell;
                            b += forCols ? cell.Vspan : cell.Hspan;   // row += span-1; ++row
                        }
                        else
                            b++;
                    }
                    if (forCols)
                    {
                        _colSize[a] = 0f;
                        _colExpand[a] = expand;
                    }
                    else
                    {
                        _rowSize[a] = 0f;
                        _rowExpand[a] = expand;
                    }
                }
            }

            void ExpandStrip(bool forCols)
            {
                bool moreSpan;
                int currentSpan = 1;
                do
                {
                    moreSpan = false;
                    int outer = forCols ? Columns : _rowCount;
                    int inner = forCols ? _rowCount : Columns;
                    for (int a = 0; a < outer; a++)
                    {
                        for (int b = 0; b < inner; b++)
                        {
                            GCell cell;
                            float cellSize;
                            int cellSpan;
                            if (forCols)
                            {
                                cell = _rows[b][a];
                                cellSize = cell.W;
                                cellSpan = cell.Hspan;
                            }
                            else
                            {
                                cell = _rows[a][b];
                                cellSize = cell.H;
                                cellSpan = cell.Vspan;
                            }

                            if (cell.Child == -1 || cell.PRow >= 0 || cellSize <= 0f)
                                continue;

                            if (cellSpan == currentSpan)
                            {
                                int limit = Mathf.Min(a + cellSpan, outer);
                                int maxExpand = 0;
                                for (int i = a; i < limit; i++)
                                    maxExpand = Mathf.Max(maxExpand, forCols ? _colExpand[i] : _rowExpand[i]);

                                int expand = 0, lastExpand = 0;
                                for (int i = a; i < limit; i++)
                                {
                                    int ec = forCols ? _colExpand[i] : _rowExpand[i];
                                    if (ec == maxExpand)
                                    {
                                        expand++;
                                        lastExpand = i;
                                    }
                                }

                                float size = IDiv(cellSize, expand);   // guiscaled_div
                                for (int i = a; i < limit; i++)
                                {
                                    int ec = forCols ? _colExpand[i] : _rowExpand[i];
                                    if (ec != maxExpand)
                                        continue;
                                    if (lastExpand == i)
                                        size = forCols ? cell.W : cell.H;   // 最后一根吃本格全宽
                                    if (forCols) IncColSize(i, size);
                                    else IncRowSize(i, size);
                                }
                            }
                            else if (cellSpan > currentSpan)
                                moreSpan = true;
                        }
                    }
                    currentSpan++;
                } while (moreSpan);
            }

            void IncColSize(int col, float size)
            {
                _colSize[col] += size;
                int r = 0;
                while (r < _rowCount)
                {
                    GCell cell = _rows[r][col];
                    if (cell.Child != -1)
                    {
                        if (cell.PRow >= 0)
                        {
                            GCell parent = _rows[cell.PRow][cell.PCol];
                            parent.W -= size;
                            _rows[cell.PRow][cell.PCol] = parent;
                        }
                        else
                        {
                            cell.W -= size;
                            _rows[r][col] = cell;
                        }
                        r += cell.Vspan;
                    }
                    else
                        r++;
                }
            }

            void IncRowSize(int row, float size)
            {
                _rowSize[row] += size;
                int c = 0;
                while (c < Columns)
                {
                    GCell cell = _rows[row][c];
                    if (cell.Child != -1)
                    {
                        if (cell.PRow >= 0)
                        {
                            GCell parent = _rows[cell.PRow][cell.PCol];
                            parent.H -= size;
                            _rows[cell.PRow][cell.PCol] = parent;
                        }
                        else
                        {
                            cell.H -= size;
                            _rows[row][c] = cell;
                        }
                        c += cell.Hspan;
                    }
                    else
                        c++;
                }
            }

            // --- sumStripSize / calculateCellSize / distributeStripSize（grid.cpp:247-495） ---

            float SumStrip(bool forCols)
            {
                float gap = forCols ? ColGap : RowGap;
                int n = forCols ? Columns : _rowCount;
                float size = 0f;
                int j = 0;
                for (int i = 0; i < n; i++)
                {
                    float s = forCols ? _colSize[i] : _rowSize[i];
                    if (s > 0f)
                    {
                        size += s;
                        if (++j > 1)
                            size += ChildSpacing + gap;
                    }
                }
                return size;
            }

            float CalcCellSize(int start, int span, bool forCols)
            {
                float gap = forCols ? ColGap : RowGap;
                int n = forCols ? Columns : _rowCount;
                int limit = Mathf.Min(start + span, n);
                float size = 0f;
                int j = 0;
                for (int i = start; i < limit; i++)
                {
                    float s = forCols ? _colSize[i] : _rowSize[i];
                    if (s > 0f)
                    {
                        size += s;
                        if (++j > 1)
                            size += ChildSpacing + gap;
                    }
                }
                return size;
            }

            void DistributeSize(int rectW, int rectH)
            {
                if (_rowCount == 0)
                    return;
                DistributeStripSize(true, rectW, 2 * Border, SameWidthColumns);
                DistributeStripSize(false, rectH, 2 * Border, false);
            }

            void DistributeStripSize(bool forCols, float rectSize, float borderSize, bool sameWidth)
            {
                float gap = forCols ? ColGap : RowGap;
                int n = forCols ? Columns : _rowCount;
                float[] size = forCols ? _colSize : _rowSize;
                int[] expand = forCols ? _colExpand : _rowExpand;

                int maxExpandCount = 0;
                for (int i = 0; i < n; i++)
                    maxExpandCount = Mathf.Max(maxExpandCount, expand[i]);

                float totalReq = 0f;
                int wantmore = 0;
                int j = 0;
                for (int i = 0; i < n; i++)
                {
                    if (size[i] > 0f)
                    {
                        totalReq += size[i];
                        if (++j > 1)
                            totalReq += ChildSpacing + gap;
                    }
                    if (expand[i] == maxExpandCount || sameWidth)
                        wantmore++;
                }
                totalReq += borderSize;
                float extraTotal = rectSize - totalReq;

                if (wantmore > 0 &&
                    ((extraTotal > 0f && (maxExpandCount > 0 || sameWidth)) || extraTotal < 0f))
                {
                    for (int i = 0; i < n; i++)
                        if (size[i] == 0f && (expand[i] == maxExpandCount || sameWidth))
                            extraTotal -= Sign(extraTotal) * (ChildSpacing + gap);

                    float extraEach = IDiv(extraTotal, wantmore);
                    for (int i = 0; i < n; i++)
                    {
                        if (expand[i] == maxExpandCount || sameWidth)
                        {
                            size[i] += extraEach;
                            extraTotal -= extraEach;
                            if (--wantmore == 0)
                            {
                                size[i] += extraTotal;   // 余数给最后一根（grid.cpp:485-488）
                                extraTotal = 0f;
                            }
                        }
                    }
                }
            }
        }
    }
}
