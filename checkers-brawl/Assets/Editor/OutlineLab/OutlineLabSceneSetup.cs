using CheckersBrawl.Battle;
using CheckersBrawl.Core;
using CheckersBrawl.Debugging;
using CheckersBrawl.OutlineLab;
using CheckersBrawl.Rendering.Pixelart;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace CheckersBrawl.EditorTools
{
    public static class OutlineLabSceneSetup
    {
        public static string ScenePath=>SceneNames.PathOf(SceneNames.OutlineLab);

        [MenuItem("CheckersBrawl/Scenes/状态描边实验室/打开实验室")]
        public static void Open()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath)!=null)
                EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            else
                Build();
        }

        [MenuItem("CheckersBrawl/Scenes/状态描边实验室/重建场景")]
        static void Rebuild()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (!EditorDestructiveGuard.ConfirmSceneReplacement("重建状态描边与物件指示实验室")) return;
            Build();
        }

        public static void Build()
        {
            var existing=AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath);
            GameObject specimen=null;
            if(existing!=null)
            {
                var old=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
                foreach(var root in old.GetRootGameObjects())
                    if(root.TryGetComponent(out OutlineLabHost host))
                    {
                        var slot=new SerializedObject(host).FindProperty("specimenPrefab");
                        if(slot!=null) specimen=slot.objectReferenceValue as GameObject;
                        break;
                    }
            }

            if (specimen==null)
                specimen=AssetDatabase.LoadAssetAtPath<GameObject>(
                    "Assets/Art/Models/SceneKit/OutlineLab/PrismInstrument.fbx");
            if (specimen==null)
                throw new System.InvalidOperationException("The prism instrument export has not been imported.");

            var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var cameraObject=new GameObject("Camera | PostLine comparison");
            cameraObject.tag="MainCamera";
            var camera=cameraObject.AddComponent<Camera>();
            camera.orthographic=true;
            camera.orthographicSize=PixelScaleContract.ReferenceVisibleMeters*.5f;
            camera.nearClipPlane=.30f;
            camera.farClipPlane=150f;
            camera.clearFlags=CameraClearFlags.SolidColor;
            camera.backgroundColor=new Color(.088f,.114f,.154f);
            cameraObject.AddComponent<AudioListener>();
            var urp=camera.GetUniversalAdditionalCameraData();
            urp.renderPostProcessing=true;
            urp.requiresColorOption=CameraOverrideOption.On;
            urp.requiresDepthOption=CameraOverrideOption.On;
            var rig=cameraObject.AddComponent<PixelartCameraRig>();
            rig.pixelScale=PixelartCameraRig.PixelScaleDefault;
            rig.runInEditMode=true;
            rig.deriveOrthographicSize=true;
            var orbit=cameraObject.AddComponent<DebugOrbitCamera>();
            orbit.Configure(new Vector3(0,.63f,.32f),OutlineLabHost.HomeYaw,CameraFraming.BasePitchDegrees,54f);

            var sunGo=new GameObject("Key | Warm directional");
            var sun=sunGo.AddComponent<Light>();
            sun.type=LightType.Directional;
            sun.color=new Color(1f,.931f,.82f);
            sun.intensity=1.12f;
            sun.shadows=LightShadows.Hard;
            sun.shadowStrength=.82f;
            sun.shadowBias=.06f;
            sun.shadowNormalBias=.33f;
            sunGo.transform.rotation=Quaternion.Euler(53f,32f,0f);
            RenderSettings.sun=sun;
            RenderSettings.ambientMode=AmbientMode.Flat;
            RenderSettings.ambientLight=new Color(.53f,.63f,.74f);
            RenderSettings.fog=false;
            rig.sun=sun;
            rig.lightIntensity=1f;

            var lab=new GameObject("Outline Lab").AddComponent<OutlineLabHost>();
            lab.Bind(camera,orbit,sun,specimen);
            if (!EditorSceneManager.SaveScene(scene,ScenePath))
                throw new System.InvalidOperationException("Unable to save " + ScenePath);
            AssetDatabase.Refresh();
        }
    }
}
