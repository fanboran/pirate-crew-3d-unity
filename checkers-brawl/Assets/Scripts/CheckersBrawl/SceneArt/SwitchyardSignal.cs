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
        public Renderer[] offMapDetails;

        static readonly int Outline = Shader.PropertyToID("_CyberOutlineTint");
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
        Vector4 _oldTint, _oldEcho;
        Vector3 _eyeOrigin, _handOrigin;
        Quaternion _handRotation;
        static SwitchyardSignal _owner;

        void Start()
        {
            _battle = FindFirstObjectByType<BattleController>();
            _eyeOrigin = iris.localPosition;
            _handOrigin = hand.localPosition;
            _handRotation = hand.localRotation;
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
            if (_sun == null) return;
            _sun.shadows = _shadows;
            _sun.shadowStrength = _strength;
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
            Quaternion turn = Quaternion.AngleAxis(Mathf.Floor(t * 8) * 1.875f, Axis);
            hand.localRotation = turn * _handRotation;
            hand.localPosition = Dial + turn * (_handOrigin - Dial);
        }
    }
}
