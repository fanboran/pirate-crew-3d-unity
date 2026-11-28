// FloatingIslandComposer 的 悬瀑与水潭（水帘 / 沫芯 / 雾团 / 潭边生活件） 分片。
// 入口与契约见 FloatingIslandComposer.cs。

using System.Collections.Generic;
using UnityEngine;

using PirateCrew.SceneArt;

namespace PirateCrew.SceneArtBake.Showcase
{
    public static partial class FloatingIslandComposer
    {
        // ==================================================================
        // 4：悬瀑（水潭 + 溪流 + 水帘 + 水沫芯 + 末端雾团）
        // ==================================================================

        /// <summary>
        /// 每条悬瀑是一整套小系统：崖沿凹口（两块唇石）→ 顶面水潭 → 溪流 → 垂落水帘
        /// （水材料 + 3 条白色水沫芯）→ 末端雾团（云团 + 水花）。
        /// 【为什么必须有雾团】直落 23m 的水帘若戛然而止，会读成"一根蓝带子挂在天上"；
        /// 末端用云团接住，水便"化进云海"，同时把岛底与云层缝在一起。
        /// </summary>
        static void AddWaterfalls(IslandBuffers buffers, FloatingIslandSpec spec, Vector3[] rim, int seed,
            List<Vector3> ponds)
        {
            int count = Mathf.Clamp(spec.WaterfallCount, 0, 6);
            if (count == 0)
                return;

            for (int i = 0; i < count; i++)
            {
                // 方位：均匀分布 + 抖动 + 避开遗迹/哨塔扇区（公式在 WaterfallAngle，
                // 与 BuildKeepOutZones 的水潭圈共用，两处永不漂移）。
                float ang = WaterfallAngle(spec, i, count);

                int idx = IndexNearest(rim, ang);
                Vector3 rimPt = rim[idx];
                Vector3 outward = new Vector3(rimPt.x, 0f, rimPt.z);
                if (outward.sqrMagnitude < 1e-8f)
                    outward = Vector3.right;
                outward.Normalize();
                Vector3 side = new Vector3(-outward.z, 0f, outward.x);

                float len = spec.WaterfallLength * (0.86f + 0.28f * SceneArtHash.Hash01(seed, i, 409));
                float swayA = SceneArtHash.SignedHash(seed, i, 419) * 1.1f;
                float swayB = SceneArtHash.SignedHash(seed, i, 421) * 0.9f;

                // 帘心线：先向外探出 ≥1m（水有水平初速），再近乎垂直落下，末段微微回摆。
                var pts = new Vector3[7];
                pts[0] = rimPt + outward * 0.05f + Vector3.up * 0.05f;
                pts[1] = rimPt + outward * 0.85f + Vector3.down * (len * 0.055f) + side * (swayA * 0.12f);
                pts[2] = rimPt + outward * 1.24f + Vector3.down * (len * 0.19f) + side * (swayA * 0.30f);
                pts[3] = rimPt + outward * 1.42f + Vector3.down * (len * 0.38f) + side * (swayB * 0.38f);
                pts[4] = rimPt + outward * 1.38f + Vector3.down * (len * 0.60f) + side * (swayB * 0.30f);
                pts[5] = rimPt + outward * 1.16f + Vector3.down * (len * 0.82f) + side * (swayA * 0.20f);
                pts[6] = rimPt + outward * 0.88f + Vector3.down * len;

                // 【宽度口径】帘宽比"水口宽度"再放大一档：30° 俯角下 2.1m 的水帘只投影成一条窄带，
                // 远机位读作"一根蓝线"。加宽到 ~2.9m 后近中远三档都能读成"一条瀑布"。
                float[] halfWidth = { 1.25f, 1.02f, 0.78f, 0.66f, 0.64f, 0.78f, 1.10f };
                for (int k = 0; k < halfWidth.Length; k++)
                    halfWidth[k] *= 0.78f + 0.44f * SceneArtHash.Hash01(seed, i, 431 + k);

                IslandPrimitives.AddRibbon(buffers.Water, pts, halfWidth, outward);

                // 交叉帘：同一帘心线绕竖轴转 ~62° 的第二片水帘。
                // 【为什么必须交叉】水帘是单朝向的片——相机方位与帘面平行时整条瀑布收成一根发丝
                //（实测左瀑布正是这个读法）。两片成 ~62° 夹角后，任意机位至少有一片以 ≥30° 角对着相机。
                {
                    float crossDeg = 52f + 26f * SceneArtHash.Hash01(seed, i, 433);
                    var cross = new Vector3[pts.Length];
                    var crossW = new float[halfWidth.Length];
                    for (int k = 0; k < pts.Length; k++)
                    {
                        cross[k] = RotateAboutUp(pts[k], rimPt, crossDeg);
                        crossW[k] = halfWidth[k] * 0.68f;
                    }
                    Vector3 crossOut = RotateAboutUp(rimPt + outward, rimPt, crossDeg) - rimPt;
                    IslandPrimitives.AddRibbon(buffers.Water, cross, crossW, crossOut);
                }

                // 水沫芯：3 条更窄的白帘，沿法线方向前后错开 → 正面看是"翻涌的水柱"。
                for (int f = 0; f < 3; f++)
                {
                    float offN = (f - 0.5f) * 0.10f;
                    float offS = (f - 1f) * 0.34f;
                    var fpts = new Vector3[5];
                    var fw = new float[5];
                    for (int k = 0; k < 5; k++)
                    {
                        int src = Mathf.Min(6, k + 1);   // 水沫比水帘短一截（先落地）
                        fpts[k] = pts[src] + outward * offN + side * offS
                            + outward * (0.05f + 0.05f * SceneArtHash.Hash01(seed, i * 7 + f, 441 + k));
                        // 【宽度纪律】沫芯是"水里的白"，不是"白帘"——三条合计只能盖住帘宽的三分之一左右，
                        // 盖过一半就会把水帘读成一块白板（实测 0.30-0.48 档就是这么翻车的）。
                        fw[k] = halfWidth[src] * (0.15f + 0.10f * SceneArtHash.Hash01(seed, i * 5 + f, 451 + k));
                    }
                    IslandPrimitives.AddRibbon(buffers.Foam, fpts, fw, outward);
                }

                // 末端雾团 + 水花（雾团比帘宽一档即可：再大就读成"挂在瀑布上的白板"——近机位实测）
                Vector3 end = pts[6];
                for (int m = 0; m < 3; m++)
                {
                    Vector3 c = end + new Vector3(
                        outward.x * (0.5f + 1.4f * SceneArtHash.Hash01(seed, i * 3 + m, 461)),
                        -0.5f - 1.4f * SceneArtHash.Hash01(seed, i * 3 + m, 463),
                        outward.z * (0.5f + 1.4f * SceneArtHash.Hash01(seed, i * 3 + m, 467)));
                    IslandPrimitives.AddCloudPuff(buffers.Cloud, c,
                        1.5f + 1.3f * SceneArtHash.Hash01(seed, i * 3 + m, 471), seed + i * 50 + m, 4);
                }

                for (int s = 0; s < 5; s++)
                {
                    Vector3 c = end + outward * (0.3f + 1.7f * SceneArtHash.Hash01(seed, i * 5 + s, 481))
                        + side * (SceneArtHash.SignedHash(seed, i * 5 + s, 487) * 1.7f)
                        + Vector3.up * (0.2f + 0.8f * SceneArtHash.Hash01(seed, i * 5 + s, 491));
                    float r = 0.22f + 0.34f * SceneArtHash.Hash01(seed, i * 5 + s, 493);
                    IslandPrimitives.AddBlob(buffers.Foam, c, new Vector3(r, r * 0.8f, r), 2, 5,
                        seed + i * 13 + s, 497, 0.22f);
                }

                // 崖沿唇石：把水口夹出来（两块，左右各一）
                for (int l = 0; l < 2; l++)
                {
                    float sgn = l == 0 ? -1f : 1f;
                    float w = 0.7f + 0.5f * SceneArtHash.Hash01(seed, i * 2 + l, 501);
                    Vector3 c = rimPt + side * (sgn * (halfWidth[0] + w * 0.6f)) - outward * (0.15f)
                        + Vector3.up * 0.06f;
                    buffers.RockMid.AddRock(c, w, new Vector3(0.9f, 0.7f, 1.15f), seed + i * 11 + l, 6);
                }

                // 顶面水潭 + 溪流（前两条带潭；第三条从崖沿直落——见 BuildKeepOutZones 的出生带约束说明）
                if (i < 2)
                {
                    Vector3 pond = OnPlateau(spec, ang, 0.42f);
                    float pondR = 1.5f + 0.7f * SceneArtHash.Hash01(seed, i, 511);
                    buffers.Water.AddDisc(new Vector3(pond.x, pond.y + 0.035f, pond.z), pondR, 11, Vector3.up, true);
                    ponds.Add(pond);

                    // 潭边湿石 + 泡沫
                    for (int s = 0; s < 5; s++)
                    {
                        float sa = Mathf.PI * 2f * s / 5f + SceneArtHash.Hash01(seed, i * 5 + s, 521) * 0.9f;
                        Vector3 sc = pond + new Vector3(Mathf.Cos(sa), 0f, Mathf.Sin(sa)) * (pondR * 1.08f);
                        sc.y = PlateauY(spec, sc.x, sc.z) + 0.02f;
                        buffers.RockMid.AddRock(sc, 0.28f + 0.34f * SceneArtHash.Hash01(seed, i * 5 + s, 523),
                            new Vector3(1.0f, 0.55f, 1.05f), seed + i * 7 + s, 6);

                        Vector3 fc = pond + new Vector3(Mathf.Cos(sa), 0f, Mathf.Sin(sa)) * (pondR * 0.86f);
                        fc.y += 0.06f;
                        IslandPrimitives.AddBlob(buffers.Foam, fc, new Vector3(0.34f, 0.16f, 0.34f), 2, 5,
                            seed + i * 5 + s, 531, 0.24f);
                    }

                    AddPondLife(buffers, spec, pond, pondR, seed + i * 53);

                    // 溪流：青水带（主体，读作"水"）+ 中央窄白沫芯（读作"流"）。
                    // 【为什么不整条走 Foam】白沫铺满整条在中机位是一条"白漆刷痕"，水色带才读得活。
                    var stream = new Vector3[7];
                    var swWater = new float[7];
                    var swFoam = new float[7];
                    for (int k = 0; k < 7; k++)
                    {
                        float t = k / 6f;
                        Vector3 p = Vector3.Lerp(pond, new Vector3(rimPt.x, 0f, rimPt.z), t);
                        p += new Vector3(side.x, 0f, side.z) * (Mathf.Sin(t * Mathf.PI) * 0.9f
                            * SceneArtHash.SignedHash(seed, i, 541));
                        p.y = PlateauY(spec, p.x, p.z) + 0.045f;
                        stream[k] = p;
                        swWater[k] = Mathf.Lerp(0.34f, 0.50f, t) * (0.85f + 0.3f * SceneArtHash.Hash01(seed, i, 547 + k));
                        swFoam[k] = swWater[k] * 0.38f;
                    }
                    IslandPrimitives.AddRibbon(buffers.Water, stream, swWater, Vector3.up);

                    var foamLine = new Vector3[7];
                    for (int k = 0; k < 7; k++)
                        foamLine[k] = stream[k] + Vector3.up * 0.015f;
                    IslandPrimitives.AddRibbon(buffers.Foam, foamLine, swFoam, Vector3.up);
                }
            }
        }

        /// <summary>
        /// 潭边生活件：芦苇丛（细叶杆 + 深褐蒲棒）与睡莲（贴水圆叶 + 暖光花）。
        /// 【为什么值得单独写】潭面在近/中机位是一大片纯色水盘；两三株芦苇、几片浮叶
        /// 就把"水"读成"水塘"，是同类零件里单位面积收益最高的一件。
        /// </summary>
        static void AddPondLife(IslandBuffers buffers, FloatingIslandSpec spec, Vector3 pond, float pondR, int seed)
        {
            // 芦苇：3-5 丛，立在潭边（不进水心，避免与睡莲抢构图）
            int clumps = 3 + (int)(SceneArtHash.Hash01(seed, 0, 3) * 3f);
            for (int r = 0; r < clumps; r++)
            {
                float ang = Mathf.PI * 2f * r / clumps + SceneArtHash.Hash01(seed, r, 7) * 1.1f;
                Vector3 basePos = pond + new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang))
                    * (pondR * (0.92f + 0.16f * SceneArtHash.Hash01(seed, r, 11)));
                basePos.y = PlateauY(spec, basePos.x, basePos.z) + 0.02f;

                int stalks = 3 + (int)(SceneArtHash.Hash01(seed, r, 13) * 3f);
                for (int s = 0; s < stalks; s++)
                {
                    float sa = ang + Mathf.PI * 2f * s / stalks
                        + SceneArtHash.SignedHash(seed, r * 7 + s, 17) * 0.7f;
                    float sh = 0.9f + 0.7f * SceneArtHash.Hash01(seed, r * 7 + s, 19);
                    Vector3 dir = new Vector3(Mathf.Cos(sa) * 0.10f, 1f, Mathf.Sin(sa) * 0.10f).normalized;
                    buffers.GrassMid.AddLeaf(basePos, dir, sh, 0.055f, 0.02f, 1, Vector3.up);

                    // 蒲棒：深褐色小棒挂在 3/4 高度（芦苇的"识别特征"，没有它只是三根草）
                    buffers.Dirt.AddBox(basePos + dir * (sh * 0.78f),
                        new Vector3(0.075f, sh * 0.22f, 0.075f), sa * Mathf.Rad2Deg);
                }
            }

            // 睡莲：2-3 片贴水圆叶 + 偶发暖光花
            int pads = 2 + (int)(SceneArtHash.Hash01(seed, 0, 23) * 2f);
            for (int p = 0; p < pads; p++)
            {
                float pa = SceneArtHash.Hash01(seed, p, 29) * Mathf.PI * 2f;
                Vector3 c = pond + new Vector3(Mathf.Cos(pa), 0f, Mathf.Sin(pa))
                    * (pondR * (0.30f + 0.40f * SceneArtHash.Hash01(seed, p, 31)));
                c.y = pond.y + 0.045f;
                float r = pondR * (0.16f + 0.10f * SceneArtHash.Hash01(seed, p, 37));
                buffers.GrassMid.AddDisc(c, r, 7, Vector3.up, true);

                if (SceneArtHash.Hash01(seed, p, 41) > 0.45f)
                    IslandPrimitives.AddBlob(buffers.Glow, c + Vector3.up * (r * 0.35f),
                        new Vector3(r * 0.30f, r * 0.26f, r * 0.30f), 2, 5, seed + p * 11, 43, 0.20f);
            }
        }

        /// <summary>绕过 <paramref name="pivot"/> 的竖直轴把点旋转 <paramref name="degrees"/>（交叉水帘用）。</summary>
        static Vector3 RotateAboutUp(Vector3 point, Vector3 pivot, float degrees)
        {
            float rad = degrees * Mathf.Deg2Rad;
            float c = Mathf.Cos(rad), s = Mathf.Sin(rad);
            float dx = point.x - pivot.x, dz = point.z - pivot.z;
            return new Vector3(pivot.x + dx * c - dz * s, point.y, pivot.z + dx * s + dz * c);
        }
    }
}
