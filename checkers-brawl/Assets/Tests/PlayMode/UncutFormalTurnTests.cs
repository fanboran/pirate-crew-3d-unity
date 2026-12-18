using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using CheckersBrawl.ArtReview;
using CheckersBrawl.Battle;
using CheckersBrawl.Battle.Levels;
using CheckersBrawl.Core;
using CheckersBrawl.Data;
using CheckersBrawl.Rendering.Pixelart;
using CheckersBrawl.Roguelike;
using CheckersBrawl.UI;
using CheckersBrawl.Visual;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace CheckersBrawl.Tests
{
    public sealed class UncutFormalTurnTests
    {
        const string Enable = "PC3D_UNCUT_TURN", Output = "PC3D_UNCUT_TURN_DIR";
        const string Remote = "PC3D_UNCUT_REMOTE";
        const int RemoteDelayFrames = 9;
        const int Level = 8, Fps = 24, MaxFrames = 36 * Fps;
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        static readonly FieldInfo Intent = typeof(BattleInteractionController).GetField("_intent", Private);
        static readonly MethodInfo SelectAt = typeof(BattleInteractionController).GetMethod("HandleSelectionInput", Private);
        static readonly MethodInfo PickAt = typeof(BattleInteractionController).GetMethod("PickTeamCharacter", Private);
        static readonly MethodInfo PointAt = typeof(BattleInteractionController).GetMethod("HandlePointAimOperation", Private);
        static readonly MethodInfo PickSurface = typeof(BattleInteractionController).GetMethod("TryPickPointAimSurface", Private);
        static readonly FieldInfo ProjectileVelocity = typeof(WeaponProjectile).GetField("_velocity", Private);
        static string _scratchSave;

        static bool Enabled => Application.isBatchMode && Environment.GetEnvironmentVariable(Enable) == "1";

        [GameBootstrap(GameBootstrapPhase.ResetStatics, order: -90)]
        static void IsolateSaveBeforeAwake()
        {
            if (!Enabled) return;
            // EnsureInstalled 在 Initialize 之前创建保存组件；Awake 会立刻解析默认档和旧档迁移。
            // 独立批先注入同一生产组件，再激活它们，组合根随后幂等接管宿主。
            _scratchSave = Path.Combine(Path.GetTempPath(), "pc3d-uncut-save-" + Guid.NewGuid().ToString("N"));
            var host = new GameObject("UncutTurnIsolatedServices");
            host.SetActive(false);
            Object.DontDestroyOnLoad(host);
            var loader = host.AddComponent<SceneLoader>();
            var save = host.AddComponent<SaveManager>();
            save.SaveRootPath = _scratchSave;
            Services.Register(loader);
            Services.Register(save);
            host.SetActive(true);
        }

        enum Beat
        {
            Opening, ConsiderJump, ChooseJumpPoint, ReadJump, Land, ConsiderItem, ChooseItemPoint, ReadItem,
            Blue, RedAgain, Tail
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator L08_InkPass_UncutRedJumpThrowBlueAndRed() => Capture(Level, false);

        [UnityTest, Timeout(600000)]
        public IEnumerator L06_Polar_UncutAimCancelReenterAndLand() => Capture(6, true);

        static IEnumerator Capture(int level, bool pawnCue)
        {
            if (!Enabled) Assert.Ignore($"单独有图形批处理，显式设置 {Enable}=1 才录制。");
            Assert.That(SystemInfo.graphicsDeviceType, Is.Not.EqualTo(GraphicsDeviceType.Null),
                "需离屏图形设备（不加 -nographics）。");
            Assert.That(new object[] { Intent, SelectAt, PickAt, PointAt, PickSurface, ProjectileVelocity }, Has.All.Not.Null);
            Assert.IsFalse(HotSeatSession.Active || RoguelikeRunApi.HasPlayerRun || RoguelikeRunApi.BattleRequested);
            string target = Environment.GetEnvironmentVariable(Output);
            if (string.IsNullOrWhiteSpace(target)) target = Path.Combine(Path.GetTempPath(), "pc3d-uncut-turn");
            bool remote = !pawnCue && Environment.GetEnvironmentVariable(Remote) == "1";
            string suffix = Guid.NewGuid().ToString("N").Substring(0, 8);
            string run = Path.Combine(Path.GetFullPath(target),
                $"L{level:00}-uncut-{(pawnCue ? "pawn-cue-" : remote ? "remote-" : "")}{DateTime.UtcNow:yyyyMMdd-HHmmss}-{suffix}");
            Directory.CreateDirectory(run);
            Debug.Log("[UncutTurn] output=" + run);

            int oldFps = Time.captureFramerate, oldScale = PixelScaleService.AppliedUnit;
            AimMode oldAim = AimSettings.Mode;
            int oldReview = ArtReviewCaptureOverride.LevelNumber;
            BattleInteractionController input = null;
            StandaloneInputModule uiInput = null;
            BaseInput oldUiInput = null;
            UncutUguiInput pointer = null;
            try
            {
                ArtReviewCaptureOverride.LevelNumber = 0;
                yield return SceneFlowTests.LoadBootstrapperFresh();
                yield return SceneFlowTests.WaitForScene(SceneNames.MainMenu);
                yield return SceneFlowTests.WaitForTransitionEnd();
                Assert.IsNotEmpty(_scratchSave, "启动期隔离失败，不能录真人存档。");
                Assert.AreEqual(_scratchSave, SaveManager.Instance.SaveRootPath);
                AimSettings.SetCached(AimMode.Point);
                Assert.IsTrue(PixelScaleService.SetScale(2));
                Assert.IsTrue(PendingLevel.SetPending(level));
                EventBus.Publish(SceneEvents.ChangeScene, SceneNames.Battle);
                yield return SceneFlowTests.WaitForScene(SceneNames.Battle);
                yield return SceneFlowTests.WaitForTransitionEnd();

                var battle = Object.FindObjectOfType<BattleController>();
                var hud = Object.FindObjectOfType<BattleHud>();
                var director = Object.FindObjectOfType<BattleCameraDriver>();
                input = Object.FindObjectOfType<BattleInteractionController>();
                Assert.NotNull(battle);
                Assert.NotNull(hud);
                Assert.NotNull(director);
                Assert.NotNull(input);
                Assert.That(battle.LevelNumber, Is.EqualTo(level));
                Assert.IsFalse(director.OverviewActive || BattleApi.IsPaused || battle.IsMatchOver);
                var red = battle.GetTeam(0);
                var blue = battle.GetTeam(1);
                Assert.IsFalse(red.AiControlled);
                Assert.IsTrue(blue.AiControlled);
                Assert.That(battle.AllCrews.Count, Is.EqualTo(8));
                var world = Camera.main;
                Assert.NotNull(world);
                var canvas = hud.GetComponentInParent<Canvas>().rootCanvas;
                Assert.NotNull(canvas);
                var events = EventSystem.current;
                Assert.NotNull(events);
                uiInput = events.GetComponent<StandaloneInputModule>();
                Assert.NotNull(uiInput, "战斗必须使用当前原生 UGUI 指针模块。");
                oldUiInput = uiInput.inputOverride;
                pointer = events.gameObject.AddComponent<UncutUguiInput>();
                pointer.Position = Vector2.one * -30f;
                uiInput.inputOverride = pointer;

                Assert.That(Time.timeScale, Is.EqualTo(1f), "录制只从原生 1× 对局开始，不覆盖现有时钟。");
                Time.captureFramerate = Fps;
                using var film = new UncutTurnFilm(run, world, canvas);
                // 不录工程导入、转场和 RT 尺寸适配；第一张就是正式对局可操作的静止开局。
                for (int wait = 0; wait < 124; wait++)
                {
                    yield return null;
                    if (wait > 10 && battle.AllCrews.All(c => c.Alive && c.IsGrounded) &&
                        ReferenceEquals(battle.CurrentTeam, red) && input.State == InteractionState.FreeCamera &&
                        !battle.IsAnythingActive()) break;
                }
                Assert.IsTrue(battle.AllCrews.All(c => c.Alive && c.IsGrounded) && battle.CurrentTeam == red);
                if (pawnCue) Assert.IsTrue(input.State == InteractionState.FreeCamera && !battle.IsAnythingActive(),
                    "起手片第一帧必须是可输入的干净开局。");
                Assert.That(world.pixelWidth, Is.EqualTo(UncutTurnFilm.Width));
                Assert.That(world.pixelHeight, Is.EqualTo(UncutTurnFilm.Height));
                Assert.That(canvas.pixelRect.width, Is.EqualTo(UncutTurnFilm.Width).Within(.1f));
                Assert.That(canvas.pixelRect.height, Is.EqualTo(UncutTurnFilm.Height).Within(.1f));
                Assert.That(canvas.scaleFactor, Is.EqualTo(2f).Within(.01f));

                if (pawnCue)
                    yield return RecordPawnCue(run, film, world, director, battle, input, hud, canvas, uiInput, pointer);
                else
                    yield return Record(run, film, world, director, battle, input, hud, canvas, uiInput, pointer, remote);
            }
            finally
            {
                if (input != null)
                {
                    input.ReviewPointAimScreenPosition = null;
                    input.ReviewExecutingPointer = null;
                }
                if (uiInput != null) uiInput.inputOverride = oldUiInput;
                if (pointer != null) Object.Destroy(pointer);
                Time.captureFramerate = oldFps;
                PixelScaleService.SetScale(oldScale);
                AimSettings.SetCached(oldAim);
                ArtReviewCaptureOverride.LevelNumber = oldReview;
                PendingLevel.ClearPending();
            }
        }

        enum PawnBeat { Opening, Selected, TuneFirst, HoldFirst, Canceled, TuneSecond, HoldSecond, Flight, Tail }

        static IEnumerator RecordPawnCue(string run, UncutTurnFilm film, Camera world, BattleCameraDriver director,
            BattleController battle, BattleInteractionController input, BattleHud hud, Canvas canvas,
            StandaloneInputModule ui, UncutUguiInput pointer)
        {
            var red = battle.GetTeam(0);
            int firstEngineFrame = Time.frameCount;
            int frame, since = 0, jumpActions = 0, shotActions = 0;
            var phase = PawnBeat.Opening;
            bool completed = false, leftGround = false;
            CrewBase pawn = null;
            CrewVisualRig rig = null;
            CrewVisualAnimator animation = null;
            Vector3 target = default, initial = default;
            Vector2 pixel = default;
            using var evidence = new UncutTurnEvidence(run, world, battle, canvas);
            using var log = new StreamWriter(Path.Combine(run, "timeline.tsv")) { AutoFlush = true };
            using var pose = new StreamWriter(Path.Combine(run, "pawn-pose.tsv")) { AutoFlush = true };
            log.WriteLine("frame\tvideo_seconds\tevent\tdetail");
            pose.WriteLine("frame\tvideo_seconds\tbeat\tstate\tgrounded\troot_world\ttorso_scale\tbody_local_euler");
            void Mark(string evt, string detail)
            {
                int now = Time.frameCount - firstEngineFrame;
                log.WriteLine(FormattableString.Invariant($"{now:00000}\t{now / (double)Fps:F3}\t{evt}\t{detail}"));
            }
            void Step(PawnBeat next, string detail)
            {
                phase = next;
                since = Time.frameCount - firstEngineFrame;
                Mark(next.ToString(), detail);
            }
            void Action(ActionSelectedPayload p)
            {
                if (p.TeamIndex == 0 && p.Kind == BattleActionKind.ThrowSelf) jumpActions++;
                Mark("action", $"{p.Kind} {evidence.Describe(p.TeamIndex, p.CrewId)}");
            }
            void Shot(ThrowFeedbackPayload p)
            {
                shotActions++;
                Mark("actual_throw_began", $"team={p.TeamIndex} pawn={p.CrewId} weapon={p.Weapon}");
            }
            var clock = new CaptureClock(director, firstEngineFrame, Mark);
            EventBus.Subscribe(BattleEvents.ActionSelected, Action);
            EventBus.Subscribe(BattleEvents.ThrowBegan, Shot);
            try
            {
                Mark("first_frame", $"level={battle.LevelNumber} red_player blue_cpu {UncutTurnFilm.Width}x{UncutTurnFilm.Height} fps={Fps} pixel={canvas.scaleFactor} board_camera={world.name}");
                for (frame = 0; frame < 210; frame++)
                {
                    clock.Sample(frame);
                    Assert.That(Time.timeScale, Is.EqualTo(1f), "起跳对照全段必须保持 1×。");
                    Assert.IsTrue(battle.CurrentTeam == red && !battle.IsMatchOver);
                    int age = frame - since;
                    switch (phase)
                    {
                        case PawnBeat.Opening when age >= 14:
                            // 先检查可见、确能鼠标点中和确有沿镜头可点的落脚，不对正式关卡移棋或锁相机。
                            foreach (var candidate in red.Characters)
                            {
                                if (candidate == null || !candidate.Alive || !candidate.IsGrounded ||
                                    !Project(world, candidate.transform.position, out var at) || HitsUi(at) ||
                                    !ReferenceEquals(PickAt.Invoke(input, new object[] { at }), candidate) ||
                                    !FindScreenAim(world, input, battle, candidate, null, out _, out _)) continue;
                                PlayPointer(pointer, ui, input, SelectAt, at);
                                if (input.SelectedCharacter != candidate) continue;
                                pawn = candidate;
                                break;
                            }
                            Assert.NotNull(pawn, "正式冰台视角必须有可真正选择并起跳的红棋。");
                            rig = pawn.GetComponentInChildren<CrewVisualRig>(true);
                            animation = pawn.GetComponent<CrewVisualAnimator>();
                            Assert.NotNull(rig);
                            Assert.NotNull(rig.TorsoPivot);
                            Assert.NotNull(rig.Body);
                            Assert.NotNull(animation);
                            initial = pawn.transform.position;
                            Step(PawnBeat.Selected, $"pawn={pawn.CrewId} root={Precise(initial)}");
                            break;
                        case PawnBeat.Selected when age >= 12:
                            ClickHud(hud, canvas, "ThrowSelfButton");
                            Assert.IsTrue(input.IsOperationActive && !input.OperationIsWeapon);
                            Step(PawnBeat.TuneFirst, "实点跳跃控件");
                            break;
                        case PawnBeat.TuneFirst when age >= 5:
                        case PawnBeat.TuneSecond when age >= 5:
                            Assert.IsTrue(FindScreenAim(world, input, battle, pawn, null, out pixel, out target));
                            input.ReviewPointAimScreenPosition = pixel;
                            Step(phase == PawnBeat.TuneFirst ? PawnBeat.HoldFirst : PawnBeat.HoldSecond,
                                $"screen={Pixel(pixel)} floor={Precise(target)}");
                            break;
                        case PawnBeat.HoldFirst when age >= 22:
                            Assert.That(Vector3.Distance(initial, pawn.transform.position), Is.LessThan(.06f));
                            Assert.IsTrue(pawn.IsGrounded);
                            ConfirmPreview(input, target, true);
                            ClickHud(hud, canvas, "CancelOperationButton");
                            input.ReviewPointAimScreenPosition = null;
                            Assert.IsFalse(input.IsOperationActive);
                            Assert.AreEqual(0, jumpActions);
                            Step(PawnBeat.Canceled, "实点取消，保留跳跃，棋体不移动");
                            break;
                        case PawnBeat.Canceled when age >= 16:
                            Assert.That(Vector3.Distance(initial, pawn.transform.position), Is.LessThan(.06f));
                            ClickHud(hud, canvas, "ThrowSelfButton");
                            Assert.IsTrue(input.IsOperationActive && !input.OperationIsWeapon);
                            Step(PawnBeat.TuneSecond, "同棋再次进入瞄准");
                            break;
                        case PawnBeat.HoldSecond when age >= 22:
                            ConfirmPreview(input, target, true);
                            PlayPointer(pointer, ui, input, PointAt, pixel);
                            Assert.AreEqual(1, jumpActions);
                            Assert.IsFalse(pawn.IsGrounded, "实际世界点击帧即启动物理跳跃。");
                            Step(PawnBeat.Flight, $"launch={Precise(initial)} target={Precise(target)}");
                            input.ReviewPointAimScreenPosition = null;
                            break;
                        case PawnBeat.Flight:
                            leftGround |= !pawn.IsGrounded;
                            if (leftGround && pawn.IsGrounded && input.State == InteractionState.SelectedIdle)
                            {
                                Assert.That(Vector3.Distance(initial, pawn.transform.position), Is.GreaterThan(1.4f));
                                Assert.IsTrue(pawn.Alive && pawn.CurrentAction.CanShoot);
                                Step(PawnBeat.Tail, $"landed={Precise(pawn.transform.position)} prediction={Precise(target)}");
                            }
                            else Assert.That(age, Is.LessThan(75), "未自然落稳。");
                            break;
                        case PawnBeat.Tail when age >= 22:
                            completed = true;
                            break;
                    }

                    film.Save(frame);
                    evidence.Frame(frame, Fps);
                    if (pawn != null)
                        pose.WriteLine(FormattableString.Invariant($"{frame:00000}\t{frame/(double)Fps:F3}\t{phase}\t{animation.CurrentState}\t{pawn.IsGrounded}\t{Precise(pawn.transform.position)}\t{Precise(rig.TorsoPivot.localScale)}\t{Precise(rig.Body.localEulerAngles)}"));
                    if (completed) break;
                    yield return null;
                }
                Assert.IsTrue(completed, $"未完成动作闭环；最后状态 {phase}。");
                Assert.AreEqual(1, jumpActions);
                Assert.AreEqual(0, shotActions, "这段只有跳跃；L8 原样片另有真实 ThrowBegan 对照。");
                clock.Finish(frame);
                Mark("complete", $"frames={frame + 1} no_cuts_no_audio");
            }
            finally
            {
                EventBus.Unsubscribe(BattleEvents.ActionSelected, Action);
                EventBus.Unsubscribe(BattleEvents.ThrowBegan, Shot);
            }
        }

        static IEnumerator Record(string run, UncutTurnFilm film, Camera world, BattleCameraDriver director,
            BattleController battle, BattleInteractionController input, BattleHud hud, Canvas canvas,
            StandaloneInputModule ui, UncutUguiInput pointer, bool remote)
        {
            var red = battle.GetTeam(0);
            var blue = battle.GetTeam(1);
            int frame = 0, beatAt = 0, blueActions = 0, shots = 0, jumpActions = 0, redThrows = 0;
            int redStart = red.TotalTurnsTaken, blueStart = blue.TotalTurnsTaken;
            int sinceClick = -1, remoteBlast = -1, exits = 0;
            int redBanana = -1, redReceipts = 0;
            ThrowEndKind? result = null;
            bool releasePending = false;
            float reportedSpeed = 0f;
            using var evidence = new UncutTurnEvidence(run, world, battle, canvas);
            int engineStart = Time.frameCount;
            Beat beat = Beat.Opening;
            CrewBase actor = null;
            WeaponId item = default;
            Vector2 targetPx = default;
            Vector3 chosen = default, jumpFrom = default;
            bool leftGround = false, completed = false;
            using var trace = new StreamWriter(Path.Combine(run, "timeline.tsv")) { AutoFlush = true };
            trace.WriteLine("frame\tvideo_seconds\tevent\tdetail");
            void Mark(string evt, string detail)
            {
                int liveFrame = Time.frameCount - engineStart;
                trace.WriteLine(FormattableString.Invariant($"{liveFrame:00000}\t{liveFrame / (double)Fps:F3}\t{evt}\t{detail}"));
                Debug.Log($"[UncutTurn] {liveFrame:00000} {evt} {detail}");
            }
            var clock = new CaptureClock(director, engineStart, Mark);
            void Action(ActionSelectedPayload p)
            {
                if (p.TeamIndex == 1 && p.Kind != BattleActionKind.EndGo) blueActions++;
                if (p.TeamIndex == 0 && p.Kind == BattleActionKind.ThrowSelf) jumpActions++;
                if (p.TeamIndex == 0 && p.Kind == BattleActionKind.UseWeapon) redThrows++;
                Mark("action", $"{p.Kind} {evidence.Describe(p.TeamIndex, p.CrewId)}");
            }
            void Preparing(int id) => Mark("ai_preparing", $"unit={id}");
            void Receipt(ThrowFeedbackPayload p)
            {
                Mark("receipt", $"token={p.Token} team={p.TeamIndex} unit={p.CrewId} item={p.Weapon} " +
                    $"end={p.End} removed={p.Damage} pushed_only={p.PushOnlyCount} victim={p.VictimId}");
                if (p.TeamIndex != 0 || p.Weapon != WeaponId.Banana) return;
                if (p.End == ThrowEndKind.InFlight) redBanana = p.Token;
                else if (p.Token == redBanana)
                {
                    redReceipts++;
                    result = p.End;
                }
            }
            void Turn(TurnStartedPayload p) => Mark("turn", $"team={p.TeamNumber - 1} used_turns={p.TotalTurnsTaken}");
            void Shot(float speed)
            {
                shots++;
                reportedSpeed = speed;
                Mark("release", FormattableString.Invariant($"speed={speed:R}"));
            }
            void Impact(ProjectileDetonatedPayload p)
            {
                int eventFrame = Time.frameCount - engineStart;
                clock.ObserveBlast(eventFrame);
                if (remote && sinceClick >= 0 && p.Weapon == item && battle.CurrentTeam == red &&
                    remoteBlast < 0 && eventFrame > sinceClick)
                    remoteBlast = eventFrame;
                Mark("impact", $"item={p.Weapon} {evidence.WorldPoint(p.Position)}");
            }
            void Health(CrewDamagedPayload p) =>
                Mark("damage", $"removed={p.HealthRemoved} {evidence.Describe(p.TeamIndex, p.CrewId)}");
            void Exit(CrewDiedPayload p)
            {
                exits++;
                Mark("exit", $"cause={p.Cause} remaining_hp={p.RemainingHealth} " +
                    evidence.Describe(p.TeamIndex, p.CrewId, p.Position));
            }
            void Step(Beat next, string detail)
            {
                Mark(next.ToString(), detail);
                beat = next;
                beatAt = frame;
            }

            EventBus.Subscribe(BattleEvents.ActionSelected, Action);
            EventBus.Subscribe(BattleEvents.AiActionPreparing, Preparing);
            EventBus.Subscribe(BattleEvents.ThrowBegan, Receipt);
            EventBus.Subscribe(BattleEvents.ThrowResolved, Receipt);
            EventBus.Subscribe(BattleEvents.TurnStarted, Turn);
            EventBus.Subscribe(BattleEvents.ShotReleased, Shot);
            EventBus.Subscribe(BattleEvents.ProjectileDetonated, Impact);
            EventBus.Subscribe(BattleEvents.CrewDamaged, Health);
            EventBus.Subscribe(BattleEvents.CrewDied, Exit);
            try
            {
                Mark("first_frame", $"level={Level} red_player blue_cpu 1280x720 fps={Fps} " +
                    $"pixel={canvas.scaleFactor} board_camera={world.name} mode={(remote ? "one_remote_click" : "no_remote_click")}");
                for (; frame < MaxFrames; frame++)
                {
                    clock.Sample(frame);
                    Assert.IsFalse(battle.IsMatchOver, $"对局提前结束；保留原帧，不冒充完整一轮。当前 {beat}");
                    int age = frame - beatAt;
                    if (releasePending)
                    {
                        // 脚本从 Update 后推进，同一覆盖只留给接下来一次生产 Update。
                        input.ReviewExecutingPointer = null;
                        releasePending = false;
                        Mark("remote_update_elapsed", $"button was queued at frame {sinceClick}");
                    }

                    if (remote && beat == Beat.Blue && age >= RemoteDelayFrames && sinceClick < 0 &&
                        battle.CurrentTeam == red && input.State == InteractionState.Executing &&
                        battle.AllProjectiles.FirstOrDefault(p => p != null && p.WeaponId == item && p.IsInFlight)
                        is WeaponProjectile flying)
                    {
                        Assert.IsTrue(BattleApi.CanClickDetonateBanana, "录制点按前须确有当前玩家可用的引爆动作。");
                        Vector2 at = RemoteBoardPoint(world, evidence.Project(flying.transform.position));
                        Assert.IsFalse(HitsUi(at)); // ReviewExecutingPointer 不应越过正常 UGUI 判定。
                        input.ReviewExecutingPointer = new BattleIntentFrame
                        {
                            PointerScreenPosition = at, PrimaryPressed = true, PrimaryHeld = true
                        };
                        sinceClick = frame;
                        releasePending = true;
                        Mark("remote_press_queued", $"next_update frame={frame + 1} screen={Pixel(at)} item={item} " +
                            evidence.WorldPoint(flying.transform.position));
                    }
                    switch (beat)
                    {
                        case Beat.Opening when age >= 38:
                            Assert.IsTrue(TryPawn(world, input, red, true, out actor, out item, out var pawnAt),
                                "默认战斗取景中没有能以屏幕点选并持有常规投掷物的红棋。");
                            PlayPointer(pointer, ui, input, SelectAt, pawnAt);
                            Assert.AreSame(actor, input.SelectedCharacter, "屏幕位置必须真实落在红棋。");
                            if (remote) Assert.AreEqual(WeaponId.Banana, item,
                                "两条都沿用相同开局选人。若新镜头选到别的棋，不能把非香蕉当成空中引爆对照。");
                            Step(Beat.ConsiderJump, $"unit={actor.CrewId} at={Pixel(pawnAt)} item={item}");
                            break;
                        case Beat.ConsiderJump when age >= 31:
                            ClickHud(hud, canvas, "ThrowSelfButton");
                            Assert.IsTrue(input.IsOperationActive && !input.OperationIsWeapon);
                            Step(Beat.ChooseJumpPoint, "真实 HUD 跳跃");
                            break;
                        case Beat.ChooseJumpPoint when age >= 6:
                            Assert.IsTrue(FindScreenAim(world, input, battle, actor, null, out targetPx, out chosen),
                                "当前原装镜头中没有真实可点击落地的跳点。");
                            input.ReviewPointAimScreenPosition = targetPx;
                            Step(Beat.ReadJump, $"screen={Pixel(targetPx)} floor={Point(chosen)}");
                            break;
                        case Beat.ReadJump when age >= 39:
                            ConfirmPreview(input, chosen, true);
                            jumpFrom = actor.PhysicsCenter;
                            PlayPointer(pointer, ui, input, PointAt, targetPx);
                            Assert.AreEqual(1, jumpActions);
                            Step(Beat.Land, $"jump from={Point(jumpFrom)}");
                            break;
                        case Beat.Land:
                            leftGround |= !actor.IsGrounded;
                            if (leftGround && actor.IsGrounded && input.State == InteractionState.SelectedIdle)
                            {
                                Assert.That(Vector3.Distance(jumpFrom, actor.PhysicsCenter), Is.GreaterThan(1.4f));
                                Assert.IsTrue(actor.Alive && actor.CurrentAction.CanShoot);
                                input.ReviewPointAimScreenPosition = null;
                                Step(Beat.ConsiderItem, $"actual={Point(actor.PhysicsCenter)}");
                            }
                            else Assert.That(age, Is.LessThan(100), "未发生真实安全落地。");
                            break;
                        case Beat.ConsiderItem when age >= 29:
                            ClickHud(hud, canvas, "WeaponCell_" + item);
                            Assert.IsTrue(input.IsOperationActive && input.OperationIsWeapon && input.CurrentWeaponId == item);
                            Step(Beat.ChooseItemPoint, $"truthful inventory={actor.Inventory.CountUses(item)}");
                            break;
                        case Beat.ChooseItemPoint when age >= 6:
                            Assert.IsTrue(FindScreenAim(world, input, battle, actor, item, out targetPx, out chosen),
                                "当前原装镜头中没有真实可点击的投掷目标。");
                            input.ReviewPointAimScreenPosition = targetPx;
                            Step(Beat.ReadItem, $"screen={Pixel(targetPx)} target={Point(chosen)} item={item}");
                            break;
                        case Beat.ReadItem when age >= 40:
                            ConfirmPreview(input, chosen, false);
                            int stock = actor.Inventory.CountUses(item);
                            var prior = new HashSet<WeaponProjectile>(battle.AllProjectiles);
                            PlayPointer(pointer, ui, input, PointAt, targetPx);
                            Assert.AreEqual(1, redThrows);
                            var released = battle.AllProjectiles.FirstOrDefault(p => p != null && p.WeaponId == item && !prior.Contains(p));
                            Assert.NotNull(released, "须从实际新生弹体读取方向与初速。");
                            var launch = (Vector3)ProjectileVelocity.GetValue(released);
                            Assert.That(launch.magnitude, Is.EqualTo(reportedSpeed).Within(.001f));
                            Mark("red_launch", FormattableString.Invariant(
                                $"item={item} unit={actor.CrewId} screen={targetPx.x:R},{targetPx.y:R} candidate={Precise(chosen)} actual_aim={Precise(input.AimTarget)} predicted={Precise(input.AimImpactHit.SurfacePoint)} origin={Precise(released.transform.position)} speed={launch.magnitude:R} velocity={Precise(launch)} direction={Precise(launch.normalized)}"));
                            if (stock != int.MaxValue) Assert.That(actor.Inventory.CountUses(item), Is.EqualTo(stock - 1));
                            input.ReviewPointAimScreenPosition = null;
                            Step(Beat.Blue, $"已出手，任自然物理和蓝方推进，剩余={actor.Inventory.CountUses(item)}");
                            break;
                        case Beat.Blue when battle.CurrentTeam == red && blue.TotalTurnsTaken > blueStart:
                            Assert.That(blueActions, Is.GreaterThan(0), "蓝方原生 AI 必须执行动作，空过回合不合格。");
                            Assert.That(red.TotalTurnsTaken, Is.EqualTo(redStart + 1));
                            Step(Beat.RedAgain, $"blue_actions={blueActions} red can select again");
                            break;
                        case Beat.RedAgain when age >= 31:
                            Assert.IsFalse(input.IsOperationActive);
                            Assert.IsTrue(TryPawn(world, input, red, false, out var again, out _, out var againAt),
                                "下一回合须留出原生玩家可选的红棋。");
                            PlayPointer(pointer, ui, input, SelectAt, againAt);
                            Assert.AreSame(again, input.SelectedCharacter);
                            Step(Beat.Tail, $"red selection verified again: unit={again.CrewId} at={Pixel(againAt)}");
                            break;
                        case Beat.Tail when age >= 30:
                            completed = true;
                            break;
                    }

                    film.Save(frame);
                    evidence.Frame(frame, Fps);
                    if (completed) break;
                    yield return null;
                }
                Assert.IsTrue(completed, $"36 游戏秒内未自然完成一轮：{beat}, blue={blueActions}, releases={shots}。");
                Assert.That(redBanana, Is.GreaterThanOrEqualTo(0), "没有收到红棋实际投出香蕉的起点。");
                Assert.AreEqual(1, redReceipts, "该发香蕉须有且只有一条真实结论。");
                if (remote)
                {
                    Assert.That(sinceClick, Is.GreaterThanOrEqualTo(0), "未取得自然飞行中的有效点击窗口。");
                    Assert.That(remoteBlast, Is.GreaterThan(sinceClick), "须独立见证输入之后的实际引爆。");
                    Assert.AreEqual(ThrowEndKind.Burst, result, "实际结论与点按的香蕉不对应。");
                }
                clock.Finish(frame);
                Mark("complete", $"frames={frame + 1} blue_actions={blueActions} releases={shots} " +
                    $"remote_queued_frame={sinceClick} same_item_blast_frame={remoteBlast} " +
                    $"blast_after_queue_frames={(remoteBlast < 0 ? -1 : remoteBlast - sinceClick)} exits={exits} no_cuts_no_audio");
            }
            finally
            {
                EventBus.Unsubscribe(BattleEvents.ActionSelected, Action);
                EventBus.Unsubscribe(BattleEvents.AiActionPreparing, Preparing);
                EventBus.Unsubscribe(BattleEvents.ThrowBegan, Receipt);
                EventBus.Unsubscribe(BattleEvents.ThrowResolved, Receipt);
                EventBus.Unsubscribe(BattleEvents.TurnStarted, Turn);
                EventBus.Unsubscribe(BattleEvents.ShotReleased, Shot);
                EventBus.Unsubscribe(BattleEvents.ProjectileDetonated, Impact);
                EventBus.Unsubscribe(BattleEvents.CrewDamaged, Health);
                EventBus.Unsubscribe(BattleEvents.CrewDied, Exit);
            }
        }

        // 画幅时间由 captureDeltaTime 决定；墙钟由 unscaledTime 另记，PNG 写盘慢不等于游戏慢放。
        // 只认可真实 CameraDriver 持有的短顿帧；测试从不写 timeScale 或生产镜头的字段。
        sealed class CaptureClock
        {
            const double VideoStep = 1.0 / Fps;
            const double Tolerance = .0015;
            static readonly Type Driver = typeof(BattleCameraDriver);
            static readonly FieldInfo Active = Driver.GetField("_hitStopActive", Private);
            static readonly FieldInfo Remaining = Driver.GetField("_hitStopRemaining", Private);
            static readonly FieldInfo SavedScale = Driver.GetField("_hitStopSavedTimeScale", Private);
            static readonly FieldInfo ConfigScale = Driver.GetField("hitStopTimeScale", Private);
            static readonly FieldInfo ConfigDuration = Driver.GetField("hitStopDurationSeconds", Private);
            readonly BattleCameraDriver _director;
            readonly int _firstEngineFrame;
            readonly Action<string, string> _report;
            readonly double _startWall = Time.unscaledTimeAsDouble, _startGame = Time.timeAsDouble;
            readonly float _scale, _duration;
            double _lastWall, _lastGame, _windowWall;
            float _lastRemaining;
            int _blastFrame = -2, _windowBlast = -2, _windowFrame = -1, _windows, _slowSteps;
            bool _lastHeld;

            internal CaptureClock(BattleCameraDriver director, int firstEngineFrame, Action<string, string> report)
            {
                Assert.That(new[] { Active, Remaining, SavedScale, ConfigScale, ConfigDuration }, Has.All.Not.Null,
                    "生产顿帧状态的字段有改动，需重核所有权，不能放行未知变速。");
                _director = director;
                _firstEngineFrame = firstEngineFrame;
                _report = report;
                _scale = CameraFeelRules.ClampHitStopTimeScale((float)ConfigScale.GetValue(director));
                _duration = CameraFeelRules.ClampHitStopDuration((float)ConfigDuration.GetValue(director));
            }

            internal void ObserveBlast(int frame) => _blastFrame = frame;

            internal void Sample(int frame)
            {
                Assert.That(Time.frameCount - _firstEngineFrame, Is.EqualTo(frame), "连续录制不能跳过引擎帧。");
                Assert.That(Time.captureDeltaTime, Is.EqualTo(VideoStep).Within(1e-6), "实际捕获步长不再是 24 fps。");
                Assert.IsFalse(BattleApi.IsPaused || BattleUiBridge.ConfirmDialogOpen || Time.timeScale <= 0f,
                    "暂停/确认层不能计入连续实战。");
                double real = Time.unscaledTimeAsDouble, game = Time.timeAsDouble;
                bool held = (bool)Active.GetValue(_director);
                float remaining = held ? (float)Remaining.GetValue(_director) : 0f;
                if (held)
                {
                    Assert.IsTrue(_duration > 0f && _scale < 1f && CameraFeelRules.IsHitStopSafe(_duration, _scale));
                    Assert.That(Time.timeScale, Is.EqualTo(_scale).Within(1e-6),
                        "变速值与正式 BattleCameraDriver 的顿帧不符。");
                    Assert.That((float)SavedScale.GetValue(_director), Is.EqualTo(1f).Within(1e-6),
                        "不能以顿帧名义接受此前的外部变速。");
                    Assert.That(remaining, Is.GreaterThan(0f).And.LessThanOrEqualTo(_duration + 1e-6));
                    bool retriggered = _windowFrame >= 0 && _blastFrame > _windowBlast &&
                        remaining >= _lastRemaining;
                    if (retriggered) CloseWindow(frame, real);
                    if (_windowFrame < 0)
                    {
                        Assert.That(_blastFrame, Is.InRange(frame - 1, frame), "没有真实爆点事件的慢速不算命中顿帧。");
                        _windowFrame = frame;
                        _windowBlast = _blastFrame;
                        _windowWall = real;
                        _windows++;
                        _report("hitstop_begin", FormattableString.Invariant(
                            $"frame={frame} impact_frame={_blastFrame} unscaled_since_start={real - _startWall:F6} scale={_scale:F3} configured_s={_duration:F3}"));
                    }
                    else
                    {
                        Assert.That(remaining, Is.LessThan(_lastRemaining), "顿帧未按实际墙钟减时。");
                    }
                }
                else
                {
                    Assert.That(Time.timeScale, Is.EqualTo(1f).Within(1e-6), "检测到非生产命中顿帧的外部变速。");
                    if (_windowFrame >= 0) CloseWindow(frame, real);
                }

                if (frame > 0)
                {
                    double realStep = real - _lastWall;
                    Assert.That(realStep, Is.GreaterThan(0d), "非缩放墙钟没有连续推进。");
                    Assert.That(realStep, Is.EqualTo(Time.unscaledDeltaTime).Within(Tolerance),
                        "墙钟增量与当前引擎的非缩放帧间隔不一致。");
                    double gameStep = game - _lastGame;
                    // FixedUpdate 可先开顿帧，LateUpdate 可在两次记录间恢复，故边界容许前/当前属生产的命中帧。
                    if (Math.Abs(gameStep - VideoStep) > Tolerance)
                    {
                        Assert.IsTrue(held || _lastHeld, $"1× 帧的游戏时钟不符：{gameStep:F6} 秒。");
                        Assert.That(gameStep, Is.EqualTo(VideoStep * _scale).Within(Tolerance),
                            "非 1× 游戏步不是正式顿帧指定的缩放步。");
                        _slowSteps++;
                    }
                }
                _lastWall = real;
                _lastGame = game;
                _lastHeld = held;
                _lastRemaining = remaining;
            }

            void CloseWindow(int frame, double real)
            {
                _report("hitstop_end", FormattableString.Invariant(
                    $"start_frame={_windowFrame} end_frame={frame} scale={_scale:F3} unscaled_since_start={real - _startWall:F6} observed_wall_s={real - _windowWall:F6}"));
                _windowFrame = -1;
            }

            internal void Finish(int lastFrame)
            {
                Assert.That(_windowFrame, Is.EqualTo(-1), "末帧前真实顿帧没有恢复到 1×。");
                _report("clock_complete", FormattableString.Invariant(
                    $"last_frame={lastFrame} unscaled_wall_s={_lastWall - _startWall:F6} scaled_game_s={_lastGame - _startGame:F6} video_s={(lastFrame + 1) * VideoStep:F6} hitstop_segments={_windows} scaled_ticks={_slowSteps}"));
            }
        }

        static void ConfirmPreview(BattleInteractionController input, Vector3 expected, bool jumping)
        {
            Assert.That(Vector3.Distance(expected, input.AimTarget), Is.LessThan(.75f),
                "等待中生产预览必须真实锁住同一个鼠标点。");
            Assert.IsFalse(input.AimTargetClamped || input.AimPathObstructed,
                $"生产预览有遮挡或超程，不能假装一次有效点击: {input.AimImpactHit.Kind}");
            if (jumping) Assert.IsTrue(Standable(input.AimImpactHit));
        }

        static bool TryPawn(Camera camera, BattleInteractionController input, BattleTeam team, bool requireItem,
            out CrewBase pawn, out WeaponId item, out Vector2 at)
        {
            foreach (var candidate in team.Characters
                .Where(c => c != null && c.Alive && c.IsGrounded && c != input.SelectedCharacter)
                .OrderByDescending(c => c.Inventory.Contains(WeaponId.Dynamite)))
            {
                var options = new[] { WeaponId.Dynamite, WeaponId.CherryBomb, WeaponId.Banana, WeaponId.Cannonball };
                var owned = options.Where(candidate.Inventory.Contains).ToArray();
                if (requireItem && owned.Length == 0) continue;
                if (!Project(camera, candidate.transform.position, out at) ||
                    !ReferenceEquals(PickAt.Invoke(input, new object[] { at }), candidate)) continue;
                item = owned.FirstOrDefault();
                pawn = candidate;
                return true;
            }
            pawn = null; item = default; at = default;
            return false;
        }

        static bool FindScreenAim(Camera camera, BattleInteractionController input, BattleController battle, CrewBase pawn,
            WeaponId? item, out Vector2 screen, out Vector3 target)
        {
            var world = battle.PhysicsWorld;
            var samples = new Vector3[StandardThrowRules.PreviewMaxSteps];
            var from = pawn.PhysicsCenter;
            var foe = battle.GetTeam(1).Characters.Where(c => c != null && c.Alive)
                .OrderBy(c => (c.PhysicsCenter - from).sqrMagnitude).FirstOrDefault();
            Vector3 ahead = foe != null ? foe.PhysicsCenter - from : camera.transform.forward;
            ahead.y = 0f;
            if (ahead.sqrMagnitude < .02f) ahead = Vector3.forward;
            ahead.Normalize();
            var offsets = item.HasValue ? new[] { 7f, 9f, 5f, 11f, 3.5f, 13f, 2.7f }
                : new[] { 5f, 3.5f, 6.5f, 2.3f, 8f, 1.8f };
            var arcs = new[] { 0f, 30f, -30f, 60f, -60f, 90f, -90f, 135f, -135f, 180f };
            // 用正式地形找屏幕候选；只有反向投射确实命中这个台面才当作可点击目标。
            foreach (float distance in offsets)
            foreach (float angle in arcs)
            {
                Vector3 p = from + Quaternion.Euler(0f, angle, 0f) * ahead * distance;
                if (!world.TerrainCollision.SampleTopY(p.x, p.z, from.y + 3.4f, out p.y) ||
                    p.y < world.WaterWorldY + .2f || !Project(camera, p, out var px)) continue;
                var query = new object[] { px, default(PointAimSurface) };
                if (!(bool)PickSurface.Invoke(input, query)) continue;
                var surface = (PointAimSurface)query[1];
                if (surface.Water || surface.Normal.y < .55f || Vector3.Distance(surface.Point, p) > .24f) continue;
                BallisticHit end;
                if (item.HasValue)
                {
                    var projectile = ProjectileProfile.FromStats(WeaponCatalog.Get(item.Value));
                    var dimensions = new Vector3(projectile.HalfWidth, projectile.HalfHeight, projectile.HalfDepth);
                    float gravity = StandardThrowRules.LaunchGravityY * projectile.GravityScale;
                    var origin = StandardThrowRules.ThrowOrigin(pawn.transform.position);
                    var v = PointAimRules.SelectThrow(world, origin, surface, dimensions, pawn.CrewId, projectile.TwangMax,
                        gravity, samples, out _, out bool clamped);
                    if (clamped || !ThrowTrajectory.Simulate(world, origin, v, dimensions, gravity, true, 0, 0, 0,
                            pawn.CrewId, samples, out _, out end, out _) || !Standable(end) ||
                        Vector3.Distance(end.SurfacePoint, p) > 1.25f) continue;
                }
                else
                {
                    var v = PointAimRules.SelectJump(world, from, surface.Point, pawn.WorldHalfExtents, pawn.CrewId, samples);
                    if (!JumpRules.PredictLanding(world, from, v, pawn.WorldHalfExtents, pawn.CrewId, samples, out _,
                        out end, out _, out bool blocked) || blocked || !Standable(end) ||
                        Vector3.Distance(end.SurfacePoint, p) > .6f) continue;
                }
                screen = px;
                target = surface.Point;
                return true;
            }
            screen = default; target = default;
            return false;
        }

        static bool Standable(BallisticHit hit) => hit.Kind == BallisticHitKind.Floor ||
            (hit.Kind == BallisticHitKind.Obstacle && hit.Normal.y > .55f);

        static bool Project(Camera camera, Vector3 world, out Vector2 screen)
        {
            var px = camera.WorldToScreenPoint(world);
            Rect view = camera.pixelRect;
            screen = PixelScaleContract.ViewToZoomed((Vector2)px, view.center, Mathf.Max(1f, PixelartZoom.Current));
            // 对照轨的鼠标取显示设备的一格整数像素，而非由世界坐标反投的亚像素。
            // 取整后再按真实 UGUI 和地形首碰筛选；不固定世界落点、初速或动作结果。
            screen = new Vector2(Mathf.Round(screen.x), Mathf.Round(screen.y));
            return px.z > 0f && screen.x > 16 && screen.x < view.width - 16 &&
                screen.y > 30 && screen.y < view.height - 30 && !HitsUi(screen);
        }

        static Vector2 RemoteBoardPoint(Camera camera, Vector3 projectile)
        {
            Rect view = camera.pixelRect;
            Vector2 px = projectile;
            if (projectile.z > camera.nearClipPlane && view.Contains(px) && !HitsUi(px)) return px;
            // 这项生产操作的左键是战场指令，不要求点中弹体；避开所有 HUD / 非战场空间。
            foreach (var xy in new[] { new Vector2(.50f, .48f), new Vector2(.40f, .46f),
                new Vector2(.60f, .49f), new Vector2(.50f, .35f), new Vector2(.35f, .50f),
                new Vector2(.65f, .55f) })
            {
                px = view.min + Vector2.Scale(view.size, xy);
                if (!HitsUi(px)) return px;
            }
            throw new InvalidOperationException("找不到画幅内未被 HUD 覆盖的战场点击点。");
        }

        static bool HitsUi(Vector2 screen)
        {
            var events = EventSystem.current;
            var hits = new List<RaycastResult>();
            events.RaycastAll(new PointerEventData(events) { position = screen }, hits);
            return hits.Any(h => h.module is GraphicRaycaster);
        }

        static void PlayPointer(UncutUguiInput pointer, StandaloneInputModule ui, BattleInteractionController input,
            MethodInfo handler, Vector2 at)
        {
            Assert.IsFalse(HitsUi(at), $"游戏点按不能穿 UI: {Pixel(at)}");
            pointer.Position = at;
            ui.Process();
            object frozen = Intent.GetValue(input);
            try
            {
                // 只替代 legacy 鼠标原始采样。生产代码自行拾取、判定、执行，批处理不碰 OS。
                Intent.SetValue(input, new BattleIntentFrame
                {
                    PointerScreenPosition = at, PrimaryPressed = true, PrimaryHeld = true
                });
                handler.Invoke(input, null);
            }
            finally { Intent.SetValue(input, frozen); }
        }

        static void ClickHud(BattleHud hud, Canvas canvas, string name)
        {
            Canvas.ForceUpdateCanvases();
            var button = hud.GetComponentsInChildren<Button>(false).SingleOrDefault(b => b.name == name)
                ?? canvas.GetComponentsInChildren<Button>(false).SingleOrDefault(b => b.name == name);
            Assert.NotNull(button, $"HUD 控件未显示：{name}");
            Assert.IsTrue(button.IsInteractable(), $"HUD 控件不可用：{name}");
            var rect = (RectTransform)button.transform;
            var events = EventSystem.current;
            var pointer = new PointerEventData(events)
            {
                position = RectTransformUtility.WorldToScreenPoint(canvas.worldCamera, rect.TransformPoint(rect.rect.center)),
                button = PointerEventData.InputButton.Left, eligibleForClick = true, clickCount = 1
            };
            var hits = new List<RaycastResult>();
            events.RaycastAll(pointer, hits);
            Assert.IsNotEmpty(hits, $"HUD 点按未命中：{name}, {Pixel(pointer.position)}");
            pointer.pointerCurrentRaycast = pointer.pointerPressRaycast = hits[0];
            var top = hits[0].gameObject;
            Assert.AreSame(button.gameObject, ExecuteEvents.GetEventHandler<IPointerClickHandler>(top),
                $"HUD {name} 被 {top.name} 遮挡。");
            pointer.pointerPress = ExecuteEvents.ExecuteHierarchy(top, pointer, ExecuteEvents.pointerDownHandler);
            Assert.AreSame(button.gameObject, pointer.pointerPress);
            ExecuteEvents.Execute(pointer.pointerPress, pointer, ExecuteEvents.pointerUpHandler);
            ExecuteEvents.Execute(pointer.pointerPress, pointer, ExecuteEvents.pointerClickHandler);
        }

        static string Pixel(Vector2 p) => FormattableString.Invariant($"{p.x:F1},{p.y:F1}");
        static string Point(Vector3 p) => FormattableString.Invariant($"{p.x:F2},{p.y:F2},{p.z:F2}");
        static string Precise(Vector3 p) => FormattableString.Invariant($"{p.x:R},{p.y:R},{p.z:R}");
    }

    // 只替代 UGUI 采样所需的位置，使模块与战斗点击使用同一个离屏坐标。
    internal sealed class UncutUguiInput : BaseInput
    {
        internal Vector2 Position { get; set; }
        public override Vector2 mousePosition => Position;
        public override bool GetMouseButtonDown(int button) => false;
        public override bool GetMouseButtonUp(int button) => false;
        public override bool GetMouseButton(int button) => false;
        public override Vector2 mouseScrollDelta => Vector2.zero;
        public override float GetAxisRaw(string axisName) => 0f;
        public override bool GetButtonDown(string buttonName) => false;
    }
}
