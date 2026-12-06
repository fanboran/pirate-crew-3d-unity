using UnityEngine;

namespace CheckersBrawl.Battle
{
    /// <summary>
    /// 投掷物视觉子件的自转（金币翻面、炸弹慢慢滚）。挂在 prefab 的模型子节点上，
    /// 根 Rigidbody 锁旋转，物理姿态不受影响。
    /// </summary>
    public sealed class SpinningProjectileVisual : MonoBehaviour
    {
        [SerializeField] float degreesPerSecond = 120f;
        [SerializeField] Vector3 axis = Vector3.up;

        public void Configure(float degrees, Vector3 rotationAxis)
        {
            degreesPerSecond = degrees;
            axis = rotationAxis;
        }

        void Update()
        {
            if (Mathf.Approximately(degreesPerSecond, 0f))
                return;
            transform.Rotate(axis, degreesPerSecond * Time.deltaTime, Space.Self);
        }
    }
}
