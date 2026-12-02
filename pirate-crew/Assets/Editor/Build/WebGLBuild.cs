using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace PirateCrew.EditorTools.BuildSystem
{
    /// <summary>
    /// WebGL 试玩包：把发行场景集原样出成浏览器可跑的静态站点。
    ///
    /// 【场景集】与 Windows 包共用 <see cref="BuildScenes.ReleaseSet"/>，不另立清单——
    /// 浏览器版少一个场景就意味着某条运行期跳转在网页上断链。
    ///
    /// 【压缩】Gzip + decompressionFallback：Unity 默认要求服务器给
    /// <c>Content-Encoding: gzip</c>，而本地静态服务器（python -m http.server）不给；
    /// 开 fallback 后加载器自带 JS 解压，任何静态托管都能直接打开。
    ///
    /// 【入口】菜单 PirateCrew/Build/WebGL 试玩包；无头
    ///   tools/headless/run.sh build PirateCrew.EditorTools.BuildSystem.WebGLBuild.BuildFromCommandLine
    /// </summary>
    public static class WebGLBuild
    {
        [MenuItem("PirateCrew/Build/WebGL 试玩包")]
        public static void BuildFromMenu()
        {
            Build();
        }

        /// <summary>无头入口：成功退出 0，失败退出 1。</summary>
        public static void BuildFromCommandLine()
        {
            bool ok = Build();
            EditorApplication.Exit(ok ? 0 : 1);
        }

        static bool Build()
        {
            if (!EditorUserBuildSettings.SwitchActiveBuildTarget(
                    BuildTargetGroup.WebGL, BuildTarget.WebGL))
            {
                Debug.LogError("[WebGLBuild] 切换 WebGL 构建目标失败——"
                    + "确认 2022.3.62f1 已安装 WebGL 支持模块。");
                return false;
            }

            PlayerSettings.SetScriptingBackend(NamedBuildTarget.WebGL, ScriptingImplementation.IL2CPP);
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
            PlayerSettings.WebGL.decompressionFallback = true;
            // 启动页 = 项目内自定义模板：大按钮 + 游戏体积，点击后才注入 loader 开始下载。
            PlayerSettings.WebGL.template = "PROJECT:PirateCrewLanding";
            // Battle 场景解压后约 68 MB，固定 256 MB 堆不够用；初始仍给 256 MB，
            // 开几何增长让 Unity 按需扩堆，避免一次性向浏览器要 1 GB 导致场景加载失败。
            PlayerSettings.WebGL.memorySize = 256;
            PlayerSettings.WebGL.memoryGrowthMode = WebGLMemoryGrowthMode.Geometric;

            string project = Directory.GetParent(Application.dataPath).FullName;
            string repo = Directory.GetParent(project).FullName;
            string outDir = Path.Combine(repo, "external", "build", "webgl");
            Directory.CreateDirectory(outDir);

            string[] names = BuildScenes.ReleaseSet();
            var scenes = new string[names.Length];
            for (int i = 0; i < names.Length; i++)
                scenes[i] = BuildScenes.PathOf(names[i]);

            var options = new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = outDir,
                target = BuildTarget.WebGL,
                options = BuildOptions.None,
            };

            BuildReport report = BuildPipeline.BuildPlayer(options);
            bool ok = report.summary.result == BuildResult.Succeeded;
            if (ok)
                StampGameSize(outDir, report.summary.totalSize);
            Debug.Log("[WebGLBuild] " + (ok ? "成功" : "失败")
                + " → " + outDir
                + "（" + report.summary.totalSize / (1024 * 1024) + " MB，"
                + report.summary.totalTime.TotalMinutes.ToString("F1") + " 分钟）");
            return ok;
        }

        /// <summary>把构建体积写进启动页的「游戏大小」（模板里留的 __GAME_SIZE__ 占位）。</summary>
        static void StampGameSize(string outDir, ulong totalBytes)
        {
            string indexPath = Path.Combine(outDir, "index.html");
            if (!File.Exists(indexPath))
                return;

            float mb = totalBytes / (1024f * 1024f);
            string size = mb >= 100f ? mb.ToString("F0") + " MB" : mb.ToString("F1") + " MB";
            File.WriteAllText(indexPath,
                File.ReadAllText(indexPath).Replace("__GAME_SIZE__", size));
        }
    }
}
