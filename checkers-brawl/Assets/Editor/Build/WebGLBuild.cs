using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace CheckersBrawl.EditorTools.BuildSystem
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
    /// 【入口】菜单 CheckersBrawl/Build/WebGL 试玩包；无头
    ///   tools/headless/run.sh build CheckersBrawl.EditorTools.BuildSystem.WebGLBuild.BuildFromCommandLine
    /// </summary>
    public static class WebGLBuild
    {
        [MenuItem("CheckersBrawl/Build/WebGL 试玩包")]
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
            PlayerSettings.WebGL.template = "PROJECT:CheckersBrawlLanding";
            // Battle 场景解压后约 68 MB，固定 256 MB 堆不够用；初始仍给 256 MB，
            // 开几何增长让 Unity 按需扩堆，避免一次性向浏览器要 1 GB 导致场景加载失败。
            PlayerSettings.WebGL.memorySize = 256;
            PlayerSettings.WebGL.memoryGrowthMode = WebGLMemoryGrowthMode.Geometric;

            string project = Directory.GetParent(Application.dataPath).FullName;
            string repo = Directory.GetParent(project).FullName;
            string outDir = Path.Combine(repo, "external", "build", "webgl");
            Directory.CreateDirectory(outDir);

            // 浏览器平台不支持的实验场从清单里摘掉：清单行取自包内场景表，摘掉后主菜单里自然少一行，
            // 不会出现点了进不去。WaterLab 的焦散 / 浮游 / GI 走 compute shader，WebGL 不支持。
            var names = new List<string>();
            foreach (string name in BuildScenes.ReleaseSet())
            {
                if (name == CheckersBrawl.Core.SceneNames.WaterLab)
                    continue;
                names.Add(name);
            }

            var scenes = new string[names.Count];
            for (int i = 0; i < names.Count; i++)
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
            {
                StampGameSize(outDir, report.summary.totalSize);
                WriteShowcase(outDir, repo);
            }
            Debug.Log("[WebGLBuild] " + (ok ? "成功" : "失败")
                + " → " + outDir
                + "（" + report.summary.totalSize / (1024 * 1024) + " MB，"
                + report.summary.totalTime.TotalMinutes.ToString("F1") + " 分钟）");
            return ok;
        }

        /// <summary>
        /// 把「点按钮后才下载」的体积写进启动页（模板里留的 __GAME_SIZE__ 占位）。
        /// 只算 Build/ 下的玩家数据：截图与页面本身随页面先到，不算进下载按钮承诺的大小。
        /// </summary>
        static void StampGameSize(string outDir, ulong fallbackBytes)
        {
            string indexPath = Path.Combine(outDir, "index.html");
            if (!File.Exists(indexPath))
                return;

            File.WriteAllText(indexPath,
                File.ReadAllText(indexPath).Replace("__GAME_SIZE__", GameSizeText(outDir, fallbackBytes)));
        }

        /// <summary>只算 Build/ 下的玩家数据（点按钮后才下载的那部分）。</summary>
        static string GameSizeText(string outDir, ulong fallbackBytes)
        {
            long bytes = 0;
            string buildDir = Path.Combine(outDir, "Build");
            if (Directory.Exists(buildDir))
            {
                foreach (string file in Directory.GetFiles(buildDir))
                    bytes += new FileInfo(file).Length;
            }
            if (bytes <= 0)
                bytes = (long)fallbackBytes;

            float mb = bytes / (1024f * 1024f);
            return mb >= 100f ? mb.ToString("F0") + " MB" : mb.ToString("F1") + " MB";
        }

        static readonly string[] ShowcaseShots =
        {
            "battle-cloudsea-wide.gif",
            "battle-gem-map-1.png",
            "battle-mech-demo.png",
        };

        static readonly string[] ShowcaseCaptions =
        {
            "云端漫步 · 浮空岛投掷对战",
            "巨宝石金币岛 · 实时小地图与落点瞄准",
            "机械标准件示范 · Y2K 生产甲板",
        };

        /// <summary>
        /// 出包后的展示页：游戏本体仍是独立的 index.html，这里用 iframe 嵌成顶部小窗，
        /// 下方陈列实机截图；截图从 docs/images/readme 复制到输出的 screenshots/，不进游戏模板。
        /// </summary>
        static void WriteShowcase(string outDir, string repo)
        {
            string shotDir = Path.Combine(outDir, "screenshots");
            Directory.CreateDirectory(shotDir);
            string sourceDir = Path.Combine(repo, "docs", "images", "readme");
            for (int i = 0; i < ShowcaseShots.Length; i++)
            {
                string source = Path.Combine(sourceDir, ShowcaseShots[i]);
                if (File.Exists(source))
                    File.Copy(source, Path.Combine(shotDir, ShowcaseShots[i]), overwrite: true);
            }

            string product = PlayerSettings.productName;
            string version = PlayerSettings.bundleVersion;

            var sb = new StringBuilder();
            sb.AppendLine("<!DOCTYPE html>");
            sb.AppendLine("<html lang=\"zh-CN\">");
            sb.AppendLine("<head><meta charset=\"utf-8\"><title>" + product + " · 试玩与截图</title></head>");
            sb.AppendLine("<body>");
            sb.AppendLine("<h1>" + product + "</h1>");
            sb.AppendLine("<p>回合制投掷对战 · WebGL 试玩</p>");
            sb.AppendLine("<p>游戏大小：" + GameSizeText(outDir, 0) + "（在窗口内点按钮开始下载）</p>");
            sb.AppendLine("<iframe src=\"index.html\" width=\"960\" height=\"540\" style=\"border:1px solid #000\"></iframe>");
            sb.AppendLine("<h2>游戏内截图</h2>");
            for (int i = 0; i < ShowcaseShots.Length; i++)
            {
                sb.AppendLine("<p><img src=\"screenshots/" + ShowcaseShots[i]
                    + "\" alt=\"" + ShowcaseCaptions[i] + "\" width=\"480\"><br>"
                    + ShowcaseCaptions[i] + "</p>");
            }
            sb.AppendLine("<p>版本 " + version + "</p>");
            sb.AppendLine("</body>");
            sb.AppendLine("</html>");

            string path = Path.Combine(outDir, "showcase.html");
            File.WriteAllText(path, sb.ToString());
            Debug.Log("[WebGLBuild] 展示页 → " + path);
        }
    }
}
