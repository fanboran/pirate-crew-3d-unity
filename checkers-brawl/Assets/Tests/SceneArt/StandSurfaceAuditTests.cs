using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using CheckersBrawl.Battle;
using CheckersBrawl.Data.Levels;
using CheckersBrawl.Rendering.Pixelart;
using CheckersBrawl.SceneArt;
using CheckersBrawl.SceneArtBake;
using UnityEngine;
using Report = CheckersBrawl.SceneArtBake.StandSurfaceAudit.Report;
using CellFinding = CheckersBrawl.SceneArtBake.StandSurfaceAudit.CellFinding;

namespace CheckersBrawl.SceneArt.Tests
{
    /// <summary>
    /// 站面巡检的回归：云端漫步的**逻辑高度场**与 **CloudWalk 套件网格顶面**逐格对齐，
    /// 以及巡检规则本身在合成网格上的判定（该红的红、不该红的不红）。
    ///
    /// 【为什么要读盘上的资产】台面由 Blender 脚本生成、经 FBX 进 prefab——逻辑格一改而网格
    /// 没跟着重出，画面上就是脚悬空 / 陷进云面，且不报错。本测试把「数据与网格的漂移」变成当场红；
    /// 修法一律是重出 FBX / 重烘 prefab 或重跑关卡脚本，不是改阈值。
    ///
    /// 【阈值】脚底外伸 = 1×1 碰撞箱的半对角线；容差夹在「雨水洼设计高 +0.020」与「一个艺术像素」
    /// 之间（理由写在 <see cref="StandSurfaceAudit.ToleranceMeters"/>）。
    ///
    /// 【哪些只在 Unity 里跑】规则判定走纯 C# 入口（三角形汤直接进来），无头验证台也真跑；
    /// 读盘上的套件网格、以及验证「读网格 + 摆位」这条真路径的用例要建 Mesh / 读原生数据，
    /// 只在 EditMode 跑。
    /// </summary>
    [TestFixture]
    public class StandSurfaceAuditTests
    {
        const string CloudWalk = "cloud_walk";

        [Test]
        public void Thresholds_FootReachIsBoxHalfDiagonal_ToleranceSitsBetweenPuddleAndArtPixel()
        {
            Assert.That(StandSurfaceAudit.FootReach, Is.EqualTo(Mathf.Sqrt(0.5f)).Within(1e-5f),
                "脚底外伸 = 1×1 碰撞箱斜着站的半对角线 √2 / 2。");
            Assert.That(StandSurfaceAudit.ToleranceMeters, Is.GreaterThanOrEqualTo(0.020f),
                "容差不能低于雨水洼的水面设计高，否则台面上的水洼自己就报红。");
            Assert.That(StandSurfaceAudit.ToleranceMeters, Is.LessThan(PixelScaleContract.ArtPixelMeters),
                "容差必须小于一个艺术像素：再大玩家就画得出脚底的缝。");
            Assert.That(StandSurfaceAudit.EdgeAllowance, Is.GreaterThanOrEqualTo(0.22f),
                "台缘缓圆的宽度上限要盖住最大的那座台（鼓瓣带基准宽 0.232 × 0.94 m）。");
            Assert.That(StandSurfaceAudit.EdgeSlack, Is.LessThan(StandSurfaceAudit.EdgeAllowance),
                "台面内接多边形的削进量必须小于台缘缓圆宽度，否则外廓边缘会被当成假平顶。");
        }

        [Test]
        public void BlenderStandSurfaceModule_LocksTheSameConstants()
        {
            // 台面由 Blender 侧按一套常数建、Unity 侧按同一套常数巡检：两边各改各的，巡检就是
            // 对着一把变了尺寸的尺子判。这里把 Python 模块里的字面量钉到 C# 常量上。
            string path = FindRepoFile(Here(), "tools/blender/scene/cloudsea/stand_surface.py");
            string text = File.ReadAllText(path);
            var invariant = System.Globalization.CultureInfo.InvariantCulture;
            Assert.That(text, Does.Contain("FOOT_REACH = math.sqrt(0.5)"), path);
            Assert.That(text, Does.Contain("TOP_TOLERANCE = " + StandSurfaceAudit.ToleranceMeters.ToString("0.000", invariant)), path);
            Assert.That(text, Does.Contain("OUTLINE_SAGITTA = " + StandSurfaceAudit.EdgeSlack.ToString("0.00", invariant)), path);
            Assert.That(text, Does.Contain("UNIT_HEIGHT = " + CameraFraming.UnitVisualHeight.ToString("0.0000", invariant)), path);
        }

        /// <summary>本源文件的磁盘路径（调用处所在的文件）。</summary>
        static string Here([System.Runtime.CompilerServices.CallerFilePath] string path = "")
        {
            return path;
        }

        /// <summary>从源文件路径（拿不到时从程序集位置）往上找仓库根，再取仓库相对路径的文件。</summary>
        static string FindRepoFile(string start, string relativePath)
        {
            foreach (string origin in new[] { start, System.AppContext.BaseDirectory })
            {
                if (string.IsNullOrEmpty(origin))
                    continue;
                for (string current = Path.GetFullPath(origin); !string.IsNullOrEmpty(current); current = Path.GetDirectoryName(current))
                {
                    if (!Directory.Exists(Path.Combine(current, "checkers-brawl", "Assets")))
                        continue;
                    string candidate = Path.Combine(current, relativePath);
                    if (File.Exists(candidate))
                        return candidate;
                    break;
                }
            }
            Assert.Fail("仓库里找不到 " + relativePath);
            return null;
        }

        [Test]
        public void StandSurfaces_OnlyCloudPlatformsAreStandSurface()
        {
            Assert.That(StandSurfaceAudit.IsStandSurface(CloudWalk, CloudSeaPath.PlatformsObjectName), Is.True);
            Assert.That(StandSurfaceAudit.IsStandSurface(CloudWalk, CloudSeaPath.WaterfallObjectName), Is.False,
                "云瀑的唇口压在台缘上，但不是站面。");
            Assert.That(StandSurfaceAudit.IsStandSurface(CloudWalk, CloudSeaPath.SeaSurfaceObjectName), Is.False);
            Assert.That(StandSurfaceAudit.AuditsKit("gem_map"), Is.False,
                "展示场的高度本来就是对着网格采的，不做这项比对。");
        }

        [Test]
        public void CloudWalk_TopSurfaceMatchesLogicHeightField()
        {
#if UNITY_EDITOR
            LevelSceneKitCatalog kits = LoadKits();
            LevelSceneKitData kit = FindKit(kits, CloudWalk);
            LevelAssetPayload level = FindLevel(CloudWalk);
            StandSurfaceAudit.Report report = StandSurfaceAudit.Run(level,
                pieceId => kits.TryFindPiece(kit.levelNumber, pieceId, out GameObject prefab) ? prefab : null,
                kit.suiteKey);
            string detail = string.Join("\n", StandSurfaceAudit.Describe(report));

            Assert.That(report.SolidCells, Is.GreaterThan(0), detail);
            Assert.That(report.Problems, Is.Empty, detail);
            Assert.That(report.FailingCells, Is.Zero, detail);
            Assert.That(report.FlatOnlySamples, Is.Zero, detail);
            Assert.That(report.Passed, Is.True, detail);
#else
            Assert.Ignore("读套件网格要走原生接口，EditMode 为权威判定环境");
#endif
        }

        // ------------------------------------------------------------------
        // 合成用例：规则本身的判定（纯 C# 入口，无头验证台也真跑）
        // ------------------------------------------------------------------

        [Test]
        public void TopCoveringCellsPlusFootReach_Passes()
        {
            Report report = Audit(SingleCellLevel(), FootprintTop(TopY));

            Assert.That(report.SolidCells, Is.EqualTo(1));
            Assert.That(report.Passed, Is.True, "台面恰好盖住实心格 ⊕ 脚底外伸，且只盖到它为止：\n" + Text(report));
        }

        [Test]
        public void TopNarrowerThanFootReach_FeetOverhangIntoNothing()
        {
            // 台面比格大一点、但没盖满脚底可达区：可达区的外缘探出到了台面之外 0.1 m（远超内接线），没面。
            Report report = Audit(SingleCellLevel(), Top(Origin - new Vector2(0.5f, 0.5f), 3.2f, StandSurfaceAudit.FootReach, TopY));

            Assert.That(report.FailingCells, Is.EqualTo(1));
            Assert.That(report.Cells, Has.Some.Matches<CellFinding>(cell => cell.HasNoTop));
            Assert.That(report.Passed, Is.False);
        }

        [Test]
        public void TopSinkingBelowLogicHeight_FeetFloat()
        {
            Report report = Audit(SingleCellLevel(), FootprintTop(TopY - 0.1f));

            Assert.That(report.FailingCells, Is.EqualTo(1));
            Assert.That(report.Cells.Select(cell => cell.WorstDrop), Is.All.EqualTo(-0.1f).Within(1e-3f));
            Assert.That(report.Passed, Is.False);
        }

        [Test]
        public void TopWiderThanFootReach_LooksStandableButIsNot()
        {
            // 台面比脚底可达区再大一圈：站在格上没问题，多出来那一圈是假平顶。
            Report report = Audit(SingleCellLevel(),
                Top(Origin - new Vector2(1.5f, 1.5f), 5f, StandSurfaceAudit.FootReach, TopY));

            Assert.That(report.FailingCells, Is.Zero, "站在格上没问题——问题是台面多出来一圈。");
            Assert.That(report.FlatOnlySamples, Is.GreaterThan(0), "离实心格超过脚底外伸却还平着的地方要报假平顶。");
            Assert.That(report.Passed, Is.False);
        }

        [Test]
        public void BumpInsideFootReach_FeetSinkIn()
        {
            var kit = new Soup();
            kit.Add(FootprintTop(TopY));
            kit.Add(Box(new Vector3(9f, TopY, 7f), 0.4f, 0.3f));
            Report report = Audit(SingleCellLevel(), kit);

            Assert.That(report.FailingCells, Is.EqualTo(1));
            Assert.That(report.Cells.Select(cell => cell.WorstRise), Is.All.EqualTo(0.3f).Within(1e-3f));
            Assert.That(report.Passed, Is.False);
        }

        [Test]
        public void BumpInsideTolerance_IsNotARise()
        {
            var kit = new Soup();
            kit.Add(FootprintTop(TopY));
            kit.Add(Box(new Vector3(9f, TopY, 7f), 0.4f, 0.015f));
            Report report = Audit(SingleCellLevel(), kit);

            Assert.That(report.Passed, Is.True, "雨水洼那一线的高度差在容差内：\n" + Text(report));
        }

        [Test]
        public void OverhangAboveUnitHead_IsNotAnObstacle()
        {
            var kit = new Soup();
            kit.Add(FootprintTop(TopY));
            kit.Add(Box(new Vector3(9f, TopY + CameraFraming.UnitVisualHeight + 0.3f, 7f), 1.5f, 0.5f));
            Report report = Audit(SingleCellLevel(), kit);

            Assert.That(report.Passed, Is.True, "头顶以上的邻台悬挑不挨着单位：\n" + Text(report));
        }

        [Test]
        public void RoundedLobeApex_IsNotAFlatTop()
        {
            // 一颗球顶（半径 1.5）在离实心格 2 m 外、顶恰好等于台面顶高：顶上 0.1 m 内只降 1.7 cm，
            // 紧邻四点同高——但半米处降了 4 cm，不是成片的平顶。
            const float radius = 1.5f, ring = 0.5f;
            var kit = new Soup();
            kit.Add(FootprintTop(TopY));
            Vector3 centre = new Vector3(9f, TopY - radius, 7f + 2.8f);
            Vector3 apex = centre + Vector3.up * radius;
            float ringY = centre.y + Mathf.Sqrt(radius * radius - ring * ring);
            for (int k = 0; k < 16; k++)
            {
                float a0 = k * Mathf.PI / 8f, a1 = (k + 1) * Mathf.PI / 8f;
                kit.Add(apex, new Vector3(centre.x + Mathf.Cos(a0) * ring, ringY, centre.z + Mathf.Sin(a0) * ring),
                    new Vector3(centre.x + Mathf.Cos(a1) * ring, ringY, centre.z + Mathf.Sin(a1) * ring));
            }
            Report report = Audit(SingleCellLevel(), kit);

            Assert.That(report.FlatOnlySamples, Is.Zero, "球顶不是假平顶：" + Text(report));
            Assert.That(report.Passed, Is.True, Text(report));
        }

        [Test]
        public void BrokenLevel_IsReportedNotThrown()
        {
            Report missing = StandSurfaceAudit.RunSoup(SingleCellLevel(), new List<Vector3>(), new List<int>());
            Assert.That(missing.Passed, Is.False);
            Assert.That(missing.Problems, Has.Some.Contains("没有站面网格"));

            var bad = SingleCellLevel();
            TerrainIsland island = bad.terrain.islands[0];
            island.outline = new List<float> { 1f };
            bad.terrain.islands[0] = island;
            Report malformed = StandSurfaceAudit.RunSoup(bad, new List<Vector3>(), new List<int>());
            Assert.That(malformed.Passed, Is.False);
            Assert.That(malformed.Problems, Has.Some.Contains("不自洽"));
        }

        // ------------------------------------------------------------------
        // 真路径：读网格 + 按摆位摆到位（只在 Unity 里跑）
        // ------------------------------------------------------------------

        [Test]
        public void PlacedPieceWithOffsetAndYaw_IsAuditedInWorldSpace()
        {
#if UNITY_EDITOR
            // 单格岛在 (8..10, 6..8)；套件本地系以自己的台面为原点，摆到 (10, 1, 20) 再转 180°
            // （绕 Y 转 180°：本地 (x, z) → 世界 (−x, −z)），台心要落到世界 (9, 7)。
            LevelAssetPayload level = SingleCellLevel();
            // 结构体：先取出改完再写回（列表索引器的返回值不能直接赋值）。
            BakedPieceEntry piece = level.bakedPieces[0];
            piece.x = 10f;
            piece.y = 1f;
            piece.z = 20f;
            piece.yawDeg = 180f;
            level.bakedPieces[0] = piece;
            float r = StandSurfaceAudit.FootReach;
            Vector2 localCentre = new Vector2(1f, 13f);
            Soup kit = Top(localCentre - new Vector2(1f + r, 1f + r), 2f + 2f * r, r, TopY - 1f);

            GameObject go = kit.ToGameObject(CloudSeaPath.PlatformsObjectName);
            try
            {
                Report report = StandSurfaceAudit.Run(level, _ => go, CloudWalk);
                Assert.That(report.Problems, Is.Empty, Text(report));
                Assert.That(report.Passed, Is.True, Text(report));
            }
            finally
            {
                foreach (MeshFilter filter in go.GetComponentsInChildren<MeshFilter>())
                {
                    if (filter.sharedMesh != null)
                        Object.DestroyImmediate(filter.sharedMesh);
                }
                Object.DestroyImmediate(go);
            }
#else
            Assert.Ignore("读网格要走原生接口，EditMode 为权威判定环境");
#endif
        }

        // ------------------------------------------------------------------
        // 材料
        // ------------------------------------------------------------------

        static readonly Vector2 Origin = new Vector2(8f, 6f);
        const float TopY = 2f;

        static Report Audit(LevelAssetPayload level, Soup kit)
        {
            return StandSurfaceAudit.RunSoup(level, kit.Corners, kit.Triangles);
        }

        static string Text(Report report)
        {
            return string.Join("\n", StandSurfaceAudit.Describe(report));
        }

        /// <summary>一张只有一个实心格 (8..10, 6..8)、顶高 2 的关卡，一件摆在原点的套件。</summary>
        static LevelAssetPayload SingleCellLevel()
        {
            float x = Origin.x, z = Origin.y;
            return new LevelAssetPayload
            {
                schema = LevelAssetSchema.Version,
                levelNumber = 99,
                assetName = "stand_probe",
                displayName = "stand_probe",
                sizeX = 40f,
                sizeZ = 40f,
                waterWorldY = LevelGeometry.WaterSurfaceY,
                terrain = new TerrainShape
                {
                    blockWorldHeight = LevelGeometry.BlockWorldHeight,
                    islands = new List<TerrainIsland>
                    {
                        new TerrainIsland { topY = TopY, outline = new List<float> { x, z, x + 2f, z, x + 2f, z + 2f, x, z + 2f } },
                    },
                },
                bakedPieces = new List<BakedPieceEntry>
                {
                    new BakedPieceEntry { pieceId = 1, instanceName = "probe", x = 0f, y = 0f, z = 0f, yawDeg = 0f },
                },
            };
        }

        /// <summary>恰好盖住单格岛脚底可达区的台面：方格外扩一个脚底外伸，四角以格角为圆心收圆。</summary>
        static Soup FootprintTop(float y)
        {
            float r = StandSurfaceAudit.FootReach;
            return Top(Origin - new Vector2(r, r), 2f + 2f * r, r, y);
        }

        /// <summary>以 min 为左下角的正方形台面（四角用半径 corner 的圆弧收圆），全在高度 y；只给了上表面。</summary>
        static Soup Top(Vector2 min, float side, float corner, float y)
        {
            corner = Mathf.Min(corner, side * 0.5f);
            var kit = new Soup();
            var ring = new List<Vector3>();
            var arcs = new[]
            {
                new Vector3(min.x + side - corner, min.y + corner, -90f),
                new Vector3(min.x + side - corner, min.y + side - corner, 0f),
                new Vector3(min.x + corner, min.y + side - corner, 90f),
                new Vector3(min.x + corner, min.y + corner, 180f),
            };
            for (int c = 0; c < 4; c++)
            {
                for (int s = 0; s <= 6; s++)
                {
                    float angle = (arcs[c].z + 90f * s / 6f) * Mathf.Deg2Rad;
                    ring.Add(new Vector3(arcs[c].x + Mathf.Cos(angle) * corner, y, arcs[c].y + Mathf.Sin(angle) * corner));
                }
            }
            Vector3 centre = new Vector3(min.x + side * 0.5f, y, min.y + side * 0.5f);
            for (int i = 0; i < ring.Count; i++)
                kit.Add(new[] { centre, ring[(i + 1) % ring.Count], ring[i] });
            return kit;
        }

        /// <summary>一个方盒（底面中心 baseCentre、边长 size、高 height），六个面都给。</summary>
        static Soup Box(Vector3 baseCentre, float size, float height)
        {
            float h = size * 0.5f;
            Vector3 p = baseCentre;
            Vector3[] v =
            {
                p + new Vector3(-h, 0f, -h), p + new Vector3(h, 0f, -h), p + new Vector3(h, 0f, h), p + new Vector3(-h, 0f, h),
                p + new Vector3(-h, height, -h), p + new Vector3(h, height, -h), p + new Vector3(h, height, h), p + new Vector3(-h, height, h),
            };
            var kit = new Soup();
            kit.Add(v[4], v[5], v[6]); kit.Add(v[4], v[6], v[7]);      // 顶
            kit.Add(v[0], v[2], v[1]); kit.Add(v[0], v[3], v[2]);      // 底
            kit.Add(v[0], v[1], v[5]); kit.Add(v[0], v[5], v[4]);
            kit.Add(v[1], v[2], v[6]); kit.Add(v[1], v[6], v[5]);
            kit.Add(v[2], v[3], v[7]); kit.Add(v[2], v[7], v[6]);
            kit.Add(v[3], v[0], v[4]); kit.Add(v[3], v[4], v[7]);
            return kit;
        }

#if UNITY_EDITOR
        static LevelSceneKitCatalog LoadKits()
        {
            LevelSceneKitCatalog kits = UnityEditor.AssetDatabase.LoadAssetAtPath<LevelSceneKitCatalog>(
                LevelSceneKitCatalog.AssetPath);
            Assert.That(kits, Is.Not.Null, "缺套件清单 " + LevelSceneKitCatalog.AssetPath);
            return kits;
        }

        static LevelSceneKitData FindKit(LevelSceneKitCatalog kits, string suiteKey)
        {
            LevelSceneKitData kit = kits.DataSet().FirstOrDefault(k => k.suiteKey == suiteKey);
            Assert.That(kit, Is.Not.Null, "套件清单里没有 " + suiteKey);
            return kit;
        }

        static LevelAssetPayload FindLevel(string assetName)
        {
            const string catalogPath = "Assets/Data/Levels/Resources/LevelCatalog.asset";
            LevelCatalog catalog = UnityEditor.AssetDatabase.LoadAssetAtPath<LevelCatalog>(catalogPath);
            Assert.That(catalog, Is.Not.Null, "缺关卡清单 " + catalogPath);
            foreach (LevelDefinition level in catalog.Levels)
            {
                if (level != null && level.Data.assetName == assetName)
                    return level.Data;
            }
            Assert.Fail("关卡清单里没有 " + assetName);
            return null;
        }
#endif

        /// <summary>一叠三角形（世界 / 本地系顶点 + 下标）：既能直接当汤送进纯 C# 入口，也能变成临时套件物体。</summary>
        sealed class Soup
        {
            public readonly List<Vector3> Corners = new List<Vector3>();
            public readonly List<int> Triangles = new List<int>();

            public void Add(Soup other)
            {
                int baseIndex = Corners.Count;
                Corners.AddRange(other.Corners);
                foreach (int index in other.Triangles)
                    Triangles.Add(baseIndex + index);
            }

            public void Add(params Vector3[] triangle)
            {
                Triangles.Add(Corners.Count);
                Triangles.Add(Corners.Count + 1);
                Triangles.Add(Corners.Count + 2);
                Corners.AddRange(triangle);
            }

            /// <summary>临时套件物体：一层名为 meshName 的 MeshFilter（网格与物体用完由调用方销毁，不落盘）。</summary>
            public GameObject ToGameObject(string meshName)
            {
                var root = new GameObject("stand_probe_kit");
                root.hideFlags = HideFlags.HideAndDontSave;
                var mesh = new Mesh { name = "stand_probe" };
                mesh.SetVertices(Corners);
                mesh.SetTriangles(Triangles, 0);
                mesh.RecalculateBounds();
                var node = new GameObject(meshName);
                node.transform.SetParent(root.transform, false);
                node.AddComponent<MeshFilter>().sharedMesh = mesh;
                return root;
            }
        }
    }
}
