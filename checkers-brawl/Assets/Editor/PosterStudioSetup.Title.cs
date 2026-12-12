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
        [System.Serializable]
        sealed class TitleGlyph
        {
            public string name;
            /// <summary>字形字符（英文版节点名是 Glyph_00_C，按字符找 W/B/A 时用它）。</summary>
            public string charName;
            public float minX;
            public float minY;
            public float maxX;
            public float maxY;
        }

        [System.Serializable]
        sealed class TitleLetters
        {
            public float cell;
            public float glyphHeight;
            public float width;
            public float height;
            public float minX;
            public float minY;
            public float maxX;
            public float maxY;
            public TitleGlyph[] glyphs;
        }

        /// <summary>
        /// 标题装置：四个字是真正的 3D 字体网格（SimHei 轮廓挤压 3 格厚 + 倒角，Blender 无头生成）。
        /// 棋的「其」在网格上直接分机械烤漆材质；乱右侧「乚」分宝石材质、跳的足底分云材质。
        /// 斗整字不建网格：两点=红蓝棋子、竖=金币塔、横=金/铁锭。
        /// 像素化只发生在游戏相机最后一道滤镜里，不在造字阶段。
        /// </summary>
        /// <summary>标题语言：PC3D_POSTER_LANG=en 走英文版字骨（CHECKERS / BRAWL 两行）。</summary>
        public static bool EnglishTitle
            => System.Environment.GetEnvironmentVariable("PC3D_POSTER_LANG") == "en";

        /// <summary>标题字格 JSON 路径（中文/英文两套字骨）。</summary>
        public static string TitleJsonPath => EnglishTitle
            ? "Assets/Art/Models/SceneKit/PosterTitleLettersEn.json"
            : "Assets/Art/Models/SceneKit/PosterTitleLetters.json";

        static void BuildTitleWall()
        {
            string fbxPath = EnglishTitle
                ? "Assets/Art/Models/SceneKit/PosterTitleLettersEn.fbx"
                : "Assets/Art/Models/SceneKit/PosterTitleLetters.fbx";
            string jsonPath = TitleJsonPath;
            GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            TextAsset json = AssetDatabase.LoadAssetAtPath<TextAsset>(jsonPath);
            if (model == null || json == null)
            {
                Debug.LogWarning("[PosterStudioSetup] 缺标题字网格/字格 JSON：" + fbxPath + " / " + jsonPath);
                return;
            }
            TitleLetters data = JsonUtility.FromJson<TitleLetters>(json.text);
            if (data == null || data.glyphs == null || data.glyphs.Length == 0)
            {
                Debug.LogWarning("[PosterStudioSetup] 字格 JSON 解析失败：" + jsonPath);
                return;
            }

            var root = new GameObject("PosterTitle");
            root.AddComponent<OutlineGroup>();
            var letters = (GameObject)PrefabUtility.InstantiatePrefab(model);
            letters.name = "TitleLetters";
            letters.transform.SetParent(root.transform, false);

            // FBX 导入会把网格在 X 上镜像（Blender 右手→Unity 左手）：逐件复制网格、
            // X 取反并翻转三角序，字面才回到字体原设计；随后再逐字对齐。
            foreach (MeshFilter filter in letters.GetComponentsInChildren<MeshFilter>(true))
            {
                Mesh source = filter.sharedMesh;
                if (source == null)
                    continue;
                Mesh mirrored = Object.Instantiate(source);
                mirrored.name = source.name + "_Unmirrored";
                Vector3[] vertices = mirrored.vertices;
                for (int i = 0; i < vertices.Length; i++)
                    vertices[i].x = -vertices[i].x;
                mirrored.vertices = vertices;
                Vector3[] normals = mirrored.normals;
                for (int i = 0; i < normals.Length; i++)
                    normals[i].x = -normals[i].x;
                mirrored.normals = normals;
                int[] tris = mirrored.triangles;
                for (int i = 0; i < tris.Length; i += 3)
                {
                    int t = tris[i];
                    tris[i] = tris[i + 2];
                    tris[i + 2] = t;
                }
                mirrored.triangles = tris;
                mirrored.RecalculateBounds();
                filter.sharedMesh = mirrored;
            }

            // 逐字对齐：FBX 里每个字节点的原点/缩放和 Blender 字格不是一套坐标，
            // 按 JSON 的字格把每个 Glyph_字 单独缩放并居中，物体摆位才会严格落在字上。
            foreach (TitleGlyph g in data.glyphs)
            {
                Transform node = null;
                foreach (Transform child in letters.GetComponentsInChildren<Transform>(true))
                {
                    if (child.name == "Glyph_" + g.name || child.name == g.name)
                    {
                        node = child;
                        break;
                    }
                }
                if (node == null)
                {
                    Debug.LogWarning("[PosterStudioSetup] 字网格缺节点 Glyph_" + g.name);
                    continue;
                }
                Bounds gb = ComputeBounds(node.gameObject);
                float gs = (g.maxY - g.minY) / Mathf.Max(gb.size.y, 1e-4f);
                node.localScale *= gs;
                gb = ComputeBounds(node.gameObject);
                Vector3 want = new Vector3((g.minX + g.maxX) * 0.5f,
                    (g.minY + g.maxY) * 0.5f, 0f);
                node.position += want - gb.center;
                Debug.Log("[PosterStudioSetup] 字节点 " + node.name + " → 中心 "
                    + ComputeBounds(node.gameObject).center.ToString("F2")
                    + "，目标 " + want.ToString("F2"));
            }
            Bounds lb = ComputeBounds(letters);
            Debug.Log("[PosterStudioSetup] 字网格对齐：整件 " + lb.size.ToString("F2")
                + "，JSON " + data.width.ToString("F2") + "×" + data.height.ToString("F2")
                + " 中心 " + lb.center.ToString("F2"));

            // 默认槽 = 云材质（整组字骨是云白）；棋其=机械烤漆、乱乚=宝石。
            Material cloud = AssetDatabase.LoadAssetAtPath<Material>(
                "Assets/Art/Materials/Lowpoly/Lowpoly_CloudWarmWhite.mat");
            Material gem = PosterGemMaterial();
            Material mech = AssetDatabase.LoadAssetAtPath<Material>(
                "Assets/Pixelart/Materials/MechDemo_ME_Cream.mat");
            foreach (Renderer renderer in letters.GetComponentsInChildren<Renderer>(true))
            {
                Material[] slots = renderer.sharedMaterials;
                for (int i = 0; i < slots.Length; i++)
                {
                    string slot = slots[i] != null ? slots[i].name : string.Empty;
                    Material target = cloud;
                    if (slot.Contains("Gem"))
                        target = gem;
                    else if (slot.Contains("Mech"))
                        target = mech;
                    if (target != null)
                        slots[i] = target;
                }
                renderer.sharedMaterials = slots;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            TitleWidthMeters = data.width;
            TitleHeightMeters = data.height;
            TitleMinX = data.minX;
            TitleMinY = data.minY;
            TitleMaxX = data.maxX;
            TitleMaxY = data.maxY;

            AddTitleCheckers(root.transform, data);

            root.transform.position = new Vector3(0f, 20f, 0f);
            TitleGlyph douBox = FindGlyphByChar(data, EnglishTitle ? "W" : "斗");
            Debug.Log("[PosterStudioSetup] 3D 标题字 → " + TitleWidthMeters.ToString("F2") + "×"
                + TitleHeightMeters.ToString("F2")
                + "m（云材质字骨+倒角；棋其=机械烤漆 / 乱乚=宝石，斗=字形+两点棋子）"
                + (douBox != null ? "；斗格 x=" + douBox.minX.ToString("F2") + ".."
                    + douBox.maxX.ToString("F2") + " y=" + douBox.minY.ToString("F2") + ".."
                    + douBox.maxY.ToString("F2") : string.Empty));
        }

        /// <summary>
        /// 现读字格 JSON 的标题范围。进 Play 会触发域重载、静态字段清零，
        /// 取景不能吃 Build 时写下的静态值，必须在出图时重新读资产。
        /// </summary>
        public static bool TryGetTitleExtents(out float minX, out float minY, out float maxX, out float maxY)
        {
            minX = minY = maxX = maxY = 0f;
            TextAsset json = AssetDatabase.LoadAssetAtPath<TextAsset>(TitleJsonPath);
            if (json == null)
                return false;
            TitleLetters data = JsonUtility.FromJson<TitleLetters>(json.text);
            if (data == null)
                return false;
            minX = data.minX;
            minY = data.minY;
            maxX = data.maxX;
            maxY = data.maxY;
            return true;
        }

        static TitleGlyph FindGlyphByChar(TitleLetters data, string charName)
        {
            foreach (TitleGlyph glyph in data.glyphs)
            {
                if (glyph.charName == charName || glyph.name == charName)
                    return glyph;
            }
            return null;
        }

        static Vector3 GlyphPoint(TitleGlyph glyph, float nx, float ny)
        {
            return new Vector3(
                Mathf.Lerp(glyph.minX, glyph.maxX, nx),
                Mathf.Lerp(glyph.minY, glyph.maxY, ny), 0f);
        }

        /// <summary>斗的两点 / 英文版 W 的两条左斜线（或 B 的两个字怀）：上红下蓝。</summary>
        static void AddTitleCheckers(Transform root, TitleLetters data)
        {
            if (EnglishTitle)
            {
                bool useBowls = System.Environment.GetEnvironmentVariable("PC3D_POSTER_EN_CHECKERS") == "b";
                TitleGlyph glyph = FindGlyphByChar(data, useBowls ? "B" : "W");
                if (glyph == null)
                    return;
                if (useBowls)
                {
                    // B 的两个字怀（PIL 量测的归一化中心），棋子平放填洞。
                    SpawnTitleChecker(root, GlyphPoint(glyph, 0.470f, 0.705f), TeamRed, data.cell, 0f, 0.50f);
                    SpawnTitleChecker(root, GlyphPoint(glyph, 0.489f, 0.318f), TeamBlue, data.cell, 0f, 0.50f);
                }
                else
                {
                    // W 的两条“\”斜线已按笔画边界整条切掉（见 build_title_letters_en.py），
                    // 两枚棋子与 W 同高（1.62m）嵌入空槽、转到 +16° 顺着笔画。归一化落点按
                    // 切后字格反算，等价于旧版在渲染里校过的位置：红棋在笔画 1 轴线（含创始人
                    // 要求的右移 2 个海报像素），蓝棋在笔画 3 槽位。
                    SpawnTitleChecker(root, GlyphPoint(glyph, -0.0195f, 0.500f), TeamRed, data.cell, 16f, 1.62f);
                    SpawnTitleChecker(root, GlyphPoint(glyph, 0.5516f, 0.500f), TeamBlue, data.cell, 16f, 1.62f);
                }
                return;
            }
            TitleGlyph dou = FindGlyphByChar(data, "斗");
            if (dou == null)
                return;
            SpawnTitleChecker(root, GlyphPoint(dou, 0.365f, 0.795f), TeamRed, data.cell, 36f, 0.50f);
            SpawnTitleChecker(root, GlyphPoint(dou, 0.250f, 0.580f), TeamBlue, data.cell, 36f, 0.50f);
        }

        static void SpawnTitleChecker(Transform root, Vector3 localPosition, Color tint, float cell,
            float angleDegrees, float targetHeight)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CrewPrefabPath);
            if (prefab == null)
                return;

            var piece = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            piece.name = "TitleChecker";
            foreach (MonoBehaviour behaviour in piece.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (behaviour != null)
                    behaviour.enabled = false;
            }
            foreach (Rigidbody body in piece.GetComponentsInChildren<Rigidbody>(true))
            {
                body.useGravity = false;
                body.isKinematic = true;
                Object.DestroyImmediate(body);
            }
            foreach (Collider collider in piece.GetComponentsInChildren<Collider>(true))
                Object.DestroyImmediate(collider);

            // 棋子尺寸按它替代的笔画定（斗点画 ≈0.5m；英文 W 的斜线更长，取 1.0m）。
            piece.transform.SetParent(root, true);
            // 斗的两点笔画向右下斜（≈ +36° 逆时针），棋子按同一轴向斜躺，中心压在该点心；
            // 前移 0.11m 让棋子背面越过字面，不和字网格穿插。
            piece.transform.localRotation = Quaternion.Euler(0f, -8f, angleDegrees);
            // 先转再量：按转完后的投影高度（包围盒 Y 跨度）归一到同一高度，
            // 两枚棋子在画面上才会等高。
            Bounds bounds = ComputeBounds(piece);
            piece.transform.localScale *= targetHeight / Mathf.Max(bounds.size.y, 1e-4f);
            Bounds placed = ComputeBounds(piece);
            piece.transform.position += localPosition - placed.center
                + new Vector3(0f, 0f, -0.11f);
            Debug.Log("[PosterStudioSetup] 棋子投影高 " + ComputeBounds(piece).size.y.ToString("F3")
                + "m → 中心 " + localPosition.ToString("F2"));
            Debug.Log("[PosterStudioSetup] 棋子落位 目标=" + localPosition.ToString("F2")
                + " 实际中心=" + ComputeBounds(piece).center.ToString("F2"));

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
        }

    }
}
