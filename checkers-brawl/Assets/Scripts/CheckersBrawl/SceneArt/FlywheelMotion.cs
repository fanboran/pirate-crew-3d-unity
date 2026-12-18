using CheckersBrawl.Rendering.Pixelart;
using UnityEngine;

namespace CheckersBrawl.SceneArt
{
    /// <summary>偏心轮与连杆按销轴约束解算。冲床下行时加速，越过死点后停顿，检验盘走一格。</summary>
    [DisallowMultipleComponent]
    public sealed class FlywheelMotion : MonoBehaviour
    {
        public Transform wheel, rod, slide, lift, saddle, dial;
        [System.Serializable]
        public sealed class Scout
        {
            public Transform pod, west, east;
            Vector3 _home, _left, _right;
            Quaternion _rest, _spin;

            public void Park()
            {
                _home=pod.localPosition;
                _left=west.localPosition-_home;
                _right=east.localPosition-_home;
                _rest=pod.localRotation;
                _spin=west.localRotation;
            }

            public void Fly(float phase, bool red)
            {
                float t=Mathf.Repeat(phase+(red ? 0 : .43f),1);
                float d=Ramp(t,.08f,.43f)-Ramp(t,.54f,.95f);
                float roll=Mathf.Sin(t*Mathf.PI*2);
                Vector3 lane=red ? new Vector3(-4.62f,0,1.67f) : new Vector3(-.45f,0,12.75f);
                Vector3 offset=red ? new Vector3(-1.58f,0,-3.16f) : new Vector3(.89f,.45f,3.67f);
                Vector3 curve=red ? Vector3.back*1.63f : Vector3.right*2.21f;
                var p=_home+offset+lane*d+curve*(4*d*(1-d))
                    +Vector3.up*(2.58f*roll*roll+.15f*Mathf.Sin(t*Mathf.PI*6));
                var q=Quaternion.Euler(-4*roll,red ? -32+51*d : 27+58*d,7*roll);
                pod.SetLocalPositionAndRotation(p,q*_rest);
                west.SetLocalPositionAndRotation(p+q*_left,q*Quaternion.AngleAxis(t*2160,Vector3.up)*_spin);
                east.SetLocalPositionAndRotation(p+q*_right,q*Quaternion.AngleAxis(-t*2160,Vector3.up)*_spin);
            }
        }
        public Scout redPod, bluePod;
        Vector3 _center, _normal, _wrist, _car;
        float _throw, _rod;
        Quaternion _wheelRotation, _rodRotation, _dialRotation;

        void Awake()
        {
            _normal = Vector3.ProjectOnPlane(rod.localPosition - wheel.localPosition,Vector3.up);
            _center = wheel.localPosition + _normal;
            _normal.Normalize();
            _throw = rod.localPosition.y - _center.y;
            _rod = rod.localPosition.y - slide.localPosition.y;
            _wrist = slide.localPosition;
            _car = lift.localPosition;
            _wheelRotation = wheel.localRotation;
            _rodRotation = rod.localRotation;
            _dialRotation = dial.localRotation;
            redPod.Park();
            bluePod.Park();
        }

        void Update() => Sample(Time.time - MechDemoMotion.TimeOffset);

        static float Ramp(float t, float a, float b) =>
            Mathf.SmoothStep(0, 1, Mathf.InverseLerp(a,b,t));

        public void Sample(float time)
        {
            float period = MechDemoRig.PressPeriod;
            redPod.Fly(time/period,true);
            bluePod.Fly(time/period,false);
            float cycle = Mathf.Floor(time / period);
            float t = time - cycle * period;
            float phase = Ramp(t,.12f,1.35f) + Ramp(t,2f,3.85f);
            Quaternion advance = Quaternion.AngleAxis(phase*180,_normal);
            wheel.localRotation = advance * _wheelRotation;
            Vector3 pin = _center + advance * Vector3.up * _throw;
            float dx2 = Vector3.ProjectOnPlane(pin-_center,Vector3.up).sqrMagnitude;
            Vector3 wrist = _wrist;
            wrist.y = pin.y - Mathf.Sqrt(Mathf.Max(0,_rod*_rod - dx2));
            slide.localPosition = wrist;
            rod.localPosition = pin;
            rod.localRotation = Quaternion.FromToRotation(Vector3.down,wrist-pin) * _rodRotation;
            dial.localRotation = Quaternion.AngleAxis(-30 * (cycle % 12 + Ramp(t,3.4f,4.5f)),Vector3.up)
                * _dialRotation;
            // 吊具抬升、横移、落座，在下一次冲压前空出操作位。
            float shift = Ramp(t,.65f,2) - Ramp(t,3.18f,4.6f);
            float rise = Ramp(t,.05f,.65f) - Ramp(t,2,2.45f)
                + Ramp(t,2.72f,3.18f) - Ramp(t,4.6f,5.1f);
            saddle.localPosition = _car + Vector3.right*(3.96f*shift);
            lift.localPosition = saddle.localPosition + Vector3.up * ((1-rise)*-.48f);
        }
    }
}
