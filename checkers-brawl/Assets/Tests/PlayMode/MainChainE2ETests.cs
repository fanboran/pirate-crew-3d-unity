using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using CheckersBrawl.Battle;
using CheckersBrawl.Battle.Levels;
using CheckersBrawl.Roguelike;
using CheckersBrawl.UI;
using UnityEngine.EventSystems;
using CheckersBrawl.Campaign;
using CheckersBrawl.CrewManagement;
using CheckersBrawl.Core;
using CheckersBrawl.Data;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using CheckersBrawl.Data.Levels;
using static CheckersBrawl.Tests.DemoCapture;

namespace CheckersBrawl.Tests
{
    /// <summary>
    /// 主链路 PlayMode E2E：进战斗 → 打完一局 → 结算 → 进度落盘断言。
    ///
    /// 【实际接通的链（逐段读运行时代码核实，出处见各步注释）】
    ///   Bootstrapper（组合根，Start 自动进主菜单）
    ///   → MainMenu（战斗钮 = 发布 SceneEvents.ChangeScene 进选关页，MainMenuController.OnBattleClicked）
    ///   → LevelSelect（行点击 = PendingLevel.SetPending + ChangeScene(Battle)，
    ///     LevelSelectController.OnLevelClicked）
    ///   → Battle（BattleController.Awake → LevelSourceResolver.Resolve：
    ///     待战关卡 ② 优先命中；无待战内容时 ③ 回落第 1 关，进战斗不强制要求 pending）
    ///   → 杀光蓝队（SubtractHealth 杀队原语）→ BattleController.Update → CheckMatchOver
    ///   → EventBus.MatchFinished → CampaignApi.OnMatchFinished（TrySettle → 发奖励 → SaveProgress）
    ///   → SaveManager.SaveToSlot(1)（CampaignApi.ProgressSlot）。
    ///
    /// 【占位冻结】星级/战役结算尚未设计，结算链休眠
    ///   （结算归属无数据来源，见 CampaignApi 头注与
    ///   docs/项目/待办/地图重做.md）——星记录落盘链待跨关卡玩法设计后解冻。
    ///   因此本类两档覆盖：
    ///     · <see cref="MainMenu_LevelSelect_ShowcaseBattle_MatchFinishes"/> —— 全程真实链，
    ///       打到「样板关 MatchFinished」这个当前可达的最深点，并钉住「样板关不结算、
    ///       不落进度」的既有口径（CampaignApi.OnMatchFinished 无待结算世界图即返回）；
    ///     · <see cref="BattleSettlement_WritesProgressSlot"/> —— 结算落盘链，用公共 API
    ///       CampaignApi.Manager.SelectMap 桥接①，真实跑 TrySettle → SaveProgress，
    ///       断言槽位文件出现与结算结果；星记录落盘（断点②）待世界图重做后补全链断言。
    ///
    /// 【存档隔离（硬约束：绝不污染真实玩家档）】
    ///   SaveManager.SaveRootPath 是公开可注入的存档根（该属性注释明说"测试或特殊平台可注入
    ///   覆盖"，落法①优于备份/恢复 persistentDataPath 文件），Setup 换进进程临时目录、
    ///   TearDown 还原并删除临时目录——全部读写不触碰 Application.persistentDataPath/saves。
    ///   主菜单 Awake 里的 CampaignApi.LoadProgress 也因此只读临时根（空档），不读真实档。
    /// </summary>
    public class MainChainE2ETests
    {
        /// <summary>桥接用的世界图归属 id（只作结算归属键；不要求在目录里，见类头断点②）。</summary>
        const string BridgedMapId = "e2e_bridged_map";

        /// <summary>Setup 换入的临时存档根（进程临时目录，TearDown 删除）。</summary>
        string _tempSaveRoot;

        /// <summary>注入前的原存档根（TearDown 还原，保证后续用例/会话不受污染）。</summary>
        string _originalSaveRoot;

        /// <summary>本测试自己订阅 MatchFinished 记下的载荷（null = 尚未发生）。</summary>
        MatchFinishedPayload? _finishedPayload;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            // 无头相机噪声豁免（见 HeadlessFrustumNoise 注释）：本类全链路会装载 Battle 场景，
            // 像素 rig 在 -nographics 下逐帧刷 frustum 错误，不豁免则整套判死。
            HeadlessFrustumNoise.Suppress();

            // 每条用例从入口场景重开一局（Single 加载 = 场景复位；服务宿主 DontDestroyOnLoad
            // 跨场景存活，Bootstrapper.EnsureInstalled 幂等不会重复建）。装载走「先清残留实例」
            // 的封装——直接 LoadSceneAsync 会撞上 Bootstrapper 的重复实例自毁守卫，自动转场哑火
            //（同会话内已有别的用例装载过 Bootstrapper 时，见 SceneFlowTests.LoadBootstrapperFresh）。
            yield return SceneFlowTests.LoadBootstrapperFresh();
            yield return SceneFlowTests.WaitForService<SceneLoader>();
            yield return SceneFlowTests.WaitForService<SaveManager>();

            // ---- 存档隔离：换临时存档根（先取原值供 TearDown 还原）----
            _originalSaveRoot = SaveManager.Instance.SaveRootPath;
#if UNITY_EDITOR
            if (Application.isBatchMode && Array.Exists(Environment.GetCommandLineArgs(),
                    arg => string.Equals(arg, "-runTests", StringComparison.OrdinalIgnoreCase)))
                StringAssert.StartsWith(Path.GetFullPath(Path.GetTempPath()), Path.GetFullPath(_originalSaveRoot),
                    "启动期必须已在临时目录，不能等到选关后才切走默认存档");
#endif
            RoguelikeRunApi.Reset();
            _tempSaveRoot = Path.Combine(Path.GetTempPath(), "pc3d-e2e-" + Guid.NewGuid().ToString("N"));
            SaveManager.Instance.SaveRootPath = _tempSaveRoot;

            // ---- 静态域复位（公开 API，各自注释定位均为"测试 / 重开档用"）----
            CampaignApi.Reset();             // 退订结算链 + 清结算结果/归属/红队阵亡计数
            CrewManagementApi.Reset();       // 清真实档读进来的名册/经验内存态
            CheckersBrawl.Battle.Levels.PendingLevel.ClearPending();
            CampaignApi.EnsureBootstrapped(); // Reset 退订了 BattleStarted/CrewDied/MatchFinished，重订
            _finishedPayload = null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            EventBus.Unsubscribe(BattleEvents.MatchFinished, OnMatchFinished);

            // 还原真实存档根 + 删临时目录（全部读写只发生在临时根里）
            if (SaveManager.Instance != null)
                SaveManager.Instance.SaveRootPath = _originalSaveRoot;
            if (!string.IsNullOrEmpty(_tempSaveRoot) && Directory.Exists(_tempSaveRoot))
            {
                try
                {
                    Directory.Delete(_tempSaveRoot, true);
                }
                catch (IOException)
                {
                    // 文件被短暂占用时留给系统临时目录自清；不因清理失败判用例失败
                }
            }

            _tempSaveRoot = null;
            _finishedPayload = null;
            yield return null;
        }

        // ------------------------------------------------------------------
        // 用例 1：全 UI 链到样板关打完（当前可达的最深真实点）
        // ------------------------------------------------------------------

        [UnityTest]
        public IEnumerator MainMenu_LevelSelect_ShowcaseBattle_MatchFinishes()
        {
            EventBus.Subscribe(BattleEvents.MatchFinished, OnMatchFinished);

            // Bootstrapper.Start 自动进主菜单
            yield return SceneFlowTests.WaitForScene(SceneNames.MainMenu);
            yield return SceneFlowTests.WaitForTransitionEnd();

            // 主菜单战斗钮的同一条频道（OnBattleClicked 的域调用，遵循"不模拟点击"纪律）
            EventBus.Publish(SceneEvents.ChangeScene, SceneNames.LevelSelect);
            yield return SceneFlowTests.WaitForScene(SceneNames.LevelSelect);
            yield return SceneFlowTests.WaitForTransitionEnd();

            // 选关页必有可出战内容（数据驱动，不写死张数）
            Assert.Greater(LevelAssetLibrary.Levels.Count, 0, "选关页应至少有一张样板关");

            // 选关页行点击的同一动作链（OnLevelClicked 的域调用，不模拟点击）
            int levelNumber = LevelAssetLibrary.Levels[0].levelNumber;
            Assert.IsTrue(CheckersBrawl.Battle.Levels.PendingLevel.SetPending(levelNumber), "关卡应能设定为待战");
            EventBus.Publish(SceneEvents.ChangeScene, SceneNames.Battle);

            yield return SceneFlowTests.WaitForScene(SceneNames.Battle);
            yield return SceneFlowTests.WaitForTransitionEnd();

            BattleController controller = UnityEngine.Object.FindObjectOfType<BattleController>();
            Assert.IsNotNull(controller, "Battle 场景应有 BattleController");
            var turnManager = UnityEngine.Object.FindObjectOfType<TurnManager>();
            Assert.IsNotNull(turnManager, "Battle 场景应有 TurnManager");
            Assert.IsTrue(turnManager.Started, "TurnManager 应已开始第一回合");

            // 本局内容路由：选关页点选的样板关（LevelSourceResolver ② 优先级），不是世界图
            Assert.AreEqual(levelNumber, controller.LevelNumber, "应加载点选的那一关");

            yield return KillTeamOne(controller);

            // BattleController.Update → CheckMatchOver → MatchFinished
            //（CampaignApi 的监听先于本测试执行——订阅顺序即投递顺序）
            yield return WaitForTrue(() => _finishedPayload != null, "等待 MatchFinished 超时");
            Assert.AreEqual(CampaignManager.PlayerWinOutcome, _finishedPayload.Value.Outcome,
                "杀光 AI 队应判玩家胜（TurnRules.ComputeOutcome，Team0Win = 0）");

            // 样板关不结算、不落进度：BattleStarted 时无待战世界图（TryGetPending 被样板待战挡住），
            // MatchFinished 时 CampaignApi.OnMatchFinished 直接返回——这是设计口径，钉住它
            Assert.IsNull(CampaignApi.LastSettlement, "样板关没有待结算世界图，不应产生结算");
            Assert.IsFalse(SaveManager.Instance.SlotExists(CampaignApi.ProgressSlot), "样板关不应写进度槽");
        }

        // ------------------------------------------------------------------
        // 闯关：跨场景保留编成和战利品
        // ------------------------------------------------------------------

        static PointerEventData FormationPointer(int id)
        {
            var target = GameObject.Find("Piece" + id);
            Assert.NotNull(target);
            var center = RectTransformUtility.WorldToScreenPoint(null, target.transform.position);
            var pointer = new PointerEventData(EventSystem.current)
            {
                position = center, pressPosition = center, eligibleForClick = true
            };
            var hits = new System.Collections.Generic.List<RaycastResult>();
            EventSystem.current.RaycastAll(pointer, hits);
            Assert.IsNotEmpty(hits);
            Assert.AreSame(target, hits[0].gameObject, "棋子中心应能直接命中");
            pointer.pointerPressRaycast = hits[0];
            return pointer;
        }

        static void ClickPiece(int id)
        {
            var pointer = FormationPointer(id);
            Assert.IsTrue(ExecuteEvents.Execute(pointer.pointerPressRaycast.gameObject, pointer,
                ExecuteEvents.pointerClickHandler));
        }

        [UnityTest]
        public IEnumerator SevenFreeRows_FourNewMapsStartWithFourCrewsPerTeam()
        {
            yield return SceneFlowTests.WaitForScene(SceneNames.MainMenu);
            yield return SceneFlowTests.WaitForTransitionEnd();
            yield return Observe("01-menu");
            var menu = UnityEngine.Object.FindObjectOfType<MainMenuController>();
            var start = typeof(MainMenuController).GetField("battleButton",
                BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(menu) as Component;
            Assert.NotNull(start, "主菜单战斗入口");
            Assert.IsTrue(ExecuteEvents.Execute(start.gameObject, new PointerEventData(EventSystem.current),
                ExecuteEvents.pointerClickHandler));

            var arenaIds = string.IsNullOrEmpty(EvidenceDir) ? new[] { 6, 8, 9, 11 }
                : new[] { 6, 8, 9, 7, 5, 11 };
            foreach (int id in arenaIds)
            {
                yield return SceneFlowTests.WaitForScene(SceneNames.LevelSelect);
                yield return SceneFlowTests.WaitForTransitionEnd();
                var rows = UnityEngine.Object.FindObjectsOfType<RectTransform>()
                    .Where(x => x.name.StartsWith("FreeBattle", StringComparison.Ordinal))
                    .OrderBy(x => x.GetSiblingIndex()).Select(x => x.name).ToArray();
                CollectionAssert.AreEqual(new[] { "FreeBattle1", "FreeBattle5", "FreeBattle6",
                    "FreeBattle7", "FreeBattle8", "FreeBattle9", "FreeBattle11" }, rows);
                if (id == 6) yield return Observe("02-hall");
                ClickRewardRow("FreeBattle" + id);
                yield return SceneFlowTests.WaitForScene(SceneNames.Battle);
                yield return SceneFlowTests.WaitForTransitionEnd();
                var battle = UnityEngine.Object.FindObjectOfType<BattleController>();
                var art = UnityEngine.Object.FindObjectOfType<RuntimeSceneArt>();
                Assert.NotNull(battle);
                Assert.NotNull(art);
                yield return WaitForTrue(() => battle.Plan != null &&
                    art.LastLevelNumber > 0 && battle.AllCrews.Count >= 8, "地图未装好：" + id);
                Assert.AreEqual(id, battle.LevelNumber);
                Assert.AreEqual(id, art.LastLevelNumber);
                Assert.AreEqual(8, battle.AllCrews.Count);
                for (int faction = 0; faction <= 1; faction++)
                    Assert.AreEqual(4, battle.AllCrews.Count(c => c != null && c.TeamIndex == faction));
                Debug.Log($"[DEMO7] native menu/Battle/SceneKit {id} with 4+4 crews");
                if (!string.IsNullOrEmpty(EvidenceDir))
                {
                    var input = UnityEngine.Object.FindObjectOfType<BattleInteractionController>();
                    yield return WaitForTrue(() => !battle.IsAnythingActive(), "开局未停稳：" + id);
                    Assert.IsTrue(input.SelectUnit(battle.GetTeam(0).Characters.First(c => c.Alive)));
                    yield return Observe("03-free-" + id);
                    if (id == 8)
                    {
                        BattleApi.SelectThrowSelf();
                        yield return Observe("03-aim-" + id);
                        BattleApi.CancelOperation();
                    }
                }
                if (id != 11) EventBus.Publish(SceneEvents.ChangeScene, SceneNames.LevelSelect);
            }
        }

        static void ClickRewardRow(string name)
        {
            var row = GameObject.Find(name);
            Assert.NotNull(row, name);
            Assert.IsTrue(ExecuteEvents.Execute(row, new PointerEventData(EventSystem.current),
                ExecuteEvents.pointerClickHandler));
        }

        [UnityTest]
        public IEnumerator FullPiece_CancelThenReplaceReward()
        {
            yield return SceneFlowTests.WaitForScene(SceneNames.MainMenu);
            yield return SceneFlowTests.WaitForTransitionEnd();
            EventBus.Publish(SceneEvents.ChangeScene, SceneNames.LevelSelect);
            yield return SceneFlowTests.WaitForScene(SceneNames.LevelSelect);
            yield return SceneFlowTests.WaitForTransitionEnd();
            var run = RoguelikeRunApi.StartNewRun(7);
            try
            {
                int id = run.Pieces[0].Id;
                var original = new[] { AttachmentId.ArmorShell, AttachmentId.SpringBoots, AttachmentId.ArmorShell };
                foreach (var item in original) Assert.IsTrue(run.TryAttachItem(id, item));
                Assert.IsTrue(RoguelikeRunApi.RequestBattle(1));
                var binding = RoguelikeRunApi.BeginBattle(1, run.PieceCount, true, false);
                Assert.IsTrue(RoguelikeRunApi.FinishBattle(binding, true, new bool[run.PieceCount]));
                var screen = UnityEngine.Object.FindObjectOfType<LevelSelectController>();
                screen.Refresh();
                yield return null;
                ClickRewardRow("LootFirstAidKit");
                yield return null;
                ClickPiece(id);
                yield return null;
                Assert.NotNull(GameObject.Find("ReplaceArmorShell"));
                Assert.IsNull(GameObject.Find("ReplaceFirstAidKit"));
                Assert.IsTrue(screen.HandleEscape());
                yield return null;
                Assert.IsTrue(run.HasPendingLoot);
                CollectionAssert.AreEqual(original, run.Pieces[0].Attachments);
                ClickPiece(id);
                yield return null;
                ClickRewardRow("CancelReplacement");
                yield return null;
                Assert.IsTrue(run.HasPendingLoot);
                ClickPiece(id);
                yield return null;
                ClickRewardRow("ReplaceArmorShell");
                Assert.IsFalse(run.HasPendingLoot);
                Assert.IsTrue(run.HasPendingRoute);
                CollectionAssert.AreEqual(new[] { AttachmentId.FirstAidKit, AttachmentId.SpringBoots,
                    AttachmentId.ArmorShell }, run.Pieces[0].Attachments);
            }
            finally
            {
                RoguelikeRunApi.Reset();
            }
        }

        static IEnumerator VerifySpringBoots(BattleController battle, CrewBase actor, CrewBase teammate)
        {
            var interaction = UnityEngine.Object.FindObjectOfType<BattleInteractionController>();
            Assert.NotNull(interaction);
            var previousMode = AimSettings.Mode;
            try
            {
                AimSettings.SetCached(AimMode.Point);
                yield return WaitForTrue(() => !battle.IsAnythingActive(), "开局未停稳");
                Assert.IsTrue(interaction.SelectUnit(actor));
                for (int jump = 0; jump < 2; jump++)
                {
                    Assert.IsTrue(BattleApi.Selection.Unit.CanThrow);
                    BattleApi.SelectThrowSelf();
                    Assert.IsTrue(BattleApi.Selection.IsOperationActive);
                    // 低于脚底的竖直目标触发最小起跳速度，第五个物理步恰好到达最高点。
                    var target = actor.transform.position + Vector3.down;
                    interaction.ReviewPointAimWorldTarget = target;
                    yield return WaitForTrue(() => interaction.AimTarget == target, "跳跃落点未更新");
                    var predicted = interaction.AimImpactHit;
                    Assert.AreEqual(BallisticHitKind.Floor, predicted.Kind);
                    Assert.AreEqual(9 * LevelGeometry.FrameSeconds, interaction.AimFlightSeconds, 0.001f);
                    BattleApi.ConfirmOperation();
                    Assert.IsTrue(actor.IsJumping);
                    Assert.AreEqual(JumpRules.MinDownwardJumpUpVelocity, actor.CurrentVelocity.y, 0.001f);
                    BattleApi.SelectThrowSelf();
                    Assert.IsFalse(BattleApi.Selection.IsOperationActive);
                    int steps = Mathf.RoundToInt(actor.CurrentVelocity.y /
                        (-StandardThrowRules.LaunchGravityY * Time.fixedDeltaTime));
                    for (int i = 0; i < steps; i++) yield return new WaitForFixedUpdate();
                    Assert.IsFalse(actor.IsGrounded);
                    Assert.AreEqual(0f, actor.CurrentVelocity.y, 0.01f);
                    Assert.IsTrue(battle.IsAnythingActive(), "最高点不能提前结束行动");
                    float deadline = Time.realtimeSinceStartup + 5f;
                    while (!BattleApi.Selection.IsSelectedIdle)
                    {
                        if (!actor.Alive || battle.CurrentTeam != battle.GetTeam(0)
                            || interaction.SelectedCharacter != actor || Time.realtimeSinceStartup > deadline)
                            Assert.Fail($"第 {jump + 1} 跳未恢复操作，交互 {interaction.State}，队伍 {battle.CurrentTeam?.Number}，"
                                + $"生命 {actor.Health}，坐标 {actor.transform.position}，速度 {actor.CurrentVelocity}，"
                                + $"接地 {actor.IsGrounded}，动作 {actor.CurrentAction}，场上活动 {battle.IsAnythingActive()}");
                        yield return null;
                    }
                    Assert.IsTrue(actor.IsGrounded);
                    Assert.Less(Vector3.Distance(predicted.Point, actor.PhysicsCenter), 0.001f,
                        "跳跃预览中心与实际落地中心不一致");
                    Assert.IsFalse(actor.IsJumping);
                    Assert.AreEqual(actor.CrewId, BattleApi.Selection.Unit.CrewId);
                    Assert.IsFalse(interaction.SelectUnit(teammate), "起跳后本回合应锁定行动者");
                }
                Assert.IsFalse(BattleApi.Selection.Unit.CanThrow);
                BattleApi.SelectThrowSelf();
                Assert.IsFalse(BattleApi.Selection.IsOperationActive);
                Assert.IsTrue(actor.CurrentAction.CanShoot);
            }
            finally
            {
                if (interaction != null) interaction.ReviewPointAimWorldTarget = null;
                AimSettings.SetCached(previousMode);
            }
        }

        [UnityTest]
        public IEnumerator MainMenu_AcceptsQuitCancellationAndWarnsOnlyWhileRunIsLive()
        {
            yield return SceneFlowTests.WaitForScene(SceneNames.MainMenu);
            yield return SceneFlowTests.WaitForTransitionEnd();
            var menu = UnityEngine.Object.FindObjectOfType<MainMenuController>();
            GameObject Control(string field)
            {
                var value = typeof(MainMenuController).GetField(field,
                    BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(menu);
                return value as GameObject ?? ((Component)value).gameObject;
            }
            void Click(string name)
            {
                Assert.IsTrue(ExecuteEvents.Execute(Control(name),
                    new PointerEventData(EventSystem.current) { eligibleForClick = true },
                    ExecuteEvents.pointerClickHandler));
            }
            var dialog = Control("quitConfirmPanel");
            try
            {
                RoguelikeRunApi.Reset();
                foreach (bool active in new[]{false, true})
                {
                    var run = active ? RoguelikeRunApi.StartNewRun(735, PendingLevel.RunMaps()) : null;
                    Click("quitButton");
                    yield return WaitForTrue(() => dialog.activeInHierarchy, "退出确认未打开");
                    yield return null;
                    var label = dialog.GetComponentsInChildren<TMPro.TMP_Text>().Single(x => x.name == "Message");
                    label.ForceMeshUpdate();
                    Assert.AreEqual(active ? UiStrings.MainQuitRun : UiStrings.MainQuitConfirm, label.text);
                    Assert.IsFalse(label.isTextOverflowing, "退出后果显示不全");
                    if (active) yield return Observe("41-quit-warning");
                    Click("quitConfirmCancelButton");
                    yield return WaitForTrue(() => !dialog.activeInHierarchy, "取消后对话框未关闭");
                    Assert.AreEqual(active, RoguelikeRunApi.HasPlayerRun);
                    if (active) Assert.AreSame(run, RoguelikeRunApi.Run);
                }
            }
            finally { RoguelikeRunApi.Reset(); }
        }

        // FieldStrip 把卡片重挂到独立 Canvas，不保证在持有控件引用的组件下。
        static TMPro.TMP_Text BoundHudText(string field)
        {
            var hud = UnityEngine.Object.FindObjectOfType<BattleHud>();
            var label = typeof(BattleHud).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)
                ?.GetValue(hud) as TMPro.TMP_Text;
            Assert.IsNotNull(label, field + " 必须绑定实际 TMP 文本");
            return label;
        }

        /// <summary>只验收据显示。直接提供三件同名物品，不注入领取、扣费或战果。</summary>
        [UnityTest]
        public IEnumerator AdventureSupply_ReadoutShowsBattleLifetimeAndKeepsRepeatedItemCount()
        {
            yield return SceneFlowTests.WaitForScene(SceneNames.MainMenu);
            yield return SceneFlowTests.WaitForTransitionEnd();
            var run = RoguelikeRunApi.StartNewRun(7, PendingLevel.RunMaps());
            try
            {
                Assert.IsTrue(PendingLevel.TryEnterRunBattle(run.CurrentMapNumber));
                yield return SceneFlowTests.WaitForScene(SceneNames.Battle);
                yield return SceneFlowTests.WaitForTransitionEnd();
                var battle = UnityEngine.Object.FindObjectOfType<BattleController>();
                yield return WaitForTrue(() => !battle.IsAnythingActive(), "补给收据测试首局未站稳");
                Assert.IsTrue(BattleApi.IsPlayerRunBattle);
                var hud = UnityEngine.Object.FindObjectOfType<BattleHud>();
                var receiver = BattleApi.Team(0).UnitAt(0);
                const WeaponId id = WeaponId.WoodenCrate;
                var inventory = battle.GetTeam(0).Characters[0].Inventory;
                int before = inventory.CountUses(id);
                var reveal = typeof(BattleHud).GetMethod("RevealSupply", BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.IsNotNull(reveal);
                reveal.Invoke(hud, new object[] { receiver, new[] { id, id, id } });
                var order = GameObject.Find("ShowPosition")?.GetComponent<TMPro.TMP_Text>();
                var item = GameObject.Find("RealItemName")?.GetComponent<TMPro.TMP_Text>();
                Assert.IsNotNull(order);
                Assert.IsNotNull(item);
                foreach (string expected in new[] { "仅本场 1/3", "仅本场 2/3 ×2", "仅本场 3/3 ×3" })
                {
                    yield return WaitForTrue(() => order != null && order.gameObject.activeInHierarchy &&
                        order.text == expected && order.GetComponentInParent<CanvasGroup>().alpha > .85f,
                        "没看见完整的补给收据：" + expected);
                    Assert.AreEqual(UiTextRules.WeaponName(id), item.text);
                    foreach (var label in new[] { item, order })
                    {
                        label.ForceMeshUpdate();
                        Assert.Greater(label.textInfo.characterCount, 0);
                        Assert.LessOrEqual(label.preferredWidth, label.rectTransform.rect.width + .5f, label.text);
                        Assert.LessOrEqual(label.preferredHeight, label.rectTransform.rect.height + .5f, label.text);
                    }
                    Assert.AreEqual(before, inventory.CountUses(id), "头顶动画不应负责发放物品");
                }
            }
            finally { RoguelikeRunApi.Reset(); }
        }

        /// <summary>受控 UI 用例：先构造只够复活一人的队伍，不能作为自然胜场记录。</summary>
        [UnityTest]
        public IEnumerator ScarceRevives_DisplayFormationOrderKitAndPermanentLossWithStableIds()
        {
            EventBus.Subscribe(BattleEvents.MatchFinished, OnMatchFinished);
            yield return SceneFlowTests.WaitForScene(SceneNames.MainMenu);
            yield return SceneFlowTests.WaitForTransitionEnd();
            var run = RoguelikeRunApi.StartNewRun(7, PendingLevel.RunMaps());
            try
            {
                // 仅准备稀缺额度；进入本局后所有阵亡、救援和名单变化均交给正式结算。
                int cost = run.ReviveQuota - 1;
                while (cost > 0)
                {
                    int amount = Math.Min(run.PieceCount - 1, cost);
                    run.ResolveVictory(run.Pieces.Take(amount).Select(p => p.Id).ToArray());
                    run.ClearPendingLoot();
                    cost -= amount;
                }
                Assert.AreEqual(1, run.ReviveQuota);
                EventBus.Publish(SceneEvents.ChangeScene, SceneNames.LevelSelect);
                yield return SceneFlowTests.WaitForScene(SceneNames.LevelSelect);
                yield return SceneFlowTests.WaitForTransitionEnd();
                int first = run.Pieces[3].Id, kit = run.Pieces[1].Id, loss = run.Pieces[2].Id;
                ClickPiece(first);
                ClickPiece(run.Pieces[0].Id);
                Assert.AreEqual(first, run.Pieces[0].Id);
                Assert.IsTrue(run.TryAttachItem(kit, AttachmentId.FirstAidKit));
                var scene = UnityEngine.Object.FindObjectOfType<LevelSelectController>();
                scene.Refresh();
                yield return null;
                var hint = typeof(LevelSelectController).GetField("fixedArenaHintText",
                    BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(scene) as TMPro.TMP_Text;
                Assert.IsNotNull(hint);
                StringAssert.Contains("从左到右", hint.text);
                StringAssert.Contains("永久减员", hint.text);
                hint.ForceMeshUpdate();
                Assert.IsTrue(hint.gameObject.activeInHierarchy);
                yield return Observe("44-low-quota");
                hint.ForceMeshUpdate();
                Assert.IsFalse(hint.isTextOverflowing, $"救援优先次序被裁切：{hint.text} / {hint.rectTransform.rect.size} / {hint.preferredWidth}×{hint.preferredHeight} 字号{hint.fontSize}");
                ClickRewardRow("EnterRunBattle");
                yield return SceneFlowTests.WaitForScene(SceneNames.Battle);
                yield return SceneFlowTests.WaitForTransitionEnd();
                var battle = UnityEngine.Object.FindObjectOfType<BattleController>();
                yield return WaitForTrue(() => !battle.IsAnythingActive(), "入局未稳定");
                Assert.IsTrue(battle.IsPlayerRunBattle);
                // 故意反序倒下：场上最先倒下的排第三位，不能抢到唯一的额度。
                for (int slot = 2; slot >= 0; slot--)
                {
                    var unit = battle.GetTeam(0).Characters[slot];
                    unit.SubtractHealth(unit.Health);
                }
                yield return KillTeamOne(battle);
                yield return WaitForTrue(() => _finishedPayload != null, "受控场未结算");
                var result = RoguelikeRunApi.LastBattle;
                CollectionAssert.AreEqual(new[] { first, kit }, result.RevivedPieceIds);
                CollectionAssert.AreEqual(new[] { kit }, result.FirstAidKitUsedPieceIds);
                CollectionAssert.AreEqual(new[] { loss }, result.PermanentDeathPieceIds);
                Assert.AreEqual(0, result.ReviveQuotaAfter);
                var lines = BoundHudText("settlementLinesText");
                yield return WaitForTrue(() => lines.gameObject.activeInHierarchy, "人员收支未展示");
                lines.ForceMeshUpdate();
                StringAssert.Contains($"复活 {first} 号", lines.text);
                StringAssert.Contains($"急救 {kit} 号", lines.text);
                StringAssert.Contains($"永久减员 {loss} 号", lines.text);
                yield return Observe("45-loss-order");
                lines.ForceMeshUpdate();
                Assert.IsFalse(lines.isTextOverflowing, $"三类人员变化未完整显示：{lines.text} / {lines.rectTransform.rect.size} / {lines.preferredWidth}×{lines.preferredHeight}");
            }
            finally { RoguelikeRunApi.Reset(); PendingLevel.ClearPending(); }
        }

        [UnityTest]
        public IEnumerator RunBattle_ReturnToSelectionAndCarryFirstAidIntoSecondBattle()
        {
            EventBus.Subscribe(BattleEvents.MatchFinished, OnMatchFinished);
            yield return SceneFlowTests.WaitForScene(SceneNames.MainMenu);
            yield return SceneFlowTests.WaitForTransitionEnd();
            EventBus.Publish(SceneEvents.ChangeScene, SceneNames.LevelSelect);
            yield return SceneFlowTests.WaitForScene(SceneNames.LevelSelect);
            yield return SceneFlowTests.WaitForTransitionEnd();

            var run = RoguelikeRunApi.StartNewRun(7, PendingLevel.RunMaps());
            try
            {
                yield return Observe("04-ready");
                int thirdId = run.Pieces[2].Id;
                ClickPiece(thirdId);
                ClickPiece(run.Pieces[3].Id);
                Assert.AreEqual(thirdId, run.Pieces[3].Id);
                int level = run.CurrentMapNumber;
                Assert.Greater(level, 0);
                Assert.IsTrue(PendingLevel.TryEnterRunBattle(level));
                yield return SceneFlowTests.WaitForScene(SceneNames.Battle);
                yield return SceneFlowTests.WaitForTransitionEnd();
                var battle = UnityEngine.Object.FindObjectOfType<BattleController>();
                Assert.IsTrue(battle.IsPlayerRunBattle);
                Assert.AreEqual(run.PieceCount, battle.GetTeam(0).Characters.Count);
                yield return WaitForTrue(() => !battle.IsAnythingActive(), "首战未停稳");
                Assert.IsTrue(battle.AllCrews.All(c => c != null && c.Alive && !c.Drowned),
                    "首战开场未输入，队员意外死亡");
                var selector = UnityEngine.Object.FindObjectOfType<BattleInteractionController>();
                Assert.IsTrue(selector.SelectUnit(battle.GetTeam(0).Characters[3]));
                yield return null;
                Assert.AreEqual(thirdId, BattleApi.RunPieceId(BattleApi.Selection.Unit));
                var nameplate = BoundHudText("unitNameText");
                Assert.IsTrue(nameplate.gameObject.activeInHierarchy);
                Assert.AreEqual(UiTextRules.CrewUnitLabel(0, thirdId), nameplate.text, "编队换位后不能按席号重命名");
                nameplate.ForceMeshUpdate();
                yield return Observe("42-formation-identity");
                nameplate.ForceMeshUpdate();
                Assert.IsFalse(nameplate.isTextOverflowing, $"稳定棋号未完整显示：{nameplate.text} / {nameplate.rectTransform.rect.size} / {nameplate.preferredWidth}×{nameplate.preferredHeight}");
                if (!string.IsNullOrEmpty(EvidenceDir))
                {
                    var input = UnityEngine.Object.FindObjectOfType<BattleInteractionController>();
                    Debug.Log("[DEMO] opening=" + level + " alive=" +
                        string.Join(",", battle.AllCrews.Select(c => c.CrewId + ":" + c.Alive)));
                    Assert.IsTrue(input.SelectUnit(battle.GetTeam(0).Characters.First(c => c.Alive)));
                    yield return Observe("05-first-battle");
                }
                yield return KillTeamOne(battle);
                yield return WaitForTrue(() => _finishedPayload != null, "第一场未结算");
                if (!string.IsNullOrEmpty(EvidenceDir))
                    yield return new WaitForSeconds(1.2f);
                yield return Observe("06-aftermath");
                Assert.IsTrue(run.HasPendingLoot);
                EventBus.Publish(SceneEvents.GoBack);
                yield return SceneFlowTests.WaitForScene(SceneNames.LevelSelect);
                yield return SceneFlowTests.WaitForTransitionEnd();

                yield return Observe("07-reward");
                int protectedId = run.Pieces[0].Id;
                ClickPiece(protectedId);
                Assert.IsTrue(run.HasPendingLoot);
                ClickRewardRow("LootFirstAidKit");
                yield return null;
                ClickPiece(protectedId);
                Assert.IsFalse(run.HasPendingLoot);
                CollectionAssert.Contains(run.GetAttachmentsAtSlot(0), AttachmentId.FirstAidKit);
                RouteDoor next = run.RouteDoors[0];
                Assert.AreNotEqual(level, next.MapNumber);
                Assert.AreNotEqual(next.MapNumber, run.RouteDoors[1].MapNumber);
                yield return null;
                yield return Observe("08-route");
                ClickRewardRow("Route" + next.MapNumber);
                Assert.AreEqual(next.MapNumber, run.CurrentMapNumber);
                Assert.AreEqual(2, run.CurrentLevel);
                UnityEngine.Object.FindObjectOfType<LevelSelectController>().Refresh();
                yield return null;
                Canvas.ForceUpdateCanvases();
                var drag = FormationPointer(protectedId);
                var source = drag.pointerPressRaycast.gameObject;
                var destination = FormationPointer(run.Pieces[1].Id).position;
                ExecuteEvents.Execute(source, drag, ExecuteEvents.beginDragHandler);
                drag.position = destination;
                ExecuteEvents.Execute(source, drag, ExecuteEvents.dragHandler);
                ExecuteEvents.Execute(source, drag, ExecuteEvents.endDragHandler);
                Assert.IsFalse(drag.eligibleForClick);
                Assert.AreEqual(protectedId, run.Pieces[1].Id);
                Assert.IsTrue(run.TryAttachItem(run.Pieces[0].Id, AttachmentId.ArmorShell));
                Assert.IsTrue(run.TryAttachItem(run.Pieces[0].Id, AttachmentId.SpringBoots));
                _finishedPayload = null;
                Assert.IsFalse(PendingLevel.TryEnterRunBattle(level));
                ClickRewardRow("EnterRunBattle");
                yield return SceneFlowTests.WaitForScene(SceneNames.Battle);
                yield return SceneFlowTests.WaitForTransitionEnd();
                battle = UnityEngine.Object.FindObjectOfType<BattleController>();
                Assert.IsTrue(battle.IsPlayerRunBattle);
                Assert.AreEqual(next.MapNumber, battle.LevelNumber);
                var protectedCrew = battle.GetTeam(0).Characters[1];
                var equipped = battle.GetTeam(0).Characters[0];
                Assert.AreEqual(protectedCrew.MaxHealth + 40, equipped.MaxHealth);
                Assert.AreEqual(equipped.MaxHealth, equipped.Health);
                yield return VerifySpringBoots(battle, equipped, protectedCrew);
                var beforeHit = equipped.CurrentVelocity;
                var impulse = Vector3.right * 2f;
                equipped.ApplyImpulseDelta(impulse);
                Assert.AreEqual(beforeHit + impulse * 0.5f, equipped.CurrentVelocity);
                var unarmored = battle.GetTeam(0).Characters[2];
                var beforeNormalHit = unarmored.CurrentVelocity;
                unarmored.ApplyImpulseDelta(impulse);
                Assert.AreEqual(beforeNormalHit + impulse, unarmored.CurrentVelocity);
                protectedCrew.SubtractHealth(protectedCrew.Health);
                yield return KillTeamOne(battle);
                yield return WaitForTrue(() => _finishedPayload != null, "第二场未结算");
                CollectionAssert.AreEqual(new[] { protectedId }, RoguelikeRunApi.LastBattle.FirstAidKitUsedPieceIds);
                var result = BoundHudText("settlementLinesText");
                yield return WaitForTrue(() => result.gameObject.activeInHierarchy, "战后人员变化未展示");
                result.ForceMeshUpdate();
                StringAssert.Contains($"急救 {protectedId} 号", result.text);
                StringAssert.DoesNotContain($"复活 {protectedId} 号", result.text, "同一名棋子不应被重复扣额");
                Assert.IsFalse(result.isTextOverflowing, "战后人员变化被裁切");
                yield return Observe("43-aftercare");
                Assert.AreEqual(RoguelikeRules.InitialReviveQuota, run.ReviveQuota);
                Assert.IsEmpty(run.GetAttachmentsAtSlot(1));
                Assert.IsFalse(SaveManager.Instance.SlotExists(CampaignApi.ProgressSlot));
                Assert.IsTrue(SaveManager.Instance.SlotExists(RoguelikeUnlockStore.Slot));
                RoguelikeRunApi.Reset();
                RoguelikeUnlockStore.Install();
                Assert.IsTrue(RoguelikeRunApi.Unlocks.HasMilestone(RoguelikeMilestone.ClearFirstLevel));
                Assert.IsFalse(RoguelikeRunApi.HasActiveRun);
            }
            finally
            {
                RoguelikeRunApi.Reset();
                PendingLevel.ClearPending();
            }
        }

        [UnityTest]
        public IEnumerator BattleSettlement_WritesProgressSlot()
        {
            EventBus.Subscribe(BattleEvents.MatchFinished, OnMatchFinished);

            yield return SceneFlowTests.WaitForScene(SceneNames.MainMenu);
            yield return SceneFlowTests.WaitForTransitionEnd();

            // 直接进战斗（ChangeScene 频道 = 选关页行点击成功后发出的同一条）。
            // 无待战内容时落 LevelSourceResolver ③ 兜底关（与直接 Play 同路径）。
            EventBus.Publish(SceneEvents.ChangeScene, SceneNames.Battle);
            yield return SceneFlowTests.WaitForScene(SceneNames.Battle);
            yield return SceneFlowTests.WaitForTransitionEnd();

            BattleController controller = UnityEngine.Object.FindObjectOfType<BattleController>();
            Assert.IsNotNull(controller, "Battle 场景应有 BattleController");
            var turnManager = UnityEngine.Object.FindObjectOfType<TurnManager>();
            Assert.IsNotNull(turnManager, "Battle 场景应有 TurnManager");
            Assert.IsTrue(turnManager.Started, "TurnManager 应已开始第一回合");

            // 【桥接】结算归属：真实链路 = 世界图行 SetPending → BattleStarted →
            // CampaignApi.OnBattleStarted 走 TryGetPending 命中分支调 Manager.SelectMap(map.Id)。
            // 目录为空时那一支不可达，这里用同一公共 API 在战斗开始后补记归属，
            // 让 MatchFinished 之后的真实结算链（TrySettle → 发奖励 → SaveProgress）原样跑通。
            CampaignApi.Manager.SelectMap(BridgedMapId);

            yield return KillTeamOne(controller);

            // MatchFinished → CampaignApi.OnMatchFinished → TrySettle → SaveProgress（同步完成）
            yield return WaitForTrue(() => _finishedPayload != null, "等待 MatchFinished 超时");
            Assert.AreEqual(CampaignManager.PlayerWinOutcome, _finishedPayload.Value.Outcome,
                "杀光 AI 队应判玩家胜");

            // ---- 结算结果（TrySettle 的产物，CampaignApi.LastSettlement）----
            Assert.IsFalse(CampaignApi.HasPendingMap, "结算后应清空待结算归属");
            Assert.IsTrue(CampaignApi.LastSettlement != null, "结算应已发生");
            CampaignSettlement settlement = CampaignApi.LastSettlement.Value;
            Assert.AreEqual(BridgedMapId, settlement.MapId, "结算归属应为桥接补记的世界图 id");
            Assert.IsTrue(settlement.Cleared, "玩家胜应记为通关");
            Assert.IsTrue(settlement.FirstClear, "新档首胜应为首次通关");
            Assert.GreaterOrEqual(settlement.Stars, 2,
                "通关 + 阵亡≤1 至少 2 星（StarRules.Evaluate 提案口径；给出生物理滑移留一档容差）");

            // ---- 进度槽落盘断言（临时存档根内）----
            Assert.IsTrue(SaveManager.Instance.SlotExists(CampaignApi.ProgressSlot),
                "进度槽文件应已写入临时存档根（SaveProgress → SaveToSlot(1)）");
            SaveData saved = SaveManager.Instance.LoadFromSlot(CampaignApi.ProgressSlot);
            Assert.IsNotNull(saved, "进度槽应能读回（版本门卫/迁移管线不拒绝本进程写的档）");
            Assert.IsTrue(saved.HasData(CampaignSaveCodec.StarsKey), "战役进度键应已写入（CampaignApi.WriteTo）");
            Assert.IsTrue(saved.HasData(CrewManagementSaveCodec.UnlockedKey),
                "单位名册键应已写入（CrewManagementApi.WriteTo）");

            // 【占位冻结线】真实链路的结算归属仍休眠（无人调 SelectMap），但本用例的桥接
            // 显式补记了归属，且 CompleteLevel 不校验目录归属 ⇒ 桥接 id 能记星。
            // 断言「存档含本次桥接记录」，钉住冻结线机件的端到端正确性（解冻设计跨关卡玩法时
            // 只换桥接为真实入口，此断言不用动）。
            Assert.That(saved.GetData(CampaignSaveCodec.StarsKey, "<缺键>"),
                Does.Contain(BridgedMapId),
                "桥接补记的归属应随结算落盘（星级记录进了进度槽）");
        }

        // ------------------------------------------------------------------
        // 原语
        // ------------------------------------------------------------------

        /// <summary>MatchFinished 记录器（ CampaignApi 的监听先注册，先于本方法执行）。</summary>
        void OnMatchFinished(MatchFinishedPayload payload)
        {
            _finishedPayload = payload;
        }

        /// <summary>
        /// 杀队原语（同 BattleSmokeTests 的 SubtractHealth 路径）：逐个扣掉当前全部血量。
        /// 死亡即广播 CrewDied——红队阵亡才计入星级惩罚（CampaignApi.OnCrewDied），
        /// 本原语只杀蓝队（AI），不产生红队阵亡。
        /// </summary>
        static IEnumerator KillTeamOne(BattleController controller)
        {
            BattleTeam team = controller.GetTeam(1);
            Assert.IsNotNull(team, "蓝队（AI）应存在");
            Assert.Greater(team.Characters.Count, 0, "蓝队应有成员");

            for (int i = 0; i < team.Characters.Count; i++)
            {
                CrewBase crew = team.Characters[i];
                if (crew == null || !crew.Alive)
                    continue;

                Assert.Greater(crew.Health, 0, "存活角色血量应大于 0");
                crew.SubtractHealth(crew.Health);
                Assert.IsFalse(crew.Alive, "满血扣除后角色应死亡");
            }

            Assert.IsFalse(team.AnyAlive, "杀队后该队应无存活成员");
            yield return null;
        }

        /// <summary>条件轮询（每帧一查，deadline 到点即失败）——同 BattleSceneWiringTests 的超时风格。</summary>
        static IEnumerator WaitForTrue(Func<bool> condition, string timeoutMessage)
        {
            float deadline = Time.realtimeSinceStartup + 15f;
            while (!condition())
            {
                if (Time.realtimeSinceStartup > deadline)
                    Assert.Fail(timeoutMessage);
                yield return null;
            }
        }
    }
}
