using UnityEngine;

namespace CheckersBrawl.Battle.Terrain
{
    /// <summary>
    /// 从关卡实际平台模型挑选可站面网格并挂碰撞代理（子物体 + MeshCollider，落到
    /// <see cref="BattleLayers.Terrain"/> 层）。碰撞几何直接等于玩家看到的平台造型，
    /// 支持任意形状与叠放；不改视觉对象所在层（小地图仍只看 MinimapWorld 层的陈设）。
    /// </summary>
    public static class TerrainSurfaceRules
    {
        const string ProxyName = "TerrainCollider";

        public static bool IsWalkableSurface(int levelNumber, string objectName)
        {
            if (string.IsNullOrEmpty(objectName))
                return false;

            switch (levelNumber)
            {
                case 1: // 云端漫步：云台合并网格
                    return objectName == Rendering.Pixelart.CloudSeaPath.PlatformsObjectName;
                case 2: // 巨宝石金币岛：主岛与平台板
                    return objectName.StartsWith("CoinIsland")
                        || objectName.StartsWith("GemSlab")
                        || objectName.StartsWith("AirCoinPlatform");
                case 3: // 机械标准件示范：场地地砖与天桥
                    return objectName.StartsWith("Yard_Tile")
                        || objectName.StartsWith("Yard_Catwalk")
                        || objectName.StartsWith("Yard_BridgeStub");
                case 4: // 机械机关展示场：地砖与舞台
                    return objectName.StartsWith("Prop_Tile")
                        || objectName.StartsWith("Anim_Stage");
                default:
                    return objectName.Contains("Platform")
                        || objectName.Contains("Ground")
                        || objectName.Contains("Tile");
            }
        }

        /// <summary>给实例子树里的可站面网格补上碰撞代理。重复调用幂等。</summary>
        public static int EnsureColliders(GameObject instance, int levelNumber)
        {
            if (instance == null)
                return 0;

            int count = 0;
            MeshFilter[] filters = instance.GetComponentsInChildren<MeshFilter>(true);
            for (int i = 0; i < filters.Length; i++)
            {
                MeshFilter filter = filters[i];
                if (filter.sharedMesh == null)
                    continue;
                if (!IsWalkableSurface(levelNumber, filter.gameObject.name))
                    continue;

                Transform parent = filter.transform;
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
                collider.sharedMesh = filter.sharedMesh;
                collider.convex = false;
                count++;
            }
            return count;
        }
    }
}
