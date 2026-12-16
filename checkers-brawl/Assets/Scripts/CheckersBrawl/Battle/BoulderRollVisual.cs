using System.Collections.Generic;
using CheckersBrawl.Rendering.Pixelart;
using UnityEngine;

namespace CheckersBrawl.Battle
{
    /// <summary>棋丸：不规则砂岩轮廓与一道露在外面的浅色岩层。显示子树不进碰撞。</summary>
    internal sealed class BoulderRollVisual : MonoBehaviour
    {
        Mesh _mesh;
        Material[] _materials;
        float _radius;
        float _ageOut = -1f;
        Vector3 _baseScale;
        Vector3 _displayStep;

        internal static BoulderRollVisual Attach(Transform projectile, float radius)
        {
            var materials = new[]
            {
                PixelartMaterialFactory.Create("PixelartBoulderSandstone", new Color(.48f, .37f, .29f)),
                PixelartMaterialFactory.Create("PixelartBoulderVein", new Color(.73f, .59f, .38f)),
                PixelartMaterialFactory.Create("PixelartBoulderOxide", new Color(.33f, .26f, .23f)),
            };
            if (materials[0] == null || materials[1] == null || materials[2] == null)
            {
                foreach (Material material in materials)
                    if (material != null) Destroy(material);
                return null;
            }

            int layer = projectile.gameObject.layer;
            uint renderGroup = 1u;
            foreach (Renderer old in projectile.GetComponentsInChildren<Renderer>(true))
            {
                if (!old.enabled) continue;
                layer = old.gameObject.layer;
                renderGroup = old.renderingLayerMask;
                old.enabled = false;
            }
            GameObject art = new GameObject("Boulder_RollingStone");
            art.layer = layer;
            art.transform.SetParent(projectile, false);
            Transform pivot = art.transform;
            Vector3 inherited = projectile.lossyScale;
            pivot.localScale = new Vector3(
                radius / Mathf.Max(.001f, Mathf.Abs(inherited.x)),
                radius / Mathf.Max(.001f, Mathf.Abs(inherited.y)),
                radius / Mathf.Max(.001f, Mathf.Abs(inherited.z)));
            var view = art.AddComponent<BoulderRollVisual>();
            view._radius = radius;
            view._baseScale = pivot.localScale;
            view._materials = materials;
            view._mesh = MakeStone();
            art.AddComponent<MeshFilter>().sharedMesh = view._mesh;
            var renderer = art.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = materials;
            renderer.renderingLayerMask = renderGroup;
            return view;
        }

        internal void Advance(Vector3 displacement) => _displayStep += displacement;

        internal bool StepRetreat(float dt)
        {
            _ageOut = Mathf.Max(0f, _ageOut) + dt;
            float left = 1f - Mathf.Clamp01(_ageOut / .24f);
            transform.localScale = _baseScale * (left * left);
            return left > 0f;
        }

        void LateUpdate()
        {
            Vector3 along = new Vector3(_displayStep.x, 0f, _displayStep.z);
            _displayStep = Vector3.zero;
            if (along.sqrMagnitude <= .0000001f) return;
            Vector3 axis = Vector3.Cross(Vector3.up, along).normalized;
            transform.rotation = Quaternion.AngleAxis(along.magnitude / _radius * Mathf.Rad2Deg, axis)
                * transform.rotation;
        }

        void OnDestroy()
        {
            if (_mesh != null) Destroy(_mesh);
            if (_materials == null) return;
            foreach (Material material in _materials)
                if (material != null) Destroy(material);
        }

        static Mesh MakeStone()
        {
            const int rings = 13, sides = 20;
            var vertices = new List<Vector3>((rings - 1) * sides + 2) { new Vector3(.02f, .91f, -.05f) };
            for (int ring = 1; ring < rings; ring++)
            {
                for (int side = 0; side < sides; side++)
                {
                    float phi = side * (2f * Mathf.PI / sides) + .11f * Mathf.Sin(ring * 1.9f);
                    float theta = ring * (Mathf.PI / rings) + .052f * Mathf.Sin(phi * 3f + ring * .39f);
                    float r = .92f + .043f * Mathf.Sin(phi * 3f + theta * 2f)
                        + .033f * Mathf.Cos(phi * 5f - theta * 3f);
                    // A rounded stone rather than a perfect orb. Flatten poles, not the jagged lamination.
                    vertices.Add(new Vector3(Mathf.Sin(theta) * Mathf.Cos(phi) * r,
                        Mathf.Cos(theta) * r * .965f, Mathf.Sin(theta) * Mathf.Sin(phi) * r));
                }
            }
            int last = vertices.Count;
            vertices.Add(new Vector3(-.035f, -.91f, .04f));
            var faces = new[] { new List<int>(), new List<int>(), new List<int>() };
            for (int s = 0; s < sides; s++)
            {
                int t = (s + 1) % sides;
                Add(faces[0], 0, 1 + t, 1 + s);
                for (int ring = 0; ring < rings - 2; ring++)
                {
                    int a = 1 + ring * sides + s;
                    int b = 1 + ring * sides + t;
                    int band = (int)(5.5f + 1.5f * Mathf.Sin(s * (2f * Mathf.PI / sides) + .45f));
                    List<int> front = faces[ring == band ? 1 : (ring == band + 1 || (ring > 8 && s >= 6 && s < 12) ? 2 : 0)];
                    Add(front, a, b, a + sides);
                    Add(front, b, b + sides, a + sides);
                }
                Add(faces[2], last, last - sides + s, last - sides + t);
            }
            var mesh = new Mesh { name = "Boulder_WindWornLayeredStone" };
            mesh.SetVertices(vertices);
            mesh.subMeshCount = 3;
            for (int i = 0; i < faces.Length; i++) mesh.SetTriangles(faces[i], i);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        static void Add(List<int> list, int a, int b, int c)
        {
            list.Add(a);
            list.Add(b);
            list.Add(c);
        }
    }
}
