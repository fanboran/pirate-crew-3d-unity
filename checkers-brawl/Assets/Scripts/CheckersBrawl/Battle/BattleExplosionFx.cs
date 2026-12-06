using System.Collections.Generic;
using CheckersBrawl.Rendering.Pixelart;
using UnityEngine;

namespace CheckersBrawl.Battle
{
    /// <summary>
    /// 标准炸弹的**像素爆炸表现**（程序化网格，无贴图/粒子资产）。
    ///
    /// 【形态】白闪 + 黄橙冲击环 + 受重力的碎片 + 上浮暗烟，全部是面向相机的
    /// 1 艺术像素块；尺寸量化到 <see cref="PixelScaleContract.ArtPixelMeters"/> 的整数倍，
    /// 与场景颗粒一致。材质走 <c>CheckersBrawl/PostLineTransparent</c>（顶点色 + 透明、深度测试开），
    /// 由主相机的降采链统一像素化；不写深度、不进描边。
    ///
    /// 【生命周期】一次爆炸一个临时物体，粒子全部消亡后自毁；连锁爆炸各生成一份。
    /// 【入口】<c>BattleController.ResolveExplosion</c> 在算出世界半径后调用 <see cref="Spawn"/>。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BattleExplosionFx : MonoBehaviour
    {
        const int OverlayLayer = 31;

        struct Particle
        {
            public Vector3 Position;
            public Vector3 Velocity;
            public float Age;
            public float Life;
            public float Size;
            public float Growth;
            public Color32 Color;
            public bool Gravity;
        }

        readonly List<Particle> _particles = new List<Particle>(64);
        readonly List<Vector3> _vertices = new List<Vector3>(256);
        readonly List<Color32> _colors = new List<Color32>(256);
        readonly List<int> _triangles = new List<int>(384);

        Mesh _mesh;
        MeshRenderer _renderer;
        Material _material;
        Camera _camera;
        Bounds _bounds;
        bool _finished;

        /// <summary>在世界点生成一次爆炸表现；半径沿用伤害结算的世界半径。</summary>
        public static void Spawn(Vector3 worldCenter, float radiusWorld)
        {
            // 编辑态结算（无头测试）不产表现物体：没有 Update 驱动，也不该进场景。
            if (!Application.isPlaying)
                return;
            if (radiusWorld <= 0.01f)
                radiusWorld = 1f;

            var go = new GameObject("BattleExplosionFx");
            go.layer = OverlayLayer;
            go.AddComponent<BattleExplosionFx>().Initialize(worldCenter, radiusWorld);
        }

        void Initialize(Vector3 center, float radius)
        {
            _camera = Camera.main;
            _bounds = new Bounds(center, Vector3.one * (radius * 6f + 4f));

            _mesh = new Mesh { name = "BattleExplosionFx" };
            _mesh.MarkDynamic();
            var filter = gameObject.AddComponent<MeshFilter>();
            filter.sharedMesh = _mesh;
            _renderer = gameObject.AddComponent<MeshRenderer>();
            _renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _renderer.receiveShadows = false;

            _material = PixelartMaterialFactory.CreateTransparentUnlit(
                "ExplosionFx", Color.white, depthTest: true);
            if (_material == null)
            {
                _finished = true;
                Destroy(gameObject);
                return;
            }
            _renderer.sharedMaterial = _material;

            BuildFlash(center, radius);
            BuildRing(center, radius);
            BuildDebris(center, radius);
            BuildSmoke(center, radius);
        }

        void BuildFlash(Vector3 center, float radius)
        {
            _particles.Add(new Particle
            {
                Position = center,
                Velocity = Vector3.zero,
                Life = 0.09f,
                Size = radius * 1.5f,
                Growth = 0f,
                Color = new Color32(255, 255, 245, 255),
            });
        }

        void BuildRing(Vector3 center, float radius)
        {
            const int count = 22;
            for (int i = 0; i < count; i++)
            {
                float angle = i * (Mathf.PI * 2f / count) + Random.Range(-0.08f, 0.08f);
                var direction = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                float speed = radius * Random.Range(1.6f, 2.4f);
                _particles.Add(new Particle
                {
                    Position = center + direction * (radius * 0.18f),
                    Velocity = direction * speed + Vector3.up * Random.Range(0.3f, 1.2f),
                    Life = Random.Range(0.28f, 0.42f),
                    Size = radius * Random.Range(0.07f, 0.13f),
                    Growth = 0.8f,
                    Color = Random.value < 0.45f
                        ? new Color32(255, 244, 170, 255)
                        : new Color32(255, 150, 40, 255),
                });
            }
        }

        void BuildDebris(Vector3 center, float radius)
        {
            const int count = 12;
            for (int i = 0; i < count; i++)
            {
                float angle = Random.Range(0f, Mathf.PI * 2f);
                var direction = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                _particles.Add(new Particle
                {
                    Position = center + direction * (radius * 0.15f),
                    Velocity = direction * Random.Range(2.5f, 5f) + Vector3.up * Random.Range(4f, 7f),
                    Life = Random.Range(0.55f, 0.85f),
                    Size = radius * Random.Range(0.04f, 0.07f),
                    Growth = 0f,
                    Color = Random.value < 0.5f
                        ? new Color32(90, 55, 30, 255)
                        : new Color32(180, 80, 25, 255),
                    Gravity = true,
                });
            }
        }

        void BuildSmoke(Vector3 center, float radius)
        {
            const int count = 8;
            for (int i = 0; i < count; i++)
            {
                float angle = Random.Range(0f, Mathf.PI * 2f);
                var direction = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                _particles.Add(new Particle
                {
                    Position = center + direction * (radius * 0.2f),
                    Velocity = Vector3.up * Random.Range(0.6f, 1.6f) + direction * 0.4f,
                    Life = Random.Range(0.8f, 1.15f),
                    Size = radius * Random.Range(0.14f, 0.22f),
                    Growth = 1.6f,
                    Color = new Color32(38, 36, 34, 150),
                });
            }
        }

        void Update()
        {
            if (_finished)
                return;

            float delta = Time.deltaTime;
            bool anyAlive = false;
            for (int i = 0; i < _particles.Count; i++)
            {
                Particle p = _particles[i];
                p.Age += delta;
                if (p.Age >= p.Life)
                {
                    _particles[i] = p;
                    continue;
                }

                anyAlive = true;
                if (p.Gravity)
                    p.Velocity += StandardThrowRules.LaunchGravity * delta;
                p.Position += p.Velocity * delta;
                _particles[i] = p;
            }

            if (!anyAlive)
            {
                _finished = true;
                Destroy(gameObject);
                return;
            }

            RebuildMesh();
        }

        void RebuildMesh()
        {
            _vertices.Clear();
            _colors.Clear();
            _triangles.Clear();

            Vector3 right = _camera != null ? _camera.transform.right : Vector3.right;
            Vector3 up = _camera != null ? _camera.transform.up : Vector3.up;
            float pixel = PixelScaleContract.ArtPixelMeters;

            for (int i = 0; i < _particles.Count; i++)
            {
                Particle p = _particles[i];
                if (p.Age >= p.Life)
                    continue;

                float fade = 1f - p.Age / p.Life;
                float size = p.Size * (1f + p.Growth * p.Age);
                // 量化到整数艺术像素：爆炸块与场景颗粒同尺寸，不会出现 0.6 像素的毛边。
                size = Mathf.Max(1f, Mathf.Round(size / pixel)) * pixel;

                Color32 color = p.Color;
                color.a = (byte)Mathf.Clamp(Mathf.Round(p.Color.a * fade), 0f, 255f);

                Vector3 halfRight = right * (size * 0.5f);
                Vector3 halfUp = up * (size * 0.5f);
                int start = _vertices.Count;

                _vertices.Add(p.Position - halfRight - halfUp);
                _vertices.Add(p.Position + halfRight - halfUp);
                _vertices.Add(p.Position + halfRight + halfUp);
                _vertices.Add(p.Position - halfRight + halfUp);
                for (int c = 0; c < 4; c++)
                    _colors.Add(color);

                _triangles.Add(start);
                _triangles.Add(start + 1);
                _triangles.Add(start + 2);
                _triangles.Add(start);
                _triangles.Add(start + 2);
                _triangles.Add(start + 3);
            }

            _mesh.Clear();
            _mesh.SetVertices(_vertices);
            _mesh.SetColors(_colors);
            _mesh.SetTriangles(_triangles, 0);
            _mesh.bounds = _bounds;
        }

        void OnDestroy()
        {
            if (_mesh != null)
                Destroy(_mesh);
            if (_material != null)
                Destroy(_material);
        }
    }
}
