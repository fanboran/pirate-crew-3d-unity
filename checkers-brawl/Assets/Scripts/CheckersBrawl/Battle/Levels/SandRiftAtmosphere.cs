using System.Collections.Generic;
using CheckersBrawl.Rendering.PostLine;
using UnityEngine;
using UnityEngine.Rendering;

namespace CheckersBrawl.Battle.Levels
{
    /// <summary>整张关卡共用一片沙痕；落地、擦行与双秤沉降均取自实际的棋子支撑。</summary>
    [DisallowMultipleComponent]
    public sealed class SandRiftAtmosphere : MonoBehaviour
    {
        public Transform gnomon;
        public Transform[] sunScales;
        public Renderer[] details, backCurtain;
        public Shader stampShader;
        public Material dust;
        Mesh _dustMesh;
        const int Count = 225;
        readonly Vector3[] _grains = new Vector3[4 * Count];
        readonly Color32[] _colors = new Color32[4 * Count];
        readonly Vector3[] _seeds = new Vector3[Count];
        readonly float[] _phase = new float[Count];

        static readonly Vector3 Axis = new Vector3(-.70710678f, 0, -.70710678f);
        static readonly int HeightField = Shader.PropertyToID("_SandDeformTex");
        static readonly int Domain = Shader.PropertyToID("_SandDeformBounds");
        readonly Vector4[] _stamp = new Vector4[10], _velocity = new Vector4[10];
        readonly Dictionary<CrewBase, Vector3> _planted = new Dictionary<CrewBase, Vector3>();
        readonly Dictionary<Transform, Scale> _scales = new Dictionary<Transform, Scale>();
        BattleController _battle;
        Quaternion _rotation;
        Material _brush;
        RenderTexture _field, _buffer;
        Texture _oldField;
        Vector4 _oldDomain;
        Light _sun;
        Color _oldColor;
        LightShadows _oldShadows;
        float _oldIntensity, _oldStrength;
        Quaternion _oldAngle;
        float _accumulated;

        // “有人”按整队所有棋子取并集。跳起不是离场，落到别处后才卸掉整块秤盘。
        sealed class Scale
        {
            readonly Transform _deck;
            readonly Renderer _rim;
            readonly MaterialPropertyBlock _paint = new MaterialPropertyBlock();
            readonly Collider _floor;
            public bool Occupied;
            bool _armed, _sinking;
            float _age;
            readonly int _band;

            public Scale(Transform deck)
            {
                _deck = deck;
                _floor = deck.GetComponentInChildren<MeshCollider>();
                _rim = deck.GetComponent<Renderer>();
                var slots = _rim.sharedMaterials;
                for (int i = 0; i < slots.Length; i++)
                    if (slots[i].name == "Turquoise") _band = i;
            }

            public void Advance(bool inFlight)
            {
                if (!_deck.gameObject.activeSelf) return;
                if (Occupied && !_armed)
                {
                    _armed = true;
                    _rim.GetPropertyBlock(_paint, _band);
                    _paint.SetColor("_BaseColor", new Color(1, .25f, .09f));
                    _rim.SetPropertyBlock(_paint, _band);
                }
                if (!_armed || Occupied || inFlight) return;
                if (!_sinking)
                {
                    _sinking = true;
                    _floor.enabled = false;
                }
                _age += Time.deltaTime;
                _deck.position += Vector3.down * ((4f + _age * 19f) * Time.deltaTime);
                if (_age >= .68f) _deck.gameObject.SetActive(false);
            }
        }

        void Start()
        {
            _battle = FindFirstObjectByType<BattleController>();
            if (_battle == null) return;
            foreach (var r in details) r.gameObject.layer = 0;
            foreach (var tr in sunScales) _scales.Add(tr, new Scale(tr));
            _rotation = gnomon.localRotation;
            ApplySun();
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            Wind();
            _oldField = Shader.GetGlobalTexture(HeightField);
            _oldDomain = Shader.GetGlobalVector(Domain);
            _brush = new Material(stampShader);
            _field = Field();
            _buffer = Field();
            var center = transform.position;
            var limits = new Vector4(center.x - 39, center.z - 39, 78, 78);
            _brush.SetVector("_DeformBounds", limits);
            Shader.SetGlobalVector(Domain, limits);
            Shader.SetGlobalTexture(HeightField, _field);
        }

        static RenderTexture Field()
        {
            var rt = new RenderTexture(1024, 1024, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear)
                { wrapMode = TextureWrapMode.Clamp, name = "SandRift_Tracks" };
            var old = RenderTexture.active;
            RenderTexture.active = rt;
            GL.Clear(false, true, Color.clear);
            RenderTexture.active = old;
            return rt;
        }

        // 不回读实验场对象：局部细沙沿同一主风向掠过坡脚，使用项目的透明顶点色材质。
        void Wind()
        {
            var go = new GameObject("Wind");
            go.transform.SetParent(transform, false);
            _dustMesh = new Mesh { name = "SandRift_Drift" };
            _dustMesh.MarkDynamic();
            int[] triangles = new int[Count * 6];
            var seed = new System.Random(911);
            for (int i = 0; i < Count; i++)
            {
                _seeds[i] = new Vector3((float)seed.NextDouble() * 81 - 26,
                    .22f + (float)seed.NextDouble() * 8.1f, (float)seed.NextDouble() * 55 - 25);
                _phase[i] = (float)seed.NextDouble();
                int j = 6 * i, k = i * 4;
                triangles[j] = k; triangles[j + 1] = k + 1; triangles[j + 2] = k + 2;
                triangles[j + 3] = k; triangles[j + 4] = k + 2; triangles[j + 5] = k + 3;
            }
            _dustMesh.vertices = _grains;
            _dustMesh.triangles = triangles;
            _dustMesh.bounds = new Bounds(Vector3.zero, new Vector3(158, 32, 158));
            go.AddComponent<MeshFilter>().sharedMesh = _dustMesh;
            var draw = go.AddComponent<MeshRenderer>();
            draw.shadowCastingMode = ShadowCastingMode.Off;
            draw.receiveShadows = false;
            draw.sharedMaterial = dust;
        }

        void Sweep(Camera cam)
        {
            if (_dustMesh == null) return;
            var across = new Vector3(-.70710678f, 0, .70710678f);
            float size = 2 * cam.orthographicSize / Mathf.Max(1, cam.pixelHeight);
            var up = cam.transform.up * Mathf.Max(.02f, size * 1.45f);
            for (int i = 0; i < Count; i++)
            {
                float t = Mathf.Repeat(Time.time / (2.8f + i % 6 * .15f) + _phase[i], 1);
                var seed = _seeds[i];
                var center = (seed.x - 24 * t) * across + (seed.z - t * 4) * Axis +
                    Vector3.up * (seed.y + Mathf.Sin(t * 6.28f + i) * .23f);
                var span = across * Mathf.Max(.045f, size * (i % 3 == 0 ? 1.8f : 7f)) + up * .38f;
                var alpha = (byte)(215 * Mathf.Clamp01(Mathf.Min(t, 1 - t) * 6));
                int k = 4 * i;
                _grains[k] = center - span - up;
                _grains[k + 1] = center + span - up;
                _grains[k + 2] = center + span + up;
                _grains[k + 3] = center - span + up;
                _colors[k] = _colors[k + 1] = _colors[k + 2] = _colors[k + 3] =
                    i % 3 == 1 ? new Color32(232, 162, 74, alpha) : new Color32(255, 242, 198, alpha);
            }
            _dustMesh.vertices = _grains;
            _dustMesh.colors32 = _colors;
        }

        void OnEnable()
        {
            OutlineIdRegistry.RegisterExtraShader("CheckersBrawl/PixelSandSea");
            OutlineIdRegistry.Invalidate();
            RenderPipelineManager.beginCameraRendering += Curtain;
        }

        void Curtain(ScriptableRenderContext _, Camera cam)
        {
            if (cam == null || cam.cameraType != CameraType.Game || (cam.cullingMask & 1) == 0) return;
            Sweep(cam);
            var dir = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized;
            bool reverse = Vector3.Dot(dir, Axis) < .38f;
            foreach (var r in backCurtain) r.forceRenderingOff = reverse;
        }

        void ApplySun()
        {
            _sun = RenderSettings.sun;
            if (_sun == null) return;
            _oldAngle = _sun.transform.rotation;
            _oldColor = _sun.color;
            _oldStrength = _sun.shadowStrength;
            _oldShadows = _sun.shadows;
            _oldIntensity = _sun.intensity;
            _sun.transform.rotation = Quaternion.Euler(60, 132, 0);
            _sun.color = new Color(1, .957f, .847f);
            _sun.intensity = 1.25f;
            _sun.shadows = LightShadows.Hard;
            _sun.shadowStrength = .72f;
        }

        void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= Curtain;
            if (_sun != null)
            {
                _sun.transform.rotation = _oldAngle;
                _sun.color = _oldColor;
                _sun.intensity = _oldIntensity;
                _sun.shadows = _oldShadows;
                _sun.shadowStrength = _oldStrength;
            }
        }

        void OnDestroy()
        {
            if (_dustMesh != null) Destroy(_dustMesh);
            if (_field == null) return;
            if (Shader.GetGlobalTexture(HeightField) == _field)
            {
                Shader.SetGlobalTexture(HeightField, _oldField);
                Shader.SetGlobalVector(Domain, _oldDomain);
            }
            Destroy(_field);
            Destroy(_buffer);
            Destroy(_brush);
        }

        void LateUpdate()
        {
            if (_battle == null) return;
            gnomon.localRotation = Quaternion.AngleAxis(Time.time * 7, Axis) * _rotation;
            int count = 0;
            bool inFlight = false;
            foreach (var scale in _scales.Values) scale.Occupied = false;
            foreach (var crew in _battle.AllCrews)
            {
                if (crew == null || !crew.Alive) continue;
                var center = crew.PhysicsCenter;
                if (crew.IsJumping || !crew.IsGrounded ||
                    !Physics.Raycast(center, Vector3.down, out var hit, crew.WorldHalfExtents.y + .17f,
                        BattleLayers.TerrainMask, QueryTriggerInteraction.Ignore))
                {
                    _planted.Remove(crew);
                    inFlight = true;
                    continue;
                }
                var floor = hit.transform.parent;
                if (floor != null && _scales.TryGetValue(floor, out var plate)) plate.Occupied = true;
                bool trail = _planted.TryGetValue(crew, out var last);
                var delta = trail ? hit.point - last : Vector3.zero;
                if (trail && delta.sqrMagnitude < .0025f) continue;
                if (count == _stamp.Length) continue;
                _planted[crew] = hit.point;
                _stamp[count] = new Vector4(hit.point.x, hit.point.z, trail ? .41f : .64f, trail ? .62f : .88f);
                _velocity[count++] = new Vector4(delta.x, delta.z, trail ? .51f : .73f, trail ? 0 : 1);
            }
            foreach (var scale in _scales.Values) scale.Advance(inFlight);
            if (_brush == null) return;
            _accumulated += Time.deltaTime;
            if (_accumulated < .095f && count == 0) return;
            _brush.SetFloat("_WindDecay", Mathf.Clamp01(_accumulated * .071f));
            _brush.SetFloat("_FreshDecay", Mathf.Clamp01(_accumulated * .21f));
            _brush.SetInt("_StampCount", count);
            _brush.SetVectorArray("_Stamps", _stamp);
            _brush.SetVectorArray("_StampVel", _velocity);
            Graphics.Blit(_field, _buffer, _brush);
            (_field, _buffer) = (_buffer, _field);
            Shader.SetGlobalTexture(HeightField, _field);
            _accumulated = 0;
        }
    }
}
