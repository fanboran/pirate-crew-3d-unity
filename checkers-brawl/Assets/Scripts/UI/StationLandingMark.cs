using CheckersBrawl.UI.Skin;
using UnityEngine;
using UnityEngine.UI;

namespace CheckersBrawl.UI
{
    /// <summary>像素描边落区标记，使用与引线相同的 UGUI Image 路径。</summary>
    [DisallowMultipleComponent]
    public sealed class StationLandingMark : MonoBehaviour
    {
        static readonly Color32 Outline = new Color32(24, 30, 45, 255);
        static readonly Color32 Open = new Color32(96, 223, 247, 255);
        static readonly Color32 Arrived = new Color32(255, 215, 100, 255);
        readonly RectTransform[] _corners = new RectTransform[4];
        readonly Image[] _inside = new Image[8];

        public bool Occupied
        {
            set
            {
                for (int i = 0; i < _corners.Length; i++)
                {
                    _corners[i].gameObject.SetActive(!value || i < 2);
                    _inside[2 * i].color = value ? Arrived : Open;
                    _inside[2 * i + 1].color = value ? Arrived : Open;
                }
            }
        }

        void Awake()
        {
            for (int i = 0; i < _corners.Length; i++)
            {
                float x = (i & 1) == 0 ? .14f : .86f;
                float y = i < 2 ? .14f : .86f;
                var mark = RuntimeUiBuilder.CreateRect("Corner" + i, transform);
                UiKit.SetAnchored(mark, new Vector2(x, y), Vector2.zero, Vector2.zero);
                _corners[i] = mark;
                Vector2 inward = new Vector2(x < .5f ? 1 : -1, y < .5f ? 1 : -1);
                _inside[2 * i] = Stitch(mark, "Horizontal", new Vector2(7, 4), new Vector2(inward.x * 2, 0));
                _inside[2 * i + 1] = Stitch(mark, "Vertical", new Vector2(4, 5), new Vector2(0, inward.y));
            }
        }

        static Image Stitch(Transform corner, string key, Vector2 size, Vector2 offset)
        {
            var frame = RuntimeUiBuilder.CreateRect(key, corner);
            UiKit.SetAnchored(frame, Vector2.one * .5f, size, offset);
            var outline = frame.gameObject.AddComponent<Image>();
            outline.color = Outline;
            outline.raycastTarget = false;
            var line = RuntimeUiBuilder.CreateRect("Color", frame);
            UiKit.Stretch(line, 1);
            var fill = line.gameObject.AddComponent<Image>();
            fill.raycastTarget = false;
            return fill;
        }
    }
}
