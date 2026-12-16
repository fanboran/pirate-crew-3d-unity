using CheckersBrawl.Battle;
using UnityEngine;

namespace CheckersBrawl.SceneArt
{
    /// <summary>零号交换机的机械时钟。只有正在行动的棋子能改变它的凝视方向和落地回声。</summary>
    [DisallowMultipleComponent]
    public sealed class SwitchyardSignal : MonoBehaviour
    {
        public Transform iris;
        public Transform hand;
        public Transform core, cage, reader, armature;
        public Renderer[] offMapDetails;

        static readonly int Outline = Shader.PropertyToID("_CyberOutlineTint");
        static readonly int Route = Shader.PropertyToID("_SwitchyardRoute");
        static readonly int Echo = Shader.PropertyToID("_SwitchyardEcho");
        static readonly Vector3 Right = new Vector3(-.707107f, 0, .707107f);
        static readonly Vector3 Back = new Vector3(-.707107f, 0, -.707107f);
        static readonly Vector3 Dial = Back * 26.85f + Vector3.up * 7.51f;
        static readonly Vector3 Axis = Back * -.9205f + Vector3.up * .3907f;

        BattleController _battle;
        CrewBase _last;
        bool _inAir;
        bool _owns;
        Light _sun;
        LightShadows _shadows;
        float _strength;
        Vector4 _oldTint, _oldEcho, _oldRoute;
        float _switchAt = -5;
        Vector3 _eyeOrigin, _readerOrigin;
        Pivot _hand, _cage, _chip, _wheel;

        // FBX 的所有构件共享原点。按图纸中的轴心运动，不依赖再次导入后的枢轴烘焙设置。
        readonly struct Pivot
        {
            readonly Transform _part;
            readonly Vector3 _center, _offset;
            readonly Quaternion _rotation;

            public Pivot(Transform part,Vector3 center)
            {
                _part=part;
                _center=center;
                _offset=part.localPosition-center;
                _rotation=part.localRotation;
            }

            public void Pose(Quaternion turn,float lift=0)
            {
                _part.localRotation = turn*_rotation;
                _part.localPosition = _center + turn*_offset + Vector3.up*lift;
            }
        }
        static SwitchyardSignal _owner;

        void Start()
        {
            _battle = FindFirstObjectByType<BattleController>();
            _eyeOrigin = iris.localPosition;
            _readerOrigin=reader.localPosition;
            _hand = new Pivot(hand,Dial);
            _chip = new Pivot(core,Vector3.up*1.88f);
            _cage = new Pivot(cage,Vector3.up*1.88f);
            _wheel = new Pivot(armature,Right*34.65f+Vector3.up*.9f);
            // RuntimeSceneArt 先把整棵树放入小地图层；仅保留确实可落脚的岛与机柜。
            foreach (Renderer r in offMapDetails)
                if (r != null) r.gameObject.layer = 0;
            Activate();
        }

        void OnEnable()
        {
            if (_battle != null) Activate();
        }

        void Activate()
        {
            if (_owns) return;
            if (_owner != null) _owner.Release();
            _owner = this;
            _owns = true;
            _oldTint = Shader.GetGlobalVector(Outline);
            _oldEcho = Shader.GetGlobalVector(Echo);
            _oldRoute = Shader.GetGlobalVector(Route);
            Shader.SetGlobalVector(Route, Vector4.zero);
            Shader.SetGlobalVector(Outline, new Vector4(.18f, 1, .52f, 1));
            Shader.SetGlobalVector(Echo, Vector4.zero);
            _sun = RenderSettings.sun;
            if (_sun == null) return;
            _shadows = _sun.shadows;
            _strength = _sun.shadowStrength;
            _sun.shadows = LightShadows.Hard;
            _sun.shadowStrength = 1;
        }

        void OnDisable() => Release();

        void Release()
        {
            if (!_owns) return;
            _owner = null;
            _owns = false;
            Shader.SetGlobalVector(Outline, _oldTint);
            Shader.SetGlobalVector(Echo, _oldEcho);
            Shader.SetGlobalVector(Route, _oldRoute);
            if (_sun == null) return;
            _sun.shadows = _shadows;
            _sun.shadowStrength = _strength;
        }

        // 换向时先让储能环扣紧，再由芯核沿着刚接通的两条弦向四个插口放电。
        public void OnRerouted(int phase)
        {
            if (!_owns) return;
            _switchAt=Time.time;
            var center=transform.position;
            Shader.SetGlobalVector(Route,new Vector4(center.x,center.z,_switchAt,phase+1));
        }

        void LateUpdate()
        {
            if (!_owns || _battle == null) return;
            CrewBase target = _battle.CurrentTurnCenterUnit;
            for (int i=0; i<_battle.AllCrews.Count; i++)
            {
                var crew = _battle.AllCrews[i];
                if (!crew.Alive || (!crew.Selected && !crew.IsJumping)) continue;
                target = crew;
                break;
            }
            float t = Time.time;
            float offset = .27f * Mathf.Sin(t * .83f);
            if (target != null && target.Alive)
            {
                Vector3 position = target.PhysicsCenter;
                offset = Mathf.Clamp(Vector3.Dot(position - transform.position, Right) / 36f, -.58f, .58f);
                if (_last != target || (_inAir && target.IsGrounded))
                    Shader.SetGlobalVector(Echo, new Vector4(position.x, position.z, t, 1));
                _last = target;
                _inAir = !target.IsGrounded;
            }
            iris.localPosition = Vector3.Lerp(iris.localPosition, _eyeOrigin + Right * offset,
                1 - Mathf.Exp(-Time.deltaTime * 4.8f));
            float beat=Mathf.Floor(t*16)*.0625f;
            _hand.Pose(Quaternion.AngleAxis(Mathf.Floor(t*8)*1.875f,Axis));
            float lift=Mathf.Sin(beat*2.4f);
            _chip.Pose(Quaternion.Euler(22,beat*48,19),lift*.22f);
            float stroke = Mathf.Clamp01((t-_switchAt)*1.8f);
            float preload = Mathf.Sin(stroke*Mathf.PI);
            _cage.Pose(Quaternion.AngleAxis(-beat*21-preload*42, Vector3.up),-lift*.14f+.33f*preload);
            _wheel.Pose(Quaternion.AngleAxis(beat*40,Axis));
            reader.localPosition=_readerOrigin+Vector3.up*1.26f*Mathf.Sin(beat*2.35f);
        }
    }
}
