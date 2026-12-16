using CheckersBrawl.Rendering.Pixelart;
using UnityEngine;

namespace CheckersBrawl.SceneArt
{
    /// <summary>偏心轮与连杆按销轴约束解算。冲床下行时加速，越过死点后停顿，检验盘走一格。</summary>
    [DisallowMultipleComponent]
    public sealed class FlywheelMotion : MonoBehaviour
    {
        public Transform wheel, rod, slide, lift, saddle, dial;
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
        }

        void Update() => Sample(Time.time - MechDemoMotion.TimeOffset);

        static float Ramp(float t, float a, float b) =>
            Mathf.SmoothStep(0, 1, Mathf.InverseLerp(a,b,t));

        public void Sample(float time)
        {
            float period = MechDemoRig.PressPeriod;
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
