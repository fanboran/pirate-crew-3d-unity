using System;
using CheckersBrawl.EditorTools.SceneKits;
using UnityEditor;
using UnityEngine;

namespace CheckersBrawl.EditorTools
{
    /// <summary>
    /// 三张展示场的可玩套件登记。内容 prefab 由
    /// <see cref="ShowcasePlayableLevelBuilder"/> 自动生成；本类只把「关卡号 + 件 id → prefab」
    /// 登记进套件注册表，让运行时 <c>RuntimeSceneArt</c> 能实例化它们。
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
            if (AssetDatabase.LoadAssetAtPath<GameObject>(path) == null)
            {
                throw new InvalidOperationException("缺内容 prefab " + path
                    + "（先跑 CheckersBrawl/关卡/生成展示场可玩关卡（自动））");
            }
        }
    }
}
