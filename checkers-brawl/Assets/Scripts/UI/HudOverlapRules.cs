using System.Collections.Generic;
using UnityEngine;

namespace CheckersBrawl.UI
{
    /// <summary>
    /// 画布内的包围盒判定（纯函数，无头可测）：战斗 HUD 防撞自检与弹窗「装得下」检查共用的几何口径。
    ///
    /// 【坐标】画布坐标：原点 = 画布左下，x 向右、y 向上，单位 = 画布格。
    /// </summary>
    public static class HudOverlapRules
    {
        /// <summary>相交判定的容差：像素件贴邻（缝不超过 2 格）不算事故。</summary>
        public const float Tolerance = 2f;

        /// <summary>画布内的一个轴对齐包围盒。</summary>
        public readonly struct Rect
        {
            public readonly float XMin;
            public readonly float YMin;
            public readonly float XMax;
            public readonly float YMax;

            public Rect(float xMin, float yMin, float xMax, float yMax)
            {
                XMin = xMin;
                YMin = yMin;
                XMax = xMax;
                YMax = yMax;
            }

            /// <summary>左下角在 (<paramref name="x"/>, <paramref name="y"/>)、宽高给定的盒。</summary>
            public static Rect FromMin(float x, float y, float width, float height)
            {
                return new Rect(x, y, x + width, y + height);
            }

            /// <summary>在画布里居中的盒。</summary>
            public static Rect Centered(float width, float height, float viewportWidth, float viewportHeight)
            {
                return FromMin((viewportWidth - width) * 0.5f, (viewportHeight - height) * 0.5f, width, height);
            }

            public override string ToString()
            {
                return "(" + XMin + ", " + YMin + ")–(" + XMax + ", " + YMax + ")";
            }
        }

        /// <summary>两盒是否相叠（留 <see cref="Tolerance"/> 容差：贴邻不算）。</summary>
        public static bool Intersects(Rect a, Rect b)
        {
            return a.XMin < b.XMax - Tolerance && a.XMax > b.XMin + Tolerance
                && a.YMin < b.YMax - Tolerance && a.YMax > b.YMin + Tolerance;
        }

        /// <summary>盒是否整只在画布内（四边都不越出 <paramref name="tier"/> 的画布）。</summary>
        public static bool Inside(Rect rect, CanvasTier tier)
        {
            return rect.XMin >= 0f && rect.YMin >= 0f
                && rect.XMax <= tier.Width && rect.YMax <= tier.Height;
        }

        /// <summary>盒是否落在另一盒里（容器件整只在画布安全区内）。</summary>
        public static bool Contains(Rect outer, Rect inner)
        {
            return inner.XMin >= outer.XMin && inner.YMin >= outer.YMin
                && inner.XMax <= outer.XMax && inner.YMax <= outer.YMax;
        }

        /// <summary>
        /// 居中卡在 <paramref name="tier"/> 下装得下：四边都留出 <paramref name="margin"/> 格。
        /// 弹窗、确认框这类没有弹性块的居中件用它验——装不下就得改卡或走贴底。
        /// </summary>
        public static bool FitsCentered(float width, float height, CanvasTier tier, float margin)
        {
            return width + 2f * margin <= tier.Width && height + 2f * margin <= tier.Height;
        }

        // ------------------------------------------------------------------
        // 从层级节点取盒（烘焙自检与契约测试共用同一口径）
        // ------------------------------------------------------------------

        /// <summary>
        /// 收集 HUD 顶层部件（<paramref name="parent"/> 的直接子节点）。全屏 Stretch 件（模态根）与
        /// 过小件（准星）不参与；休眠件也不占位——互斥弹出的面板共用贴底位，防撞只对同屏可见的部件生效。
        /// </summary>
        public static void CollectTopParts(Transform parent, List<RectTransform> parts)
        {
            for (int i = 0; i < parent.childCount; i++)
            {
                if (!(parent.GetChild(i) is RectTransform rect))
                    continue;

                bool stretch = rect.anchorMin == Vector2.zero && rect.anchorMax == Vector2.one;
                bool tiny = rect.rect.width < 4f || rect.rect.height < 4f;
                if (stretch || tiny || !rect.gameObject.activeSelf)
                    continue;

                parts.Add(rect);
            }
        }

        /// <summary>
        /// 单锚点部件在参考分辨率系里的包围盒（anchor × 参考分辨率 + anchoredPosition）。
        /// 与 CanvasScaler 无关：装配期与运行时同口径，画布换档只换 <paramref name="referenceSize"/>。
        /// </summary>
        public static Rect FromRectTransform(RectTransform rect, Vector2 referenceSize)
        {
            float pivotX = rect.anchorMin.x * referenceSize.x + rect.anchoredPosition.x;
            float pivotY = rect.anchorMin.y * referenceSize.y + rect.anchoredPosition.y;
            Vector2 size = rect.sizeDelta;
            return new Rect(pivotX - rect.pivot.x * size.x, pivotY - rect.pivot.y * size.y,
                pivotX + (1f - rect.pivot.x) * size.x, pivotY + (1f - rect.pivot.y) * size.y);
        }

        /// <summary>部件两两相叠的对（自上而下的兄弟序）；没有 = 空表。</summary>
        public static List<string> FindOverlaps(List<RectTransform> parts, Vector2 referenceSize)
        {
            var overlaps = new List<string>();
            for (int i = 0; i < parts.Count; i++)
            {
                for (int j = i + 1; j < parts.Count; j++)
                {
                    if (Intersects(FromRectTransform(parts[i], referenceSize), FromRectTransform(parts[j], referenceSize)))
                        overlaps.Add(parts[i].name + " × " + parts[j].name);
                }
            }

            return overlaps;
        }
    }
}
