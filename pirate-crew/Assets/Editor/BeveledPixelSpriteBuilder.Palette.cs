// BeveledPixelSpriteBuilder 的 调色板真源与工程路径 分片。
// 入口与契约见 BeveledPixelSpriteBuilder.cs。
// 本文件只含搬运成员，逻辑未改。

using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using PirateCrew.EditorTools.Art;
using Tone = PirateCrew.UI.PixelTone;

namespace PirateCrew.EditorTools
{
    public static partial class BeveledPixelSpriteBuilder
    {
        // ==================================================================
        // 五、调色板（真源 = 分域 JSON 的合并视图，不读 .asset 镜像）
        // ==================================================================

        static Dictionary<string, Color32> s_slots;

        /// <summary>本生成器引用到的全部槽位 id（判据用：缺槽必须在写盘前红灯，不能烘出品红贴图）。
        /// 【tone 族退役后】只余 tone 阶梯槽位 + 焦点框两色（HERO_BLUE / WHITE_HOT）+ 描边 INK。</summary>
        public static string[] UsedSlotIds()
        {
            var ids = new List<string> { "INK", "WHITE_HOT", "HERO_BLUE" };
            foreach (Tone tone in Enum.GetValues(typeof(Tone)))
            {
                ToneSlots s = SlotsOf(tone);
                ids.Add(s.hi);
                ids.Add(s.mid);
                if (!string.IsNullOrEmpty(s.dark))
                    ids.Add(s.dark);
                if (!string.IsNullOrEmpty(s.deriveDarkFrom))
                    ids.Add(s.deriveDarkFrom);
            }
            return ids.ToArray();
        }

        /// <summary>
        /// 按槽位 id 取色（**读 JSON 真源的合并视图**——共享核心板 + 当前域板，见
        /// <see cref="PaletteBoard"/>；不读 <c>PaletteAsset</c> 镜像——手改 JSON 后忘跑镜像
        /// 生成是真实的坑，生成器不该踩）。装配侧要"平色底"（全屏背景）也走这里。
        /// 缺槽返回**品红**并报错（沿用 <see cref="PaletteAsset.ColorOf"/> 的"一眼可见"口径）；
        /// 正式的缺槽红灯在 <see cref="Verify"/> / <see cref="BuildAll"/> 的预检里。
        /// </summary>
        public static Color32 Slot(string id)
        {
            EnsurePalette();
            if (s_slots.TryGetValue(id, out Color32 c))
                return c;
            Debug.LogError("[BeveledPixelSpriteBuilder] 调色板没有槽位 " + id
                + "（真源 " + PaletteAssetBuilder.JsonPath + " + 当前域板）——该色会渲染成品红。");
            return new Color32(255, 0, 255, 255);
        }

        static void EnsurePalette()
        {
            if (s_slots != null)
                return;

            s_slots = new Dictionary<string, Color32>();
            PaletteJson.Root root;
            try
            {
                root = PaletteBoard.LoadMerged();   // 共享核心 + 当前域（默认 caribbean）的合并视图
            }
            catch (Exception exc)
            {
                Debug.LogError("[BeveledPixelSpriteBuilder] 读不到调色板真源：" + exc.Message);
                return;
            }

            for (int i = 0; i < root.slots.Count; i++)
            {
                PaletteSlot slot = root.slots[i];
                if (slot == null || string.IsNullOrEmpty(slot.id))
                    continue;
                if (!PaletteAsset.ParseHex(slot.hex, out Color color))
                {
                    Debug.LogError("[BeveledPixelSpriteBuilder] 槽位 " + slot.id + " 的 hex 非法：" + slot.hex);
                    continue;
                }
                s_slots[slot.id] = new Color32(
                    (byte)Mathf.RoundToInt(color.r * 255f),
                    (byte)Mathf.RoundToInt(color.g * 255f),
                    (byte)Mathf.RoundToInt(color.b * 255f),
                    255);
            }
        }

        /// <summary>Unity 工程根（<c>&lt;仓库&gt;/pirate-crew</c>）。</summary>
        static string UnityProjectRoot()
        {
            return Path.GetDirectoryName(Application.dataPath);
        }

        /// <summary>仓库根（<c>export/</c> 在它下面）。</summary>
        static string RepoRoot()
        {
            DirectoryInfo parent = Directory.GetParent(UnityProjectRoot());
            return parent == null ? UnityProjectRoot() : parent.FullName;
        }
    }
}
