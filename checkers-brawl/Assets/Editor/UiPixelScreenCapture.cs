using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using CheckersBrawl.Core;
using CheckersBrawl.Battle.Levels;
using BattleApi = CheckersBrawl.Battle.BattleApi;
using CheckersBrawl.Data.Levels;
using CheckersBrawl.Roguelike;
using CheckersBrawl.EditorTools.BuildSystem;

namespace CheckersBrawl.EditorTools
{
    /// <summary>
    /// 实机四屏截图采集（命令桥出口，编辑器常开不退出）：主菜单 / 选关 / 单位管理 / 战斗 HUD。
    /// 开指定场景 → 进 Play → 钉 1920×1080 视口 → 第 95 帧后 ScreenCapture → 退 Play。
    /// 产物落 <c>export/ui-pixel-4c/&lt;场景名&gt;.png</c>（1:1 屏幕像素，供走查判字/件比例）。
    /// 机制同 <see cref="UiShowcaseSceneSetup"/> 的截图状态机（SessionState 跨域重载存活）。
    /// </summary>
    public static class UiPixelScreenCapture
    {
        const string CaptureDir = "export/ui-pixel-4c";

        const string PendingKey = "UiPixelScreenCapture.Pending";
        const string QueueKey = "UiPixelScreenCapture.Queue";
        const string QueueIndexKey = "UiPixelScreenCapture.QueueIndex";
        const string StateKey = "UiPixelScreenCapture.State";
        const string WaitKey = "UiPixelScreenCapture.Wait";
        const string SceneKey = "UiPixelScreenCapture.Scene";
        const string PathKey = "UiPixelScreenCapture.Path";
        const string SelectedKey = "UiPixelScreenCapture.Selected";
        const string OverlayKey = "UiPixelScreenCapture.Overlay";
        const string AutoQuitKey = "UiPixelScreenCapture.AutoQuit";
        // 像素比例走查（真用户路径）：点击脚本的两段进度、当前一枚的重试计数、脚本走完的帧 + 走查前设置槽里的档。
        const string ForwardStepKey = "UiPixelScreenCapture.ForwardStep";
        const string RestoreStepKey = "UiPixelScreenCapture.RestoreStep";
        const string TapRetryKey = "UiPixelScreenCapture.TapRetry";
        const string SettledFrameKey = "UiPixelScreenCapture.SettledFrame";
        const string PixelPrevKey = "UiPixelScreenCapture.PixelPrev";

        /// <summary>主菜单。</summary>
        public static void CaptureMainMenu() => Start(SceneNames.MainMenu);
        /// <summary>选关。</summary>
        public static void CaptureLevelSelect()
        {
            SessionState.SetBool(AutoQuitKey, Application.isBatchMode);
            Start(SceneNames.LevelSelect);
        }
        /// <summary>单位管理。</summary>
        public static void CaptureCrewManagement() => Start(SceneNames.CrewManagement);
        /// <summary>战斗 HUD。</summary>
        const string DiceStage = "UiPixelScreenCapture.DiceStage";
        const string DiceScene = "UiPixelScreenCapture.DiceScene";

        public static void CaptureDice() => StartDice(false);
        public static void CaptureDicePair() => StartDice(true);

        public static void CaptureDiceRoute() => StartDice(false, true);

        static void StartDice(bool paired, bool route = false)
        {
            var setup = EditorSceneManager.GetSceneManagerSetup();
            if (EditorApplication.isPlayingOrWillChangePlaymode || SessionState.GetBool(PendingKey, false)
                || setup.Length != 1 || string.IsNullOrEmpty(setup[0].path)
                || UnityEngine.SceneManagement.SceneManager.GetActiveScene().isDirty)
                throw new InvalidOperationException("抓帧需要单个已保存的场景和空闲编辑器。");
            SessionState.SetString(DiceScene, setup[0].path);
            SessionState.SetBool(DiceStage + ".Pair", paired);
            SetDiceStep(route ? DiceStep.RouteStart : DiceStep.StartRun);
            SessionState.SetString(QueueKey, "");
            SessionState.SetBool(AutoQuitKey, false);
            Start(SceneNames.LevelSelect);
            SessionState.SetString(PathKey, Path.GetFullPath(route ? "../temp/scene-review/dice-route/upgrade.png" : paired ? "../temp/scene-review/dice-pair/battle.png" : "../temp/scene-review/dice-hud/battle.png"));
        }

        enum DiceStep
        {
            Idle, StartRun, Loot, Claim, Workshop, EnterBattle, SelectUnit, Battle,
            SwitchSet, SingleSet, CancelSingle, Personal, ReturnToShared, Cancel,
            Partner, Confirm, Flight, Result, RouteStart, RouteMenu, RouteWin, RouteLoot
        }

        static void SetDiceStep(DiceStep step) => SessionState.SetInt(DiceStage, (int)step);

        static bool PrepareDice(DiceStep stage, string path)
        {
            if (!EditorApplication.isPlaying || Time.frameCount < 45) return false;
            bool paired = SessionState.GetBool(DiceStage + ".Pair", false);
            int elapsed = Time.frameCount - SessionState.GetInt(SettledFrameKey, 0);
            if (stage == DiceStep.RouteStart || stage == DiceStep.RouteWin)
            {
                var menu = UnityEngine.Object.FindObjectOfType<CheckersBrawl.UI.LevelSelectController>();
                if (menu == null || elapsed < 10) return false;
                bool start = stage == DiceStep.RouteStart;
                var run = start ? RoguelikeRunApi.StartNewRun(3) : RoguelikeRunApi.Run;
                if (!start)
                {
                    foreach (var door in run.RouteDoors)
                        if (!door.IsWorkshop && door.RewardType == RewardType.BuildTreeUpgrade &&
                            RoguelikeRunApi.TryChooseDoor(door)) break;
                }
                string previous = RoguelikeRunApi.SaveUnlocks();
                if (!RoguelikeRunApi.RequestBattle(1)) throw new InvalidOperationException("进化路线未就绪");
                var binding = RoguelikeRunApi.BeginBattle(1, run.PieceCount, true, false);
                try
                {
                    if (!RoguelikeRunApi.FinishBattle(binding, true, new bool[run.PieceCount]) ||
                        !(start ? RoguelikeRunApi.TryClaimDiceSet() : RoguelikeRunApi.HasDiceUpgradeLoot))
                        throw new InvalidOperationException("进化路线奖励异常");
                }
                finally { RoguelikeRunApi.TryLoadUnlocks(previous); }
                menu.Refresh();
                SetDiceStep(start ? DiceStep.RouteMenu : DiceStep.RouteLoot);
            }
            else if (stage == DiceStep.RouteMenu)
            {
                if (elapsed < 20) return false;
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                ScreenCapture.CaptureScreenshot(Path.Combine(Path.GetDirectoryName(path), "doors.png"));
                SetDiceStep(DiceStep.RouteWin);
            }
            else if (stage == DiceStep.RouteLoot) return elapsed >= 20;
            else if (stage == DiceStep.StartRun)
            {
                var menu = UnityEngine.Object.FindObjectOfType<CheckersBrawl.UI.LevelSelectController>();
                if (menu == null) return false;
                var run = RoguelikeRunApi.StartNewRun(7);
                string previous = RoguelikeRunApi.SaveUnlocks();
                RoguelikeRunApi.RequestBattle(1);
                var binding = RoguelikeRunApi.BeginBattle(1, run.PieceCount, true, false);
                var fallen = new bool[run.PieceCount];
                fallen[0] = true;
                RoguelikeRunApi.FinishBattle(binding, true, fallen);
                menu.Refresh();
                SessionState.SetString(DiceStage + ".Unlocks", previous);
                SetDiceStep(DiceStep.Loot);
            }
            else if (stage == DiceStep.Loot)
            {
                if (elapsed < 30) return false;
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                ScreenCapture.CaptureScreenshot(Path.Combine(Path.GetDirectoryName(path), "loot.png"));
                SetDiceStep(DiceStep.Claim);
            }
            else if (stage == DiceStep.Claim)
            {
                if (elapsed < 10) return false;
                if (!RoguelikeRunApi.TryClaimDiceSet()) throw new InvalidOperationException("无法领取骰组");
                RoguelikeRunApi.TryLoadUnlocks(SessionState.GetString(DiceStage + ".Unlocks", ""));
                if (paired)
                {
                    var run = RoguelikeRunApi.Run;
                    // 第一套在此前的工坊已学会连掷，本次选择另一个分支。
                    foreach (var bag in run.Weapons)
                        if (bag.WeaponId == RoguelikeWeaponId.GamblerDice)
                            run.TryUnlockBranch(bag.InstanceId, RoguelikeCatalog.DoubleRollBranch);
                    // 第二套缺两种，走查工坊实例区分及选第二颗时的库存隔离。
                    run.TryAddWeapon(RoguelikeWeaponId.GamblerDice, out int extra);
                    run.TryPlayDie(extra, 2, DieKind.D4, out _);
                    run.TryPlayDie(extra, 2, DieKind.D8, out _);
                    run.TryAddWeapon(RoguelikeWeaponId.GamblerDice, out _, run.Pieces[1].Id);
                    foreach (var door in run.RouteDoors)
                        if (door.IsWorkshop && RoguelikeRunApi.TryChooseDoor(door)) break;
                    UnityEngine.Object.FindObjectOfType<CheckersBrawl.UI.LevelSelectController>().Refresh();
                }
                SetDiceStep(paired ? DiceStep.Workshop : DiceStep.EnterBattle);
            }
            else if (stage == DiceStep.Workshop)
            {
                if (elapsed < 20) return false;
                foreach (var label in UnityEngine.Object.FindObjectsOfType<TMPro.TextMeshProUGUI>())
                    if ((label.text.Contains("灌铅底面") || label.text.Contains("双骰连掷")) &&
                        (label.textInfo.lineCount > 1 || label.isTextOverflowing))
                        throw new InvalidOperationException("工坊选项越界 " + label.text);
                ScreenCapture.CaptureScreenshot(Path.Combine(Path.GetDirectoryName(path), "workshop.png"));
                SetDiceStep(DiceStep.EnterBattle);
            }
            else if (stage == DiceStep.EnterBattle)
            {
                if (elapsed < 5) return false;
                var run = RoguelikeRunApi.Run;
                if (paired)
                {
                    foreach (var bag in run.Weapons)
                        if (bag.HasBranch(RoguelikeCatalog.DoubleRollBranch) &&
                            RoguelikeRunApi.TryWorkshopLoadedDice(bag.InstanceId)) break;
                    if (run.WorkshopPending) throw new InvalidOperationException("未解锁灌铅底面");
                }
                foreach (var door in run.RouteDoors)
                    if (!door.IsWorkshop && RoguelikeRunApi.TryChooseDoor(door)) break;
                bool started = false;
                foreach (var level in LevelAssetLibrary.Levels)
                    if (PendingLevel.FitsSquad(level, run.PieceCount))
                    {
                        started = PendingLevel.TryEnterRunBattle(level.levelNumber);
                        break;
                    }
                if (!started) throw new InvalidOperationException("未进入骰组战斗");
                SetDiceStep(DiceStep.SelectUnit);
            }
            else if (stage == DiceStep.SelectUnit)
            {
                var battle = UnityEngine.Object.FindObjectOfType<CheckersBrawl.Battle.BattleController>();
                var input = UnityEngine.Object.FindObjectOfType<CheckersBrawl.Battle.BattleInteractionController>();
                if (battle == null || !battle.IsPlayerRunBattle || input == null || SceneLoader.Instance.IsLoading)
                    return false;
                if (!input.SelectUnit(battle.GetTeam(0).Characters[0])) return false;
                SetDiceStep(DiceStep.Battle);
            }
            else if (stage == DiceStep.Battle)
            {
                if (elapsed < 30) return false;
                ScreenCapture.CaptureScreenshot(path);
                SetDiceStep(paired ? DiceStep.SwitchSet : DiceStep.Cancel);
            }
            else if (stage == DiceStep.SwitchSet)
            {
                if (elapsed < 5) return false;
                var sets = BattleApi.DiceSets;
                if (sets.Count != 2 || !BattleApi.SwitchDiceSet(sets[1].InstanceId)
                    || BattleApi.DiceCount(DieKind.D4) != 0 || BattleApi.SelectDie(DieKind.D4))
                    throw new InvalidOperationException("指定骰组缺少的骰子不能从另一套补扣");
                SetDiceStep(DiceStep.SingleSet);
            }
            else if (stage == DiceStep.SingleSet)
            {
                if (elapsed < 12) return false;
                ScreenCapture.CaptureScreenshot(Path.Combine(Path.GetDirectoryName(path), "single.png"));
                SetDiceStep(DiceStep.CancelSingle);
            }
            else if (stage == DiceStep.CancelSingle)
            {
                if (elapsed < 5) return false;
                if (!BattleApi.SelectDie(DieKind.D6) || BattleApi.SelectedDie.NeedsPartner)
                    throw new InvalidOperationException("普通骰组错误进入连掷");
                UnityEngine.Object.FindObjectOfType<CheckersBrawl.Battle.BattleInteractionController>().CancelOperation();
                if (BattleApi.CurrentDiceSet.AmmoRemaining != 5 || !BattleApi.SwitchDiceSet(BattleApi.DiceSets[0].InstanceId))
                    throw new InvalidOperationException("取消单掷或切套失败");
                var battle = UnityEngine.Object.FindObjectOfType<CheckersBrawl.Battle.BattleController>();
                var input = UnityEngine.Object.FindObjectOfType<CheckersBrawl.Battle.BattleInteractionController>();
                if (!input.SelectUnit(battle.GetTeam(0).Characters[1]) || BattleApi.DiceSets.Count != 3
                    || !BattleApi.SwitchDiceSet(BattleApi.DiceSets[2].InstanceId))
                    throw new InvalidOperationException("无法切换到第三套专属骰组");
                SetDiceStep(DiceStep.Personal);
            }
            else if (stage == DiceStep.Personal)
            {
                if (elapsed < 20) return false;
                ScreenCapture.CaptureScreenshot(Path.Combine(Path.GetDirectoryName(path), "personal.png"));
                SetDiceStep(DiceStep.ReturnToShared);
            }
            else if (stage == DiceStep.ReturnToShared)
            {
                if (elapsed < 5) return false;
                var battle = UnityEngine.Object.FindObjectOfType<CheckersBrawl.Battle.BattleController>();
                var input = UnityEngine.Object.FindObjectOfType<CheckersBrawl.Battle.BattleInteractionController>();
                int personal = BattleApi.CurrentDiceSet.InstanceId;
                if (!input.SelectUnit(battle.GetTeam(0).Characters[0]) || BattleApi.DiceSets.Count != 2
                    || BattleApi.SwitchDiceSet(personal) || !BattleApi.CurrentDiceSet.CanPair)
                    throw new InvalidOperationException("换人后专属骰组未隔离");
                SetDiceStep(DiceStep.Cancel);
            }
            else if (stage == DiceStep.Cancel)
            {
                if (elapsed < 10) return false;
                var input = UnityEngine.Object.FindObjectOfType<CheckersBrawl.Battle.BattleInteractionController>();
                if (!BattleApi.SelectDie(DieKind.D4)) throw new InvalidOperationException("未能选中 D4");
                if (paired)
                {
                    if (BattleApi.SwitchDiceSet(BattleApi.DiceSets[1].InstanceId) || !BattleApi.CancelPair() || !BattleApi.SelectDie(DieKind.D6))
                        throw new InvalidOperationException("双骰重选失败");
                }
                else input.CancelOperation();
                SetDiceStep(paired ? DiceStep.Partner : DiceStep.Confirm);
            }
            else if (stage == DiceStep.Partner)
            {
                if (elapsed < 15) return false;
                ScreenCapture.CaptureScreenshot(Path.Combine(Path.GetDirectoryName(path), "choose.png"));
                SetDiceStep(DiceStep.Confirm);
            }
            else if (stage == DiceStep.Confirm)
            {
                if (elapsed < 5) return false;
                var input = UnityEngine.Object.FindObjectOfType<CheckersBrawl.Battle.BattleInteractionController>();
                if (BattleApi.DiceCount(DieKind.D4) != 1 || !BattleApi.SelectDie(DieKind.D20))
                    throw new InvalidOperationException("取消选骰后库存异常");
                var choice = BattleApi.SelectedDie;
                SessionState.SetFloat(DiceStage + ".Speed", Time.timeScale);
                SessionState.SetFloat(DiceStage + ".Launch", Time.time);
                Time.timeScale = 0.5f;
                input.ConfirmOperationFromUi();
                input.ConfirmOperationFromUi();
                if (!RoguelikeRunApi.Run.TryGetWeapon(choice.InstanceId, out var bag)
                    || bag.AmmoRemaining != (paired ? 5 : 6) || (paired && bag.DiceCount(DieKind.D6) != 0) || bag.DiceCount(DieKind.D20) != 0)
                    throw new InvalidOperationException("重复确认扣次异常");
                SessionState.SetString(PathKey, Path.Combine(Path.GetDirectoryName(path), "roll.png"));
                SetDiceStep(DiceStep.Flight);
            }
            else if (stage == DiceStep.Flight)
            {
                if (Time.time - SessionState.GetFloat(DiceStage + ".Launch", 0f) < (paired ? 0.32f : 0.12f)) return false;
                ScreenCapture.CaptureScreenshot(Path.Combine(Path.GetDirectoryName(path), "flight.png"));
                Time.timeScale = SessionState.GetFloat(DiceStage + ".Speed", 1f);
                SetDiceStep(DiceStep.Result);
            }
            else if (stage == DiceStep.Result && paired)
            {
                var battle = UnityEngine.Object.FindObjectOfType<CheckersBrawl.Battle.BattleController>();
                if (battle == null || battle.DiceBonusesResolved == 0) return false;
                if (battle.DiceBonusesResolved != 1 || GameObject.Find("DiceBonus") == null)
                    throw new InvalidOperationException("双骰高点奖励次数或显示异常");
                return true;
            }
            else return elapsed >= 12;
            SessionState.SetInt(SettledFrameKey, Time.frameCount);
            return false;
        }

        public static void CaptureBattle() => Start(SceneNames.Battle);

        /// <summary>战斗「退出到主菜单」确认弹窗（视觉走查；直接激活隐藏弹窗，不进战斗流程）。</summary>
        public static void CaptureBattleBackConfirm() => Start(SceneNames.Battle + "+backconfirm");

        /// <summary>按场景名单采（遥控桥 capture:&lt;场景名&gt; 用；需要编辑器 GUI）。
        /// 场景名带 <c>+settings</c> / <c>+confirm</c> 后缀：进 Play 第 60 帧激活
        /// SettingsPanel / BackConfirmDialog 再截——标题带窗体/单选钮/滑条/窗控钮的走查入口。
        /// 像素比例两张浮层同理直接激活：<c>+pixelwarning</c>（切 3×/4× 前的警告框）、
        /// <c>+pixelconfirm</c>（应用后的倒计时还原卡）；要拍 3×/4× 档，设置槽 9 的像素比例先调到该档。
        /// 走真按钮的整条流程见 <see cref="CapturePixelScaleSet"/>。</summary>
        public static void CaptureScene(string sceneName) => Start(sceneName);

        /// <summary>像素比例走查连采（一次编辑器启动拿齐，采完自退）：2× 的主菜单 / 选关 / 单位管理 / 设置页，
        /// 点 3× 后的警告框，以及 3× / 4× 两档各自的倒计时还原卡、按 ▶ 保留后的设置页、再「返回」后的主菜单。
        /// 3× / 4× 走**真用户路径**——进 Play 后逐帧点真按钮（设置钮 → 档位块 → 警告「确定」→ ▶ / 返回），
        /// 截完按原路还原档位与设置槽并核对。无头入口：
        /// <c>-executeMethod CheckersBrawl.EditorTools.UiPixelScreenCapture.CapturePixelScaleSet</c>
        /// （**非 batchmode**，同 <see cref="CaptureAllFour"/>）。</summary>
        public static void CapturePixelScaleSet()
        {
            const string menu = SceneNames.MainMenu;
            SessionState.SetString(QueueKey, string.Join("|", new[]
            {
                menu, SceneNames.LevelSelect, SceneNames.CrewManagement,
                menu + "+settings", menu + "+pixelwarning",
                menu + "+pixelconfirm3x", menu + "+settings3x", menu + "+menu3x",
                menu + "+pixelconfirm4x", menu + "+settings4x", menu + "+menu4x",
            }));
            SessionState.SetInt(QueueIndexKey, 0);
            SessionState.SetBool(AutoQuitKey, true);
            Start(menu);
        }

        /// <summary>四屏连采（一次编辑器启动全部拿到；Battle 放最后——需要选中角色入画）。
        /// 无头走查入口：<c>-executeMethod CheckersBrawl.EditorTools.UiPixelScreenCapture.CaptureAllFour</c>
        /// （**非 batchmode**：ScreenCapture 需要图形设备，挂 GUI 编辑器启动参数即可）。</summary>
        public static void CaptureAllFour()
        {
            SessionState.SetString(QueueKey, string.Join("|", new[] { SceneNames.MainMenu, SceneNames.LevelSelect, SceneNames.CrewManagement, SceneNames.Battle }));
            SessionState.SetInt(QueueIndexKey, 0);
            Start(SceneNames.MainMenu);
        }

        /// <summary>调试面板四连采（遥控通道独立跑不动时挂 GUI 编辑器启动参数用）：
        /// 走主菜单「调试面板」→ 启动器按钮的真用户路径，逐面板进 Play 截图。
        /// 采完自动退出编辑器（<c>-executeMethod</c> 场景没有别的收尾机会）。</summary>
        public static void CaptureDebugPanels()
        {
            SessionState.SetString(QueueKey, string.Join("|", new[]
                { SceneNames.MainMenu + "+dbg-widget", SceneNames.MainMenu + "+dbg-newsprite", SceneNames.MainMenu + "+dbg-menubar", SceneNames.MainMenu + "+dbg-parts", SceneNames.MainMenu + "+dbg-dup" }));
            SessionState.SetInt(QueueIndexKey, 0);
            SessionState.SetBool(AutoQuitKey, true);
            Start(SceneNames.MainMenu + "+dbg-widget");
        }

        /// <summary>主菜单 + 调试场景清单窗两连采（GUI 编辑器无头启动用；采完自退）。</summary>
        public static void CaptureDebugScenes()
        {
            SessionState.SetString(QueueKey, string.Join("|", new[]
                { SceneNames.MainMenu, SceneNames.MainMenu + "+debugscenes" }));
            SessionState.SetInt(QueueIndexKey, 0);
            SessionState.SetBool(AutoQuitKey, true);
            Start(SceneNames.MainMenu);
        }

        /// <summary>矮画布五连采（GUI 编辑器启动用；采完自退）：选关、单位管理、设置卡、调试场景清单窗、战斗 HUD。
        /// 画布尺寸跟玩家设置里的像素比例走——设置槽选 3× / 4× 时，得到 1080p 下 640×360 / 480×270 的矮画布。</summary>
        public static void CaptureShortCanvas()
        {
            SessionState.SetString(QueueKey, string.Join("|", new[]
                { SceneNames.LevelSelect, SceneNames.CrewManagement, SceneNames.MainMenu + "+settings",
                  SceneNames.MainMenu + "+debugscenes", SceneNames.Battle }));
            SessionState.SetInt(QueueIndexKey, 0);
            SessionState.SetBool(AutoQuitKey, true);
            Start(SceneNames.LevelSelect);
        }

        static void Start(string sceneName)
        {
            // "MainMenu+settings" / "Battle+confirm"：后缀 = 进 Play 后激活对应隐藏弹窗
            string overlay = null;
            string baseScene = sceneName;
            int cut = sceneName.IndexOf('+');
            if (cut > 0)
            {
                overlay = sceneName.Substring(cut + 1);
                baseScene = sceneName.Substring(0, cut);
            }
            string dir = Path.GetFullPath(Environment.GetEnvironmentVariable("PC3D_UI_CAPTURE_DIR") ?? CaptureDir);
            SessionState.SetString(SceneKey, baseScene);
            SessionState.SetString(OverlayKey, overlay ?? "");
            SessionState.SetString(PathKey, Path.Combine(dir,
                (overlay != null ? OverlayName(overlay) : baseScene) + ".png"));
            SessionState.SetInt(StateKey, 0);
            SessionState.SetInt(WaitKey, 0);
            SessionState.SetBool(SelectedKey, false);
            SessionState.SetBool(PendingKey, true);
            SessionState.SetInt(ForwardStepKey, 0);
            SessionState.SetInt(RestoreStepKey, 0);
            SessionState.SetInt(TapRetryKey, 0);
            SessionState.SetInt(SettledFrameKey, -1);
            EditorApplication.update += CaptureStep;
            Debug.Log("[UiPixelScreenCapture] 开始采集 " + sceneName + " → " + CaptureDir);
        }

        // ------------------------------------------------------------------
        // 像素比例走查（真用户路径）
        // ------------------------------------------------------------------

        /// <summary>一次点击：根按名找**激活**对象，再按根下相对路径找按钮。</summary>
        readonly struct Tap
        {
            public readonly string Root;
            public readonly string Path;

            Tap(string root, string path) { Root = root; Path = path; }

            public static Tap OnMenu(string path) => new Tap("MenuWindow", path);
            public static Tap OnSettingsCard(string path) => new Tap("SettingsCard", path);
            public static Tap OnWarning(string path) => new Tap("PixelScaleWarning", path);
            public static Tap OnConfirm(string path) => new Tap("PixelScaleConfirm", path);
        }

        /// <summary>设置卡「像素比例」行的三枚选项块（视频组第 6 行）。</summary>
        const string PixelChip2 = "Rows/Row6/Option0";
        const string PixelChip3 = "Rows/Row6/Option1";
        const string PixelChip4 = "Rows/Row6/Option2";
        const string SettingsEntry = "SettingsButton";
        const string WarningOk = "Card/Flow/Actions/OkButton";
        const string WarningClose = "Card/CloseButton";
        const string ConfirmKeep = "Card/PixelScaleKeepButton";
        const string ConfirmRevert = "Card/PixelScaleRevertButton";
        const string SettingsBack = "SettingsBackButton";

        /// <summary>
        /// 像素比例走查的 overlay 档与点击脚本（非本组 overlay 两段都是空数组）。档名 = 画面 + 档位：
        /// <c>pixelwarning</c>（点 3× 后的可读性警告框）、<c>pixelconfirm3x</c> / <c>pixelconfirm4x</c>
        /// （该档应用后的倒计时还原卡）、<c>settings3x</c> / <c>settings4x</c>（按 ▶ 保留后的设置页）、
        /// <c>menu3x</c> / <c>menu4x</c>（再按「返回」后的主菜单）。
        /// 进 Play 后每帧点一枚；<paramref name="restore"/> 段在截图落盘后走，把档位与设置槽还原。
        /// </summary>
        static Tap[] PixelScaleScript(string overlay, bool restore)
        {
            string chip;
            switch (overlay)
            {
                case "pixelwarning":
                case "pixelconfirm3x":
                case "settings3x":
                case "menu3x":
                    chip = PixelChip3;
                    break;
                case "pixelconfirm4x":
                case "settings4x":
                case "menu4x":
                    chip = PixelChip4;
                    break;
                default:
                    return new Tap[0];
            }

            bool isWarning = overlay == "pixelwarning";
            bool isConfirm = overlay.StartsWith("pixelconfirm", StringComparison.Ordinal);
            bool isMenu = overlay.StartsWith("menu", StringComparison.Ordinal);
            if (restore)
            {
                if (isWarning)
                    return new[] { Tap.OnWarning(WarningClose) };    // 警告框的 ×：真取消钮
                if (isConfirm)
                    return new[] { Tap.OnConfirm(ConfirmRevert) };   // 倒计时卡的 ■：真还原钮
                if (isMenu)
                    return new[] { Tap.OnMenu(SettingsEntry), Tap.OnSettingsCard(PixelChip2) };
                return new[] { Tap.OnSettingsCard(PixelChip2) };     // 设置页开着：点回 2×
            }

            var taps = new List<Tap> { Tap.OnMenu(SettingsEntry), Tap.OnSettingsCard(chip) };
            if (isWarning)
                return taps.ToArray();

            taps.Add(Tap.OnWarning(WarningOk));
            if (!isConfirm)
            {
                taps.Add(Tap.OnConfirm(ConfirmKeep));
                if (isMenu)
                    taps.Add(Tap.OnSettingsCard(SettingsBack));
            }
            return taps.ToArray();
        }

        /// <summary>走一段脚本：每帧点一枚，走完返回 true。改档前记下设置槽里的档，供还原后核对。</summary>
        static bool StepPixelScaleScript(string overlay, bool restore)
        {
            Tap[] script = PixelScaleScript(overlay, restore);
            string stepKey = restore ? RestoreStepKey : ForwardStepKey;
            int step = SessionState.GetInt(stepKey, 0);
            if (step >= script.Length)
                return true;

            if (!restore && step == 0)
            {
                int saved = CheckersBrawl.Settings.PixelScaleStore.TryLoad(out int scale)
                    ? scale
                    : CheckersBrawl.Settings.PixelScaleStore.ScaleDefault;
                SessionState.SetInt(PixelPrevKey, saved);
            }

            Tap tap = script[step];
            if (!TapButton(tap))
            {
                // 上一枚刚点、面板要到下一帧才开：同一枚逐帧重试，连落空 30 帧才记错误跳过。
                int retries = SessionState.GetInt(TapRetryKey, 0) + 1;
                SessionState.SetInt(TapRetryKey, retries);
                if (retries <= 30)
                    return false;
                Debug.LogError("[UiPixelScreenCapture] 路径点击落空，跳过：" + tap.Root + "/" + tap.Path);
            }

            SessionState.SetInt(TapRetryKey, 0);
            SessionState.SetInt(stepKey, step + 1);
            return step + 1 >= script.Length;
        }

        /// <summary>前段脚本没走完就不截（最多等到第 300 帧，防死等）。</summary>
        static bool ForwardScriptSettled(string overlay)
        {
            return Time.frameCount > 300
                || SessionState.GetInt(ForwardStepKey, 0) >= PixelScaleScript(overlay, false).Length;
        }

        /// <summary>点一枚：根按名找激活对象，再按相对路径找按钮。找不到或没激活返回 false。</summary>
        static bool TapButton(Tap tap)
        {
            Transform root = FindActive(tap.Root);
            Transform target = root != null ? root.Find(tap.Path) : null;
            var button = target != null && target.gameObject.activeInHierarchy
                ? target.GetComponent<UnityEngine.UI.Button>()
                : null;
            if (button == null)
                return false;

            button.onClick.Invoke();
            return true;
        }

        /// <summary>还原后的核对：已应用的档回到走查前；落过盘的三档，设置槽也要回到原值。没回到就直接写回。</summary>
        static void VerifyPixelScaleRestored(string overlay)
        {
            if (PixelScaleScript(overlay, restore: true).Length == 0)
                return;

            int previous = SessionState.GetInt(PixelPrevKey, CheckersBrawl.Settings.PixelScaleStore.ScaleDefault);
            int applied = CheckersBrawl.UI.PixelScaleService.AppliedUnit;
            // 警告框阶段只按了 ×：没改档、没落盘，只核已应用的档。
            bool warningOnly = overlay == "pixelwarning";
            bool slotRestored = warningOnly
                || (CheckersBrawl.Settings.PixelScaleStore.TryLoad(out int saved) && saved == previous);
            if (applied == previous && slotRestored)
            {
                Debug.Log("[UiPixelScreenCapture] 像素比例走查已还原：" + overlay + "（档 " + applied + "×）");
                return;
            }

            if (!warningOnly)
                CheckersBrawl.UI.PixelScaleService.ApplyAndSave(previous);
            Debug.LogWarning("[UiPixelScreenCapture] 像素比例走查还原落空：" + overlay + " 已应用 " + applied
                + "×，应为 " + previous + "×" + (warningOnly ? "" : "——已直接写回"));
        }

        static string OverlayName(string overlay) => overlay;

        /// <summary>按名找**已激活**对象（走用户路径点按钮用）。</summary>
        static Transform FindActive(string name)
        {
            foreach (var t in UnityEngine.Object.FindObjectsByType<Transform>(
                         FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                if (t.name == name)
                    return t;
            return null;
        }

        /// <summary>按名找**未激活**对象（弹窗默认隐藏，走不到就兜底直接激活）。</summary>
        static Transform FindInactive(string name)
        {
            foreach (var t in UnityEngine.Object.FindObjectsByType<Transform>(
                         FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (t.name == name && !t.gameObject.activeInHierarchy)
                    return t;
            return null;
        }

        /// <summary>场景里是否已有该名字的激活对象。</summary>
        static bool IsActiveNamed(string name) => FindActive(name) != null;

        /// <summary>已置 active（业务当前值）的选项块数量——诊断"控制器状态有没有落地"。</summary>
        static int CountActiveOptionSets()
        {
            int n = 0;
            foreach (var s in UnityEngine.Object.FindObjectsByType<CheckersBrawl.UI.Stick.Controls.SketchButtonSet>(
                         FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (s.Active)
                    n++;
            return n;
        }

        static string OverlayTargetName(string overlay)
        {
            switch (overlay)
            {
                case "settings": return "SettingsPanel";
                case "debugscenes": return "DebugScenesPanel";   // 主菜单「调试场景」清单窗
                case "confirm": return "ConfirmDialog";   // MainMenu 确认框根名（旧值 BackConfirmDialog 不存在）
                case "backconfirm": return "BackConfirmDialog";   // 战斗「退出到主菜单」确认框
                case "pause": return "PausePanel";   // 战斗暂停菜单（直接激活——视觉走查不需要 timeScale/暂停态）
                case "pixelwarning": return "PixelScaleWarning";   // 主菜单像素比例切 3×/4× 前的可读性警告框
                case "pixelconfirm": return "PixelScaleConfirm";   // 主菜单像素比例应用后的倒计时还原卡
                default: return null;
            }
        }

        /// <summary>隐藏弹窗 overlay → 打开它的入口钮名。走用户路径点它，面板里才有控制器填好的内容
        /// （设置页的真实百分比、清单窗的行）。</summary>
        static string OverlayOpenerName(string overlay)
        {
            switch (overlay)
            {
                case "settings": return "SettingsButton";
                case "debugscenes": return "DebugScenesButton";
                default: return null;
            }
        }

        /// <summary>dbg-* 调试面板 overlay → 启动器按钮名（DebugMenuHost.MakeLauncherButton 命名；
        /// 改启动器标签时这里必须同步——名不同步则取证静默扑空，实锄过一次）。</summary>
        static string DebugOpenButton(string key)
        {
            switch (key)
            {
                case "widget": return "Open_组件实摆";
                case "probe": return "Open_组件实摆";   // 探针载体=实摆画廊（悬停/滑条/弹层样本都在）
                case "newsprite": return "Open_新建精灵（xml 装载）";
                case "menubar": return "Open_Aseprite 菜单栏";
                case "parts": return "Open_部件陈列廊";
                case "dup": return "Open_库对话框 Duplicate/Goto";
                default: return null;
            }
        }

        /// <summary>dbg-probe 探针小件：引擎事件注入（悬停/点击），非 OS 级模拟。</summary>
        static void TryHover(Transform t)
        {
            if (t == null) return;
            var ped = new UnityEngine.EventSystems.PointerEventData(
                UnityEngine.EventSystems.EventSystem.current);
            UnityEngine.EventSystems.ExecuteEvents.Execute(
                t.gameObject, ped, UnityEngine.EventSystems.ExecuteEvents.pointerEnterHandler);
        }

        static void ClickTransform(Transform t)
        {
            if (t == null) return;
            var ped = new UnityEngine.EventSystems.PointerEventData(
                UnityEngine.EventSystems.EventSystem.current) { eligibleForClick = true };
            UnityEngine.EventSystems.ExecuteEvents.Execute(
                t.gameObject, ped, UnityEngine.EventSystems.ExecuteEvents.pointerClickHandler);
        }

        /// <summary>递归转储调试树（名/激活/画布几何）到 export/unity-command-result.txt 尾部。</summary>
        static void DumpTree(Transform node, int depth)
        {
            if (node == null || depth > 8)
                return;
            var rect = node as RectTransform;
            string geo = rect != null
                ? string.Format(" pos=({0:F0},{1:F0}) size=({2:F0}x{3:F0})",
                    rect.anchoredPosition.x, rect.anchoredPosition.y,
                    rect.rect.width, rect.rect.height)
                : "";
            System.IO.File.AppendAllText(
                Path.GetFullPath("export/unity-command-result.txt"),
                new string(' ', depth * 2) + node.name
                + (node.gameObject.activeSelf ? "" : " [inactive]")
                + geo + "\n",
                System.Text.Encoding.UTF8);
            for (int i = 0; i < node.childCount; i++)
                DumpTree(node.GetChild(i), depth + 1);
        }

        [InitializeOnLoadMethod]
        static void RehookAfterReload()
        {
            if (SessionState.GetBool(PendingKey, false))
                EditorApplication.update += CaptureStep;
        }

        // 批处理模式没有可供 ScreenCapture 读取的游戏窗口，直接渲染运行中的根画布。
        static void CaptureMenuCanvas(string path)
        {
            var camera = new GameObject("MenuCaptureCamera").AddComponent<Camera>();
            var target = RenderTexture.GetTemporary(1920, 1080, 24);
            var previous = RenderTexture.active;
            var frame = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            var canvases = new List<Canvas>();
            try
            {
                camera.orthographic = true;
                camera.orthographicSize = target.height * 0.5f;
                camera.nearClipPlane = 0.01f;
                camera.farClipPlane = 100f;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.black;
                camera.targetTexture = target;
                foreach (var root in UnityEngine.Object.FindObjectsOfType<Canvas>())
                {
                    if (!root.isRootCanvas || root.renderMode != RenderMode.ScreenSpaceOverlay)
                        continue;
                    canvases.Add(root);
                    root.worldCamera = camera;
                    root.renderMode = RenderMode.ScreenSpaceCamera;
                    root.planeDistance = 10f;
                }
                Canvas.ForceUpdateCanvases();
                foreach (var layout in UnityEngine.Object.FindObjectsOfType<CheckersBrawl.UI.ScreenStackLayout>())
                    layout.ApplyNow();
                foreach (var list in UnityEngine.Object.FindObjectsOfType<CheckersBrawl.UI.Controls.UiScrollList>())
                    list.Refresh();
                Canvas.ForceUpdateCanvases();
                camera.Render();
                RenderTexture.active = target;
                frame.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                frame.Apply();
                File.WriteAllBytes(path, frame.EncodeToPNG());
            }
            finally
            {
                foreach (var root in canvases)
                {
                    root.renderMode = RenderMode.ScreenSpaceOverlay;
                    root.worldCamera = null;
                }
                RenderTexture.active = previous;
                camera.targetTexture = null;
                RenderTexture.ReleaseTemporary(target);
                UnityEngine.Object.Destroy(frame);
                UnityEngine.Object.Destroy(camera.gameObject);
            }
        }

        static void CaptureStep()
        {
            string sceneName = SessionState.GetString(SceneKey, "");
            string path = SessionState.GetString(PathKey, "");
            switch (SessionState.GetInt(StateKey, 0))
            {
                case 0:
                    if (EditorApplication.isPlaying)
                        return;   // 等上一段 Play 完全退出再开场景
                    EditorSceneManager.OpenScene(BuildScenes.PathOf(sceneName),
                        OpenSceneMode.Single);
                    Screen.SetResolution(1920, 1080, false);
                    SessionState.SetInt(StateKey, 1);
                    break;
                case 1:
                    EditorApplication.isPlaying = true;
                    SessionState.SetInt(StateKey, 2);
                    break;
                case 2:
                    UiShowcaseSceneSetup.ForceGameViewSizePublic(1920, 1080);
                    var diceStage = (DiceStep)SessionState.GetInt(DiceStage, 0);
                    if (diceStage != DiceStep.Idle)
                    {
                        try
                        {
                            if (Time.frameCount > 1800) throw new TimeoutException("骰组走查超时");
                            if (!PrepareDice(diceStage, path)) return;
                        }
                        catch (Exception e)
                        {
                            if (diceStage == DiceStep.Confirm || diceStage == DiceStep.Flight)
                                Time.timeScale = SessionState.GetFloat(DiceStage + ".Speed", 1f);
                            Debug.LogException(e);
                            EditorApplication.isPlaying = false;
                            SessionState.SetInt(StateKey, 4);
                            return;
                        }
                    }
                    if (sceneName == SceneNames.LevelSelect && Application.isBatchMode && EditorApplication.isPlaying
                        && Time.frameCount >= 30 && Environment.GetEnvironmentVariable("PC3D_UI_CAPTURE_LOOT") == "1"
                        && !RoguelikeRunApi.HasPlayerRun)
                    {
                        var run = RoguelikeRunApi.StartNewRun(7);
                        run.TryAttachItem(run.Pieces[0].Id, AttachmentId.FirstAidKit);
                        bool replace = Environment.GetEnvironmentVariable("PC3D_UI_CAPTURE_REPLACE") == "1";
                        if (replace)
                        {
                            run.TryAttachItem(run.Pieces[0].Id, AttachmentId.ArmorShell);
                            run.TryAttachItem(run.Pieces[0].Id, AttachmentId.SpringBoots);
                        }
                        run.TryAttachItem(run.Pieces[1].Id, AttachmentId.ArmorShell);
                        run.TryAttachItem(run.Pieces[2].Id, AttachmentId.SpringBoots);
                        RoguelikeRunApi.RequestBattle(1);
                        var binding = RoguelikeRunApi.BeginBattle(1, run.PieceCount, true, false);
                        RoguelikeRunApi.FinishBattle(binding, true, new bool[run.PieceCount]);
                        UnityEngine.Object.FindObjectOfType<CheckersBrawl.UI.LevelSelectController>().Refresh();
                        if (replace)
                        {
                            ClickTransform(GameObject.Find("LootFirstAidKit").transform);
                            ClickTransform(GameObject.Find("Piece" + run.Pieces[0].Id).transform);
                        }
                    }
                    string overlayName = SessionState.GetString(OverlayKey, "");
                    // 像素比例走查（真用户路径）：第 60 帧起每帧点一枚真按钮，走完才轮到下面的截图帧。
                    bool pixelWalkthrough = PixelScaleScript(overlayName, false).Length > 0;
                    if (pixelWalkthrough && EditorApplication.isPlaying && Time.frameCount >= 60)
                        StepPixelScaleScript(overlayName, restore: false);
                    if (EditorApplication.isPlaying && Time.frameCount >= 80
                        && sceneName == SceneNames.Battle && !SessionState.GetBool(SelectedKey, false))
                    {
                        // 走查用：把交互控制器切到「选中」态，让底部武器面板入画。
                        // 只调 BattleController.SelectCharacter 不够——它不发布 SelectionChanged，
                        // HUD 不会刷新。这里在编辑器里反射仿真交互选中域（_selected/_state），
                        // 再发同一条事件；只服务截图，不进玩法路径。
                        var controller = UnityEngine.Object.FindObjectOfType<CheckersBrawl.Battle.BattleController>();
                        var interaction = UnityEngine.Object.FindObjectOfType<CheckersBrawl.Battle.BattleInteractionController>();
                        if (controller != null && interaction != null)
                        {
                            foreach (var candidate in UnityEngine.Object.FindObjectsOfType<CheckersBrawl.Battle.CrewBase>(true))
                            {
                                if (!candidate.Alive || !controller.SelectCharacter(candidate))
                                    continue;

                                var type = interaction.GetType();
                                var selectedField = type.GetField("_selected",
                                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                                var stateField = type.GetField("_state",
                                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                                selectedField?.SetValue(interaction, candidate);
                                if (stateField != null)
                                {
                                    stateField.SetValue(interaction,
                                        System.Enum.Parse(stateField.FieldType, "SelectedIdle"));
                                }

                                CheckersBrawl.Core.EventBus.Publish(
                                    CheckersBrawl.Battle.BattleEvents.SelectionChanged,
                                    new CheckersBrawl.Battle.SelectionChangedPayload(candidate.CrewId, true));

                                SessionState.SetBool(SelectedKey, true);
                                Debug.Log("[UiPixelScreenCapture] Battle 选中单位 " + candidate.CrewId
                                    + "（队 " + candidate.TeamIndex + "，交互域已仿真）");
                                break;
                            }
                        }
                    }
                    if (!pixelWalkthrough && EditorApplication.isPlaying && Time.frameCount >= 60)
                    {
                        // 隐藏弹窗走查：直接激活（视觉验证不依赖控制器接线）。
                        // GameObject.Find 找不到未激活对象——含未激活全量搜名。
                        string target = OverlayTargetName(overlayName);
                        if (!string.IsNullOrEmpty(target))
                        {
                            // 设置 / 调试场景清单走**用户真路径**：点入口钮（控制器 Open* 里刷新状态、
                            // 重建清单行）——直接 SetActive 会让面板里是空清单 / 未选中态。
                            string openerName = OverlayOpenerName(overlayName);
                            Transform opener = openerName != null ? FindActive(openerName) : null;
                            if (opener != null)
                            {
                                var openerButton = opener.GetComponent<UnityEngine.UI.Button>();
                                if (openerButton != null)
                                    openerButton.onClick.Invoke();
                                Debug.Log("[UiPixelScreenCapture] 覆盖层 " + overlayName + "：opener=" + opener.name
                                    + " button=" + (openerButton != null)
                                    + " 面板已激活=" + IsActiveNamed(target)
                                    + " 选项块 active 数=" + CountActiveOptionSets());
                            }
                            else if (openerName != null)
                            {
                                Debug.LogWarning("[UiPixelScreenCapture] 覆盖层 " + overlayName + "：找不到入口钮 "
                                    + openerName + "，只能直接激活面板（控制器状态不会应用）。");
                            }
                            if (!IsActiveNamed(target))
                            {
                                Transform t = FindInactive(target);
                                if (t != null)
                                    t.gameObject.SetActive(true);
                            }
                        }
                    }
                    if (EditorApplication.isPlaying && Time.frameCount >= 60
                        && SessionState.GetString(OverlayKey, "").StartsWith("dbg-"))
                    {
                        // 调试面板走查（真用户路径）：点主菜单「调试场景」开启动器，
                        // 再点对应启动钮——面板全为运行时构建，这是唯一不用模拟指针的入口。
                        Transform showcase = FindActive("ShowcaseButton");
                        Transform launcher = null;
                        if (showcase != null)
                        {
                            var showButton = showcase.GetComponent<UnityEngine.UI.Button>();
                            if (showButton != null)
                                showButton.onClick.Invoke();
                            string open = DebugOpenButton(overlayName.Substring(4));
                            if (open != null)
                                launcher = FindActive(open);
                        if (launcher != null)
                        {
                            var openButton = launcher.GetComponent<UnityEngine.UI.Button>();
                            if (openButton != null)
                                openButton.onClick.Invoke();
                        }
                        }
                        Debug.Log("[UiPixelScreenCapture] 调试面板覆盖层：" + overlayName
                            + " showcase=" + (showcase != null)
                            + " launcher=" + (launcher != null ? launcher.name : "<null>"));
                    }
                    if (EditorApplication.isPlaying && Time.frameCount >= 70
                        && SessionState.GetString(OverlayKey, "") == "dbg-probe")
                    {
                        // 交互态探针（引擎事件注入）：悬停高亮 + 气泡（0.5s 协程）+ 滑条程序设值 + 菜单栏窗
                        TryHover(FindActive("check_启用音效"));   // 正样本：check_hot_face 应亮
                        TryHover(FindActive("Item0"));             // 负样本：list_item 无 mouse 层，不应亮
                        TryHover(FindActive("Btn_悬停看气泡 →"));  // 气泡样本：0.5s 后蓝底 tooltip 应弹出
                        Transform sliderT = FindActive("Slider");
                        var slider = sliderT != null ? sliderT.GetComponent<global::CheckersBrawl.UI.Stick.Controls.SketchSlider>() : null;
                        if (slider != null)
                            slider.Value = 35;                     // SketchSlider 整数取值
                        Transform menuLaunch = FindActive("Open_Aseprite 菜单栏");
                        var menuBtn = menuLaunch != null ? menuLaunch.GetComponent<UnityEngine.UI.Button>() : null;
                        if (menuBtn != null)
                            menuBtn.onClick.Invoke();
                    }
                    if (EditorApplication.isPlaying && Time.frameCount >= 80
                        && SessionState.GetString(OverlayKey, "") == "dbg-probe")
                    {
                        ClickTransform(FindActive("Menu_File"));       // 拍 File 下拉弹层
                        ClickTransform(FindActive("ComboButton"));     // 拍组合框弹层
                    }
                    // dbg-probe 推迟到 >125 帧：悬停气泡是 0.5s 协程（~30 帧），95 帧截会漏拍
                    int captureFrame = SessionState.GetString(OverlayKey, "") == "dbg-probe" ? 125 : 95;
                    // 像素比例走查：脚本走完后记下帧，再等 25 帧（开合动效落定）就截——倒计时卡只有
                    // 15 秒，低帧率下死等第 95 帧会错过它。
                    if (pixelWalkthrough && SessionState.GetInt(SettledFrameKey, -1) < 0
                        && ForwardScriptSettled(overlayName))
                        SessionState.SetInt(SettledFrameKey, Time.frameCount);
                    int settledAt = SessionState.GetInt(SettledFrameKey, -1);
                    bool frameReached = pixelWalkthrough
                        ? settledAt >= 0 && Time.frameCount - settledAt >= 25
                        : Time.frameCount > captureFrame;
                    if (EditorApplication.isPlaying && frameReached)
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(path));
                        // 调试面板树转储（dbg-* 时面板已建好——分帧构建是点击后下一帧才落）
                        if (SessionState.GetString(OverlayKey, "").StartsWith("dbg-"))
                        {
                            try { DumpTree(FindActive("AseDlg_new_sprite"), 0); }
                            catch (System.Exception e) { Debug.LogWarning("[UiPixelScreenCapture] 树转储失败：" + e.Message); }
                        }
                        // 截图同拍一份**实机文本度量**到命令桥结果文件（字体档/画布相位/渲染 shader）：
                        // 屏上"文字笔画时粗时细"的客观判据是「显示字号 ÷ 字体原生档 = 1」+
                        // 「画布空间相位 = 0」，这两项靠肉眼看不出来，落成数字才可复核。
                        try { FontProbeDumper.DumpSceneTexts(); FontProbeDumper.DumpSliders(); FontProbeDumper.DumpControlStates(); }
                        catch (Exception e) { Debug.LogError("[UiPixelScreenCapture] 文本度量转储失败：" + e.Message); }
                        if (Application.isBatchMode && sceneName == SceneNames.LevelSelect)
                            CaptureMenuCanvas(path);
                        else
                            ScreenCapture.CaptureScreenshot(path);
                        SessionState.SetInt(StateKey, 3);
                        SessionState.SetInt(WaitKey, 0);
                    }
                    break;
                case 3:
                    if (SessionState.GetInt(WaitKey, 0) <= 20)
                    {
                        SessionState.SetInt(WaitKey, SessionState.GetInt(WaitKey, 0) + 1);
                        break;
                    }

                    // 像素比例走查：截图落盘后按原路还原档位与设置槽，核对完才退 Play。
                    string finished = SessionState.GetString(OverlayKey, "");
                    if (!StepPixelScaleScript(finished, restore: true))
                        break;
                    VerifyPixelScaleRestored(finished);

                    Debug.Log("[UiPixelScreenCapture] 截图完成：" + path);
                    EditorApplication.isPlaying = false;
                    SessionState.SetInt(StateKey, 4);
                    SessionState.SetInt(WaitKey, 0);
                    break;
                case 4:
                    if (!EditorApplication.isPlaying && SessionState.GetInt(WaitKey, 0) > 5)
                    {
                        Debug.Log("[UiPixelScreenCapture] 流程结束：" + path
                            + "（存在=" + File.Exists(path) + "）");
                        if (SessionState.GetInt(DiceStage, 0) != 0)
                        {
                            SetDiceStep(DiceStep.Idle);
                            EditorSceneManager.OpenScene(SessionState.GetString(DiceScene, ""), OpenSceneMode.Single);
                        }
                        // 【四屏连采】队列还有下一场景就接着采（Start 会重置状态并重挂 update）。
                        string queue = SessionState.GetString(QueueKey, "");
                        int index = SessionState.GetInt(QueueIndexKey, 0);
                        var scenes = string.IsNullOrEmpty(queue) ? new string[0] : queue.Split('|');
                        int next = index + 1;
                        if (next < scenes.Length)
                        {
                            SessionState.SetInt(QueueIndexKey, next);
                            Start(scenes[next]);
                            return;
                        }
                        SessionState.SetBool(PendingKey, false);
                        EditorApplication.update -= CaptureStep;
                        // 自动退出（CaptureDebugPanels 的 -executeMethod 场景没有人工关窗机会）
                        if (SessionState.GetBool(AutoQuitKey, false))
                        {
                            SessionState.SetBool(AutoQuitKey, false);
                            EditorApplication.Exit(0);
                        }
                    }
                    else if (!EditorApplication.isPlaying)
                    {
                        SessionState.SetInt(WaitKey, SessionState.GetInt(WaitKey, 0) + 1);
                    }
                    break;
            }
        }
    }
}
