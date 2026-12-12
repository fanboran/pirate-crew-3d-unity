using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using CheckersBrawl.Battle;
using CheckersBrawl.Core;
using CheckersBrawl.Rendering;
using CheckersBrawl.Rendering.Pixelart;
using CheckersBrawl.Rendering.PostLine;
using CheckersBrawl.SceneArt;
using CheckersBrawl.SceneArt.CloudSea;
using MaterialProps = CheckersBrawl.Rendering.RenderGlobals.MaterialProps;
namespace CheckersBrawl.EditorTools
{
    public static partial class PosterStudioSetup
    {
        static void PlacePieces()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CrewPrefabPath);
            if (prefab == null)
            {
                Debug.LogError("[PosterStudioSetup] 找不到棋子预制体: " + CrewPrefabPath);
                return;
            }

            // 无重力姿势：红棋站上金堆顶（全场最高点），蓝棋站在台面前缘的空处——
            // 一个称王、一个刚爬上台，不对峙、不站军姿。脚底贴台面/堆顶，不做悬空。
            // 不写 localScale：Crew 预制体根缩放 0.5 即游戏内原始单位（2.03m 高），
            // 改写它会改变单位世界尺寸（像素游戏里等于改颗粒精度）。
            SpawnPiece(prefab, "Piece_Red", new Vector3(-1.0f, StageY + PieceFootOffset, 0.5f),
                new Vector3(18f, 12f, -10f), TeamRed);
            SpawnPiece(prefab, "Piece_Blue", new Vector3(1.25f, StageY + PieceFootOffset, -0.4f),
                new Vector3(-22f, -18f, 8f), TeamBlue);
        }

        /// <summary>
        /// 背景 = 云海场景的那面程序化海。从 CloudWalk 成品套件实例化，只留
        /// 海面 / 海床 / 水下生态（鱼群、水草、珊瑚），云台/瀑布/云/雨全删；
        /// 再把几群鱼挪到宝石台周围的清水里，让它们落进海报背景。
        /// </summary>
        static void PlaceOceanBackdrop()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CloudWalkPath);
            if (prefab == null)
            {
                Debug.LogWarning("[PosterStudioSetup] 缺失云海套件: " + CloudWalkPath);
                return;
            }

            var kit = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            kit.name = "CloudSea";

            // 雨不属于海面：天气组件整件删掉（否则雨丝会落进取景）。
            foreach (CloudSeaWeather weather in kit.GetComponentsInChildren<CloudSeaWeather>(true))
                Object.DestroyImmediate(weather);
            // 岛影组件把主光强制成硬阴影 + 强度 1（海面岛影两档用）；云台已删、没有岛，
            // 留着只会把金属的背光面压成深棕——一起去掉，阴影交回给海报自己的柔光配置。
            foreach (SceneSunShadow shadow in kit.GetComponentsInChildren<SceneSunShadow>(true))
                Object.DestroyImmediate(shadow);

            PruneNonSea(kit.transform);
            // 大件生物在近景会变成突兀的彩色大块；只留鱼群、龟/河豚与贴底小件。
            PruneCreatureSpecies(kit.transform, "Sword", "Manta", "Jelly", "Octopus", "Seahorse",
                "Anemone");

            // 水位对齐：套件海面顶就是它的死亡线（-0.4m），把整棵套件平移到本场景水位。
            if (TryFindSeaSurface(kit.transform, out Renderer surface))
            {
                float lift = SeaLevelY - surface.bounds.max.y;
                kit.transform.position += new Vector3(0f, lift, 0f);
                Debug.Log("[PosterStudioSetup] 云海海面 bounds=" + surface.bounds.size.ToString("F1")
                    + " 水位抬升 " + lift.ToString("F2") + "m");
            }
            else
            {
                Debug.LogWarning("[PosterStudioSetup] 云海套件里没找到海面 "
                    + CloudSeaPath.SeaSurfaceObjectName);
            }

            RelocateFishSchools(kit.transform);

            // 右下角云彩（参考图那版的构图配重）：云场套件缩到画幅一角，白瓣读出六边形云。
            SpawnCloudCluster(new Vector3(-1.2f, 2.3f, 5.4f), 24f, 0.16f);
            SpawnCloudCluster(new Vector3(-3.0f, 2.7f, 7.0f), -36f, 0.18f);
        }

        /// <summary>云场套件（CloudField）当近景云团：整套缩放后摆在右下角。</summary>
        static void SpawnCloudCluster(Vector3 position, float yaw, float scale)
        {
            GameObject clouds = SpawnModel(CloudFieldPath, position, new Vector3(0f, yaw, 0f),
                scale);
            if (clouds != null)
                clouds.name = "BackdropClouds";
        }

        /// <summary>
        /// 大件生物（旗鱼/魔鬼鱼/水母/章鱼/海马）在近景会变成突兀的彩色大块；
        /// 只留鱼群、龟/河豚和贴底小件，背景才安静。物种名在
        /// <see cref="CloudSeaCreatureSpecies"/> 表里，对象名契约同表。
        /// </summary>
        static void PruneCreatureSpecies(Transform root, params string[] species)
        {
            Transform[] all = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                Transform node = all[i];
                if (node == null || !node.name.StartsWith(CloudSeaPath.CreaturePrefix))
                    continue;
                string rest = node.name.Substring(CloudSeaPath.CreaturePrefix.Length);
                int split = rest.IndexOf('_');
                string key = split < 0 ? rest : rest.Substring(0, split);
                if (System.Array.IndexOf(species, key) >= 0)
                    Object.DestroyImmediate(node.gameObject);
            }
        }

        /// <summary>海面族对象名：海面/海床/海底生态/气泡/水下生物/远景云团；其余（云台、瀑布、海鸥）不进海报。</summary>
        static bool IsSeaObjectName(string name)
        {
            return name.StartsWith("Cloud_Sea_")
                || name.StartsWith("Cloud_Seabed")
                || name.StartsWith("Cloud_Bubbles_")
                || name.StartsWith("Cloud_Creature_")
                || name.StartsWith("Cloud_Far_");
        }

        static bool SubtreeHasSea(Transform node)
        {
            if (IsSeaObjectName(node.name))
                return true;
            for (int i = 0; i < node.childCount; i++)
            {
                if (SubtreeHasSea(node.GetChild(i)))
                    return true;
            }
            return false;
        }

        /// <summary>自底向上裁掉不含海面族后代的子树（保留承载它们的空组）。</summary>
        static void PruneNonSea(Transform root)
        {
            for (int i = root.childCount - 1; i >= 0; i--)
            {
                Transform child = root.GetChild(i);
                if (SubtreeHasSea(child))
                    PruneNonSea(child);
                else
                    Object.DestroyImmediate(child.gameObject);
            }
        }

        static bool TryFindSeaSurface(Transform root, out Renderer surface)
        {
            foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer.gameObject.name == CloudSeaPath.SeaSurfaceObjectName)
                {
                    surface = renderer;
                    return true;
                }
            }
            surface = null;
            return false;
        }

        /// <summary>
        /// 云海鱼群的巡游中心 = 对象自身的 localPosition（CloudSeaLife 在 Start 里读），
        /// 海报取景只有几米宽，把几群鱼挪到宝石台周围的清水里，背景里才看得到鱼。
        /// 鱼深保持套件原值（水面下约 0.8m），不重写 Y。
        /// </summary>
        static void RelocateFishSchools(Transform root)
        {
            // 锚点按屏幕系摆：相机在 +X+Z，画面深处是 -X-Z，画面右是 -X+Z。
            // 八群鱼各自一个落点：小丑鱼/蓝吊/黄吊/银鱼都要进画面。
            Vector3[] spots =
            {
                new Vector3(-2.4f, 0f, -3.4f),
                new Vector3(1.8f, 0f, -3.8f),
                new Vector3(-4.6f, 0f, 0.2f),
                new Vector3(3.6f, 0f, 0.4f),
                new Vector3(0.4f, 0f, -5.6f),
                new Vector3(-1.4f, 0f, 3.0f),
                new Vector3(4.6f, 0f, -1.8f),
                new Vector3(-5.6f, 0f, -2.2f),
            };
            int index = 0;
            foreach (Transform node in root.GetComponentsInChildren<Transform>(true))
            {
                bool school = node.name.StartsWith("Cloud_Creature_")
                    && (node.name.Contains("Clownfish") || node.name.Contains("Tang")
                        || node.name.Contains("Bait"));
                if (!school)
                    continue;
                if (index >= spots.Length)
                    break;
                Vector3 spot = spots[index++];
                node.position = new Vector3(spot.x, node.position.y, spot.z);
                Debug.Log("[PosterStudioSetup] 挪鱼群 " + node.name + " → " + spot.ToString("F1"));
            }
        }

        /// <summary>海报专用亮金材质（不改游戏内 GemIsland_Gold 资产），首次生成后复用。</summary>
        static GameObject SpawnModel(string path, Vector3 position, Vector3 euler, float scale)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null)
            {
                Debug.LogWarning("[PosterStudioSetup] 缺失素材: " + path);
                return null;
            }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            go.transform.position = position;
            go.transform.rotation = Quaternion.Euler(euler);
            go.transform.localScale = Vector3.one * scale;
            foreach (Collider collider in go.GetComponentsInChildren<Collider>(true))
                Object.DestroyImmediate(collider);
            return go;
        }

        static void SpawnPiece(GameObject prefab, string name, Vector3 position, Vector3 euler,
            Color tint)
        {
            var piece = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            piece.name = name;
            piece.transform.position = position;
            piece.transform.rotation = Quaternion.Euler(euler);
            // 保留预制体实例的原始缩放（Crew 根 0.5 = 游戏内单位尺寸）。

            // 摄影场景是静态摆拍：运行时逻辑（会按队伍重写颜色、播动画）一律关掉。
            foreach (MonoBehaviour behaviour in piece.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (behaviour != null)
                    behaviour.enabled = false;
            }

            // 纯静态摆拍：摘掉刚体与碰撞，否则棋子会在重力下逐档下坠（出图时每档落一截）。
            // 嵌套预制体实例上的组件删除不一定落盘，所以同时把刚体改成运动学（属性覆盖会存档）。
            foreach (Rigidbody body in piece.GetComponentsInChildren<Rigidbody>(true))
            {
                body.useGravity = false;
                body.isKinematic = true;
                Object.DestroyImmediate(body);
            }
            foreach (Collider collider in piece.GetComponentsInChildren<Collider>(true))
                Object.DestroyImmediate(collider);

            // 只染 Body，保留 Head 的木色（对应 UnitOutlineBinder 的 tintRenderers 口径）。
            // 直接换阵营烤漆材质（MPB 在某些 Body 变体上会被材质默认红盖掉）。
            string crewPath = tint == TeamRed
                ? "Assets/Pixelart/Materials/MechDemo_Crew_Red.mat"
                : "Assets/Pixelart/Materials/MechDemo_Crew_Blue.mat";
            Material crewBody = AssetDatabase.LoadAssetAtPath<Material>(crewPath);
            foreach (Renderer renderer in piece.GetComponentsInChildren<Renderer>(true))
            {
                if (!renderer.name.Contains("Body"))
                    continue;
                if (crewBody != null)
                {
                    renderer.sharedMaterial = crewBody;
                    continue;
                }
                var block = new MaterialPropertyBlock();
                renderer.GetPropertyBlock(block);
                block.SetColor(MaterialProps.BaseColor, tint);
                renderer.SetPropertyBlock(block);
            }

            LogBounds(piece);
        }

    }
}
