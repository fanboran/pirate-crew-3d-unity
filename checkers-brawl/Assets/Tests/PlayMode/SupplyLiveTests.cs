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
        public IEnumerator L01_PassingLeavesARealRaceToTheAI()
        {
            yield return Load(1);
            _battle.GetTeam(1).AiControlled = true;
            Assert.IsTrue(_interaction.SelectUnit(_battle.GetTeam(0).Characters[0]));
            BattleApi.EndGo();
            Assert.IsFalse(_interaction.SelectUnit(_battle.GetTeam(0).Characters[0]),
                "回合用尽后，重复点击刚选过的棋子不能拖住换队");
            yield return Until(() => _grants > 0, "让出先手后 AI 没有实际争夺到补给", 10);
            Assert.AreEqual(1, _claimant.TeamIndex);
            Assert.AreEqual(1, _opens);
            Assert.AreEqual(1, _grants);
            CollectionAssert.AreEqual(_shown, _received);
            yield return Until(() => _battle.CurrentTeam == _battle.GetTeam(0) || _battle.IsMatchOver,
                "对手领取补给后卡在等待玩家或切换行动者", 16);
        }
    }
}
