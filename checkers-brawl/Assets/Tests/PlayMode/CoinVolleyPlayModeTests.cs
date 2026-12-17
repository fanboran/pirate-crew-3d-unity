using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using CheckersBrawl.Battle;
using CheckersBrawl.Battle.Levels;
using CheckersBrawl.Core;
using CheckersBrawl.Data;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace CheckersBrawl.Tests
{
    public sealed class CoinVolleyPlayModeTests
    {
        const WeaponId Coin = WeaponId.PiecesOfEight;
        AimMode _oldMode;
        BattleController _battle;
        BattleInteractionController _input;
        CrewBase _red;
        int _coinBlasts;
        int _releases;
        Vector3 _foundAim;
        GameObject _board;

        [SetUp]
        public void Before()
        {
            _oldMode = AimSettings.Mode;
            AimSettings.SetCached(AimMode.Point);
            HeadlessFrustumNoise.Suppress();
            _coinBlasts = _releases = 0;
            _sent.Clear();
            _releaseTimes.Clear();
            _peakCoins = 0;
            _coinActions = 0;
            _finished.Clear();
            EventBus.Subscribe(BattleEvents.ThrowBegan, OnSent);
            EventBus.Subscribe(BattleEvents.ActionSelected, OnAction);
            EventBus.Subscribe(BattleEvents.ThrowResolved, OnFinished);
            EventBus.Subscribe(BattleEvents.ProjectileDetonated, OnBlast);
            EventBus.Subscribe(BattleEvents.ShotReleased, OnRelease);
        }

        [TearDown]
        public void After()
        {
            if (_input != null) _input.ReviewPointAimWorldTarget = null;
            if (_board != null) Object.Destroy(_board);
            AimSettings.SetCached(_oldMode);
            BattleApi.ForceResume();
            PendingLevel.ClearPending();
            EventBus.Unsubscribe(BattleEvents.ProjectileDetonated, OnBlast);
            EventBus.Unsubscribe(BattleEvents.ShotReleased, OnRelease);
            EventBus.Unsubscribe(BattleEvents.ThrowBegan, OnSent);
            EventBus.Unsubscribe(BattleEvents.ActionSelected, OnAction);
            EventBus.Unsubscribe(BattleEvents.ThrowResolved, OnFinished);
        }

        void OnBlast(ProjectileDetonatedPayload hit)
        {
            if (hit.Weapon == Coin) _coinBlasts++;
        }
        readonly System.Collections.Generic.List<ThrowFeedbackPayload> _sent = new(), _finished = new();
        readonly System.Collections.Generic.List<float> _releaseTimes = new();
        int _peakCoins, _coinActions;

        void OnAction(ActionSelectedPayload item)
        {
            if (item.Kind == BattleActionKind.UseWeapon) _coinActions++;
        }

        void OnSent(ThrowFeedbackPayload item)
        {
            if (item.Weapon != Coin) return;
            _sent.Add(item);
            _releaseTimes.Add(Time.fixedTime);
            _peakCoins = Mathf.Max(_peakCoins, _sent.Count - _finished.Count);
        }

        void CheckSingleSequence()
        {
            Assert.AreEqual(1, _coinActions, "一次确认就是一次行动");
            Assert.AreEqual(8, _sent.Count);
            Assert.Greater(_peakCoins, 1, "长射线须允许多枚金币同时在飞，不能等前枚消失");
            for (int i = 1; i < _releaseTimes.Count; i++)
                Assert.AreEqual(.16f, _releaseTimes[i] - _releaseTimes[i - 1], .0001f);
        }
        void OnFinished(ThrowFeedbackPayload item) { if (item.Weapon == Coin) _finished.Add(item); }
        void OnRelease(float _) => _releases++;

        void VerifyReceipts(int count, ThrowEndKind terminal)
        {
            Assert.That(_sent.Count, Is.EqualTo(count));
            Assert.That(_finished.Count, Is.EqualTo(count));
            for (int i = 0; i < count; i++)
            {
                var sent = _sent[i];
                var end = _finished.Single(v => v.Token == sent.Token);
                Assert.That(sent.CrewId, Is.EqualTo(_red.CrewId));
                Assert.That(sent.TeamIndex, Is.Zero);
                Assert.That(sent.Token, Is.GreaterThan(i == 0 ? 0 : _sent[i - 1].Token));
                Assert.That(sent.End, Is.EqualTo(ThrowEndKind.InFlight));
                Assert.That(end.Token, Is.EqualTo(sent.Token));
                Assert.That(end.End, Is.EqualTo(terminal));
                if (terminal == ThrowEndKind.Water)
                {
                    Assert.Zero(end.Damage);
                    Assert.Zero(end.PushOnlyCount);
                    Assert.AreEqual(-1, end.VictimId);
                }
            }
        }

        IEnumerator EnterCloudWalk()
        {
            PendingLevel.ClearPending();
            Assert.That(PendingLevel.SetPending(1), Is.True);
            yield return SceneManager.LoadSceneAsync(SceneNames.Battle);
            _battle = Object.FindObjectOfType<BattleController>();
            _input = Object.FindObjectOfType<BattleInteractionController>();
            Assert.That(_battle.LevelNumber, Is.EqualTo(1));
            _battle.GetTeam(0).AiControlled = _battle.GetTeam(1).AiControlled = false;
            _red = _battle.GetTeam(0).FirstAlive();
            yield return Until(() => !_battle.IsAnythingActive(), "开局未落稳");
            Assert.That(_input.SelectUnit(_red), Is.True);
            Assert.That(BattleApi.Selection.Unit.CoinPacks, Is.EqualTo(1), "L1 实际开场为一份，不是八份");
        }

        [UnityTest]
        public IEnumerator CloudWalk_OnePackCanThrowEightRealCoinsInOneRedTurn()
        {
            yield return EnterCloudWalk();
            int round = _battle.CurrentTeam.TotalTurnsTaken;
            Assert.That(BattleApi.SelectWeapon((int)Coin), Is.True);
            Assert.That(BattleApi.Selection.Unit.CoinAimCount, Is.EqualTo(8));
            yield return FindAim(water: true);
            yield return ReleaseCoin(1, water: true);
            Assert.AreEqual(7, _red.CoinThrowsRemaining);
            Assert.AreEqual(0, BattleApi.Team(0).UnitAt(0).CoinPacks);
            Assert.IsFalse(_input.SelectUnit(_battle.GetTeam(0).Characters[1]));
            Assert.IsFalse(_input.SelectThrowSelf());
            Assert.IsFalse(BattleApi.SelectWeapon((int)WeaponId.Cannonball));
            Assert.IsFalse(_input.EndGo());
            BattleApi.Pause();
            try
            {
                yield return null;
                yield return null;
                Assert.AreEqual(1, _releases, "暂停不能吞掉或提前发出余枚");
            }
            finally { BattleApi.Resume(); }
            yield return Until(() => _sent.Count >= 8, "同一确认没有自动发出整组");
            Assert.AreEqual(0, _battle.CurrentTeam.TeamIndex);
            Assert.AreEqual(round, _battle.CurrentTeam.TotalTurnsTaken);
            yield return Until(() => _battle.CurrentTeam.TeamIndex == 1, "第八枚落定未结束回合");
            Assert.AreEqual(0, _red.CoinThrowsRemaining);
            VerifyReceipts(8, ThrowEndKind.Water);
            CheckSingleSequence();
            Assert.AreEqual(8, _releases);
            Assert.AreEqual(0, _coinBlasts);
        }

        [UnityTest]
        public IEnumerator CloudWalk_AutomaticBurstKeepsUnopenedSupply()
        {
            yield return EnterCloudWalk();
            var supply = new SupplyReceipt();
            Assert.That(supply.TryStart(_red.Inventory, new[] { Coin }, .35f), Is.True);
            Assert.That(supply.Tick(.4f, out _), Is.True);
            Assert.That(BattleApi.Selection.Unit.CoinPacks, Is.EqualTo(2));
            Assert.That(BattleApi.SelectWeapon((int)Coin), Is.True);
            BattleApi.CancelOperation();
            Assert.That(BattleApi.Selection.Unit.CoinPacks, Is.EqualTo(2), "未发射先取消不消费");

            Assert.That(BattleApi.SelectWeapon((int)Coin), Is.True);
            yield return FindAim(water: false);
            yield return ReleaseCoin(1, water: false);
            Assert.AreEqual(1, BattleApi.Team(0).UnitAt(0).CoinPacks);
            yield return Until(() => _battle.CurrentTeam.TeamIndex == 1, "整组金币未等到正常换手");
            VerifyReceipts(8, ThrowEndKind.Burst);
            CheckSingleSequence();
            Assert.AreEqual(8, _coinBlasts);
            Assert.AreEqual(8, _red.Inventory.CountUses(Coin), "不得退回旧组或误扣下一组");
            Assert.AreEqual(8, _releases);
        }

        [UnityTest]
        public IEnumerator BlueUsesSameBurstAfterOneRealJumpAndCannotOpenSecondPack()
        {
            yield return EnterCloudWalk();
            BattleApi.EndGo();
            yield return Until(() => _battle.CurrentTeam.TeamIndex == 1, "未切到蓝队");

            var world = _battle.PhysicsWorld;
            float midX = world.WorldWidth * .5f, midZ = world.WorldDepth * .5f;
            const float floor = 14f;
            // 夹具只改变阵形和初始库存；预测、发射、碰撞及回合推进仍用正式运行层。
            _board = new GameObject("Coin AI PhysX board") { layer = BattleLayers.Terrain };
            _board.transform.position = new Vector3(midX, floor - .5f, midZ);
            _board.AddComponent<BoxCollider>().size = new Vector3(31f, 1f, 17f);
            var red = _battle.GetTeam(0);
            var blue = _battle.GetTeam(1);
            var shooter = blue.FirstAlive();
            Place(shooter, midX - 8f, floor, midZ);
            for (int i = 0; i < red.Characters.Count; i++)
                Place(red.Characters[i], midX + 1f + (i / 2) * 4.5f, floor, midZ + (i % 2) * 3.5f);
            for (int i = 1; i < blue.Characters.Count; i++)
                Place(blue.Characters[i], midX - 10f, floor, midZ - i * 2f);
            var bag = new WeaponInventory(new[] { new WeaponStack(Coin, 2) });
            var inventory = typeof(CrewBase).GetField("_inventory", BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.That(inventory, Is.Not.Null);
            inventory.SetValue(shooter, bag);
            Physics.SyncTransforms();
            for (int t = 0; t < 6; t++) yield return new WaitForFixedUpdate();

            Assert.That(_input.SelectUnit(shooter), Is.True);
            Assert.That(_input.SelectThrowSelf(), Is.True);
            _input.ReviewPointAimWorldTarget = new Vector3(midX - 6f, floor, midZ);
            yield return Until(() => _input.AimImpactHit.Kind == BallisticHitKind.Floor, "蓝棋未取得合法跳点");
            BattleApi.ConfirmOperation();
            yield return Until(() => BattleApi.Selection.IsSelectedIdle, "真实跳跃未落定");
            _input.ReviewPointAimWorldTarget = null;
            Assert.That(shooter.CurrentAction.Thrown, Is.True);
            Assert.That(BattleAiRules.TryPlanThrow(shooter.transform.position, shooter.CrewId,
                red.Characters.Select(c => c.transform.position).ToArray(),
                blue.Characters.Where(c => c != shooter).Select(c => c.transform.position).ToArray(),
                world, WeaponCatalog.Get(Coin), out _, out _), Is.True, "夹具须有安全真射线");

            int shotsBeforeCoins = _releases;
            blue.AiControlled = true;
            yield return Until(() => _releases > shotsBeforeCoins, "AI 未用持有的第一份");
            Assert.That(blue.SelectedCharacter, Is.SameAs(shooter));
            Assert.That(bag.CountUses(Coin), Is.EqualTo(8), "第一枚只扣一整份");
            yield return Until(() => _battle.CurrentTeam.TeamIndex == 0 || _battle.IsMatchOver,
                "AI 没有在有界连续投掷后交还回合", 24f);
            Assert.AreEqual(8, _releases - shotsBeforeCoins);
            CheckSingleSequence();
            Assert.That(_coinBlasts, Is.GreaterThanOrEqualTo(2));
            Assert.That(bag.CountUses(Coin), Is.EqualTo(8), "同回合不可打开第二份");
        }

        static void Place(CrewBase unit, float x, float floor, float z)
        {
            Vector3 pivot = new Vector3(x, floor + unit.WorldHalfExtents.y + .006f, z) - unit.ColliderCenterOffset;
            if (unit.Body != null) unit.Body.position = pivot;
            unit.transform.position = pivot;
        }

        IEnumerator FindAim(bool water)
        {
            var world = _battle.PhysicsWorld;
            var start = _red.transform.position;
            // 从正式关的真实地形找落点，不把某一帧截图的屏幕坐标写死。
            foreach (float radius in water ? new[] { 12f, 19f, 25f, 8f } : new[] { 8f, 5f, 12f, 17f, 24f })
                for (int i = 0; i < 12; i++)
                {
                    Vector3 point = start + Quaternion.Euler(0f, 30f * i, 0f) * Vector3.forward * radius;
                    point.x = Mathf.Clamp(point.x, .5f, world.WorldWidth - .5f);
                    point.z = Mathf.Clamp(point.z, .5f, world.WorldDepth - .5f);
                    float top = world.SampleSurfaceY(point.x, point.z, out _, out bool isVoid);
                    if (water != isVoid) continue;
                    point.y = water ? world.WaterWorldY : top;
                    _input.ReviewPointAimWorldTarget = point;
                    yield return null;
                    if (water ? !BattleApi.Aim.ImpactIsWater : _input.AimImpactHit.Kind != BallisticHitKind.Floor)
                        continue;
                    if (!water && _battle.AllCrews.Any(unit => unit.Alive &&
                        Vector3.Distance(unit.PhysicsCenter, _input.AimImpactHit.Point) < 4f)) continue;
                    _foundAim = point;
                    yield break;
                }
            Assert.Fail("L1 未找到同源金币落点，预期 " + (water ? "海面" : "远离单位的干地"));
        }

        IEnumerator ReleaseCoin(int expectedReleases, bool water)
        {
            _input.ReviewPointAimWorldTarget = _foundAim;
            yield return Until(() => water ? BattleApi.Aim.ImpactIsWater :
                _input.AimImpactHit.Kind == BallisticHitKind.Floor, "本次标准瞄准未更新到测试落点");
            BattleApi.ConfirmOperation();
            // 额外确认不能重入刚发出的动作。
            BattleApi.ConfirmOperation();
            Assert.That(_releases, Is.EqualTo(expectedReleases));
            var coin = Object.FindObjectsOfType<WeaponProjectile>().SingleOrDefault(p => p.WeaponId == Coin);
            Assert.That(coin, Is.Not.Null, "必须发出一个真正的金币弹体");
            Assert.AreEqual(1, _sent.Count, "首帧只出第一枚，不应生成重叠的八枚");
        }

        static IEnumerator Until(Func<bool> done, string reason, float seconds = 8f)
        {
            float deadline = Time.realtimeSinceStartup + seconds;
            while (!done())
            {
                if (Time.realtimeSinceStartup >= deadline) Assert.Fail(reason);
                yield return null;
            }
        }
    }
}
