using System.Collections;
using System.Collections.Generic;
using System.Linq;
using CheckersBrawl.Battle;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace CheckersBrawl.Tests
{
    public sealed class SupplyCapsuleArtTests
    {
        [UnityTest]
        public IEnumerator SevenArenaLooks_AreOpaqueGroundedAndKeepTheClosedFootprint()
        {
            var ids = new[] { 1, 5, 6, 7, 8, 9, 11 };
            var views = new List<SupplyBeaconView>();
            try
            {
                for (int i = 0; i < ids.Length; i++)
                    views.Add(SupplyBeaconView.Spawn(new Vector3(i * 5f, 0f, 0f), ids[i]));
                yield return new WaitForSeconds(SupplyBeaconView.DescentSeconds + .35f);
                var safe = new Bounds[ids.Length];
                for (int i = 0; i < ids.Length; i++)
                {
                    var view = views[i];
                    var mesh = VisibleShell(view, i, ids[i], "Seal");
                    safe[i] = mesh.bounds;
                    Vector3 origin = view.transform.position;
                    Vector3 half = SupplyCrateBody.HalfExtentsForLevel(ids[i]);
                    // Unity 将本地 AABB 再转成世界 AABB，会高估旋转后的细弧轮廓。
                    // 原生这里查导入尺寸；各关实际 yaw 的逐点界线由 Blender 真源验证。
                    var local = mesh.GetComponent<MeshFilter>().sharedMesh.bounds;
                    Assert.That(RadiusAt(local, Vector3.zero, true), Is.LessThanOrEqualTo(half.x + .025f));
                    Assert.That(RadiusAt(local, Vector3.zero, false), Is.LessThanOrEqualTo(half.z + .025f));
                    Assert.That(safe[i].min.y - origin.y, Is.InRange(-.025f, .035f), "闭壳底须贴地");
                    Assert.That(safe[i].size.y, Is.LessThanOrEqualTo(half.y * 2f + .025f));
                    Assert.That(view.GetComponentsInChildren<Collider>(true), Is.Empty, "视觉体不用附加碰撞或触发");
                    Assert.That(view.GetComponentsInChildren<Rigidbody>(true), Is.Empty);
                    view.Reveal();
                }

                yield return new WaitForSeconds(.31f);
                for (int i = 0; i < ids.Length; i++)
                {
                    var view = views[i];
                    var mesh = VisibleShell(view, i, ids[i], "Release");
                    Vector3 origin = view.transform.position;
                    Assert.That(RadiusAt(mesh.bounds, origin, true),
                        Is.LessThanOrEqualTo(RadiusAt(safe[i], origin, true) + .015f));
                    Assert.That(RadiusAt(mesh.bounds, origin, false),
                        Is.LessThanOrEqualTo(RadiusAt(safe[i], origin, false) + .015f));
                    Debug.Log($"[SealedSupply] L{ids[i]} {mesh.GetComponent<MeshFilter>().sharedMesh.name}, closed {safe[i].size:F2}, open {mesh.bounds.size:F2}");
                }

                yield return new WaitForSeconds(.50f);
                Assert.That(views.All(v => v == null), Is.True, "演出随同既有时钟结束而非留下额外壳件");
            }
            finally
            {
                foreach (var v in views) if (v != null) Object.Destroy(v.gameObject);
            }
        }

        static MeshRenderer VisibleShell(SupplyBeaconView view, int index, int level, string pose)
        {
            string family = level == 6 ? "Rime" : level == 7 || level == 9 ? "Turbine" : "Lacquer";
            var mesh = view.GetComponentsInChildren<MeshRenderer>(false).SingleOrDefault(r =>
                r.GetComponent<MeshFilter>()?.sharedMesh != null &&
                r.GetComponent<MeshFilter>().sharedMesh.name.StartsWith("Supply" + family + pose));
            Assert.NotNull(mesh, $"L{level} (#{index}) 须从生产资源加载真实 {family}{pose} 网格");
            Assert.That(mesh.sharedMaterials.Length, Is.InRange(3, 8));
            Assert.That(mesh.sharedMaterials.All(m => m != null && m.name.StartsWith("GP_") &&
                m.shader != null && m.shader.name.Contains("PostLine")), Is.True,
                "每个实际 FBX 插槽必须接原生像素材质");
            return mesh;
        }

        static float RadiusAt(Bounds b, Vector3 origin, bool x) => x
            ? Mathf.Max(Mathf.Abs(b.min.x - origin.x), Mathf.Abs(b.max.x - origin.x))
            : Mathf.Max(Mathf.Abs(b.min.z - origin.z), Mathf.Abs(b.max.z - origin.z));
    }
}
