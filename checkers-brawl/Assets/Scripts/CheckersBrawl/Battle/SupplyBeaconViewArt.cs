using UnityEngine;

namespace CheckersBrawl.Battle
{
    /// <summary>以一个 Resources 入口引用独立的图鉴原生预制，不复制模型、材质或玩法数据。</summary>
    public sealed class SupplyBeaconViewArt : ScriptableObject
    {
        [SerializeField] GameObject cloudReady, cloudTriggered;
        [SerializeField] GameObject dataReady, dataTriggered;
        [SerializeField] GameObject iceReady, iceTriggered;
        [SerializeField] GameObject canopy;

        internal const string ResourceKey = "GameplayProps/SupplyBeaconViewArt";
        internal enum Shell { Ceramic, Matrix, Ice }

        internal GameObject Canopy => canopy;

        internal GameObject Prefab(Shell form, bool triggered)
        {
            switch (form)
            {
                case Shell.Matrix: return triggered ? dataTriggered : dataReady;
                case Shell.Ice: return triggered ? iceTriggered : iceReady;
                default: return triggered ? cloudTriggered : cloudReady;
            }
        }
    }
}
