using System.Collections.Generic;
using UnityEngine;

namespace CheckersBrawl.SceneArt
{
    /// <summary>
    /// 巨宝石金币岛「流动变密度金币碎宝海」GPU Instancing 渲染器：
    /// 用 2~3 次 <see cref="Graphics.DrawMeshInstanced"/> 取代数千个零散 MeshRenderer / Rigidbody，
    /// 在 <c>y ≈ baseY + [0, 1.2m]</c> 与半透明水面同高交织；双频噪声波控制局部密度与缩放呼吸，
    /// 稀疏区自然露出水波下方的海底与宝石彩色焦散。
    ///
    /// 同时内置 40 枚轻量瞬时弹飞金币槽（<see cref="TriggerSplashAt"/>），炸弹命中金币海时
    /// 仅激活少量瞬时抛体演出，零常驻 PhysX 刚体。
    /// </summary>
    [ExecuteAlways]
    public sealed class CoinSeaInstanced : MonoBehaviour
    {
        const int BatchMax = 1023;
        const int SplashPoolSize = 40;

        [Header("网格与材质")]
        [SerializeField] Mesh coinMesh;
        [SerializeField] Material coinMaterial;
        [SerializeField] Mesh gemMesh;
        [SerializeField] Material gemMaterial;

        [Header("分布与流动参数")]
        [SerializeField] float baseY = 0.25f;
        [SerializeField] float innerRadius = 6.5f;
        [SerializeField] float outerRadius = 25.5f;
        [SerializeField] int coinCount = 1500;
        [SerializeField] int gemCount = 200;
        [SerializeField] float waveAmplitude = 0.55f;
        [SerializeField] float waveSpeed = 0.85f;
        [SerializeField] float flowSpeed = 0.45f;

        struct InstanceSeed
        {
            public float Radius;
            public float Angle;
            public float Phase;
            public float Scale;
            public float Tilt;
            public float SpinSpeed;
        }

        struct SplashCoin
        {
            public bool Active;
            public Vector3 Position;
            public Vector3 Velocity;
            public float Age;
            public float Lifetime;
            public float Spin;
        }

        InstanceSeed[] _coinSeeds;
        InstanceSeed[] _gemSeeds;
        readonly List<Matrix4x4[]> _coinBatches = new List<Matrix4x4[]>();
        readonly List<Matrix4x4[]> _gemBatches = new List<Matrix4x4[]>();
        readonly SplashCoin[] _splashPool = new SplashCoin[SplashPoolSize];
        readonly Matrix4x4[] _splashMatrices = new Matrix4x4[SplashPoolSize];
        bool _initialized;

        public void Configure(
            Mesh coin, Material coinMat, Mesh gem, Material gemMat,
            float seaBaseY = 0.25f, float minRadius = 6.5f, float maxRadius = 25.5f,
            int coins = 1500, int gems = 200)
        {
            coinMesh = coin;
            coinMaterial = coinMat;
            gemMesh = gem;
            gemMaterial = gemMat;
            baseY = seaBaseY;
            innerRadius = minRadius;
            outerRadius = maxRadius;
            coinCount = Mathf.Clamp(coins, 64, 3000);
            gemCount = Mathf.Clamp(gems, 0, 600);
            _initialized = false;
            EnsureInitialized();
        }

        /// <summary>在指定世界位置激起一簇金币弹飞演出（无常驻刚体，最多 40 枚循环复用）。</summary>
        public void TriggerSplashAt(Vector3 worldPos, float radius = 4f, int burstCount = 18)
        {
            int spawned = 0;
            for (int i = 0; i < SplashPoolSize && spawned < burstCount; i++)
            {
                if (_splashPool[i].Active)
                    continue;
                float a = (i * 2.399963f) + Time.time * 3.7f;
                float speedH = Mathf.Lerp(2.2f, 6.5f, Hash01(i * 19.3f + Time.time));
                float speedY = Mathf.Lerp(6.0f, 11.5f, Hash01(i * 31.7f + Time.time));
                _splashPool[i] = new SplashCoin
                {
                    Active = true,
                    Position = worldPos + new Vector3(Mathf.Cos(a) * 0.4f, 0.2f, Mathf.Sin(a) * 0.4f),
                    Velocity = new Vector3(Mathf.Cos(a) * speedH, speedY, Mathf.Sin(a) * speedH),
                    Age = 0f,
                    Lifetime = Mathf.Lerp(0.85f, 1.45f, Hash01(i * 7.1f)),
                    Spin = Mathf.Lerp(220f, 540f, Hash01(i * 13.7f)),
                };
                spawned++;
            }
        }

        void OnEnable()
        {
            EnsureInitialized();
        }

        void EnsureInitialized()
        {
            if (_initialized && _coinSeeds != null && _coinSeeds.Length == coinCount)
                return;

            _coinSeeds = BuildSeeds(coinCount, salt: 11.3f, scaleMin: 0.36f, scaleMax: 0.50f);
            _gemSeeds = BuildSeeds(gemCount, salt: 73.9f, scaleMin: 0.24f, scaleMax: 0.42f);

            AllocateBatches(_coinBatches, coinCount);
            AllocateBatches(_gemBatches, gemCount);
            _initialized = true;
        }

        InstanceSeed[] BuildSeeds(int count, float salt, float scaleMin, float scaleMax)
        {
            var seeds = new InstanceSeed[count];
            for (int i = 0; i < count; i++)
            {
                float u = (i + 0.5f) / Mathf.Max(1, count);
                float r = Mathf.Lerp(innerRadius, outerRadius, Mathf.Sqrt(u));
                float a = i * 2.399963f + salt + (Hash01(i * 17.1f + salt) - 0.5f) * 0.45f;
                seeds[i] = new InstanceSeed
                {
                    Radius = r,
                    Angle = a,
                    Phase = Hash01(i * 41.3f + salt) * Mathf.PI * 2f,
                    Scale = Mathf.Lerp(scaleMin, scaleMax, Hash01(i * 29.7f + salt)),
                    Tilt = Mathf.Lerp(12f, 44f, Hash01(i * 53.1f + salt)),
                    SpinSpeed = Mathf.Lerp(16f, 46f, Hash01(i * 67.3f + salt)),
                };
            }
            return seeds;
        }

        static void AllocateBatches(List<Matrix4x4[]> target, int totalCount)
        {
            target.Clear();
            int remaining = totalCount;
            while (remaining > 0)
            {
                int size = Mathf.Min(BatchMax, remaining);
                target.Add(new Matrix4x4[size]);
                remaining -= size;
            }
        }

        void Update()
        {
            EnsureInitialized();
            float t = Application.isPlaying ? Time.time : 0f;
            Vector3 origin = transform.position;

            if (coinMesh != null && coinMaterial != null && coinCount > 0)
            {
                DrawField(
                    _coinSeeds, _coinBatches, coinMesh, coinMaterial, origin, t,
                    isCoin: true);
            }

            if (gemMesh != null && gemMaterial != null && gemCount > 0)
            {
                DrawField(
                    _gemSeeds, _gemBatches, gemMesh, gemMaterial, origin, t,
                    isCoin: false);
            }

            if (Application.isPlaying && coinMesh != null && coinMaterial != null)
                UpdateAndDrawSplash(Time.deltaTime);
        }

        void DrawField(
            InstanceSeed[] seeds, List<Matrix4x4[]> batches, Mesh mesh, Material material,
            Vector3 origin, float t, bool isCoin)
        {
            int idx = 0;
            for (int b = 0; b < batches.Count; b++)
            {
                Matrix4x4[] batch = batches[b];
                int writeCount = 0;
                int batchLen = batch.Length;

                for (int i = 0; i < batchLen && idx < seeds.Length; i++, idx++)
                {
                    InstanceSeed s = seeds[idx];
                    // 缓慢环形流场：内圈稍快，外圈稳缓。
                    float swirl = s.Angle + t * flowSpeed / Mathf.Max(4f, s.Radius * 0.35f);
                    float x = origin.x + Mathf.Cos(swirl) * s.Radius;
                    float z = origin.z + Mathf.Sin(swirl) * s.Radius;

                    // 双频噪声波控制变密度金带与透水窗：波谷稀疏缩放归零露出水下海底焦散。
                    float bandA = Mathf.Sin(x * 0.24f + z * 0.19f + t * waveSpeed);
                    float bandB = Mathf.Cos(x * 0.14f - z * 0.28f - t * waveSpeed * 0.72f);
                    float densityWave = (bandA * 0.58f + bandB * 0.42f) * 0.5f + 0.5f;
                    float breathe = Mathf.SmoothStep(0.24f, 0.68f, densityWave);
                    if (breathe < 0.06f)
                        continue;

                    float waveY = Mathf.Sin(s.Radius * 0.42f - t * waveSpeed * 1.3f + s.Phase) * waveAmplitude;
                    float y = origin.y + baseY + waveY * breathe + (isCoin ? 0f : 0.14f);

                    float yaw = swirl * Mathf.Rad2Deg + t * s.SpinSpeed;
                    float pitch = s.Tilt * (0.65f + 0.35f * Mathf.Sin(t * 1.4f + s.Phase));
                    Quaternion rot = Quaternion.Euler(pitch, yaw, s.Tilt * 0.35f);
                    Vector3 scale = isCoin
                        ? new Vector3(s.Scale * breathe, 0.032f * breathe, s.Scale * breathe)
                        : Vector3.one * (s.Scale * breathe);

                    batch[writeCount++] = Matrix4x4.TRS(new Vector3(x, y, z), rot, scale);
                }

                if (writeCount > 0)
                {
                    Graphics.DrawMeshInstanced(
                        mesh, 0, material, batch, writeCount, null,
                        UnityEngine.Rendering.ShadowCastingMode.Off, receiveShadows: false);
                }
            }
        }

        void UpdateAndDrawSplash(float dt)
        {
            int count = 0;
            for (int i = 0; i < SplashPoolSize; i++)
            {
                if (!_splashPool[i].Active)
                    continue;
                ref SplashCoin c = ref _splashPool[i];
                c.Age += dt;
                if (c.Age >= c.Lifetime)
                {
                    c.Active = false;
                    continue;
                }
                c.Velocity.y -= 24f * dt;
                c.Position += c.Velocity * dt;
                float fade = 1f - Mathf.Clamp01((c.Age - c.Lifetime * 0.65f) / (c.Lifetime * 0.35f));
                Quaternion rot = Quaternion.Euler(c.Age * c.Spin, c.Age * c.Spin * 0.7f, 25f);
                _splashMatrices[count++] = Matrix4x4.TRS(
                    c.Position, rot, new Vector3(0.42f * fade, 0.032f * fade, 0.42f * fade));
            }

            if (count > 0)
            {
                Graphics.DrawMeshInstanced(
                    coinMesh, 0, coinMaterial, _splashMatrices, count, null,
                    UnityEngine.Rendering.ShadowCastingMode.Off, receiveShadows: false);
            }
        }

        static float Hash01(float x)
        {
            return Mathf.Repeat(Mathf.Sin(x * 12.9898f) * 43758.5453f, 1f);
        }
    }
}
