// FloatingIslandComposer 的 植被（老树 / 树群 / 灌木 / 草簇 / 花 / 垂藤） 分片。
// 入口与契约见 FloatingIslandComposer.cs。

using System.Collections.Generic;
using UnityEngine;

using PirateCrew.SceneArt;

namespace PirateCrew.SceneArtBake.Showcase
{
    public static partial class FloatingIslandComposer
    {
        // ==================================================================
        // 8：植被
        // ==================================================================

        /// <summary>老树（岛主景）+ 树群 + 灌木 + 草簇 + 发光花 + 崖沿垂藤。</summary>
        static void AddVegetation(IslandBuffers buffers, FloatingIslandSpec spec, Vector3 ruin, Vector3 watch,
            List<KeepOutZone> keepOut, int seed)
        {
            var zones = new List<KeepOutZone>(keepOut);

            // 老树：立在西侧缓丘上（丘顶最高处，树冠正好是侧影的最高点）
            Vector3 elder = ElderTreeSpot(spec);
            IslandPrimitives.AddElderTree(buffers, elder, 5.6f, 2.55f * Mathf.Rad2Deg + 20f, seed + 5);
            zones.Add(new KeepOutZone(elder, 2.4f));

            // 树群
            int placed = 0;
            for (int i = 0; i < spec.TreeCount * 6 && placed < spec.TreeCount; i++)
            {
                if (!TryFindSpot(seed + 17, i, spec, zones, 0.16f, 0.80f, out Vector3 p))
                    continue;

                float h = 2.5f + 1.9f * SceneArtHash.Hash01(seed, i, 971);
                float yaw = SceneArtHash.Hash01(seed, i, 977) * 360f;
                IslandPrimitives.AddTree(buffers, p, h, yaw, seed + i * 7);
                zones.Add(new KeepOutZone(p, 1.5f));
                placed++;
            }

            // 灌木
            placed = 0;
            for (int i = 0; i < spec.BushCount * 8 && placed < spec.BushCount; i++)
            {
                if (!TryFindSpot(seed + 31, i, spec, zones, 0.14f, 0.90f, out Vector3 p))
                    continue;

                IslandPrimitives.AddBush(buffers.GrassMid, p, 0.45f + 0.45f * SceneArtHash.Hash01(seed, i, 983),
                    seed + i * 11);
                placed++;
            }

            // 草簇（不占预留区，但允许靠近，故不写入 zones —— 否则会把顶面塞满排斥圈）
            // 【档位】t3ssel8r 口径：世界噪声双阈值选三档，相邻簇连成大斑块（替换逐簇掷硬币）。
            for (int i = 0; i < spec.GrassTuftCount; i++)
            {
                if (!TryFindSpot(seed + 47, i, spec, keepOut, 0.08f, 0.97f, out Vector3 p))
                    continue;

                float tuftScale = 0.28f + 0.34f * SceneArtHash.Hash01(seed, i, 997);
                // 稀有高株 accent（原版 _AccentFrequency/_AccentHeight 口径：低频、高出一截）【AI 提案】
                if (SceneArtHash.Hash01(seed, i, 1021) < 0.06f)
                    tuftScale *= 1.45f;

                IslandPrimitives.AddGrassTuft(GrassPatchRules.SelectBuffer(buffers, p), p, tuftScale,
                    seed + i * 13, 4 + (int)(SceneArtHash.Hash01(seed, i, 1009) * 3f));
            }

            // 发光花簇
            for (int i = 0; i < spec.FlowerCount; i++)
            {
                if (!TryFindSpot(seed + 61, i, spec, keepOut, 0.14f, 0.90f, out Vector3 p))
                    continue;

                IslandPrimitives.AddFlowerCluster(buffers, p, 0.30f + 0.22f * SceneArtHash.Hash01(seed, i, 1013),
                    seed + i * 17);
            }

            // 垂藤：挂在一圈崖沿上
            for (int i = 0; i < spec.VineCount; i++)
            {
                float ang = Mathf.PI * 2f * i / Mathf.Max(1, spec.VineCount)
                    + SceneArtHash.SignedHash(seed, i, 1021) * 0.55f;
                float x = Mathf.Cos(ang) * spec.RadiusX * 0.99f;
                float z = Mathf.Sin(ang) * spec.RadiusZ * 0.99f;
                Vector3 top = new Vector3(x, PlateauY(spec, x, z) - 0.55f, z);
                IslandPrimitives.AddVine(buffers.GrassDark, top,
                    1.8f + 3.4f * SceneArtHash.Hash01(seed, i, 1031), ang * Mathf.Rad2Deg, seed + i * 19);
            }

            // 崖沿外挂的草皮团（把轮廓再打散一层）
            for (int i = 0; i < 10; i++)
            {
                float ang = SceneArtHash.Hash01(seed, i, 1039) * Mathf.PI * 2f;
                float s = 0.98f + 0.06f * SceneArtHash.Hash01(seed, i, 1049);
                float x = Mathf.Cos(ang) * spec.RadiusX * s;
                float z = Mathf.Sin(ang) * spec.RadiusZ * s;
                Vector3 c = new Vector3(x, PlateauY(spec, x, z) - 0.25f, z);
                float r = 0.34f + 0.40f * SceneArtHash.Hash01(seed, i, 1051);
                IslandPrimitives.AddBlob(buffers.GrassDark, c, new Vector3(r, r * 0.42f, r * 0.9f), 2, 6,
                    seed + i * 23, 1053, 0.20f);
            }
        }
    }
}
