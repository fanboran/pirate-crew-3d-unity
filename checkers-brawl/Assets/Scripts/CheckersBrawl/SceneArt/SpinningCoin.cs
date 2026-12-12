using UnityEngine;

namespace CheckersBrawl.SceneArt
{
    /// <summary>
    /// 空中金币的慢速自转与轻浮动。金币只是视觉件：不挂 Collider、不参与物理，
    /// 平台上的金币把 bob 关掉，高度交给 <see cref="CoinPlatformFloat"/> 的波面。
    /// </summary>
    public sealed class SpinningCoin : MonoBehaviour
    {
        [SerializeField] float degreesPerSecond = 28f;
        [SerializeField] float bobAmplitude = 0.03f;
        [SerializeField] float bobSpeed = 0.8f;
        [SerializeField] float tiltDegrees = 42f;
        [SerializeField] float rollSpeedMultiplier = 0.65f;

        Vector3 _baseLocalPosition;
        Quaternion _baseLocalRotation;
        float _phase;

        public void Configure(float degrees, float bob, float tilt = -1f)
        {
            degreesPerSecond = degrees;
            bobAmplitude = bob;
            if (tilt >= 0f)
                tiltDegrees = tilt;
            else
                tiltDegrees = bob > 0f ? 42f : 8f;
        }

        void Awake()
        {
            _baseLocalPosition = transform.localPosition;
            _baseLocalRotation = transform.localRotation;
            _phase = Mathf.Abs(transform.position.x * 1.7f + transform.position.z * 2.3f)
                     % (Mathf.PI * 2f);
        }

        void Update()
        {
            float t = Time.time;
            if (bobAmplitude > 0f)
            {
                // 悬空散币：倾角立面翻滚，让币面法线周期性扫过主光与视线产生像素反光闪点。
                float yaw = t * degreesPerSecond + _phase * Mathf.Rad2Deg;
                float pitch = tiltDegrees + Mathf.Sin(t * bobSpeed * 1.3f + _phase) * 14f;
                float roll = t * degreesPerSecond * rollSpeedMultiplier;
                transform.localRotation = Quaternion.Euler(pitch, yaw, roll);

                Vector3 p = _baseLocalPosition;
                p.y += Mathf.Sin(t * bobSpeed + _phase) * bobAmplitude;
                transform.localPosition = p;
            }
            else
            {
                // 平台成盘金币：保持平铺可站感，以小倾角波纹微倾 + 慢转呈现金属光泽变化。
                float wobble = Mathf.Sin(t * 1.4f + _phase) * tiltDegrees;
                float yaw = t * degreesPerSecond;
                transform.localRotation = _baseLocalRotation * Quaternion.Euler(wobble, yaw, wobble * 0.6f);
            }
        }
    }
}
