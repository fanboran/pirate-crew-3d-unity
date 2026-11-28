using PirateCrew.Data;
using UnityEngine;

namespace PirateCrew.UI
{
    /// <summary>
    /// UI 设计 Token 真值源（字号 / 几何 / 内容语义色 / 队色）。
    ///
    /// 【分工】观感与控件皮的取色一律走 <see cref="PixelSkin"/>（theme 色表 + 九宫格件）
    /// 与 <c>AseThemeLayers</c>（theme 层引擎）——本类只保留它们不覆盖的内容：
    /// 字号档（<see cref="Font"/>，原生档纪律）、像素几何档（<see cref="Px"/>，×1 终局）、
    /// 队色与武器/职业内容语义色、WCAG 工具。旧 stick-world 底色系与取色桥已随
    /// StickTokens 遗留层根除，勿再在此新起配色。
    ///
    /// 【可测性】只含常量 / 纯函数（<see cref="ContrastRatio"/> 是 WCAG 2.1 相对亮度比的
    /// 纯 C# 实现），不触碰 GameObject，可在无头验证台断言。
    /// </summary>
    public static class UiSkin
    {
        // ------------------------------------------------------------------
        // 受击残影 / 阵亡标识（战斗 HUD 活消费；玩法语义色，不随换装走）
        // ------------------------------------------------------------------

        /// <summary>血条受击残影（damage ghost 的白条，乘在队伍色下层慢慢追平）。</summary>
        public static readonly Color DamageGhost = new Color(1f, 1f, 1f, 0.85f);

        /// <summary>阵亡单位 pip / 死亡标识（骨灰 #6E6A60；压暗底 3.8:1——非文字图形 ≥3:1）。</summary>
        public static readonly Color DeadGray = Rgb(0x6E, 0x6A, 0x60);

        /// <summary>三级提示/状态文字（画布底/窗体底）。theme <c>tab_normal_text</c> #7D7D7D
        /// 压窗底只有 3.38:1，不满足本项目「文字对底 ≥4.5」判据；提亮到 #94979D
        /// （窗底 #2C2C30 4.75:1）。**只用于窗底/画布底**——行底 #41444A 上仍不足。</summary>
        public static readonly Color HintText = Rgb(0x94, 0x97, 0x9D);

        /// <summary>键盘焦点框（列表行 1px 描边）。theme focus 蓝 #4069C2 压行底只有 1.87:1，
        /// 提亮到 #6E9ADB（行底 3.4:1、画布底 4.84:1）——非文字焦点指示 ≥3:1。</summary>
        public static readonly Color FocusOutline = Rgb(0x6E, 0x9A, 0xDB);

        // ---- 队色 / 队名文字（pirate 玩法语义色，不随 P1 令牌接管换血；收编 BattleHud 的两份写死色） ----

        /// <summary>红队主色（血条段 / 徽章环 / 点位；图形用，非文字；压窗底 5.8:1）。</summary>
        public static readonly Color TeamRed = Rgb(0xFF, 0x3A, 0x29);

        /// <summary>蓝队主色（同上；蓝系但非旧"夜海蓝"靛蓝主色 #1C2333/#2A3350——
        /// 队色对抗语义保留不换，压窗底 4.4:1 图形达标）。</summary>
        public static readonly Color TeamBlue = Rgb(0x33, 0x66, 0xFF);

        /// <summary>红队**文字**色（#FF8A7A：TeamRed 直接做字在旧靛蓝底只有 4.4:1 的提亮档，
        /// 压新窗底 9.0:1 ≥4.5——r7 裁决沿用，只是搬家）。</summary>
        public static readonly Color TeamRedText = Rgb(0xFF, 0x8A, 0x7A);

        /// <summary>蓝队**文字**色（#7FB0FF，压窗底 9.4:1）。</summary>
        public static readonly Color TeamBlueText = Rgb(0x7F, 0xB0, 0xFF);

        /// <summary>队伍色（teamIndex 0=红，其余蓝）。文字场景请用 <see cref="TeamText"/>。</summary>
        public static Color TeamFill(int teamIndex) => teamIndex == 0 ? TeamRed : TeamBlue;

        /// <summary>队伍**文字**色（深底上 ≥4.5:1 的提亮档）。</summary>
        public static Color TeamText(int teamIndex) => teamIndex == 0 ? TeamRedText : TeamBlueText;

        // ------------------------------------------------------------------
        // 形状 / 间距（防"驾驭不住"：圆角与描边都收着来，参数全 Token 化，样板验收后可整体调档）
        // ------------------------------------------------------------------

        /// <summary>
        /// 【档位纪律（对齐 game-2 StickTokens 的分档思路，2026-09-19 用户"风格不统一"裁决后收口）】
        ///   · 圆角只有两档：容器 <see cref="RadiusPanel"/>=8（面板/大格/小地图）、控件
        ///     <see cref="RadiusChip"/>=6（按钮/chip/提示条）；全圆只许出现在 Pill 血条与圆钮
        ///     （Ring/Circle 贴图）——此前 Slot 独立 10px 档已并入 8，消灭"四档混用"；
        ///   · 底色只有三档语义：InkDeep=独立容器底 / InkSoft=容器内嵌件与浮空控件底 /
        ///     BarTrackInk=有填充压顶的凹槽底（血条族专用）；同屏近黑底不得再有第四种；
        ///   · 强调色只有 <see cref="Gold"/> 一档（主行动按钮 / 选中态 / 星级）——队色与
        ///     武器 / 职业色是内容色，只上图形与图标，不上操作按钮底（红蓝队徽章环除外）。
        /// </summary>

        /// <summary>面板 / 大图标格 / 小地图圆角（px）——"容器"档。</summary>
        public const float RadiusPanel = 8f;

        /// <summary>按钮 / chip / 提示条圆角——"控件"档。</summary>
        public const float RadiusChip = 6f;

        /// <summary>图标格（武器槽 / pip）圆角 = 容器档（原独立 10px 档已并入）。</summary>
        public const float RadiusSlot = RadiusPanel;

        /// <summary>可选细描边宽（tintable 皮肤烘在贴图里；0 = 不要描边的件）。</summary>
        public const float StrokeThin = 1f;

        /// <summary>外安全边距（沿用 HUD 紧凑口径 16）。</summary>
        public const float Safe = 16f;

        /// <summary>面板内边距。</summary>
        public const float PanelPadding = 14f;

        /// <summary>通用件间距。</summary>
        public const float Gap = 12f;

        /// <summary>按钮按压位移（px，向下"吃进"一点点，卡通手感）。</summary>
        public const float PressSinkPixels = 2f;

        /// <summary>按钮四态过渡时长（与旧 RuntimeUiBuilder/MenuUiBuilder 同档，收编双份）。</summary>
        public const float ButtonFadeSeconds = 0.09f;

        // ------------------------------------------------------------------
        // 字号（全项目唯一真值）。【现行口径 = 原生档纪律，见 <see cref="Font"/> 类头】
        // 沿革：2026-09-24 早段曾裁决"文字解除像素栅格、字号自由取值"（连同 36/30 满精度
        // 双档一并废除），同日晚间被**原生档纪律**取代——只取 16/12/10/8 四档、绝不放大。
        // 本表单位 = 低清画布像素（960×540 画布，显示端整数 ×2）。
        // ------------------------------------------------------------------

        /// <summary>字号档位（画布像素）。旧 UiTheme.Font* / MenuUiBuilder.FontScale
        /// 已并入本表（别名或同值），勿再新增第三份字号表。</summary>
        public static class Font
        {
            /// <summary>【原生档纪律（创始人裁决）】字号只取**像素字体的原生设计档**——
            /// 有什么字号做什么字号，没有的档不硬凑、绝不放大（12px 字体烘 24/36 = 翻倍，被否决）。
            /// 现役原生档四档（cmap 实测覆盖工程全部 UI 字符）：
            ///   16 = 正格点黑16（简体全过）；12 = 缝合像素（缺 1 毂←10 兜）；
            ///   10 = 缝合像素（缺 2 胫舭←12 兜）；8 = 缝合像素（全过）。
            /// 淘汰记录：方舟 16px（缺 1413 字含巨火扫）、寒蝉 16px（简体约 40%）。
            /// 字体像素不锚定艺术像素；层级靠颜色与留白表达，不靠字号（Aseprite 同款做法）。
            /// 24px+ 开源全简体原生档现不存在——出现了才新增，不硬凑。</summary>
            public const int Display = 16;

            /// <summary>结算横幅 / 界面大标题（16 原生档——现存最大原生档）。</summary>
            public const int Banner = 16;

            /// <summary>界面标题 / 区块大标题（16 原生档）。</summary>
            public const int Title = 16;

            /// <summary>区块标题 / 面板标题条（12 原生档）。</summary>
            public const int Section = 12;

            /// <summary>HUD 常读：回合数 / 武器名 / 说明行（12 原生档）。</summary>
            public const int Hud = 12;

            /// <summary>按钮 / 列表行 / 武器格文字（12 原生档）。</summary>
            public const int Body = 12;

            /// <summary>辅助提示 / 说明行（10 原生档）。</summary>
            public const int Hint = 10;

            /// <summary>角标 / 快捷键角标（8 原生档）。</summary>
            public const int Tiny = 8;
        }

        // ------------------------------------------------------------------
        // 像素令牌（Beveled Pixel 几何档，画布像素 = 艺术像素 × PixelSkin.Unit）。
        // 【2026-09-24 创始人走查「明明是 3:1 的像素，UI 元素怎么这么大」】旧令牌
        // （条/按钮 24、头像 48、小地图 144 艺术像素）是按 1080p 全分辨率排布的"组件库尺度"，
        // 摆在 640×360 艺术画布旁边颗粒粗了一档——整体收半以上，按艺术画布重新定档：
        // 条/按钮 8、pips 6、环 12、头像 16、小地图 64（艺术像素）。
        // 文字尺寸不在本表——文字已解除栅格，见 <see cref="Font"/>。
        // ------------------------------------------------------------------

        /// <summary>像素几何令牌（【×1 终局】1 设计格 = 1 贴图像素 = 1 画布像素，零倍率）。
        /// 旧【已知错位】悬案（贴图 ×2 vs 令牌 ×1）已随 2026-09-25 全量对齐波关闭：
        /// 贴图直切 sheet.png 就是 1x 设计格，九宫格切片 = 声明值，渲染尺寸 = 格数。
        /// 文字尺寸不在本表——见 <see cref="Font"/>（原生档纪律）。</summary>
        public static class Px
        {
            /// <summary>1u = 1 画布像素 = 1 贴图像素（×1 终局）。</summary>
            public const int Unit = 1;

            /// <summary>标准条高（10 设计格：凹槽上下各 1 格描边 + 8 格槽底/填充）。</summary>
            public const int Bar = 10 * Unit;

            /// <summary>标准按钮**渲染**高 24 = 正文档 12 + theme button 上下切片 10 + 2
            /// （参考库对话框 OK 钮实测高 24 设计格；贴图原生 16 是九宫格最小皮，中心区可拉伸）。</summary>
            public const int Button = 24;

            /// <summary>按钮左右内边距合计（8 艺术像素；按钮宽 = 标签宽 + 本值）。</summary>
            public const int ButtonPadX = 8 * Unit;

            /// <summary>面板内边距（4 艺术像素）。</summary>
            public const int PanelPadding = 4 * Unit;

            /// <summary>位点 / pips 边长（6 艺术像素）。</summary>
            public const int Pip = 6 * Unit;

            /// <summary>选人圈 / 焦点框边长（12 艺术像素）。</summary>
            public const int Ring = 12 * Unit;

            /// <summary>头像格边长（16 艺术像素）。</summary>
            public const int Avatar = 16 * Unit;

            /// <summary>小地图边长基准（64 艺术像素）。</summary>
            public const int Minimap = 64 * Unit;

            /// <summary>
            /// 按钮宽 = 标签宽 + <see cref="ButtonPadX"/>（"按钮宽 = 标签宽 + 8 艺术像素"）。
            /// 中文标签按正文字宽逐字计（Fusion Pixel 比例版的全宽 CJK 字形 ≈ 正文字号）；
            /// 项目 UI 字符串全为中文，按字符数计与 TMP 排版一致且无头可测。下限 = 两字钮。
            /// </summary>
            public static int ButtonWidth(string label)
            {
                int labelWidth = (label?.Length ?? 0) * Font.Body;
                return Mathf.Max(2 * Font.Body, labelWidth) + ButtonPadX;
            }
        }

        // ------------------------------------------------------------------
        // 语义色槽：武器（17）——图标格底色与静物主色共用一套，UI 与图标天然同色系
        // ------------------------------------------------------------------

        /// <summary>
        /// 武器语义色（高饱和、彼此可分；同时是 <c>IconBakeTool</c> 烘焙武器静物的主色——
        /// 图标底 chip 与静物同色系，是"多彩"观感的核心来源之一）。
        /// </summary>
        public static Color WeaponColor(WeaponId id)
        {
            switch (id)
            {
                case WeaponId.Cannonball: return Rgb(0x5A, 0x6B, 0x7F);   // 铁蓝灰
                case WeaponId.CherryBomb: return Rgb(0xE2, 0x3B, 0x3B);   // 樱桃红
                case WeaponId.Dynamite: return Rgb(0xC9, 0x4F, 0x3D);     // 警示砖红
                case WeaponId.Boulder: return Rgb(0x9C, 0x7A, 0x5A);      // 岩棕
                case WeaponId.Banana: return Rgb(0xF0, 0xD0, 0x48);       // 香蕉黄
                case WeaponId.Mine: return Rgb(0x3E, 0x5C, 0x8C);         // 钢蓝（武器色系中最贴近旧靛蓝主色的一档——水雷玩法语义保留不换，仅标记）
                case WeaponId.ParachuteBomb: return Rgb(0x58, 0xA8, 0xE0); // 伞天蓝
                case WeaponId.RumBottle: return Rgb(0x4E, 0x8C, 0x5A);    // 瓶绿
                case WeaponId.PiecesOfEight: return Rgb(0xF2, 0xC1, 0x4E); // 金币金
                case WeaponId.GunpowderBarrel: return Rgb(0x8A, 0x5A, 0x2E); // 深木棕
                case WeaponId.WoodenCrate: return Rgb(0xC8, 0x9A, 0x52);  // 浅木黄
                case WeaponId.Anchor: return Rgb(0x6E, 0x87, 0xA6);       // 锚铁蓝（略提蓝：饱和度 ≥0.28 的多彩下限）
                case WeaponId.Seagull: return Rgb(0x9F, 0xC3, 0xE8);      // 云羽蓝
                case WeaponId.TidalWave: return Rgb(0x2F, 0xA8, 0xC9);    // 潮青
                case WeaponId.VoodooDoll: return Rgb(0x9A, 0x5F, 0xD0);   // 巫毒紫
                case WeaponId.Cannon: return Rgb(0xC9, 0x96, 0x2E);       // 黄铜
                case WeaponId.SweepingFlame: return Rgb(0xF0, 0x70, 0x30); // 烈焰橙
                default: return Rgb(0x8A, 0x97, 0xA8);
            }
        }

        // ------------------------------------------------------------------
        // 语义色槽：职业（7 档，与 CrewVisualCatalog.DisplayName 的中文名一一对应）
        // ------------------------------------------------------------------

        /// <summary>
        /// 战斗符号（PirateBase.CrewType，如 <c>redPirate</c>/<c>blueGunner</c>）→ 职业短名
        /// （sailor/gunner/sniper/hooker/arsonist/skeleton/captain）。职业色与图标资产
        /// （<c>Resources/UIIcons/Crew_&lt;短名&gt;</c>）都以短名为键——符号带队伍前后缀
        /// 的全部归一到同档职业。
        ///
        /// 【与 3D 外观侧的关系】职业外观已塌缩为单一档（2026-10-05 创始人裁决），此映射只服务
        /// UI 色槽/图标；
        /// （§4.2 导出符号 27 个全覆盖：cabinBoy→sniper、soldier→gunner、blindPirate→hooker、
        /// oldPirate/rainbowBeard→arsonist、skeletonPirate→skeleton、Captain 后缀与 bossGuy→captain、
        /// tribe→sailor、无法识别回落 sailor）——r9 出图事故：本表曾用更窄的符号命名空间，
        /// 蓝队 cabinBoy 落 unknown → 钢灰底+舵轮占位，而 3D 模型却解析正确，两侧各说各话。
        /// </summary>
        public static string CrewKey(string crewType)
        {
            if (string.IsNullOrEmpty(crewType))
                return "sailor";

            // 指挥官变体优先（redPirateCaptain / cabinBoyCaptain / bossGuy...）。
            if (crewType.IndexOf("Captain", System.StringComparison.Ordinal) >= 0)
                return "captain";

            switch (crewType)
            {
                case "redPirate":
                case "bluePirate":
                case "sailor":
                case "redSailor":
                case "blueSailor":
                case "tribe":
                case "tribeChief":
                    return "sailor";
                case "gunner":
                case "redGunner":
                case "blueGunner":
                case "soldier":
                    return "gunner";
                case "sniper":
                case "redSniper":
                case "blueSniper":
                case "cabinBoy":
                case "femalePirate":
                    return "sniper";
                case "hooker":
                case "redHooker":
                case "blueHooker":
                case "blindPirate":
                    return "hooker";
                case "arsonist":
                case "redArsonist":
                case "blueArsonist":
                case "oldPirate":
                case "rainbowBeard":
                    return "arsonist";
                case "skeleton":
                case "redSkeleton":
                case "blueSkeleton":
                case "skeletonPirate":
                    return "skeleton";
                case "bossGuy":
                case "bossGuyZombie":
                    return "captain";
                default:
                    return "sailor";
            }
        }

        /// <summary>职业语义色（pips / 头像环 / 武器面板头条）。键 = 战斗符号（PirateBase.CrewType）。</summary>
        public static Color CrewColor(string crewType)
        {
            switch (CrewKey(crewType))
            {
                case "sailor": return Rgb(0x4F, 0xA3, 0xD9);       // 列兵·天蓝
                case "gunner": return Rgb(0xE8, 0x84, 0x2E);       // 炮手·橙
                case "sniper": return Rgb(0x3F, 0xBF, 0xA8);       // 狙击手·青
                case "hooker": return Rgb(0xB0, 0x9A, 0x6A);       // 钩子手·黄铜
                case "arsonist": return Rgb(0xE0, 0x52, 0x38);     // 纵火狂·火红
                case "skeleton": return Rgb(0xD9, 0xD4, 0xC5);     // 骷髅·骨白
                case "captain": return Rgb(0xF2, 0xC1, 0x4E);      // 指挥官·金
                default: return Rgb(0x8A, 0x97, 0xA8);             // 未知·钢灰
            }
        }

        // ------------------------------------------------------------------
        // 工具（纯函数，可无头断言）
        // ------------------------------------------------------------------

        /// <summary>0xRRGGBB → 不透明 Color。</summary>
        public static Color Rgb(int hex)
        {
            return new Color(
                ((hex >> 16) & 0xFF) / 255f,
                ((hex >> 8) & 0xFF) / 255f,
                (hex & 0xFF) / 255f,
                1f);
        }

        /// <summary>分通道 0xRR,0xGG,0xBB → 不透明 Color。</summary>
        public static Color Rgb(int r, int g, int b)
        {
            return new Color(r / 255f, g / 255f, b / 255f, 1f);
        }

        /// <summary>整体乘 alpha（保留 RGB）。</summary>
        public static Color WithAlpha(Color color, float alpha)
        {
            color.a = alpha;
            return color;
        }

        /// <summary>sRGB 通道 → 线性亮度（WCAG 2.1 分段线性化）。</summary>
        public static float ChannelToLinear(float channel01)
        {
            return channel01 <= 0.04045f
                ? channel01 / 12.92f
                : Mathf.Pow((channel01 + 0.055f) / 1.055f, 2.4f);
        }

        /// <summary>WCAG 2.1 相对亮度（0..1）。</summary>
        public static float RelativeLuminance(Color color)
        {
            return 0.2126f * ChannelToLinear(color.r)
                 + 0.7152f * ChannelToLinear(color.g)
                 + 0.0722f * ChannelToLinear(color.b);
        }

        /// <summary>WCAG 2.1 对比度（≥4.5 = 正文达标；≥3 = 大字 / 非文字图形达标）。
        /// 本类各色对的标注值全部由它算出，测试断言同源。</summary>
        public static float ContrastRatio(Color a, Color b)
        {
            float la = RelativeLuminance(a);
            float lb = RelativeLuminance(b);
            float lighter = Mathf.Max(la, lb);
            float darker = Mathf.Min(la, lb);
            return (lighter + 0.05f) / (darker + 0.05f);
        }
    }
}
