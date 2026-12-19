using CheckersBrawl.UI.Skin;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CheckersBrawl.UI
{
    /// <summary>
    /// 只有场景取景按屏幕宽高裁切。菜单本身就是库里的原生窗体、标题带和按钮，
    /// 所有坐标用画布像素；不缩放控件，也不额外画按钮外框。
    /// </summary>
    [DisallowMultipleComponent]
    internal sealed class MainMenuLanding : MonoBehaviour
    {
        RectTransform _window;
        RawImage _art;
        TextMeshProUGUI _version, _status;
        Button[] _entries;
        string[] _entryIcons;
        int _width, _height;

        internal static void Mount(RectTransform window, Button play, Button settings, Button quit,
            Button debug, Button crew, TextMeshProUGUI version, TextMeshProUGUI status)
        {
            var root = RuntimeUiBuilder.CreateRect("MainMenuLanding", window.parent);
            root.SetSiblingIndex(window.GetSiblingIndex());
            RuntimeUiBuilder.Stretch(root);
            var landing = root.gameObject.AddComponent<MainMenuLanding>();
            landing._window = window;
            landing._version = version;
            landing._status = status;
            landing._art = root.gameObject.AddComponent<RawImage>();
            landing._art.texture = Resources.Load<Texture2D>("MainMenu/InkPass");
            landing._art.enabled = landing._art.texture != null;
            landing._art.raycastTarget = false;
            // 烘焙的三枚发行控件原样保留，只有开发构建才有额外入口。
            if (debug != null && crew != null)
            {
                landing._entries = new[] { play, settings, quit, debug, crew };
                landing._entryIcons = new[] { "ui_battle", "ui_settings", "ui_quit", "ui_debug", "ui_crew" };
            }
            else
            {
                landing._entries = new[] { play, settings, quit };
                landing._entryIcons = new[] { "ui_battle", "ui_settings", "ui_quit" };
            }
            var column = window.GetComponent<VerticalLayoutGroup>();
            if (column != null) column.enabled = false;
            foreach (Button entry in landing._entries)
                if (entry != null) entry.transform.SetAsLastSibling();
            landing.LateUpdate();
        }

        void LateUpdate()
        {
            var canvas = (RectTransform)transform;
            int w = Mathf.FloorToInt(canvas.rect.width);
            int h = Mathf.FloorToInt(canvas.rect.height);
            if (w < 1 || h < 1 || (_width == w && _height == h)) return;
            _width = w;
            _height = h;

            if (_art.texture != null)
            {
                float view = (float)w / h;
                float native = (float)_art.texture.width / _art.texture.height;
                float x = Mathf.Min(1f, view / native), y = Mathf.Min(1f, native / view);
                // 竖屏保住日轮和塔，超宽屏不截断上方的日轮。
                _art.uvRect = new Rect((1f - x) * .59f, (1f - y) * .77f, x, y);
            }

            // 极窄开发窗口把附加的两个入口并到末行；不牺牲发行入口的字格和热区。
            bool compact = h < (_entries.Length == 5 ? 172 : 126);
            bool devPair = compact && _entries.Length == 5;
            int rows = devPair ? 4 : _entries.Length;
            int top = Mathf.CeilToInt(UiKit.WindowContentTopOf(_window));
            int pad = compact ? 4 : 8;
            int gap = compact ? 2 : 6;
            int buttonHeight = Mathf.Clamp((h - top - pad - gap * (rows - 1) - 2) / rows, 20, 24);
            int width = Mathf.Min(144, Mathf.Max(120, w - 6));
            int height = top + pad + rows * buttonHeight + (rows - 1) * gap;
            int left = w < width * 2 ? (w - width) / 2 : Mathf.RoundToInt(w * .084f);
            int bottom = h < height + 60 ? (h - height) / 2 : Mathf.RoundToInt((h - height) * .39f);
            _window.anchorMin = _window.anchorMax = _window.pivot = Vector2.zero;
            _window.sizeDelta = new Vector2(width, height);
            _window.anchoredPosition = new Vector2(left, bottom);
            for (int i = 0; i < _entries.Length; i++)
            {
                if (_entries[i] == null) continue;
                var rect = (RectTransform)_entries[i].transform;
                rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.up;
                bool half = devPair && i >= 3;
                int slot = half ? (width - pad * 2 - 2) / 2 : width - pad * 2;
                rect.sizeDelta = new Vector2(slot, buttonHeight);
                rect.anchoredPosition = new Vector2(pad + (half && i == 4 ? slot + 2 : 0),
                    -top - Mathf.Min(i, rows - 1) * (buttonHeight + gap));
            }

            // 整列满宽按钮统一图标列对齐（纵线笔直）；极窄双列按钮单独适配、放不下自动隐图保字。
            if (devPair)
            {
                var fullButtons = new Button[3];
                var fullIcons = new string[3];
                for (int i = 0; i < 3; i++) { fullButtons[i] = _entries[i]; fullIcons[i] = _entryIcons[i]; }
                UiIcons.AlignButtonColumn(fullButtons, fullIcons, iconSize: 12, gap: 4, equalizeWidth: false);
                UiIcons.ApplyButtonIcon(_entries[3], _entryIcons[3], iconSize: 12, gap: 3, expandToFit: false);
                UiIcons.ApplyButtonIcon(_entries[4], _entryIcons[4], iconSize: 12, gap: 3, expandToFit: false);
            }
            else
            {
                UiIcons.AlignButtonColumn(_entries, _entryIcons, iconSize: 12, gap: 4, equalizeWidth: false);
            }

            SetFooter(_version, TextAlignmentOptions.BottomRight, w, bottom);
            SetFooter(_status, TextAlignmentOptions.BottomLeft, w, bottom);
        }

        static void SetFooter(TextMeshProUGUI text, TextAlignmentOptions alignment, int w, int bottom)
        {
            if (text == null) return;
            bool version = alignment == TextAlignmentOptions.BottomRight;
            text.gameObject.SetActive(bottom >= 20 && (!version || w >= 305));
            text.color = new Color32(36, 56, 63, 255);
            text.alignment = alignment;
            text.raycastTarget = false;
            RectTransform box = text.rectTransform;
            box.pivot = box.anchorMin = box.anchorMax = version ? Vector2.right : Vector2.zero;
            box.sizeDelta = new Vector2(version ? 78 : Mathf.Min(213, w - 12), Mathf.Clamp(bottom - 4, 12, 28));
            box.anchoredPosition = new Vector2(version ? -6 : 6, 4);
        }
    }
}
