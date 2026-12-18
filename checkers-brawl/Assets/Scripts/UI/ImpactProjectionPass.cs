using UnityEngine;

namespace CheckersBrawl.UI
{
    // 只把世界坐标 → HUD 的最后一步排到主镜 LateUpdate 之后。
    // 不改变 BattleHud 的 Awake、输入处理或事件订阅时序，每帧仍只排版一次。
    [DisallowMultipleComponent, DefaultExecutionOrder(100)]
    internal sealed class ImpactProjectionPass : MonoBehaviour
    {
        internal BattleHud Owner;

        void LateUpdate()
        {
            if (Owner != null && Owner.isActiveAndEnabled) Owner.PresentImpacts();
        }
    }
}
