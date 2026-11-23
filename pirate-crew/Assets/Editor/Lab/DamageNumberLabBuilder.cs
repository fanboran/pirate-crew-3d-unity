using System.Collections.Generic;
using System.IO;
using PirateCrew.Fx;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PirateCrew.EditorTools
{
    /// <summary>
    /// 生成「伤害数字实验室」场景：整场景复制 PixelartPilot（保住场景内嵌网格/材质引用），
    /// 删掉多余道具，只留像素化相机、地板、太阳、一名船员，再挂自动弹数字的驱动。
    ///
    /// 目的：在**游戏内真实像素化管线**下逐帧观察数字的尺寸/描边/可读性，而不是脱离引擎的预览图。
    /// </summary>
    public static class DamageNumberLabBuilder
    {
        const string SourceScene = "Assets/Scenes/Pixelart/PixelartPilot.unity";
        const string LabScene = "Assets/Scenes/Lab/DamageNumberLab.unity";

        /// <summary>要删掉的道具（按对象名，递归查找）。</summary>
        static readonly string[] DeleteNames =
        {
            "Step1", "Step2", "Step3",
            "PillarA", "PillarB", "CrateOnStep2", "PixelartWarmLamp",
        };

        [MenuItem("PirateCrew/Lab/重建伤害数字实验室")]
        public static void Build()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(LabScene) ?? "Assets/Scenes/Lab");
            AssetDatabase.DeleteAsset(LabScene);
            if (!AssetDatabase.CopyAsset(SourceScene, LabScene))
            {
                Debug.LogError("[DamageNumberLabBuilder] 复制场景失败：" + SourceScene);
                return;
            }

            AssetDatabase.Refresh();
            Scene lab = EditorSceneManager.OpenScene(LabScene, OpenSceneMode.Single);

            // 删掉多余道具（递归找；只删场景里的实例，不动资产）。
            var toDelete = new List<GameObject>();
            foreach (GameObject root in lab.GetRootGameObjects())
            {
                foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                {
                    foreach (string name in DeleteNames)
                    {
                        if (t.name == name)
                        {
                            toDelete.Add(t.gameObject);
                            break;
                        }
                    }
                }
            }
            foreach (GameObject go in toDelete)
            {
                if (go != null)
                    Object.DestroyImmediate(go);
            }

            // 找相机 / 船员锚点。
            Camera camera = null;
            Vector3 anchor = new Vector3(0f, 1.2f, 0f);
            foreach (GameObject root in lab.GetRootGameObjects())
            {
                foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                {
                    if (camera == null && t.name == "PixelartPilotCamera")
                        camera = t.GetComponent<Camera>();
                    if (t.name == "CrewRed")
                        anchor = t.position + Vector3.up * 1.2f;
                }
            }

            if (camera == null)
            {
                Debug.LogError("[DamageNumberLabBuilder] 实验室场景里找不到 PixelartPilotCamera。");
                return;
            }

            // 近景机位：对准船员胸口，保证 0.6 世界单位的数字在画面里足够大。
            Vector3 crewPosition = anchor - Vector3.up * 1.2f;
            Vector3 camPosition = crewPosition + new Vector3(4.5f, 3.2f, 4.5f);
            Vector3 lookTarget = crewPosition + Vector3.up * 1.1f;
            camera.transform.SetPositionAndRotation(
                camPosition, Quaternion.LookRotation(lookTarget - camPosition, Vector3.up));
            camera.fieldOfView = 38f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.05f, 0.06f, 0.09f, 1f);

            // 数字是透明件：rig 必须建 Overlay 相机（渲染器 3 = PixelartOverlay）。
            foreach (MonoBehaviour mb in camera.GetComponents<MonoBehaviour>())
            {
                if (mb == null || mb.GetType().Name != "PixelartCameraRig")
                    continue;
                var rso = new SerializedObject(mb);
                rso.FindProperty("overlayRendererIndex").intValue = 3;
                // 与 Battle 同取景档：pixelScale 3 / worldPerPixel 0.0416667（可见高约 15 单位）。
                rso.FindProperty("pixelScale").intValue = 3;
                rso.FindProperty("worldPerPixel").floatValue = 0.0416667f;
                rso.ApplyModifiedPropertiesWithoutUndo();
                break;
            }

            var driverGo = new GameObject("DamageNumberLabDriver");
            driverGo.transform.position = anchor;
            var driver = driverGo.AddComponent<DamageNumberLabDriver>();
            var so = new SerializedObject(driver);
            so.FindProperty("targetCamera").objectReferenceValue = camera;
            so.FindProperty("spawnAnchor").vector3Value = anchor;
            so.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.SaveScene(lab, LabScene);
            AssetDatabase.Refresh();
            Debug.Log("[DamageNumberLabBuilder] 已生成 " + LabScene + "，出字点 " + anchor);
        }
    }
}
