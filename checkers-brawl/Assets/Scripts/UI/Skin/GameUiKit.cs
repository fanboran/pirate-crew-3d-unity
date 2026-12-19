using System;
using System.Collections.Generic;

namespace CheckersBrawl.UI.Skin
{
    /// <summary>
    /// 游戏专用九宫格拼装套风格（两套并存于同一 <c>sheet.png</c> + <c>theme.xml</c>，可按场景切换或混搭）。
    /// 均遵循纯几何像素斜面规范，不含任何铆钉或拟物金属纹理。
    /// </summary>
    public enum GameUiStyle
    {
        /// <summary>原味软斜角套（前缀 <c>gk_</c>）：忠实延续 Aseprite dark 暖石板与软阶斜面。</summary>
        Classic = 0,
        /// <summary>现代战术切角套（前缀 <c>tk_</c>）：冷岩蓝灰底 + 45° 锋利切角 + 对角双杠品质槽与阶梯游戏窗。</summary>
        Tactical = 1,
    }

    /// <summary>游戏行动按钮语义色（对应 <c>{gk|tk}_btn_{tone}</c> 三态样式与贴图）。</summary>
    public enum GameButtonTone
    {
        /// <summary>行动蓝（移动、跳跃、主要指令）。</summary>
        Blue = 0,
        /// <summary>确认绿（出战、确认、部署）。</summary>
        Green = 1,
        /// <summary>危险红（结束回合、取消、摧毁）。</summary>
        Red = 2,
        /// <summary>核心金（重骰、高亮决策、奖励领取）。</summary>
        Gold = 3,
    }

    /// <summary>战术详情卡独立尖嘴朝向（沿卡边自由滑移，非九宫格固定尺寸件）。</summary>
    public enum GameTooltipNubDirection
    {
        Down = 0,
        Up = 1,
        Left = 2,
        Right = 3,
    }

    /// <summary>
    /// 游戏专用 UI 模块化部件语义枚举（共 88 件；每种 <see cref="GameUiStyle"/> 各有一整套）。
    /// 配合 <see cref="GameUiCatalog.PartId"/> 与 <see cref="PixelSkin.Game(GameUiPart, GameUiStyle)"/> 取件，
    /// 避免在业务层手写拼装件字符串 id。
    /// </summary>
    public enum GameUiPart
    {
        // ---- 1. 顶部战场 HUD（9 件） ----
        MinimapFrame = 0,
        WingLeftRed = 1,
        WingRightBlue = 2,
        WingLeftNeutral = 3,
        WingRightNeutral = 4,
        TurnPlaqueHanging = 5,
        BannerRed = 6,
        BannerBlue = 7,
        BannerGold = 8,

        // ---- 2. 主指令坞、45° 阶梯拼装、贴屏边/角坞、上挂耳翼页签与结构件（17 件） ----
        DockConsole = 9,
        DockOpenRight = 10,
        DockOpenLeft = 11,
        DockStepBridgeRight = 12,
        DockStepBridgeLeft = 13,
        DockWingRight = 14,
        DockWingLeft = 15,
        DockCornerBottomLeft = 16,
        DockCornerBottomRight = 17,
        DockEdgeTop = 18,
        DockEdgeBottom = 19,
        DockTabNormal = 20,
        DockTabActive = 21,
        DockTabActiveBlue = 22,
        InsetTray = 23,
        DividerVertical = 24,
        DividerHorizontal = 25,

        // ---- 3. 深凹武器/物品槽与品质角标（10 件） ----
        SlotNormal = 26,
        SlotHot = 27,
        SlotSelected = 28,
        SlotActive = 29,
        SlotDanger = 30,
        SlotEmpty = 31,
        SlotDisabled = 32,
        SlotTierGreen = 33,
        SlotTierPurple = 34,
        SlotTierGold = 35,

        // ---- 4. 独立外扩四角选择括号（3 件） ----
        BracketGold = 36,
        BracketBlue = 37,
        BracketRed = 38,

        // ---- 5. 肉鸽中空跨格覆盖框、端帽、路线节点与方向装饰框（9 件） ----
        ClampNormal = 39,
        ClampGold = 40,
        ClampLocked = 41,
        ClampWrapLeft = 42,
        ClampWrapRight = 43,
        RouteNodeNormal = 44,
        RouteNodeElite = 45,
        RouteNodeShop = 46,
        FrameAccentCorners = 47,

        // ---- 6. 战利品卡片、空投拾取卡、升级游戏窗与顶冠徽帽（9 件） ----
        CardNormal = 48,
        CardBlue = 49,
        CardGold = 50,
        CardGreen = 51,
        CardRed = 52,
        CardPickup = 53,
        WindowGame = 54,
        HeaderCrestGold = 55,
        HeaderCrestSlate = 56,

        // ---- 7. 深色战术详情卡与四向独立尖嘴（8 件） ----
        TooltipBlue = 57,
        TooltipGold = 58,
        TooltipRed = 59,
        TooltipGreen = 60,
        TooltipNubDown = 61,
        TooltipNubUp = 62,
        TooltipNubLeft = 63,
        TooltipNubRight = 64,

        // ---- 8. 四语义色三态行动按钮（12 件） ----
        ButtonBlueNormal = 65,
        ButtonBlueHot = 66,
        ButtonBluePressed = 67,
        ButtonGreenNormal = 68,
        ButtonGreenHot = 69,
        ButtonGreenPressed = 70,
        ButtonRedNormal = 71,
        ButtonRedHot = 72,
        ButtonRedPressed = 73,
        ButtonGoldNormal = 74,
        ButtonGoldHot = 75,
        ButtonGoldPressed = 76,

        // ---- 9. 数字角标胶囊（4 件） ----
        PillDark = 77,
        PillGold = 78,
        PillRed = 79,
        PillBlue = 80,

        // ---- 10. 斜切血条/能量条与刻度齿（7 件） ----
        BarTrack = 81,
        BarFillRed = 82,
        BarFillBlue = 83,
        BarFillGold = 84,
        BarFillGreen = 85,
        BarFillGhost = 86,
        BarTick = 87,
    }

    /// <summary>
    /// 游戏 UI 拼装套纯 C# 索引表：负责 <see cref="GameUiPart"/> / <see cref="GameUiStyle"/>
    /// 到 <c>theme.xml</c> <c>&lt;part&gt;</c> / <c>&lt;style&gt;</c> 标识符的映射。
    /// 不触碰 Unity 运行时对象，可在无头测试与 Editor/Runtime 同源调用。
    /// </summary>
    public static class GameUiCatalog
    {
        /// <summary>单套风格包含的语义部件总数。</summary>
        public const int PartsPerStyle = 88;

        /// <summary>单套风格在 <c>theme.xml</c> 注册的交互样式总数。</summary>
        public const int StylesPerTheme = 6;

        /// <summary>与 <see cref="GameUiPart"/> 枚举值下标一一对应的 theme.xml 短名表。</summary>
        static readonly string[] Suffixes =
        {
            // 1. 顶部战场 HUD (0..8)
            "minimap_frame",
            "wing_left_red",
            "wing_right_blue",
            "wing_left_neutral",
            "wing_right_neutral",
            "turn_plaque_hanging",
            "banner_red",
            "banner_blue",
            "banner_gold",

            // 2. 主指令坞、45° 阶梯拼装、贴屏边/角坞、上挂耳翼页签与结构件 (9..25)
            "dock_console",
            "dock_open_r",
            "dock_open_l",
            "dock_step_bridge_r",
            "dock_step_bridge_l",
            "dock_wing_r",
            "dock_wing_l",
            "dock_corner_bl",
            "dock_corner_br",
            "dock_edge_top",
            "dock_edge_bottom",
            "dock_tab_normal",
            "dock_tab_active",
            "dock_tab_active_blue",
            "inset_tray",
            "divider_v",
            "divider_h",

            // 3. 深凹武器/物品槽与品质角标 (26..35)
            "slot_normal",
            "slot_hot",
            "slot_selected",
            "slot_active",
            "slot_danger",
            "slot_empty",
            "slot_disabled",
            "slot_tier_green",
            "slot_tier_purple",
            "slot_tier_gold",

            // 4. 独立外扩四角选择括号 (36..38)
            "bracket_gold",
            "bracket_blue",
            "bracket_red",

            // 5. 肉鸽中空跨格覆盖框、端帽、路线节点与方向装饰框 (39..47)
            "clamp_normal",
            "clamp_gold",
            "clamp_locked",
            "clamp_wrap_l",
            "clamp_wrap_r",
            "route_node_normal",
            "route_node_elite",
            "route_node_shop",
            "frame_accent_corners",

            // 6. 战利品卡片、空投拾取卡、升级游戏窗与顶冠徽帽 (48..56)
            "card_normal",
            "card_blue",
            "card_gold",
            "card_green",
            "card_red",
            "card_pickup",
            "window_game",
            "header_crest_gold",
            "header_crest_slate",

            // 7. 深色战术详情卡与四向独立尖嘴 (57..64)
            "tooltip_blue",
            "tooltip_gold",
            "tooltip_red",
            "tooltip_green",
            "tooltip_nub_down",
            "tooltip_nub_up",
            "tooltip_nub_left",
            "tooltip_nub_right",

            // 8. 四语义色三态行动按钮 (65..76)
            "btn_blue_normal",
            "btn_blue_hot",
            "btn_blue_pressed",
            "btn_green_normal",
            "btn_green_hot",
            "btn_green_pressed",
            "btn_red_normal",
            "btn_red_hot",
            "btn_red_pressed",
            "btn_gold_normal",
            "btn_gold_hot",
            "btn_gold_pressed",

            // 9. 数字角标胶囊 (77..80)
            "pill_dark",
            "pill_gold",
            "pill_red",
            "pill_blue",

            // 10. 斜切血条/能量条与刻度齿 (81..87)
            "bar_track",
            "bar_fill_red",
            "bar_fill_blue",
            "bar_fill_gold",
            "bar_fill_green",
            "bar_fill_ghost",
            "bar_tick",
        };

        /// <summary>返回风格前缀（<c>"gk_"</c> 或 <c>"tk_"</c>）。</summary>
        public static string PrefixOf(GameUiStyle style)
        {
            return style == GameUiStyle.Tactical ? "tk_" : "gk_";
        }

        /// <summary>返回部件在 <c>theme.xml</c> 中的无前缀短名。</summary>
        public static string SuffixOf(GameUiPart part)
        {
            int idx = (int)part;
            if (idx < 0 || idx >= Suffixes.Length)
                throw new ArgumentOutOfRangeException(nameof(part), part, "未知的 GameUiPart 枚举值。");
            return Suffixes[idx];
        }

        /// <summary>返回部件在 <c>theme.xml</c> 中的完整 part id（如 <c>"gk_dock_open_r"</c>）。</summary>
        public static string PartId(GameUiPart part, GameUiStyle style = GameUiStyle.Classic)
        {
            return PrefixOf(style) + SuffixOf(part);
        }

        /// <summary>是否为固定像素尺寸件（不走九宫格切片；当前为四向独立 Tooltip 尖嘴）。</summary>
        public static bool IsFixedSize(GameUiPart part)
        {
            return part == GameUiPart.TooltipNubDown
                || part == GameUiPart.TooltipNubUp
                || part == GameUiPart.TooltipNubLeft
                || part == GameUiPart.TooltipNubRight;
        }

        /// <summary>由尖嘴朝向枚举映射到对应的 <see cref="GameUiPart"/>。</summary>
        public static GameUiPart TooltipNubPart(GameTooltipNubDirection direction)
        {
            switch (direction)
            {
                case GameTooltipNubDirection.Up: return GameUiPart.TooltipNubUp;
                case GameTooltipNubDirection.Left: return GameUiPart.TooltipNubLeft;
                case GameTooltipNubDirection.Right: return GameUiPart.TooltipNubRight;
                default: return GameUiPart.TooltipNubDown;
            }
        }

        /// <summary>深凹武器/物品槽按钮的 <c>theme.xml</c> 交互样式 id（<c>gk_slot_button</c> / <c>tk_slot_button</c>）。</summary>
        public static string SlotButtonStyleId(GameUiStyle style = GameUiStyle.Classic)
        {
            return PrefixOf(style) + "slot_button";
        }

        /// <summary>上挂耳翼页签按钮的 <c>theme.xml</c> 交互样式 id（<c>gk_dock_tab</c> / <c>tk_dock_tab</c>）。</summary>
        public static string DockTabStyleId(GameUiStyle style = GameUiStyle.Classic)
        {
            return PrefixOf(style) + "dock_tab";
        }

        /// <summary>语义彩键的 <c>theme.xml</c> 交互样式 id（如 <c>gk_btn_blue</c> / <c>tk_btn_gold</c>）。</summary>
        public static string ButtonStyleId(GameButtonTone tone, GameUiStyle style = GameUiStyle.Classic)
        {
            string suffix;
            switch (tone)
            {
                case GameButtonTone.Green: suffix = "btn_green"; break;
                case GameButtonTone.Red: suffix = "btn_red"; break;
                case GameButtonTone.Gold: suffix = "btn_gold"; break;
                default: suffix = "btn_blue"; break;
            }
            return PrefixOf(style) + suffix;
        }

        /// <summary>枚举两套风格的全部 176 个部件 id（先 Classic 后 Tactical）。</summary>
        public static IReadOnlyList<string> AllPartIds()
        {
            var list = new List<string>(PartsPerStyle * 2);
            foreach (GameUiStyle style in new[] { GameUiStyle.Classic, GameUiStyle.Tactical })
            {
                for (int i = 0; i < Suffixes.Length; i++)
                    list.Add(PrefixOf(style) + Suffixes[i]);
            }
            return list;
        }

        /// <summary>枚举两套风格在 <c>theme.xml</c> 注册的全部 12 个交互样式 id。</summary>
        public static IReadOnlyList<string> AllStyleIds()
        {
            var list = new List<string>(StylesPerTheme * 2);
            foreach (GameUiStyle style in new[] { GameUiStyle.Classic, GameUiStyle.Tactical })
            {
                list.Add(SlotButtonStyleId(style));
                list.Add(ButtonStyleId(GameButtonTone.Blue, style));
                list.Add(ButtonStyleId(GameButtonTone.Green, style));
                list.Add(ButtonStyleId(GameButtonTone.Red, style));
                list.Add(ButtonStyleId(GameButtonTone.Gold, style));
                list.Add(DockTabStyleId(style));
            }
            return list;
        }
    }
}
