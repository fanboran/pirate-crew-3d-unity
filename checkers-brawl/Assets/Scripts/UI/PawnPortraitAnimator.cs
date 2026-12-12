using System.Collections.Generic;
using CheckersBrawl.Data;
using CheckersBrawl.UI.Skin;
using UnityEngine;
using UnityEngine.UI;

namespace CheckersBrawl.UI
{
    /// <summary>2D 像素棋子动态头像的 6 种情绪/动作态。</summary>
    public enum PawnPortraitState
    {
        Idle = 0,
        Selected = 1,
        Aiming = 2,
        Thrown = 3,
        Hit = 4,
        LowHp = 5,
        Victory = 6,
    }

    /// <summary>
    /// 战斗 HUD 2D 像素棋子动态头像驱动器（32×32 点阵，严格对应现有球头+圆台 3D 棋子模型轮廓，
    /// 不改动任何 3D 模型），同时提供顶栏 8×10 微型棋子轮廓 pip 与 20×20 像素武器图标的程序化生成与缓存。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PawnPortraitAnimator : MonoBehaviour
    {
        const int PortraitSize = 32;
        const float AnimFps = 6f;

        [SerializeField] Image targetImage;

        int _teamIndex;
        PawnPortraitState _state = PawnPortraitState.Idle;
        PawnPortraitState _overrideState = PawnPortraitState.Idle;
        float _overrideTimer;
        int _lastFrame = -1;
        int _lastTeam = -1;
        PawnPortraitState _lastDrawnState = (PawnPortraitState)(-1);

        static readonly Dictionary<int, Sprite> s_PortraitCache = new Dictionary<int, Sprite>();
        static readonly Dictionary<int, Sprite> s_MiniPawnCache = new Dictionary<int, Sprite>();
        static readonly Dictionary<WeaponId, Sprite> s_WeaponIconCache = new Dictionary<WeaponId, Sprite>();

        static readonly Color32 Ink = new Color32(22, 20, 28, 255);
        static readonly Color32 HeadLight = new Color32(252, 240, 214, 255);
        static readonly Color32 HeadMid = new Color32(236, 208, 172, 255);
        static readonly Color32 HeadShade = new Color32(188, 152, 118, 255);
        static readonly Color32 EyeWhite = new Color32(255, 255, 255, 255);
        static readonly Color32 SweatCyan = new Color32(118, 224, 255, 255);
        static readonly Color32 FlashWhite = new Color32(255, 252, 240, 255);

        public void BindImage(Image image)
        {
            targetImage = image;
            _lastFrame = -1;
        }

        public void SetUnit(int teamIndex, PawnPortraitState baseState)
        {
            _teamIndex = teamIndex;
            _state = baseState;
            RefreshFrame(force: false);
        }

        public void TriggerTransientState(PawnPortraitState transientState, float duration = 0.45f)
        {
            _overrideState = transientState;
            _overrideTimer = Mathf.Max(0.1f, duration);
            RefreshFrame(force: true);
        }

        void Awake()
        {
            if (targetImage == null)
                targetImage = GetComponent<Image>();
        }

        void OnEnable()
        {
            RefreshFrame(force: true);
        }

        void Update()
        {
            if (_overrideTimer > 0f)
            {
                _overrideTimer -= Time.unscaledDeltaTime;
                if (_overrideTimer < 0f)
                    _overrideTimer = 0f;
            }
            RefreshFrame(force: false);
        }

        void RefreshFrame(bool force)
        {
            if (targetImage == null)
                return;

            PawnPortraitState effective = _overrideTimer > 0f ? _overrideState : _state;
            int frame = Mathf.FloorToInt(Time.unscaledTime * AnimFps) % 2;
            if (!force && frame == _lastFrame && _teamIndex == _lastTeam && effective == _lastDrawnState)
                return;

            _lastFrame = frame;
            _lastTeam = _teamIndex;
            _lastDrawnState = effective;

            targetImage.sprite = GetOrCreatePortraitSprite(_teamIndex, effective, frame);
            targetImage.color = Color.white;
        }

        // ------------------------------------------------------------------
        // 32×32 像素棋子头像生成
        // ------------------------------------------------------------------

        public static Sprite GetOrCreatePortraitSprite(int teamIndex, PawnPortraitState state, int frame)
        {
            int key = (teamIndex & 3) | ((int)state << 3) | ((frame & 1) << 8);
            if (s_PortraitCache.TryGetValue(key, out Sprite cached) && cached != null)
                return cached;

            var tex = new Texture2D(PortraitSize, PortraitSize, TextureFormat.RGBA32, mipChain: false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                name = $"PawnPortrait_T{teamIndex}_{state}_{frame}",
            };

            var pixels = new Color32[PortraitSize * PortraitSize];
            Color teamBase = UiSkin.TeamFill(teamIndex);
            Color32 bodyMain = (Color32)teamBase;
            Color32 bodyHi = (Color32)Color.Lerp(teamBase, Color.white, 0.32f);
            Color32 bodyLo = (Color32)Color.Lerp(teamBase, Color.black, 0.36f);

            // 背景暗槽微渐变
            for (int y = 0; y < PortraitSize; y++)
            {
                byte bg = (byte)(30 + y / 4);
                var bgCol = new Color32(bg, (byte)(bg + 2), (byte)(bg + 8), 255);
                for (int x = 0; x < PortraitSize; x++)
                    pixels[y * PortraitSize + x] = bgCol;
            }

            int dx = 0;
            int dy = 0;
            if (state == PawnPortraitState.Idle)
                dy = frame == 1 ? 1 : 0;
            else if (state == PawnPortraitState.Aiming)
                dx = -1;
            else if (state == PawnPortraitState.Thrown)
                dx = frame == 0 ? 2 : 1;
            else if (state == PawnPortraitState.Hit)
                dx = frame == 0 ? -2 : 2;
            else if (state == PawnPortraitState.Victory)
                dy = frame == 1 ? 3 : 0;

            bool flash = state == PawnPortraitState.Hit && frame == 0;

            // 圆台身躯（y: 3..16）
            for (int y = 3; y <= 16; y++)
            {
                float t = (y - 3f) / 13f;
                int halfW = Mathf.RoundToInt(Mathf.Lerp(9.5f, 5.2f, t));
                int cx = 16 + dx;
                int py = y + dy;
                for (int x = cx - halfW - 1; x <= cx + halfW + 1; x++)
                {
                    if (!InBounds(x, py, PortraitSize))
                        continue;
                    bool border = x == cx - halfW - 1 || x == cx + halfW + 1 || y == 3;
                    Color32 col = border ? Ink : (flash ? FlashWhite : (x < cx - 2 ? bodyHi : (x > cx + 2 ? bodyLo : bodyMain)));
                    pixels[py * PortraitSize + x] = col;
                }
            }

            // 球头（中心 (16+dx, 22+dy)，半径 6）
            int headCx = 16 + dx;
            int headCy = 22 + dy;
            for (int y = headCy - 7; y <= headCy + 7; y++)
            {
                for (int x = headCx - 7; x <= headCx + 7; x++)
                {
                    if (!InBounds(x, y, PortraitSize))
                        continue;
                    int rx = x - headCx;
                    int ry = y - headCy;
                    int d2 = rx * rx + ry * ry;
                    if (d2 > 49)
                        continue;
                    if (d2 >= 36)
                    {
                        pixels[y * PortraitSize + x] = Ink;
                        continue;
                    }
                    if (flash)
                    {
                        pixels[y * PortraitSize + x] = FlashWhite;
                    }
                    else if (rx <= -2 && ry >= 1)
                    {
                        pixels[y * PortraitSize + x] = HeadLight;
                    }
                    else if (rx >= 3 || ry <= -3)
                    {
                        pixels[y * PortraitSize + x] = HeadShade;
                    }
                    else
                    {
                        pixels[y * PortraitSize + x] = HeadMid;
                    }
                }
            }

            // 像素眼神（区分状态：选中亮眼 / 瞄准眯眼 / 受击 X 眼）
            int eyeY = headCy;
            int eyeL = headCx - 2;
            int eyeR = headCx + 2;
            if (state == PawnPortraitState.Hit)
            {
                SetPixelSafe(pixels, PortraitSize, eyeL, eyeY, Ink);
                SetPixelSafe(pixels, PortraitSize, eyeR, eyeY, Ink);
                SetPixelSafe(pixels, PortraitSize, eyeL - 1, eyeY + 1, Ink);
                SetPixelSafe(pixels, PortraitSize, eyeR + 1, eyeY + 1, Ink);
            }
            else if (state == PawnPortraitState.Aiming)
            {
                SetPixelSafe(pixels, PortraitSize, eyeL, eyeY, Ink);
                SetPixelSafe(pixels, PortraitSize, eyeL + 1, eyeY, Ink);
                SetPixelSafe(pixels, PortraitSize, eyeR, eyeY, Ink);
                SetPixelSafe(pixels, PortraitSize, eyeR + 1, eyeY, Ink);
            }
            else
            {
                SetPixelSafe(pixels, PortraitSize, eyeL, eyeY, Ink);
                SetPixelSafe(pixels, PortraitSize, eyeL, eyeY + 1, Ink);
                SetPixelSafe(pixels, PortraitSize, eyeR, eyeY, Ink);
                SetPixelSafe(pixels, PortraitSize, eyeR, eyeY + 1, Ink);
                if (state == PawnPortraitState.Selected && frame == 1)
                {
                    SetPixelSafe(pixels, PortraitSize, eyeL, eyeY + 1, EyeWhite);
                    SetPixelSafe(pixels, PortraitSize, eyeR, eyeY + 1, EyeWhite);
                }
            }

            // 残血冒汗滴
            if (state == PawnPortraitState.LowHp)
            {
                int sy = headCy + 3 - frame;
                int sx = headCx + 6;
                SetPixelSafe(pixels, PortraitSize, sx, sy, SweatCyan);
                SetPixelSafe(pixels, PortraitSize, sx, sy - 1, SweatCyan);
            }

            tex.SetPixels32(pixels);
            tex.Apply(updateMipmaps: false, makeNoLongerReadable: true);

            Sprite sprite = Sprite.Create(
                tex, new Rect(0, 0, PortraitSize, PortraitSize), new Vector2(0.5f, 0.5f), 1f);
            s_PortraitCache[key] = sprite;
            return sprite;
        }

        // ------------------------------------------------------------------
        // 顶栏 8×10 微型棋子轮廓 pip 图标
        // ------------------------------------------------------------------

        public static Sprite GetOrCreateMiniPawnSprite(int teamIndex)
        {
            if (s_MiniPawnCache.TryGetValue(teamIndex, out Sprite cached) && cached != null)
                return cached;

            const int w = 8;
            const int h = 10;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, mipChain: false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                name = $"MiniPawnPip_T{teamIndex}",
            };

            var pixels = new Color32[w * h];
            Color team = UiSkin.TeamFill(teamIndex);
            Color32 main = (Color32)team;
            Color32 hi = (Color32)Color.Lerp(team, Color.white, 0.35f);
            Color32 clear = new Color32(0, 0, 0, 0);
            for (int i = 0; i < pixels.Length; i++)
                pixels[i] = clear;

            // 8×10 棋子点阵（球头 + 梯形底座 + 1px 墨边）
            string[] rows =
            {
                "..KKKK..",
                ".KHHKK..",
                ".KHHHHK.",
                "..KKKK..",
                "..KMMK..",
                ".KHHMMK.",
                ".KHHMMK.",
                "KHHMMMMK",
                "KMMMMMMK",
                "KKKKKKKK",
            };

            for (int r = 0; r < h; r++)
            {
                string line = rows[h - 1 - r];
                for (int c = 0; c < w; c++)
                {
                    char ch = line[c];
                    if (ch == 'K') pixels[r * w + c] = Ink;
                    else if (ch == 'H') pixels[r * w + c] = hi;
                    else if (ch == 'M') pixels[r * w + c] = main;
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(updateMipmaps: false, makeNoLongerReadable: true);
            Sprite sprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 1f);
            s_MiniPawnCache[teamIndex] = sprite;
            return sprite;
        }

        // ------------------------------------------------------------------
        // 20×20 像素武器图标（自绘高辨识度剪影 + 1px 墨边）
        // ------------------------------------------------------------------

        public static Sprite GetOrCreateWeaponIconSprite(WeaponId id)
        {
            if (s_WeaponIconCache.TryGetValue(id, out Sprite cached) && cached != null)
                return cached;

            const int size = 20;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, mipChain: false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                name = $"WeaponIcon_{id}",
            };

            var pixels = new Color32[size * size];
            Color32 clear = new Color32(0, 0, 0, 0);
            for (int i = 0; i < pixels.Length; i++)
                pixels[i] = clear;

            Color32 primary = WeaponPrimaryColor(id);
            Color32 accent = WeaponAccentColor(id);

            switch (id)
            {
                case WeaponId.PiecesOfEight:
                    // 堆叠金币图标
                    DrawCircle(pixels, size, 10, 9, 6, primary, accent);
                    DrawCircle(pixels, size, 12, 11, 5, accent, EyeWhite);
                    break;
                case WeaponId.Dynamite:
                    // 红色雷管束 + 导火索火花
                    DrawRect(pixels, size, 6, 4, 13, 14, primary);
                    DrawRect(pixels, size, 6, 8, 13, 10, Ink);
                    DrawPixelSpark(pixels, size, 12, 16, accent);
                    break;
                case WeaponId.Banana:
                    // 弯月香蕉
                    for (int i = 0; i < 9; i++)
                    {
                        int bx = 5 + i;
                        int by = 6 + Mathf.RoundToInt(Mathf.Sin(i / 8f * Mathf.PI) * 7f);
                        DrawRect(pixels, size, bx, by, bx + 2, by + 2, primary);
                    }
                    break;
                case WeaponId.Mine:
                    // 带触角水雷
                    DrawCircle(pixels, size, 10, 10, 5, primary, accent);
                    DrawRect(pixels, size, 9, 15, 10, 18, Ink);
                    DrawRect(pixels, size, 9, 2, 10, 4, Ink);
                    DrawRect(pixels, size, 2, 9, 4, 10, Ink);
                    DrawRect(pixels, size, 15, 9, 18, 10, Ink);
                    SetPixelSafe(pixels, size, 10, 10, accent);
                    break;
                case WeaponId.GunpowderBarrel:
                case WeaponId.WoodenCrate:
                    // 木箱 / 火药桶方体
                    DrawRect(pixels, size, 4, 4, 15, 15, primary);
                    DrawRect(pixels, size, 4, 9, 15, 10, accent);
                    break;
                default:
                    // 默认炸弹 / 炮弹球体 + 导火索火星
                    DrawCircle(pixels, size, 9, 8, 6, primary, accent);
                    SetPixelSafe(pixels, size, 13, 14, Ink);
                    SetPixelSafe(pixels, size, 14, 15, Ink);
                    DrawPixelSpark(pixels, size, 15, 16, accent);
                    break;
            }

            tex.SetPixels32(pixels);
            tex.Apply(updateMipmaps: false, makeNoLongerReadable: true);
            Sprite sprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 1f);
            s_WeaponIconCache[id] = sprite;
            return sprite;
        }

        static Color32 WeaponPrimaryColor(WeaponId id)
        {
            switch (id)
            {
                case WeaponId.CherryBomb: return new Color32(218, 56, 66, 255);
                case WeaponId.Dynamite: return new Color32(212, 64, 48, 255);
                case WeaponId.Banana: return new Color32(246, 212, 68, 255);
                case WeaponId.PiecesOfEight: return new Color32(242, 194, 62, 255);
                case WeaponId.Mine: return new Color32(82, 94, 108, 255);
                case WeaponId.GunpowderBarrel: return new Color32(168, 72, 52, 255);
                case WeaponId.WoodenCrate: return new Color32(176, 132, 82, 255);
                case WeaponId.Boulder: return new Color32(138, 142, 152, 255);
                default: return new Color32(68, 76, 92, 255);
            }
        }

        static Color32 WeaponAccentColor(WeaponId id)
        {
            switch (id)
            {
                case WeaponId.PiecesOfEight: return new Color32(255, 232, 132, 255);
                case WeaponId.Mine: return new Color32(242, 68, 68, 255);
                case WeaponId.WoodenCrate: return new Color32(120, 86, 52, 255);
                default: return new Color32(255, 192, 64, 255);
            }
        }

        static void DrawCircle(Color32[] pixels, int size, int cx, int cy, int r, Color32 fill, Color32 hi)
        {
            int r2 = r * r;
            int out2 = (r + 1) * (r + 1);
            for (int y = cy - r - 1; y <= cy + r + 1; y++)
            {
                for (int x = cx - r - 1; x <= cx + r + 1; x++)
                {
                    if (!InBounds(x, y, size))
                        continue;
                    int dx = x - cx;
                    int dy = y - cy;
                    int d2 = dx * dx + dy * dy;
                    if (d2 > out2)
                        continue;
                    if (d2 > r2)
                        pixels[y * size + x] = Ink;
                    else
                        pixels[y * size + x] = (dx <= -1 && dy >= 1) ? hi : fill;
                }
            }
        }

        static void DrawRect(Color32[] pixels, int size, int x0, int y0, int x1, int y1, Color32 fill)
        {
            for (int y = y0; y <= y1; y++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    if (!InBounds(x, y, size))
                        continue;
                    bool edge = x == x0 || x == x1 || y == y0 || y == y1;
                    pixels[y * size + x] = edge ? Ink : fill;
                }
            }
        }

        static void DrawPixelSpark(Color32[] pixels, int size, int cx, int cy, Color32 col)
        {
            SetPixelSafe(pixels, size, cx, cy, EyeWhite);
            SetPixelSafe(pixels, size, cx - 1, cy, col);
            SetPixelSafe(pixels, size, cx + 1, cy, col);
            SetPixelSafe(pixels, size, cx, cy - 1, col);
            SetPixelSafe(pixels, size, cx, cy + 1, col);
        }

        static bool InBounds(int x, int y, int size) => x >= 0 && x < size && y >= 0 && y < size;

        static void SetPixelSafe(Color32[] pixels, int size, int x, int y, Color32 col)
        {
            if (InBounds(x, y, size))
                pixels[y * size + x] = col;
        }
    }
}
