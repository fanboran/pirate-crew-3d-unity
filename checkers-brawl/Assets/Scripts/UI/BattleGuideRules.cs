using CheckersBrawl.UI.Skin;
using UnityEngine;

namespace CheckersBrawl.UI
{
    /// <summary>Bottom guide copy and docking are independent of HUD objects and of battle rules.</summary>
    public enum BattleGuideStage
    {
        Hidden, PickRed, PickBlue, RedAi, BlueAi, PickAction, RepeatJump, ActionAfterJump, JumpOnly, EndOnly,
        PairDice, ContinueCoins, PointJump, PointThrow, Manual, LineLaunch, PlaceFirst, PlaceMore,
        Field, DollPawn, DollFloor, GullRoute, SettlingJump, SettlingAction, PassingTurn, Supply,
        Parasol, ParasolBlowing, GullReady, GullWaiting, GullEmpty, BananaClick, Tide, AnchorFriendly, Anchor
    }

    public enum BattleGuideAimWarning { None, Water, JumpWater, OutOfRange, Blocked, Fall, JumpFall, ExposedEdge, SharedImpact }

    public static class BattleGuideRules
    {
        public static string Text(BattleGuideStage stage, BattleGuideAimWarning warning = default)
        {
            string text = stage switch
            {
                BattleGuideStage.PickRed => "左键选红棋 · P 暂停设置\n中键平移 · 右键旋转\n滚轮缩放",
                BattleGuideStage.PickBlue => "左键选蓝棋 · P 暂停设置\n中键平移 · 右键旋转\n滚轮缩放",
                BattleGuideStage.RedAi => "红方行动中",
                BattleGuideStage.BlueAi => "蓝方行动中",
                BattleGuideStage.PickAction => "先跳再用道具，或直接用\n道具落定，轮到对方",
                BattleGuideStage.RepeatJump => "同一棋子还能再跳\n也可以直接用道具",
                BattleGuideStage.ActionAfterJump => "同一棋子还能用道具\n本回合不再换棋",
                BattleGuideStage.JumpOnly => "本回合还能跳跃\n也可以结束回合",
                BattleGuideStage.EndOnly => "本回合没有剩余动作\n点击结束回合",
                BattleGuideStage.PairDice => "选择第二颗骰子\nEsc 取消配对",
                BattleGuideStage.ContinueCoins => "金币连发中\n无需再次点击",
                BattleGuideStage.PointJump => "左键起跳 · 回车确认\nQ 切手动 · Esc 取消",
                BattleGuideStage.PointThrow => "左键投出 · 回车确认\nQ 切手动 · Esc 取消",
                BattleGuideStage.Manual => "A/D 转向 · W/S 仰角\n空格加力 · Shift 减力\n回车确认 · Q 切落点",
                BattleGuideStage.LineLaunch => "A/D 转向\n空格加力 · Shift 减力\n回车发射 · Esc 取消",
                BattleGuideStage.PlaceFirst => "左键放置 · 回车确认\n放下第一件才扣一组",
                BattleGuideStage.PlaceMore => "左键继续放置\nEsc 收手，已放保留",
                BattleGuideStage.Anchor => "同层范围冲击，也能伤到自己\n左键或回车确认 · Esc 取消",
                BattleGuideStage.AnchorFriendly => "同层粉色棋也会受伤\n左键或回车确认 · Esc 取消",
                BattleGuideStage.Field => "左键选位置 · 回车确认\n位置无效不消耗道具",
                BattleGuideStage.DollPawn => "左键选敌棋\n接着选择要移去的位置",
                BattleGuideStage.DollFloor => "左键选新落点\n确认才消耗道具",
                BattleGuideStage.Tide => "指向台面选潮高 · W/S 微调\n靠哪侧就从哪侧来\n左键或回车放潮",
                BattleGuideStage.GullRoute => "左键选飞行方向\n起飞后再点场地投放",
                BattleGuideStage.SettlingJump => "等棋子落地\n落地后仍可用道具",
                BattleGuideStage.SettlingAction => "正在结算\n落定后仍由这枚棋行动",
                BattleGuideStage.PassingTurn => "等场上动作落定\n然后交给对方",
                BattleGuideStage.Supply => "正在领取补给\n发给拾取的棋子",
                BattleGuideStage.Parasol => "按住左键吹风\n轻点左键收伞",
                BattleGuideStage.ParasolBlowing => "正在吹风\n松开停吹，不会收伞",
                BattleGuideStage.GullReady => "左键点场地投下",
                BattleGuideStage.GullWaiting => "等待可投放的位置",
                BattleGuideStage.GullEmpty => "果囊已经投完",
                BattleGuideStage.BananaClick => "左键引爆",
                _ => string.Empty
            };
            if (stage == BattleGuideStage.PickAction || stage == BattleGuideStage.RepeatJump ||
                stage == BattleGuideStage.JumpOnly)
            {
                if (warning == BattleGuideAimWarning.ExposedEdge) return text + "\n这里容易被推下，先跳向台内";
                if (warning == BattleGuideAimWarning.SharedImpact) return text + "\n队友挤在同层，先跳开";
            }
            if (stage != BattleGuideStage.PointJump && stage != BattleGuideStage.PointThrow
                && stage != BattleGuideStage.Manual)
                return text;
            return warning switch
            {
                BattleGuideAimWarning.OutOfRange => text + "\n已到射程边界",
                BattleGuideAimWarning.Blocked => text + "\n轨迹会先撞到障碍",
                BattleGuideAimWarning.Fall => text + "\n预计坠落",
                BattleGuideAimWarning.JumpFall => text + "\n坠落会出局",
                BattleGuideAimWarning.ExposedEdge => text + "\n落脚靠边，可往台内跳",
                BattleGuideAimWarning.SharedImpact => text + "\n落脚仍和队友成团",
                BattleGuideAimWarning.Water => text + "\n预计落水",
                BattleGuideAimWarning.JumpWater => text + "\n落水会出局",
                _ => text
            };
        }

        // At 640×480 / 4× the 76 px rack and the round ribbon leave one 14 px line.
        // While aiming the shallower operation panel leaves two. Keep the actual keys and warnings.
        // 只交代这次开局的风险和先后手，不保证哪块地永远安全。
        public static string ProtectOpening(int pieceId) =>
            $"左键选红棋 · P 暂停\n红#{pieceId} 戴冠，出局即败\n可先跳，身后留块宽地";

        public static string ShortGuide(BattleGuideStage stage, BattleGuideAimWarning warning, int coins, string full)
        {
            string risk = warning switch
            {
                BattleGuideAimWarning.OutOfRange => " · 射程边界",
                BattleGuideAimWarning.Blocked => " · 先撞障碍",
                BattleGuideAimWarning.Fall => " · 预计坠落",
                BattleGuideAimWarning.JumpFall => " · 坠落出局",
                BattleGuideAimWarning.ExposedEdge => " · 靠边",
                BattleGuideAimWarning.SharedImpact => " · 成团",
                BattleGuideAimWarning.Water => " · 预计落水",
                BattleGuideAimWarning.JumpWater => " · 落水出局",
                _ => ""
            };
            return stage switch
            {
                BattleGuideStage.PickAction => warning == BattleGuideAimWarning.ExposedEdge
                    ? "先跳再用道具 · 往台内" : warning == BattleGuideAimWarning.SharedImpact
                    ? "先跳再用道具 · 别扎堆" : "先跳再用道具，或直接用",
                BattleGuideStage.RepeatJump => warning == BattleGuideAimWarning.ExposedEdge
                    ? "同棋可再跳 · 往台内" : warning == BattleGuideAimWarning.SharedImpact
                    ? "同棋可再跳 · 别扎堆" : "同一棋子可再跳或用道具",
                BattleGuideStage.ActionAfterJump => "同一棋子还能用道具",
                BattleGuideStage.JumpOnly => warning == BattleGuideAimWarning.ExposedEdge
                    ? "可往台内跳，或结束" : warning == BattleGuideAimWarning.SharedImpact
                    ? "可跳开队友，或结束" : "可跳跃，或结束回合",
                BattleGuideStage.EndOnly => "请点击结束回合",
                BattleGuideStage.PairDice => "选第二颗骰子 · Esc 取消配对",
                BattleGuideStage.ContinueCoins => coins > 0
                    ? $"金币连发 · 待发 {coins} 枚" : "金币连发中",
                BattleGuideStage.Anchor => "同层冲击，也会伤及自己\n左键或回车确认 · Esc 取消",
                BattleGuideStage.PointJump => "左键起跳 · 回车确认" + risk + "\nQ 切手动 · Esc 取消",
                BattleGuideStage.PointThrow => "左键投出 · 回车确认" + risk + "\nQ 切手动 · Esc 取消",
                BattleGuideStage.Manual => "A/D转向 W/S仰角 空格+ Shift-\n回车确认 · Q 切落点" + risk,
                BattleGuideStage.LineLaunch => "A/D转向 空格+ Shift-\n回车发射 · Esc 取消",
                _ => full
            };
        }

        public static string JumpDescription(bool canJump, bool canUseItem) => !canJump
            ? "本回合已不能跳跃。"
            : canUseItem ? "落地后仍可用道具。起跳后本回合不能换棋。"
            : "起跳后本回合不能换棋。";
        public const string EndTurnDescription = "放弃剩余动作。等场上动作落定后，交给对手。";

        public readonly struct Dock
        {
            public readonly float Width, CameraRight, CommandReserve;
            public readonly int Font;
            public readonly bool AboveControls;

            public Dock(float width, float cameraRight, float commandReserve, int font, bool above)
            {
                Width = width;
                CameraRight = cameraRight;
                CommandReserve = commandReserve;
                Font = font;
                AboveControls = above;
            }

            public float Bottom(float height, float measuredHeight) => AboveControls
                ? Mathf.Clamp(height - measuredHeight - 6f, 8f, 86f)
                : 8f;
        }

        public static Dock PlaceAt(float width, float height)
        {
            if (width >= 390f) return new Dock(162f, -174f, 211f, UiSkin.Font.Body, false);
            if (width >= 284f)
            {
                float w = Mathf.Floor(Mathf.Clamp(width * .43f, 116f, 152f));
                return new Dock(w, -w - 12f, w + 49f, UiSkin.Font.Hint, false);
            }
            // Below two useful columns, move the same guide above the existing buttons;
            // keep their horizontal area and all tips, not an empty right corner.
            float compact = Mathf.Max(56f, Mathf.Min(162f, width - 16f));
            return new Dock(compact, -8f, 45f, height < 162f ? UiSkin.Font.Tiny : UiSkin.Font.Hint, true);
        }
    }
}
