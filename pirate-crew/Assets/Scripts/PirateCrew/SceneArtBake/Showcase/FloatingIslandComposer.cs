using System.Collections.Generic;
using UnityEngine;

using PirateCrew.SceneArt;

namespace PirateCrew.SceneArtBake.Showcase
{
    // 空岛尺寸/构图参数 FloatingIslandSpec 与草皮穹顶高度场已下沉运行时程序集
    // （PirateCrew.SceneArt.FloatingIslandDome）：出生链逐点贴穹顶与烘焙几何必须同源，
    // 本文件（Editor-only 的 SceneArtBake 程序集）通过下方转发口继续引用同一份。

    /// <summary>一次 <see cref="FloatingIslandComposer.Compose"/> 的产出统计（纯 C#，日志与测试用）。</summary>
    public sealed class FloatingIslandStats
    {
        /// <summary>三角面总数。</summary>
        public readonly int Triangles;
        /// <summary>非空材质槽数（= DrawCall 数）。</summary>
        public readonly int Slots;
        /// <summary>几何包围盒（空岛局部坐标）。</summary>
        public readonly Vector3 BoundsMin;
        /// <summary>几何包围盒。</summary>
        public readonly Vector3 BoundsMax;
        /// <summary>悬瀑条数。</summary>
        public readonly int Waterfalls;
        /// <summary>树的数量（含老树）。</summary>
        public readonly int Trees;
        /// <summary>浮尘光点数。</summary>
        public readonly int Motes;

        /// <summary>构造统计。</summary>
        public FloatingIslandStats(int triangles, int slots, Vector3 boundsMin, Vector3 boundsMax,
            int waterfalls, int trees, int motes)
        {
            Triangles = triangles;
            Slots = slots;
            BoundsMin = boundsMin;
            BoundsMax = boundsMax;
            Waterfalls = waterfalls;
            Trees = trees;
            Motes = motes;
        }

        /// <summary>水平直径（包围盒 XZ 较大边）。</summary>
        public float HorizontalSpan => Mathf.Max(BoundsMax.x - BoundsMin.x, BoundsMax.z - BoundsMin.z);

        /// <summary>竖直高度（顶面到岛尖/悬瀑末端）。</summary>
        public float VerticalSpan => BoundsMax.y - BoundsMin.y;
    }

    /// <summary>浮件的一件分材质网格（浮石 = 主岩 + 草帽 + 小晶 + 石笋，会跨多个槽）。</summary>
    public readonly struct IslandFloaterPart
    {
        /// <summary>材质槽（烘焙侧据此选材质）。</summary>
        public readonly IslandMaterial Slot;

        /// <summary>该槽的三角面（顶点已在岛局部坐标的正确位置）。</summary>
        public readonly MeshBuffers Mesh;

        public IslandFloaterPart(IslandMaterial slot, MeshBuffers mesh)
        {
            Slot = slot;
            Mesh = mesh;
        }
    }

    /// <summary>
    /// 一件"会飘的"天外件（悬浮晶 / 浮石 / 云 / 鸟）：独立网格 + 缓慢浮沉参数。
    ///
    /// 【为什么必须独立出件】共享槽网格是"整岛一张合并网格"，运行期无法单独动其中一件；
    /// 要让悬浮物"原地缓缓浮动"，每件就得各自成物体——烘焙侧按本表给每件挂
    /// <c>FloatingIslandDrift</c>（幅度/速度/相位都在这张表里定，运行时不再自己掷随机）。
    ///
    /// 【顶点口径】网格顶点保持岛局部坐标（和混进共享槽时逐顶点一致）——
    /// 物体挂在岛根下、localPosition 从零开始浮沉，不需要把顶点搬到锚点原点。
    /// </summary>
    public sealed class FloatingIslandFloater
    {
        /// <summary>锚点（岛局部坐标；供日志与相位参考——网格顶点已在正确位置）。</summary>
        public readonly Vector3 Anchor;

        /// <summary>竖直浮动幅度（米）。</summary>
        public readonly float BobAmplitude;

        /// <summary>水平漂移幅度（米）。</summary>
        public readonly float SwayAmplitude;

        /// <summary>角速度（弧度/秒）。"缓慢"档 ≈ 0.08-0.45（周期 14-80 秒）。</summary>
        public readonly float Speed;

        /// <summary>相位（弧度；同 seed 固定，避免全岛上下同步得像在呼吸）。</summary>
        public readonly float Phase;

        /// <summary>分材质网格（≥1 件；同槽位复用同一份网格）。</summary>
        public readonly List<IslandFloaterPart> Parts = new List<IslandFloaterPart>(4);

        public FloatingIslandFloater(Vector3 anchor, float bobAmplitude, float swayAmplitude,
            float speed, float phase)
        {
            Anchor = anchor;
            BobAmplitude = bobAmplitude;
            SwayAmplitude = swayAmplitude;
            Speed = speed;
            Phase = phase;
        }

        /// <summary>取某槽位的分件网格（同槽位复用，不重复建件）。</summary>
        public MeshBuffers Part(IslandMaterial slot)
        {
            for (int i = 0; i < Parts.Count; i++)
            {
                if (Parts[i].Slot == slot)
                    return Parts[i].Mesh;
            }

            var mesh = new MeshBuffers();
            Parts.Add(new IslandFloaterPart(slot, mesh));
            return mesh;
        }
    }

    /// <summary>
    /// 空岛总装（纯 C#，无头可测）：把一座"超级美观"的浮空岛的全部零件按构图写进
    /// <see cref="IslandBuffers"/>。**不含任何 Unity 对象**——顶点推演全在
    /// <see cref="MeshBuffers"/> 里，故本文件的构图逻辑能在无头验证台上断言
    /// （确定性、三角面预算、包围盒、零件是否贴在草皮面上）。
    ///
    /// 【分层（自下而上读）】
    ///   1. 岛底：6 层不规则岩层带（逐层收进 + 台阶层理）→ 收锥成尖；7 条竖向岩鳍贴在崖壁；
    ///      12 根石笋倒挂，其中 3 根长垂（岛尖的"须"）。
    ///   2. 崖沿：草皮垂帘（暗草）→ 土层（泥）→ 岩亮/岩中/岩暗带；各带外沿摆散石打散直线轮廓。
    ///   3. 顶面：穹顶草皮（4 环不规则环）+ 2 处缓丘 + 1 处浅洼。
    ///   4. 生活：3 条悬瀑（崖沿凹口 + 水潭 + 溪流 + 末端雾团）→ 老树 + 树群 + 灌木 + 草簇 +
    ///      发光花 + 垂藤。
    ///   5. 遗迹：3 级台基 + 6 根石柱（2 断 1 倒）+ 断拱 + 台中石柱上悬浮主晶 + 环绕碎晶 + 散落石。
    ///   6. 哨塔：木台 + 围栏 + 立柱 + 阵营旗 + 挂灯 + 爬梯 + 木箱木桶。
    ///   7. 小径：遗迹 → 哨塔的 16 块石板 + 3 盏灯柱 + 2 座石堆。
    ///   8. 天外：9 悬浮晶 + 7 浮石（带草帽）+ 64 萤光尘 + 12 云团 + 岛底云裙 + 6 飞鸟。
    ///
    /// 【为什么全部按"确定性哈希"取随机】不用 <c>System.Random</c>：哈希是"由坐标/序号直接得到值"，
    /// 与遍历顺序无关，于是"改一个零件不会让其余零件全变样"，也让无头断言能复现同结果
    /// （与 <see cref="SceneArtHash"/> 在既有场景生成里的用法一致）。
    /// </summary>
    public static partial class FloatingIslandComposer
    {
        /// <summary>把整座岛摆到场景里时，岛尖离参考地面（Battle 竞技场 y=0）应留的净空。</summary>
        public const float ArenaClearance = 9f;

        /// <summary>
        /// 摆放高度：让全岛**最深的零件**（含抖动后的悬瀑末端与其雾团）恰好不低于
        /// <paramref name="arenaY"/> + <see cref="ArenaClearance"/>。
        /// 【为什么按包围盒算而不写常量】悬瀑/石笋的长度都是可调参数，写死高度会在调参后
        /// "岛尖穿进竞技场"或"飞得太高出画"，而这两种失败都只能靠出图发现。
        /// 【为什么悬瀑要乘 1.15 再加 2】<c>AddWaterfalls</c> 的实际帘长 = WaterfallLength × (0.86-1.14)
        /// （逐条抖动），末端雾团再向下垂 0.5-1.9——只按标称值取深会把"净空 9"漏成"净空约 4"。
        /// </summary>
        public static float PlacementHeight(FloatingIslandSpec spec, float arenaY = 0f)
        {
            if (spec == null)
                spec = FloatingIslandSpec.Default;

            // 最深零件：岛体尖端 vs 抖动后的悬瀑末端 + 末端雾团（1.15 覆盖 ±14% 帘长抖动，+2 覆盖雾团下垂）。
            float deepest = Mathf.Max(spec.RockDepth, spec.WaterfallLength * 1.15f + 2f);
            return arenaY + ArenaClearance + deepest;
        }

        /// <summary>合成一座完整空岛（幂等：同 spec 必得同一几何）。</summary>
        public static FloatingIslandStats Compose(IslandBuffers buffers, FloatingIslandSpec spec)
        {
            return Compose(buffers, spec, null);
        }

        /// <summary>
        /// 合成一座完整空岛；<paramref name="floaters"/> 非空时，天外件（悬浮晶 / 浮石 / 云 / 鸟）
        /// 拆成**独立小网格**登记进表（烘焙侧给每件挂缓慢浮沉），不再混进共享槽；
        /// 传 null（测试与统计口径）时全部混进共享槽，两种口径几何逐顶点相同。
        /// </summary>
        public static FloatingIslandStats Compose(IslandBuffers buffers, FloatingIslandSpec spec,
            List<FloatingIslandFloater> floaters)
        {
            if (buffers == null)
                return new FloatingIslandStats(0, 0, Vector3.zero, Vector3.zero, 0, 0, 0);

            if (spec == null)
                spec = FloatingIslandSpec.Default;

            int seed = spec.Seed;

            // 岛形轮廓：全岛共用这一圈（草皮顶面 / 垂帘 / 各岩层带都从它派生），
            // 于是"顶面与崖壁严丝合缝"，不会出现两套轮廓互相穿帮。
            Vector3[] rim = IslandPrimitives.Ring(spec.RimSegments, 0f, spec.RadiusX, spec.RadiusZ,
                seed, 101, 0.13f, 0f);
            for (int i = 0; i < rim.Length; i++)
                rim[i].y = PlateauY(spec, rim[i].x, rim[i].z);

            // ---- 预留区：散布零件不得压到遗迹/哨塔/水潭上 ----
            var keepOut = new List<KeepOutZone>();
            Vector3 ruinCenter = OnPlateau(spec, spec.RuinAngle, 0.44f);
            Vector3 watchCenter = OnPlateau(spec, spec.WatchAngle, 0.70f);
            keepOut.Add(new KeepOutZone(ruinCenter, 4.6f));
            keepOut.Add(new KeepOutZone(watchCenter, 3.4f));

            // ---- 1/2/3：岛体 ----
            AddPlateau(buffers, spec, rim, out Vector3[] grassFringe);
            AddStrata(buffers, spec, rim, grassFringe, seed);
            AddFins(buffers, spec, rim, seed);
            AddUnderside(buffers, spec, seed);

            // ---- 4：水 ----
            var ponds = new List<Vector3>();
            AddWaterfalls(buffers, spec, rim, seed, ponds);
            for (int i = 0; i < ponds.Count; i++)
                keepOut.Add(new KeepOutZone(ponds[i], 2.6f));

            // ---- 5：遗迹（先于植被，好把遗迹压在预留区里）----
            AddRuins(buffers, spec, ruinCenter, seed);

            // ---- 6：哨塔 ----
            AddWatchPlatform(buffers, spec, watchCenter, seed);
            AddCampfire(buffers, spec, watchCenter, seed);

            // ---- 7：小径 ----
            AddPath(buffers, spec, ruinCenter, watchCenter, seed);

            // ---- 8：植被 ----
            AddVegetation(buffers, spec, ruinCenter, watchCenter, keepOut, seed);

            // ---- 8b：宝箱（老树脚边；用同一处定位函数，摆位不会与老树漂移）----
            AddTreasureChest(buffers, spec, ElderTreeSpot(spec), seed);

            // ---- 9：天外 ----
            AddOuterWorld(buffers, spec, seed, floaters);

            buffers.TryGetBounds(out Vector3 min, out Vector3 max);

            // 浮件拆件时它们不在共享缓冲里，统计与包围盒要一并算上（否则日志的面数/包围盒缩水）。
            int triangles = buffers.TotalTriangles;
            if (floaters != null)
            {
                for (int i = 0; i < floaters.Count; i++)
                {
                    List<IslandFloaterPart> parts = floaters[i].Parts;
                    for (int k = 0; k < parts.Count; k++)
                    {
                        MeshBuffers mesh = parts[k].Mesh;
                        triangles += mesh.TriangleCount;
                        Vector3[] verts = mesh.ToVertices();
                        for (int v = 0; v < verts.Length; v++)
                        {
                            min = Vector3.Min(min, verts[v]);
                            max = Vector3.Max(max, verts[v]);
                        }
                    }
                }
            }

            return new FloatingIslandStats(triangles, buffers.NonEmptySlots, min, max,
                spec.WaterfallCount, spec.TreeCount + 1, spec.MoteCount);
        }

    }

    /// <summary>
    /// 空岛顶面的**预留区**（公开快照，<see cref="FloatingIslandComposer.BuildKeepOutZones"/> 产出）：
    /// 遗迹台基 / 哨塔 / 老树 / 水潭——出生点与任何"要站在顶面上的新零件"都必须避开它们。
    /// </summary>
    public readonly struct IslandKeepOutZone
    {
        /// <summary>区域中心（局部坐标，y 已贴草皮面）。</summary>
        public readonly Vector3 Center;

        /// <summary>区域半径（世界单位）。</summary>
        public readonly float Radius;

        /// <summary>构造预留区。</summary>
        public IslandKeepOutZone(Vector3 center, float radius)
        {
            Center = center;
            Radius = radius;
        }
    }
}
