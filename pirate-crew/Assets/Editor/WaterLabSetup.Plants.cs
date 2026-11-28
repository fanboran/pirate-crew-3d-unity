// WaterLabSetup 的 I6b 植物系统挂接 分片。
// 入口与契约见 WaterLabSetup.cs。
// 本文件只含搬运成员，逻辑未改。

using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using PirateCrew.WaterLab;

namespace PirateCrew.EditorTools
{
    public static partial class WaterLabSetup
    {
        /// <summary>
        /// I6b 植物系统挂接（ReplicaMode 专属；回退链走 <see cref="CreateBottomProps"/>）。
        /// 按 G-plants.md §5 集成规格：原作 Beach 子树挂点（Coastal/CoralReef/Grassland
        /// + 13 类名空节点，Transform 恒等——placement.json world 全 identity）+ 13 材质
        /// （<see cref="ReplicaPlantTable.CreateMaterial"/> 真值逐字落盘）+ 13 凸包网格
        /// （<see cref="WaterLabPlantBake.EnsureHullMeshes"/> 资产）→ ReplicaPlantDriver
        /// 注入后由其自举（new 系统/分布/每帧 Tick+Draw，见系统侧 I6b 段）。
        /// </summary>
        static void EnsurePlants()
        {
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(ShaderPathPlant);
            if (shader == null)
            {
                Debug.LogError($"[WaterLabSetup] 找不到植物 shader：{ShaderPathPlant}（I6a 产物未入库？）");
                return;
            }
            var hulls = WaterLabPlantBake.EnsureHullMeshes();
            var table = ReplicaPlantTable.All;

            // 挂点树：组节点按表首现序建（= 原作 m_Children 序 Coastal/CoralReef/Grassland）。
            var beach = new GameObject("Beach");
            var groupNodes = new Dictionary<string, Transform>();
            foreach (var p in table)
                if (!groupNodes.ContainsKey(p.Group))
                {
                    var node = new GameObject(p.Group);
                    node.transform.SetParent(beach.transform, false);
                    groupNodes[p.Group] = node.transform;
                }

            var driverHulls = new Mesh[table.Length];
            var driverMaterials = new Material[table.Length];
            int mounted = 0;
            for (int i = 0; i < table.Length; i++)
            {
                var p = table[i];
                // 挂点（空 GameObject，纯占位——原作 Plant 组件的职责由 Driver 统一承载）
                var anchor = new GameObject(p.ClassName);
                anchor.transform.SetParent(groupNodes[p.Group], false);

                var atlas = AssetDatabase.LoadAssetAtPath<Texture2D>($"{PlantsFolder}/{p.AtlasName}.png");
                if (atlas == null)
                {
                    Debug.LogError($"[WaterLabSetup] 缺植物图集 {PlantsFolder}/{p.AtlasName}.png（I6a 产物），{p.ClassName} 材质落空。");
                    continue;
                }
                var mat = ReplicaPlantTable.CreateMaterial(p, atlas, shader);
                AssetDatabase.CreateAsset(mat, $"{MaterialFolder}/{p.ClassName}_01_Imposter.mat");
                driverHulls[i] = i < hulls.Length ? hulls[i] : null;
                driverMaterials[i] = mat;
                mounted++;
            }

            // 自驱件：只注参（序列化引用），系统生命周期由 Driver.Awake 自举——
            // 重开场景/进 Play 都不依赖装配期内存态（同 CreateSimulation 模式）。
            var driver = beach.AddComponent<ReplicaPlantDriver>();
            driver.Hulls = driverHulls;
            driver.Materials = driverMaterials;
            driver.GroundSnapshot = AssetDatabase.LoadAssetAtPath<TextAsset>(ReplicaGroundPath);
            driver.WaterSnapshot = AssetDatabase.LoadAssetAtPath<TextAsset>(ReplicaWaterPath);
            driver.FertilitySnapshot = AssetDatabase.LoadAssetAtPath<TextAsset>(
                "Assets/Art/WaterLabReplica/MenuFertility1024.bytes"); // 肥力门控数据件（主菜单 dump；缺省回退恒 1 并告警）

            // cb0[40] 环境色（R2 抓帧实读定案，见 Driver.MenuAmbient 注释；与
            // CreateLighting 的 RenderSettings.ambientLight 同值——重开场景后由
            // Driver.Awake 重设）。
            ReplicaPlantSystem.AmbientOverride = ReplicaPlantDriver.MenuAmbient;

            Debug.Log($"[WaterLabSetup] I6b 植物：Beach 树 13 挂点（Coastal/CoralReef/Grassland）、" +
                $"材质/凸包就绪 {mounted}/{table.Length}（hull 资产在 {WaterLabPlantBake.HullFolder}），" +
                "ReplicaPlantDriver 自举（Update Tick+Draw；seed/环境色/实时水场=运行时专用 TODO）");
        }
    }
}
