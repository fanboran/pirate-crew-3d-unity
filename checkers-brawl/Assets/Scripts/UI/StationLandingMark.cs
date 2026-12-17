using UnityEngine;
using UnityEngine.UI;

namespace CheckersBrawl.UI
{
    /// <summary>门区的地面投影。未落稳显示完整冷色环，命中后留出棋身，前半环变金。</summary>
    [DisallowMultipleComponent]
    public sealed class StationLandingMark : MaskableGraphic
    {
        public bool Occupied { get; set; }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Vector2 radius = rectTransform.rect.size * .5f;
            float weight = radius.x >= 16f ? 1.5f : 1f;
            var dark = new Color32(24, 30, 45, 232);
            var rim = Occupied ? new Color32(255, 215, 100, 255) : new Color32(96, 223, 247, 255);
            const int sides = 40;
            int first = Occupied ? sides / 2 - 3 : 0;
            int last = Occupied ? sides + 3 : sides;
            for (int i = first; i <= last; i++)
            {
                float angle = 2 * Mathf.PI * i / sides;
                var dir = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                var p = Vector2.Scale(radius, dir);
                int n = vh.currentVertCount;
                vh.AddVert(p + dir * (weight + 1), dark, Vector2.zero);
                vh.AddVert(p - dir * (weight + 1), dark, Vector2.zero);
                vh.AddVert(p + dir * weight, rim, Vector2.zero);
                vh.AddVert(p - dir * weight, rim, Vector2.zero);
                if (i == first) continue;
                vh.AddTriangle(n - 4, n, n + 1);
                vh.AddTriangle(n - 4, n + 1, n - 3);
                vh.AddTriangle(n - 2, n + 2, n + 3);
                vh.AddTriangle(n - 2, n + 3, n - 1);
            }
        }
    }
}
