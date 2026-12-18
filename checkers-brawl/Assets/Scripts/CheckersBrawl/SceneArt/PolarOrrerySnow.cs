using System.Collections.Generic;
using CheckersBrawl.Battle;
using Unity.Profiling;
using UnityEngine;

namespace CheckersBrawl.SceneArt
{
    /// <summary>
    /// 记录这一局已踩实的积雪。只有带 Powder 表皮的雪岛读它，湖冰、旗台、冰墙
    /// 均不读。按踝点接触记录压痕，不在空中连线；部队换位后由飘雪缓慢填平。
    /// 舞台的可走面始终是原冰架，雪层的薄厚只在表面着色和顶点上表现。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PolarOrrerySnow : MonoBehaviour
    {
        [SerializeField] MeshRenderer[] snowFields;
        [SerializeField] Vector2 chartSize;
        static readonly int PressureId = Shader.PropertyToID("_PressureMask");
        static readonly int PressureSizeId = Shader.PropertyToID("_PressureMask_TexelSize");
        const int SamplesPerMeter = 12;
        const float FlurryPeriod = .6f;
        // 同一局共用按实际关卡尺寸分配的一张 R8 图；不按岛或棋子重复分配。
        Texture2D _pressure;
        byte[] _depth;
        readonly List<int> _active = new List<int>(2048);
        readonly Dictionary<int, Contact> _last = new Dictionary<int, Contact>();
        BattleController _battle;
        float _nextSnow, _nextTick;
        bool _dirty;

        struct Contact
        {
            public Vector2 uv;
            public MeshRenderer surface;
        }

        public void Bind(MeshRenderer[] fields, Vector2 size)
        {
            snowFields = fields;
            chartSize = size;
        }

        void Start()
        {
            _battle = FindFirstObjectByType<BattleController>();
            Prepare();
        }

        void Prepare()
        {
            if (_pressure != null) return;
            int width = Mathf.RoundToInt(chartSize.x * SamplesPerMeter);
            int height = Mathf.RoundToInt(chartSize.y * SamplesPerMeter);
            _pressure = new Texture2D(width, height, TextureFormat.R8, false, true)
            {
                name = "PolarOrrery_Footfalls",
                filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave
            };
            _depth = new byte[width * height];
            _dirty = true;
            Flush();
            var block = new MaterialPropertyBlock();
            block.SetTexture(PressureId, _pressure);
            block.SetVector(PressureSizeId, new Vector4(1f/width, 1f/height, width, height));
            foreach (var field in snowFields)
                if (field != null) field.SetPropertyBlock(block);
        }

        void LateUpdate()
        {
            float now = Time.time;
            if (_battle == null || now < _nextTick) return;
            _nextTick = now + .05f;
            bool fill = now >= _nextSnow;
            if (fill)
            {
                _nextSnow = now + FlurryPeriod;
                Refill();
            }
            var crews = _battle.AllCrews;
            for (int i = 0; i < crews.Count; ++i)
            {
                var crew = crews[i];
                if (crew == null) continue;
                if (!crew.Alive || !crew.IsGrounded)
                {
                    _last.Remove(crew.GetInstanceID());
                    continue;
                }
                var extents = crew.WorldHalfExtents;
                Vector3 contact = crew.PhysicsCenter - Vector3.up * extents.y;
                Follow(crew.GetInstanceID(),contact,Mathf.Max(extents.x,extents.z),fill);
            }
            Flush();
        }

        void Follow(int id, Vector3 p, float radius, bool refresh)
        {
            MeshRenderer surface = null;
            foreach (var snow in snowFields)
            {
                if (snow == null) continue;
                Bounds b = snow.bounds;
                if (Mathf.Abs(p.y - b.center.y) <= .16f &&
                    p.x >= b.min.x && p.x <= b.max.x && p.z >= b.min.z && p.z <= b.max.z)
                {
                    surface = snow;
                    break;
                }
            }
            if (surface == null) { _last.Remove(id); return; }
            Vector3 local = transform.InverseTransformPoint(p);
            Vector2 q = new Vector2(local.x,local.z) + chartSize * .5f;
            bool prior = _last.TryGetValue(id,out var previous) && surface == previous.surface;
            float distance = prior ? Vector2.Distance(q,previous.uv) : 0f;
            if (prior && distance < .043f && !refresh) return;
            // 小范围滑动连成拖痕；跨缝、跳落和瞬时重置只印新的落点。
            int n = distance < 1.8f ? Mathf.Max(1,Mathf.CeilToInt(distance/.12f)) : 1;
            float size = Mathf.Clamp(radius + .085f,.34f,.65f) * (prior ? 1f : 1.18f);
            for (int s = 1; s <= n; ++s)
                Stamp(Vector2.Lerp(previous.uv,q,(float)s/n) * SamplesPerMeter, size * SamplesPerMeter);
            _last[id] = new Contact { uv = q, surface = surface };
        }

        void Stamp(Vector2 p, float r)
        {
            int w = _pressure.width;
            int xmin = Mathf.Max(0,Mathf.FloorToInt(p.x - r));
            int xmax = Mathf.Min(w-1,Mathf.CeilToInt(p.x + r));
            int ymin = Mathf.Max(0,Mathf.FloorToInt(p.y - r));
            int ymax = Mathf.Min(_pressure.height-1,Mathf.CeilToInt(p.y + r));
            for (int y = ymin; y <= ymax; ++y)
            for (int x = xmin; x <= xmax; ++x)
            {
                float a = (x + .5f - p.x)/r, b = (y + .5f - p.y)/r;
                float t = 1f - a*a - b*b;
                if (t <= 0f) continue;
                int idx = x + y*w;
                byte pressure = (byte)Mathf.RoundToInt(255f*Mathf.SmoothStep(0f,1f,t));
                if (pressure <= _depth[idx]) continue;
                if (_depth[idx] == 0) _active.Add(idx);
                _depth[idx] = pressure;
                _dirty = true;
            }
        }

        void Refill()
        {
            for (int i = _active.Count - 1; i >= 0; --i)
            {
                int idx = _active[i];
                _depth[idx] = (byte)Mathf.Max(0, _depth[idx] - 3);
                _dirty = true;
                if (_depth[idx] > 0) continue;
                _active[i] = _active[_active.Count - 1];
                _active.RemoveAt(_active.Count - 1);
            }
        }

        static readonly ProfilerMarker MeasureCost = new ProfilerMarker("CheckersBrawl.Polar.SnowUpload");

        void Flush()
        {
            if (!_dirty) return;
            using var cost = MeasureCost.Auto();
            _pressure.SetPixelData(_depth,0);
            _pressure.Apply(false,false);
            _dirty = false;
        }

        // 同一套采样路径给编辑器的地表现象复核。不伪造战斗帧。
#if UNITY_EDITOR
        public int ReviewContact(int id, Vector3 point, float radius, bool grounded)
        {
            Prepare();
            if (grounded) Follow(id,point,radius,false);
            else _last.Remove(id);
            Flush();
            return _active.Count;
        }
#endif

        void OnDestroy()
        {
            if (_pressure == null) return;
            if (Application.isPlaying) Destroy(_pressure);
            else DestroyImmediate(_pressure);
            _pressure = null;
        }
    }
}
