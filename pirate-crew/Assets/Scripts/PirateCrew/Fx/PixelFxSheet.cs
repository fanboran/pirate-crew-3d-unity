using System;
using UnityEngine;

namespace PirateCrew.Fx
{
    /// <summary>
    /// pixelfx 精灵图 JSON（Aseprite 风格）的 DTO 与解析。
    ///
    /// 【生成侧】<c>node tools/render.mjs &lt;effect&gt; --sheet</c> 产出
    /// "透明 PNG 网格 + Aseprite JSON"；本类只读取 Unity 侧需要的字段：
    /// 帧矩形、帧数、fps、循环、帧尺寸、轴心、列数。
    /// 【坐标系】Aseprite 的帧矩形 y 轴自顶向下，Unity 纹理坐标自底向上——
    /// <see cref="CreateSprites"/> 里做翻转，轴心同样按 1 - y/h 翻转。
    /// </summary>
    [Serializable]
    public sealed class PixelFxFrameRect
    {
        public int x;
        public int y;
        public int w;
        public int h;
    }

    [Serializable]
    public sealed class PixelFxFrame
    {
        public string filename;
        public PixelFxFrameRect frame;
        public int duration;
    }

    [Serializable]
    public sealed class PixelFxSheetSize
    {
        public int w;
        public int h;
    }

    [Serializable]
    public sealed class PixelFxInfo
    {
        public string id;
        public string name;
        public float fps;
        public bool loop;
        public int frames;
        public int[] frameSize;
        public int[] pivot;
        public int columns;
    }

    [Serializable]
    public sealed class PixelFxMeta
    {
        public string image;
        public PixelFxSheetSize size;
        public PixelFxInfo pixelfx;
    }

    [Serializable]
    public sealed class PixelFxJson
    {
        public PixelFxFrame[] frames;
        public PixelFxMeta meta;
    }

    /// <summary>
    /// 解析后的 pixelfx 精灵表：帧矩形 + 播放参数，能把一张纹理切成 Sprite[]。
    /// 纯托管数据（JsonUtility + Sprite.Create 在 Unity 侧调用）。
    /// </summary>
    public sealed class PixelFxSheet
    {
        public PixelFxFrame[] Frames { get; private set; }
        public int FrameWidth { get; private set; }
        public int FrameHeight { get; private set; }
        public float Fps { get; private set; }
        public bool Loop { get; private set; }
        public int Columns { get; private set; }

        /// <summary>轴心（像素，Aseprite 顶左原点）。</summary>
        public Vector2 PivotPixels { get; private set; }

        public int FrameCount => Frames != null ? Frames.Length : 0;

        /// <summary>从 pixelfx 的 JSON 文本解析；结构不完整时返回 null。</summary>
        public static PixelFxSheet Parse(string json)
        {
            if (string.IsNullOrEmpty(json))
                return null;

            PixelFxJson data;
            try
            {
                data = JsonUtility.FromJson<PixelFxJson>(json);
            }
            catch (Exception)
            {
                return null;
            }

            if (data == null || data.frames == null || data.frames.Length == 0)
                return null;
            if (data.meta == null || data.meta.pixelfx == null)
                return null;

            PixelFxInfo info = data.meta.pixelfx;
            int w = info.frameSize != null && info.frameSize.Length >= 2 ? info.frameSize[0] : 0;
            int h = info.frameSize != null && info.frameSize.Length >= 2 ? info.frameSize[1] : 0;
            if (w <= 0 || h <= 0)
            {
                // 元数据缺失时回落到首帧矩形。
                w = data.frames[0].frame.w;
                h = data.frames[0].frame.h;
            }

            return new PixelFxSheet
            {
                Frames = data.frames,
                FrameWidth = w,
                FrameHeight = h,
                Fps = info.fps > 0f ? info.fps : 30f,
                Loop = info.loop,
                Columns = info.columns > 0 ? info.columns : data.frames.Length,
                PivotPixels = info.pivot != null && info.pivot.Length >= 2
                    ? new Vector2(info.pivot[0], info.pivot[1])
                    : new Vector2(w * 0.5f, h * 0.5f),
            };
        }

        /// <summary>
        /// 按帧矩形把整张纹理切成 Sprite[]。
        /// <paramref name="pixelsPerUnit"/> = 每世界单位的像素数：传 frameHeight 时整帧高 = 1 世界单位，
        /// 调用方再用 transform.localScale 定实际大小（避免每次生成都重切）。
        /// </summary>
        public Sprite[] CreateSprites(Texture2D texture, float pixelsPerUnit)
        {
            if (texture == null || Frames == null)
                return Array.Empty<Sprite>();

            float ppu = pixelsPerUnit > 0f ? pixelsPerUnit : FrameHeight;
            Vector2 pivot = new Vector2(
                Mathf.Clamp01(PivotPixels.x / FrameWidth),
                Mathf.Clamp01(1f - PivotPixels.y / FrameHeight));

            var sprites = new Sprite[Frames.Length];
            for (int i = 0; i < Frames.Length; i++)
            {
                PixelFxFrameRect r = Frames[i].frame;
                // Aseprite y 自顶向下 → Unity y 自底向上。
                var rect = new Rect(r.x, texture.height - r.y - r.h, r.w, r.h);
                sprites[i] = Sprite.Create(
                    texture, rect, pivot, ppu, 0, SpriteMeshType.FullRect);
            }

            return sprites;
        }
    }
}
