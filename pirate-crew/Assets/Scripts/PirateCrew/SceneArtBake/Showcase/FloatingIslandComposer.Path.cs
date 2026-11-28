// FloatingIslandComposer 的 遗迹到哨塔的小径（石板 / 灯柱 / 石堆） 分片。
// 入口与契约见 FloatingIslandComposer.cs。

using System.Collections.Generic;
using UnityEngine;

using PirateCrew.SceneArt;

namespace PirateCrew.SceneArtBake.Showcase
{
    public static partial class FloatingIslandComposer
    {
        // ==================================================================
        // 7：小径
        // ==================================================================

        /// <summary>
        /// 遗迹 → 哨塔的 16 块石板（二次贝塞尔采样，逐块贴草皮面并朝切线偏转）+ 3 盏灯柱 + 2 座石堆。
        /// 【为什么石板是"块"而不是"条"】低模里连续贴地的条带会与草皮面 z-fighting；
        /// 断续的石板既避开这个问题，也在俯视时给出"人走出来的路"的节奏感。
        /// </summary>
        static void AddPath(IslandBuffers buffers, FloatingIslandSpec spec, Vector3 ruin, Vector3 watch, int seed)
        {
            MeshBuffers stone = buffers.Stone;
            Vector3 a = ruin;
            Vector3 b = watch;
            Vector3 mid = (a + b) * 0.5f;
            Vector3 perp = new Vector3(-(b.z - a.z), 0f, b.x - a.x);
            if (perp.sqrMagnitude > 1e-6f)
                perp.Normalize();
            Vector3 control = mid + perp * (Vector3.Distance(a, b) * 0.22f);

            int slabs = 16;
            Vector3 prev = a;
            for (int i = 0; i < slabs; i++)
            {
                float t = (i + 0.5f) / slabs;
                Vector3 p = Bezier(a, control, b, t);
                p.y = PlateauY(spec, p.x, p.z) + 0.05f;

                Vector3 tangent = p - prev;
                float yaw = tangent.sqrMagnitude > 1e-6f ? Mathf.Atan2(tangent.z, tangent.x) * Mathf.Rad2Deg : 0f;
                float w = 0.88f + 0.30f * SceneArtHash.Hash01(seed, i, 901);
                // 双色交替：同材质的白石板在中机位读成"贴上去的一条白带"，
                // 石工（亮）与岩亮（暖）交替才有"一块块铺出来"的节奏。
                MeshBuffers slab = i % 2 == 0 ? stone : buffers.RockLight;
                slab.AddBox(new Vector3(p.x, p.y, p.z), new Vector3(w, 0.10f, w * 0.78f),
                    yaw + SceneArtHash.SignedHash(seed, i, 907) * 9f);
                prev = p;

                // 灯柱：每 5 块石板一盏，交替左右
                if (i % 5 == 2)
                {
                    Vector3 lampPos = p + new Vector3(-tangent.z, 0f, tangent.x).normalized * ((i % 10 == 2 ? 1f : -1f) * 1.15f);
                    lampPos.y = PlateauY(spec, lampPos.x, lampPos.z) + 0.02f;
                    IslandPrimitives.AddLantern(buffers, lampPos, 1.25f, seed + i * 13);
                }
            }

            // 石堆（路标）：两座
            for (int i = 0; i < 2; i++)
            {
                float t = i == 0 ? 0.26f : 0.72f;
                Vector3 p = Bezier(a, control, b, t);
                Vector3 side = new Vector3(-(b.z - a.z), 0f, b.x - a.x).normalized * ((i == 0 ? 1f : -1f) * 1.9f);
                Vector3 c = p + side;
                c.y = PlateauY(spec, c.x, c.z);
                IslandPrimitives.AddCairn(stone, c, 0.78f + 0.22f * SceneArtHash.Hash01(seed, i, 911), seed + i * 37);
            }
        }

        static Vector3 Bezier(Vector3 a, Vector3 control, Vector3 b, float t)
        {
            float u = 1f - t;
            return a * (u * u) + control * (2f * u * t) + b * (t * t);
        }
    }
}
