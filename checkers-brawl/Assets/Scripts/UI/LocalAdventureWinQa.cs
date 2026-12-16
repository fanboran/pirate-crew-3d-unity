#if PC3D_WIN_ADVENTURE_QA && UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using CheckersBrawl.Battle;
using CheckersBrawl.Battle.Levels;
using CheckersBrawl.Combat;
using CheckersBrawl.Core;
using CheckersBrawl.Data;
using CheckersBrawl.Rendering.Pixelart;
using CheckersBrawl.Roguelike;
using CheckersBrawl.UI.Controls;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.Scripting;
using UnityEngine.UI;

namespace CheckersBrawl.UI
{
    /// <summary>仅内部 Windows QA 构建存在。从玩家入口验证首战与主动撤退重开，不代改战局。</summary>
    [Preserve]
    internal sealed class LocalAdventureWinQa : MonoBehaviour
    {
        const string Flag = "-duelAdventureProbe";
        const string Prefix = "[AdventureWinQA]";
        const int GuardExit = 45, ProbeExit = 46;
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        static readonly FieldInfo Intent = typeof(BattleInteractionController).GetField("_intent", Private);
        static readonly MethodInfo Pick = typeof(BattleInteractionController).GetMethod("PickTeamCharacter", Private);
        static readonly MethodInfo Select = typeof(BattleInteractionController).GetMethod("HandleSelectionInput", Private);
        static readonly MethodInfo Point = typeof(BattleInteractionController).GetMethod("HandlePointAimOperation", Private);
        static readonly MethodInfo Surface = typeof(BattleInteractionController).GetMethod("TryPickPointAimSurface", Private);

        static string _saveRoot;
        readonly List<RaycastResult> _hits = new();
        bool _failed;
        string _stage;
        string _targetError;
        float _deadline;

        [Preserve, GameBootstrap(GameBootstrapPhase.ResetStatics, order: -400)]
        static void Prepare()
        {
            // QA 玩家包连缺参也不能走默认存档。此阶段在 SaveManager.Awake 和第一个场景之前。
            try
            {
                if (!CommandLineOptions.Has(Flag) || !LocalDuel.IsMenuProbe ||
                    !LocalDuel.TryGet(out string key, out int level) || level != 1 ||
                    !key.StartsWith("check-adventure-", StringComparison.Ordinal) ||
                    key.Length == "check-adventure-".Length || CommandLineOptions.Has("-nographics"))
                    throw new InvalidOperationException("requires batch, graphics, -duelProbe -duelFromMenu -duelAdventureProbe -bootBattle 1 and a check-adventure key");

                string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                if (string.IsNullOrWhiteSpace(local)) throw new InvalidOperationException("missing LocalApplicationData");
                string baseDir = Path.GetFullPath(Path.Combine(local, "CheckersBrawl", "Duels"));
                string root = Path.GetFullPath(LocalDuel.Folder(key));
                if (!string.Equals(Path.GetDirectoryName(root), baseDir, StringComparison.OrdinalIgnoreCase) ||
                    !Path.GetFileName(root).StartsWith("match-" + key + "-", StringComparison.Ordinal) ||
                    Directory.Exists(root) || File.Exists(root) || Reparse(baseDir) || Reparse(Path.GetDirectoryName(baseDir)))
                    throw new InvalidOperationException("isolated check root is not a fresh local directory");

                _saveRoot = Path.Combine(root, "saves");
                Debug.Log($"{Prefix} guard=isolated_before_save output={root}");
            }
            catch (Exception e) { Abort("refused_before_save", e.Message); }
        }

        static bool Reparse(string path) => Directory.Exists(path) &&
            (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;

        static void Abort(string stage, string reason)
        {
            string line = $"{Prefix} {stage} reason={reason}";
            Console.Error.WriteLine(line);
            Debug.LogError(line);
            // Application.Quit 等到本帧结束，不能阻止 GameEntryPoint 接着创建 SaveManager。
            Environment.Exit(GuardExit);
        }

        [Preserve, GameBootstrap(GameBootstrapPhase.Initialize, order: 91)]
        static void Install()
        {
            var loader = SceneLoader.Instance;
            var oldMenu = loader != null ? loader.GetComponent<LocalDuelMenuProbe>() : null;
            if (_saveRoot == null || SaveManager.Instance == null || oldMenu == null ||
                !string.Equals(SaveManager.Instance.SaveRootPath, _saveRoot, StringComparison.OrdinalIgnoreCase) ||
                !Directory.Exists(_saveRoot))
            {
                Abort("installation_refused", "isolated root was not installed or stock menu probe did not load");
                return;
            }
            // 正式 free-battle 探针的 Initialize 90 已完成，场景还未开始，它没有收到 Start。
            oldMenu.enabled = false;
            loader.gameObject.AddComponent<LocalAdventureWinQa>();
        }

        IEnumerator Start()
        {
            _deadline = Time.realtimeSinceStartup + 105f;
            var chain = new Stack<IEnumerator>();
            chain.Push(VerifyAdventure());
            while (!_failed && chain.Count != 0)
            {
                object value = null;
                var step = chain.Peek();
                try
                {
                    if (step.MoveNext()) value = step.Current;
                    else chain.Pop();
                }
                catch (Exception e)
                {
                    Fail(e is TargetInvocationException x && x.InnerException != null ? x.InnerException.Message : e.Message);
                }
                if (_failed) break;
                if (value is IEnumerator next) chain.Push(next);
                else if (chain.Count != 0 && ReferenceEquals(step, chain.Peek())) yield return value;
            }
            while (chain.Count != 0)
                if (chain.Pop() is IDisposable d) d.Dispose();
        }

        void Update()
        {
            if (!_failed && _deadline > 0f && Time.realtimeSinceStartup >= _deadline)
                Fail("whole workflow exceeded wall-clock budget");
        }

        void Fail(string reason)
        {
            if (_failed) return;
            _failed = true;
            Debug.LogError($"{Prefix} success=false stage={_stage} reason={reason}; " +
                $"scene={SceneManager.GetActiveScene().name} history={SceneLoader.Instance?.StackDepth}");
            Application.Quit(ProbeExit);
        }

        static void Need(bool ok, string reason)
        {
            if (!ok) throw new InvalidOperationException(reason);
        }

        static bool At(string scene, int history) => SceneLoader.Instance != null &&
            !SceneLoader.Instance.IsLoading && SceneLoader.Instance.StackDepth == history &&
            SceneManager.GetActiveScene().name == scene;

        IEnumerator Wait(string stage, Func<bool> ready, float seconds = 15f)
        {
            _stage = stage;
            float end = Time.realtimeSinceStartup + seconds;
            while (!ready())
            {
                Need(Time.realtimeSinceStartup < end, "timeout; " + _targetError);
                yield return null;
            }
            Debug.Log($"{Prefix} verified {stage}");
        }

        static Button Named(string name) => GameObject.Find(name)?.GetComponent<Button>();
        static T Field<T>(object owner, string field) where T : class =>
            owner?.GetType().GetField(field, Private)?.GetValue(owner) as T;

        IEnumerator VerifyAdventure()
        {
            Need(Intent != null && Pick != null && Select != null && Point != null && Surface != null,
                "player input handlers missing in QA build");
            yield return Wait("main menu scene/history=0", () => At(SceneNames.MainMenu, 0));
            Need(!PendingLevel.TryGetPending(out _) && !RoguelikeRunApi.HasPlayerRun &&
                !RoguelikeRunApi.BattleRequested && RoguelikeRunApi.LastBattle == null, "preset map or stale run at main menu");
            yield return Click("main.BattleButton", () => Named("BattleButton"));
            yield return Wait("level list scene/history=1", () => At(SceneNames.LevelSelect, 1));

            string initialUnlocks = RoguelikeRunApi.SaveUnlocks();
            yield return Click("level.EnterRunBattle", () => Named("EnterRunBattle"), true);
            yield return Wait("first battle scene/history=2", () => At(SceneNames.Battle, 2));
            var battle = FindObjectOfType<BattleController>();
            var input = FindObjectOfType<BattleInteractionController>();
            var hud = FindObjectOfType<BattleHud>();
            var run = RoguelikeRunApi.Run;
            Need(battle != null && input != null && hud != null && FreshBattle(battle, run), "first battle is not a fresh player adventure");
            yield return Wait("first roster resting", () => Grounded(battle) && battle.CurrentTeam == battle.GetTeam(0));
            Debug.Log($"{Prefix} adventure_first map={battle.LevelNumber} seed={run.Seed} chapter={run.CurrentChapter} floor={run.CurrentLevel}");

            int redShots = 0, blueActions = 0, finishes = 0;
            MatchOutcome outcome = default;
            void Act(ActionSelectedPayload action)
            {
                if (action.TeamIndex == 0 && action.Kind == BattleActionKind.UseWeapon) redShots++;
                if (action.TeamIndex == 1 && action.Kind != BattleActionKind.EndGo) blueActions++;
                Debug.Log($"{Prefix} action team={action.TeamIndex} unit={action.CrewId} kind={action.Kind}");
            }
            void Finish(MatchFinishedPayload evt)
            {
                finishes++;
                outcome = (MatchOutcome)evt.Outcome;
                Debug.Log($"{Prefix} result={outcome} player_conceded={battle.PlayerConcededRun}");
            }
            EventBus.Subscribe(BattleEvents.ActionSelected, Act);
            EventBus.Subscribe(BattleEvents.MatchFinished, Finish);
            try
            {
                yield return ActAsPlayer(battle, input);
                Need(redShots == 1 && (battle.AllProjectiles.Any(p => p != null) || battle.IsAnythingActive()),
                    "player pointer did not launch one real action");
                yield return Wait("CPU real response then red regains input", () => finishes > 0 ||
                    (blueActions > 0 && battle.CurrentTeam == battle.GetTeam(0) && !battle.IsAnythingActive()), 40f);
                Need(blueActions > 0 && finishes == 0, "requires a live response before retreat; cannot claim natural battle result as retreat");
                Need(!input.IsOperationActive && !BattleApi.IsPaused, "can't test escape while operation is unresolved");

                if (input.SelectedCharacter != null)
                    Need(input.HandleEscape() && input.SelectedCharacter == null && !BattleUiBridge.ConfirmDialogOpen,
                        "Esc from selected state did not clear selection first");
                Need(input.HandleEscape(), "live battle Esc handler did not consume escape");
                yield return Wait("Esc retreat modal", () => BattleUiBridge.ConfirmDialogOpen && BattleApi.IsPaused);
                Need(UiTextUtil.GetText(Field<MaskableGraphic>(hud, "confirmMessage")) == UiStrings.RunConcedeConfirm,
                    "not the actual adventure retreat confirmation");
                yield return Click("retreat.cancel", () => Field<Button>(hud, "confirmCancelButton"));
                Need(!BattleUiBridge.ConfirmDialogOpen && !BattleApi.IsPaused && finishes == 0 && !run.RunComplete &&
                    ReferenceEquals(run, RoguelikeRunApi.Run), "cancel didn't resume the same run");
                Need(input.HandleEscape() && BattleUiBridge.ConfirmDialogOpen, "Esc did not reopen retreat confirmation");
                yield return Click("retreat.confirm", () => Field<Button>(hud, "confirmOkButton"));
                yield return Wait("real retreat settlement", () => finishes > 0 &&
                    Field<Button>(hud, "settlementBackButton")?.isActiveAndEnabled == true);

                var settled = RoguelikeRunApi.LastBattle;
                Need(finishes == 1 && outcome == MatchOutcome.LevelFailed && battle.PlayerConcededRun &&
                    battle.IsMatchOver && run.RunFailed && run.RunComplete && NoOffers(run) && settled != null &&
                    settled.ReviveQuotaSpent == 0 && initialUnlocks == RoguelikeRunApi.SaveUnlocks(),
                    "retreat was not a single explicit concession without old rewards or quota charge");
                Need(UiTextUtil.GetText(Field<MaskableGraphic>(hud, "settlementTitleText")) == UiStrings.RunConcededTitle,
                    "adventure did not label this an explicit concession");
                yield return Click("settlement.Back", () => Field<Button>(hud, "settlementBackButton"));
                yield return Wait("return to level list/history=1", () => At(SceneNames.LevelSelect, 1));
                Need(Named("VisitWorkshop") == null && Named("LootArmorShell") == null &&
                    !RoguelikeRunApi.BattleRequested && NoOffers(run), "old route, workshop or reward leaked into start page");
                yield return Click("level.EnterRunBattle again", () => Named("EnterRunBattle"), true);
                yield return Wait("second battle scene/history=2", () => At(SceneNames.Battle, 2));
                var again = FindObjectOfType<BattleController>();
                var fresh = RoguelikeRunApi.Run;
                Need(!ReferenceEquals(fresh, run) && !ReferenceEquals(battle, again) && fresh != null &&
                    fresh.Seed != run.Seed && FreshBattle(again, fresh), "restart retained the old run, battle, seed or offers");
                yield return Wait("second roster resting", () => Grounded(again) && again.CurrentTeam == again.GetTeam(0));
                Need(initialUnlocks == RoguelikeRunApi.SaveUnlocks(), "restarting changed persistent unlock choices");
                Debug.Log($"{Prefix} success=true result=conceded_not_cleared red_actions={redShots} blue_actions={blueActions} " +
                    $"old_seed={run.Seed} new_seed={fresh.Seed} map={again.LevelNumber} fresh_run=true");
                _deadline = 0f;
                Application.Quit(0);
            }
            finally
            {
                EventBus.Unsubscribe(BattleEvents.ActionSelected, Act);
                EventBus.Unsubscribe(BattleEvents.MatchFinished, Finish);
            }
        }

        static bool NoOffers(RoguelikeRunState r) => !r.HasPendingLoot && !r.HasPendingRoute && !r.WorkshopPending;

        static bool FreshBattle(BattleController battle, RoguelikeRunState run)
        {
            if (battle == null || run == null || !battle.IsPlayerRunBattle || battle.IsMatchOver ||
                battle.PlayerConcededRun || battle.GetTeam(0).AiControlled || !battle.GetTeam(1).AiControlled ||
                !RoguelikeRunApi.HasPlayerRun || RoguelikeRunApi.BattleRequested || RoguelikeRunApi.LastBattle != null ||
                battle.LevelNumber != run.CurrentMapNumber || run.CurrentChapter != 1 || run.CurrentLevel != 1 ||
                run.ReviveQuota != RoguelikeRules.InitialReviveQuota || run.PieceCount != RoguelikeRules.InitialPieceCount ||
                run.RunComplete || run.RunFailed || !NoOffers(run)) return false;
            var expected = RoguelikeRunState.CreateNewRun(run.Seed);
            return run.Pieces.Select(p => p.Id).SequenceEqual(expected.Pieces.Select(p => p.Id)) &&
                run.Pieces.All(p => p.Attachments.Count == 0) &&
                run.Weapons.Select(w => (w.InstanceId, w.OwnerPieceId, w.WeaponId, w.AmmoRemaining))
                    .SequenceEqual(expected.Weapons.Select(w => (w.InstanceId, w.OwnerPieceId, w.WeaponId, w.AmmoRemaining)));
        }

        static bool Grounded(BattleController b) => b != null && b.AllCrews.Count > 0 &&
            b.AllCrews.All(c => c != null && c.IsGrounded && c.Alive) && !b.IsAnythingActive();

        IEnumerator ActAsPlayer(BattleController battle, BattleInteractionController input)
        {
            _stage = "real board pointer";
            var camera = Camera.main;
            var es = EventSystem.current;
            var ui = es != null ? es.GetComponent<StandaloneInputModule>() : null;
            Need(camera != null && ui != null && input.ActiveAimMode == AimMode.Point,
                "camera, stock UGUI input, or default point aiming unavailable");
            var old = ui.inputOverride;
            var pointer = es.gameObject.AddComponent<AdventureQaPointer>();
            ui.inputOverride = pointer;
            try
            {
                CrewBase actor = null;
                Vector2 seat = default;
                WeaponId item = default;
                foreach (var pawn in battle.GetTeam(0).Characters)
                {
                    if (!Project(camera, pawn.transform.position, out seat) ||
                        !ReferenceEquals(Pick.Invoke(input, new object[] { seat }), pawn)) continue;
                    var held = new[] { WeaponId.Cannonball, WeaponId.Dynamite, WeaponId.Banana }
                        .Where(id => pawn.Inventory.CountUses(id) > 0).ToArray();
                    if (held.Length == 0) continue;
                    actor = pawn;
                    item = held[0];
                    break;
                }
                Need(actor != null, "no owned standard projectile on a visible red seat");
                PressBoard(Select, input, ui, pointer, seat);
                Need(input.SelectedCharacter == actor, "screen pointer did not select its real red seat");
                Debug.Log($"{Prefix} player_selected unit={actor.CrewId} screen={seat}");
                yield return Click("battle.stock." + item, () => Named("WeaponCell_" + item));
                Need(input.IsOperationActive && input.OperationIsWeapon && input.CurrentWeaponId == item,
                    "stock wasn't equipped by HUD");
                for (int i = 0; i < 5; i++) yield return null;
                Need(FindPoint(camera, battle, input, actor, out Vector2 at), "could not ray-pick a real world target");
                input.ReviewPointAimScreenPosition = at;
                yield return Wait("live trajectory preview", () => input.AimImpactHit.Kind != BallisticHitKind.None, 4f);
                int ammo = actor.Inventory.CountUses(item);
                Debug.Log($"{Prefix} player_aim unit={actor.CrewId} item={item} screen={at} world={input.AimTarget}");
                PressBoard(Point, input, ui, pointer, at);
                Need(actor.WeaponFired && input.State == InteractionState.Executing &&
                    (ammo == int.MaxValue || actor.Inventory.CountUses(item) == ammo - 1),
                    "real target click did not execute or pay for its item");
            }
            finally
            {
                input.ReviewPointAimScreenPosition = null;
                ui.inputOverride = old;
                Destroy(pointer);
            }
        }

        void PressBoard(MethodInfo operation, BattleInteractionController input, StandaloneInputModule ui,
            AdventureQaPointer pointer, Vector2 at)
        {
            Need(!UiAt(at), "world pointer obstructed by a real UI raycast");
            pointer.At = at;
            ui.Process();
            object previous = Intent.GetValue(input);
            try
            {
                Intent.SetValue(input, new BattleIntentFrame
                {
                    PointerScreenPosition = at, PrimaryPressed = true, PrimaryHeld = true
                });
                operation.Invoke(input, null);
            }
            finally { Intent.SetValue(input, previous); }
        }

        bool FindPoint(Camera camera, BattleController battle, BattleInteractionController input, CrewBase actor, out Vector2 at)
        {
            var foe = battle.GetTeam(1).Characters.OrderBy(c => (c.PhysicsCenter - actor.PhysicsCenter).sqrMagnitude).First();
            foreach (var target in battle.GetTeam(1).Characters.Where(c => c.Alive)
                .OrderBy(c => (c.PhysicsCenter - actor.PhysicsCenter).sqrMagnitude))
                if (TrySurface(camera, input, target.PhysicsCenter, out at)) return true;
            // 没有可见蓝棋时，让普通玩家朝最近敌人一侧的真实可见地面出手；不移动镜头或棋子。
            Vector3 ahead = foe.PhysicsCenter - actor.PhysicsCenter;
            ahead.y = 0;
            if (ahead.sqrMagnitude < .001f) ahead = Vector3.forward;
            Vector3 from = actor.PhysicsCenter;
            var terrain = battle.PhysicsWorld.TerrainCollision;
            foreach (float dist in new[] { 6f, 8f, 4f })
            foreach (float angle in new[] { 0f, 25f, -25f, 60f, -60f, 90f, -90f })
            {
                var target = from + Quaternion.Euler(0f, angle, 0f) * ahead.normalized * dist;
                if (terrain.SampleTopY(target.x, target.z, from.y + 4f, out target.y) &&
                    TrySurface(camera, input, target, out at)) return true;
            }
            at = default;
            return false;
        }

        bool TrySurface(Camera camera, BattleInteractionController input, Vector3 world, out Vector2 at)
        {
            if (!Project(camera, world, out at)) return false;
            var args = new object[] { at, default(PointAimSurface) };
            return (bool)Surface.Invoke(input, args) && args[1] is PointAimSurface p && !p.Water &&
                Vector3.Distance(p.Point, world) < 1.6f;
        }

        bool Project(Camera camera, Vector3 world, out Vector2 at)
        {
            Vector3 p = camera.WorldToScreenPoint(world);
            Rect view = camera.pixelRect;
            at = PixelScaleContract.ViewToZoomed((Vector2)p, view.center, Mathf.Max(1f, PixelartZoom.Current));
            return p.z > 0f && at.x > view.xMin + 12f && at.x < view.xMax - 12f &&
                at.y > view.yMin + 18f && at.y < view.yMax - 18f && !UiAt(at);
        }

        bool UiAt(Vector2 at)
        {
            var es = EventSystem.current;
            _hits.Clear();
            es.RaycastAll(new PointerEventData(es) { position = at }, _hits);
            return _hits.Any(hit => hit.module is GraphicRaycaster);
        }

        IEnumerator Click(string stage, Func<Button> find, bool scroll = false)
        {
            _stage = stage;
            _targetError = "button unavailable";
            bool adjusted = false;
            float end = Time.realtimeSinceStartup + 12f;
            while (Time.realtimeSinceStartup < end)
            {
                Button b = find();
                if (b != null && b.isActiveAndEnabled && b.IsInteractable())
                {
                    Canvas.ForceUpdateCanvases();
                    if (scroll && !adjusted && b.GetComponentInParent<AseView>() is AseView view && view.Viewport != null)
                    {
                        var r = (RectTransform)b.transform;
                        float y = view.Viewport.InverseTransformPoint(r.TransformPoint(r.rect.center)).y;
                        view.SetViewScroll(view.ViewScroll + new Vector2Int(0, Mathf.RoundToInt(view.Viewport.rect.center.y - y)));
                        adjusted = true;
                        yield return null;
                        continue;
                    }
                    if (RaycastClick(b))
                    {
                        Debug.Log($"{Prefix} clicked {stage}");
                        yield break;
                    }
                }
                yield return null;
            }
            throw new InvalidOperationException("real UI button did not receive the pointer: " + _targetError);
        }

        bool RaycastClick(Button button)
        {
            var r = (RectTransform)button.transform;
            var canvas = r.GetComponentInParent<Canvas>();
            var es = EventSystem.current;
            if (canvas == null || es == null) return false;
            Camera cam = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            Vector2 at = RectTransformUtility.WorldToScreenPoint(cam, r.TransformPoint(r.rect.center));
            var ev = new PointerEventData(es)
            {
                button = PointerEventData.InputButton.Left, position = at, pressPosition = at, eligibleForClick = true
            };
            _hits.Clear();
            es.RaycastAll(ev, _hits);
            var hit = _hits.Count != 0 ? _hits[0].gameObject : null;
            _targetError = $"screen={at} top={(hit == null ? "none" : hit.name)}";
            if (hit == null || ExecuteEvents.GetEventHandler<IPointerClickHandler>(hit) != button.gameObject) return false;
            ev.pointerCurrentRaycast = ev.pointerPressRaycast = _hits[0];
            ev.pointerPress = ExecuteEvents.ExecuteHierarchy(hit, ev, ExecuteEvents.pointerDownHandler);
            if (ev.pointerPress != button.gameObject) return false;
            ExecuteEvents.Execute(ev.pointerPress, ev, ExecuteEvents.pointerUpHandler);
            return ExecuteEvents.Execute(ev.pointerPress, ev, ExecuteEvents.pointerClickHandler);
        }
    }

    [Preserve]
    internal sealed class AdventureQaPointer : BaseInput
    {
        internal Vector2 At { get; set; }
        public override Vector2 mousePosition => At;
        public override Vector2 mouseScrollDelta => Vector2.zero;
        public override bool GetMouseButton(int button) => false;
        public override bool GetMouseButtonDown(int button) => false;
        public override bool GetMouseButtonUp(int button) => false;
        public override float GetAxisRaw(string axisName) => 0f;
        public override bool GetButtonDown(string buttonName) => false;
    }
}
#endif
