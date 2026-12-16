using System.Collections.Generic;
using UnityEngine;

namespace CheckersBrawl.UI
{
    /// <summary>战斗读数以原生像素落位，完整避开边缘、准星和其它画面信息。</summary>
    public static class ImpactReadoutLayout
    {
        const float Inset = 5f;

        public static Rect BoundsAt(Vector2 center, Vector2 size) => new Rect(center - size * .5f, size);

        public static bool TryPlace(Vector2 bounds, Vector2 size, Vector2 desired, IReadOnlyList<Rect> avoid,
            out Vector2 center)
        {
            Vector2 lo = size * .5f + Vector2.one * Inset;
            Vector2 hi = bounds - lo;
            lo = new Vector2(Mathf.Ceil(lo.x), Mathf.Ceil(lo.y));
            hi = new Vector2(Mathf.Floor(hi.x), Mathf.Floor(hi.y));
            center = default;
            if (lo.x > hi.x || lo.y > hi.y) return false;

            Vector2 origin = new Vector2(Mathf.Clamp(Mathf.Round(desired.x), lo.x, hi.x),
                Mathf.Clamp(Mathf.Round(desired.y), lo.y, hi.y));
            float best = float.PositiveInfinity;
            for (int y = -6; y <= 6; y++)
                for (int x = -3; x <= 3; x++)
                {
                    var spot = new Vector2(Mathf.Clamp(origin.x + x * 16f, lo.x, hi.x),
                        Mathf.Clamp(origin.y + y * 13f, lo.y, hi.y));
                    float cost = (spot - origin).sqrMagnitude + (y < 0 ? 15f : 0f);
                    if (cost >= best) continue;
                    Rect card = BoundsAt(spot, size);
                    bool taken = false;
                    for (int i = 0; i < avoid.Count && !taken; i++) taken = card.Overlaps(avoid[i]);
                    if (taken) continue;
                    best = cost;
                    center = spot;
                }
            return !float.IsPositiveInfinity(best);
        }
    }
}
