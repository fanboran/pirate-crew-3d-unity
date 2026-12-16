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
        /// <summary>
        /// 宝藏爆发：宝石台居中，金/铁锭按固定种子从台面向上炸开，金币与小宝石混在堆里。
        ///
        /// 【金属必须走游戏本体材质】GoldIngot.fbx 自带材质不可用；用
        /// <c>GemIsland_Gold</c> / <c>GemIsland_Iron</c>（PixelMetal：金属硬高光 + 棱边 +
        /// 抖动沙点）配宝藏点光，才有参考库里那种反光花纹。平涂 toon 材质不会有。
        /// </summary>
        static void PlaceTreasureBurst()
        {
            GameObject gem = SpawnModel(GemSlabPath, new Vector3(0f, StageY, 0f), Vector3.zero, 0.3f);
            if (gem != null)
            {
                gem.name = "GemSlab";
                // 台面碰撞板：金币/宝石落在台上（本地单位，根 scale 0.3 → 5.4×0.6×3.6m）。
                var slabBox = gem.AddComponent<BoxCollider>();
                slabBox.center = new Vector3(0f, -1f, 0f);
                slabBox.size = new Vector3(18f, 2f, 12f);
                Bounds slabBounds = ComputeBounds(gem);
                Debug.Log("[PosterStudioSetup] 宝石台包围盒 尺寸 " + slabBounds.size.ToString("F2")
                    + " 顶面 y=" + slabBounds.max.y.ToString("F2")
                    + " 底面 y=" + slabBounds.min.y.ToString("F2"));
            }

            Material gold = PosterGoldMaterial();
            Material iron = PosterIronMaterial();
            Material coinGold = GetOrCreateCoinGold();
            if (gold == null || iron == null)
                Debug.LogWarning("[PosterStudioSetup] 缺金属材质：" + GoldMaterialPath + " / " + IronMaterialPath);

            var props = new GameObject("TreasureProps").transform;
            var rng = new System.Random(ScatterSeed);

            // 金/铁锭：三档层高、平躺成堆。每根按世界包围盒把底边放到层面上，
            // 不让任何一角插进宝石板；不挂刚体（摆位即成品），金币/宝石再落上去。
            for (int i = 0; i < 12; i++)
            {
                int layer = 0;
                bool isIron = i % 4 == 3;
                float angle = (float)(rng.NextDouble() * Mathf.PI * 2.0);
                float radiusMax = 0.92f;
                float radius = Mathf.Sqrt((float)rng.NextDouble()) * radiusMax;
                // 首根放大成堆心主锭（参考图里有一根明显更大的金锭压住堆顶），其余随机。
                float barScale = i == 0 ? 0.86f : 0.55f + (float)rng.NextDouble() * 0.18f;
                var ingot = SpawnModel(GoldIngotPath,
                    new Vector3(Mathf.Cos(angle) * radius, StageY, Mathf.Sin(angle) * radius),
                    Vector3.zero,
                    barScale);
                if (ingot == null)
                    continue;
                ingot.name = (isIron ? "IronIngot_" : "GoldIngot_") + i;
                ingot.transform.rotation = TreasureBarRotation(rng);
                ingot.transform.SetParent(props, true);
                AssignMetal(ingot, isIron ? iron : gold);
                PlaceBarOnSlab(ingot, StageY + 0.002f);
                AddStaticBoxCollider(ingot);
            }

            // 台面外圈散落的锭：把金堆和两枚棋子连起来，读作"炸开后滑出去的"。
            for (int i = 0; i < 3; i++)
            {
                float angle = (float)(rng.NextDouble() * Mathf.PI * 2.0);
                float radius = 1.02f + (float)rng.NextDouble() * 0.28f;
                var ingot = SpawnModel(GoldIngotPath,
                    new Vector3(Mathf.Cos(angle) * radius, StageY, Mathf.Sin(angle) * radius),
                    Vector3.zero,
                    0.5f + (float)rng.NextDouble() * 0.14f);
                if (ingot == null)
                    continue;
                ingot.name = "SpillIngot_" + i;
                ingot.transform.rotation = TreasureBarRotation(rng);
                ingot.transform.SetParent(props, true);
                AssignMetal(ingot, i % 3 == 2 ? iron : gold);
                PlaceBarOnSlab(ingot, StageY + 0.002f);
                AddStaticBoxCollider(ingot);
            }

            // 空中飞起的少量锭：构图上的"爆发"，不参与落定。
            for (int i = 0; i < 2; i++)
            {
                float angle = (float)(rng.NextDouble() * Mathf.PI * 2.0);
                float radius = 1.5f + (float)rng.NextDouble() * 0.65f;
                float height = StageY + 0.85f + (float)rng.NextDouble() * 0.6f;
                var ingot = SpawnModel(GoldIngotPath,
                    new Vector3(Mathf.Cos(angle) * radius, height, Mathf.Sin(angle) * radius),
                    new Vector3(
                        (float)rng.NextDouble() * 360f,
                        (float)rng.NextDouble() * 360f,
                        (float)rng.NextDouble() * 360f),
                    0.5f + (float)rng.NextDouble() * 0.15f);
                if (ingot == null)
                    continue;
                ingot.name = "FlyingIngot_" + i;
                ingot.transform.SetParent(props, true);
                AssignMetal(ingot, i % 4 == 3 ? iron : gold);
            }

            AddCoins(props, coinGold, 130);
            AddTinyGems(props, CollectGemTemplates(), 22);
            PlaceTreasureLights();
        }

        /// <summary>
        /// 金条的落定姿态：平躺为主（只随机偏航 + 小俯仰），少数斜靠在邻锭上。
        /// </summary>
        static Quaternion TreasureBarRotation(System.Random rng)
        {
            float yaw = (float)rng.NextDouble() * 360f;
            float tilt = 4f + (float)rng.NextDouble() * 8f;
            float sign = rng.NextDouble() < 0.5 ? -1f : 1f;
            // 每五根有一根斜 20–38°，模拟搭在别块锭上的姿态。
            if (rng.NextDouble() < 0.2)
                tilt = 20f + (float)rng.NextDouble() * 18f;
            return Quaternion.Euler(tilt * sign, yaw, tilt * 0.6f * (sign > 0 ? -1f : 1f));
        }

        /// <summary>宝石台台面高度（世界 Y）。</summary>
        static float SlabTopY => StageY;

        /// <summary>按世界包围盒把锭的底边放到层面上，杜绝斜靠时一角插进台面。</summary>
        static void PlaceBarOnSlab(GameObject go, float surfaceY)
        {
            var renderer = go.GetComponentInChildren<Renderer>();
            if (renderer == null)
                return;
            go.transform.position += new Vector3(0f, surfaceY - renderer.bounds.min.y, 0f);
        }

        /// <summary>静态盒碰撞：金币/宝石落在锭上（盒取整体世界包围盒折算回本地空间）。</summary>
        static void AddStaticBoxCollider(GameObject go)
        {
            Bounds bounds = ComputeBounds(go);
            var box = go.AddComponent<BoxCollider>();
            Vector3 scale = go.transform.lossyScale;
            box.center = go.transform.InverseTransformPoint(bounds.center);
            box.size = new Vector3(
                bounds.size.x / Mathf.Max(Mathf.Abs(scale.x), 1e-4f),
                bounds.size.y / Mathf.Max(Mathf.Abs(scale.y), 1e-4f),
                bounds.size.z / Mathf.Max(Mathf.Abs(scale.z), 1e-4f));
        }

        /// <summary>
        /// 金币：与宝石板试点同款——扁圆柱（直径 0.16m）。四分之三铺成六层金币沙堆，
        /// 四分之一散在台面；金币从锭堆上方落下，落定金锭顶面和缝里，堆面才有
        /// "金币 + 金锭"的密度。
        /// </summary>
        static void AddCoins(Transform parent, Material gold, int count)
        {
            var root = new GameObject("Coins").transform;
            root.SetParent(parent, false);
            var rng = new System.Random(ScatterSeed + 7);
            for (int i = 0; i < count; i++)
            {
                bool scattered = i >= count * 3 / 4;
                float angle = (float)(rng.NextDouble() * Mathf.PI * 2.0);
                float radius;
                float y;
                if (scattered)
                {
                    radius = 1.3f + (float)rng.NextDouble() * 0.55f;
                    y = SlabTopY + 0.15f + (float)rng.NextDouble() * 0.25f;
                }
                else
                {
                    // 参考摆法的金币沙堆：六层密集叠在锭层顶上（半径随层收），
                    // 堆顶是一片亮金币面，锭的亮顶面从坡沿冒出来。出生点抬高一点，
                    // 进 Play 靠真物理落到锭上落定（参考摆法也是给金币挂刚体）。
                    int layer = i / 40;
                    float radiusMax = 0.72f - layer * 0.03f;
                    radius = Mathf.Sqrt((float)rng.NextDouble()) * radiusMax;
                    y = SlabTopY + 0.50f + layer * 0.03f + 0.15f + (float)rng.NextDouble() * 0.25f;
                }

                var coin = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                coin.name = "Coin_" + i;
                coin.transform.SetParent(root, false);
                coin.transform.position = new Vector3(Mathf.Cos(angle) * radius, y, Mathf.Sin(angle) * radius);
                coin.transform.rotation = Quaternion.Euler(0f, (i * 37f) % 360f, 0f);
                coin.transform.localScale = new Vector3(0.16f, 0.012f, 0.16f);
                var capsule = coin.GetComponent<Collider>();
                if (capsule != null)
                    Object.DestroyImmediate(capsule);
                AssignMetal(coin, gold);

                // 圆柱默认的胶囊碰撞体换成扁盒；刚体让金币真的落定。
                var box = coin.AddComponent<BoxCollider>();
                box.size = new Vector3(1f, 2f, 1f);
                var body = coin.AddComponent<Rigidbody>();
                body.mass = 0.05f;
                body.drag = 0.05f;
                body.angularDrag = 0.5f;
            }
        }

        /// <summary>小宝石模板 = 整颗宝石子树（body/棱线/外轮廓多层，同一材质族的完整切工）。</summary>
        sealed class GemPrototype
        {
            public GameObject go;
            public Bounds bounds;
        }

        /// <summary>
        /// 直接复制巨宝石金币岛（gem_map 画风试验场）平台上的 TinyGem 原件：pivot + 带本体材质的宝石网格，
        /// 尺寸/材质/层级保持关卡里的样子，不在副本上重算缩放或换材质。
        /// </summary>
        static List<GemPrototype> CollectGemTemplates()
        {
            var prototypes = new List<GemPrototype>();
            const string scenePath = "Assets/Scenes/Pixelart/PixelartGemMap.unity";
            Scene level;
            try
            {
                level = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Additive);
            }
            catch (System.Exception error)
            {
                Debug.LogWarning("[PosterStudioSetup] 打不开巨宝石金币岛场景，跳过小宝石: " + error.Message);
                return prototypes;
            }

            var holder = new GameObject("GemPrototypes");
            Scene active = SceneManager.GetActiveScene();
            var seen = new HashSet<string>();
            foreach (GameObject root in level.GetRootGameObjects())
            {
                foreach (Transform node in root.GetComponentsInChildren<Transform>(true))
                {
                    if (node.name != "TinyGem")
                        continue;
                    MeshFilter mesh = node.GetComponentInChildren<MeshFilter>(true);
                    string key = mesh != null && mesh.sharedMesh != null ? mesh.sharedMesh.name : node.name;
                    if (!seen.Add(key))
                        continue;
                    var copy = Object.Instantiate(node.gameObject);
                    copy.name = "TinyGemSrc_" + key;
                    SceneManager.MoveGameObjectToScene(copy, active);
                    copy.transform.SetParent(holder.transform, true);
                    MeshRenderer body = copy.GetComponentInChildren<MeshRenderer>(true);
                    Bounds bounds = ComputeBounds(copy);
                    Debug.Log("[PosterStudioSetup] 小宝石原件 " + key + " 材质="
                        + (body != null && body.sharedMaterial != null ? body.sharedMaterial.name : "?")
                        + " 尺寸 " + bounds.size.ToString("F2"));
                    prototypes.Add(new GemPrototype { go = copy, bounds = bounds });
                    if (prototypes.Count >= 10)
                        break;
                }
                if (prototypes.Count >= 10)
                    break;
            }

            EditorSceneManager.CloseScene(level, true);
            holder.SetActive(false);
            holder.hideFlags = HideFlags.HideInHierarchy;
            Debug.Log("[PosterStudioSetup] 小宝石原件 " + prototypes.Count + " 颗（巨宝石金币岛场景复制）");
            return prototypes;
        }

        /// <summary>合并包围盒（世界坐标）。</summary>
        static Bounds ComputeBounds(GameObject go)
        {
            Renderer[] renderers = go.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0)
                return new Bounds(go.transform.position, Vector3.one * 0.1f);
            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
                bounds.Encapsulate(renderers[i].bounds);
            return bounds;
        }

        /// <summary>
        /// 小宝石 = 巨宝石金币岛试验场 TinyGem 原件直接摆位：外圈台面随手撒，空中散几颗。
        /// 尺寸与材质都保持关卡里的样子，只设位置/朝向。
        /// </summary>
        static void AddTinyGems(Transform parent, List<GemPrototype> prototypes, int count)
        {
            if (prototypes.Count == 0)
                return;

            var root = new GameObject("TinyGems").transform;
            root.SetParent(parent, false);
            var rng = new System.Random(ScatterSeed + 13);
            int airCount = Mathf.Min(5, Mathf.Max(0, count / 4));
            int ringCount = Mathf.Max(1, count - airCount);
            for (int i = 0; i < count; i++)
            {
                GemPrototype prototype = prototypes[i % prototypes.Count];
                var go = Object.Instantiate(prototype.go, root, false);
                go.name = i < ringCount ? "TinyGem_" + i : "FloatingGem_" + i;
                go.SetActive(true);

                if (i < ringCount)
                {
                    // 台面外圈随手撒：前四颗钉在镜头能读到的空台面前缘，其余拒绝采样，
                    // 避开金币堆（半径 1.5m 内）和两枚站棋（0.5m 内）。
                    Vector2[] spots =
                    {
                        new Vector2(0.80f, 1.45f), new Vector2(1.75f, 0.85f),
                        new Vector2(-1.95f, 1.05f), new Vector2(2.15f, -0.35f),
                    };
                    float x, z;
                    if (i < spots.Length)
                    {
                        x = spots[i].x;
                        z = spots[i].y;
                    }
                    else
                    {
                        do
                        {
                            x = ((float)rng.NextDouble() * 2f - 1f) * 2.45f;
                            z = ((float)rng.NextDouble() * 2f - 1f) * 1.65f;
                        }
                        while (x * x + z * z < 1.5f * 1.5f
                            || (new Vector2(x + 1.0f, z - 0.5f)).sqrMagnitude < 0.25f
                            || (new Vector2(x - 1.25f, z + 0.4f)).sqrMagnitude < 0.25f);
                    }
                    go.transform.position = new Vector3(x, StageY, z);
                    // 按实测世界包围盒把底边贴到台面。
                    Bounds placed = ComputeBounds(go);
                    go.transform.position += Vector3.up * (StageY + 0.001f - placed.min.y);
                }
                else
                {
                    // 空中：钉几颗在台前上空（镜头读得到），其余按方位散开、高度错落。
                    Vector3[] airSpots =
                    {
                        new Vector3(1.35f, StageY + 1.20f, 1.55f),
                        new Vector3(-0.55f, StageY + 1.60f, 1.85f),
                        new Vector3(0.35f, StageY + 0.90f, 2.30f),
                    };
                    int airIndex = i - ringCount;
                    if (airIndex < airSpots.Length)
                    {
                        go.transform.position = airSpots[airIndex];
                    }
                    else
                    {
                        float angle = (float)(rng.NextDouble() * Mathf.PI * 2.0);
                        float radius = 1.9f + (float)rng.NextDouble() * 0.9f;
                        go.transform.position = new Vector3(
                            Mathf.Cos(angle) * radius,
                            StageY + 0.8f + (float)rng.NextDouble() * 1.0f,
                            Mathf.Sin(angle) * radius);
                    }
                    go.transform.rotation = Quaternion.Euler(
                        (float)rng.NextDouble() * 360f,
                        (float)rng.NextDouble() * 360f,
                        (float)rng.NextDouble() * 360f);
                }

                if (i == 0)
                {
                    Bounds world = ComputeBounds(go);
                    Debug.Log("[PosterStudioSetup] 小宝石0 世界包围盒 " + world.size.ToString("F3")
                        + " 中心 " + world.center.ToString("F2")
                        + "（台面 StageY=" + StageY.ToString("F2") + "）");
                }
            }
        }

        /// <summary>宝藏点光：PixelMetal 的金属闪点来自每盏灯的独立硬高光（参考摆法同款）。</summary>
        static void PlaceTreasureLights()
        {
            // 平顶反光补光：方向光放在与相机相反的方位、同样的 30° 仰角，视线与它关于
            // 顶面法线对称——所有平躺锭/币的顶面整片落进高光瓣，才读得出参考库的亮金。
            // 额外灯上限有限，这一盏必须占位，所以点光只留两盏做变化。
            var fill = new GameObject("TreasureFillLight");
            var fillLight = fill.AddComponent<Light>();
            fillLight.type = LightType.Directional;
            fillLight.color = new Color(1f, 0.84f, 0.52f, 1f);
            fillLight.intensity = 1.0f;
            fillLight.shadows = LightShadows.None;
            fill.transform.rotation = Quaternion.LookRotation(
                new Vector3(0.6124f, -0.5f, 0.6124f));

            float y = StageY + 2.6f;
            AddPointLight(new Vector3(2.8f, y, 2.2f), new Color(1f, 0.784f, 0f, 1f), 8f, 12f);
            AddPointLight(new Vector3(-3.2f, y - 0.4f, 1.8f), new Color(0.915f, 0.703f, 0.591f, 1f), 7f, 12f);
        }

        static void AddPointLight(Vector3 position, Color color, float intensity, float range)
        {
            var go = new GameObject("TreasureLight");
            go.transform.position = position;
            var light = go.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = color;
            light.intensity = intensity;
            light.range = range;
            light.shadows = LightShadows.None;
        }

        /// <summary>
        /// 海报专用金属副本：原材质 metallic 0.8 按宝石岛日光的顶面构图配置，海报的主光角度
        /// 不同，平躺锭整面接不满高光会读成深褐；副本按海报光照配置金属度并压深底色，
        /// 描边保持开启。原材质保持游戏口径不动。
        /// </summary>
        static Material PosterGoldMaterial()
        {
            return GetOrCreatePosterToonMetal(PosterGoldPath,
                new Color(1f, 0.80f, 0.34f, 1f),
                new Color(1f, 0.94f, 0.60f, 1f),
                new Color(0.62f, 0.42f, 0.12f, 1f));
        }

        static Material PosterIronMaterial()
        {
            return GetOrCreatePosterToonMetal(PosterIronPath,
                new Color(0.70f, 0.76f, 0.84f, 1f),
                new Color(0.92f, 0.96f, 1f, 1f),
                new Color(0.34f, 0.40f, 0.50f, 1f));
        }

        /// <summary>乱「乚」的宝石段：平色蓝宝石三档色带。晶体烘焙材质按整颗宝石的
        /// 晶面 UV 取样，贴到字的平正面上会碎成噪点；这里用 ToonLit 三档出干净宝石面。</summary>
        static Material PosterGemMaterial()
        {
            return GetOrCreatePosterToonMetal("Assets/Art/Materials/Crystal/PosterTitleGem.mat",
                new Color(0.06f, 0.16f, 0.95f, 1f),
                new Color(0.48f, 0.66f, 1f, 1f),
                new Color(0.02f, 0.03f, 0.32f, 1f));
        }

        /// <summary>
        /// 海报金属副本：用 ToonLit（三档色带 + 抖动）出参考图那种"亮顶面 / 暗侧面"的
        /// 平面金，不走 PixelMetal 的环境反射——海报的主光角度与宝石岛不同，金属反射会把
        /// 锭打成铜红或橄榄色。从既有 ToonLit 材质复制，贴图/关键字齐全。
        /// 原游戏材质保持不动；目标是 <paramref name="targetPath"/> 的离屏素材。
        /// </summary>
        static Material GetOrCreatePosterToonMetal(string targetPath, Color baseColor, Color bright, Color dark)
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(targetPath);
            if (mat == null)
            {
                if (AssetDatabase.CopyAsset("Assets/Art/Materials/CloudSea/Cloud_Bone.mat", targetPath) == false)
                {
                    Debug.LogWarning("[PosterStudioSetup] 金属副本创建失败：" + targetPath);
                    return null;
                }
                mat = AssetDatabase.LoadAssetAtPath<Material>(targetPath);
            }
            if (mat != null)
            {
                mat.SetColor(MaterialProps.BaseColor, baseColor);
                mat.SetColor(MaterialProps.Color2, bright);
                mat.SetColor(MaterialProps.Color3, dark);
                mat.SetFloat(MaterialProps.NoOutline, 0f);
                EditorUtility.SetDirty(mat);
                AssetDatabase.SaveAssets();
            }
            return mat;
        }

        /// <summary>
        /// 金币专用金材质：与金锭同源，但金币太小、屏后描边会糊成一圈黑边——复制一份
        /// 把 `_NoOutline` 设回 1；金属度降一档让漫反射拾起底色，金币才不会读成褐色豆子。
        /// 每次构建都重贴参数，防止旧副本带着旧数值。
        /// </summary>
        static Material GetOrCreateCoinGold()
        {
            Material mat = GetOrCreatePosterToonMetal(CoinMaterialPath,
                new Color(1f, 0.84f, 0.40f, 1f),
                new Color(1f, 0.96f, 0.64f, 1f),
                new Color(0.66f, 0.46f, 0.14f, 1f));
            if (mat != null)
            {
                mat.SetFloat(MaterialProps.NoOutline, 1f);   // 金币太小，屏后描边会糊成一圈黑边
                EditorUtility.SetDirty(mat);
                AssetDatabase.SaveAssets();
            }
            return mat;
        }

        /// <summary>给网格所有子材质槽统一换上金属材质（锭/币是多子网格网格）。</summary>
        static void AssignMetal(GameObject go, Material material)
        {
            if (material == null)
                return;
            foreach (Renderer renderer in go.GetComponentsInChildren<Renderer>(true))
            {
                int slots = Mathf.Max(1, renderer.sharedMaterials.Length);
                var materials = new Material[slots];
                for (int i = 0; i < slots; i++)
                    materials[i] = material;
                renderer.sharedMaterials = materials;
            }
        }

    }
}
