using System.Collections.Generic;
using UnityEngine;

namespace CheckersBrawl.SceneArt
{
    /// <summary>
    /// 金币构成的浮空平台：整台缓慢上下浮；单位落上来时金币面按径向波起波，
    /// 站在上面的刚体额外上下浮动。碰撞面是 BoxCollider，金币本身只是视觉件。
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public sealed class CoinPlatformFloat : MonoBehaviour
    {
        [SerializeField] float bobAmplitude = 0.22f;
        [SerializeField] float bobSpeed = 0.9f;
        [SerializeField] float waveAmplitude = 0.16f;
        [SerializeField] float waveSpeed = 3.2f;
        [SerializeField] float waveLength = 2.2f;
        [SerializeField] float riderExtraBob = 0.35f;
        [SerializeField] float riderBobSpeed = 1.6f;

        Transform[] _coins;
        Vector3[] _coinBase;
        Vector3 _baseWorldPosition;
        Rigidbody _body;
        Rigidbody _rider;
        float _impact;

        void Awake()
        {
            _body = GetComponent<Rigidbody>();
            _baseWorldPosition = transform.position;

            var coins = new List<Transform>();
            for (int i = 0; i < transform.childCount; i++)
            {
                Transform child = transform.GetChild(i);
                if (child.GetComponent<SpinningCoin>() != null)
                    coins.Add(child);
            }
            _coins = coins.ToArray();
            _coinBase = new Vector3[_coins.Length];
            for (int i = 0; i < _coins.Length; i++)
                _coinBase[i] = _coins[i].localPosition;
        }

        void FixedUpdate()
        {
            float bob = Mathf.Sin(Time.time * bobSpeed) * bobAmplitude * (1f + 0.35f * _impact);
            Vector3 target = _baseWorldPosition + Vector3.up * bob;
            if (_body != null)
                _body.MovePosition(target);
            else
                transform.position = target;

            if (_rider == null)
                return;
            Vector3 v = _rider.velocity;
            v.y = Mathf.Sin(Time.time * riderBobSpeed) * riderExtraBob * (0.5f + _impact);
            _rider.velocity = new Vector3(v.x, v.y, v.z);
        }

        void Update()
        {
            _impact = Mathf.MoveTowards(_impact, 0f, Time.deltaTime * 0.6f);
            float t = Time.time;
            for (int i = 0; i < _coins.Length; i++)
            {
                Vector3 p = _coinBase[i];
                float distance = new Vector2(p.x, p.z).magnitude;
                p.y += Mathf.Sin(t * waveSpeed - distance * waveLength)
                       * waveAmplitude * (0.35f + _impact);
                _coins[i].localPosition = p;
            }
        }

        void OnCollisionEnter(Collision collision)
        {
            Rigidbody other = collision.rigidbody;
            if (other == null || other == _body)
                return;
            _rider = other;
            _impact = Mathf.Clamp01(_impact + 0.8f);
        }

        void OnCollisionExit(Collision collision)
        {
            if (collision.rigidbody == _rider)
                _rider = null;
        }
    }
}
