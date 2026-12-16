using UnityEngine;

namespace CheckersBrawl.Battle.Terrain
{
    /// <summary>
    /// 按内容 prefab 上的显式 <see cref="TerrainSurfaceMarker"/> 声明生成平台碰撞代理
    /// （子物体 + MeshCollider，落到 <see cref="BattleLayers.Terrain"/> 层）。
    /// 碰撞几何直接等于标记对象指定的网格（默认视觉网格，复杂造型可指定独立简化碰撞网格），
    /// 支持任意形状、叠放与悬挑；不改视觉对象所在层（小地图仍只看 MinimapWorld 层的陈设）。
    ///
    /// 运行时不按关卡号或对象名猜可站面：新增关卡只需在烘焙内容 prefab 时给可站面对象挂标记，
    /// 由项目级全关运行时地形门禁统一验证碰撞代理与出生点支撑。
    /// </summary>
    public static class TerrainSurfaceRules
    {
        const string ProxyName = "TerrainCollider";

        /// <summary>碰撞网格真源；编辑器出包门禁与运行时装配读取同一份引用。</summary>
        public static Mesh MeshFor(TerrainSurfaceMarker marker)
        {
            if (marker == null) return null;
            if (marker.collisionMesh != null) return marker.collisionMesh;
            MeshFilter filter = marker.GetComponent<MeshFilter>();
            return filter != null ? filter.sharedMesh : null;
        }

        /// <summary>给实例子树里带 <see cref="TerrainSurfaceMarker"/> 的网格补上碰撞代理。重复调用幂等。</summary>
        public static int EnsureColliders(GameObject instance)
        {
            if (instance == null)
                return 0;

            int count = 0;
            TerrainSurfaceMarker[] markers = instance.GetComponentsInChildren<TerrainSurfaceMarker>(true);
            for (int i = 0; i < markers.Length; i++)
            {
                TerrainSurfaceMarker marker = markers[i];
                Mesh mesh = MeshFor(marker);
                if (mesh == null)
                    continue;

                Transform parent = marker.transform;
                Transform existing = parent.Find(ProxyName);
                GameObject proxy;
                if (existing != null)
                {
                    proxy = existing.gameObject;
                }
                else
                {
                    proxy = new GameObject(ProxyName);
                    proxy.transform.SetParent(parent, false);
                    proxy.transform.localPosition = Vector3.zero;
                    proxy.transform.localRotation = Quaternion.identity;
                    proxy.transform.localScale = Vector3.one;
                }

                proxy.layer = BattleLayers.Terrain;
                MeshCollider collider = proxy.GetComponent<MeshCollider>();
                if (collider == null)
                    collider = proxy.AddComponent<MeshCollider>();
                collider.sharedMesh = mesh;
                collider.convex = false;
                count++;
            }
            return count;
        }
    }
}
