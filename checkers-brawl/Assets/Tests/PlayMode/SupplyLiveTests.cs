using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using CheckersBrawl.Battle;
using CheckersBrawl.Battle.Levels;
using CheckersBrawl.Core;
using CheckersBrawl.Data;
using CheckersBrawl.Rendering.Pixelart;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace CheckersBrawl.Tests
{
    public class SupplyLiveTests
    {
        BattleController _battle;
        BattleInteractionController _interaction;
        AimMode _oldMode;
        readonly List<WeaponId> _shown = new List<WeaponId>();
        readonly List<WeaponId> _received = new List<WeaponId>();
        CrewBase _claimant;
        int _opens, _grants;

        [SetUp]
        public void Before()
        {
            _oldMode = AimSettings.Mode;
            AimSettings.SetCached(AimMode.Point);
            HeadlessFrustumNoise.Suppress();
        }

        [TearDown]
        public void After()
        {
            if (_interaction != null) _interaction.ReviewPointAimWorldTarget = null;
            AimSettings.SetCached(_oldMode);
            BattleApi.ForceResume();
            PendingLevel.ClearPending();
        }

        static IEnumerator Until(Func<bool> done, string reason, float seconds = 7f)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (!done())
            {
                if (Time.realtimeSinceStartup > end) Assert.Fail(reason);
                yield return null;
            }
        }

        IEnumerator Load(int level)
        {
            _shown.Clear();
            _received.Clear();
            _opens = _grants = 0;
            _claimant = null;
            Assert.IsTrue(PendingLevel.SetPending(level));
            yield return SceneManager.LoadSceneAsync(SceneNames.Battle);
            _battle = Object.FindObjectOfType<BattleController>();
            _interaction = Object.FindObjectOfType<BattleInteractionController>();
            Assert.AreEqual(level, _battle.LevelNumber);
            _battle.GetTeam(0).AiControlled = _battle.GetTeam(1).AiControlled = false;
            var drop = _battle.Supplies;
            Assert.NotNull(drop);
            drop.Revealed += (actor, items) =>
            {
                _claimant = actor;
                _opens++;
                _shown.AddRange(items);
            };
            drop.Received += (actor, items) =>
            {
                _grants++;
                _received.AddRange(items);
            };
            yield return Until(() => drop.Resting, "等待实体落稳超时 L" + level);
            Assert.AreEqual(0, _opens, "未碰触前不能发奖");
            Assert.AreEqual(0, _grants);
        }

        [UnityTest] public IEnumerator L01_ContactKeepsCollectorAndCanUseLoot() => RealContact(1, true);
        [UnityTest] public IEnumerator L05_SunfallSupply() => RealContact(5);
        [UnityTest] public IEnumerator L06_IceSupply() => RealContact(6);
        [UnityTest] public IEnumerator L07_RainSupply() => RealContact(7);
        [UnityTest] public IEnumerator L08_InkSupply() => RealContact(8);
        [UnityTest] public IEnumerator L09_HallSupply() => RealContact(9);
        [UnityTest] public IEnumerator L11_SandSupply() => RealContact(11);

        [UnityTest]
        public IEnumerator L08_UntouchedSealedCrateSurvivesMoreThanEightTeamTurns()
        {
            if (Environment.GetEnvironmentVariable("PC3D_WORLD_FIXES") != "1") Assert.Ignore("设置 PC3D_WORLD_FIXES=1");
            yield return Load(8);
            var original = Object.FindObjectOfType<SupplyCrateBody>();
            var turn = Object.FindObjectOfType<TurnManager>();
            var floor = _battle.Supplies.Floor;
            for (int i = 0; i < 10; i++)
            {
                int team = _battle.CurrentTeam.TeamIndex;
                turn.RequestEndTurn();
                Assert.AreNotEqual(team, _battle.CurrentTeam.TeamIndex, "必须确实经过交接而非修改时钟字段。");
                for (int tick = 0; tick < 5; tick++) yield return new WaitForFixedUpdate();
                Assert.AreSame(original, Object.FindObjectOfType<SupplyCrateBody>(), "密封箱不能随回合老化消失或被换箱。");
                Assert.IsTrue(_battle.Supplies.Resting);
                Assert.That(Vector3.Distance(floor, _battle.Supplies.Floor), Is.LessThan(.06f));
            }
            Assert.AreEqual(0, _opens);
            Assert.AreEqual(0, _grants);
        }

        IEnumerator RealContact(int level, bool record = false)
        {
            yield return Load(level);
            var drop = _battle.Supplies;
            var floor = drop.Floor;
            Assert.IsTrue(drop.TryJump(_battle.GetTeam(0), out var red), "红队被放到单边够不到的箱位 L" + level);
            var actor = _battle.AllCrews.Single(c => c.CrewId == red.CrewId);
            bool blueCanJump = _battle.GetTeam(1).Characters.Any(c =>
                SupplyLandingRules.TryPlanJump(_battle.PhysicsWorld, new SupplyLandingRules.Actor(
                    c.CrewId, 1, c.PhysicsCenter, c.WorldHalfExtents), floor, out _));
            Assert.IsTrue(blueCanJump, "对方没有真实争夺机会 L" + level);
            var before = new Dictionary<WeaponId, int>();
            foreach (WeaponId id in Enum.GetValues(typeof(WeaponId))) before[id] = actor.Inventory.CountUses(id);

            Assert.IsTrue(_interaction.SelectUnit(actor));
            BattleApi.SelectThrowSelf();
            Assert.IsTrue(BattleApi.Selection.IsOperationActive);
            if (level == 1)
            {
                var camera = Camera.main;
                var mid = new Vector2(camera.pixelWidth, camera.pixelHeight) * .5f;
                Vector2 view = camera.WorldToScreenPoint(drop.Center);
                var screen = PixelScaleContract.ViewToZoomed(view, mid, Mathf.Max(1, PixelartZoom.Current));
                object[] args = { screen, Vector3.zero };
                var read = typeof(BattleInteractionController).GetMethod("TryResolveAimTarget",
                    BindingFlags.NonPublic | BindingFlags.Instance);
                Assert.NotNull(read);
                Assert.IsTrue((bool)read.Invoke(_interaction, args));
                Assert.Less(Vector3.Distance(floor, (Vector3)args[1]), .05f,
                    "点到 3D 箱体不应瞄向它背后的地面");
            }
            _interaction.ReviewPointAimWorldTarget = floor;
            yield return Until(() => (_interaction.AimTarget - floor).sqrMagnitude < .001f, "未接收指定跳点");
            if (record || level == 6 || level == 7) yield return DemoCapture.Observe("11-sealed-" + level);
            if (record)
            {
                yield return DemoCapture.Sequence("12-collect", 83, frame =>
                {
                    if (frame == 4) BattleApi.ConfirmOperation();
                });
            }
            else BattleApi.ConfirmOperation();

            yield return Until(() => _grants == 1 && BattleApi.Selection.IsSelectedIdle,
                $"L{level} 跳落未触发真实入库并交还操作，请查实箱与预测位置");
            Assert.AreSame(actor, _claimant);
            Assert.AreEqual(1, _opens);
            Assert.AreEqual(1, _grants);
            Assert.That(_shown.Count, Is.InRange(1, 3));
            CollectionAssert.AreEqual(_shown, _received);
            Assert.IsFalse(drop.Busy || drop.Armed);
            Assert.AreEqual(actor.CrewId, BattleApi.Selection.Unit.CrewId);
            Assert.IsTrue(actor.CurrentAction.CanShoot);
            foreach (var id in _shown.Distinct())
            {
                int addedUses = actor.Inventory.CountUses(id) - before[id];
                Assert.GreaterOrEqual(addedUses, _shown.Count(w => w == id));
                Assert.AreEqual(actor.Inventory.CountUses(id), BattleApi.Selection.Unit.RemainingUses(id));
                Assert.IsTrue(WeaponAvailability.IsPlayable(id));
            }
            Debug.Log($"[LiveDrop] L{level} crew={actor.CrewId} floor={floor} received={string.Join(",", _shown)} " +
                      $"contacts={_opens} awards={_grants} standing={actor.IsGrounded} shoot={actor.CurrentAction.CanShoot}");
            _interaction.ReviewPointAimWorldTarget = null;
            if (!record) yield break;
            yield return DemoCapture.Observe("13-after-pickup");
            var one = _shown[0];
            int uses = actor.Inventory.CountUses(one);
            Assert.IsTrue(BattleApi.SelectWeapon((int)one));
            if (_interaction.IsPlacementActive)
            {
                Assert.IsTrue(BattlePlacementPlayModeTests.PlaceNear(_battle, _interaction, floor, 1.7f, 7f, out _),
                    "新领搭建物必须能在合法地面落下");
                Assert.AreEqual(uses - 1, actor.Inventory.CountUses(one));
                Assert.IsTrue(_interaction.FinishPlacementGroup());
                yield break;
            }
            if (FieldWeaponRules.Handles(one))
            {
                // 战略动作允许无有效敌方落点；选择与撤回绝不能误扣。有效落点实际扣费另由场地用例覆盖。
                Assert.AreEqual(OperationModuleKind.FieldTarget, _interaction.CurrentModule);
                BattleApi.CancelOperation();
                Assert.AreEqual(uses, actor.Inventory.CountUses(one));
                yield break;
            }
            var target = _battle.GetTeam(1).Characters.First(c => c.Alive);
            _interaction.ReviewPointAimWorldTarget = target.transform.position;
            yield return Until(() => BattleApi.Selection.IsOperationActive && _interaction.AimFlightSeconds > 0,
                "未进入道具操作");
            yield return null;
            BattleApi.ConfirmOperation();
            Assert.AreEqual(uses - 1, actor.Inventory.CountUses(one));
            Assert.IsTrue(actor.WeaponFired);
            Assert.Greater(_battle.AllProjectiles.Count, 0);
            var children = _battle.AllProjectiles.SelectMany(o => o.GetComponentsInChildren<Transform>(true)).ToList();
            if (one == WeaponId.Banana || one == WeaponId.Dynamite)
                Assert.IsTrue(children.Any(o => o.name.Contains(one == WeaponId.Banana ?
                    "SpringBananaFlight" : "DynamiteAlertWindchime")), $"实战没有对应的模型 {one}");
            Debug.Log($"[LiveDrop] L{level} used={one} count={uses}->{actor.Inventory.CountUses(one)}");
        }

        [UnityTest]
        public IEnumerator L01_PassingDoesNotStallAndAIWithAnAttackMayIgnoreTheCrate()
        {
            yield return Load(1);
            var red = _battle.GetTeam(0);
            var blue = _battle.GetTeam(1);
            var drop = _battle.Supplies;
            Assert.That(drop.Resting && drop.TryJump(red, out _), Is.True, "通过的不是一张没有可争目标的空棋盘");
            yield return PassAndRejectRepeatedSelections(red, blue);

            Assert.IsTrue(drop.TryJump(blue, out var feasible), "蓝队有箱路，但不是非跳不可");
            ActionSelectedPayload? first = null;
            int redHits = 0;
            void ObserveAction(ActionSelectedPayload e)
            {
                if (e.TeamIndex == 1 && !first.HasValue) first = e;
            }
            void ObserveHit(CrewDamagedPayload e)
            {
                if (e.TeamIndex == 0 && e.Damage > 0f) redHits++;
            }
            EventBus.Subscribe(BattleEvents.ActionSelected, ObserveAction);
            EventBus.Subscribe(BattleEvents.CrewDamaged, ObserveHit);
            try
            {
                blue.AiControlled = true;
                yield return Until(() => first.HasValue, "有有效攻击的对手不应在交接后空等");
                Assert.That(first.Value.Kind, Is.EqualTo(BattleActionKind.UseWeapon),
                    "两边原装开局：确有好炮时合法首动作是开火，不为存在密封箱就覆盖");
                yield return Until(() => redHits > 0, "对手必须真的击中红棋，不是误把一个随机动作认成出手", 8f);
                Assert.AreEqual(0, _opens, "这次开火没有替代成抢箱");
                Assert.AreEqual(0, _grants);
                Debug.Log($"[SupplyAiChoice] L1 drop={drop.Floor:F2} availableJump={feasible.CrewId} " +
                          $"blueAttack={first.Value.CrewId} redHits={redHits}");
                yield return Until(() => _battle.CurrentTeam == red || _battle.IsMatchOver,
                    "蓝队合法出手后不能卡在等待玩家", 14f);
            }
            finally
            {
                EventBus.Unsubscribe(BattleEvents.ActionSelected, ObserveAction);
                EventBus.Unsubscribe(BattleEvents.CrewDamaged, ObserveHit);
            }
        }

        [UnityTest]
        public IEnumerator L08_SupplyIsWorthTheJumpAndTheAIReallyBanksIt()
        {
            yield return Load(8);
            var red = _battle.GetTeam(0);
            var blue = _battle.GetTeam(1);
            var drop = _battle.Supplies;
            Vector3 landing = drop.Floor;
            Assert.IsTrue(drop.TryJump(red, out _), "实际浅岸箱需要红蓝都有合法起跳路线");
            foreach (CrewBase actor in blue.Characters)
                GiveBuildOnlyTestLoadout(actor);
            yield return PassAndRejectRepeatedSelections(red, blue);

            Assert.IsTrue(drop.TryJump(blue, out var path), $"L8 实体箱无法从蓝方够到 @{landing:F2}");
            var target = blue.Characters.Single(c => c.CrewId == path.CrewId);
            var before = Enum.GetValues(typeof(WeaponId)).Cast<WeaponId>()
                .ToDictionary(id => id, id => target.Inventory.CountUses(id));
            var here = target.PhysicsCenter;
            var actorList = blue.Characters.Where(c => c.Alive)
                .Select(c => new BattleAiActor(c.CrewId, c.transform.position, c.PhysicsCenter, c.WorldHalfExtents,
                    c.Inventory, c.IsGrounded && c.CurrentAction.CanThrow,
                    c.CurrentAction.CanShoot)).ToArray();
            var foes = red.Characters.Where(c => c.Alive)
                .Select(c => new BattleAiTarget(c.transform.position, c.Health, c.MaxHealth, false)).ToArray();
            Assert.That(_battle.Objective.GuardFirst || _battle.Objective.EnemyCrowns > 0, Is.False,
                "自由对战没有攻护皇冠的额外目标");
            BattleAiObjective objective = default;
            var planner = new BattleAiTurnPlanner();
            Assert.IsFalse(planner.TryPlan(actorList, foes, _battle.PhysicsWorld, null, true, objective, null, out _),
                "该对照的筹备物品不应被规划为普通攻势");
            Assert.IsTrue(planner.TryPlan(actorList, foes, _battle.PhysicsWorld, null, true, objective, path,
                out var chosen), "真实低岸策略应把未知补给判为值得争抢；不要拿强制的跳台替代这个证据");
            Assert.That(chosen.Kind, Is.EqualTo(BattleAiActionKind.Jump));
            Assert.That(chosen.CrewId, Is.EqualTo(path.CrewId));
            Assert.That(chosen.LandingCenter, Is.EqualTo(path.LandingCenter));

            ActionSelectedPayload? first = null;
            void ObserveAction(ActionSelectedPayload e)
            {
                if (e.TeamIndex == 1 && !first.HasValue) first = e;
            }
            bool stillPendingAtReveal = false;
            int receivedBeforeReveal = -1;
            void ObserveReveal(CrewBase actor, IReadOnlyList<WeaponId> items)
            {
                if (actor != target) return;
                stillPendingAtReveal = drop.Busy;
                receivedBeforeReveal = _grants;
            }
            EventBus.Subscribe(BattleEvents.ActionSelected, ObserveAction);
            drop.Revealed += ObserveReveal;
            try
            {
                blue.AiControlled = true;
                yield return Until(() => first.HasValue, "实际蓝方回合没有采用可走的箱路");
                Assert.That(first.Value.Kind, Is.EqualTo(BattleActionKind.ThrowSelf));
                Assert.That(first.Value.CrewId, Is.EqualTo(target.CrewId));
                yield return Until(() => _opens > 0, "实际棋子没有跳到箱体并触发接触，预演不算领取", 8f);
                Assert.AreSame(target, _claimant);
                Assert.That(Vector3.Distance(here, target.PhysicsCenter), Is.GreaterThan(2f));
                Assert.That(stillPendingAtReveal && receivedBeforeReveal == 0, Is.True,
                    "首次接触时收据待到账，不能跳过延迟发货");
                yield return Until(() => _grants > 0, "接触后的真实收据没有到账");
                Assert.AreEqual(1, _opens);
                Assert.AreEqual(1, _grants);
                Assert.That(_received.Count, Is.InRange(1, 3));
                CollectionAssert.AreEqual(_shown, _received);
                foreach (var group in _received.GroupBy(id => id))
                    Assert.That(target.Inventory.CountUses(group.Key) - before[group.Key],
                        Is.GreaterThanOrEqualTo(group.Count()), "不以 UI 飘字替代库存增量");
                Assert.IsFalse(drop.Armed || drop.Busy);
                Debug.Log($"[SupplyAiChoice] L8 first={first.Value.CrewId} jump={here:F2}->{target.PhysicsCenter:F2} " +
                          $"floor={landing:F2} {string.Join(",", _received)} opens={_opens} banked={_grants}");
                yield return Until(() => _battle.CurrentTeam == red || _battle.IsMatchOver,
                    "对手领取后不能卡在等待输入或换角色", 16f);
                Assert.AreEqual(1, _grants, "同一轮不可重复入库");
            }
            finally
            {
                EventBus.Unsubscribe(BattleEvents.ActionSelected, ObserveAction);
                drop.Revealed -= ObserveReveal;
            }
        }

        IEnumerator PassAndRejectRepeatedSelections(BattleTeam red, BattleTeam blue)
        {
            Assert.AreSame(red, _battle.CurrentTeam);
            var former = red.Characters[0];
            var other = red.Characters[1];
            Assert.IsTrue(_interaction.SelectUnit(former));
            BattleApi.EndGo();
            Assert.IsTrue(red.IsTurnComplete, "走的必须是真正的 EndGo 玩家入口");
            int repeated = 0;
            for (int i = 0; i < 40 && _battle.CurrentTeam == red; i++)
            {
                Assert.IsFalse(_interaction.SelectUnit(former), "回合耗尽后不能再选原棋");
                Assert.IsFalse(_interaction.SelectUnit(other), "回合耗尽后换点另一枚也不能重置空闲计时");
                repeated += 2;
                yield return new WaitForFixedUpdate();
            }
            Assert.That(repeated, Is.GreaterThan(2), "必须跨帧重复点，不只是同一帧请求");
            Assert.AreSame(blue, _battle.CurrentTeam, "重复点选不能拖过正常交接窗口");
        }

        static void GiveBuildOnlyTestLoadout(CrewBase actor)
        {
            // 控制「只剩搭建物」这一条件以隔离争箱决策。该包非空，真实开局规则不会补无限炮；
            // 不动原生地图、出生、箱位、箱种子、AI 执行、棋子位移、接触或收据。
            var field = typeof(CrewBase).GetField("_inventory", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null);
            Assert.That(WeaponAvailability.IsPlayable(WeaponId.WoodenCrate), Is.True);
            field.SetValue(actor, new WeaponInventory(new[] { new WeaponStack(WeaponId.WoodenCrate, 1) }));
        }
    }
}
