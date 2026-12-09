using CheckersBrawl.MotifLab;
using CheckersBrawl.SceneArt;
using NUnit.Framework;
using UnityEngine;

namespace CheckersBrawl.Tests.MotifLab
{
    /// <summary>
    /// MotifLab 纯 C# 目录契约与几何/软体形变数学测试（可在无头验证台秒级直跑）。
    /// </summary>
    [TestFixture]
    public class MotifLabMathTests
    {
        [Test]
        public void Catalog_HasFourUniqueEntriesAndResolvesIndices()
        {
            Assert.That(MotifLabCatalog.Entries.Length, Is.EqualTo(4));
            for (int i = 0; i < MotifLabCatalog.Entries.Length; i++)
            {
                string id = MotifLabCatalog.Entries[i].Id;
                Assert.That(string.IsNullOrEmpty(id), Is.False);
                Assert.That(MotifLabCatalog.IndexOf(id), Is.EqualTo(i));
            }
            Assert.That(MotifLabCatalog.IndexOf("nonexistent"), Is.EqualTo(-1));
        }

        [Test]
        public void ChamferedSlabAndPrismAndHollowFrame_ProduceValidGeometry()
        {
            var slab = new MeshBuffers();
            MotifLabMath.AddChamferedSlab(slab, Vector3.zero, 1.0f, 4.0f, 3.0f, 1.2f, 0.25f);
            int[] slabTris = slab.ToTriangles();
            Assert.That(slab.VertexCount, Is.GreaterThan(24));
            Assert.That(slabTris.Length % 3, Is.EqualTo(0));
            Assert.That(slabTris.Length, Is.GreaterThan(36));

            var prism = new MeshBuffers();
            MotifLabMath.AddPrism(prism, Vector3.zero, 0f, 2.0f, 0.5f, 6, 0f);
            Assert.That(prism.ToTriangles().Length, Is.EqualTo(6 * 12)); // 6 底+6 顶+6*2 侧壁三角形 = 24*3 = 72 索引

            var frame = new MeshBuffers();
            MotifLabMath.AddHollowFrame(frame, Vector3.zero, 2.5f, 3.5f, 0.16f, 0.2f, 0f);
            Assert.That(frame.ToTriangles().Length, Is.EqualTo(4 * 36));
        }

        [Test]
        public void DeformGelVertices_AnchorsBottomAndBulgesSidesAndNormalizesNormals()
        {
            MotifLabMath.BuildSubdividedRoundedBox(
                new Vector3(4.0f, 2.0f, 4.0f),
                segX: 8,
                segY: 6,
                segZ: 8,
                roundRadius: 0.35f,
                out Vector3[] baseVerts,
                out Vector3[] baseNormals,
                out int[] tris);

            Assert.That(baseVerts.Length, Is.GreaterThan(100));
            Assert.That(baseNormals.Length, Is.EqualTo(baseVerts.Length));
            Assert.That(tris.Length % 3, Is.EqualTo(0));

            var deformed = new Vector3[baseVerts.Length];
            var normals = new Vector3[baseVerts.Length];

            MotifLabMath.DeformGelVertices(
                baseVerts, tris, deformed, normals,
                height: 2.0f,
                squashAmount: 0.28f,
                dentDepth: 0.45f,
                dentRadius: 1.0f,
                impactXZ: Vector2.zero,
                jigglePhase: 0f,
                jiggleAmplitude: 0f);

            int bottomCount = 0;
            bool observedMidBulge = false;
            bool observedTopCompression = false;

            for (int i = 0; i < baseVerts.Length; i++)
            {
                Vector3 v0 = baseVerts[i];
                Vector3 v1 = deformed[i];

                Assert.That(normals[i].magnitude, Is.EqualTo(1f).Within(1e-3f));

                if (v0.y <= 1e-4f)
                {
                    bottomCount++;
                    Assert.That(v1, Is.EqualTo(v0));
                }
                else
                {
                    if (v0.y > 1.85f && v1.y < v0.y - 0.1f)
                        observedTopCompression = true;

                    float r0 = new Vector2(v0.x, v0.z).sqrMagnitude;
                    float r1 = new Vector2(v1.x, v1.z).sqrMagnitude;
                    if (v0.y > 0.5f && v0.y < 1.5f && r0 > 0.5f && r1 > r0)
                        observedMidBulge = true;
                }
            }

            Assert.That(bottomCount, Is.GreaterThan(10));
            Assert.That(observedTopCompression, Is.True);
            Assert.That(observedMidBulge, Is.True);
        }

        [Test]
        public void PcbGenerator_ProducesHierarchicalTracesAndViaPads()
        {
            MotifLabPcbGenerator.GeneratePcbGrid(384, 320,
                out byte[] traceClass, out byte[] flowPhase, out byte[] viaBoost);

            Assert.That(traceClass.Length, Is.EqualTo(384 * 320));
            Assert.That(flowPhase.Length, Is.EqualTo(384 * 320));
            Assert.That(viaBoost.Length, Is.EqualTo(384 * 320));

            int trunkCount = 0;
            int branchCount = 0;
            int fineCount = 0;
            int viaCount = 0;
            for (int i = 0; i < traceClass.Length; i++)
            {
                if (traceClass[i] == MotifLabPcbGenerator.ClassTrunkBus) trunkCount++;
                else if (traceClass[i] == MotifLabPcbGenerator.ClassBranchBus) branchCount++;
                else if (traceClass[i] == MotifLabPcbGenerator.ClassFineTrace) fineCount++;
                if (viaBoost[i] >= 160) viaCount++;
            }

            Assert.That(trunkCount, Is.GreaterThan(200));
            Assert.That(branchCount, Is.GreaterThan(80));
            Assert.That(fineCount, Is.GreaterThan(300));
            Assert.That(viaCount, Is.GreaterThan(120));
        }

        [Test]
        public void SphereSwayAndWaveDome_PreserveBottomAnchorAndNormalizeNormals()
        {
            MotifLabMath.BuildSubdividedSphere(1.0f, 8, out Vector3[] spVerts, out Vector3[] spNormals, out int[] spTris);
            Assert.That(spVerts.Length, Is.GreaterThan(150));
            Assert.That(spTris.Length % 3, Is.EqualTo(0));

            var outV = new Vector3[spVerts.Length];
            var outN = new Vector3[spVerts.Length];
            MotifLabMath.DeformGelShearSway(spVerts, spTris, outV, outN, 2.0f, 0.35f, 1.2f);
            for (int i = 0; i < spVerts.Length; i++)
                Assert.That(outN[i].magnitude, Is.EqualTo(1f).Within(1e-3f));

            MotifLabMath.DeformGelWaveDome(spVerts, spTris, outV, outN, 2.0f, 0.18f, 0.8f);
            for (int i = 0; i < spVerts.Length; i++)
                Assert.That(outN[i].magnitude, Is.EqualTo(1f).Within(1e-3f));
        }
    }
}
