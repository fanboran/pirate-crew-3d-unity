using UnityEngine;

namespace CheckersBrawl.Battle.Terrain
{
    /// <summary>
    /// 可站面声明：挂在内容 prefab 的平台 / 地砖对象上，运行时
    /// <see cref="TerrainSurfaceRules.EnsureColliders(GameObject)"/> 据此生成 Terrain 层 MeshCollider 代理。
    /// 可站面集合因此是 prefab 内的显式数据，不依赖运行时按关卡号或对象名猜网格；
    /// 新增关卡只要在烘焙内容 prefab 时给可站面对象挂本组件即可。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TerrainSurfaceMarker : MonoBehaviour
    {
        [Tooltip("可选：独立碰撞网格。为空时使用本物体 MeshFilter 的视觉网格；"
            + "复杂造型需要把视觉与碰撞解耦时，在此指定简化碰撞网格。")]
        public Mesh collisionMesh;

        [Tooltip("表面类型预留（0 = 普通可站面）；后续武器 / 物理与表面材质交互时消费。")]
        public int surfaceType;
    }
}
