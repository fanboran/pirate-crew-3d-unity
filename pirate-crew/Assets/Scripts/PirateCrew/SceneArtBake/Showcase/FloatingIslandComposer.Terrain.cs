// FloatingIslandComposer 的 岛体（草皮顶面 / 岩层 / 岩鳍 / 岛底）与碰撞代理 分片。
// 入口与契约见 FloatingIslandComposer.cs。

using System.Collections.Generic;
using UnityEngine;

using PirateCrew.SceneArt;

namespace PirateCrew.SceneArtBake.Showcase
{
    public static partial class FloatingIslandComposer
    {
        // ==================================================================
        // 可玩性：顶面碰撞代理（第 2 关把它当地面）
        // ==================================================================

        /// <summary>
        /// 顶面**碰撞代理**网格：与 <see cref="AddPlateau"/> 同一套环（rim → 0.72 → 0.44 → 0.18 → 毂）
        /// + 草皮垂帘侧裙 + 底盖，构成一个近似封闭的薄壳。供 MeshCollider（凹面、静态）使用——
        /// 单位（Rigidbody）站在上面不掉、弹体（物理回调）从任何方向撞壳都会起爆。
        ///
        /// 【为什么是独立薄壳而不是给渲染网格挂 Collider】草皮槽里混着几百片双面草叶/树冠，
        /// 给它们烘焙物理网格既慢又是噪声；薄壳只有 ~160 面且与顶面同公式（本函数与 AddPlateau
        /// 都从同一 rim 推导），"看着站的地方"与"物理上站的地方"不会分叉。
        /// 【近似取舍】崖壁中下段（垂帘 0.8m 以下）没有专门碰撞：弹体穿入壳内会打在底盖/顶棚上
        /// 起爆，表现上仍是"打在岛体上"，不为它加整套岩层碰撞。
        /// </summary>
        public static void BuildCollisionSurface(MeshBuffers target, FloatingIslandSpec spec)
        {
            if (target == null)
                return;
            if (spec == null)
                spec = FloatingIslandSpec.Default;

            int seed = spec.Seed;
            Vector3[] rim = IslandPrimitives.Ring(spec.RimSegments, 0f, spec.RadiusX, spec.RadiusZ,
                seed, 101, 0.13f, 0f);
            for (int i = 0; i < rim.Length; i++)
                rim[i].y = PlateauY(spec, rim[i].x, rim[i].z);

            Vector3[] ringA = Conform(spec, rim, 0.72f);
            Vector3[] ringB = Conform(spec, rim, 0.44f);
            Vector3[] ringC = Conform(spec, rim, 0.18f);
            Vector3 hub = new Vector3(0f, PlateauY(spec, 0f, 0f), 0f);

            // 顶面（可站面）。
            IslandPrimitives.AddAnnulus(target, rim, ringA, Vector3.up);
            IslandPrimitives.AddAnnulus(target, ringA, ringB, Vector3.up);
            IslandPrimitives.AddAnnulus(target, ringB, ringC, Vector3.up);
            IslandPrimitives.AddFan(target, ringC, hub, Vector3.up);

            // 侧裙（垂帘同位：外扩 3.5% 落 0.8m）+ 底盖（弹体从下方/侧方打岛的兜底面）。
            Vector3[] fringe = IslandPrimitives.ScaleRing(rim, 1.035f, 0f, seed, 131, 0.045f, 0.22f);
            for (int i = 0; i < fringe.Length; i++)
                fringe[i].y = rim[i].y - 0.8f;
            IslandPrimitives.AddSideRing(target, rim, fringe);
            IslandPrimitives.AddFan(target, fringe, new Vector3(0f, fringe[0].y - 0.2f, 0f), Vector3.down);
        }

        // ==================================================================
        // 1/3：草皮顶面 + 崖沿
        // ==================================================================

        /// <summary>
        /// 草皮顶面（4 环不规则环：rim → 0.72 → 0.44 → 0.18 → 中心），
        /// 加一圈**外扩下垂的草皮垂帘**（暗草）压住崖沿——浮空岛的"边缘"必须是软的，
        /// 一刀切的岩沿会读成"切开的蛋糕"。
        /// </summary>
        static void AddPlateau(IslandBuffers buffers, FloatingIslandSpec spec, Vector3[] rim,
            out Vector3[] grassFringe)
        {
            MeshBuffers grass = buffers.GrassLight;
            MeshBuffers dark = buffers.GrassDark;

            Vector3[] ringA = Conform(spec, rim, 0.72f);
            Vector3[] ringB = Conform(spec, rim, 0.44f);
            Vector3[] ringC = Conform(spec, rim, 0.18f);
            Vector3 hub = new Vector3(0f, PlateauY(spec, 0f, 0f), 0f);

            IslandPrimitives.AddAnnulus(grass, rim, ringA, Vector3.up);
            IslandPrimitives.AddAnnulus(grass, ringA, ringB, Vector3.up);
            IslandPrimitives.AddAnnulus(grass, ringB, ringC, Vector3.up);
            IslandPrimitives.AddFan(grass, ringC, hub, Vector3.up);

            // 垂帘：外扩 3.5% 并落到 **-0.8（绝对高度）+ 与岩层带同一份抖动参数**。
            // 【为什么不再写 rim[i].y - 0.8】垂帘下缘必须与第一层岩带（AddStrata 的 dirtTop）
            // 逐顶点重合——两处各算一次 y，整圈就会开出细缝、背景从缝里透出来（实拍"碎岛"的根因之一）。
            grassFringe = IslandPrimitives.ScaleRing(rim, 1.035f, -0.8f, spec.Seed, 131, 0.05f, 0.20f);
            IslandPrimitives.AddSideRing(dark, rim, grassFringe);
        }

        /// <summary>把轮廓环按比例收缩并在 XZ 上贴合草皮高度场。</summary>
        static Vector3[] Conform(FloatingIslandSpec spec, Vector3[] rim, float scaleXZ)
        {
            var pts = new Vector3[rim.Length];
            for (int i = 0; i < rim.Length; i++)
            {
                float x = rim[i].x * scaleXZ;
                float z = rim[i].z * scaleXZ;
                pts[i] = new Vector3(x, PlateauY(spec, x, z), z);
            }
            return pts;
        }

        // ==================================================================
        // 2：岩层带 + 收锥 + 层理散石
        // ==================================================================

        /// <summary>
        /// 6 层环带 + 收锥成尖。每层**外沿比上层内沿宽 2-4%**（台阶层理），
        /// 高度与收进量都带逐顶点抖动 → 读得出"一层层堆出来的岩体"而不是"一个圆锥杯"。
        /// 材质自亮到暗（草皮垂帘 → 土层 → 岩亮 → 岩中 → 岩暗），
        /// 越深越暗 = 越照不到光，这是零光源调色下唯一能讲"深度"的手段。
        /// </summary>
        static void AddStrata(IslandBuffers buffers, FloatingIslandSpec spec, Vector3[] rim,
            Vector3[] grassFringe, int seed)
        {
            // 【接缝纪律（创始人 2026-10-07：岛体不许再"一环一环"）】
            // 每道接缝**只算一圈、上下两带共用**：逐顶点严丝合缝，结构上不可能再开出透背景的缝；
            // 每道缝又各有**自己的抖相位**（salt 401/409/419…各不相同）→ 层界互不平行，"套筒感"消失；
            // 层高间距也故意不等（0.9 / 2.2 / 2.5 / 4.3 / 4.4 / 3.1）——等距本身就是"一环一环"的读法来源。
            // 层理靠"色档 + 散石"读，不再靠外扩台阶（台阶封完檐仍是硬边，读起来还是圈）。
            Vector3[] seam0 = grassFringe;                                             // 草皮垂帘下缘
            Vector3[] seam1 = IslandPrimitives.ScaleRing(rim, 1.020f, -0.9f, seed, 401, 0.05f, 0.22f);
            Vector3[] seam2 = IslandPrimitives.ScaleRing(rim, 0.960f, -3.1f, seed, 409, 0.06f, 0.26f);
            Vector3[] seam3 = IslandPrimitives.ScaleRing(rim, 0.885f, -5.6f, seed, 419, 0.07f, 0.30f);
            Vector3[] seam4 = IslandPrimitives.ScaleRing(rim, 0.700f, -9.9f, seed, 431, 0.08f, 0.34f);
            Vector3[] seam5 = IslandPrimitives.ScaleRing(rim, 0.470f, -14.3f, seed, 443, 0.09f, 0.36f);
            Vector3[] seam6 = IslandPrimitives.ScaleRing(rim, 0.230f, -17.4f, seed, 457, 0.11f, 0.40f);

            IslandPrimitives.AddSideRing(buffers.Dirt, seam0, seam1);
            IslandPrimitives.AddSideRing(buffers.RockLight, seam1, seam2);
            IslandPrimitives.AddSideRing(buffers.RockMid, seam2, seam3);
            IslandPrimitives.AddSideRing(buffers.RockDark, seam3, seam4);
            IslandPrimitives.AddSideRing(buffers.RockDark, seam4, seam5);
            IslandPrimitives.AddSideRing(buffers.RockDark, seam5, seam6);

            // 收锥成尖：岛尖稍微偏离轴心（正圆锥尖读成"陀螺"，偏一点才像被掰下来的岩块）
            Vector3 tip = new Vector3(
                spec.RadiusX * 0.06f * SceneArtHash.SignedHash(seed, 0, 181),
                -spec.RockDepth,
                spec.RadiusZ * 0.06f * SceneArtHash.SignedHash(seed, 1, 191));
            IslandPrimitives.AddFan(buffers.RockDark, seam6, tip, Vector3.down);

            // 层理散石：沿接缝外沿摆几块——自然层理的"破线"靠它（不靠外扩台阶）。
            // 【体量纪律】只做"崖壁上的凸块"（外扩 ≈1.0、半径 ≤1.65）——外扩一大就成"悬空的板"，
            // 侧下方机位整座岛读作碎掉（近机位实拍踩过）。
            AddLedgeRocks(buffers.RockLight, seam2, 6, seed, 211, 1.0f, 0.55f, 1.15f);
            AddLedgeRocks(buffers.RockMid, seam3, 7, seed, 223, 1.0f, 0.65f, 1.35f);
            AddLedgeRocks(buffers.RockDark, seam4, 7, seed, 227, 1.02f, 0.75f, 1.55f);
            AddLedgeRocks(buffers.RockDark, seam5, 5, seed, 229, 1.02f, 0.80f, 1.65f);
        }

        /// <summary>沿一条环摆散石（<paramref name="outward"/> = 外扩比例，让石块半身探出崖外）。</summary>
        static void AddLedgeRocks(MeshBuffers target, Vector3[] ring, int count, int seed, int salt,
            float outward, float minRadius, float maxRadius)
        {
            if (target == null || ring == null || ring.Length == 0)
                return;

            for (int i = 0; i < count; i++)
            {
                float pick = SceneArtHash.Hash01(seed, i, salt) * ring.Length;
                int idx = ((int)pick) % ring.Length;
                float sub = pick - Mathf.Floor(pick);
                int nxt = (idx + 1) % ring.Length;

                Vector3 basePt = Vector3.Lerp(ring[idx], ring[nxt], sub);
                Vector3 radial = new Vector3(basePt.x, 0f, basePt.z);
                if (radial.sqrMagnitude < 1e-8f)
                    continue;

                radial.Normalize();
                float radius = Mathf.Lerp(minRadius, maxRadius, SceneArtHash.Hash01(seed, i, salt + 31));
                Vector3 c = basePt + radial * (radius * outward * 0.5f);
                c.y += radius * (0.10f * SceneArtHash.SignedHash(seed, i, salt + 37));

                target.AddRock(c, radius, new Vector3(1.12f, 0.78f, 1.0f), seed + i * 29 + salt, 6);
            }
        }

        // ==================================================================
        // 2b：竖向岩鳍（把"圆石头"变成有走向的山体剪影）
        // ==================================================================

        /// <summary>
        /// 7 条扶壁状岩鳍：沿崖壁从上向下、由外向内斜插，宽度与厚度向下收窄。
        /// 侧视图里这些竖线就是这座岛的"骨架"，也是低模浮岛最有效的剪影手段。
        /// </summary>
        static void AddFins(IslandBuffers buffers, FloatingIslandSpec spec, Vector3[] rim, int seed)
        {
            int fins = 7;
            for (int i = 0; i < fins; i++)
            {
                float pick = SceneArtHash.Hash01(seed, i, 241) * rim.Length;
                int idx = ((int)pick) % rim.Length;
                Vector3 basePt = rim[idx];
                Vector3 radial = new Vector3(basePt.x, 0f, basePt.z);
                if (radial.sqrMagnitude < 1e-8f)
                    continue;

                radial.Normalize();

                float outward0 = 0.99f + 0.02f * SceneArtHash.Hash01(seed, i, 251);
                float inward1 = 0.54f + 0.16f * SceneArtHash.Hash01(seed, i, 257);
                float y0 = -2.6f - 1.4f * SceneArtHash.Hash01(seed, i, 263);
                float y1 = -12.0f - 4.0f * SceneArtHash.Hash01(seed, i, 269);

                Vector3 from = new Vector3(radial.x * spec.RadiusX * outward0, y0, radial.z * spec.RadiusZ * outward0);
                Vector3 to = new Vector3(radial.x * spec.RadiusX * inward1, y1, radial.z * spec.RadiusZ * inward1);

                float w0 = 0.55f + 0.75f * SceneArtHash.Hash01(seed, i, 271);
                float t0 = 0.34f + 0.44f * SceneArtHash.Hash01(seed, i, 277);
                float w1 = w0 * (0.45f + 0.30f * SceneArtHash.Hash01(seed, i, 281));
                float t1 = t0 * 0.55f;

                // 岩鳍是崖壁的**凸起**、不是外挂件：色要落在它跨过的岩带族里（多数中档、少数亮档），
                // 亮度跳太远（亮鳍横跨暗带）侧看就是"挂着的板"。
                MeshBuffers target = SceneArtHash.Hash01(seed, i, 283) > 0.70f ? buffers.RockLight : buffers.RockMid;
                IslandPrimitives.AddTaperedBox(target, from, to, w0, t0, w1, t1, radial);
            }
        }

        // ==================================================================
        // 1b：岛底石笋（重力指示）
        // ==================================================================

        /// <summary>
        /// 12 根倒挂石笋（其中 3 根长垂）：尖端朝下是"这块岩体被从地面撕下来"的视觉证据，
        /// 也是浮空岛与"一块石头"的分界——没有向下的尖齿就没有悬空感。
        /// </summary>
        static void AddUnderside(IslandBuffers buffers, FloatingIslandSpec spec, int seed)
        {
            int count = 12;
            for (int i = 0; i < count; i++)
            {
                float ang = Mathf.PI * 2f * i / count + SceneArtHash.SignedHash(seed, i, 301) * 0.5f;
                float r = 0.06f + 0.30f * SceneArtHash.Hash01(seed, i, 307);
                float rootY = -11.5f - 6.5f * SceneArtHash.Hash01(seed, i, 311);
                float length = 2.4f + 4.6f * SceneArtHash.Hash01(seed, i, 313);
                float radius = 0.42f + 0.85f * SceneArtHash.Hash01(seed, i, 317);

                // 岛越靠尖端，石笋越短，避免尖端"炸毛"
                length *= Mathf.Lerp(0.55f, 1f, r / 0.36f);

                Vector3 root = new Vector3(Mathf.Cos(ang) * spec.RadiusX * r, rootY,
                    Mathf.Sin(ang) * spec.RadiusZ * r);

                IslandPrimitives.AddStalactite(buffers.RockDark, root, length, radius, ang * Mathf.Rad2Deg,
                    10f * SceneArtHash.SignedHash(seed, i, 331), seed + i * 41);
            }

            // 岛尖 3 根长须（比石笋更细更长，把视觉重量往云海里引）
            for (int i = 0; i < 3; i++)
            {
                float ang = Mathf.PI * 2f * i / 3f + SceneArtHash.Hash01(seed, i, 337) * 1.4f;
                float r = 0.02f + 0.07f * SceneArtHash.Hash01(seed, i, 347);
                Vector3 root = new Vector3(Mathf.Cos(ang) * spec.RadiusX * r, -16.4f,
                    Mathf.Sin(ang) * spec.RadiusZ * r);
                IslandPrimitives.AddStalactite(buffers.RockDark, root,
                    4.0f + 5.0f * SceneArtHash.Hash01(seed, i, 349), 0.30f + 0.26f * SceneArtHash.Hash01(seed, i, 353),
                    ang * Mathf.Rad2Deg, 6f, seed + 900 + i);
            }
        }
    }
}
