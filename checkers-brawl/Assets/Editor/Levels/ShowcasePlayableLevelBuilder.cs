using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using CheckersBrawl.Battle;
using CheckersBrawl.Battle.Levels;
using CheckersBrawl.Data;
using CheckersBrawl.Rendering.Pixelart;
using CheckersBrawl.SceneArt;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using CheckersBrawl.Battle.Terrain;
using CheckersBrawl.Data.Levels;

namespace CheckersBrawl.EditorTools
{
    /// <summary>
    /// **展示场 → 可玩关卡**的自动构建器：把三张只有美术装配的场景
    /// （巨宝石金币岛 / 机械标准件示范 / 机械机关展示场）补成和云端漫步同一条数据链：
    /// 内容 prefab（套件）→ 高度场 + 出生点 + 摆件 LevelDefinition → golden JSON → 关卡资产/清单。
    ///
    /// 【为什么需要】云海的 Battle 能跑，靠的不是场景资产，而是
    /// `cloud_walk.asset`（高度场/出生点/出战名单）+ `CloudWalk.prefab`（套件）+ 套件清单。
    /// 这三个展示场只有场景，没有这份数据；本工具从场景自动采样，把缺口补齐。
    ///
    /// 【自动口径】
    ///   · 内容 prefab：复制场景里的美术根（去掉相机/灯/海面/单位/落地影）；保留物理的关卡先把
    ///     内容副本对着运行时高度场模拟到静止，外围虚空漂浮金币去物理只留视觉，再剥掉其余碰撞与
    ///     运行时脚本；机械机关场把 `MechDemoMotion` 挂到 prefab 根；
    ///   · 高度场：给内容临时加 MeshCollider，按 2 m 采样格向下射线取地面（大平面优先，
    ///     宝石场优先取最高面——板面高于岛面），空格用众数补齐，保证竞技场可站；
    ///   · 出生点：找两块互距最远的 2×2 实心格，红队 4 人 / 蓝队 3 人，武器与云海关同源；
    ///   · 关卡号：金币岛 = 2，机械标准件 = 3，机械机关 = 4（美术出图号 290/291 不变）；
    ///   · 生成后按现有迁移器写 `.asset` + `LevelCatalog`，再走套件注册表写 kit 清单。
    ///
    /// 【入口】菜单 CheckersBrawl/关卡/生成展示场可玩关卡（自动）；
    /// bridge call `CheckersBrawl.EditorTools.ShowcasePlayableLevelBuilder.BuildAll`。
    /// </summary>
    public static class ShowcasePlayableLevelBuilder
    {
        const string LogTag = "[ShowcasePlayableLevelBuilder]";
        const string LevelsGolden = "Assets/Data/Levels/_golden";
        const string ContentFolder = "Assets/Art/Models/SceneKit";

        sealed class Definition
        {
            public string SceneName;
            public int LevelNumber;
            public string AssetName;
            public string DisplayName;
            public string ContentPrefabName;
            public string[] KeepRootPrefixes;
            public bool AddMotion;
            public bool KeepPhysics;
            /// <summary>物理件的最低初始世界 Y：低于它的刚体是悬在虚空里的漂浮装饰，不参与模拟、运行时也去掉物理。</summary>
            public float PhysicsMinY;
            public float ContentYOffset;
            public float FallbackTopY;
            public bool PreferHighestGround;
            public string[] GroundIncludes;
            public string[] GroundExcludes;

            public string ContentPrefabPath => ContentFolder + "/" + ContentPrefabName + ".prefab";
        }

        static readonly Definition[] Definitions =
        {
            new Definition
            {
                SceneName = "PixelartGemMap",
                LevelNumber = 2,
                AssetName = "gem_map",
                DisplayName = "巨宝石金币岛",
                ContentPrefabName = "GemMapLevel",
                KeepRootPrefixes = new[]
                {
                    "GemMap", "GemSlab", "Ingot", "Coin", "LooseCoin", "TinyGem",
                    "AirCoin", "AirCoinPlatform", "SeaRig", "CoinSea", "GemCaustic"
                },
                AddMotion = false,
                KeepPhysics = false,
                PhysicsMinY = 8f,
                ContentYOffset = 0f,
                FallbackTopY = 6f,
                PreferHighestGround = true,
                GroundIncludes = new[] { "CoinIsland", "GemSlab", "AirCoinPlatform" },
                GroundExcludes = new[] { "GemWall", "Ingot", "TinyGem", "AirCoin", "CoinSea", "GemCaustic", "Crew", "Sea", "Shadow", "Light", "Camera" },
            },
            new Definition
            {
                SceneName = "PixelartMechDemo",
                LevelNumber = 3,
                AssetName = "mech_demo",
                DisplayName = "机械标准件示范",
                ContentPrefabName = "MechDemoLevel",
                KeepRootPrefixes = new[] { "Kit" },
                AddMotion = false,
                ContentYOffset = 0.5f,
                FallbackTopY = 0.5f,
                PreferHighestGround = false,
                GroundIncludes = new string[0],
                GroundExcludes = new[] { "Sea", "Deep", "Crew", "Shadow", "Light", "Camera" },
            },
            new Definition
            {
                SceneName = "PixelartMechAnim",
                LevelNumber = 4,
                AssetName = "mech_anim",
                DisplayName = "机械机关展示场",
                ContentPrefabName = "MechAnimLevel",
                KeepRootPrefixes = new[] { "Kit" },
                AddMotion = true,
                ContentYOffset = 0.5f,
                FallbackTopY = 0.5f,
                PreferHighestGround = false,
                GroundIncludes = new string[0],
                GroundExcludes = new[] { "Sea", "Deep", "Crew", "Shadow", "Light", "Camera" },
            },
        };

        [MenuItem("CheckersBrawl/关卡/生成展示场可玩关卡（自动）")]
        public static void BuildAll()
        {
            var report = new StringBuilder();
            report.AppendLine("== 展示场可玩关卡自动构建 ==");

            try
            {
                foreach (Definition definition in Definitions)
                {
                    LevelAssetPayload payload = BuildOne(definition, report);
                    WriteGolden(payload);
                    report.AppendLine("· L" + payload.levelNumber + " " + payload.assetName
                        + " " + payload.sizeX + "×" + payload.sizeZ + "m，"
                        + payload.units.Count + " 人，"
                        + payload.terrain.islands[0].heightCols + "×"
                        + payload.terrain.islands[0].heightRows + " 采样格，摆件 1");
                }

                AssetDatabase.Refresh();
                LevelDataMigrator.MigrateAll();
                SceneArtBaker.BuildAll();

                LevelAssetLibrary.Reset();
                LevelAssetValidator.Report validation = LevelAssetValidator.Validate();
                report.AppendLine("== 校验：" + (validation.Errors.Count == 0 ? "通过" : "失败")
                    + "（错误 " + validation.Errors.Count + "，告警 " + validation.Warnings.Count + "）==");
                foreach (string error in validation.Errors)
                    report.AppendLine("  ERROR " + error);
                foreach (string warning in validation.Warnings)
                    report.AppendLine("  WARN  " + warning);

                LevelAssetLibrary.Reset();
                IReadOnlyList<LevelAssetPayload> runtimeLevels = LevelAssetLibrary.Levels;
                report.AppendLine("== 运行时目录：" + LevelAssetLibrary.LoadedFrom
                    + "，关卡 " + runtimeLevels.Count + " ==");
                for (int i = 0; i < runtimeLevels.Count; i++)
                {
                    LevelAssetPayload level = runtimeLevels[i];
                    report.AppendLine("  L" + level.levelNumber + " " + level.displayName
                        + "（" + level.units.Count + " 人，"
                        + level.terrain.islands.Count + " 岛，"
                        + level.bakedPieces.Count + " 件）");
                }

                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
                Debug.Log(LogTag + " 完成。\n" + report);
                WriteReport(report);
            }
            catch (Exception e)
            {
                report.AppendLine("EXCEPTION " + e);
                WriteReport(report);
                Debug.LogError(LogTag + " 构建失败：\n" + report);
                throw;
            }
        }

        static LevelAssetPayload BuildOne(Definition d, StringBuilder report)
        {
            string scenePath = CheckersBrawl.Core.SceneNames.PathOf(d.SceneName);
            Scene scene = SceneManager.GetSceneByPath(scenePath);
            bool alreadyLoaded = scene.IsValid() && scene.isLoaded;
            if (!alreadyLoaded)
                scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Additive);
            if (!scene.IsValid() || !scene.isLoaded)
                throw new InvalidOperationException("打不开场景 " + scenePath);

            GameObject sceneRoot = FindRoot(scene, d.SceneName);
            List<CrewSpawn> crew = CollectCrew(sceneRoot);

            GameObject content = CreateContent(d, scene, sceneRoot, out int copied);
            if (d.KeepPhysics)
                SettlePhysics(scene, content, sceneRoot, d);
            Strip(content, d);
            TerrainSample sample = SampleTerrain(content, d);
            SaveContentPrefab(content, d.ContentPrefabPath);
            int physicsBodies = content.GetComponentsInChildren<Rigidbody>(true).Length;
            report.AppendLine("· " + d.SceneName + " 内容件 " + copied + " 个根，物理件 "
                + physicsBodies + "，prefab 已写 " + d.ContentPrefabPath);

            LevelAssetPayload payload = BuildPayload(d, sample, crew);
            UnityEngine.Object.DestroyImmediate(content);
            if (!alreadyLoaded)
                EditorSceneManager.CloseScene(scene, true);

            return payload;
        }

        /// <summary>
        /// 只重烘巨宝石金币岛的内容 prefab：先把展示场的物理件模拟到静止，再把稳态位姿复制进
        /// prefab。地形高度与关卡数据不动（地面和出生点没有变化），运行时实例化即得稳态。
        /// </summary>
        [MenuItem("CheckersBrawl/关卡/重烘巨宝石金币岛（物理稳态）")]
        public static void RebuildGemMapContent()
        {
            Definition d = Definitions[0];
            string scenePath = CheckersBrawl.Core.SceneNames.PathOf(d.SceneName);
            Scene scene = SceneManager.GetSceneByPath(scenePath);
            bool alreadyLoaded = scene.IsValid() && scene.isLoaded;
            if (!alreadyLoaded)
                scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Additive);
            if (!scene.IsValid() || !scene.isLoaded)
                throw new InvalidOperationException("打不开场景 " + scenePath);

            try
            {
                GameObject sceneRoot = FindRoot(scene, d.SceneName);
                GameObject content = CreateContent(d, scene, sceneRoot, out int copied);
                SettlePhysics(scene, content, sceneRoot, d);
                Strip(content, d);
                SaveContentPrefab(content, d.ContentPrefabPath);
                UnityEngine.Object.DestroyImmediate(content);
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
                Debug.Log(LogTag + " 物理稳态重烘完成：内容根 " + copied + " 个 → " + d.ContentPrefabPath);
            }
            finally
            {
                if (!alreadyLoaded)
                    EditorSceneManager.CloseScene(scene, true);
            }
        }

        static GameObject CreateContent(Definition d, Scene scene, GameObject sceneRoot, out int copied)
        {
            var content = new GameObject(d.ContentPrefabName + "_Content");
            SceneManager.MoveGameObjectToScene(content, scene);
            content.transform.position = Vector3.zero;

            copied = 0;
            foreach (Transform child in sceneRoot.transform)
            {
                if (!Keep(d, child.name))
                    continue;
                var copy = UnityEngine.Object.Instantiate(child.gameObject, content.transform, true);
                copy.name = child.name;
                copied++;
            }
            if (copied == 0)
                throw new InvalidOperationException(d.SceneName + " 没有复制到任何美术根（检查 KeepRootPrefixes）");

            // Strip 由调用方在物理稳态模拟之后执行：模拟需要物理件保留碰撞。
            return content;
        }

        /// <summary>
        /// 把内容副本里的**岛面物理件**模拟到静止，再把结果保存进 prefab。运行时从稳态位姿实例化，
        /// 第一帧不再集中结算落地接触。
        ///
        /// 【地面】展示场只有美术、没有地面碰撞；物理件必须对着运行时同一套高度场碰撞层
        /// （<see cref="BattleTerrainView"/> 的隐形方块）模拟，否则金币会直接往虚空里掉。
        /// 高度场按关卡资产建在运行时坐标原点，而内容 prefab 会按 bakedPieces 摆位实例化，
        /// 所以临时地面反向平移同样的摆位量，才能和内容副本的美术对齐。
        ///
        /// 【虚空漂浮金币】外围 LooseCoin 等低于 <see cref="Definition.PhysicsMinY"/> 的刚体本来
        /// 就悬在虚空里（不落地、不参与玩法），模拟前直接去掉刚体与碰撞：它们留在 prefab 里
        /// 只作视觉，运行时也不再产生物理开销。只动内容副本，源展示场保持原样。
        /// </summary>
        static void SettlePhysics(Scene scene, GameObject content, GameObject sceneRoot, Definition d)
        {
            var physical = new List<Rigidbody>();
            var floating = new List<Rigidbody>();
            foreach (Transform child in content.transform)
            {
                Rigidbody[] bodies = child.GetComponentsInChildren<Rigidbody>(true);
                for (int i = 0; i < bodies.Length; i++)
                {
                    if (bodies[i].position.y >= d.PhysicsMinY)
                        physical.Add(bodies[i]);
                    else
                        floating.Add(bodies[i]);
                }
            }

            // 漂浮装饰彻底退出物理世界（只改内容副本，不碰源场景）。
            for (int i = 0; i < floating.Count; i++)
            {
                Collider[] colliders = floating[i].GetComponentsInChildren<Collider>(true);
                for (int c = 0; c < colliders.Length; c++)
                    UnityEngine.Object.DestroyImmediate(colliders[c]);
                UnityEngine.Object.DestroyImmediate(floating[i]);
            }

            if (physical.Count == 0)
            {
                Debug.Log(LogTag + " " + d.SceneName + " 没有岛面物理件，跳过稳态模拟。");
                return;
            }

            var startPositions = new Vector3[physical.Count];
            for (int i = 0; i < physical.Count; i++)
                startPositions[i] = physical[i].position;

            // 临时地面：和运行时同一份高度场，按内容摆位反向偏移。
            LevelAssetLibrary.Reset();
            if (!LevelAssetLibrary.TryGetLevel(d.LevelNumber, out LevelAssetPayload payload)
                || payload.bakedPieces == null || payload.bakedPieces.Count == 0)
                throw new InvalidOperationException("关卡 " + d.LevelNumber + " 没有 bakedPieces，无法对位预模拟地面。");

            BakedPieceEntry placement = payload.bakedPieces[0];
            HeightfieldGrid groundGrid = LevelRasterFromAsset.Build(payload);

            // 【必须隔离】源展示场里的同名原件还在同一坐标，和副本一起算会变成两倍刚体互相弹开。
            // 模拟期间把源展示场根节点关掉（副本是独立根，不受影响），结束后恢复。
            bool sourceWasActive = sceneRoot.activeSelf;
            sceneRoot.SetActive(false);

            Scene previousActive = SceneManager.GetActiveScene();
            bool switched = previousActive != scene;
            if (switched)
                SceneManager.SetActiveScene(scene);

            GameObject ground = null;
            SimulationMode previousMode = Physics.simulationMode;
            Physics.simulationMode = SimulationMode.Script;
            try
            {
                PhysicsScene physicsScene = scene.GetPhysicsScene();
                if (!physicsScene.IsValid())
                    throw new InvalidOperationException(d.SceneName + " 的物理场景不可用，无法预模拟。");

                ground = new GameObject("__SettleGround");
                ground.transform.position = new Vector3(-placement.x, -placement.y, -placement.z);
                BattleTerrainView view = ground.AddComponent<BattleTerrainView>();
                view.RenderCollidersOnly(groundGrid);

                Physics.SyncTransforms();
                const float Step = 1f / 60f;
                // 3000 枚金币的堆会持续滑动一段时间；上限放到 60 s，并用「连续 1 s 全员低速」收口，
                // 避免个别刚体因接触抖动永远不睡而把整个烘焙拖成几分钟。
                const int MaxSteps = 3600;
                const float QuietSpeed = 0.02f;
                const float QuietSpin = 0.2f;
                const int QuietStepsToStop = 60;
                int steps = 0;
                int awake = physical.Count;
                int quiet = 0;
                for (; steps < MaxSteps; steps++)
                {
                    physicsScene.Simulate(Step);
                    awake = CountAwake(physical);
                    if (awake == 0)
                    {
                        steps++;
                        break;
                    }

                    if (MaxAwakeSpeed(physical) < QuietSpeed
                        && MaxAwakeSpin(physical) < QuietSpin)
                    {
                        quiet++;
                        if (quiet >= QuietStepsToStop)
                        {
                            steps++;
                            break;
                        }
                    }
                    else
                    {
                        quiet = 0;
                    }
                }
                Physics.SyncTransforms();

                int moved = 0;
                float maxDisplacement = 0f;
                for (int i = 0; i < physical.Count; i++)
                {
                    Rigidbody body = physical[i];
                    if (body == null)
                        continue;
                    float displacement = Vector3.Distance(startPositions[i], body.position);
                    if (displacement > 0.01f)
                        moved++;
                    if (displacement > maxDisplacement)
                        maxDisplacement = displacement;
                }
                float maxSpeed = MaxAwakeSpeed(physical);
                float maxSpin = MaxAwakeSpin(physical);

                Debug.Log(LogTag + " " + d.SceneName + " 物理稳态：岛面刚体 " + physical.Count
                    + "（漂浮装饰去物理 " + floating.Count + "），模拟 " + steps + " 步（"
                    + (steps * Step).ToString("F1") + " 秒），位移>1cm " + moved
                    + "，最大位移 " + maxDisplacement.ToString("F2") + " m，未睡 " + awake
                    + "，最大速度 " + maxSpeed.ToString("F3") + " m/s，最大角速度 "
                    + maxSpin.ToString("F3") + " rad/s，地面 "
                    + groundGrid.WidthCells + "×" + groundGrid.DepthCells + " 格");
            }
            finally
            {
                Physics.simulationMode = previousMode;
                if (ground != null)
                    UnityEngine.Object.DestroyImmediate(ground);
                sceneRoot.SetActive(sourceWasActive);
                if (switched && previousActive.IsValid())
                    SceneManager.SetActiveScene(previousActive);
            }
        }

        static int CountAwake(List<Rigidbody> bodies)
        {
            int awake = 0;
            for (int i = 0; i < bodies.Count; i++)
            {
                Rigidbody body = bodies[i];
                if (body == null || body.isKinematic || !body.gameObject.activeInHierarchy)
                    continue;
                if (!body.IsSleeping())
                    awake++;
            }
            return awake;
        }

        static float MaxAwakeSpeed(List<Rigidbody> bodies)
        {
            float max = 0f;
            for (int i = 0; i < bodies.Count; i++)
            {
                Rigidbody body = bodies[i];
                if (body == null || body.isKinematic || body.IsSleeping())
                    continue;
                float speed = body.velocity.magnitude;
                if (speed > max)
                    max = speed;
            }
            return max;
        }

        static float MaxAwakeSpin(List<Rigidbody> bodies)
        {
            float max = 0f;
            for (int i = 0; i < bodies.Count; i++)
            {
                Rigidbody body = bodies[i];
                if (body == null || body.isKinematic || body.IsSleeping())
                    continue;
                float spin = body.angularVelocity.magnitude;
                if (spin > max)
                    max = spin;
            }
            return max;
        }

        static GameObject FindRoot(Scene scene, string sceneName)
        {
            GameObject[] roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                if (roots[i].name == sceneName)
                    return roots[i];
            }
            if (roots.Length == 0)
                throw new InvalidOperationException("场景没有根对象：" + sceneName);
            return roots[0];
        }

        static bool Keep(Definition d, string name)
        {
            for (int i = 0; i < d.KeepRootPrefixes.Length; i++)
            {
                if (name.StartsWith(d.KeepRootPrefixes[i], StringComparison.Ordinal))
                    return true;
            }
            return false;
        }

        static void Strip(GameObject content, Definition d)
        {
            // 物理件（金币/金条/碎宝石）保留 Rigidbody + Collider：它们在展示场里本来就是
            // 会落地/被炸飞的实体。静态地面与装饰的碰撞体仍剥掉——地面由高度场碰撞层负责，
            // 留着会和高度场形成双层地面。
            var physicsTransforms = new HashSet<Transform>();
            if (d.KeepPhysics)
            {
                Rigidbody[] bodies = content.GetComponentsInChildren<Rigidbody>(true);
                for (int i = 0; i < bodies.Length; i++)
                {
                    Transform[] subtree = bodies[i].GetComponentsInChildren<Transform>(true);
                    for (int j = 0; j < subtree.Length; j++)
                        physicsTransforms.Add(subtree[j]);
                }
            }

            var doomed = new List<Component>();
            foreach (Transform t in content.GetComponentsInChildren<Transform>(true))
            {
                foreach (Component c in t.GetComponents<Component>())
                {
                    if (c == null || c is Transform)
                        continue;
                    if (c is Camera || c is AudioListener || c is Light
                        || c is Rigidbody || c is Collider)
                    {
                        if (d.KeepPhysics && physicsTransforms.Contains(t))
                            continue;
                        doomed.Add(c);
                    }
                    else if (c is MonoBehaviour
                        && !(d.AddMotion && c is MechDemoMotion)
                        && !(c is SpinningCoin)
                        && !(c is CoinPlatformFloat)
                        && !(c is CoinSeaInstanced))
                    {
                        doomed.Add(c);
                    }
                }
            }

            for (int i = 0; i < doomed.Count; i++)
                UnityEngine.Object.DestroyImmediate(doomed[i]);

            if (d.AddMotion && content.GetComponent<MechDemoMotion>() == null)
                content.AddComponent<MechDemoMotion>();
        }

        static void SaveContentPrefab(GameObject content, string prefabPath)
        {
            if (!AssetDatabase.IsValidFolder(ContentFolder))
                AssetDatabase.CreateFolder("Assets/Art/Models", "SceneKit");
            PrefabUtility.SaveAsPrefabAsset(content, prefabPath);
            AssetDatabase.ImportAsset(prefabPath, ImportAssetOptions.ForceUpdate);
        }

        sealed class TerrainSample
        {
            public float SizeX;
            public float SizeZ;
            public float OriginX;
            public float OriginZ;
            public int Cols;
            public int Rows;
            public float[] Heights;
            public float TopY;
        }

        /// <summary>展示场里已经摆好的单位（Crew 预制实例，已剥离战斗组件，只剩视觉与材质队色）。</summary>
        sealed class CrewSpawn
        {
            public string Name;
            public int TeamIndex;
            public float WorldX;
            public float WorldZ;
        }

        /// <summary>
        /// 从展示场收集原摆位：名字以 Crew 开头、带 Visual 子节点、且能从 Body 材质读出红/蓝队色。
        /// 展示场当初就是按“单位摆哪就是哪”摆的；这里直接沿用，不再用角落 2×2 方块重排。
        /// </summary>
        static List<CrewSpawn> CollectCrew(GameObject sceneRoot)
        {
            var result = new List<CrewSpawn>();
            Transform[] all = sceneRoot.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                Transform t = all[i];
                if (!t.name.StartsWith("Crew", StringComparison.Ordinal)
                    || t.name == "Crew" || t.name == "CrewShadow"
                    || t.Find("Visual") == null)
                    continue;

                int team = -1;
                MeshRenderer[] renderers = t.GetComponentsInChildren<MeshRenderer>(true);
                for (int r = 0; r < renderers.Length; r++)
                {
                    Material material = renderers[r].sharedMaterial;
                    if (material == null)
                        continue;
                    string materialName = material.name.ToLowerInvariant();
                    if (materialName.Contains("blue"))
                    {
                        team = 1;
                        break;
                    }
                    if (materialName.Contains("red"))
                    {
                        team = 0;
                        break;
                    }
                }
                if (team < 0)
                    continue;

                Vector3 position = t.position;
                result.Add(new CrewSpawn
                {
                    Name = t.name,
                    TeamIndex = team,
                    WorldX = position.x,
                    WorldZ = position.z,
                });
            }
            return result;
        }

        static TerrainSample SampleTerrain(GameObject content, Definition d)
        {
            var renderers = new List<MeshRenderer>();
            bool hasBounds = false;
            Bounds bounds = default;
            foreach (MeshRenderer r in content.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy)
                    continue;
                Vector3 size = r.bounds.size;
                if (size.x > 400f || size.y > 400f || size.z > 400f)
                    continue;
                renderers.Add(r);
                if (!hasBounds)
                {
                    bounds = r.bounds;
                    hasBounds = true;
                }
                else
                {
                    bounds.Encapsulate(r.bounds);
                }
            }

            if (!hasBounds)
                throw new InvalidOperationException("内容 prefab 没有可用 MeshRenderer，无法采样地形");

            float minX = bounds.min.x - 1f;
            float minZ = bounds.min.z - 1f;
            float maxX = bounds.max.x + 1f;
            float maxZ = bounds.max.z + 1f;
            float sizeX = Mathf.Max(8f, Mathf.Ceil((maxX - minX) / 2f) * 2f);
            float sizeZ = Mathf.Max(8f, Mathf.Ceil((maxZ - minZ) / 2f) * 2f);
            int cols = Mathf.RoundToInt(sizeX / 2f);
            int rows = Mathf.RoundToInt(sizeZ / 2f);

            var colliders = new List<MeshCollider>();
            foreach (MeshRenderer r in renderers)
            {
                MeshFilter mf = r.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null || !mf.sharedMesh.isReadable
                    || r.GetComponent<Collider>() != null)
                    continue;
                MeshCollider mc = r.gameObject.AddComponent<MeshCollider>();
                mc.sharedMesh = mf.sharedMesh;
                colliders.Add(mc);
            }
            Physics.SyncTransforms();

            var heights = new float[cols * rows];
            var sampled = new List<float>();
            for (int row = 0; row < rows; row++)
            {
                float wz = minZ + (row + 0.5f) * 2f;
                for (int col = 0; col < cols; col++)
                {
                    float wx = minX + (col + 0.5f) * 2f;
                    RaycastHit[] hits = Physics.RaycastAll(
                        new Vector3(wx, 200f, wz), Vector3.down, 400f, ~0, QueryTriggerInteraction.Ignore);
                    float best = float.NaN;
                    float bestScore = float.NegativeInfinity;
                    for (int i = 0; i < hits.Length; i++)
                    {
                        MeshRenderer mr = hits[i].collider.GetComponent<MeshRenderer>();
                        if (mr == null || !IsGroundCandidate(mr, d))
                            continue;
                        Vector3 size = mr.bounds.size;
                        float score = d.PreferHighestGround
                            ? hits[i].point.y * 10000f + size.x * size.z
                            : size.x * size.z;
                        if (score <= bestScore)
                            continue;
                        bestScore = score;
                        best = hits[i].point.y;
                    }

                    int index = col + row * cols;
                    if (!float.IsNaN(best))
                    {
                        float value = Mathf.Max(0.5f, best);
                        heights[index] = value;
                        sampled.Add(value);
                    }
                }
            }

            for (int i = 0; i < colliders.Count; i++)
                UnityEngine.Object.DestroyImmediate(colliders[i]);
            Physics.SyncTransforms();

            float topY = ModeHeight(sampled, d.FallbackTopY);
            for (int i = 0; i < heights.Length; i++)
            {
                if (heights[i] <= 0f)
                    heights[i] = topY;
            }

            return new TerrainSample
            {
                SizeX = sizeX,
                SizeZ = sizeZ,
                OriginX = minX,
                OriginZ = minZ,
                Cols = cols,
                Rows = rows,
                Heights = heights,
                TopY = topY,
            };
        }

        static bool IsGroundCandidate(MeshRenderer r, Definition d)
        {
            string name = r.gameObject.name;
            bool included = d.GroundIncludes.Length == 0;
            for (int i = 0; i < d.GroundIncludes.Length; i++)
            {
                if (name.IndexOf(d.GroundIncludes[i], StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    included = true;
                    break;
                }
            }
            if (!included)
                return false;

            for (int i = 0; i < d.GroundExcludes.Length; i++)
            {
                if (name.IndexOf(d.GroundExcludes[i], StringComparison.OrdinalIgnoreCase) >= 0)
                    return false;
            }
            return true;
        }

        static float ModeHeight(List<float> sampled, float fallback)
        {
            if (sampled.Count == 0)
                return Mathf.Max(0.5f, fallback);

            var buckets = new Dictionary<int, int>();
            for (int i = 0; i < sampled.Count; i++)
            {
                int key = Mathf.RoundToInt(sampled[i] * 2f);
                buckets.TryGetValue(key, out int count);
                buckets[key] = count + 1;
            }

            int bestKey = 0;
            int bestCount = -1;
            foreach (KeyValuePair<int, int> pair in buckets)
            {
                if (pair.Value > bestCount)
                {
                    bestCount = pair.Value;
                    bestKey = pair.Key;
                }
            }
            return Mathf.Max(0.5f, bestKey * 0.5f);
        }

        static LevelAssetPayload BuildPayload(Definition d, TerrainSample sample, List<CrewSpawn> crew)
        {
            List<LevelUnit> units = BuildUnits(sample, crew);
            var payload = new LevelAssetPayload
            {
                schema = LevelAssetSchema.Version,
                levelNumber = d.LevelNumber,
                assetName = d.AssetName,
                displayName = d.DisplayName,
                sizeX = sample.SizeX,
                sizeZ = sample.SizeZ,
                waterWorldY = LevelGeometry.WaterSurfaceY,
                airdropPool = new List<WeaponStack> { new WeaponStack((WeaponId)2, 10) },
                units = units,
                terrain = new TerrainShape
                {
                    blockWorldHeight = LevelGeometry.BlockWorldHeight,
                    islands = new List<TerrainIsland>
                    {
                        new TerrainIsland
                        {
                            topY = sample.TopY,
                            outline = new List<float>
                            {
                                0f, 0f,
                                sample.SizeX, 0f,
                                sample.SizeX, sample.SizeZ,
                                0f, sample.SizeZ,
                            },
                            heightCol0 = 0,
                            heightRow0 = 0,
                            heightCols = sample.Cols,
                            heightRows = sample.Rows,
                            heights = new List<float>(sample.Heights),
                        },
                    },
                },
                bakedPieces = new List<BakedPieceEntry>
                {
                    new BakedPieceEntry
                    {
                        pieceId = 1,
                        instanceName = d.AssetName + "Level",
                        x = -sample.OriginX,
                        y = d.ContentYOffset,
                        z = -sample.OriginZ,
                        yawDeg = 0f,
                    },
                },
            };
            return payload;
        }

        static List<LevelUnit> BuildUnits(TerrainSample sample, List<CrewSpawn> crew)
        {
            List<LevelUnit> sceneUnits = BuildUnitsFromScene(sample, crew);
            if (HasBothTeams(sceneUnits))
                return sceneUnits;
            return BuildScatteredUnits(sample);
        }

        /// <summary>
        /// 场景原摆位优先：展示场里的 Crew 已经是“脚底踩在地面上”的摆法，直接转成关卡坐标。
        /// 任一队缺席时返回空表，由 <see cref="BuildScatteredUnits"/> 兜底。
        /// </summary>
        static List<LevelUnit> BuildUnitsFromScene(TerrainSample sample, List<CrewSpawn> crew)
        {
            var units = new List<LevelUnit>(crew.Count);
            if (crew == null || crew.Count == 0)
                return units;

            for (int i = 0; i < crew.Count; i++)
            {
                CrewSpawn source = crew[i];
                float x = source.WorldX - sample.OriginX;
                float z = source.WorldZ - sample.OriginZ;
                if (x <= 0f || z <= 0f || x >= sample.SizeX || z >= sample.SizeZ)
                    continue;

                int col = Mathf.Clamp(Mathf.FloorToInt(x / 2f), 0, sample.Cols - 1);
                int row = Mathf.Clamp(Mathf.FloorToInt(z / 2f), 0, sample.Rows - 1);
                if (sample.Heights[col + row * sample.Cols] <= 0f)
                    continue;

                bool captain = source.Name.IndexOf("Captain", StringComparison.OrdinalIgnoreCase) >= 0;
                string type = source.TeamIndex == 0
                    ? (captain ? "redCrewCaptain" : "redCrew")
                    : (captain ? "cabinBoyCaptain" : "cabinBoy");
                units.Add(new LevelUnit(
                    type, source.TeamIndex, x, z, 5,
                    DefaultLoadout()));
            }
            return units;
        }

        /// <summary>
        /// 没有场景单位时的兜底：在实心格上做最远点采样，7 个单位散在全图而不是挤在角落 2×2。
        /// 队伍按选点顺序交替，双方都会落在较刁钻的远端格。
        /// </summary>
        static List<LevelUnit> BuildScatteredUnits(TerrainSample sample)
        {
            var cells = new List<Vector2Int>();
            for (int row = 1; row + 1 < sample.Rows; row++)
            {
                for (int col = 1; col + 1 < sample.Cols; col++)
                {
                    if (sample.Heights[col + row * sample.Cols] > 0f)
                        cells.Add(new Vector2Int(col, row));
                }
            }

            if (cells.Count == 0)
                return new List<LevelUnit>();

            var chosen = new List<Vector2Int>(7);
            Vector2 center = new Vector2(sample.Cols * 0.5f, sample.Rows * 0.5f);
            int first = 0;
            float firstDistance = float.PositiveInfinity;
            for (int i = 0; i < cells.Count; i++)
            {
                float distance = (cells[i] - center).sqrMagnitude;
                if (distance < firstDistance)
                {
                    firstDistance = distance;
                    first = i;
                }
            }
            chosen.Add(cells[first]);

            while (chosen.Count < 7 && chosen.Count < cells.Count)
            {
                int bestIndex = -1;
                float bestNearest = -1f;
                for (int i = 0; i < cells.Count; i++)
                {
                    if (chosen.Contains(cells[i]))
                        continue;
                    float nearest = float.PositiveInfinity;
                    for (int j = 0; j < chosen.Count; j++)
                        nearest = Mathf.Min(nearest, (cells[i] - chosen[j]).sqrMagnitude);
                    if (nearest > bestNearest)
                    {
                        bestNearest = nearest;
                        bestIndex = i;
                    }
                }
                if (bestIndex < 0)
                    break;
                chosen.Add(cells[bestIndex]);
            }

            string[] redTypes = { "redCrew", "redCrewCaptain", "redCrew", "redCrew" };
            string[] blueTypes = { "cabinBoy", "cabinBoyCaptain", "cabinBoy" };
            var units = new List<LevelUnit>(chosen.Count);
            int red = 0;
            int blue = 0;
            for (int i = 0; i < chosen.Count; i++)
            {
                int team = i % 2;
                string type = team == 0
                    ? redTypes[Mathf.Min(red, redTypes.Length - 1)]
                    : blueTypes[Mathf.Min(blue, blueTypes.Length - 1)];
                if (team == 0)
                    red++;
                else
                    blue++;

                Vector2Int cell = chosen[i];
                units.Add(new LevelUnit(
                    type, team,
                    (cell.x + 0.5f) * 2f, (cell.y + 0.5f) * 2f,
                    5,
                    DefaultLoadout()));
            }
            return units;
        }

        /// <summary>
        /// 现阶段的出战名单武器：炸弹（第一格，count=10 表示无限）+ 八枚金币
        /// （count=1，靠 <c>MaxReuses=8</c> 复用 8 次）。其余武器格在 HUD 上置灰不可按。
        /// </summary>
        static List<WeaponStack> DefaultLoadout()
        {
            return new List<WeaponStack>
            {
                new WeaponStack(WeaponId.Cannonball, 10),
                new WeaponStack(WeaponId.PiecesOfEight, 1),
            };
        }

        static bool HasBothTeams(List<LevelUnit> units)
        {
            bool red = false;
            bool blue = false;
            for (int i = 0; i < units.Count; i++)
            {
                if (units[i].teamIndex == 0)
                    red = true;
                else
                    blue = true;
            }
            return red && blue;
        }

        static void WriteGolden(LevelAssetPayload payload)
        {
            string folder = Path.Combine(Application.dataPath, "Data/Levels/_golden");
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, payload.assetName + ".json");
            File.WriteAllText(path, LevelAssetJson.Write(payload), new UTF8Encoding(false));
        }

        static void WriteReport(StringBuilder report)
        {
            string root = Directory.GetParent(Application.dataPath).Parent.FullName;
            string path = Path.Combine(root, "export", "showcase-levels-report.txt");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, report.ToString(), new UTF8Encoding(false));
            Debug.Log(LogTag + " 报告：" + path);
        }
    }
}
