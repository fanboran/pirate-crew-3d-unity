using System.Collections.Generic;
using CheckersBrawl.Rendering.Pixelart;
using UnityEngine;
using UnityEngine.Rendering;

namespace CheckersBrawl.Visual
{
    /// <summary>
    /// 触地处的裂环、出局碎片。一个事件一张动态网格，不进碰撞、角色描边或全局随机序列。
    /// 环在地面，碎片朝镜头，离开棋子的中心后仍锚在实际触点。
    /// </summary>
    public sealed class PawnImpactFx : MonoBehaviour
    {
        enum Kind { Launch, Landing, Shatter, Splash, Void }
        const int OverlayLayer = 31;
        static readonly Color32 Paper = new Color32(255, 246, 197, 255);
        static readonly Color32 Ink = new Color32(41, 32, 51, 224);
        readonly List<Vector3> _vertices = new List<Vector3>(512);
        readonly List<Color32> _colors = new List<Color32>(512);
        readonly List<int> _indices = new List<int>(768);
        Mesh _mesh;
        Material _material;
        Camera _view;
        Kind _kind;
        float _age, _life, _radius;
        Color32 _accent, _tint;

        public static void PushOff(Vector3 root, int team) =>
            Build(Feet(root), team, Kind.Launch, .33f, .72f);

        public static void TouchDown(Vector3 root, int team, float speed) =>
            Build(Feet(root), team, Kind.Landing, .46f, .62f + .65f * Mathf.Clamp01(speed / 16f));

        public static void Break(Vector3 point, int team) =>
            Build(point, team, Kind.Shatter, .57f, 1.16f);

        public static void AtExit(Vector3 point, int team, int arena, bool over)
        {
            // 有液面的场地拍开水花或熔星；断路、坠云、出界处则留下断开的队色像素。
            bool splash = !over && (arena == 5 || arena == 8);
            var accent = arena switch
            {
                5 => new Color32(255, 105, 28, 255),
                6 => new Color32(167, 232, 253, 255),
                7 => new Color32(94, 255, 159, 255),
                8 => new Color32(87, 193, 228, 255),
                11 => new Color32(255, 201, 85, 255),
                _ => Paper
            };
            Build(point + Vector3.up * .14f, team, splash ? Kind.Splash : Kind.Void, .83f, 1.52f, accent);
        }

        static Vector3 Feet(Vector3 root) => root + Vector3.up * (.10f - CrewMeshLibrary.RootOriginAboveFeet);

        static void Build(Vector3 point, int team, Kind kind, float life, float radius, Color32 accent = default)
        {
            if (!Application.isPlaying) return;
            var go = new GameObject("棋子触点_" + kind) { layer = OverlayLayer };
            go.transform.position = point;
            var fx = go.AddComponent<PawnImpactFx>();
            fx._kind = kind;
            fx._life = life;
            fx._radius = radius;
            fx._tint = team == 0 ? new Color32(255, 83, 51, 255) : new Color32(69, 152, 255, 255);
            fx._accent = accent.a > 0 ? accent : fx._tint;
            fx._mesh = new Mesh { name = "PawnImpulse" };
            fx._mesh.MarkDynamic();
            go.AddComponent<MeshFilter>().sharedMesh = fx._mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            fx._material = PixelartMaterialFactory.CreateTransparentUnlit("PawnImpulse", Color.white, true);
            renderer.sharedMaterial = fx._material;
            fx._view = Camera.main;
            fx.Draw();
        }

        void LateUpdate()
        {
            _age += Time.deltaTime;
            if (_age >= _life) Destroy(gameObject);
            else Draw();
        }

        void Draw()
        {
            if (_view == null) _view = Camera.main;
            if (_view == null) return;
            var x = _view.transform.right;
            var y = _view.transform.up;
            _vertices.Clear();
            _colors.Clear();
            _indices.Clear();
            float t = _age / _life;
            float u = 1 - (1 - t) * (1 - t);
            bool onGround = _kind == Kind.Launch || _kind == Kind.Landing;
            if (_kind != Kind.Shatter)
            {
                // 脚下有重量的双线断环，起步更紧、落地更宽。
                float r = Mathf.Lerp(.24f, _radius, u);
                float width = Mathf.Lerp(.104f, .016f, u);
                Ring(r, width + .045f, t, Ink);
                Ring(r + .024f, width, t, onGround ? Paper : _accent);
                if (_kind == Kind.Splash || _kind == Kind.Landing)
                    Ring(r * .71f, width * .55f, t, Paper);
            }

            int count = onGround ? 10 : 20;
            for (int i = 0; i < count; i++)
            {
                float q = Mathf.Repeat(i * .618034f, 1f);
                float v = Mathf.Clamp01((t - q * .11f) / (.65f + .35f * q));
                if (v <= 0f || v >= 1f) continue;
                float a = i * 2.4f + .7f, dx = Mathf.Cos(a), dz = Mathf.Sin(a);
                float spread = _radius * (.67f + q * .46f);
                var p = new Vector3(dx, 0, dz) * (spread * (1f - (1f - v) * (1f - v)));
                float height = onGround ? .13f + q * .2f : .48f + q * 1.22f;
                p.y = height * (4f * v * (1f - v));
                if (_kind == Kind.Void) p.y = 1.28f * v - 2.14f * v * v + q * .3f;
                if (_kind == Kind.Shatter) p.y += v * .41f;
                if (_kind == Kind.Launch) p.y *= 1.67f;
                float pixel = (onGround ? .05f : .086f) * (1f - .67f * v) * (.75f + q * .67f);
                Color32 light = (i % 3) switch { 0 => Paper, 1 => _accent, _ => onGround ? Paper : _tint };
                float stretch = _kind == Kind.Splash ? 1.95f : 1f;
                var across = x * pixel;
                var vertical = y * (pixel * stretch);
                Chip(p - y * pixel * .32f, across * 1.24f, vertical * 1.24f, Ink);
                Chip(p, across, vertical, light);
                if (!onGround && i % 5 == 0 && v < .62f)
                {
                    Chip(p, across * 2.2f, vertical * .38f, Paper);
                    Chip(p, across * .38f, vertical * 2.2f, Paper);
                }
            }
            _mesh.Clear(false);
            _mesh.SetVertices(_vertices);
            _mesh.SetColors(_colors);
            _mesh.SetTriangles(_indices, 0);
        }

        void Ring(float radius, float width, float t, Color32 color)
        {
            color.a = (byte)(color.a * Mathf.Clamp01((1f - t) * 2.6f));
            const int count = 40;
            for (int i = 0; i < count; i++)
            {
                if (i % 10 == 0 || (t > .48f && i % 4 == 1)) continue;
                float a = i * 2f * Mathf.PI / count, b = (i + 1) * 2f * Mathf.PI / count;
                var start = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                var end = new Vector3(Mathf.Cos(b), 0, Mathf.Sin(b));
                Quad(start * radius, start * (radius + width), end * (radius + width), end * radius, color);
            }
        }

        void Chip(Vector3 center, Vector3 dx, Vector3 dy, Color32 color) =>
            Quad(center - dx - dy, center + dx - dy, center + dx + dy, center - dx + dy, color);

        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color32 color)
        {
            int i = _vertices.Count;
            _vertices.Add(a); _vertices.Add(b); _vertices.Add(c); _vertices.Add(d);
            for (int n = 0; n < 4; n++) _colors.Add(color);
            _indices.Add(i); _indices.Add(i + 1); _indices.Add(i + 2);
            _indices.Add(i); _indices.Add(i + 2); _indices.Add(i + 3);
        }

        void OnDestroy()
        {
            if (_mesh != null) Destroy(_mesh);
            if (_material != null) Destroy(_material);
        }
    }
}
