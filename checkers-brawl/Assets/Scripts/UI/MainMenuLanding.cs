using CheckersBrawl.UI.Stick.Controls;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CheckersBrawl.UI
{
    /// <summary>主菜单独立首屏。布局和图像不拥有导航、设置、退出或调试场景的行为。</summary>
    [DisallowMultipleComponent]
    internal sealed class MainMenuLanding : MonoBehaviour
    {
        static readonly Color Ink = new Color32(21, 23, 32, 255);
        static readonly Color Slab = new Color32(33, 37, 50, 255);
        static readonly Color Rule = new Color32(67, 76, 94, 255);
        static readonly Color Muted = new Color32(166, 180, 199, 255);
        static readonly Color Paper = new Color32(237, 239, 242, 255);
        static readonly Color Sky = new Color32(125, 204, 229, 255);
        static readonly Color Gold = new Color32(233, 188, 110, 255);
        static readonly Vector2 WideSize = new Vector2(960f, 540f);
        static readonly Vector2 CompactSize = new Vector2(460f, 552f);

        RectTransform _plate, _topEdge, _footEdge, _mark, _overline, _headline, _subhead, _playPanel, _playCue;
        RectTransform _battle, _settings, _quit, _debug, _crew, _version, _status;
        RectTransform _artBoard, _artLabel, _artName, _artDash, _snowCaption, _sandCaption;
        RawImage _hero, _snow, _sand;
        Vector2 _lastSize = new Vector2(-1, -1);

        public static void Mount(RectTransform window, Button play, Button settings, Button quit,
            Button debug, Button crew, TextMeshProUGUI version, TextMeshProUGUI status)
        {
            RectTransform root = Rect("MainMenuLanding", window.parent);
            root.SetSiblingIndex(window.GetSiblingIndex());
            root.anchorMin = Vector2.zero;
            root.anchorMax = Vector2.one;
            root.offsetMin = Vector2.zero;
            root.offsetMax = Vector2.zero;
            var landing = root.gameObject.AddComponent<MainMenuLanding>();
            landing.Build(play, settings, quit, debug, crew, version, status);
            window.gameObject.SetActive(false);
        }

        void Build(Button play, Button settings, Button quit, Button debug, Button crew,
            TextMeshProUGUI version, TextMeshProUGUI status)
        {
            var background = Block("Ink", transform, Ink);
            background.anchorMin = Vector2.zero;
            background.anchorMax = Vector2.one;
            background.offsetMin = background.offsetMax = Vector2.zero;

            // 舞台外仍铺满底色；图板和入口共用一套比例，不能为了充满超宽画布拉伸图像或字形。
            _plate = Rect("LandingPlate", transform);
            _plate.anchorMin = _plate.anchorMax = _plate.pivot = new Vector2(.5f, .5f);
            _topEdge = Block("TopEdge", _plate, Rule);
            _footEdge = Block("FootEdge", _plate, Rule);

            _overline = Text("Tag", _plate, "浮岛对战  /  回合制策略", 14, Sky);
            RawImage wordmark = LoadArt("TitleMark", _plate);
            _mark = wordmark != null ? wordmark.rectTransform
                : Text("TitleFallback", _plate, UiStrings.MainTitle, 35, Paper, true);
            _headline = Text("Headline", _plate, "跳过断崖，稳住落点。", 21, Paper);
            _subhead = Text("Subhead", _plate, "瞄准，把对手打下浮岛。", 15, Muted);
            _playPanel = Block("PlayBorder", _plate, Sky);
            _playCue = Text("Modes", _plate, "单人闯关  /  自由对战", 13, Muted);

            _artBoard = Block("BattlefieldBoard", _plate, Slab);
            _artLabel = Text("BattlefieldLabel", _plate, "实机关卡选景", 13, Muted);
            _artDash = Block("ViewTag", _plate, Gold);
            _hero = LoadArt("InkPass", _plate);
            _artName = Text("InkPassCaption", _plate, "千嶂飞练", 19, Paper);
            if (_hero == null) _artName.gameObject.SetActive(false);
            _snow = LoadArt("Snowfield", _plate);
            _sand = LoadArt("SandRift", _plate);
            _snowCaption = Text("SnowfieldCaption", _plate, "极夜星仪", 13, Paper);
            _sandCaption = Text("SandRiftCaption", _plate, "鸣沙悬日", 13, Paper);

            _battle = MoveButton(play, 19);
            _settings = MoveButton(settings, 15);
            _quit = MoveButton(quit, 15);
            _debug = MoveButton(debug, 12);
            _crew = MoveButton(crew, 12);
            _version = MoveText(version);
            _status = MoveText(status);

            if (play is SketchButton primary) primary.Sticky = true;
            var label = SketchButton.LabelOf(play);
            if (label != null) label.text = "开始游戏";

            // 浅色细条画在按钮边框外，仍由原有 SketchButton 接命中和键盘焦点。
            Arrange();
        }

        RectTransform MoveButton(Button button, int size)
        {
            if (button == null) return null;
            var rect = (RectTransform)button.transform;
            rect.SetParent(_plate, false);
            rect.localScale = Vector3.one;
            foreach (var label in button.GetComponentsInChildren<TextMeshProUGUI>(true))
                label.fontSize = size;
            return rect;
        }

        RectTransform MoveText(TextMeshProUGUI existing)
        {
            if (existing == null) return null;
            existing.transform.SetParent(_plate, false);
            existing.alignment = TextAlignmentOptions.Left;
            existing.raycastTarget = false;
            existing.color = Muted;
            existing.fontSize = 11;
            return existing.rectTransform;
        }

        void OnRectTransformDimensionsChange() => Arrange();
        void LateUpdate() => Arrange();

        void Arrange()
        {
            if (_plate == null) return;
            var viewport = (RectTransform)transform;
            Vector2 size = viewport.rect.size;
            if (size == _lastSize || size.x <= 0f || size.y <= 0f) return;
            _lastSize = size;

            bool compact = size.x / size.y < 1.39f;
            Vector2 design = compact ? CompactSize : WideSize;
            float scale = Mathf.Min(size.x / design.x, size.y / design.y);
            _plate.sizeDelta = design;
            _plate.localScale = new Vector3(scale, scale, 1f);
            _plate.anchoredPosition = Vector2.zero;

            Box(_topEdge, compact ? 27 : 48, compact ? 25 : 36, compact ? 406 : 864, 1);
            Box(_footEdge, compact ? 27 : 48, compact ? 500 : 496, compact ? 406 : 864, 1);

            if (compact) ArrangeCompact();
            else ArrangeWide();

            if (_snow != null) _snow.gameObject.SetActive(!compact);
            if (_sand != null) _sand.gameObject.SetActive(!compact);
            _snowCaption.gameObject.SetActive(!compact && _snow != null);
            _sandCaption.gameObject.SetActive(!compact && _sand != null);
        }

        void ArrangeWide()
        {
            Box(_overline, 49, 67, 315, 20);
            Box(_mark, 46, 97, 316, 78);
            Box(_headline, 50, 201, 317, 33);
            Box(_subhead, 50, 239, 317, 26);
            Box(_playPanel, 49, 291, 293, 56);
            Box(_battle, 51, 292, 290, 54);
            Box(_playCue, 50, 351, 290, 19);
            Box(_settings, 49, 390, 142, 39);
            Box(_quit, 200, 390, 142, 39);
            Box(_debug, 49, 447, 142, 30);
            Box(_crew, 200, 447, 142, 30);
            Box(_version, 49, 506, 195, 18);
            Box(_status, 248, 506, 654, 18);
            Box(_artBoard, 379, 57, 533, 421);
            Box(_artDash, 392, 71, 5, 11);
            Box(_artLabel, 406, 65, 240, 23);
            Photo(_hero, 391, 95, 509, 286);
            Box(_artName, 394, 392, 150, 35);
            Photo(_snow, 560, 387, 157, 66);
            Photo(_sand, 728, 387, 157, 66);
            Box(_snowCaption, 561, 456, 157, 19);
            Box(_sandCaption, 729, 456, 157, 19);
        }

        void ArrangeCompact()
        {
            Box(_overline, 28, 34, 318, 18);
            Box(_mark, 26, 56, 294, 73);
            Box(_headline, 29, 132, 350, 30);
            Box(_subhead, 29, 162, 350, 22);
            Box(_artBoard, 26, 192, 408, 207);
            Box(_artDash, 35, 204, 4, 10);
            Box(_artLabel, 47, 198, 200, 20);
            Photo(_hero, 35, 224, 389, 147);
            Box(_artName, 36, 374, 200, 22);
            Box(_playPanel, 27, 409, 405, 48);
            Box(_battle, 29, 410, 402, 46);
            Box(_playCue, 30, 457, 395, 17);
            if (_debug != null)
            {
                Box(_settings, 27, 478, 99, 30);
                Box(_quit, 130, 478, 99, 30);
                Box(_debug, 234, 478, 99, 30);
                Box(_crew, 337, 478, 98, 30);
            }
            else
            {
                Box(_settings, 27, 478, 199, 30);
                Box(_quit, 233, 478, 201, 30);
            }
            Box(_footEdge, 27, 514, 406, 1);
            Box(_version, 28, 521, 175, 19);
            Box(_status, 205, 521, 230, 19);
        }

        static RectTransform Text(string name, Transform parent, string value, float size, Color color,
            bool title = false)
        {
            var t = Rect(name, parent).gameObject.AddComponent<TextMeshProUGUI>();
            var font = title ? UiScreenBuilder.TitleFont : UiScreenBuilder.BodyFont;
            if (font != null) t.font = font;
            t.text = value;
            t.fontSize = size;
            t.color = color;
            t.raycastTarget = false;
            t.enableWordWrapping = false;
            t.overflowMode = TextOverflowModes.Ellipsis;
            t.alignment = TextAlignmentOptions.Left;
            return t.rectTransform;
        }

        static RectTransform Block(string name, Transform parent, Color color)
        {
            var image = Rect(name, parent).gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image.rectTransform;
        }

        static RawImage LoadArt(string name, Transform parent)
        {
            var texture = Resources.Load<Texture2D>("MainMenu/" + name);
            if (texture == null) return null;
            var image = Rect(name, parent).gameObject.AddComponent<RawImage>();
            image.texture = texture;
            image.raycastTarget = false;
            return image;
        }

        static void Photo(RawImage image, float x, float y, float w, float h)
        {
            if (image == null) return;
            Box(image.rectTransform, x, y, w, h);
            if (image.texture == null) return;
            float goalAspect = w / h, imageAspect = (float)image.texture.width / image.texture.height;
            float u = Mathf.Min(1f, goalAspect / imageAspect), v = Mathf.Min(1f, imageAspect / goalAspect);
            image.uvRect = new Rect((1f - u) * .5f, (1f - v) * .5f, u, v);
        }

        static RectTransform Rect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var r = (RectTransform)go.transform;
            r.SetParent(parent, false);
            return r;
        }

        static void Box(RectTransform r, float x, float y, float width, float height)
        {
            if (r == null) return;
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0f, 1f);
            r.anchoredPosition = new Vector2(x, -y);
            r.sizeDelta = new Vector2(width, height);
        }
    }
}
