using System;
using System.Collections.Generic;
using System.Text;
using CheckersBrawl.Battle;
using CheckersBrawl.Debugging;
using CheckersBrawl.Rendering.Pixelart;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CheckersBrawl.EditorTools
{
    /// <summary>
    /// 给全部 Pixelart 调试场装**统一自由镜头**（<see cref="DebugOrbitCamera"/>），并把像素 rig
    /// 切到编辑态预览（<see cref="PixelartCameraRig.runInEditMode"/> = true）。
    ///
    /// 【覆盖范围】10 个调试场；AssetInspect / CharCamDebug / CrewProbe 的镜头由各自控制器写
    /// （面板/滑杆是它们的用途），只统一 rig 的编辑态预览，不重复挂共用组件。
    /// GemAtelierShowcase 是全屏 shader 场，自由镜头由它自己的装配器挂
    /// <see cref="GemAtelierOrbitView"/> 驱动材质视角，不在本清单里。
    ///
    /// 【焦点怎么来】优先用各场装配脚本的构图中心（见 <c>ResolveFocus</c> 的表）；
    /// 表外的场用「相机视线到场景内容包围盒中心的最近点」兜底。
    ///
    /// 【不打扰当前编辑】按 additive 打开每个场景、装完保存再关，不切换也不保存用户当前场景。
    /// 入口：菜单 CheckersBrawl/Pixelart/给调试场装自由镜头，或 bridge call
    /// <c>CheckersBrawl.EditorTools.DebugCameraInstaller.InstallAll</c>。
    /// </summary>
    public static class DebugCameraInstaller
    {
        const string LogTag = "[DebugCameraInstaller]";

        /// <summary>Pixelart 调试场全集（顺序无关）。</summary>
        static readonly string[] ScenePaths =
        {
            "Assets/Scenes/Pixelart/GeometryProbe.unity",
            "Assets/Scenes/Pixelart/PixelartAssetInspect.unity",
            "Assets/Scenes/Pixelart/PixelartCharCamDebug.unity",
            "Assets/Scenes/Pixelart/PixelartCloud.unity",
            "Assets/Scenes/Pixelart/PixelartCrewProbe.unity",
            "Assets/Scenes/Pixelart/PixelartGemMap.unity",
            "Assets/Scenes/Pixelart/PixelartGemSlab.unity",
            "Assets/Scenes/Pixelart/PixelartMechAnim.unity",
            "Assets/Scenes/Pixelart/PixelartMechDemo.unity",
            "Assets/Scenes/Pixelart/PixelartPilot.unity",
        };

        /// <summary>镜头由各自控制器接管的场：只统一 rig 编辑态预览，不挂共用组件。</summary>
        static readonly HashSet<string> ControllerOwnedScenes = new HashSet<string>
        {
            "PixelartAssetInspect",
            "PixelartCharCamDebug",
            "PixelartCrewProbe",
        };

        /// <summary>方位要对齐实机基准 45°（yaw 0）的场：Mech 两场的原始机位是镜像对角线。</summary>
        static readonly HashSet<string> AlignToBaseAzimuthScenes = new HashSet<string>
        {
            "PixelartMechAnim",
            "PixelartMechDemo",
        };

        /// <summary>各场装配脚本写死的构图中心（米）；未列出的场用内容包围盒兜底。</summary>
        static readonly Dictionary<string, Vector3> FramingTargets = new Dictionary<string, Vector3>
        {
            { "GeometryProbe", new Vector3(1.85f, 1.0f, 0f) },
            { "PixelartGemMap", new Vector3(0f, 9.6f, 0f) },
            { "PixelartGemSlab", new Vector3(0f, 2.6f, 1.0f) },
            { "PixelartPilot", new Vector3(0f, 1.2f, 0f) },
        };

        [MenuItem("CheckersBrawl/Pixelart/给调试场装自由镜头")]
        public static void InstallAll()
        {
            var report = new StringBuilder();
            int installed = 0;
            int skipped = 0;

            foreach (string path in ScenePaths)
            {
                Scene scene = SceneManager.GetSceneByPath(path);
                bool alreadyLoaded = scene.IsValid() && scene.isLoaded;
                if (!alreadyLoaded)
                    scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);

                if (!scene.IsValid() || !scene.isLoaded)
                {
                    report.AppendLine("× 打不开：" + path);
                    continue;
                }

                string line = InstallOne(scene);
                CountLine(line, ref installed, ref skipped);
                report.AppendLine(line);

                if (!alreadyLoaded && scene.isDirty)
                    EditorSceneManager.SaveScene(scene);
                if (!alreadyLoaded)
                    EditorSceneManager.CloseScene(scene, true);
            }

            AssetDatabase.Refresh();
            Debug.Log(LogTag + " 完成：装组件 " + installed + " 场，仅统一预览 " + skipped + " 场。\n" + report);
        }

        static void CountLine(string line, ref int installed, ref int skipped)
        {
            if (line.StartsWith("√ 组件", StringComparison.Ordinal))
                installed++;
            else
                skipped++;
        }

        /// <summary>
        /// 清理旧管线残留：删除场景里名为 <c>Pixelart Cast Camera</c> 的透视相机（它和正交主相机
        /// 同为 depth 0 / 直出屏幕，会按 URP 的同深度顺序抢屏），并把显示相机裁剪面统一到
        /// <see cref="CameraFraming.OrthoNearClip"/> / <see cref="CameraFraming.OrthoFarClip"/>。
        /// </summary>
        [MenuItem("CheckersBrawl/Pixelart/清理调试场旧相机")]
        public static void CleanupLegacyCameras()
        {
            var report = new StringBuilder();
            foreach (string path in ScenePaths)
            {
                Scene scene = SceneManager.GetSceneByPath(path);
                bool alreadyLoaded = scene.IsValid() && scene.isLoaded;
                if (!alreadyLoaded)
                    scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);

                if (!scene.IsValid() || !scene.isLoaded)
                {
                    report.AppendLine("× 打不开：" + path);
                    continue;
                }

                Camera display = FindDisplayCamera(scene);
                var legacy = new List<GameObject>();
                foreach (GameObject root in scene.GetRootGameObjects())
                {
                    foreach (Camera cam in root.GetComponentsInChildren<Camera>(true))
                    {
                        if (cam.name.IndexOf("Cast", StringComparison.OrdinalIgnoreCase) >= 0)
                            legacy.Add(cam.gameObject);
                    }
                }

                foreach (GameObject go in legacy)
                    UnityEngine.Object.DestroyImmediate(go);

                if (display != null)
                {
                    display.nearClipPlane = CameraFraming.OrthoNearClip;
                    display.farClipPlane = CameraFraming.OrthoFarClip;
                    EditorUtility.SetDirty(display);
                }

                if (legacy.Count > 0 || display != null)
                    EditorSceneManager.MarkSceneDirty(scene);

                report.AppendLine("· " + scene.name + "：删旧相机 " + legacy.Count + " 台，显示相机 near/far = "
                    + CameraFraming.OrthoNearClip + "/" + CameraFraming.OrthoFarClip);

                if (!alreadyLoaded && scene.isDirty)
                    EditorSceneManager.SaveScene(scene);
                if (!alreadyLoaded)
                    EditorSceneManager.CloseScene(scene, true);
            }

            AssetDatabase.Refresh();
            Debug.Log(LogTag + " 旧相机清理完成。\n" + report);
        }

        static string InstallOne(Scene scene)
        {
            string sceneName = scene.name;
            Camera display = FindDisplayCamera(scene);
            if (display == null)
                return "× " + sceneName + "：找不到带 PixelartCameraRig 的显示相机";

            var rig = display.GetComponent<PixelartCameraRig>();
            bool rigWasEditMode = rig.runInEditMode;
            if (!rigWasEditMode)
            {
                rig.runInEditMode = true;
                // ExecuteAlways 的 OnEnable 重跑一次，编辑态立刻按 15 m 取景。
                rig.enabled = false;
                rig.enabled = true;
            }

            if (ControllerOwnedScenes.Contains(sceneName))
            {
                EditorSceneManager.MarkSceneDirty(scene);
                return "· " + sceneName + "：" + display.name + " 由场控制器接管输入"
                    + (rigWasEditMode ? "（rig 已是编辑态预览）" : "（rig 已开编辑态预览）");
            }

            Vector3 focus = ResolveFocus(scene, display);
            float distance = Mathf.Max(1f, Vector3.Distance(display.transform.position, focus));
            float yaw = AlignToBaseAzimuthScenes.Contains(sceneName)
                ? 0f
                : YawOf(display.transform.position - focus);
            const float pitch = CameraFraming.BasePitchDegrees;

            var orbit = display.GetComponent<DebugOrbitCamera>();
            if (orbit == null)
                orbit = display.gameObject.AddComponent<DebugOrbitCamera>();
            orbit.Configure(focus, yaw, pitch, distance);
            EditorUtility.SetDirty(orbit);
            EditorSceneManager.MarkSceneDirty(scene);

            return "√ 组件 " + sceneName + "：" + display.name
                + " focus=" + focus.ToString("0.##")
                + " yaw=" + yaw.ToString("0.#") + "° pitch=" + pitch.ToString("0.#") + "°"
                + " dist=" + distance.ToString("0.#")
                + (rigWasEditMode ? "" : "（rig 已开编辑态预览）");
        }

        /// <summary>显示相机 = 带 PixelartCameraRig、名字不含 Cast 的那台（Cast 是阴影投掷相机）。</summary>
        static Camera FindDisplayCamera(Scene scene)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                foreach (Camera cam in root.GetComponentsInChildren<Camera>(true))
                {
                    if (cam.name.IndexOf("Cast", StringComparison.OrdinalIgnoreCase) >= 0)
                        continue;
                    if (cam.GetComponent<PixelartCameraRig>() == null)
                        continue;
                    return cam;
                }
            }
            return null;
        }

        /// <summary>构图中心：优先装配脚本表值；否则相机视线到内容包围盒中心的最近点。</summary>
        static Vector3 ResolveFocus(Scene scene, Camera cam)
        {
            if (FramingTargets.TryGetValue(scene.name, out Vector3 target))
                return target;

            bool hasBounds = false;
            Bounds bounds = default;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
                {
                    if (!renderer.enabled || !renderer.gameObject.activeInHierarchy)
                        continue;
                    if (renderer.name.IndexOf("Sky", StringComparison.OrdinalIgnoreCase) >= 0)
                        continue;
                    // 排除天空球/远海这类把包围盒撑到几百米的网格。
                    Vector3 size = renderer.bounds.size;
                    if (size.x > 400f || size.y > 400f || size.z > 400f)
                        continue;
                    if (!hasBounds)
                    {
                        bounds = renderer.bounds;
                        hasBounds = true;
                    }
                    else
                    {
                        bounds.Encapsulate(renderer.bounds);
                    }
                }
            }

            Transform t = cam.transform;
            float distance = CameraFraming.BaseDistance;
            if (hasBounds)
                distance = Mathf.Clamp(Vector3.Dot(bounds.center - t.position, t.forward), 1f, 500f);
            return t.position + t.forward * distance;
        }

        /// <summary>机位偏移（焦点→相机）→ 战斗口径 yaw（0 = 实机基准方位 45°）。</summary>
        static float YawOf(Vector3 offset)
        {
            float worldAzimuth = Mathf.Atan2(offset.x, offset.z) * Mathf.Rad2Deg;
            return Mathf.Repeat(worldAzimuth - 45f + 180f, 360f) - 180f;
        }
    }
}
