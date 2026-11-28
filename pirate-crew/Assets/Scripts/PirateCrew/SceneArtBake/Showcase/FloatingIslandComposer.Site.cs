// FloatingIslandComposer 的 顶面高度场 / 预留区 / 落点求解 分片。
// 入口与契约见 FloatingIslandComposer.cs。

using System.Collections.Generic;
using UnityEngine;

using PirateCrew.SceneArt;

namespace PirateCrew.SceneArtBake.Showcase
{
    public static partial class FloatingIslandComposer
    {
        // ==================================================================
        // 草皮面高度场（所有落在顶面的零件都据此落地）
        // ==================================================================

        /// <summary>
        /// 草皮穹顶高度场（转发 <see cref="FloatingIslandDome.PlateauY"/>）：唯一真源在运行时程序集，
        /// 烘焙几何（顶面网格/树/石/台/径/碰撞薄壳）与运行时出生贴地共用同一公式，
        /// 两份实现必然漂移（"树浮在草皮上 10cm"这类只能靠出图发现的错位）。
        /// </summary>
        public static float PlateauY(FloatingIslandSpec spec, float x, float z)
        {
            return FloatingIslandDome.PlateauY(spec, x, z);
        }

        /// <summary>顶面上某个方位/半径比例处的落点（y 已贴合草皮面）。转发运行时真源；出生点表/测试复用。</summary>
        public static Vector3 OnPlateau(FloatingIslandSpec spec, float angle, float scaleXZ)
        {
            return FloatingIslandDome.OnPlateau(spec, angle, scaleXZ);
        }

        /// <summary>
        /// 老树立点（方位 2.55 rad、半径比例 0.34）：遗留区、树本体、树脚宝箱三处共用这一处，
        /// 三处各写一份坐标必然漂移（树挪了而宝箱/预留区没挪，只能靠出图发现）。
        /// </summary>
        static Vector3 ElderTreeSpot(FloatingIslandSpec spec)
        {
            return OnPlateau(spec, 2.55f, 0.34f);
        }

        /// <summary>
        /// 顶面**预留区**快照（不可站位/摆放的圆形区域）：遗迹台基、哨塔、老树、两处水潭。
        /// <see cref="Compose"/> 内部的排斥圈与 <see cref="FloatingIslandSpawnTable"/> 的出生点
        /// 校验共用这一份——两处各写一遍必然漂移。
        /// </summary>
        public static IslandKeepOutZone[] BuildKeepOutZones(FloatingIslandSpec spec)
        {
            if (spec == null)
                spec = FloatingIslandSpec.Default;

            var zones = new List<IslandKeepOutZone>(6);
            zones.Add(new IslandKeepOutZone(OnPlateau(spec, spec.RuinAngle, 0.44f), 4.6f));
            zones.Add(new IslandKeepOutZone(OnPlateau(spec, spec.WatchAngle, 0.70f), 3.4f));
            zones.Add(new IslandKeepOutZone(ElderTreeSpot(spec), 2.4f));

            // 水潭：只有前两条瀑布带潭（第三条从崖沿直落，是 J2 原设计的"干瀑"）。
            // 【为什么不能三条全带】第三条的方位（≈280°）正落在红队的出生带里——
            // 实测三潭时出生点求解器在东半区找不到任何合法锚点，出生表只剩 5 个
            //（FloatingIslandShowcaseTests 的"两支小队"断言直接红）。要三潭齐开，
            // 得先改出生点带的方位划分，不做在这个批次里。
            int count = Mathf.Clamp(spec.WaterfallCount, 0, 6);
            for (int i = 0; i < Mathf.Min(2, count); i++)
                zones.Add(new IslandKeepOutZone(OnPlateau(spec, WaterfallAngle(spec, i, count), 0.42f), 2.6f));

            return zones.ToArray();
        }

        /// <summary>
        /// 第 <paramref name="index"/> 条悬瀑的方位角（AddWaterfalls 与 BuildKeepOutZones 共用，
        /// 含"避开遗迹/哨塔扇区"的两段偏移）。
        /// </summary>
        static float WaterfallAngle(FloatingIslandSpec spec, int index, int count)
        {
            float ang = Mathf.PI * 2f * index / count + 0.7f
                + SceneArtHash.SignedHash(spec.Seed, index, 401) * 0.35f;
            if (AngleDistance(ang, spec.RuinAngle) < 0.45f)
                ang += 0.5f;
            if (AngleDistance(ang, spec.WatchAngle) < 0.45f)
                ang -= 0.5f;
            return ang;
        }

        /// <summary>两个方位角的最小夹角（弧度）。</summary>
        static float AngleDistance(float a, float b)
        {
            float d = Mathf.Abs(Mathf.Repeat(a - b, Mathf.PI * 2f));
            return Mathf.Min(d, Mathf.PI * 2f - d);
        }

        /// <summary>取环上方位最接近 <paramref name="angle"/> 的顶点下标。</summary>
        static int IndexNearest(Vector3[] ring, float angle)
        {
            float best = float.MaxValue;
            int bestIndex = 0;
            for (int i = 0; i < ring.Length; i++)
            {
                float a = Mathf.Atan2(ring[i].z, ring[i].x);
                float d = AngleDistance(a, angle);
                if (d < best)
                {
                    best = d;
                    bestIndex = i;
                }
            }
            return bestIndex;
        }

        /// <summary>
        /// 在草皮面上找一个落点：黄金角螺旋 + 抖动，最多试 10 次，
        /// 必须落在 [innerScale,outerScale] 环带内且不压到任何预留区。
        /// 【为什么要"试"而不是"算"】拒绝采样比手算可行域简单得多，且**确定性**
        /// （同 seed 同 index 必得同点）——这就够无头断言了。
        /// </summary>
        static bool TryFindSpot(int seed, int index, FloatingIslandSpec spec, List<KeepOutZone> keepOut,
            float innerScale, float outerScale, out Vector3 pos)
        {
            for (int attempt = 0; attempt < 10; attempt++)
            {
                int s = seed + index * 131 + attempt * 977;
                float ang = index * 2.399963f + SceneArtHash.SignedHash(s, index, 7) * 0.85f;
                float r = Mathf.Lerp(innerScale, outerScale, Mathf.Sqrt(SceneArtHash.Hash01(s, index, 11)));

                float x = Mathf.Cos(ang) * spec.RadiusX * r;
                float z = Mathf.Sin(ang) * spec.RadiusZ * r;
                float y = PlateauY(spec, x, z);

                bool ok = true;
                if (keepOut != null)
                {
                    for (int k = 0; k < keepOut.Count; k++)
                    {
                        KeepOutZone zone = keepOut[k];
                        float dx = x - zone.X, dz = z - zone.Z;
                        if (dx * dx + dz * dz < zone.Radius * zone.Radius)
                        {
                            ok = false;
                            break;
                        }
                    }
                }

                if (ok)
                {
                    pos = new Vector3(x, y, z);
                    return true;
                }
            }

            pos = Vector3.zero;
            return false;
        }

        /// <summary>草皮面上的圆形预留区（<see cref="TryFindSpot"/> 用）。</summary>
        struct KeepOutZone
        {
            public readonly float X;
            public readonly float Z;
            public readonly float Radius;

            public KeepOutZone(Vector3 center, float radius)
            {
                X = center.x;
                Z = center.z;
                Radius = radius;
            }
        }
    }
}
