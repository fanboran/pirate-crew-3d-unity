using UnityEngine;

namespace CheckersBrawl.SceneArt
{
    /// <summary>
    /// 空中金币的慢速自转与轻浮动。金币只是视觉件：不挂 Collider、不参与物理，
    /// 平台上的金币把 bob 关掉，高度交给 <see cref="CoinPlatformFloat"/> 的波面。
    /// </summary>
    public sealed class SpinningCoin : MonoBehaviour
    {
        [SerializeField] float degreesPerSecond = 18f;
        [SerializeField] float bobAmplitude = 0.03f;
        [SerializeField] float bobSpeed = 0.8f;

        Vector3 _baseLocalPosition;
        float _phase;

        public void Configure(float degrees, float bob)
        {
            degreesPerSecond = degrees;
            bobAmplitude = bob;
        }

        void Awake()
        {
            _baseLocalPosition = transform.localPosition;
            _phase = Mathf.Abs(transform.position.x * 1.7f + transform.position.z * 2.3f)
                     % (Mathf.PI * 2f);
        }

        void Update()
        {
            transform.Rotate(0f, degreesPerSecond * Time.deltaTime, 0f, Space.Self);
            if (bobAmplitude <= 0f)
                return;
            Vector3 p = _baseLocalPosition;
            p.y += Mathf.Sin(Time.time * bobSpeed + _phase) * bobAmplitude;
            transform.localPosition = p;
        }
    }
}
