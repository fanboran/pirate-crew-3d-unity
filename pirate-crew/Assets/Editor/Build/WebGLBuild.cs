using System.IO;
using System.Text;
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
            "level-cloud.png",
        };

        static readonly string[] ShowcaseCaptions =
        {
            "云端漫步 · 浮空岛投掷对战",
            "巨宝石金币岛 · 实时小地图与落点瞄准",
            "机械标准件示范 · Y2K 生产甲板",
            "云端漫步 · 白色云台与海天",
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
            sb.AppendLine("<head>");
            sb.AppendLine("<meta charset=\"utf-8\">");
            sb.AppendLine("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1.0\">");
            sb.AppendLine("<title>" + product + " · 试玩与截图</title>");
            sb.AppendLine("<style>");
            sb.AppendLine(":root{--ink:#101218;--gold:#e8c15a;--paper:#f2f0e6;--muted:#8f98a6;}");
            sb.AppendLine("*{box-sizing:border-box;}");
            sb.AppendLine("html,body{margin:0;background:var(--ink);color:var(--paper);font-family:\"Microsoft YaHei\",\"PingFang SC\",\"Noto Sans SC\",sans-serif;}");
            sb.AppendLine(".page{width:min(1180px,100%);margin:0 auto;padding:34px 20px 56px;}");
            sb.AppendLine("header{text-align:center;}");
            sb.AppendLine("h1{margin:0;font-size:clamp(30px,4.4vw,46px);letter-spacing:.18em;text-indent:.18em;text-shadow:0 3px 0 #0b0c10;}");
            sb.AppendLine(".subtitle{margin:10px 0 0;font-size:14px;letter-spacing:.14em;color:var(--muted);}");
            sb.AppendLine(".game-shell{position:relative;width:min(900px,100%);aspect-ratio:16/9;margin:28px auto 0;background:#000;border:4px solid #4a5260;box-shadow:0 0 0 3px var(--ink),0 20px 55px rgba(0,0,0,.55);}");
            sb.AppendLine(".game-shell iframe{position:absolute;inset:0;width:100%;height:100%;border:0;display:block;}");
            sb.AppendLine(".size{margin:16px 0 0;text-align:center;font-size:13px;color:var(--gold);letter-spacing:.06em;}");
            sb.AppendLine(".shots{margin-top:52px;}");
            sb.AppendLine(".shots h2{margin:0 0 18px;font-size:22px;letter-spacing:.14em;font-weight:600;}");
            sb.AppendLine(".grid{display:grid;grid-template-columns:repeat(auto-fit,minmax(300px,1fr));gap:18px;}");
            sb.AppendLine("figure{margin:0;padding:8px;background:#1a1d24;border:3px solid #3a414d;}");
            sb.AppendLine("figure img{display:block;width:100%;height:auto;background:#000;}");
            sb.AppendLine("figcaption{padding:9px 2px 1px;font-size:12px;letter-spacing:.06em;color:#9aa3b1;}");
            sb.AppendLine(".footer{margin-top:40px;text-align:center;font-size:11px;color:#5f6875;letter-spacing:.08em;}");
            sb.AppendLine("</style>");
            sb.AppendLine("</head>");
            sb.AppendLine("<body>");
            sb.AppendLine("<div class=\"page\">");
            sb.AppendLine("<header><h1>" + product + "</h1><p class=\"subtitle\">回合制投掷对战 · WebGL 试玩与截图</p></header>");
            sb.AppendLine("<section class=\"game-shell\"><iframe src=\"index.html\" title=\"军团夺宝 WebGL 试玩\" allow=\"fullscreen\"></iframe></section>");
            sb.AppendLine("<p class=\"size\">游戏大小：" + GameSizeText(outDir, 0)
                + "（在窗口内点按钮开始下载）</p>");
            sb.AppendLine("<section class=\"shots\"><h2>游戏内截图</h2><div class=\"grid\">");
            for (int i = 0; i < ShowcaseShots.Length; i++)
            {
                sb.AppendLine("<figure><img src=\"screenshots/" + ShowcaseShots[i]
                    + "\" alt=\"" + ShowcaseCaptions[i] + "\"><figcaption>"
                    + ShowcaseCaptions[i] + "</figcaption></figure>");
            }
            sb.AppendLine("</div></section>");
            sb.AppendLine("<div class=\"footer\">版本 " + version + "</div>");
            sb.AppendLine("</div>");
            sb.AppendLine("</body>");
            sb.AppendLine("</html>");

            string path = Path.Combine(outDir, "showcase.html");
            File.WriteAllText(path, sb.ToString());
            Debug.Log("[WebGLBuild] 展示页 → " + path);
        }
    }
}
