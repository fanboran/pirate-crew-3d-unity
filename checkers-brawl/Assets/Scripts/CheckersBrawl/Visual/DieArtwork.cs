using System.Collections.Generic;
using CheckersBrawl.Rendering.Pixelart;
using CheckersBrawl.Roguelike;
using UnityEngine;

namespace CheckersBrawl.Visual
{
    /// <summary>骰子表面同时用于 PostLine 场景网格和像素图标。资源由当前战斗持有。</summary>
    public sealed class DieArtwork
    {
        readonly List<Vector3> _points = new List<Vector3>();
        readonly List<int>[] _indices = { new List<int>(), new List<int>(), new List<int>() };
        readonly Color32[] _palette;
        readonly Dictionary<int, Sprite> _sprites = new Dictionary<int, Sprite>();
        Quaternion _iconView = Quaternion.Euler(-26, 36, 0);
        Mesh _mesh;
        Material[] _materials;

        // Static type icons are HUD assets, not extra 3D dice or rolling frames.
        static readonly Dictionary<DieKind, Sprite> StaticIcons = new Dictionary<DieKind, Sprite>();

        public static bool Supports(DieKind kind) => kind == DieKind.D6 || kind == DieKind.D20;

        internal static Sprite StaticTypeIcon(DieKind kind)
        {
            if (StaticIcons.TryGetValue(kind, out var loaded) && loaded != null) return loaded;
            string resource = kind switch
            {
                DieKind.D4 => "UI/die_d4",
                DieKind.D8 => "UI/die_d8",
                DieKind.D10 => "UI/die_d10",
                DieKind.D12 => "UI/die_d12",
                DieKind.Percentile => "UI/die_percentile",
                _ => null,
            };
            if (resource == null) return null;
            var icon = Resources.Load<Sprite>(resource);
            if (icon != null) StaticIcons[kind] = icon;
            return icon;
        }

        public DieArtwork(DieKind kind)
        {
            if (!Supports(kind)) throw new System.ArgumentOutOfRangeException(nameof(kind));
            bool cube = kind == DieKind.D6;
            _palette = new[]
            {
                new Color32(31, 32, 49, 255),
                cube ? new Color32(255, 228, 172, 255) : new Color32(78, 222, 208, 255),
                cube ? new Color32(185, 53, 53, 255) : new Color32(243, 211, 121, 255)
            };
            if (cube)
            {
                var axes = new[] { Vector3.right, Vector3.up, Vector3.forward };
                for (int i = 0; i < 3; i++)
                {
                    Square(axes[i], axes[(i + 1) % 3], i + 1);
                    Square(-axes[i], axes[(i + 1) % 3], 6 - i);
                }
            }
            else Icosahedron();
        }

        void Triangle(int color, Vector3 a, Vector3 b, Vector3 c)
        {
            int start = _points.Count;
            _points.Add(a);
            _points.Add(b);
            _points.Add(c);
            var indices = _indices[color];
            indices.Add(start);
            indices.Add(start + 1);
            indices.Add(start + 2);
        }

        void Quad(int color, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            Triangle(color, a, b, c);
            Triangle(color, a, c, d);
        }

        void Square(Vector3 normal, Vector3 right, int number)
        {
            Vector3 up = Vector3.Cross(normal, right);
            Vector3 center = normal * 0.34f;
            void Patch(int color, Vector3 origin, float size)
            {
                Vector3 u = right * size, v = up * size;
                Quad(color, origin - u - v, origin + u - v, origin + u + v, origin - u + v);
            }
            Patch(0, center, 0.34f);
            Patch(1, center + normal * 0.006f, 0.31f);
            void Pip(int x, int y) => Patch(number == 1 ? 2 : 0,
                center + normal * 0.012f + (x * right + y * up) * 0.18f, number == 1 ? 0.09f : 0.053f);
            if (number % 2 == 1) Pip(0, 0);
            if (number >= 2) { Pip(-1, -1); Pip(1, 1); }
            if (number >= 4) { Pip(1, -1); Pip(-1, 1); }
            if (number == 6) { Pip(-1, 0); Pip(1, 0); }
        }

        void Icosahedron()
        {
            // 两圈错开半格的五边形与南北两极构成正二十面体。
            const float radius = 0.48f;
            float h = radius / Mathf.Sqrt(5f);
            Vector3 Ring(int i, int side)
            {
                float a = (2 * i + (side < 0 ? 1 : 0)) * Mathf.PI / 5f;
                return new Vector3(2 * h * Mathf.Cos(a), side * h, 2 * h * Mathf.Sin(a));
            }
            void Face(Vector3 a, Vector3 b, Vector3 c)
            {
                var center = (a + b + c) / 3f;
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), center) < 0) (b, c) = (c, b);
                Triangle(0, a, b, c);
                Vector3 Inset(Vector3 vertex) => Vector3.Lerp(vertex, center, 0.19f) + center * 0.018f;
                Triangle(1, Inset(a), Inset(b), Inset(c));
                Vector3 tip = Inset(a) + center * 0.015f;
                Triangle(2, tip, Vector3.Lerp(tip, Inset(b), 0.32f), Vector3.Lerp(tip, Inset(c), 0.32f));
            }
            var front = (Ring(0, 1) + Ring(1, 1) + Ring(0, -1)).normalized;
            _iconView = Quaternion.Inverse(Quaternion.LookRotation(-front, -Ring(0, -1)));
            for (int i = 0; i < 5; i++)
            {
                var a = Ring(i, 1);
                var b = Ring(i + 1, 1);
                var c = Ring(i, -1);
                var d = Ring(i + 1, -1);
                Face(Vector3.up * radius, a, b);
                Face(Vector3.down * radius, c, d);
                Face(a, b, c);
                Face(c, d, b);
            }
        }

        public Transform Attach(Transform parent)
        {
            if (_mesh == null)
            {
                _mesh = new Mesh { name = "Die", subMeshCount = _indices.Length };
                _mesh.SetVertices(_points);
                _materials = new Material[_indices.Length];
                for (int i = 0; i < _indices.Length; i++)
                {
                    _mesh.SetTriangles(_indices[i], i);
                    _materials[i] = PixelartMaterialFactory.Create("Die" + i, _palette[i]);
                }
                _mesh.RecalculateNormals();
                _mesh.RecalculateBounds();
            }
            var visual = new GameObject("Die");
            visual.transform.SetParent(parent, false);
            visual.AddComponent<MeshFilter>().sharedMesh = _mesh;
            visual.AddComponent<MeshRenderer>().sharedMaterials = _materials;
            return visual.transform;
        }

        // 正交投影到像素中心，深度缓冲决定面与刻印的遮挡关系。
        public Sprite Icon(int frame)
        {
            if (_sprites.TryGetValue(frame, out var sprite)) return sprite;
            const int size = 20;
            var pixels = new Color32[size * size];
            var depth = new float[pixels.Length];
            var rot = _iconView * Quaternion.AngleAxis(45 * frame, new Vector3(2, 3, 1));
            var light = new Vector3(-0.5f, 0.8f, -0.45f).normalized;
            Vector3 Project(int index) => rot * _points[index] * 17f + new Vector3(10, 10, 12);
            for (int color = 0; color < _indices.Length; color++)
            {
                var ids = _indices[color];
                for (int j = 0; j < ids.Count; j += 3)
                {
                    Vector3 a = Project(ids[j]), u = Project(ids[j + 1]) - a, v = Project(ids[j + 2]) - a;
                    Vector3 n = Vector3.Cross(u, v);
                    if (n.z >= -0.0001f) continue;
                    float shade = color == 0 ? 1 : Mathf.Clamp(0.7f + 0.53f * Vector3.Dot(n.normalized, light), 0.5f, 1.16f);
                    Color tint = (Color)_palette[color] * shade;
                    tint.a = 1;
                    for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        float dx = x + 0.5f - a.x, dy = y + 0.5f - a.y;
                        float s = (dx * v.y - dy * v.x) / n.z;
                        float t = (dy * u.x - dx * u.y) / n.z;
                        if (s < 0 || t < 0 || s + t > 1.0001f) continue;
                        float z = a.z + s * u.z + t * v.z;
                        int index = y * size + x;
                        if (depth[index] > 0 && z >= depth[index]) continue;
                        depth[index] = z;
                        pixels[index] = tint;
                    }
                }
            }
            for (int i = size + 1; i < depth.Length - size - 1; i++)
                if (depth[i] == 0 && (depth[i-1] > 0 || depth[i+1] > 0 || depth[i-size] > 0 || depth[i+size] > 0))
                    pixels[i] = _palette[0];
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
                { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            sprite = Sprite.Create(texture, new Rect(0, 0, size, size), Vector2.one * 0.5f, 1, 0, SpriteMeshType.FullRect);
            _sprites.Add(frame, sprite);
            return sprite;
        }

        public void Release()
        {
            foreach (var sprite in _sprites.Values)
            {
                Object.Destroy(sprite.texture);
                Object.Destroy(sprite);
            }
            if (_materials != null)
                foreach (var material in _materials) Object.Destroy(material);
            if (_mesh != null) Object.Destroy(_mesh);
        }
    }
}
