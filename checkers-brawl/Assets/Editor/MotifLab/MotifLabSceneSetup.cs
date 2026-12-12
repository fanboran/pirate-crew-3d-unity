using System.IO;
using CheckersBrawl.Battle;
using CheckersBrawl.Core;
using CheckersBrawl.Debugging;
using CheckersBrawl.MotifLab;
using CheckersBrawl.MotifLab.Demos;
using CheckersBrawl.Rendering.Pixelart;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace CheckersBrawl.EditorTools
{
    /// <summary>
    /// 装配并保存多母题表现力合集场景（<c>Assets/Scenes/Lab/MotifLab.unity</c>）。
    /// </summary>
    public static class MotifLabSceneSetup
    {
        public static readonly string ScenePath = SceneNames.PathOf(SceneNames.MotifLab);

        [MenuItem("CheckersBrawl/Scenes/重建 MotifLab 场景")]
        public static void BuildFromMenu()
        {
            if (!EditorDestructiveGuard.ConfirmSceneReplacement("重建 MotifLab 表现力实验场景"))
                return;
            Build();
        }

        public static bool Build()
        {
            string dir = Path.GetDirectoryName(ScenePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);

            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            MotifAtmosphere initial = new CyberGridDemo().Atmosphere;

            // 1. 主相机：标准 30° 俯视正交 + PixelartCameraRig（2× / 1/36m）+ DebugOrbitCamera
            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = PixelScaleContract.ReferenceVisibleMeters * 0.5f;
            cam.nearClipPlane = 0.3f;
            cam.farClipPlane = 300f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = initial.BackgroundColor;

            camGo.AddComponent<AudioListener>();

            UniversalAdditionalCameraData camData = cam.GetUniversalAdditionalCameraData();
            if (camData != null)
            {
                camData.renderPostProcessing = true;
                camData.requiresColorOption = CameraOverrideOption.On;
                camData.requiresDepthOption = CameraOverrideOption.On;
            }

            var rig = camGo.AddComponent<PixelartCameraRig>();
            rig.pixelScale = PixelartCameraRig.PixelScaleDefault;
            rig.runInEditMode = true;
            rig.deriveOrthographicSize = true;
            rig.lightIntensity = 1f;

            var orbit = camGo.AddComponent<DebugOrbitCamera>();
            orbit.Configure(initial.DefaultFocus, initial.DefaultYaw, CameraFraming.BasePitchDegrees, CameraFraming.BaseDistance);

            // 2. 唯一平行主光（按各示例氛围在运行期切换）
            var sunGo = new GameObject("Sun");
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = initial.SunColor;
            sun.intensity = initial.SunIntensity;
            sun.shadows = initial.CastShadows ? LightShadows.Hard : LightShadows.None;
            sun.shadowStrength = initial.ShadowStrength;
            sun.shadowBias = 0.06f;
            sun.shadowNormalBias = 0.65f;
            sunGo.transform.eulerAngles = initial.SunEuler;

            RenderSettings.sun = sun;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = initial.AmbientColor;
            RenderSettings.fog = false;
            rig.sun = sun;

            // 3. MotifLab 宿主与舞台根节点（显式注入，避免任何运行期查找）
            var hostGo = new GameObject("MotifLabHost");
            var stageGo = new GameObject("StageRoot");
            stageGo.transform.SetParent(hostGo.transform, false);

            var autumnModel = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Art/Models/SceneKit/MotifLab/Motif_AutumnTorii.fbx");
            if (autumnModel == null)
                Debug.LogWarning("[MotifLabSceneSetup] 未找到 Motif_AutumnTorii.fbx，请先导出 Blender 模型。");

            var auroraModel = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Art/Models/SceneKit/MotifLab/Motif_AuroraGlacier.fbx");
            if (auroraModel == null)
                Debug.LogWarning("[MotifLabSceneSetup] 未找到 Motif_AuroraGlacier.fbx，请先导出 Blender 模型。");

            var desertModel = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Art/Models/SceneKit/MotifLab/Motif_DesertSandsea.fbx");
            if (desertModel == null)
                Debug.LogWarning("[MotifLabSceneSetup] 未找到 Motif_DesertSandsea.fbx，请先导出 Blender 模型。");

            var inkModel = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Art/Models/SceneKit/MotifLab/Motif_InkShanshui.fbx");
            if (inkModel == null)
                Debug.LogWarning("[MotifLabSceneSetup] 未找到 Motif_InkShanshui.fbx，请先导出 Blender 模型。");

            var host = hostGo.AddComponent<MotifLabHost>();
            host.Wire(rig, orbit, cam, sun, stageGo.transform, autumnModel, auroraModel, desertModel, inkModel);

            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene(), ScenePath);
            AssetDatabase.Refresh();
            Debug.Log("[MotifLabSceneSetup] 已保存场景 → " + ScenePath);
            return true;
        }
    }
}
