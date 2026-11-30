using System.Collections.Generic;
using System.IO;
using PirateCrew.EditorTools.BuildSystem;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace PirateCrew.EditorTools
{
    /// <summary>
    /// 机械示范出图播放器：走开发场景集（含 PixelartMechDemo），绕开发行包预检。
    /// 输出 external/mech-demo-player/PirateCrew3D_MechDemo.exe。
    /// </summary>
    public static class MechDemoCaptureBuild
    {
        [MenuItem("PirateCrew/Pixelart/构建机械示范出图播放器")]
        public static void Build()
        {
            string projectRoot = Directory.GetParent(Application.dataPath).FullName;
            string repoRoot = Directory.GetParent(projectRoot).FullName;
            string outDir = Path.Combine(repoRoot, "external", "mech-demo-player");
            Directory.CreateDirectory(outDir);

            var scenes = new List<string>();
            foreach (string name in BuildScenes.DevelopmentSet())
                scenes.Add(BuildScenes.PathOf(name));

            var options = new BuildPlayerOptions
            {
                scenes = scenes.ToArray(),
                locationPathName = Path.Combine(outDir, "PirateCrew3D_MechDemo.exe"),
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.Development,
            };

            BuildReport report = BuildPipeline.BuildPlayer(options);
            Debug.Log("[MechDemoBuild] scenes=" + scenes.Count + " result="
                + report.summary.result + " size=" + report.summary.totalSize
                + " out=" + options.locationPathName);
            EditorApplication.Exit(report.summary.result == BuildResult.Succeeded ? 0 : 1);
        }
    }
}
