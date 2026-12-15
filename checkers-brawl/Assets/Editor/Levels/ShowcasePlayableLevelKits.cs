using System;
using CheckersBrawl.Battle.Terrain;
using CheckersBrawl.EditorTools.SceneKits;
using UnityEditor;
using UnityEngine;

namespace CheckersBrawl.EditorTools
{
    /// <summary>
    /// 三张展示场的可玩套件登记。内容 prefab 由展示场场景烘焙管线生成；
    /// 本类只把「关卡号 + 件 id → prefab」登记进套件注册表，让运行时
    /// <c>RuntimeSceneArt</c> 能实例化它们。
    /// </summary>
    [SceneKitBaker("gem_map", 2, new[] { 1 },
        modelPath: "Assets/Art/Models/SceneKit/GemMap.prefab",
        prefabPath: "Assets/Art/Models/SceneKit/GemMapLevel.prefab",
        blenderSource: "tools/blender/scene/crystal/gem_map.py")]
    public static class GemMapLevelKit
    {
        public static void Bake()
        {
            ShowcaseLevelKitAssert.RequirePrefab("Assets/Art/Models/SceneKit/GemMapLevel.prefab");
        }
    }

    [SceneKitBaker("mech_demo", 3, new[] { 1 },
        modelPath: "Assets/Art/Models/SceneKit/MechDemo.fbx",
        prefabPath: "Assets/Art/Models/SceneKit/MechDemoLevel.prefab",
        blenderSource: "tools/blender/scene/mechdemo/build_demo.py")]
    public static class MechDemoLevelKit
    {
        public static void Bake()
        {
            ShowcaseLevelKitAssert.RequirePrefab("Assets/Art/Models/SceneKit/MechDemoLevel.prefab");
        }
    }

    [SceneKitBaker("mech_anim", 4, new[] { 1 },
        modelPath: "Assets/Art/Models/SceneKit/MechAnim.fbx",
        prefabPath: "Assets/Art/Models/SceneKit/MechAnimLevel.prefab",
        blenderSource: "tools/blender/scene/mechdemo/build_anim.py")]
    public static class MechAnimLevelKit
    {
        public static void Bake()
        {
            ShowcaseLevelKitAssert.RequirePrefab("Assets/Art/Models/SceneKit/MechAnimLevel.prefab");
        }
    }

    static class ShowcaseLevelKitAssert
    {
        public static void RequirePrefab(string path)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null)
            {
                throw new InvalidOperationException("缺内容 prefab " + path
                    + "（内容 prefab 是仓库资产；缺件时需先从源头重新生成）");
            }
            if (prefab.GetComponentInChildren<TerrainSurfaceMarker>(true) == null)
            {
                throw new InvalidOperationException("内容 prefab " + path
                    + " 未声明任何可站面（在平台对象上挂 TerrainSurfaceMarker 后再烘套件）");
            }
        }
    }
}
