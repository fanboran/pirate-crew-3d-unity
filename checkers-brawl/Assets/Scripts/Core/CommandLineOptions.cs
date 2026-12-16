using System;
using System.Collections.Generic;

namespace CheckersBrawl.Core
{
    /// <summary>
    /// 运行期命令行开关的**唯一解析处**（进程级只读快照）。
    ///
    /// 【为什么要集中】工具模式（无头出图、样板关覆盖、指定世界图试玩…）若各自在
    /// <c>Boot</c> 里扫 <c>Environment.GetCommandLineArgs()</c>：同一份 argv 会被解析七八遍、
    /// 解析规则各写各的（有的认 <c>-flag value</c>、有的漏判缺参），而且"命令行解析"
    /// 这条启动路径散在各个工具类里，读代码时根本没法定论"启动时到底看了哪些开关"。
    /// 由 <see cref="GameEntryPoint"/> 进入播放前调一次 <see cref="Parse()"/>，
    /// 其它人只读 <see cref="Has"/> / <see cref="GetValue"/> / 类型化取值。
    ///
    /// 【解析规则】<c>-flag value</c> 形式的裸参数对（Unity 自己传的 <c>-logFile</c>、
    /// <c>-projectPath</c> 同样按此形式落在表里，无害）；<c>-flag</c> 后面没有值（或下一个
    /// token 也是 <c>-</c> 开关）时记为"存在但无值"。**同一开关重复出现取最后一次**。
    ///
    /// 【可见的开关名单】见 <see cref="ToolFlags"/>。模块自己私有的调试档（如
    /// <c>AmbientTimeOfDayCatalog.CommandLineTierSwitch</c>）
    /// 仍由模块自己解释取值，但输入一律取 <see cref="RawArgs"/>——argv 只有这一处读。
    ///
    /// 【跨播放残留】关闭 Domain Reload 时静态字典跨播放存活，由 <see cref="GameEntryPoint"/>
    /// 在进入播放前 <see cref="Reset"/>。
    /// </summary>
    public static class CommandLineOptions
    {
        static readonly Dictionary<string, string> _values = new Dictionary<string, string>(StringComparer.Ordinal);
        static readonly HashSet<string> _present = new HashSet<string>(StringComparer.Ordinal);
        static string[] _rawArgs = Array.Empty<string>();
        static bool _parsed;

        /// <summary>解析用的原始 argv（模块自有开关的取值来源；未解析时返回空数组）。</summary>
        public static string[] RawArgs
        {
            get
            {
                EnsureParsed();
                return _rawArgs;
            }
        }

        /// <summary>已出现的开关数量（诊断用）。</summary>
        public static int Count
        {
            get
            {
                EnsureParsed();
                return _present.Count;
            }
        }

        /// <summary>命令行是否出现某开关（不带值也算出现）。</summary>
        public static bool Has(string flag)
        {
            if (string.IsNullOrEmpty(flag))
                return false;

            EnsureParsed();
            return _present.Contains(flag);
        }

        /// <summary>取开关的值；未出现或"出现但无值"返回 null。</summary>
        public static string GetValue(string flag)
        {
            if (string.IsNullOrEmpty(flag))
                return null;

            EnsureParsed();
            return _values.TryGetValue(flag, out string value) ? value : null;
        }

        /// <summary>取整数开关值（缺参/格式不符返回 false）。</summary>
        public static bool TryGetInt(string flag, out int value)
        {
            value = 0;
            string raw = GetValue(flag);
            return raw != null && int.TryParse(raw, out value);
        }

        /// <summary>取浮点开关值（缺参/格式不符返回 false）。</summary>
        public static bool TryGetFloat(string flag, out float value)
        {
            value = 0f;
            string raw = GetValue(flag);
            return raw != null
                   && float.TryParse(raw, System.Globalization.NumberStyles.Float,
                       System.Globalization.CultureInfo.InvariantCulture, out value);
        }

        /// <summary>解析进程 argv（由 <see cref="GameEntryPoint"/> 调用；重复调用只解析一次）。</summary>
        public static void Parse()
        {
            if (_parsed)
                return;

            Parse(Environment.GetCommandLineArgs());
        }

        /// <summary>
        /// 用给定 argv 解析（测试用：不依赖真实进程命令行，断言结果确定）。
        /// 会覆盖上一次的解析结果。
        /// </summary>
        public static void Parse(string[] args)
        {
            _parsed = true;
            _values.Clear();
            _present.Clear();
            _rawArgs = args ?? Array.Empty<string>();

            if (args == null)
                return;

            for (int i = 0; i < args.Length; i++)
            {
                string token = args[i];
                if (string.IsNullOrEmpty(token) || token[0] != '-')
                    continue;

                _present.Add(token);

                bool hasValue = i + 1 < args.Length
                                && !string.IsNullOrEmpty(args[i + 1])
                                && (args[i + 1][0] != '-' || IsNumericLiteral(args[i + 1]));
                if (!hasValue)
                    continue;

                _values[token] = args[i + 1];
                i++;    // 值不参与下一轮开关识别
            }
        }

        /// <summary>
        /// 该 token 是不是"以减号开头的数"（`-1` / `-0.5` / `-1e3`）。
        ///
        /// 【为什么需要它】"下一个 token 以 `-` 开头就当成新开关"这条规则会把**负数值**误判成开关名，
        /// 于是 `-pixelartNormalEdgeLevel -1` 解析成"开关在、没带值"——静默拿到 null，
        /// 调用方只看到"参数没生效"。而本项目有一批参数**合法区间含负数**
        /// （如法线边加成档 -1 = 面转折处压暗，参考库口径），必须能传进来。
        /// 【为什么这条判据安全】开关名是词（`-bootBattle`），去掉前导减号后不是合法数字 ⇒ 不会被吞；
        /// 单个 `-`（Unity 的 `-logFile -` 那种）也不是数字 ⇒ 仍按"无值"处理。
        /// </summary>
        static bool IsNumericLiteral(string token)
        {
            return token.Length > 1
                   && double.TryParse(token, System.Globalization.NumberStyles.Float,
                       System.Globalization.CultureInfo.InvariantCulture, out _);
        }

        /// <summary>清空解析结果（进入播放前由 <see cref="GameEntryPoint"/> 调用）。</summary>
        public static void Reset()
        {
            _values.Clear();
            _present.Clear();
            _rawArgs = Array.Empty<string>();
            _parsed = false;
        }

        static void EnsureParsed()
        {
            if (!_parsed)
                Parse();
        }
    }

    /// <summary>
    /// 运行期开关名的集中登记（单一事实源：不许在业务代码里散落 <c>"-flag"</c> 字面量）。
    /// 只有**进程级工具模式**在这里；模块私有的调试档常量留在各自模块（见
    /// <see cref="CommandLineOptions"/> 类注释的说明）。
    /// </summary>
    public static class ToolFlags
    {
        /// <summary>
        /// **启动即进战斗**：<c>-bootBattle &lt;关卡号&gt;</c>（评审/试玩用，创始人要求）。
        /// 不加这个开关时启动流程是「Bootstrapper → 主菜单」，要点好几下才能进到战斗；
        /// 加了这个开关就直接进该关的战斗场景，双击 exe 即可看到目标画面。
        /// </summary>
        public const string BootBattle = "-bootBattle";

        /// <summary>仅与 -bootBattle 一起显式启用：本机单场战斗的事件流水，值是本局标识而不是路径。</summary>
        public const string DuelRecord = "-duelRecord";
        /// <summary>仅供独立无头 Player 自动走一次玩家操作、验证结算。不参与普通试玩。</summary>
        public const string DuelProbe = "-duelProbe";
        /// <summary>在已锁定的独立探针中改从实际菜单点入和退出。</summary>
        public const string DuelFromMenu = "-duelFromMenu";
        /// <summary>仅在发行版隔离菜单探针的第六关收集真实旋转绘制数据。</summary>
        public const string DuelOrbitProbe = "-duelOrbitProbe";
        /// <summary>极夜隔离测量中用单次 URP 离屏提交替代批处理自动绘制。</summary>
        public const string DuelOrbitOffscreen = "-duelOrbitOffscreen";

        /// <summary>按单人战斗实际红队人数试跑一场肉鸽结算。</summary>
        public const string RoguelikeBattle = "-roguelikeBattle";

        /// <summary>自动评审出图输出目录：<c>-artReviewOut &lt;绝对目录&gt;</c>（内置播放器）。</summary>
        public const string ArtReviewOut = "-artReviewOut";

        /// <summary>出图用关卡号：<c>-artReviewLevel &lt;已登记的关卡号&gt;</c>。</summary>
        public const string ArtReviewLevel = "-artReviewLevel";

        /// <summary>
        /// 战斗小地图顶视底图出图目录：<c>-minimapOut &lt;绝对目录&gt;</c>（内置播放器）。
        /// 把当前关的静态陈设从正上方渲成一帧平色缩略图存 PNG（建议直接指到
        /// <c>Assets/Resources/Minimaps/</c>，配合 <see cref="MinimapLevel"/> 逐关跑一遍）。
        /// 采集流程见 <c>MinimapTopViewCapture</c>。
        /// </summary>
        public const string MinimapOut = "-minimapOut";

        /// <summary>
        /// `-minimapOut` 的关卡号：<c>-minimapLevel &lt;已登记的关卡号&gt;</c>。
        /// 与 <see cref="MinimapOut"/> 同用：写 <c>ArtReviewCaptureOverride</c> 让本局解析到目标关。
        /// </summary>
        public const string MinimapLevel = "-minimapLevel";

        /// <summary>
        /// 像素化着色路径试点出图目录：<c>-pixelartOut &lt;绝对目录&gt;</c>。
        /// 进 <c>PixelartPilot</c> 场景，机位与抖动档见 <c>PlayerArtCapture.RunPixelartCapture</c>。
        /// </summary>
        public const string PixelartOut = "-pixelartOut";

        /// <summary>
        /// `-pixelartOut` 的场景切换：<c>-pixelartLevel &lt;取景表里的号&gt;</c> ⇒ 改拍该号的关卡试点场景
        /// （真实内容：场地件 + 按关卡出生表摆的单位；号段规则与场景名见 `PixelartLevelScene`）。
        /// 不带它时拍 <c>PixelartPilot</c>（图元几何，验机制）。两个档共用同一条采集流程与判据脚本。
        /// </summary>
        public const string PixelartLevel = "-pixelartLevel";

        /// <summary>
        /// `-pixelartOut` 的逐物体光滑度覆盖：<c>-pixelartSmoothness &lt;0..1&gt;</c>。
        /// **出图对照用**：临时给所有本路径材质的 renderer 覆盖 `_Smoothness`（材质默认 0 = 高光关），
        /// 不动材质资产——用于对照"把参考库的高光/金属度开回来，观感差多少"。
        /// </summary>
        public const string PixelartSmoothness = "-pixelartSmoothness";

        /// <summary>
        /// `-pixelartOut` 的法线边加成档覆盖：<c>-pixelartNormalEdgeLevel &lt;-1..1&gt;</c>。
        /// **已失效**：常量保留只为旧脚本不报错，出图时忽略。
        /// </summary>
        public const string PixelartNormalEdgeLevel = "-pixelartNormalEdgeLevel";

        /// <summary>
        /// `-pixelartOut` 的法线边阈值覆盖：<c>-pixelartNormalEdgeThreshold &lt;0..2&gt;</c>。
        /// **已失效**（同上）：常量保留只为旧脚本不报错，出图时忽略。
        /// </summary>
        public const string PixelartNormalEdgeThreshold = "-pixelartNormalEdgeThreshold";

        /// <summary>
        /// `-pixelartOut` 的色带档数覆盖：<c>-pixelartMainLightLevel &lt;1..8&gt;</c>。
        /// **出图对照用**：本仓现役档 = `PixelartMaterialFactory.DefaultBandCount`（已按参考库演示主流值定档）。
        /// </summary>
        public const string PixelartMainLightLevel = "-pixelartMainLightLevel";

        /// <summary>
        /// `-pixelartOut` 的抖动幅度覆盖：<c>-pixelartDitherStrength &lt;0..1&gt;</c>。
        /// **出图对照用**：临时覆盖所有本路径材质的 `_DitherStrength`（Bayer 4×4 图案，
        /// 幅度 = 占一个色带步长的比例）。默认档见 `PixelartMaterialFactory.DefaultDitherStrength`。
        /// </summary>
        public const string PixelartDitherStrength = "-pixelartDitherStrength";

        /// <summary>
        /// `-pixelartOut` 的机关动态抓帧：<c>-pixelartMotionFrames &lt;2..32&gt;</c>。
        /// 固定 wide 机位、按 0.25 s 间隔连续截图，用于把 `MechDemoMotion` 的循环动作拼成 GIF。
        /// </summary>
        public const string PixelartMotionFrames = "-pixelartMotionFrames";

        /// <summary>
        /// `-pixelartOut` 抓图时机关时间轴所处的秒数：<c>-pixelartMotionTime &lt;秒&gt;</c>。
        /// 直接把 `MechDemoMotion` 的循环钉到这个相位（不是等游戏时间走到——场景加载本身就吃掉
        /// 两秒多，早期相位只能这样抓）。循环场景里不指定的话，抓到的是加载完那一刻的随机相位。
        /// </summary>
        public const string PixelartMotionTime = "-pixelartMotionTime";

        /// <summary>
        /// `-pixelartOut` 的机位目标覆盖：<c>-pixelartTargetX/Y/Z &lt;世界米&gt;</c>（三项齐全才生效）。
        /// 取景表给的是「这一关看哪儿」的默认构图中心；单件特写 / 分镜要逐件对准时用它平移镜头，
        /// 可见范围仍是该场景的固定口径（只移动机位，不改每像素米数）。
        /// </summary>
        public const string PixelartTargetX = "-pixelartTargetX";

        /// <summary>机位目标覆盖 Y（世界米）。</summary>
        public const string PixelartTargetY = "-pixelartTargetY";

        /// <summary>机位目标覆盖 Z（世界米）。</summary>
        public const string PixelartTargetZ = "-pixelartTargetZ";

        /// <summary>场景资产样板出图目录：<c>-sceneKitOut &lt;绝对目录&gt;</c>。</summary>
        public const string SceneKitOut = "-sceneKitOut";
    }
}
