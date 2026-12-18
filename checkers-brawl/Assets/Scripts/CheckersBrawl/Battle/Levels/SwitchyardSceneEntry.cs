using CheckersBrawl.Data.Levels;
using UnityEngine;

namespace CheckersBrawl.Battle.Levels
{
    /// <summary>独立场景编辑时显示整幅图；运行时先预约同一份关卡，再唤醒原生 BattleRig。</summary>
    [DisallowMultipleComponent]
    public sealed class SwitchyardSceneEntry : MonoBehaviour
    {
        public LevelDefinition level;
        public GameObject preview;
        public GameObject runtime;

        void Awake()
        {
            if (level == null || runtime == null || !PendingLevel.SetPending(level.Data.levelNumber))
            {
                Debug.LogError("[Switchyard] 关卡或战斗载体没有接入。", this);
                return;
            }
            if (preview != null) preview.SetActive(false);
            RenderSettings.sun = runtime.GetComponentInChildren<Light>(true);
            runtime.SetActive(true);
        }
    }
}
