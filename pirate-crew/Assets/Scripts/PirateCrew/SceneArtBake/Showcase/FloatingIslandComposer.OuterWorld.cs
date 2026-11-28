// FloatingIslandComposer 的 天外件（悬浮晶 / 浮石 / 萤光尘 / 云 / 鸟）与浮件登记 分片。
// 入口与契约见 FloatingIslandComposer.cs。

using System.Collections.Generic;
using UnityEngine;

using PirateCrew.SceneArt;

namespace PirateCrew.SceneArtBake.Showcase
{
    public static partial class FloatingIslandComposer
    {
        // ==================================================================
        // 9：天外（悬浮晶 / 浮石 / 萤光尘 / 云 / 鸟）
        // ==================================================================

        /// <summary>
        /// 岛外世界：9 颗悬浮晶、7 块浮石（带草帽与晶）、80 点萤光尘、12 团云 + 岛底云裙、6 只飞鸟。
        /// 【构图用意】这些都不是"装饰"，而是**尺度参照**：没有它们，浮空岛只是一块悬空的石头，
        /// 看不出多大、多高、是否在动。云给出海拔，晶给出魔力，鸟给出尺度。
        /// 【浮件出库】<paramref name="floaters"/> 非空时，悬浮晶/浮石/云/鸟 **各成一件**并登记
        /// 缓慢浮沉参数（幅度小、周期长——它们"同在天上"，不是迪士尼的气球）；萤光尘留在共享槽
        /// （体积太小，动也读不出来，反倒省几十件 DrawCall）。
        /// </summary>
        static void AddOuterWorld(IslandBuffers buffers, FloatingIslandSpec spec, int seed,
            List<FloatingIslandFloater> floaters)
        {
            // 悬浮晶簇
            for (int i = 0; i < spec.SatelliteCrystalCount; i++)
            {
                float ang = i * 2.399963f + SceneArtHash.SignedHash(seed, i, 1101) * 0.6f;
                float r = 1.32f + 0.72f * SceneArtHash.Hash01(seed, i, 1103);
                float y = -8f + 17f * SceneArtHash.Hash01(seed, i, 1109);
                Vector3 p = new Vector3(Mathf.Cos(ang) * spec.RadiusX * r, y, Mathf.Sin(ang) * spec.RadiusZ * r);

                FloatingIslandFloater f = NewFloater(floaters, p,
                    0.45f + 0.30f * SceneArtHash.Hash01(seed, i, 1141),
                    0.25f + 0.10f * SceneArtHash.Hash01(seed, i, 1143),
                    0.16f + 0.14f * SceneArtHash.Hash01(seed, i, 1145), seed, 1101 + i);

                IslandPrimitives.AddCrystal(Piece(f, buffers.Crystal, IslandMaterial.Crystal), p,
                    0.42f + 0.50f * SceneArtHash.Hash01(seed, i, 1117),
                    1.50f + 1.70f * SceneArtHash.Hash01(seed, i, 1123),
                    new Vector3(12f + 34f * SceneArtHash.Hash01(seed, i, 1129), ang * Mathf.Rad2Deg,
                        12f + 34f * SceneArtHash.Hash01(seed, i, 1131)), seed + i * 29, 5, 0.14f);

                // 每三颗里挂一圈金色光环：远机位给晶簇一个"魔力装置"的身份，
                // 不然它们在大图上只是一些青色碎片。
                if (i % 3 == 0)
                {
                    float ringH = 1.50f + 1.70f * SceneArtHash.Hash01(seed, i, 1123);
                    ScenePropGeometry.AddRingLoop(Piece(f, buffers.Glow, IslandMaterial.Glow),
                        p + Vector3.up * (ringH * 0.40f),
                        Vector3.up, 0.70f + 0.75f * SceneArtHash.Hash01(seed, i, 1133), 0.035f, 14);
                }

                // 每两颗晶旁边挂一点萤光尘（跟着这颗晶一起飘，才像"它身上的光"）
                if (i % 2 == 0)
                {
                    for (int m = 0; m < 3; m++)
                    {
                        float ma = ang + SceneArtHash.SignedHash(seed, i * 3 + m, 1137) * 1.2f;
                        float mr = r * (0.92f + 0.22f * SceneArtHash.Hash01(seed, i * 3 + m, 1141));
                        Vector3 mc = new Vector3(Mathf.Cos(ma) * spec.RadiusX * mr,
                            y + SceneArtHash.SignedHash(seed, i * 3 + m, 1151) * 1.6f,
                            Mathf.Sin(ma) * spec.RadiusZ * mr);
                        float s = 0.07f + 0.07f * SceneArtHash.Hash01(seed, i * 3 + m, 1153);
                        IslandPrimitives.AddBlob(Piece(f, buffers.Glow, IslandMaterial.Glow), mc,
                            new Vector3(s, s, s), 2, 5, seed + i * 7 + m, 1157, 0.22f);
                    }
                }
            }

            // 浮石（带草帽 / 带小晶）：岛外的"卫星碎片"
            for (int i = 0; i < spec.FloatingRockCount; i++)
            {
                float ang = i * 2.399963f + 1.9f + SceneArtHash.SignedHash(seed, i, 1161) * 0.7f;
                float r = 1.22f + 0.92f * SceneArtHash.Hash01(seed, i, 1163);
                float rad = 0.85f + 1.6f * SceneArtHash.Hash01(seed, i, 1169);
                float y = -7f + 11f * SceneArtHash.Hash01(seed, i, 1171);
                Vector3 c = new Vector3(Mathf.Cos(ang) * spec.RadiusX * r, y, Mathf.Sin(ang) * spec.RadiusZ * r);

                FloatingIslandFloater f = NewFloater(floaters, c,
                    0.30f + 0.20f * SceneArtHash.Hash01(seed, i, 1205),
                    0.20f + 0.10f * SceneArtHash.Hash01(seed, i, 1207),
                    0.22f + 0.14f * SceneArtHash.Hash01(seed, i, 1209), seed, 1161 + i);

                // 主岩：**低抖动球团**（不是 MeshBuffers.AddRock 的折角岩块）。
                // 【形态纪律（创始人 2026-10-07 实拍："这TM三角片"）】浮石会飘到近机位，而
                // 像素管线会给"面间法线差大"的每条折角勾内线——折角岩块近看就是一坨线框
                //（实拍该物体 4 成像素是纯墨/纯黑）。球团的面间法线差小、内线少，
                // 三轴 aspect 仍带抖动 → 仍是"各不相同的石头"，但读得出是石头。
                IslandPrimitives.AddBlob(Piece(f, buffers.RockMid, IslandMaterial.RockMid), c,
                    new Vector3(
                        rad * (1.00f + 0.50f * SceneArtHash.Hash01(seed, i, 1199)),
                        rad * (0.70f + 0.42f * SceneArtHash.Hash01(seed, i, 1201)),
                        rad * (0.88f + 0.36f * SceneArtHash.Hash01(seed, i, 1203))),
                    3, 10, seed + i * 31, 11, 0.10f);

                // 副岩：约七成带一块半嵌的暗岩（贴在同一岩块侧下方；同样用球团）
                if (SceneArtHash.Hash01(seed, i, 1183) > 0.30f)
                {
                    Vector3 c2 = c + new Vector3(Mathf.Cos(ang + 2.1f), -0.22f, Mathf.Sin(ang + 2.1f)) * (rad * 0.72f);
                    float sr = rad * (0.45f + 0.25f * SceneArtHash.Hash01(seed, i, 1189));
                    IslandPrimitives.AddBlob(Piece(f, buffers.RockDark, IslandMaterial.RockDark), c2,
                        new Vector3(sr * 1.2f, sr * 0.85f, sr * 1.05f), 3, 8, seed + i * 37, 17, 0.12f);
                }

                // 草帽：顶面一片压扁的草皮球团
                if (SceneArtHash.Hash01(seed, i, 1173) > 0.35f)
                {
                    bool mid = SceneArtHash.Hash01(seed, i, 1179) > 0.5f;
                    MeshBuffers cap = Piece(f, mid ? buffers.GrassMid : buffers.GrassDark,
                        mid ? IslandMaterial.GrassMid : IslandMaterial.GrassDark);
                    Vector3 top = c + Vector3.up * (rad * 0.72f);
                    IslandPrimitives.AddBlob(cap, top, new Vector3(rad * 0.82f, rad * 0.24f, rad * 0.80f),
                        2, 7, seed + i * 41, 1181, 0.16f);
                }

                // 小晶
                if (SceneArtHash.Hash01(seed, i, 1187) > 0.45f)
                {
                    IslandPrimitives.AddCrystal(Piece(f, buffers.Crystal, IslandMaterial.Crystal),
                        c + Vector3.up * (rad * 0.62f),
                        0.16f + 0.16f * SceneArtHash.Hash01(seed, i, 1191),
                        0.55f + 0.55f * SceneArtHash.Hash01(seed, i, 1193),
                        new Vector3(16f, ang * Mathf.Rad2Deg, 22f), seed + i * 43, 4, 0.16f);
                }

                // 底面几根小石笋，浮石才有"撕下来"的读感。
                // 【长粗比纪律】浮石会飘到近机位：短而钝才读成"岩齿"，长而细就是两根针（实拍已证伪）。
                for (int s = 0; s < 2; s++)
                {
                    Vector3 root = c + Vector3.down * (rad * 0.6f)
                        + new Vector3(Mathf.Cos(ang + s), 0f, Mathf.Sin(ang + s)) * (rad * 0.28f);
                    IslandPrimitives.AddStalactite(Piece(f, buffers.RockDark, IslandMaterial.RockDark), root,
                        rad * (0.35f + 0.30f * SceneArtHash.Hash01(seed, i * 2 + s, 1197)), rad * 0.34f,
                        ang * Mathf.Rad2Deg, 12f, seed + i * 5 + s);
                }
            }

            // 萤光尘（两色混编：暖光与晶体）
            for (int i = 0; i < spec.MoteCount; i++)
            {
                float ang = i * 2.399963f + SceneArtHash.SignedHash(seed, i, 1201) * 0.9f;
                float r = 0.55f + 1.35f * SceneArtHash.Hash01(seed, i, 1207);
                float y = -15f + 26f * SceneArtHash.Hash01(seed, i, 1213);
                Vector3 p = new Vector3(Mathf.Cos(ang) * spec.RadiusX * r, y, Mathf.Sin(ang) * spec.RadiusZ * r);
                float s = 0.045f + 0.085f * SceneArtHash.Hash01(seed, i, 1217);

                MeshBuffers target = i % 3 == 0 ? buffers.Crystal : buffers.Glow;
                IslandPrimitives.AddCrystal(target, p, s * 0.72f, s * 2.1f,
                    new Vector3(20f * SceneArtHash.Hash01(seed, i, 1223), ang * Mathf.Rad2Deg,
                        20f * SceneArtHash.Hash01(seed, i, 1229)), seed + i * 53, 4, 0.18f);
            }

            // 云团：低层厚云（托住岛）/ 中层 / 高层薄云
            for (int i = 0; i < spec.CloudPuffCount; i++)
            {
                int tier = i % 3;
                float ang = i * 2.399963f + SceneArtHash.SignedHash(seed, i, 1231) * 0.8f;
                float size;
                float y;
                float r;
                switch (tier)
                {
                    case 0:
                        size = 3.0f + 2.4f * SceneArtHash.Hash01(seed, i, 1237);
                        y = -12f - 7f * SceneArtHash.Hash01(seed, i, 1249);
                        r = 0.95f + 0.95f * SceneArtHash.Hash01(seed, i, 1259);
                        break;
                    case 1:
                        size = 2.2f + 1.4f * SceneArtHash.Hash01(seed, i, 1237);
                        y = -2f + 7f * SceneArtHash.Hash01(seed, i, 1249);
                        r = 1.45f + 0.95f * SceneArtHash.Hash01(seed, i, 1259);
                        break;
                    default:
                        size = 1.8f + 1.3f * SceneArtHash.Hash01(seed, i, 1237);
                        y = 5f + 6f * SceneArtHash.Hash01(seed, i, 1249);
                        r = 1.85f + 1.05f * SceneArtHash.Hash01(seed, i, 1259);
                        break;
                }

                Vector3 c = new Vector3(Mathf.Cos(ang) * spec.RadiusX * r, y, Mathf.Sin(ang) * spec.RadiusZ * r);
                FloatingIslandFloater f = NewFloater(floaters, c,
                    0.55f + 0.55f * SceneArtHash.Hash01(seed, i, 1271),
                    0.40f + 0.40f * SceneArtHash.Hash01(seed, i, 1273),
                    0.08f + 0.08f * SceneArtHash.Hash01(seed, i, 1275), seed, 1231 + i);
                IslandPrimitives.AddCloudPuff(Piece(f, buffers.Cloud, IslandMaterial.Cloud), c, size, seed + i * 59, 4 + i % 3);
            }

            // 岛底云裙：直接挂在岛尖下方，把岛"托"起来
            for (int i = 0; i < 3; i++)
            {
                float ang = Mathf.PI * 2f * i / 3f + SceneArtHash.Hash01(seed, i, 1261) * 1.2f;
                Vector3 c = new Vector3(Mathf.Cos(ang) * spec.RadiusX * 0.22f,
                    -spec.RockDepth - 0.4f - 1.1f * i,
                    Mathf.Sin(ang) * spec.RadiusZ * 0.22f);
                FloatingIslandFloater f = NewFloater(floaters, c,
                    0.45f + 0.25f * SceneArtHash.Hash01(seed, i, 1277),
                    0.30f + 0.20f * SceneArtHash.Hash01(seed, i, 1279),
                    0.06f + 0.06f * SceneArtHash.Hash01(seed, i, 1281), seed, 1261 + i);
                IslandPrimitives.AddCloudPuff(Piece(f, buffers.Cloud, IslandMaterial.Cloud), c,
                    2.8f + 1.2f * SceneArtHash.Hash01(seed, i, 1267), seed + 1300 + i, 5);
            }

            // 飞鸟：一个松散 V 字编队（领头 1 只 + 两翼各 2-3 只，高度微错落）。
            // 【为什么改编队】散射的 6 只鸟在中机位读成"六个黑点"；排成 V 即刻读成"一群鸟在飞"，
            // 顺带给出了风向与"岛在移动"的暗示。
            {
                float heading = 0.4f + SceneArtHash.SignedHash(seed, 0, 1277) * 0.6f;
                Vector3 fwd = new Vector3(Mathf.Cos(heading), 0f, Mathf.Sin(heading));
                Vector3 wing = new Vector3(-fwd.z, 0f, fwd.x);
                Vector3 lead = new Vector3(Mathf.Cos(heading) * spec.RadiusX * 1.35f,
                    9.5f + 3f * SceneArtHash.Hash01(seed, 0, 1279),
                    Mathf.Sin(heading) * spec.RadiusZ * 1.35f);

                for (int i = 0; i < spec.BirdCount; i++)
                {
                    int rank = i / 2 + 1;
                    float sideSign = i % 2 == 0 ? -1f : 1f;
                    Vector3 p = i == 0
                        ? lead
                        : lead - fwd * (rank * 1.45f) + wing * (sideSign * rank * 1.15f)
                            + Vector3.up * (0.28f * SceneArtHash.SignedHash(seed, i, 1283));

                    IslandPrimitives.AddBird(Piece(NewFloater(floaters, p,
                            0.25f + 0.15f * SceneArtHash.Hash01(seed, i, 1291),
                            0.50f + 0.40f * SceneArtHash.Hash01(seed, i, 1293),
                            0.45f + 0.30f * SceneArtHash.Hash01(seed, i, 1295), seed, 1277 + i),
                            buffers.Dirt, IslandMaterial.Dirt),
                        p, heading * Mathf.Rad2Deg,
                        0.34f + 0.34f * SceneArtHash.Hash01(seed, i, 1289), seed + i * 61);
                }
            }
        }

        /// <summary>
        /// 登记一件浮件（<paramref name="floaters"/> 为 null 时返回 null = 照旧混进共享槽；
        /// 测试与统计走这一支，几何逐顶点不变）。
        /// </summary>
        static FloatingIslandFloater NewFloater(List<FloatingIslandFloater> floaters, Vector3 anchor,
            float bobAmplitude, float swayAmplitude, float speed, int seed, int salt)
        {
            if (floaters == null)
                return null;

            var floater = new FloatingIslandFloater(anchor, bobAmplitude, swayAmplitude, speed,
                SceneArtHash.Hash01(seed, salt, 2003) * Mathf.PI * 2f);
            floaters.Add(floater);
            return floater;
        }

        /// <summary>浮件取件缓冲：浮件非空 → 该件自己的分槽网格；否则 → 共享槽。</summary>
        static MeshBuffers Piece(FloatingIslandFloater floater, MeshBuffers shared, IslandMaterial slot)
        {
            return floater != null ? floater.Part(slot) : shared;
        }
    }
}
