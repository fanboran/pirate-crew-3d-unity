// FloatingIslandComposer 的 哨塔、篝火与宝箱（人工生活件） 分片。
// 入口与契约见 FloatingIslandComposer.cs。

using System.Collections.Generic;
using UnityEngine;

using PirateCrew.SceneArt;

namespace PirateCrew.SceneArtBake.Showcase
{
    public static partial class FloatingIslandComposer
    {
        // ==================================================================
        // 6：哨塔（航海冒险气质）
        // ==================================================================

        /// <summary>
        /// 崖沿木制哨塔：四柱高台 + 木铺板 + 围栏 + 立柱（挂阵营旗）+ 挂灯 + 爬梯 + 木箱木桶。
        /// 【为什么要有它】"浮空岛"+"船队"两个题材的交点就是这座台子——
        /// 一件木构把这座岛从"风景"变成"这个地方属于某个人"，也让旗帜在高处有风可吃。
        /// </summary>
        static void AddWatchPlatform(IslandBuffers buffers, FloatingIslandSpec spec, Vector3 center, int seed)
        {
            MeshBuffers wood = buffers.Wood;
            float groundY = center.y;
            float deckY = groundY + 0.62f;
            float half = 1.6f;

            // 四柱（从地面升到台面）
            for (int i = 0; i < 4; i++)
            {
                float dx = (i % 2 == 0 ? -1f : 1f) * half;
                float dz = (i < 2 ? -1f : 1f) * half;
                wood.AddBox(new Vector3(center.x + dx, groundY + 0.34f, center.z + dz),
                    new Vector3(0.16f, 0.72f, 0.16f), SceneArtHash.Hash01(seed, i, 801) * 30f);
            }

            // 台面铺板（6 块，逐块微小偏转 → 手作感）
            for (int i = 0; i < 6; i++)
            {
                float t = (i + 0.5f) / 6f;
                float z = center.z - half + t * (half * 2f);
                wood.AddBox(new Vector3(center.x, deckY, z),
                    new Vector3(half * 2f + 0.2f, 0.11f, (half * 2f) / 6f * 0.86f),
                    SceneArtHash.SignedHash(seed, i, 811) * 3.5f);
            }

            // 围栏：西/北两面（面向岛内留开口，供爬梯上来）
            float railY = deckY + 0.86f;
            wood.AddBox(new Vector3(center.x - half, railY, center.z), new Vector3(0.10f, 0.10f, half * 2f), 0f);
            wood.AddBox(new Vector3(center.x, railY, center.z + half), new Vector3(half * 2f, 0.10f, 0.10f), 0f);
            for (int i = 0; i < 3; i++)
            {
                float t = (i + 0.5f) / 3f;
                wood.AddBox(new Vector3(center.x - half, deckY + 0.44f, center.z - half + t * half * 2f),
                    new Vector3(0.10f, 0.86f, 0.10f), 0f);
                wood.AddBox(new Vector3(center.x - half + t * half * 2f, deckY + 0.44f, center.z + half),
                    new Vector3(0.10f, 0.86f, 0.10f), 0f);
            }

            // 立柱 + 横桁 + 阵营旗
            Vector3 mastBase = new Vector3(center.x + half * 0.82f, deckY + 0.06f, center.z + half * 0.82f);
            float mastH = 4.2f;
            wood.AddFrustum(mastBase, 0.11f, 0.075f, mastH, 6, 0f);
            Vector3 mastTop = mastBase + Vector3.up * mastH;
            Vector3 yardDir = new Vector3(Mathf.Cos(spec.WatchAngle + 0.4f), 0f, Mathf.Sin(spec.WatchAngle + 0.4f));
            wood.AddRod(mastTop - Vector3.up * 0.42f - yardDir * 1.25f, mastTop - Vector3.up * 0.42f + yardDir * 1.25f,
                0.055f, 5);

            // 旗：从横桁往下挂的竖帘（波浪靠帘心线的横向漂移做），双面
            {
                Vector3 flagAnchor = mastTop - Vector3.up * 0.52f - yardDir * 0.95f;
                Vector3 faceNormal = new Vector3(-yardDir.z, 0f, yardDir.x);
                var fpts = new Vector3[4];
                var fw = new float[4];
                for (int k = 0; k < 4; k++)
                {
                    float t = k / 3f;
                    fpts[k] = flagAnchor + Vector3.down * (1.55f * t)
                        + faceNormal * (0.26f * Mathf.Sin(t * 3.0f)) + yardDir * (0.10f * t);
                    fw[k] = 0.62f * (1f - 0.22f * t);
                }
                IslandPrimitives.AddRibbon(buffers.Banner, fpts, fw, faceNormal);
            }

            // 挂灯（立柱下一盏 + 台角一盏）
            IslandPrimitives.AddLantern(buffers, new Vector3(center.x - half * 0.78f, deckY + 0.02f, center.z - half * 0.78f),
                1.15f, seed + 41);
            {
                Vector3 lamp = mastBase + Vector3.up * 2.1f - yardDir * 0.55f;
                buffers.Wood.AddRod(mastBase + Vector3.up * 2.15f, lamp, 0.035f, 4);
                IslandPrimitives.AddBlob(buffers.Glow, lamp - Vector3.up * 0.16f,
                    new Vector3(0.17f, 0.20f, 0.17f), 2, 6, seed + 53, 821, 0.18f);
            }

            // 爬梯：两根边梁 + 7 级踏木（开口一侧）
            Vector3 ladderTop = new Vector3(center.x, deckY + 0.02f, center.z - half);
            for (int i = 0; i < 7; i++)
            {
                float t = i / 6f;
                wood.AddBox(ladderTop + Vector3.down * (0.72f * t) + Vector3.forward * 0.26f,
                    new Vector3(0.9f, 0.055f, 0.055f), 0f);
            }
            wood.AddBox(ladderTop + Vector3.down * 0.36f + Vector3.forward * 0.26f + Vector3.right * 0.42f,
                new Vector3(0.07f, 0.78f, 0.07f), 0f);
            wood.AddBox(ladderTop + Vector3.down * 0.36f + Vector3.forward * 0.26f - Vector3.right * 0.42f,
                new Vector3(0.07f, 0.78f, 0.07f), 0f);

            // 木箱 + 木桶（货物）
            for (int i = 0; i < 3; i++)
            {
                float ang = spec.WatchAngle + 1.7f + i * 0.5f;
                Vector3 p = new Vector3(center.x + Mathf.Cos(ang) * 2.3f, 0f, center.z + Mathf.Sin(ang) * 2.3f);
                p.y = PlateauY(spec, p.x, p.z) + 0.02f;
                float s = 0.42f + 0.16f * SceneArtHash.Hash01(seed, i, 831);
                wood.AddBox(new Vector3(p.x, p.y + s * 0.5f, p.z), new Vector3(s, s, s),
                    SceneArtHash.Hash01(seed, i, 839) * 60f);
                // 箱角铁（暗木带过，视觉上就是铁箍）
                buffers.Dirt.AddBox(new Vector3(p.x, p.y + s * 0.5f, p.z),
                    new Vector3(s * 1.03f, s * 0.16f, s * 1.03f), SceneArtHash.Hash01(seed, i, 839) * 60f);
            }
            {
                Vector3 b = new Vector3(center.x + Mathf.Cos(spec.WatchAngle - 1.2f) * 2.1f, 0f,
                    center.z + Mathf.Sin(spec.WatchAngle - 1.2f) * 2.1f);
                b.y = PlateauY(spec, b.x, b.z) + 0.02f;
                wood.AddFrustum(b, 0.30f, 0.28f, 0.62f, 7, 0f);
                buffers.Dirt.AddRod(b + Vector3.up * 0.14f, b + Vector3.up * 0.48f, 0.305f, 7);
            }
        }

        // ==================================================================
        // 6b：营地篝火 + 老树下的宝箱（"有人住过"的两件叙事道具）
        // ==================================================================

        /// <summary>
        /// 哨塔脚下的营地篝火：石圈 + 三根交叉原木 + 火光芯 + 两缕余烟。
        /// 【为什么值得单独做】哨塔只证明"有人站岗"；篝火才证明"有人在这里过夜"——
        /// 场景叙事里信息量最大的小道具，成本不到百面。
        /// 【位置约束】落进哨塔预留区（3.4m）之内 → 不占出生点、也不与小径打架。
        /// </summary>
        static void AddCampfire(IslandBuffers buffers, FloatingIslandSpec spec, Vector3 watchCenter, int seed)
        {
            Vector3 inward = new Vector3(-watchCenter.x, 0f, -watchCenter.z);
            if (inward.sqrMagnitude < 1e-6f)
                inward = Vector3.forward;
            inward.Normalize();
            Vector3 c = watchCenter + inward * 2.3f;
            c.y = PlateauY(spec, c.x, c.z) + 0.02f;

            // 石圈：8 颗小石围座
            for (int i = 0; i < 8; i++)
            {
                float ang = Mathf.PI * 2f * i / 8f + SceneArtHash.Hash01(seed, i, 811) * 0.4f;
                Vector3 s = c + new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * 0.62f;
                s.y = PlateauY(spec, s.x, s.z) + 0.01f;
                buffers.RockMid.AddRock(s, 0.16f + 0.10f * SceneArtHash.Hash01(seed, i, 823),
                    new Vector3(1.1f, 0.75f, 1.0f), seed + i * 17, 6);
            }

            // 三根原木交叉斜靠成三脚架 + 中央炭芯
            for (int i = 0; i < 3; i++)
            {
                float ang = Mathf.PI * 2f * i / 3f + 0.5f;
                Vector3 foot = c + new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * 0.34f;
                buffers.Dirt.AddRod(new Vector3(foot.x, c.y + 0.02f, foot.z), c + Vector3.up * 0.42f, 0.075f, 5);
            }

            IslandPrimitives.AddBlob(buffers.Glow, c + Vector3.up * 0.16f,
                new Vector3(0.30f, 0.24f, 0.30f), 2, 6, seed + 61, 829, 0.22f);

            // 余烟：两小团云，沿"向岛心"方向斜飘（风向与旗、悬瀑的摆向同侧）
            for (int k = 0; k < 2; k++)
                IslandPrimitives.AddCloudPuff(buffers.Cloud,
                    c + Vector3.up * (0.85f + 0.55f * k) + inward * (0.30f * k),
                    0.34f - 0.06f * k, seed + 71 + k, 3);
        }

        /// <summary>
        /// 老树下的宝箱：木箱体 + 两道铁箍 + 掀开的盖 + 溢出的金光。
        /// 【为什么藏在老树下】岛上的三处人工件（遗迹 / 哨塔 / 小径）都在东-西轴线上，
        /// 老树丘是唯一的"私角落"——宝箱在这，岛才读成"有主的藏宝地"，而不是布景板。
        /// 【位置约束】落在老树预留区（2.4m）之内 → 不占出生点、也不挡树根。
        /// </summary>
        static void AddTreasureChest(IslandBuffers buffers, FloatingIslandSpec spec, Vector3 elderTree, int seed)
        {
            const float bearing = 1.35f;
            Vector3 c = elderTree + new Vector3(Mathf.Cos(bearing), 0f, Mathf.Sin(bearing)) * 2.0f;
            c.y = PlateauY(spec, c.x, c.z) + 0.02f;
            float yaw = bearing * Mathf.Rad2Deg + 25f;

            buffers.Wood.AddBox(c + Vector3.up * 0.30f, new Vector3(0.98f, 0.58f, 0.66f), yaw);

            // 两道铁箍（借泥土暗色当铁）
            for (int b = 0; b < 2; b++)
                buffers.Dirt.AddBox(c + Vector3.up * (0.30f + (b * 2 - 1) * 0.18f),
                    new Vector3(1.01f, 0.075f, 0.69f), yaw);

            // 掀开的盖：向后翻 24°
            {
                var lid = new MeshBuffers();
                lid.AddBox(Vector3.zero, new Vector3(1.02f, 0.14f, 0.70f), 0f);
                buffers.Wood.AppendTransformed(lid,
                    SceneArtRot.Trs(c + Vector3.up * 0.62f, SceneArtRot.Euler(-24f, yaw, 0f), Vector3.one));
            }

            // 锁扣
            buffers.Dirt.AddBox(c + Vector3.up * 0.34f
                + new Vector3(Mathf.Cos(yaw * Mathf.Deg2Rad), 0f, Mathf.Sin(yaw * Mathf.Deg2Rad)) * 0.35f,
                new Vector3(0.16f, 0.20f, 0.06f), yaw);

            // 溢出的金光：箱前一枚枚金币 + 一颗悬浮的金点
            for (int g = 0; g < 3; g++)
            {
                float ga = yaw * Mathf.Deg2Rad + (g - 1) * 0.5f;
                Vector3 p = c + new Vector3(Mathf.Cos(ga), 0f, Mathf.Sin(ga)) * (0.55f + 0.10f * g);
                p.y = PlateauY(spec, p.x, p.z) + 0.04f + 0.025f * g;
                buffers.Glow.AddFrustum(p, 0.105f, 0.095f, 0.05f, 8, ga * Mathf.Rad2Deg, true, true);
            }
            IslandPrimitives.AddBlob(buffers.Glow, c + Vector3.up * (0.74f + 0.12f * SceneArtHash.Hash01(seed, 0, 907)),
                new Vector3(0.10f, 0.13f, 0.10f), 2, 5, seed + 31, 911, 0.20f);
        }
    }
}
