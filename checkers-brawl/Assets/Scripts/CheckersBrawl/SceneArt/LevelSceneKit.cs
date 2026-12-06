using UnityEngine;

namespace CheckersBrawl.SceneArt
{
    /// <summary>
    /// 一关场景套件的资产宿主（<c>Assets/Data/Levels/SceneKits/&lt;套件键&gt;.asset</c>）。
    /// 由 <c>SceneKitBakeRegistry</c> 写出与维护；运行时经 <see cref="LevelSceneKitCatalog"/> 取用，不直接引用。
    /// </summary>
    public sealed class LevelSceneKit : ScriptableObject
    {
        public LevelSceneKitData data = new LevelSceneKitData();
    }
}
