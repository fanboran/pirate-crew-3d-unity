using CheckersBrawl.Data.Levels;
using UnityEngine;

namespace CheckersBrawl.Battle.Levels
{
    /// <summary>编辑器显示全图；播放时只保留由战斗载体按关卡数据实例化的一套地形。</summary>
    [DisallowMultipleComponent]
    public sealed class SandRiftSceneEntry : MonoBehaviour
    {
        public LevelDefinition level;
        public GameObject preview;
        public GameObject runtime;

        void Awake()
        {
            if (level == null || runtime == null || !PendingLevel.SetPending(level.Data.levelNumber))
            {
                Debug.LogError("[SandRift] 找不到《鸣沙悬日》的关卡资产或战斗入口。", this);
                return;
            }
            if (preview != null) preview.SetActive(false);
            RenderSettings.sun = runtime.GetComponentInChildren<Light>(true);
            runtime.SetActive(true);
        }
    }
}
