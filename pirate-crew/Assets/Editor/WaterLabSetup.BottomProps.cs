// WaterLabSetup 的 水底参照物散布与道具材质 分片。
// 入口与契约见 WaterLabSetup.cs。
// 本文件只含搬运成员，逻辑未改。

using UnityEngine;
using PirateCrew.WaterLab;

namespace PirateCrew.EditorTools
{
    public static partial class WaterLabSetup
    {
        /// <summary>焦散采样世界尺度（1/m）：周期 = 1/此值。【I2 后仅 WaterLabProp 消费】——
        /// 沙面焦散已换原作真身（Texture3D，强度链为原作字面量，见 ApplySandReplicaValues），
        /// 本仓程序焦散旋钮只剩水底参照物在用。</summary>
        const float CausticScale = 0.5f;

        /// <summary>焦散增益（prop 用，口径同 <see cref="CausticScale"/> 注）。</summary>
        const float CausticGain = 0.6f;

        /// <summary>
        /// 水底参照物（礁石/卵石/藻球）。**透明感靠它们传达**：只有沙纹时沙本身是亮的、
        /// 水体只轻微调色，观感就是「一片亮沙」而非「一汪清水」；参考游戏水底有礁石/珊瑚/
        /// 海草（深色、有轮廓、随焦散明暗），透过水看到它们才是透明的读法。
        /// 走不透明队列（Geometry）→ 水体 Transparent+10 采 _CameraOpaqueTexture 时已含它们。
        /// 确定性散布（固定种子），只落在真有水的高程区（地形低于静水面）。
        /// </summary>
        static void CreateBottomProps()
        {
            var detail = LoadOrCreateDetailNormal();
            var root = new GameObject("BottomProps");
            var rocks = new GameObject("Rocks").transform;
            var seagrass = new GameObject("Seagrass").transform;
            var coral = new GameObject("Coral").transform;
            rocks.SetParent(root.transform, false);
            seagrass.SetParent(root.transform, false);
            coral.SetParent(root.transform, false);
            var beach = new GameObject("BeachDetails");
            var beachGrass = new GameObject("BeachGrass").transform;
            var starfish = new GameObject("Starfish").transform;
            var gravel = new GameObject("BeachGravel").transform;
            beachGrass.SetParent(beach.transform, false);
            starfish.SetParent(beach.transform, false);
            gravel.SetParent(beach.transform, false);

            // 深色水底参照物是「透明感」的载体：参考图水底是密集的大丛海草/珊瑚，
            // 旧版 80 件 0.1–0.8 m 散石在画面里只占 <2% 像素，读不出水深。
            // 【色板依据】原作水底装饰是 Imposter 图集（实测不透明像均色）：
            // 橙褐脑珊瑚 (0.687,0.440,0.128)、粉珊瑚 (0.740,0.521,0.445)、
            // 灰绿生菜珊瑚 (0.610,0.560,0.431)、海带 (0.678,0.526,0.221)、
            // 海草 (0.36,0.46,0.21)（均为 sRGB 均值）。这里取 sRGB→线性值后
            // **再乘约 1.8–2 倍显示域补偿**：本仓水体按 5.6/1.94/0.35 每米消光，
            // 0.5 m 水深处红光只剩 ~2%、绿光 ~27%，不补的话任何色板都会读成暗蓝剪影。
            // 干滩的海星/滩草不做补偿（不在水下）。
            var rockMats = new[]
            {
                MakePropMaterial("WaterLab_Rock0", new Color(0.55f, 0.52f, 0.45f), detail),
                MakePropMaterial("WaterLab_Rock1", new Color(0.65f, 0.55f, 0.42f), detail),
                MakePropMaterial("WaterLab_Rock2", new Color(0.45f, 0.50f, 0.45f), detail),
            };
            var grassMats = new[]
            {
                MakePropMaterial("WaterLab_Grass0", new Color(0.22f, 0.38f, 0.08f), detail),
                MakePropMaterial("WaterLab_Grass1", new Color(0.30f, 0.44f, 0.10f), detail),
                MakePropMaterial("WaterLab_Grass2", new Color(0.52f, 0.45f, 0.12f), detail),
                MakePropMaterial("WaterLab_Grass3", new Color(0.34f, 0.26f, 0.08f), detail),
            };
            var coralMats = new[]
            {
                MakePropMaterial("WaterLab_Coral0", new Color(0.95f, 0.32f, 0.04f), detail),
                MakePropMaterial("WaterLab_Coral1", new Color(0.90f, 0.40f, 0.30f), detail),
                MakePropMaterial("WaterLab_Coral2", new Color(0.62f, 0.50f, 0.20f), detail),
            };
            var beachGrassMats = new[]
            {
                MakePropMaterial("WaterLab_BeachGrass0", new Color(0.12f, 0.17f, 0.05f), detail),
                MakePropMaterial("WaterLab_BeachGrass1", new Color(0.18f, 0.19f, 0.07f), detail),
            };
            var starfishMats = new[]
            {
                MakePropMaterial("WaterLab_Starfish0", new Color(0.55f, 0.18f, 0.08f), detail),
                MakePropMaterial("WaterLab_Starfish1", new Color(0.40f, 0.13f, 0.26f), detail),
            };
            // 原作沙面没有卵石 albedo 贴图：参考图里那些随机暗点是 **Gravel 粒子**
            // （实体小石网格，`Gravel` 材质 baseColor1/2 来自 sandParameters.gravelColor）。
            // 这里用同一套低模岩石网格缩到砾石尺寸，颜色取深灰/褐/浅贝壳三档。
            var gravelMats = new[]
            {
                MakePropMaterial("WaterLab_Gravel0", new Color(0.30f, 0.27f, 0.22f), detail),
                MakePropMaterial("WaterLab_Gravel1", new Color(0.42f, 0.36f, 0.28f), detail),
                MakePropMaterial("WaterLab_Gravel2", new Color(0.52f, 0.47f, 0.38f), detail),
                MakePropMaterial("WaterLab_Gravel3", new Color(0.72f, 0.67f, 0.56f), detail),
            };

            var rockShapes = new Mesh[6];
            for (int i = 0; i < rockShapes.Length; i++)
                rockShapes[i] = BuildRockMesh(20261018 + i * 977, 0.16f + 0.06f * i);
            var grassShapes = new Mesh[12];
            for (int i = 0; i < grassShapes.Length; i++)
                grassShapes[i] = BuildBladeCluster(20261020 + i * 613, 8, 14, 0.50f, 1.50f, 0.050f, 0.100f, 0.85f);
            var coralShapes = new Mesh[8];
            for (int i = 0; i < coralShapes.Length; i++)
                coralShapes[i] = BuildCoralMesh(20261120 + i * 431);
            var beachGrassShapes = new Mesh[8];
            for (int i = 0; i < beachGrassShapes.Length; i++)
                beachGrassShapes[i] = BuildBladeCluster(20261220 + i * 389, 5, 10, 0.25f, 0.60f, 0.020f, 0.040f, 0.25f);
            var starfishShapes = new Mesh[3];
            for (int i = 0; i < starfishShapes.Length; i++)
                starfishShapes[i] = BuildStarfishMesh(20261320 + i * 211);

            var rnd = new System.Random(20261020); // 确定性：每次重建同一散布

            // 【I7】散布域与干湿判据参数化：散布范围按域比例缩放（旧 64 m 取景设计值 ×s，
            // 回退模式 s=1 数值不变、ReplicaMode 收进 30 m 网格内）；干湿判据统一改成
            // 海平面相对量（SeaLevel 切 1.0 后旧的绝对高程判据会把整场读成"干的"）。
            float s = WaterLabRules.DomainSize / 64f;
            float zSpan = 28f * s;
            float sea = WaterLabRules.SeaLevel;

            // 参考原作：珊瑚/海草是成簇分布，不是均匀撒点。先取 16 个浅水簇心，
            // 70–75% 的实例落在簇心 0.4–2.4 m 内，其余仍全场点缀。
            var clusters = new Vector2[16];
            for (int i = 0; i < clusters.Length; i++)
            {
                clusters[i] = new Vector2(5f * s, 0f); // 兜底：近岸浅水
                for (int attempt = 0; attempt < 200; attempt++)
                {
                    // 簇心压在**水线附近的透亮带**（静态水深 0.02–0.30 m；高潮时
                    // 实际水深约 0.2–0.5 m）：水体的红光消光约 5.6/m，0.5 m 以下
                    // 任何色板都会退成暗蓝剪影。参考的彩色珊瑚/海草床也在这一带。
                    // 代价是低潮时部分簇会露出湿沙——参考的潮间带本来就有这种暴露。
                    float cx = Mathf.Lerp(5.0f * s, 7.2f * s, (float)rnd.NextDouble());
                    float cz = Mathf.Lerp(-zSpan, zSpan, (float)rnd.NextDouble());
                    float ch = WaterLabRules.TerrainHeight(cx, cz);
                    if (ch < sea - 0.02f && ch > sea - 0.30f)
                    {
                        clusters[i] = new Vector2(cx, cz);
                        break;
                    }
                }
            }

            int rockCount = 0;
            for (int attempt = 0; attempt < 2400 && rockCount < 90; attempt++)
            {
                // 礁石只撒在可见的浅/中水带；旧版撒到深水，62 块落在 1.5–2.4 m，
                // 水下只剩一团团黑斑。
                float x = Mathf.Lerp(-14f * s, 12f * s, (float)rnd.NextDouble());
                float z = Mathf.Lerp(-zSpan, zSpan, (float)rnd.NextDouble());
                float h = WaterLabRules.TerrainHeight(x, z);
                if (h > sea - 0.04f) continue; // 只落在有水处（地形低于海平面）

                // 尺寸按当地水深封顶：露出水面就不是「水底参照物」了
                float depth = sea - h;
                // 原作礁石多为 0.2–1.5 m 直径；旧上限 1.30 是半径，直径到 2.6 m，
                // 在画面里就是一团大黑块。缩到 0.75 半径并抬到半埋高度，露出礁石轮廓。
                float size = Mathf.Min(Mathf.Lerp(0.08f, 0.75f, (float)rnd.NextDouble()), depth * 0.80f);
                if (size < 0.08f) continue;
                var go = NewProp($"Rock_{rockCount}", rocks, rockShapes[rnd.Next(rockShapes.Length)],
                    rockMats[rnd.Next(rockMats.Length)]);
                go.transform.position = new Vector3(x, h + size * 0.35f, z);
                go.transform.rotation = Quaternion.Euler(
                    (float)rnd.NextDouble() * 25f - 12f,
                    (float)rnd.NextDouble() * 360f,
                    (float)rnd.NextDouble() * 25f - 12f);
                go.transform.localScale = new Vector3(size, size * Mathf.Lerp(0.55f, 1.0f, (float)rnd.NextDouble()), size);
                rockCount++;
            }

            int grassCount = 0;
            for (int attempt = 0; attempt < 3600 && grassCount < 150; attempt++)
            {
                float x, z;
                if (rnd.NextDouble() < 0.85)
                {
                    Vector2 c = clusters[rnd.Next(clusters.Length)];
                    float ang = (float)rnd.NextDouble() * Mathf.PI * 2f;
                    float rad = Mathf.Lerp(0.4f, 2.4f, (float)rnd.NextDouble());
                    x = c.x + Mathf.Cos(ang) * rad;
                    z = c.y + Mathf.Sin(ang) * rad;
                }
                else
                {
                    x = Mathf.Lerp(-30f * s, 10f * s, (float)rnd.NextDouble());
                    z = Mathf.Lerp(-zSpan, zSpan, (float)rnd.NextDouble());
                }
                float h = WaterLabRules.TerrainHeight(x, z);
                float depth = sea - h;
                if (depth < 0.02f || depth > 0.80f) continue;
                // 主要分布在 0.05–0.45 m 的透亮带；更深只保留 20% 剪影点缀
                if ((depth < 0.05f || depth > 0.45f) && rnd.NextDouble() > 0.20) continue;

                float scale = Mathf.Lerp(0.70f, 1.30f, (float)rnd.NextDouble());
                scale = Mathf.Min(scale, Mathf.Max(0.35f, depth * 0.90f)); // 草尖基本不出水
                var go = NewProp($"Seagrass_{grassCount}", seagrass, grassShapes[rnd.Next(grassShapes.Length)],
                    grassMats[rnd.Next(grassMats.Length)]);
                go.transform.position = new Vector3(x, h - 0.02f, z);
                go.transform.rotation = Quaternion.Euler(0f, (float)rnd.NextDouble() * 360f, 0f);
                go.transform.localScale = new Vector3(scale, scale, scale);
                grassCount++;
            }

            int coralCount = 0;
            for (int attempt = 0; attempt < 1200 && coralCount < 42; attempt++)
            {
                float x, z;
                if (rnd.NextDouble() < 0.85)
                {
                    Vector2 c = clusters[rnd.Next(clusters.Length)];
                    float ang = (float)rnd.NextDouble() * Mathf.PI * 2f;
                    float rad = Mathf.Lerp(0.4f, 2.2f, (float)rnd.NextDouble());
                    x = c.x + Mathf.Cos(ang) * rad;
                    z = c.y + Mathf.Sin(ang) * rad;
                }
                else
                {
                    x = Mathf.Lerp(-30f * s, 8f * s, (float)rnd.NextDouble());
                    z = Mathf.Lerp(-zSpan, zSpan, (float)rnd.NextDouble());
                }
                float h = WaterLabRules.TerrainHeight(x, z);
                float depth = sea - h;
                if (depth < 0.02f || depth > 0.70f) continue;
                // 主要分布在 0.05–0.40 m 的透亮带；更深只保留 15% 剪影点缀
                if ((depth < 0.05f || depth > 0.40f) && rnd.NextDouble() > 0.15) continue;

                float scale = Mathf.Lerp(0.55f, 1.05f, (float)rnd.NextDouble());
                scale = Mathf.Min(scale, Mathf.Max(0.35f, depth * 0.90f)); // 珊瑚枝基本不出水
                var go = NewProp($"Coral_{coralCount}", coral, coralShapes[rnd.Next(coralShapes.Length)],
                    coralMats[rnd.Next(coralMats.Length)]);
                go.transform.position = new Vector3(x, h - 0.03f, z);
                go.transform.rotation = Quaternion.Euler(0f, (float)rnd.NextDouble() * 360f, 0f);
                go.transform.localScale = new Vector3(scale, scale, scale);
                coralCount++;
            }

            int beachGrassCount = 0;
            for (int attempt = 0; attempt < 2000 && beachGrassCount < 160; attempt++)
            {
                float x = Mathf.Lerp(11f * s, 30f * s, (float)rnd.NextDouble());
                float z = Mathf.Lerp(-zSpan, zSpan, (float)rnd.NextDouble());
                float h = WaterLabRules.TerrainHeight(x, z);
                if (h < sea + 0.12f) continue;
                float scale = Mathf.Lerp(0.60f, 1.30f, (float)rnd.NextDouble());
                var go = NewProp($"BeachGrass_{beachGrassCount}", beachGrass,
                    beachGrassShapes[rnd.Next(beachGrassShapes.Length)],
                    beachGrassMats[rnd.Next(beachGrassMats.Length)]);
                go.transform.position = new Vector3(x, h - 0.02f, z);
                go.transform.rotation = Quaternion.Euler(0f, (float)rnd.NextDouble() * 360f, 0f);
                go.transform.localScale = new Vector3(scale, scale, scale);
                beachGrassCount++;
            }

            int starfishCount = 0;
            for (int attempt = 0; attempt < 500 && starfishCount < 30; attempt++)
            {
                float x = Mathf.Lerp(9f * s, 30f * s, (float)rnd.NextDouble());
                float z = Mathf.Lerp(-zSpan, zSpan, (float)rnd.NextDouble());
                float h = WaterLabRules.TerrainHeight(x, z);
                if (h < sea + 0.03f) continue;
                float scale = Mathf.Lerp(0.70f, 1.30f, (float)rnd.NextDouble());
                var go = NewProp($"Starfish_{starfishCount}", starfish,
                    starfishShapes[rnd.Next(starfishShapes.Length)],
                    starfishMats[rnd.Next(starfishMats.Length)]);
                go.transform.position = new Vector3(x, h + 0.015f, z);
                go.transform.rotation = Quaternion.Euler(0f, (float)rnd.NextDouble() * 360f, 0f);
                go.transform.localScale = new Vector3(scale, scale, scale);
                starfishCount++;
            }

            // 干滩砾石：原作是 3D 粒子（不是 shader 点阵）。按参考图的稀疏程度
            // 撒在 h>0.05 的干沙上，半径 2–6 cm；少量浅色贝壳用扁平的 gravelMats[3]。
            int gravelCount = 0;
            for (int attempt = 0; attempt < 3000 && gravelCount < 320; attempt++)
            {
                float x = Mathf.Lerp(10f * s, 30f * s, (float)rnd.NextDouble());
                float z = Mathf.Lerp(-zSpan, zSpan, (float)rnd.NextDouble());
                float h = WaterLabRules.TerrainHeight(x, z);
                if (h < sea + 0.05f) continue; // 只落在干沙/后滨，不进水线浮沫区
                float size = Mathf.Lerp(0.02f, 0.06f, (float)rnd.NextDouble());
                bool shell = rnd.NextDouble() < 0.08;
                var go = NewProp($"Gravel_{gravelCount}", gravel,
                    rockShapes[rnd.Next(rockShapes.Length)],
                    shell ? gravelMats[3] : gravelMats[rnd.Next(3)]);
                go.transform.position = new Vector3(x, h + size * 0.20f, z);
                go.transform.rotation = Quaternion.Euler(
                    (float)rnd.NextDouble() * 360f,
                    (float)rnd.NextDouble() * 360f,
                    (float)rnd.NextDouble() * 360f);
                go.transform.localScale = new Vector3(
                    shell ? size * 1.5f : size,
                    size * (shell ? 0.22f : Mathf.Lerp(0.55f, 1.0f, (float)rnd.NextDouble())),
                    shell ? size * 1.1f : size);
                gravelCount++;
            }

            Debug.Log($"[WaterLabSetup] 水底参照物：礁石 {rockCount} / 海草 {grassCount} 丛 / 珊瑚 {coralCount} 丛；" +
                      $"滩面草簇 {beachGrassCount} / 海星 {starfishCount} / 砾石 {gravelCount}");
        }

        static Material MakePropMaterial(string name, Color color, Texture2D detail)
        {
            var m = LoadOrCreateMaterial(name, ShaderPathProp);
            m.SetColor("_BaseColor", color);
            m.SetTexture("_WaterLabDetailNormal", detail);
            m.SetFloat("_LightScale", LightScale);
            // 调试口：PC3D_WATERLAB_PROP_NOSHADOW=1 时关闭 prop 阴影采样，
            // 用来分辨“自阴影导致暗团”与“水柱吸收导致暗团”。
            m.SetFloat("_ShadowStrength",
                System.Environment.GetEnvironmentVariable("PC3D_WATERLAB_PROP_NOSHADOW") == "1" ? 0f : 1f);
            m.SetColor("_AmbientColor", AmbientColor);
            m.SetFloat("_CausticScale", CausticScale);
            m.SetFloat("_CausticGain", CausticGain);
            return m;
        }

        static GameObject NewProp(string name, Transform parent, Mesh mesh, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            return go;
        }

        /// <summary>
        /// C 流入口（§4b 批次并行开发中，入口名由任务板固定为
        /// <c>WaterLabScatterSetup.EnsureScatter()</c>）：海底散布恢复件——礁石/卵石/
        /// 贝壳/海星实体网格 + loose 群簇分布 + Gravel 粒子。C 流文件
        /// （Assets/Editor/WaterLabScatterSetup.cs）落地与否由反射判定：缺失/入口
        /// 不符则 Log 跳过、**不断本工程编译**；C 流合入后本调用自动接通（同程序集
        /// 反射，每次装配一次查找，成本可忽略）。C 流收口后可替换为直接调用。
        /// </summary>
        static void EnsureScatter()
        {
            var type = typeof(WaterLabSetup).Assembly.GetType("PirateCrew.EditorTools.WaterLabScatterSetup")
                ?? typeof(WaterLabSetup).Assembly.GetType("WaterLabScatterSetup");
            if (type == null)
            {
                Debug.Log("[WaterLabSetup] C 流散布件未就绪（WaterLabScatterSetup 类型缺失），跳过 EnsureScatter");
                return;
            }
            var method = type.GetMethod("EnsureScatter",
                System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
            if (method == null)
            {
                Debug.LogWarning($"[WaterLabSetup] C 流散布件 {type.FullName} 缺静态入口 EnsureScatter()，跳过");
                return;
            }
            Debug.Log("[WaterLabSetup] C 流入口：WaterLabScatterSetup.EnsureScatter() 已接通");
            method.Invoke(null, null);
        }
    }
}
