using System;
using System.Collections.Generic;
using CheckersBrawl.Battle;
using CheckersBrawl.Battle.Levels;
using CheckersBrawl.Battle.Terrain;
using CheckersBrawl.Data.Levels;
using CheckersBrawl.Rendering.Pixelart;
using UnityEditor;
using UnityEngine;
using Unity.Collections;
using UnityEngine.Rendering;

namespace CheckersBrawl.SceneArtBake
{
    /// <summary>
    /// 站面巡检：关卡资产的**逻辑高度场**对上套件网格的**顶面**，逐格报高差。
    ///
    /// 【为什么需要】单位是刚体，脚踩的是逻辑高度场的格柱，眼睛看到的是套件网格。两张面
    /// 各自都对、合起来错位，画面上就是「脚悬空」或「陷进云面」——数据门禁（轮廓 / 顶高 /
    /// 出生点）只管逻辑那一半，这里补上另一半。
    ///
    /// 【比什么】
    ///   ① 实心格上的脚底可达区：格柱顶面托着 1×1 碰撞箱，重心还在格内就站得住，箱体可以转
    ///      任意朝向——脚底最远到格角外 <see cref="FootReach"/>。这片区域里每个点，从单位头顶
    ///      向下取网格最高面，必须落在逻辑顶高 ± <see cref="ToleranceMeters"/> 内：低了悬空，
    ///      高了陷进去。头顶再往上的面是邻台悬过来的云腹，不挨着单位，不算；贴着外廓
    ///      <see cref="EdgeSlack"/> 以内的点允许没面（台面是外廓的内接多边形）。
    ///   ② 假平顶：离所有实心格都超过 <see cref="FootReach"/> + <see cref="EdgeAllowance"/>、
    ///      网格顶面却与某个实心格顶高相平的一小片——看着能站，踩上去重心下面没有格柱，
    ///      直接从云面里掉下去。
    ///
    /// 【怎么取顶面】读网格三角形自己做竖直射线求交，不实例化、不加碰撞体、不动场景：套件网格
    /// 导入时不开放读写，经 <see cref="MeshUtility.AcquireReadOnlyMeshData"/> 取只读数据。
    ///
    /// 【采样】脚底可达区按 <see cref="ProbeStep"/> 普查；假平顶按 <see cref="EdgeProbeStep"/>
    /// 普查，并要求周围半米见方同高（成片的平顶才算：台缘云瓣的侧面、瓣顶都不算）。另把网格顶点
    /// 逐个对一遍，不漏采样缝里的尖点。
    ///
    /// 【坐标】全部在关卡世界系：摆位件按 <see cref="BakedPieceEntry"/> 的位置 / 偏航摆到位再取顶面。
    /// </summary>
    public static class StandSurfaceAudit
    {
        /// <summary>
        /// 脚底离重心的最远距离（米）：单位碰撞箱 1×1，斜着站时半对角线 = √2 / 2。
        /// </summary>
        public const float FootReach = 0.70711f;

        /// <summary>
        /// 顶面与逻辑顶高允许的偏差（米）。下限是站面上既定的雨水洼：水面设计高 +0.020 m，
        /// 容差比它高 1 mm；上限是一个艺术像素（<see cref="PixelScaleContract.ArtPixelMeters"/> ≈ 2.8 cm），
        /// 再大玩家就画得出脚底的缝。与 Blender 侧云台越顶自检同一条线。
        /// </summary>
        public const float ToleranceMeters = 0.021f;

        /// <summary>
        /// 台缘缓圆的宽度上限（米）：站面外廓之外紧接的一圈缓圆仍在容差高度内，读作云台的圆边，
        /// 不是假平顶。超过这个宽度还与顶高相平，才判「看着能站」。
        /// </summary>
        public const float EdgeAllowance = 0.25f;

        /// <summary>
        /// 台面多边形是站面外廓的**内接**多边形：格角圆弧处相邻顶点的连线离外廓最多这么远
        /// （与 Blender 侧 stand_surface.outline_angles 的 sagitta 同值）。贴着外廓这一线内的
        /// 采样点允许没面——它们的脚尖最多探出云缘 5 cm，紧挨着的就是台缘缓圆。
        /// </summary>
        public const float EdgeSlack = 0.05f;

        /// <summary>脚底可达区的普查步长（米）：台缘小件的半径都在 0.2 m 以上，这个步长不漏。</summary>
        const float ProbeStep = 0.05f;

        /// <summary>假平顶的普查步长（米）。</summary>
        const float EdgeProbeStep = 0.1f;

        /// <summary>一根实心格的巡检结果。</summary>
        public sealed class CellFinding
        {
            public int CellX;
            public int CellY;
            public float LogicY;

            /// <summary>最低顶面 − 逻辑顶高（≤ 0）。</summary>
            public float WorstDrop;

            /// <summary>最高顶面 − 逻辑顶高（≥ 0）。</summary>
            public float WorstRise;

            /// <summary>可达区里有取不到顶面的点（脚底下面是空的）。</summary>
            public bool HasNoTop;

            public Vector3 DropAt;
            public Vector3 RiseAt;

            public bool Fails =>
                HasNoTop || WorstDrop < -ToleranceMeters || WorstRise > ToleranceMeters;
        }

        public sealed class Report
        {
            public string LevelName;
            public int SolidCells;
            public int FailingCells;

            /// <summary>假平顶采样点数（每点 <see cref="EdgeProbeStep"/>² 平方米）。</summary>
            public int FlatOnlySamples;

            public Vector3 FlatOnlyAt;

            /// <summary>没有网格、没有实心格这类巡检本身跑不起来的原因。</summary>
            public readonly List<string> Problems = new List<string>();

            public readonly List<CellFinding> Cells = new List<CellFinding>();

            public bool Passed => Problems.Count == 0 && FailingCells == 0 && FlatOnlySamples == 0;
        }

        sealed class Column
        {
            public int X;
            public int Y;
            public float MinX;
            public float MinZ;
            public float LogicY;
        }

        sealed class TopSurface
        {
            public Vector3[] Corners;
            public int[] Triangles;
            public Vector3 Min;
            public Vector3 Max;
            public int GridX;
            public int GridZ;
            public List<int>[] Buckets;
        }

        const float BucketSize = 1f;

        /// <summary>
        /// 参与巡检的套件及其站面网格名。只有「岛形轮廓 + 套件平顶」的关卡才有「逻辑高度场 对
        /// 网格顶面」的可比性：展示场类关卡的高度本来就是对着网格逐格采出来的，不在此列。
        /// </summary>
        public static readonly Dictionary<string, string[]> StandSurfaces = new Dictionary<string, string[]>
        {
            { "cloud_walk", new[] { CloudSeaPath.PlatformsObjectName } },
        };

        /// <summary>这个套件有没有登记站面巡检。</summary>
        public static bool AuditsKit(string suiteKey)
        {
            return !string.IsNullOrEmpty(suiteKey) && StandSurfaces.ContainsKey(suiteKey);
        }

        /// <summary>套件里这个名字的网格是不是站面。</summary>
        public static bool IsStandSurface(string suiteKey, string objectName)
        {
            string[] names;
            if (!AuditsKit(suiteKey) || !StandSurfaces.TryGetValue(suiteKey, out names))
                return false;
            for (int i = 0; i < names.Length; i++)
            {
                if (names[i] == objectName)
                    return true;
            }
            return false;
        }

        /// <summary>
        /// 巡检一张关卡：摆位件按 id 经 <paramref name="resolvePiece"/> 取到套件 prefab，
        /// 其中名字在 <see cref="StandSurfaces"/>[<paramref name="suiteKey"/>] 里的网格算站面
        /// （其余是海水、生物、装饰，不参与）。
        /// </summary>
        public static Report Run(LevelAssetPayload level, Func<int, GameObject> resolvePiece, string suiteKey)
        {
            var corners = new List<Vector3>();
            var triangles = new List<int>();
            var problems = new List<string>();
            if (CollectSoup(level, resolvePiece, suiteKey, corners, triangles, problems) == 0)
                problems.Add("关卡没有摆位件，取不到站面网格。");
            return Audit(level, corners, triangles, problems);
        }

        /// <summary>
        /// 纯 C# 入口：世界系的站面三角形汤直接进来，不读网格。合成用例与无头验证台走这里，
        /// 判定逻辑与 <see cref="Run"/> 是同一段。
        /// </summary>
        public static Report RunSoup(LevelAssetPayload level, IList<Vector3> corners, IList<int> triangles)
        {
            return Audit(level, corners, triangles, new List<string>());
        }

        /// <summary>
        /// 读套件：摆位件按位置 / 偏航摆到位，站面网格的三角形变换到世界系收进汤里。返回处理过的摆位件数。
        /// </summary>
        static int CollectSoup(LevelAssetPayload level, Func<int, GameObject> resolvePiece, string suiteKey,
            List<Vector3> corners, List<int> triangles, List<string> problems)
        {
            if (level == null)
                return 0;
            List<BakedPieceEntry> pieces = level.bakedPieces ?? new List<BakedPieceEntry>();
            for (int p = 0; p < pieces.Count; p++)
            {
                BakedPieceEntry piece = pieces[p];
                GameObject kitPrefab = resolvePiece != null ? resolvePiece(piece.pieceId) : null;
                if (kitPrefab == null)
                {
                    problems.Add("摆位件 " + piece.pieceId + "（" + piece.instanceName + "）取不到套件 prefab，站面网格不全。");
                    continue;
                }
                Matrix4x4 placement = Matrix4x4.TRS(
                    new Vector3(piece.x, piece.y, piece.z), Quaternion.Euler(0f, piece.yawDeg, 0f), Vector3.one);
                foreach (MeshFilter filter in kitPrefab.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (!IsStandSurface(suiteKey, filter.gameObject.name) || filter.sharedMesh == null)
                        continue;
                    AddMesh(filter.sharedMesh, placement * RootRelative(filter.transform), corners, triangles);
                }
            }
            return pieces.Count;
        }

        static Report Audit(LevelAssetPayload level, IList<Vector3> soupCorners, IList<int> soupTriangles,
            List<string> problems)
        {
            var report = new Report { LevelName = level != null ? level.assetName : "<null>" };
            report.Problems.AddRange(problems);
            if (level == null || !level.terrain.IsWellFormed)
            {
                report.Problems.Add("地形数据不自洽，逻辑高度场建不起来。");
                return report;
            }

            HeightfieldGrid grid = LevelRasterFromAsset.Build(level);
            float cell = LevelGeometry.SampleCellSize;
            var columns = new List<Column>();
            for (int gy = 0; gy < grid.DepthCells; gy++)
            {
                for (int gx = 0; gx < grid.WidthCells; gx++)
                {
                    if (grid.BlocksAt(gx, gy) <= 0)
                        continue;
                    columns.Add(new Column
                    {
                        X = gx,
                        Y = gy,
                        MinX = LevelGeometry.TileToWorld(gx),
                        MinZ = LevelGeometry.TileToWorld(gy),
                        LogicY = grid.SurfaceWorldY(gx, gy),
                    });
                }
            }
            report.SolidCells = columns.Count;
            if (columns.Count == 0)
                report.Problems.Add("关卡没有实心格。");

            TopSurface surface = BuildTopSurface(new List<Vector3>(soupCorners), new List<int>(soupTriangles),
                report.Problems);
            if (surface == null)
                return report;

            // ① 实心格上的脚底可达区
            for (int c = 0; c < columns.Count; c++)
            {
                Column column = columns[c];
                var finding = new CellFinding { CellX = column.X, CellY = column.Y, LogicY = column.LogicY };
                float headRoom = column.LogicY + CameraFraming.UnitVisualHeight;
                float x0 = column.MinX - FootReach, x1 = column.MinX + cell + FootReach;
                float z0 = column.MinZ - FootReach, z1 = column.MinZ + cell + FootReach;
                int nx = Mathf.CeilToInt((x1 - x0) / ProbeStep);
                int nz = Mathf.CeilToInt((z1 - z0) / ProbeStep);
                bool any = false;
                for (int j = 0; j <= nz; j++)
                {
                    float z = Mathf.Min(z0 + j * ProbeStep, z1);
                    float dz = Mathf.Max(column.MinZ - z, 0f, z - (column.MinZ + cell));
                    for (int i = 0; i <= nx; i++)
                    {
                        float x = Mathf.Min(x0 + i * ProbeStep, x1);
                        float dx = Mathf.Max(column.MinX - x, 0f, x - (column.MinX + cell));
                        if (dx * dx + dz * dz > FootReach * FootReach)
                            continue;
                        any = true;
                        var p = new Vector3(x, 0f, z);
                        if (!TryTop(surface, x, z, headRoom, out float top))
                        {
                            if (Mathf.Sqrt(dx * dx + dz * dz) <= FootReach - EdgeSlack)
                                finding.HasNoTop = true;
                            continue;
                        }
                        Absorb(finding, p, top - column.LogicY);
                    }
                }
                if (!any)
                    report.Problems.Add("格 (" + column.X + "," + column.Y + ") 的脚底可达区一个采样点都没有。");
                report.Cells.Add(finding);
            }

            // 顶点逐个对：可达区里高出来的尖顶（台缘云瓣探进站面）不靠采样兜。只记「高」——
            // 云腹、下垂云絮的顶点就在台面正下方，XZ 落在可达区内，但它们不是任何一点的最高面。
            for (int v = 0; v < surface.Corners.Length; v++)
            {
                Vector3 vertex = surface.Corners[v];
                NearestColumn(columns, vertex.x, vertex.z, out Column near, out float distance);
                if (near == null || distance > FootReach || vertex.y <= near.LogicY + ToleranceMeters
                    || vertex.y > near.LogicY + CameraFraming.UnitVisualHeight)
                    continue;
                foreach (CellFinding finding in report.Cells)
                {
                    if (finding.CellX == near.X && finding.CellY == near.Y && vertex.y - near.LogicY > finding.WorstRise)
                    {
                        finding.WorstRise = vertex.y - near.LogicY;
                        finding.RiseAt = vertex;
                    }
                }
            }
            foreach (CellFinding finding in report.Cells)
            {
                if (finding.Fails)
                    report.FailingCells++;
            }

            // ② 假平顶
            float away = FootReach + EdgeAllowance;
            float ceiling = float.NegativeInfinity;
            for (int c = 0; c < columns.Count; c++)
                ceiling = Mathf.Max(ceiling, columns[c].LogicY);
            ceiling += CameraFraming.UnitVisualHeight;
            float sizeX = level.sizeX, sizeZ = level.sizeZ;
            for (float z = surface.Min.z; z <= surface.Max.z; z += EdgeProbeStep)
            {
                for (float x = surface.Min.x; x <= surface.Max.x; x += EdgeProbeStep)
                {
                    if (x < 0f || z < 0f || x > sizeX || z > sizeZ || !IsFlatPatch(surface, x, z, ceiling, out float top))
                        continue;
                    NearestColumn(columns, x, z, out _, out float distance);
                    if (distance <= away)
                        continue;
                    for (int c = 0; c < columns.Count; c++)
                    {
                        if (Mathf.Abs(columns[c].LogicY - top) > ToleranceMeters)
                            continue;
                        report.FlatOnlySamples++;
                        report.FlatOnlyAt = new Vector3(x, top, z);
                        break;
                    }
                }
            }
            return report;
        }

        static void Absorb(CellFinding finding, Vector3 at, float diff)
        {
            if (diff < finding.WorstDrop)
            {
                finding.WorstDrop = diff;
                finding.DropAt = at;
            }
            if (diff > finding.WorstRise)
            {
                finding.WorstRise = diff;
                finding.RiseAt = at;
            }
        }

        /// <summary>一行一条的可读报告（菜单 / 无头日志 / 测试失败信息共用）。</summary>
        public static List<string> Describe(Report report)
        {
            var lines = new List<string>();
            lines.Add("[StandSurfaceAudit] " + report.LevelName + "：" + report.SolidCells + " 个实心格，不合格 "
                + report.FailingCells + " 个，假平顶 " + report.FlatOnlySamples + " 点（脚底外伸 "
                + FootReach.ToString("0.000") + " m，容差 ±" + ToleranceMeters.ToString("0.000") + " m）→ "
                + (report.Passed ? "通过" : "未通过"));
            foreach (string problem in report.Problems)
                lines.Add("  巡检没跑全：" + problem);
            foreach (CellFinding cell in report.Cells)
            {
                if (!cell.Fails)
                    continue;
                lines.Add(string.Format(
                    "  格 ({0},{1}) 逻辑顶高 {2:0.0}：最低 {3:+0.000;-0.000;0.000} @ ({4:0.00}, {5:0.00})，最高 {6:+0.000;-0.000;0.000} @ ({7:0.00}, {8:0.00})，取不到顶面的点：{9}",
                    cell.CellX, cell.CellY, cell.LogicY, cell.WorstDrop, cell.DropAt.x, cell.DropAt.z,
                    cell.WorstRise, cell.RiseAt.x, cell.RiseAt.z, cell.HasNoTop ? "有" : "无"));
            }
            if (report.FlatOnlySamples > 0)
                lines.Add(string.Format("  假平顶示例 @ ({0:0.0}, {1:0.0}, {2:0.0})",
                    report.FlatOnlyAt.x, report.FlatOnlyAt.y, report.FlatOnlyAt.z));
            return lines;
        }

        // ------------------------------------------------------------------
        // 顶面：三角形汤 + XZ 均匀格加速
        // ------------------------------------------------------------------

        /// <summary>世界系三角形汤 → 顶面（空汤报问题、返回 null）。</summary>
        static TopSurface BuildTopSurface(List<Vector3> corners, List<int> triangles, List<string> problems)
        {
            if (corners.Count == 0)
            {
                problems.Add("套件里没有站面网格。");
                return null;
            }

            var surface = new TopSurface { Corners = corners.ToArray(), Triangles = triangles.ToArray() };
            Vector3 min = surface.Corners[0];
            Vector3 max = surface.Corners[0];
            foreach (Vector3 v in surface.Corners)
            {
                min = Vector3.Min(min, v);
                max = Vector3.Max(max, v);
            }
            surface.Min = min;
            surface.Max = max;
            surface.GridX = Mathf.Max(1, Mathf.CeilToInt((max.x - min.x) / BucketSize) + 1);
            surface.GridZ = Mathf.Max(1, Mathf.CeilToInt((max.z - min.z) / BucketSize) + 1);
            var buckets = new List<int>[surface.GridX * surface.GridZ];
            for (int t = 0; t < surface.Triangles.Length; t += 3)
            {
                Vector3 a = surface.Corners[surface.Triangles[t]];
                Vector3 b = surface.Corners[surface.Triangles[t + 1]];
                Vector3 c = surface.Corners[surface.Triangles[t + 2]];
                int gx0 = BucketOf(Mathf.Min(a.x, b.x, c.x) - min.x, surface.GridX);
                int gx1 = BucketOf(Mathf.Max(a.x, b.x, c.x) - min.x, surface.GridX);
                int gz0 = BucketOf(Mathf.Min(a.z, b.z, c.z) - min.z, surface.GridZ);
                int gz1 = BucketOf(Mathf.Max(a.z, b.z, c.z) - min.z, surface.GridZ);
                for (int gz = gz0; gz <= gz1; gz++)
                {
                    for (int gx = gx0; gx <= gx1; gx++)
                    {
                        int index = gx + gz * surface.GridX;
                        if (buckets[index] == null)
                            buckets[index] = new List<int>();
                        buckets[index].Add(t);
                    }
                }
            }
            surface.Buckets = buckets;
            return surface;
        }

        static void AddMesh(Mesh mesh, Matrix4x4 matrix, List<Vector3> corners, List<int> triangles)
        {
            Mesh.MeshDataArray data = MeshUtility.AcquireReadOnlyMeshData(mesh);
            try
            {
                // 同一个渲染器可以带多个材质槽，各槽的三角形都要。
                Mesh.MeshData meshData = data[0];
                int baseIndex = corners.Count;
                var vertices = new NativeArray<Vector3>(meshData.vertexCount, Allocator.Temp);
                try
                {
                    meshData.GetVertices(vertices);
                    for (int v = 0; v < vertices.Length; v++)
                        corners.Add(matrix.MultiplyPoint3x4(vertices[v]));
                }
                finally
                {
                    vertices.Dispose();
                }
                for (int s = 0; s < meshData.subMeshCount; s++)
                {
                    SubMeshDescriptor sub = meshData.GetSubMesh(s);
                    if (sub.topology != MeshTopology.Triangles)
                        continue;
                    if (meshData.indexFormat == IndexFormat.UInt16)
                        AddTriangles(meshData.GetIndexData<ushort>(), sub, baseIndex, triangles);
                    else
                        AddTriangles(meshData.GetIndexData<uint>(), sub, baseIndex, triangles);
                }
            }
            finally
            {
                data.Dispose();
            }
        }

        /// <summary>把一个材质槽的索引（16 / 32 位两种格式）读成全局顶点下标。</summary>
        static void AddTriangles<T>(NativeArray<T> indices, SubMeshDescriptor sub, int baseIndex, List<int> triangles)
            where T : struct
        {
            for (int i = 0; i < sub.indexCount; i++)
                triangles.Add(baseIndex + sub.baseVertex + Convert.ToInt32(indices[sub.indexStart + i]));
        }

        /// <summary>子节点到 prefab 根的变换（资产对象上的 worldToLocalMatrix 不可靠，逐级乘）。</summary>
        static Matrix4x4 RootRelative(Transform node)
        {
            Matrix4x4 matrix = Matrix4x4.identity;
            for (Transform t = node; t != null; t = t.parent)
                matrix = Matrix4x4.TRS(t.localPosition, t.localRotation, t.localScale) * matrix;
            return matrix;
        }

        static int BucketOf(float offset, int count)
        {
            return Mathf.Clamp((int)(offset / BucketSize), 0, count - 1);
        }

        /// <summary>竖直射线取 maxY 以下的最高面（XZ 点落在哪些三角形里，取其中最高的那个）。</summary>
        static bool TryTop(TopSurface surface, float x, float z, float maxY, out float top)
        {
            top = float.NegativeInfinity;
            int gx = BucketOf(x - surface.Min.x, surface.GridX);
            int gz = BucketOf(z - surface.Min.z, surface.GridZ);
            List<int> bucket = surface.Buckets[gx + gz * surface.GridX];
            if (bucket == null)
                return false;
            bool hit = false;
            for (int b = 0; b < bucket.Count; b++)
            {
                int t = bucket[b];
                Vector3 a = surface.Corners[surface.Triangles[t]];
                Vector3 c0 = surface.Corners[surface.Triangles[t + 1]];
                Vector3 c1 = surface.Corners[surface.Triangles[t + 2]];
                float denom = (c0.z - c1.z) * (a.x - c1.x) + (c1.x - c0.x) * (a.z - c1.z);
                if (Mathf.Abs(denom) < 1e-9f)
                    continue;   // 在 XZ 上退化成一条线（竖直面）
                float wa = ((c0.z - c1.z) * (x - c1.x) + (c1.x - c0.x) * (z - c1.z)) / denom;
                float wb = ((c1.z - a.z) * (x - c1.x) + (a.x - c1.x) * (z - c1.z)) / denom;
                float wc = 1f - wa - wb;
                if (wa < -1e-5f || wb < -1e-5f || wc < -1e-5f)
                    continue;
                float y = wa * a.y + wb * c0.y + wc * c1.y;
                if (y > maxY || y <= top)
                    continue;
                top = y;
                hit = true;
            }
            return hit;
        }

        /// <summary>
        /// 这一点周围半米见方的顶面都在同一个高度上——成片的平顶。只看紧邻四点不够：台缘云瓣
        /// 是个椭球，瓣顶附近 0.1 m 内也只差几毫米，某个瓣顶碰巧等于另一座台的顶高时会被当成假平顶。
        /// </summary>
        static bool IsFlatPatch(TopSurface surface, float x, float z, float ceiling, out float top)
        {
            if (!TryTop(surface, x, z, ceiling, out top))
                return false;
            foreach (float step in FlatPatchSteps)
            {
                if (!Level(surface, x + step, z, ceiling, top) || !Level(surface, x - step, z, ceiling, top)
                    || !Level(surface, x, z + step, ceiling, top) || !Level(surface, x, z - step, ceiling, top)
                    || !Level(surface, x + step, z + step, ceiling, top) || !Level(surface, x + step, z - step, ceiling, top)
                    || !Level(surface, x - step, z + step, ceiling, top) || !Level(surface, x - step, z - step, ceiling, top))
                    return false;
            }
            return true;
        }

        /// <summary>假平顶「成片平整」的检验步长（米）：近一圈 + 半米见方的对角线。</summary>
        static readonly float[] FlatPatchSteps = { EdgeProbeStep, 0.25f };

        static bool Level(TopSurface surface, float x, float z, float ceiling, float top)
        {
            return TryTop(surface, x, z, ceiling, out float near) && Mathf.Abs(near - top) <= ToleranceMeters;
        }

        static void NearestColumn(List<Column> columns, float x, float z, out Column nearest, out float distance)
        {
            nearest = null;
            float best = float.PositiveInfinity;
            float cell = LevelGeometry.SampleCellSize;
            for (int c = 0; c < columns.Count; c++)
            {
                Column column = columns[c];
                float dx = Mathf.Max(column.MinX - x, 0f, x - (column.MinX + cell));
                float dz = Mathf.Max(column.MinZ - z, 0f, z - (column.MinZ + cell));
                float d = dx * dx + dz * dz;
                if (d < best)
                {
                    best = d;
                    nearest = column;
                }
            }
            distance = Mathf.Sqrt(best);
        }
    }
}
