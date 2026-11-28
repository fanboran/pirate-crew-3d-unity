// FloatingIslandComposer 的 半塌遗迹（台基 / 石柱 / 断拱 / 主晶） 分片。
// 入口与契约见 FloatingIslandComposer.cs。

using System.Collections.Generic;
using UnityEngine;

using PirateCrew.SceneArt;

namespace PirateCrew.SceneArtBake.Showcase
{
    public static partial class FloatingIslandComposer
    {
        // ==================================================================
        // 5：遗迹
        // ==================================================================

        /// <summary>台基（3 级石板）顶面高度：取覆盖半径 r 的那级石板顶（与 AddRuins 的三级 AddSlab 参数一致）。</summary>
        static float DaisTop(float radius, float y0)
        {
            if (radius <= 2.35f) return y0 + 0.76f;
            if (radius <= 3.0f) return y0 + 0.52f;
            if (radius <= 3.6f) return y0 + 0.26f;
            return y0;
        }

        /// <summary>
        /// 东侧半塌遗迹：3 级台基 + 6 根石柱（2 断 + 1 倒）+ 断拱 + 台中主晶（悬浮 + 光环 + 环绕碎晶）
        /// + 散落石块 + 苔草。
        /// 【构图用意】浮空岛最怕"只有自然物"——一处人工废墟立刻给出"有人来过、然后离开了"的叙事，
        /// 也让视线在岛面上有落点。断柱与倒塌的过梁是"时间"的读法，比完好的神庙更耐看。
        /// </summary>
        static void AddRuins(IslandBuffers buffers, FloatingIslandSpec spec, Vector3 center, int seed)
        {
            MeshBuffers stone = buffers.Stone;
            float y0 = center.y;

            // 台基：3 级不规则石板，逐级收小
            IslandPrimitives.AddSlab(stone, center, 3.6f, y0 + 0.26f, 0.30f, seed, 9, 0.10f);
            IslandPrimitives.AddSlab(stone, center, 3.0f, y0 + 0.52f, 0.28f, seed + 17, 9, 0.10f);
            IslandPrimitives.AddSlab(stone, center, 2.35f, y0 + 0.76f, 0.26f, seed + 31, 8, 0.11f);

            float deck = y0 + 0.76f;

            // 石柱：6 根（朝一个"未完成的环"排布，缺口朝西 = 正对哨塔方向）
            float[] heights = { 3.7f, 3.1f, 2.5f, 1.55f, 0.95f, 3.3f };
            bool[] broken = { false, false, false, true, true, false };
            for (int i = 0; i < 6; i++)
            {
                float ang = spec.RuinAngle + Mathf.PI * 0.30f + Mathf.PI * 1.55f * i / 5f;
                float r = 2.55f + 0.45f * SceneArtHash.Hash01(seed, i, 601);
                Vector3 bp = new Vector3(center.x + Mathf.Cos(ang) * r, DaisTop(r, y0), center.z + Mathf.Sin(ang) * r);

                IslandPrimitives.AddPillar(stone, bp, heights[i] * (0.92f + 0.16f * SceneArtHash.Hash01(seed, i, 607)),
                    0.26f + 0.06f * SceneArtHash.Hash01(seed, i, 611), ang * Mathf.Rad2Deg,
                    broken[i], seed + i * 19);
            }

            // 倒塌的柱：整体转到 76° 躺在台基外（用临时缓冲 + 位姿矩阵，避免手推旋转）
            {
                var temp = new MeshBuffers();
                IslandPrimitives.AddPillar(temp, Vector3.zero, 3.2f, 0.28f, 0f, false, seed + 77);
                Vector3 lie = new Vector3(center.x + Mathf.Cos(spec.RuinAngle + 1.9f) * 4.6f, y0 + 0.18f,
                    center.z + Mathf.Sin(spec.RuinAngle + 1.9f) * 4.6f);
                lie.y = PlateauY(spec, lie.x, lie.z) + 0.24f;
                stone.AppendTransformed(temp, SceneArtRot.Trs(lie,
                    SceneArtRot.Euler(76f, SceneArtHash.Hash01(seed, 0, 617) * 360f, 0f), Vector3.one));
            }

            // 断拱：两根柱 + 两段过梁（中间留缺口），另有一段落在台基上
            float archAng = spec.RuinAngle + 0.5f;
            const float archRadius = 3.1f;
            Vector3 archA = new Vector3(center.x + Mathf.Cos(archAng) * archRadius, DaisTop(archRadius, y0),
                center.z + Mathf.Sin(archAng) * archRadius);
            Vector3 archB = new Vector3(center.x + Mathf.Cos(archAng + 0.62f) * archRadius, DaisTop(archRadius, y0),
                center.z + Mathf.Sin(archAng + 0.62f) * archRadius);
            IslandPrimitives.AddPillar(stone, archA, 3.2f, 0.24f, archAng * Mathf.Rad2Deg, false, seed + 101);
            IslandPrimitives.AddPillar(stone, archB, 3.0f, 0.24f, (archAng + 0.62f) * Mathf.Rad2Deg, false, seed + 103);

            Vector3 mid = (archA + archB) * 0.5f;
            float span = Vector3.Distance(archA, archB);
            float spanYaw = Mathf.Atan2(archB.z - archA.z, archB.x - archA.x) * Mathf.Rad2Deg;
            // 过梁压在柱头位置（柱身顶 = 基座 0.33 + 柱高，柱头再高 0.2/0.4）
            float lintelY = archA.y + 3.66f;
            stone.AddBox(new Vector3(mid.x - (archB.x - archA.x) * 0.22f, lintelY, mid.z - (archB.z - archA.z) * 0.22f),
                new Vector3(span * 0.42f, 0.30f, 0.36f), spanYaw);
            stone.AddBox(new Vector3(mid.x + (archB.x - archA.x) * 0.28f, lintelY + 0.12f, mid.z + (archB.z - archA.z) * 0.28f),
                new Vector3(span * 0.36f, 0.28f, 0.34f), spanYaw + 7f);

            // 悬空过梁下的三颗光点：把"巨石为什么悬着"从"穿帮"读成"魔法托举"
            //（近机位最容易被误读成模型没对齐的地方，就是这两段悬梁的下面）。
            for (int g = 0; g < 3; g++)
            {
                float t = 0.30f + 0.20f * g;
                Vector3 c = archA + (archB - archA) * t + Vector3.up * (3.66f - 0.62f - 0.22f * g);
                IslandPrimitives.AddBlob(buffers.Glow, c, new Vector3(0.105f, 0.125f, 0.105f), 2, 5,
                    seed + 700 + g, 761, 0.20f);
            }

            {
                var temp = new MeshBuffers();
                temp.AddBox(Vector3.zero, new Vector3(span * 0.4f, 0.30f, 0.36f), 0f);
                Vector3 fallen = center + new Vector3(Mathf.Cos(archAng - 0.4f) * 4.2f, 0f, Mathf.Sin(archAng - 0.4f) * 4.2f);
                fallen.y = PlateauY(spec, fallen.x, fallen.z) + 0.2f;
                stone.AppendTransformed(temp, SceneArtRot.Trs(fallen,
                    SceneArtRot.Euler(0f, archAng * Mathf.Rad2Deg + 24f, 12f), Vector3.one));
            }

            // 台中石柱 + 悬浮主晶 + 光环 + 环绕碎晶
            float pedY = deck;
            IslandPrimitives.AddSlab(stone, new Vector3(center.x, 0f, center.z), 1.05f, pedY + 0.22f, 0.24f, seed + 131, 8, 0.08f);
            IslandPrimitives.AddSlab(stone, new Vector3(center.x, 0f, center.z), 0.82f, pedY + 0.42f, 0.22f, seed + 137, 8, 0.08f);
            stone.AddFrustum(new Vector3(center.x, pedY + 0.52f, center.z), 0.30f, 0.24f, 1.55f, 7,
                spec.RuinAngle * Mathf.Rad2Deg, true, true);
            stone.AddBox(new Vector3(center.x, pedY + 2.13f, center.z), new Vector3(0.78f, 0.16f, 0.78f), 0f);

            Vector3 core = new Vector3(center.x, pedY + 2.21f + 1.05f, center.z);
            IslandPrimitives.AddCrystal(buffers.Crystal, core, 0.58f, 1.45f,
                new Vector3(0f, spec.RuinAngle * Mathf.Rad2Deg, 0f), seed + 151, 6, 0.10f);

            // 光环（复用场景道具的闭合环实现：轴 = up）
            ScenePropGeometry.AddRingLoop(buffers.Glow, core - Vector3.up * 0.05f, Vector3.up, 0.92f, 0.045f, 14);

            // 台基符文环：嵌在台面上的第二圈细光环——俯视时给遗迹一个"魔法阵"的读法，
            // 也让悬浮主晶与台面之间有视觉联系（不是两件互不相干的摆件）。
            ScenePropGeometry.AddRingLoop(buffers.Glow, new Vector3(center.x, deck + 0.04f, center.z),
                Vector3.up, 1.55f, 0.03f, 18);

            for (int i = 0; i < 4; i++)
            {
                float ang = Mathf.PI * 2f * i / 4f + SceneArtHash.Hash01(seed, i, 661) * 0.8f;
                float r = 0.78f + 0.28f * SceneArtHash.Hash01(seed, i, 673);
                Vector3 c = core + new Vector3(Mathf.Cos(ang) * r,
                    -0.55f + 1.1f * SceneArtHash.Hash01(seed, i, 677), Mathf.Sin(ang) * r);
                IslandPrimitives.AddCrystal(buffers.Crystal, c,
                    0.14f + 0.12f * SceneArtHash.Hash01(seed, i, 683),
                    0.46f + 0.42f * SceneArtHash.Hash01(seed, i, 691),
                    new Vector3(18f + 26f * SceneArtHash.Hash01(seed, i, 701), ang * Mathf.Rad2Deg,
                        18f + 26f * SceneArtHash.Hash01(seed, i, 703)), seed + i * 23, 4, 0.16f);
            }

            // 散落石块（施工废料）：9 块，绕台基一圈
            for (int i = 0; i < 9; i++)
            {
                float ang = spec.RuinAngle + Mathf.PI * 2f * i / 9f + SceneArtHash.SignedHash(seed, i, 711) * 0.5f;
                float r = 3.3f + 3.0f * SceneArtHash.Hash01(seed, i, 719);
                Vector3 p = new Vector3(center.x + Mathf.Cos(ang) * r, 0f, center.z + Mathf.Sin(ang) * r);
                p.y = PlateauY(spec, p.x, p.z) + 0.10f;
                float w = 0.30f + 0.55f * SceneArtHash.Hash01(seed, i, 727);
                stone.AddBox(new Vector3(p.x, p.y + w * 0.4f, p.z),
                    new Vector3(w * 1.5f, w * 0.8f, w * 1.2f),
                    SceneArtHash.Hash01(seed, i, 733) * 360f);
            }

                // 苔草：柱底与台基边（档位随世界噪声斑块，与主草坪同场连贯）
                for (int i = 0; i < 7; i++)
                {
                    float ang = spec.RuinAngle + Mathf.PI * 2f * i / 7f + SceneArtHash.Hash01(seed, i, 739) * 0.7f;
                    float r = 2.2f + 1.9f * SceneArtHash.Hash01(seed, i, 743);
                    Vector3 p = new Vector3(center.x + Mathf.Cos(ang) * r, 0f, center.z + Mathf.Sin(ang) * r);
                    p.y = PlateauY(spec, p.x, p.z) + 0.02f;
                    IslandPrimitives.AddGrassTuft(GrassPatchRules.SelectBuffer(buffers, p), p,
                        0.34f + 0.32f * SceneArtHash.Hash01(seed, i, 751), seed + i * 31, 5);
                }
        }
    }
}
