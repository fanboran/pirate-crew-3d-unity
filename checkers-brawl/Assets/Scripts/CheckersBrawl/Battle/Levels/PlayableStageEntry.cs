using CheckersBrawl.Data.Levels;
using UnityEngine;

namespace CheckersBrawl.Battle.Levels
{
    /// <summary>独立关卡场景的编辑器总览和实际对局共用同一份关卡。Play 前不激活 BattleRig。</summary>
    [DisallowMultipleComponent]
    public sealed class PlayableStageEntry : MonoBehaviour
    {
        public LevelDefinition level;
        public GameObject editorOnly;
        public GameObject battle;

        void Awake()
        {
            if (level == null || battle == null || !PendingLevel.SetPending(level.Data.levelNumber))
            {
                Debug.LogError("独立关卡没有登记关卡数据或 BattleRig。", this);
                return;
            }
            if (editorOnly != null) editorOnly.SetActive(false);
            RenderSettings.sun = battle.GetComponentInChildren<Light>(true);
            battle.SetActive(true);
        }
    }
}
