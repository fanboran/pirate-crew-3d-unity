using System.Collections.Generic;
using CheckersBrawl.Battle.Terrain;
using CheckersBrawl.Rendering;
using CheckersBrawl.Rendering.Pixelart;
using CheckersBrawl.Rendering.PostLine;
using UnityEngine;

namespace CheckersBrawl.Battle
{
    /// <summary>
    /// 像素风格多簇火球核爆 + 物理弹跳火星 + 贴地焦痕系统。
    ///
    /// 【双层管线分工】
    ///   1. <c>FireballCluster</c>（Default 层 + 父级 <see cref="OutlineGroup"/>）：使用
    ///      <see cref="RenderGlobals.ExplosionShaderName"/>，按 12fps 定格重构低模二十面体火球群与
    ///      贴地冲击环裙；整个爆炸簇共享单条 PostLine 外轮廓，并在消散期通过顶点色 A 触发
    ///      4x4 Bayer 像素网格裁剪溶解。
    ///   2. <c>SparksAndScorch</c>（OverlayLayer 31）：使用透明无描边覆盖层画物理弹跳火星、
    ///      尾迹、水面飞溅水花以及贴地焦痕点阵，避免火星产生杂乱的墨线。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BattleExplosionFx : MonoBehaviour
    {
        const int OverlayLayer = 31;
        const float FireballDuration = 0.95f;
        const float TotalDuration = 1.85f;
        const float StopMotionFps = 12f;

        struct PuffSeed
        {
            public Vector3 Dir;
            public float RadialMin;
            public float RadialMax;
            public float RiseHeight;
            public float BaseScale;
            public float Delay;
            public float Speed;
            public float HeatBias;
            public bool IsSkirt;
        }

        struct Spark
        {
            public Vector3 Position;
            public Vector3 Velocity;
            public float Age;
            public float Life;
            public float FlashTimer;
            public int Bounces;
            public bool Alive;
            public bool IsSplash;
        }

        struct ScorchMark
        {
            public Vector3 Position;
            public float Size;
            public Color32 BaseColor;
            public float FadeStart;
            public float Life;
        }

        static readonly Vector3[] s_IcoVerts;
        static readonly int[] s_IcoTris;

        static BattleExplosionFx()
        {
            float t = (1f + Mathf.Sqrt(5f)) * 0.5f;
            Vector3[] raw =
            {
                new Vector3(-1f,  t,  0f), new Vector3( 1f,  t,  0f), new Vector3(-1f, -t,  0f), new Vector3( 1f, -t,  0f),
                new Vector3( 0f, -1f,  t), new Vector3( 0f,  1f,  t), new Vector3( 0f, -1f, -t), new Vector3( 0f,  1f, -t),
                new Vector3( t,  0f, -1f), new Vector3( t,  0f,  1f), new Vector3(-t,  0f, -1f), new Vector3(-t,  0f,  1f),
            };
            s_IcoVerts = new Vector3[raw.Length];
            for (int i = 0; i < raw.Length; i++)
                s_IcoVerts[i] = raw[i].normalized;

            s_IcoTris = new[]
            {
                 0, 11,  5,   0,  5,  1,   0,  1,  7,   0,  7, 10,   0, 10, 11,
                 1,  5,  9,   5, 11,  4,  11, 10,  2,  10,  7,  6,   7,  1,  8,
                 3,  9,  4,   3,  4,  2,   3,  2,  6,   3,  6,  8,   3,  8,  9,
                 4,  9,  5,   2,  4, 11,   6,  2, 10,   8,  6,  7,   9,  8,  1,
            };
        }

        readonly List<PuffSeed> _puffs = new List<PuffSeed>(36);
        readonly List<Spark> _sparks = new List<Spark>(64);
        readonly List<ScorchMark> _scorch = new List<ScorchMark>(24);

        readonly List<Vector3> _fireVerts = new List<Vector3>(512);
        readonly List<Vector3> _fireNormals = new List<Vector3>(512);
        readonly List<Color> _fireColors = new List<Color>(512);
        readonly List<int> _fireTris = new List<int>(2048);

        readonly List<Vector3> _fxVerts = new List<Vector3>(512);
        readonly List<Color32> _fxColors = new List<Color32>(512);
        readonly List<int> _fxTris = new List<int>(768);

        Vector3 _center;
        float _radius;
        BattlePhysicsWorld _physicsWorld;
        Camera _camera;
        Bounds _bounds;

        GameObject _fireballGo;
        Mesh _fireballMesh;
        Material _fireballMaterial;
        bool _fireballAlive;
        bool _hasOutlineParticipation;
        int _lastClusterStep = -1;

        Mesh _fxMesh;
        Material _fxMaterial;

        float _age;
        bool _finished;

        /// <summary>在世界点生成一次爆炸表现；不含物理世界时贴地与火星弹跳回退到中心平面。</summary>
        public static void Spawn(Vector3 worldCenter, float radiusWorld)
        {
            Spawn(worldCenter, radiusWorld, null);
        }

        /// <summary>在世界点生成基于地形高度场与障碍物的物理像素核爆表现。</summary>
        public static void Spawn(Vector3 worldCenter, float radiusWorld, BattlePhysicsWorld physicsWorld)
        {
            if (!Application.isPlaying)
                return;
            if (radiusWorld <= 0.01f)
                radiusWorld = 1f;

            var go = new GameObject("BattleExplosionFx");
            go.AddComponent<OutlineGroup>();
            go.AddComponent<BattleExplosionFx>().Initialize(worldCenter, radiusWorld, physicsWorld);
        }

        void Initialize(Vector3 center, float radius, BattlePhysicsWorld physicsWorld)
        {
            _center = center;
            _radius = radius;
            _physicsWorld = physicsWorld;
            _camera = Camera.main;
            _bounds = new Bounds(center, Vector3.one * (radius * 7f + 6f));

            SetupFireballChild();
            SetupSparksAndScorchChild();

            BuildPuffSeeds();
            BuildInitialSparks();
            BuildScorchMarks();

            float centerSurfY = SampleSurfaceY(center.x, center.z, out bool centerWater, out _);
            if (centerWater || center.y <= WaterY() + 0.45f)
                EmitWaterSplash(new Vector3(center.x, Mathf.Max(WaterY(), centerSurfY), center.z), 14, radius * 2.4f);

            RebuildFireballMesh(0f);
            RebuildFxMesh();
        }

        void SetupFireballChild()
        {
            _fireballGo = new GameObject("FireballCluster");
            _fireballGo.transform.SetParent(transform, false);
            _fireballGo.layer = 0;

            _fireballMesh = new Mesh { name = "BattleExplosionFireball" };
            _fireballMesh.MarkDynamic();
            var mf = _fireballGo.AddComponent<MeshFilter>();
            mf.sharedMesh = _fireballMesh;

            var mr = _fireballGo.AddComponent<MeshRenderer>();
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;

            Shader shader = PixelartShaders.Load(RenderGlobals.ExplosionShaderName);
            if (shader != null)
            {
                _fireballMaterial = new Material(shader) { name = "BattleExplosionFireball" };
                _hasOutlineParticipation = true;
            }
            else
            {
                _fireballMaterial = PixelartMaterialFactory.CreateTransparentUnlit(
                    "BattleExplosionFireballFallback", Color.white, depthTest: true);
                _hasOutlineParticipation = false;
            }

            mr.sharedMaterial = _fireballMaterial;
            _fireballAlive = true;

            if (_hasOutlineParticipation)
                OutlineIdRegistry.Invalidate();
        }

        void SetupSparksAndScorchChild()
        {
            var fxGo = new GameObject("SparksAndScorch");
            fxGo.transform.SetParent(transform, false);
            fxGo.layer = OverlayLayer;

            _fxMesh = new Mesh { name = "BattleExplosionSparks" };
            _fxMesh.MarkDynamic();
            var mf = fxGo.AddComponent<MeshFilter>();
            mf.sharedMesh = _fxMesh;

            var mr = fxGo.AddComponent<MeshRenderer>();
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            _fxMaterial = PixelartMaterialFactory.CreateTransparentUnlit(
                "BattleExplosionSparks", Color.white, depthTest: true);
            mr.sharedMaterial = _fxMaterial;
        }

        void BuildPuffSeeds()
        {
            // 1) 主火球核心（贴近爆心）
            _puffs.Add(new PuffSeed
            {
                Dir = new Vector3(0f, 1f, 0f),
                RadialMin = 0f,
                RadialMax = 0.08f,
                RiseHeight = 0.28f,
                BaseScale = 0.62f,
                Delay = 0f,
                Speed = 1.05f,
                HeatBias = 0.22f,
                IsSkirt = false,
            });

            // 2) 蘑菇柱体（5 簇从下往上顶升）
            for (int i = 0; i < 5; i++)
            {
                float ang = (i / 5f) * Mathf.PI * 2f + Random.Range(-0.22f, 0.22f);
                _puffs.Add(new PuffSeed
                {
                    Dir = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)),
                    RadialMin = 0.05f,
                    RadialMax = Random.Range(0.24f, 0.40f),
                    RiseHeight = Random.Range(0.45f, 0.92f),
                    BaseScale = Random.Range(0.32f, 0.44f),
                    Delay = Random.Range(0.01f, 0.06f),
                    Speed = Random.Range(0.95f, 1.15f),
                    HeatBias = 0.08f,
                    IsSkirt = false,
                });
            }

            // 3) 蘑菇云冠（10 簇外翻冷烟与热核混排）
            for (int i = 0; i < 10; i++)
            {
                float ang = (i / 10f) * Mathf.PI * 2f + Random.Range(-0.18f, 0.18f);
                _puffs.Add(new PuffSeed
                {
                    Dir = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)),
                    RadialMin = 0.12f,
                    RadialMax = Random.Range(0.45f, 0.78f),
                    RiseHeight = Random.Range(0.75f, 1.25f),
                    BaseScale = Random.Range(0.28f, 0.46f),
                    Delay = Random.Range(0.03f, 0.11f),
                    Speed = Random.Range(0.88f, 1.12f),
                    HeatBias = Random.Range(-0.08f, 0.10f),
                    IsSkirt = false,
                });
            }

            // 4) 贴地冲击波裙边（18 簇沿半径外推并感知悬崖/高墙/水格）
            for (int i = 0; i < 18; i++)
            {
                float ang = (i / 18f) * Mathf.PI * 2f + Random.Range(-0.10f, 0.10f);
                _puffs.Add(new PuffSeed
                {
                    Dir = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)),
                    RadialMin = 0.22f,
                    RadialMax = Random.Range(1.00f, 1.24f),
                    RiseHeight = Random.Range(0.06f, 0.20f),
                    BaseScale = Random.Range(0.22f, 0.34f),
                    Delay = Random.Range(0.0f, 0.05f),
                    Speed = Random.Range(1.05f, 1.28f),
                    HeatBias = Random.Range(-0.14f, 0.02f),
                    IsSkirt = true,
                });
            }
        }

        void BuildInitialSparks()
        {
            const int sparkCount = 36;
            for (int i = 0; i < sparkCount; i++)
            {
                float yaw = (i / (float)sparkCount) * Mathf.PI * 2f + Random.Range(-0.18f, 0.18f);
                float pitch = Random.Range(0.22f, 1.16f);
                float cosP = Mathf.Cos(pitch);
                Vector3 dir = new Vector3(Mathf.Cos(yaw) * cosP, Mathf.Sin(pitch), Mathf.Sin(yaw) * cosP);
                float speed = _radius * Random.Range(4.8f, 9.6f);

                _sparks.Add(new Spark
                {
                    Position = _center + new Vector3(dir.x, 0f, dir.z) * 0.12f + Vector3.up * 0.18f,
                    Velocity = dir * speed,
                    Age = 0f,
                    Life = Random.Range(0.75f, 1.45f),
                    FlashTimer = 0.08f,
                    Bounces = 0,
                    Alive = true,
                    IsSplash = false,
                });
            }
        }

        void BuildScorchMarks()
        {
            float pixel = PixelScaleContract.ArtPixelMeters;
            float waterY = WaterY();
            for (int i = 0; i < 22; i++)
            {
                float ang = (i / 22f) * Mathf.PI * 2f + Random.Range(-0.2f, 0.2f);
                float dist = _radius * Mathf.Sqrt(Random.Range(0.04f, 0.85f));
                float wx = _center.x + Mathf.Cos(ang) * dist;
                float wz = _center.z + Mathf.Sin(ang) * dist;
                float surfY = SampleSurfaceY(wx, wz, out bool isWater, out bool isVoid);
                if (isWater || isVoid || surfY <= waterY + 0.02f)
                    continue;

                bool outerEmber = dist > _radius * 0.55f && (i % 3 == 0);
                _scorch.Add(new ScorchMark
                {
                    Position = new Vector3(wx, surfY + 0.04f, wz),
                    Size = pixel * (outerEmber ? 1f : (i % 2 == 0 ? 2f : 1f)),
                    BaseColor = outerEmber
                        ? new Color32(124, 48, 24, 210)
                        : new Color32(28, 24, 28, 220),
                    FadeStart = 0.85f + Random.Range(0f, 0.35f),
                    Life = TotalDuration - Random.Range(0.05f, 0.25f),
                });
            }
        }

        void Update()
        {
            if (_finished)
                return;

            float dt = Time.deltaTime;
            _age += dt;

            if (_fireballAlive)
            {
                if (_age >= FireballDuration)
                {
                    DestroyFireballCluster();
                }
                else
                {
                    int step = Mathf.FloorToInt(_age * StopMotionFps);
                    if (step != _lastClusterStep)
                    {
                        _lastClusterStep = step;
                        float steppedAge = step / StopMotionFps;
                        RebuildFireballMesh(steppedAge);
                    }
                }
            }

            bool anyFxAlive = StepSparks(dt);
            for (int i = 0; i < _scorch.Count; i++)
            {
                if (_age < _scorch[i].Life)
                {
                    anyFxAlive = true;
                    break;
                }
            }

            if (!_fireballAlive && !anyFxAlive)
            {
                _finished = true;
                Destroy(gameObject);
                return;
            }

            RebuildFxMesh();
        }

        void DestroyFireballCluster()
        {
            if (!_fireballAlive)
                return;

            _fireballAlive = false;
            if (_fireballGo != null)
            {
                Destroy(_fireballGo);
                _fireballGo = null;
            }

            if (_hasOutlineParticipation)
            {
                _hasOutlineParticipation = false;
                OutlineIdRegistry.Invalidate();
            }
        }

        bool StepSparks(float dt)
        {
            float gravityY = StandardThrowRules.LaunchGravity.y;
            float fallbackFloorY = _center.y;
            Vector3 halfExtents = Vector3.one * (PixelScaleContract.ArtPixelMeters * 0.5f);
            bool anyAlive = false;

            int count = _sparks.Count;
            for (int i = 0; i < count; i++)
            {
                Spark s = _sparks[i];
                if (!s.Alive)
                    continue;

                s.Age += dt;
                if (s.Age >= s.Life)
                {
                    s.Alive = false;
                    _sparks[i] = s;
                    continue;
                }

                if (s.FlashTimer > 0f)
                    s.FlashTimer = Mathf.Max(0f, s.FlashTimer - dt);

                anyAlive = true;

                if (!s.IsSplash && _physicsWorld != null)
                {
                    bool hitAnything = _physicsWorld.SimulateStep(
                        ref s.Position, ref s.Velocity, halfExtents, gravityY, dt,
                        -1, stopOnContact: false, friction: 0.55f, bounce: 0.52f,
                        out BallisticHit hit);

                    if (hitAnything)
                    {
                        if (hit.Kind == BallisticHitKind.Water)
                        {
                            s.Alive = false;
                            _sparks[i] = s;
                            EmitWaterSplash(hit.Point, 2, Mathf.Max(1.6f, _radius * 1.4f));
                            continue;
                        }

                        if (hit.Kind == BallisticHitKind.OutOfBounds)
                        {
                            s.Alive = false;
                            _sparks[i] = s;
                            continue;
                        }

                        s.Bounces++;
                        s.FlashTimer = 0.06f;
                        if (s.Bounces > 4)
                            s.Life = Mathf.Min(s.Life, s.Age + 0.14f);
                    }
                }
                else
                {
                    s.Velocity.y += gravityY * dt;
                    s.Position += s.Velocity * dt;
                    if (!s.IsSplash && s.Position.y <= fallbackFloorY && s.Velocity.y < 0f)
                    {
                        s.Position.y = fallbackFloorY;
                        s.Velocity.y = Mathf.Abs(s.Velocity.y) * 0.52f;
                        s.Velocity.x *= 0.72f;
                        s.Velocity.z *= 0.72f;
                        s.Bounces++;
                        s.FlashTimer = 0.06f;
                        if (s.Bounces > 4)
                            s.Life = Mathf.Min(s.Life, s.Age + 0.14f);
                    }
                    else if (s.IsSplash && s.Position.y < WaterY() - 0.5f)
                    {
                        s.Alive = false;
                    }
                }

                _sparks[i] = s;
            }

            return anyAlive || _sparks.Count > count;
        }

        void EmitWaterSplash(Vector3 pos, int dropletCount, float baseSpeed)
        {
            for (int i = 0; i < dropletCount; i++)
            {
                float yaw = Random.Range(0f, Mathf.PI * 2f);
                float hSpeed = baseSpeed * Random.Range(0.28f, 0.68f);
                float vSpeed = baseSpeed * Random.Range(0.75f, 1.35f);
                _sparks.Add(new Spark
                {
                    Position = pos + Vector3.up * 0.05f,
                    Velocity = new Vector3(Mathf.Cos(yaw) * hSpeed, vSpeed, Mathf.Sin(yaw) * hSpeed),
                    Age = 0f,
                    Life = Random.Range(0.32f, 0.58f),
                    FlashTimer = 0f,
                    Bounces = 0,
                    Alive = true,
                    IsSplash = true,
                });
            }
        }

        void RebuildFireballMesh(float steppedAge)
        {
            _fireVerts.Clear();
            _fireNormals.Clear();
            _fireColors.Clear();
            _fireTris.Clear();

            float waterY = WaterY();
            float flashBoost = Mathf.Clamp01(1f - steppedAge / 0.08f);

            for (int p = 0; p < _puffs.Count; p++)
            {
                PuffSeed seed = _puffs[p];
                float localAge = steppedAge - seed.Delay;
                if (localAge < 0f)
                    continue;

                float u = Mathf.Clamp01(localAge / Mathf.Max(0.15f, (FireballDuration - seed.Delay) / seed.Speed));
                if (u >= 1f)
                    continue;

                float expand = Mathf.Pow(u, 0.42f);
                float scaleEnvelope = u < 0.25f
                    ? Mathf.Lerp(0.45f, 1.0f, u / 0.25f)
                    : Mathf.Lerp(1.0f, 0.62f, (u - 0.25f) / 0.75f);
                float puffRadius = Mathf.Max(0.08f, _radius * seed.BaseScale * scaleEnvelope);

                float radial = _radius * Mathf.Lerp(seed.RadialMin, seed.RadialMax, expand);
                float wx = _center.x + seed.Dir.x * radial;
                float wz = _center.z + seed.Dir.z * radial;
                float wy;

                float surfY = SampleSurfaceY(wx, wz, out bool isWater, out bool isVoid);
                if (seed.IsSkirt)
                {
                    float dy = surfY - _center.y;
                    if (!isWater && !isVoid && dy > 0.65f)
                    {
                        // 遭遇陡壁/高台：沿壁面偏转上爬并轻微内收半径
                        float pull = 0.82f;
                        wx = _center.x + seed.Dir.x * radial * pull;
                        wz = _center.z + seed.Dir.z * radial * pull;
                        wy = Mathf.Min(_center.y + (dy - 0.65f) * 0.65f + puffRadius * 0.45f, surfY + puffRadius * 0.25f);
                    }
                    else if (isWater || isVoid || dy < -1.15f)
                    {
                        // 悬空/落水：下卷贴合低处并压向水面
                        float drop = Mathf.Min(1.35f, Mathf.Abs(dy) * 0.45f);
                        wy = Mathf.Max(waterY + puffRadius * 0.15f, _center.y - drop + puffRadius * 0.2f);
                    }
                    else
                    {
                        wy = surfY + puffRadius * (0.32f + seed.RiseHeight * expand * 0.5f);
                    }
                }
                else
                {
                    float baseY = !isWater && !isVoid
                        ? Mathf.Max(_center.y, surfY - 0.1f)
                        : _center.y;
                    wy = baseY + _radius * seed.RiseHeight * expand;
                }

                float dissolve = u < 0.45f
                    ? 1f
                    : Mathf.Clamp01(1f - (u - 0.45f) / (seed.IsSkirt ? 0.48f : 0.55f));
                if (dissolve <= 0.01f)
                    continue;

                float heat = Mathf.Clamp01((1f - u * 0.84f) + seed.HeatBias - (seed.IsSkirt ? u * 0.16f : 0f));
                Color vCol = new Color(heat, flashBoost, 0f, dissolve);
                Vector3 centerPos = new Vector3(wx, wy, wz);

                int vertOffset = _fireVerts.Count;
                for (int v = 0; v < s_IcoVerts.Length; v++)
                {
                    Vector3 n = s_IcoVerts[v];
                    float facetJitter = 1f + 0.12f * Mathf.Sin(v * 2.17f + p * 1.31f + expand * 3.0f);
                    _fireVerts.Add(centerPos + n * (puffRadius * facetJitter));
                    _fireNormals.Add(n);
                    _fireColors.Add(vCol);
                }

                for (int ti = 0; ti < s_IcoTris.Length; ti++)
                    _fireTris.Add(vertOffset + s_IcoTris[ti]);
            }

            _fireballMesh.Clear();
            if (_fireVerts.Count > 0)
            {
                _fireballMesh.SetVertices(_fireVerts);
                _fireballMesh.SetNormals(_fireNormals);
                _fireballMesh.SetColors(_fireColors);
                _fireballMesh.SetTriangles(_fireTris, 0);
            }
            _fireballMesh.bounds = _bounds;
        }

        void RebuildFxMesh()
        {
            _fxVerts.Clear();
            _fxColors.Clear();
            _fxTris.Clear();

            Vector3 camRight = _camera != null ? _camera.transform.right : Vector3.right;
            Vector3 camUp = _camera != null ? _camera.transform.up : Vector3.up;
            float pixel = PixelScaleContract.ArtPixelMeters;

            // 1) 贴地焦痕（水平面四边形）
            for (int i = 0; i < _scorch.Count; i++)
            {
                ScorchMark m = _scorch[i];
                if (_age >= m.Life)
                    continue;

                float alpha = 1f;
                if (_age > m.FadeStart)
                    alpha = 1f - Mathf.Clamp01((_age - m.FadeStart) / Mathf.Max(0.05f, m.Life - m.FadeStart));

                Color32 c = m.BaseColor;
                c.a = (byte)Mathf.Clamp(Mathf.RoundToInt(c.a * alpha), 0, 255);
                EmitQuad(m.Position, Vector3.right, Vector3.forward, m.Size, c);
            }

            // 2) 物理弹跳火星 + 2 段尾迹 / 水面水花
            for (int i = 0; i < _sparks.Count; i++)
            {
                Spark s = _sparks[i];
                if (!s.Alive)
                    continue;

                float t = Mathf.Clamp01(s.Age / s.Life);
                if (s.IsSplash)
                {
                    byte a = (byte)Mathf.Clamp(Mathf.RoundToInt((1f - t) * 235f), 0, 255);
                    Color32 col = t < 0.4f
                        ? new Color32(236, 248, 255, a)
                        : new Color32(138, 214, 255, a);
                    EmitQuad(s.Position, camRight, camUp, pixel * (t < 0.35f ? 2f : 1f), col);
                    continue;
                }

                Color32 headColor;
                if (s.FlashTimer > 0f)
                    headColor = new Color32(255, 252, 224, 255);
                else if (t < 0.35f)
                    headColor = new Color32(255, 226, 102, 255);
                else if (t < 0.72f)
                    headColor = new Color32(255, 118, 24, 240);
                else
                    headColor = new Color32(178, 42, 24, (byte)Mathf.Clamp(Mathf.RoundToInt((1f - t) / 0.28f * 230f), 0, 255));

                float headSize = pixel * (t < 0.30f ? 2f : 1f);
                EmitQuad(s.Position, camRight, camUp, headSize, headColor);

                float speedSq = s.Velocity.sqrMagnitude;
                if (speedSq > 0.25f)
                {
                    Vector3 backDir = -s.Velocity.normalized;
                    float segLen = Mathf.Max(pixel, Mathf.Min(pixel * 4f, Mathf.Sqrt(speedSq) * 0.016f));
                    EmitQuad(
                        s.Position + backDir * segLen,
                        camRight, camUp, pixel,
                        new Color32(255, 110, 24, (byte)(headColor.a * 0.75f)));
                    EmitQuad(
                        s.Position + backDir * (segLen * 2.1f),
                        camRight, camUp, pixel,
                        new Color32(160, 44, 20, (byte)(headColor.a * 0.45f)));
                }
            }

            _fxMesh.Clear();
            if (_fxVerts.Count > 0)
            {
                _fxMesh.SetVertices(_fxVerts);
                _fxMesh.SetColors(_fxColors);
                _fxMesh.SetTriangles(_fxTris, 0);
            }
            _fxMesh.bounds = _bounds;
        }

        void EmitQuad(Vector3 pos, Vector3 axisA, Vector3 axisB, float size, Color32 color)
        {
            float half = size * 0.5f;
            Vector3 ha = axisA * half;
            Vector3 hb = axisB * half;
            int start = _fxVerts.Count;

            _fxVerts.Add(pos - ha - hb);
            _fxVerts.Add(pos + ha - hb);
            _fxVerts.Add(pos + ha + hb);
            _fxVerts.Add(pos - ha + hb);
            for (int i = 0; i < 4; i++)
                _fxColors.Add(color);

            _fxTris.Add(start);
            _fxTris.Add(start + 1);
            _fxTris.Add(start + 2);
            _fxTris.Add(start);
            _fxTris.Add(start + 2);
            _fxTris.Add(start + 3);
        }

        float WaterY()
        {
            return _physicsWorld != null ? _physicsWorld.WaterWorldY : LevelGeometry.WaterSurfaceY;
        }

        float SampleSurfaceY(float wx, float wz, out bool isWater, out bool isVoid)
        {
            isWater = false;
            isVoid = false;
            if (_physicsWorld == null || _physicsWorld.Terrain == null)
                return _center.y;

            float surf = _physicsWorld.Terrain.SurfaceWorldYAtWorld(wx, wz);
            if (surf <= HeightfieldGrid.WaterVoidY + 0.05f)
            {
                isWater = true;
                isVoid = true;
                return WaterY();
            }
            if (surf <= WaterY() + 0.02f)
                isWater = true;
            return surf;
        }

        void OnDestroy()
        {
            if (_hasOutlineParticipation)
            {
                _hasOutlineParticipation = false;
                OutlineIdRegistry.Invalidate();
            }
            if (_fireballMesh != null)
                Destroy(_fireballMesh);
            if (_fireballMaterial != null)
                Destroy(_fireballMaterial);
            if (_fxMesh != null)
                Destroy(_fxMesh);
            if (_fxMaterial != null)
                Destroy(_fxMaterial);
        }
    }
}
