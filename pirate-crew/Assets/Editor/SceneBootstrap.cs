using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;

namespace PirateCrew.EditorTools
{
    /// <summary>
    /// 编辑器侧场景/资产的**公共装配原语**：菜单屏场景共用的相机与 EventSystem 创建，
    /// 以及幂等的「同名资产复用、没有就新建」辅助。
    ///
    /// 【为什么合并】<c>SceneSetup</c>（主菜单）与 <c>ManagementSceneSetup</c>（管理三屏）
    /// 此前各留一份逐字相同的 <c>CreateEventSystem</c> / <c>CreateCamera</c>；
    /// <c>DataAssetGenerator</c> 与 <c>Levels/LevelDataMigrator</c> 也各留一份
    /// <c>EnsureAsset&lt;T&gt;</c>。克隆体各自演化会让「同一屏的相机清屏色/标签」出现分叉，
    /// 故收到一处，调用方只剩一句委托。
    ///
    /// 【边界】只放跨脚本复用的最小件；场景内容、保存路径、Build Settings 登记仍归各自装配脚本。
    /// </summary>
    public static class SceneBootstrap
    {
        /// <summary>建 EventSystem（含旧输入模块，与工程运行时输入口径一致）。</summary>
        public static void CreateEventSystem()
        {
            new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
        }

        /// <summary>建主相机（挂 AudioListener、打 MainCamera 标签、纯色清屏）。</summary>
        public static Camera CreateCamera(Color clearColor)
        {
            var go = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener));
            go.tag = "MainCamera";

            var camera = go.GetComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = clearColor;
            return camera;
        }

        /// <summary>路径已有资产则复用，否则新建并落盘。返回可继续覆盖字段的实例。</summary>
        public static T EnsureAsset<T>(string path) where T : ScriptableObject
        {
            T asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset != null)
                return asset;

            asset = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }
    }
}
