// BeveledPixelSpriteBuilder 的 判据总表与目标核验 分片。
// 入口与契约见 BeveledPixelSpriteBuilder.cs。
// 本文件只含搬运成员，逻辑未改。

using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using PirateCrew.EditorTools.Art;
using Tone = PirateCrew.UI.PixelTone;

namespace PirateCrew.EditorTools
{
    public static partial class BeveledPixelSpriteBuilder
    {
        // ==================================================================
        // 十、判据（程序化，不看"像不像"）
        // ==================================================================

        /// <summary>
        /// 全部判据：返回违反项清单（空 = 通过）。**每一条都是可复算的数字**：
        /// 阶梯单调、几何成立（色带边界落偶数行）、颜色锁在 tone 的色阶里、
        /// 盘上资产与生成器输出逐像素一致（改了参数忘重烘焙就会被抓到）。
        /// </summary>
        public static List<string> Verify()
        {
            var problems = new List<string>();
            EnsurePalette();

            foreach (string id in UsedSlotIds())
            {
                if (!s_slots.ContainsKey(id))
                    problems.Add("调色板缺槽位：" + id);
            }

            if (problems.Count == 0)
            {
                foreach (Tone tone in Enum.GetValues(typeof(Tone)))
                {
                    Ramp r = RampOf(tone);
                    if (!(Lum(r.S1) < Lum(r.S2) && Lum(r.S2) < Lum(r.S3) && Lum(r.S3) < Lum(r.S4)))
                    {
                        problems.Add("tone " + tone + " 的四档明度不单调（必须 S1<S2<S3<S4）："
                            + Hex(r.S1) + " < " + Hex(r.S2) + " < " + Hex(r.S3) + " < " + Hex(r.S4)
                            + "，实测 " + Lum(r.S1).ToString("F1") + "/" + Lum(r.S2).ToString("F1")
                            + "/" + Lum(r.S3).ToString("F1") + "/" + Lum(r.S4).ToString("F1")
                            + "——三档槽位挑错了色相（如把亮槽放进了暗位）。");
                    }
                    problems.AddRange(CheckSteps("tone " + tone,
                        new[] { r.S4, r.S3, r.S2, r.S1 },
                        new[] { "S4亮", "S3中", "S2暗", "S1更深" }));
                    if (Lum(r.Floor) >= RampStepRatio * Lum(r.S1))
                    {
                        problems.Add("tone " + tone + " 的凹槽底与最暗档分不开（Floor " + Hex(r.Floor)
                            + " vs S1 " + Hex(r.S1) + "，亮度比 "
                            + (Lum(r.Floor) / Lum(r.S1)).ToString("F2") + "）：槽内那道底内暗线会等于没画。");
                    }
                }
                foreach (Tone tone in Enum.GetValues(typeof(Tone)))
                {
                    // 悬停阶梯只查两件事：仍单调（档序不乱）、抬升可见（body 与常态确实不同色）。
                    // 档距判据（CheckSteps）不适用——抬升的定义就是把档距压到 (1-HoverLift)，
                    // 那 25% 的牺牲换"整块点亮"的读法，是设计而不是缺陷。
                    Ramp normal = RampOf(tone);
                    Ramp hover = normal.Lifted(HoverLift);
                    if (!(Lum(hover.S1) < Lum(hover.S2) && Lum(hover.S2) < Lum(hover.S3) && Lum(hover.S3) < Lum(hover.S4)))
                        problems.Add("tone " + tone + " 的悬停色阶不单调（Lifted 把档序搞乱了）。");
                    if (Same(hover.S3, normal.S3))
                        problems.Add("tone " + tone + " 的悬停底色与常态相同（抬升不可见，HoverLift 失效？）。");
                }
            }

            BakeTarget[] targets = Targets();
            for (int i = 0; i < targets.Length; i++)
                problems.AddRange(VerifyTarget(targets[i]));

            CheckGeometryConstants(problems, PlateSize, PlateBorder, FillSize, FillBorder, 1);
            CheckUnitAlignment(problems);
            VerifyAsepriteParts(problems);
            VerifyAtlas(problems);

            return problems;
        }

        /// <summary>
        /// **UI 颗粒度判据**。
        /// ① UI 双源必须相等：<see cref="Unit"/> == <c>PixelartPilotScene.PixelScale</c>
        ///    （"一个 UI 艺术像素占几个屏幕像素"两侧真源不同步 = 装配事故）。
        /// ② 3D 侧（URP 渲染器 <c>renderHeightPixels</c>）只锁**整数倍放大**（1080 % RT 高 == 0）。
        ///    【2026-09-24 解耦】UI 裁决 2:1（Unit=2）后，3D RT 仍 640×360（×3 块）——UI 与 3D
        ///    颗粒度**有意不同网格**（创始人"资产 1:1 + 显示端整数 ×2"只针对 UI 栈）；若日后
        ///    裁决 3D RT 也换档统一，把 block == Unit 的等式恢复回来即可。
        /// </summary>
        static void CheckUnitAlignment(List<string> problems)
        {
            // 【×1 终局】旧判据①（PixelartPilotScene.PixelScale == Unit）已删：
            // Unit 不再是"UI 艺术像素比例"（贴图/布局 1:1 后无倍率可言），只剩画布密度语义，
            // 与 3D 侧 RT 比例彻底解耦（2026-09-24 解耦、2026-09-25 ×1 终局）。

            // 3D 侧（URP 渲染器 renderHeightPixels）只锁整数倍放大。
            const int canonicalHeight = 1080;      // 基准出图分辨率（Canvas 参考分辨率同为 1920×1080）
            string[] rendererAssets =
            {
                "Assets/Settings/URP/PC_Balanced_Renderer.asset",
                "Assets/Settings/URP/PC_Performant_Renderer.asset",
            };
            var heights = new List<int>();
            foreach (string path in rendererAssets)
            {
                string abs = Path.Combine(UnityProjectRoot(), path);
                if (!File.Exists(abs))
                {
                    problems.Add("u 对齐判据：找不到渲染器资产 " + path + "。");
                    continue;
                }
                foreach (string line in File.ReadAllLines(abs))
                {
                    string trimmed = line.Trim();
                    if (!trimmed.StartsWith("renderHeightPixels:", StringComparison.Ordinal))
                        continue;
                    int value;
                    if (int.TryParse(trimmed.Substring("renderHeightPixels:".Length).Trim(), out value))
                        heights.Add(value);
                    break;
                }
            }
            if (heights.Count == 0)
            {
                problems.Add("u 对齐判据：两档渲染器资产里都没读到 renderHeightPixels"
                    + "（像素化 Feature 未挂载或字段改名）——UI 与 3D 的颗粒度对齐无从校验。");
                return;
            }
            for (int i = 0; i < heights.Count; i++)
            {
                if (heights[i] <= 0 || canonicalHeight % heights[i] != 0)
                {
                    problems.Add("u 对齐判据：renderHeightPixels=" + heights[i]
                        + " 不能整除基准高度 " + canonicalHeight + "（3D 放大不再是整数倍，块会抖）。");
                    continue;
                }
                // 2026-09-24 解耦：不再要求 3D 块大小 == Unit（UI 2:1、3D 仍 ×3，见方法头注释）。
            }
        }

        /// <summary>
        /// 几何常量之间的自洽（值全在类头 §一；这里挡的是"有人只改了一个常量"）。
        /// 参数化而不是直接比常量：直接比是**编译期可折叠的恒真式**，编译器会为
        /// 永不执行的 <c>problems.Add</c> 报 CS0162，于是这条守卫会被警告"劝退"。
        /// </summary>
        static void CheckGeometryConstants(List<string> problems,
            int plateSize, int plateBorder, int fillSize, int fillBorder, int unit)
        {
            if (plateSize < 2 * plateBorder)
                problems.Add("PlateSize(" + plateSize + ") 小于 2×border(" + plateBorder * 2
                    + ")：九宫格中心区为空，切角会切进内容。");
            if (plateSize < 6 * unit)
                problems.Add("PlateSize(" + plateSize + ") 小于 3 层带×2(" + 6 * unit
                    + ")：上下带会互相压到，中间没有内容区。");
            if (fillSize < 2 * fillBorder)
                problems.Add("FillSize(" + fillSize + ") 小于 2×border(" + fillBorder * 2 + ")。");
            if (plateSize % unit != 0 || plateBorder % unit != 0 || fillSize % unit != 0
                || fillBorder % unit != 0)
                problems.Add("尺寸或边框不是基本单位 " + unit + " 的整数倍（色带边界会落到奇数行）。");
        }

        static List<string> VerifyTarget(BakeTarget t)
        {
            var problems = new List<string>();
            string label = t.name;
            string abs = Path.Combine(UnityProjectRoot(), t.assetPath);

            if (!File.Exists(abs))
            {
                problems.Add(label + "：盘上没有这个资产（" + t.assetPath + "）。");
                return problems;
            }

            Texture2D fresh = CreateByName(t.name, out Vector4 border);
            var disk = new Texture2D(2, 2);
            bool loaded = disk.LoadImage(File.ReadAllBytes(abs));
            try
            {
                if (!loaded)
                {
                    problems.Add(label + "：盘上 PNG 解不开。");
                    return problems;
                }
                if (disk.width != t.width || disk.height != t.height)
                    problems.Add(label + "：尺寸 " + disk.width + "×" + disk.height
                        + "，应为 " + t.width + "×" + t.height + "。");
                if (border != t.border)
                    problems.Add(label + "：生成器给的切片边框 " + border + " 与目标表 " + t.border + " 不一致。");

                Color32[] a = fresh.GetPixels32();
                Color32[] b = disk.GetPixels32();
                if (a.Length == b.Length)
                {
                    int diff = -1;
                    for (int i = 0; i < a.Length; i++)
                    {
                        if (!Same(a[i], b[i])) { diff = i; break; }
                    }
                    if (diff >= 0)
                    {
                        problems.Add(label + "：盘上资产与生成器输出不一致（首个差异像素 #" + diff
                            + " 盘上 " + Hex(b[diff]) + " / 生成 " + Hex(a[diff])
                            + "）——改了生成器参数但没重烘焙。");
                    }
                }

                problems.AddRange(CheckBandsAndHoles(label, fresh, ExpectedTransparent(t.kind, t.name), t.kind));
                problems.AddRange(CheckPaletteLock(label, t, fresh));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(fresh);
                UnityEngine.Object.DestroyImmediate(disk);
            }

            var importer = AssetImporter.GetAtPath(t.assetPath) as TextureImporter;
            if (importer == null)
            {
                problems.Add(label + "：读不到 TextureImporter。");
            }
            else
            {
                List<string> importProblems = PixelArtTextureRules.CheckSprite(importer, t.border);
                for (int i = 0; i < importProblems.Count; i++)
                    problems.Add(label + "：" + importProblems[i]);
            }

            return problems;
        }

        /// <summary>按画法族给期望透明像素数（"除已知形状外不该有孔洞"的已知形状就在这）。
        /// 【tone 族退役后】只余 ring（Pixel_Focus 方环）与 window（直角全不透明）。</summary>
        static int ExpectedTransparent(string kind, string name)
        {
            switch (kind)
            {
                case "ring": return RingSize * RingSize - RingOpaqueCount();
                default: return 0;   // window：直角带标题窗体，全不透明
            }
        }

        /// <summary>方环（焦点框）的不透明像素数：镜像生成器画法（厚度 2px 且不在切角里）。</summary>
        static int RingOpaqueCount()
        {
            int n = RingSize, count = 0;
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    int d = Math.Min(Math.Min(x, n - 1 - x), Math.Min(y, n - 1 - y));
                    if (d < 2 && !IsChamfer(x, y, n))
                        count++;
                }
            }
            return count;
        }
    }
}
