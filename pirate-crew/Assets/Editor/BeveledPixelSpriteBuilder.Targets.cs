// BeveledPixelSpriteBuilder 的 烘焙目标表与资产取用 分片。
// 入口与契约见 BeveledPixelSpriteBuilder.cs。
// 本文件只含搬运成员，逻辑未改。

using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Tone = PirateCrew.UI.PixelTone;
using Piece = PirateCrew.UI.PixelPiece;
using State = PirateCrew.UI.PixelState;

namespace PirateCrew.EditorTools
{
    public static partial class BeveledPixelSpriteBuilder
    {
        // ==================================================================
        // 七、公开取用（装配侧走这里，别自己去 LoadAssetAtPath）
        // ==================================================================

        static readonly Dictionary<string, Sprite> s_cache = new Dictionary<string, Sprite>();

        /// <summary>tone 的亮档（装配侧要拿同族色给文字/线框时用，别再自己调色）。</summary>
        public static Color32 LightOf(Tone tone) { return RampOf(tone).S4; }
        /// <summary>tone 的中间档（= Plate 的底色）。</summary>
        public static Color32 MidOf(Tone tone) { return RampOf(tone).S3; }
        /// <summary>tone 的暗档。</summary>
        public static Color32 DarkOf(Tone tone) { return RampOf(tone).S2; }

        /// <summary>资产名（<c>Pixel_&lt;Piece&gt;_&lt;Tone&gt;[_Hover|_Pressed].png</c>）。</summary>
        public static string AssetNameOf(Tone tone, Piece piece, State state)
        {
            return "Pixel_" + piece + "_" + tone + StateSuffix(state);
        }

        static string StateSuffix(State state)
        {
            switch (state)
            {
                case State.Pressed: return "_Pressed";
                case State.Hovered: return "_Hover";
                default: return "";
            }
        }

        /// <summary>键盘焦点框 Sprite（蓝白方环）。</summary>
        public static Sprite GetFocus()
        {
            return GetOrBake("Pixel_Focus", path =>
            {
                Color32[] c = FocusColors();
                Texture2D texture = CreateRingTexture(c[0], c[1], out Vector4 border);
                return Generate(path, texture, border);
            });
        }

        static Sprite GetOrBake(string name, Func<string, Sprite> bake)
        {
            if (s_cache.TryGetValue(name, out Sprite cached) && cached != null)
                return cached;

            string path = SpriteFolder + "/" + name + ".png";
            Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            if (sprite == null)
                sprite = bake(path);

            s_cache[name] = sprite;
            return sprite;
        }

        // ==================================================================
        // 八、烘焙目标表（接触表顺序 = 这个顺序；契约测试也读它）
        // ==================================================================

        /// <summary>
        /// 全部要烘焙的资产（**只余 Ase 直切件族之外的两件程序化件**）。
        /// 【tone 贴图件族已退役（W3）】Plate/Track/Fill/Panel/Tab/Ring/Pip/Separator/Shadow
        /// 九族不再程序化烘焙；theme 控件件一律走 <see cref="BakeAsepriteParts"/> 从
        /// sheet.png 直切（现役管线）。本表只留：焦点框（Pixel_Focus）+ 存件的 tone 族
        /// 窗体皮（Pixel_Window_*；仍供 PixelSkin.Window 出口）。
        /// </summary>
        public static BakeTarget[] Targets()
        {
            var list = new List<BakeTarget>();

            list.Add(NewTarget("Pixel_Focus"));

            // 存件 tone 族窗体（×1）。其余 theme 控件件无程序化画法，走 BakeAsepriteParts。
            foreach (Tone tone in Enum.GetValues(typeof(Tone)))
                list.Add(NewTarget(AssetNameOf(tone, Piece.Window, State.Normal)));

            return list.ToArray();
        }

        /// <summary>资产名 → 画法族（判据分流用；与 <see cref="CreateByName"/> 的路由一一对应）。
        /// 只余 ring（Pixel_Focus 方环）与 window（tone 族窗体）两族。</summary>
        public static string KindOfName(string name)
        {
            if (name == "Pixel_Focus")
                return "ring";
            return "window";
        }

        static BakeTarget NewTarget(string name)
        {
            string kind = KindOfName(name);
            int w, h;
            Vector4 border;
            switch (kind)
            {
                case "ring":
                    w = RingSize; h = RingSize;
                    border = new Vector4(RingBorder, RingBorder, RingBorder, RingBorder);
                    break;
                default:
                    // window：13×24，切片 左3/下5/右3/上15
                    w = WindowTemplate[0].Length;
                    h = WindowTemplate.Length;
                    border = new Vector4(3, 5, 3, 15);
                    break;
            }
            return new BakeTarget
            {
                name = name,
                assetPath = SpriteFolder + "/" + name + ".png",
                width = w,
                height = h,
                border = border,
                isFill = false,
                kind = kind,
            };
        }

        /// <summary>把目标名字解析回画法（<see cref="Targets"/> 的逆）。</summary>
        static Texture2D CreateByName(string name, out Vector4 border)
        {
            if (name == "Pixel_Focus")
            {
                Color32[] c = FocusColors();
                return CreateRingTexture(c[0], c[1], out border);
            }
            // Pixel_Window_<Tone>
            return BuildWindowFromTemplate(RampOf(ToneOfName(name)), out border);
        }

        /// <summary>从资产名解析 tone（<c>Pixel_Plate_Frame[_Hover|_Pressed]</c> → <c>Tone.Frame</c>）。</summary>
        static Tone ToneOfName(string name)
        {
            string rest = name.Substring("Pixel_".Length);
            int cut = rest.IndexOf('_');
            return (Tone)Enum.Parse(typeof(Tone), ParseToneTail(rest.Substring(cut + 1)));
        }

        static string ParseToneTail(string tail)
        {
            return tail.EndsWith("_Pressed", StringComparison.Ordinal)
                ? tail.Substring(0, tail.Length - "_Pressed".Length)
                : tail.EndsWith("_Hover", StringComparison.Ordinal)
                    ? tail.Substring(0, tail.Length - "_Hover".Length)
                    : tail;
        }
    }
}
