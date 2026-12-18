using System;
using System.Collections;
using System.Collections.Generic;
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
    /// <summary>共享 Battle 入口、正式箱体物理、真实碰撞层与库存。只有测试投放坐标经夹具指定。</summary>
    public sealed class SupplyCrateWorldTests
    {
        const float Top = 16f;
        static readonly WeaponId[] LootTypes = { WeaponId.Dynamite, WeaponId.Banana, WeaponId.PiecesOfEight };
        static readonly WaitForFixedUpdate PhysicsTick = new WaitForFixedUpdate();

        BattleController _battle;
        GameObject _deck;
        SupplyCrateBody _standalone;
        float _rightEdge;
        float _z;

        [UnitySetUp]
        public IEnumerator LoadBattle()
        {
            HeadlessFrustumNoise.Suppress();
            PendingLevel.ClearPending();
            Assert.That(PendingLevel.SetPending(1), Is.True, "需要真实的云端漫步战斗");
            yield return SceneManager.LoadSceneAsync(SceneNames.Battle);
            _battle = Object.FindObjectOfType<BattleController>();
            Assert.That(_battle, Is.Not.Null);
            Assert.That(_battle.Supplies, Is.Not.Null);
            _battle.GetTeam(0).AiControlled = false;
            _battle.GetTeam(1).AiControlled = false;

            // 在正式 Terrain 层做一条短试车台。高度与关卡原有站面隔离，
            // 右端跨过实际出界线，能区分「已接触后出界」与「先出界」且不把离场伪造为 Destroy。
            _rightEdge = _battle.PhysicsWorld.WorldWidth + CrewPhysicsRules.DefaultOutOfBoundsMargin;
            _z = _battle.PhysicsWorld.WorldDepth * .5f;
            _deck = new GameObject("Supply Native Fixture deck") { layer = BattleLayers.Terrain };
            _deck.transform.position = new Vector3(_rightEdge - 3f, Top - .5f, _z);
            _deck.AddComponent<BoxCollider>().size = new Vector3(8f, 1f, 5f);
            Physics.SyncTransforms();
            // 仅禁止另一个随机空投替换夹具。业务计时、下降、创建物理箱、触碰、离场和领奖都照常执行。
            FieldInfo nextDrop = typeof(BattleSupply).GetField("_nextDropTurn",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(nextDrop, Is.Not.Null);
            nextDrop.SetValue(_battle.Supplies, int.MaxValue);
            yield return PhysicsTick;
        }

        [UnityTearDown]
        public IEnumerator CleanUp()
        {
            PendingLevel.ClearPending();
            if (_standalone != null)
                _standalone.Dispose();
            if (_deck != null)
                Object.Destroy(_deck);
            yield return null;
        }

        [UnityTest]
        public IEnumerator Body_ActualChessContactPushesWithoutInterpenetrationAndExplosionMovesAgain()
        {
            CrewBase mover = _battle.GetTeam(0).FirstAlive();
            var floor = new Vector3(_rightEdge - 4.5f, Top, _z);
            Vector3 half = SupplyCrateBody.HalfExtentsForLevel(_battle.LevelNumber);
            PlacePawn(mover, floor.x - half.x - mover.WorldHalfExtents.x - .16f, _z);
            yield return PhysicsTick;
            yield return PhysicsTick;
            float redStart = mover.PhysicsCenter.x;

            int contacts = 0;
            int exits = 0;
            CrewBase first = null;
            _standalone = SupplyCrateBody.Spawn(_battle, floor, actor =>
            {
                contacts++;
                first = actor;
            }, () => exits++);
            Assert.That(_standalone, Is.Not.Null);
            Assert.That(_standalone.Floor.x, Is.EqualTo(floor.x).Within(.01f), "夹具箱不得从指定点挪开");
            Assert.That(Overlaps(_standalone, mover), Is.False, "落地前已给棋子留了空隙");

            // 真实刀口：本步会走过初始缝隙；不搬棋子到箱内，不调用触碰监听。
            mover.ApplyLaunchVelocity(new Vector3(16f, .25f, 0f));
            yield return PhysicsTick;
            Assert.That(contacts, Is.EqualTo(1), "应该是本步扫掠碰到，不是在下一帧靠重叠补报");
            Assert.That(first, Is.SameAs(mover));
            Assert.That(mover.PhysicsCenter.x, Is.GreaterThan(redStart));
            Assert.That(_standalone.Position.x, Is.GreaterThan(floor.x + .025f), "箱不能留在生成位置充当触发圈");
            Assert.That(_standalone.Position.x, Is.GreaterThan(mover.PhysicsCenter.x), "高速棋子未穿过箱体");
            Assert.That(Overlaps(_standalone, mover), Is.False);

            Vector3 beforeBlast = _standalone.Position;
            _standalone.ApplyExplosion(beforeBlast - new Vector3(.20f, .04f, 0f), 1.45f, 62f);
            yield return PhysicsTick;
            Assert.That(_standalone.Position.x, Is.GreaterThan(beforeBlast.x + .08f));
            Assert.That(_standalone.Floor.y, Is.GreaterThanOrEqualTo(Top - .012f));
            Assert.That(Overlaps(_standalone, mover), Is.False);
            Assert.That(contacts, Is.EqualTo(1), "打开/已触箱的实体后来仍可动，但不再发首次碰撞");
            Assert.That(exits, Is.Zero);
        }

        [UnityTest]
        public IEnumerator Supply_FirstPhysicalTouchLocksReceiptEvenWhenCrateExitsBeforeAward()
        {
            var supplies = _battle.Supplies;
            CrewBase red = _battle.GetTeam(0).FirstAlive();
            CrewBase blue = _battle.GetTeam(1).FirstAlive();
            var floor = new Vector3(_rightEdge - .82f, Top, _z);
            Vector3 half = SupplyCrateBody.HalfExtentsForLevel(_battle.LevelNumber);
            PlacePawn(red, floor.x - half.x - red.WorldHalfExtents.x - .16f, _z - .47f);
            PlacePawn(blue, floor.x - half.x - blue.WorldHalfExtents.x - .61f, _z + .48f);

            var redBefore = Stock(red);
            var blueBefore = Stock(blue);
            int reveals = 0;
            int receipts = 0;
            int[] countsAtReveal = null;
            CrewBase revealedTo = null;
            CrewBase receivedBy = null;
            WeaponId[] announced = null;
            WeaponId[] received = null;
            supplies.Revealed += (pawn, loot) =>
            {
                reveals++;
                revealedTo = pawn;
                announced = Copy(loot);
                countsAtReveal = Stock(red);
            };
            supplies.Received += (pawn, loot) =>
            {
                receipts++;
                receivedBy = pawn;
                received = Copy(loot);
            };

            BeginRealDescent(supplies, floor);
            yield return WaitForPhysics(() => supplies.Resting, 60, "正式下降→落地→像真箱一样站稳");
            Assert.That(supplies.Floor.x, Is.EqualTo(floor.x).Within(.01f));
            SupplyCrateBody box = FindCrate(supplies.Center);
            Assert.That(box, Is.Not.Null);

            // 同时起步，红方先到箱面。两位的运动和判定都由正式战斗同一物理步推进。
            red.ApplyLaunchVelocity(new Vector3(11f, .25f, 0f));
            blue.ApplyLaunchVelocity(new Vector3(11f, .25f, 0f));
            yield return WaitForPhysics(() => reveals > 0, 4, "未收到真实箱体触达");
            Assert.That(reveals, Is.EqualTo(1));
            Assert.That(revealedTo, Is.SameAs(red), "归属由接触先后而非红蓝队或道具中心距离");
            Assert.That(announced, Is.Not.Null);
            Assert.That(announced.Length, Is.InRange(1, 3));
            Assert.That(countsAtReveal, Is.EqualTo(redBefore), "Reveal 是先锁定，不是直接替库存发奖");
            Assert.That(supplies.Busy, Is.True);
            Assert.That(receipts, Is.Zero);

            // 真实 BattleController 爆炸结算把已经锁定的箱推出边界，不能用 Dispose 模拟越界。
            Vector3 pos = box.Position;
            Assert.That(pos.x, Is.LessThan(_rightEdge));
            _battle.ResolveExplosion(pos - new Vector3(.28f, .06f, 0f), 24f, 65f, red);
            yield return WaitForPhysics(() => box == null || !box.isActiveAndEnabled, 6, "已开箱应该被冲量推出场外");
            Assert.That(supplies.Busy, Is.True, "用例必须让箱先离场、收据仍在，不可仅证明领奖后离场");
            Assert.That(receipts, Is.Zero);

            yield return WaitForPhysics(() => receipts > 0, 14, "箱离场后仍应按约定延迟入库");
            Assert.That(receivedBy, Is.SameAs(red));
            Assert.That(received, Is.EqualTo(announced));
            yield return FixedSteps(20);
            Assert.That(receipts, Is.EqualTo(1));
            Assert.That(reveals, Is.EqualTo(1));
            Assert.That(supplies.Busy, Is.False);
            Assert.That(Stock(red), Is.EqualTo(ExpectedAfter(redBefore, announced)));
            Assert.That(Stock(blue), Is.EqualTo(blueBefore), "未抢到首触的一方不增库存");
        }

        [UnityTest]
        public IEnumerator Supply_UnclaimedCrateCanBeBlownOutWithoutLoot()
        {
            var supplies = _battle.Supplies;
            int reveals = 0;
            int receipts = 0;
            supplies.Revealed += (_, _) => reveals++;
            supplies.Received += (_, _) => receipts++;
            var before = new List<int[]>();
            foreach (CrewBase pawn in _battle.AllCrews)
                before.Add(Stock(pawn));

            // 全部棋子保留在正式出生面，试车台上没有任何可领取者。
            var floor = new Vector3(_rightEdge - .52f, Top, _z);
            BeginRealDescent(supplies, floor);
            yield return WaitForPhysics(() => supplies.Resting, 60, "正式无归属箱应正常落地");
            SupplyCrateBody box = FindCrate(supplies.Center);
            Assert.That(box, Is.Not.Null);
            _battle.ResolveExplosion(box.Position - new Vector3(.28f, .06f, 0f), 24f, 65f, null);
            yield return WaitForPhysics(() => box == null || !box.isActiveAndEnabled, 8, "未接触的箱也能被推离场");
            yield return FixedSteps(20);
            Assert.That(supplies.Armed, Is.False);
            Assert.That(supplies.Busy, Is.False);
            Assert.That(reveals, Is.Zero);
            Assert.That(receipts, Is.Zero);
            for (int i = 0; i < before.Count; i++)
                Assert.That(Stock(_battle.AllCrews[i]), Is.EqualTo(before[i]), "无领箱者不改变战斗库存");
        }

        void PlacePawn(CrewBase pawn, float x, float z)
        {
            Assert.That(pawn, Is.Not.Null);
            Vector3 center = new Vector3(x, Top + pawn.WorldHalfExtents.y + .008f, z);
            Vector3 root = center - pawn.ColliderCenterOffset;
            if (pawn.Body != null)
                pawn.Body.position = root;
            pawn.transform.position = root;
            Physics.SyncTransforms();
            _battle.SyncPhysicsObstacles(force: true);
        }

        static bool Overlaps(SupplyCrateBody crate, CrewBase pawn)
        {
            const float noise = .012f;
            Vector3 diff = crate.Position - pawn.PhysicsCenter;
            Vector3 allowed = crate.HalfExtents + pawn.WorldHalfExtents - Vector3.one * noise;
            return Mathf.Abs(diff.x) < allowed.x && Mathf.Abs(diff.y) < allowed.y &&
                   Mathf.Abs(diff.z) < allowed.z;
        }

        static void BeginRealDescent(BattleSupply supply, Vector3 floor)
        {
            // 这是「让哪一只箱落到哪」的测试注入，不接触物理回调、收据或发奖入口。
            MethodInfo schedule = typeof(BattleSupply).GetMethod("StartDescent",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(schedule, Is.Not.Null);
            schedule.Invoke(supply, new object[] { floor, 37 });
        }

        static SupplyCrateBody FindCrate(Vector3 center)
        {
            foreach (SupplyCrateBody body in Object.FindObjectsByType<SupplyCrateBody>(FindObjectsSortMode.None))
                if ((body.Position - center).sqrMagnitude < .0001f)
                    return body;
            return null;
        }

        static IEnumerator WaitForPhysics(Func<bool> condition, int maxSteps, string failure)
        {
            for (int i = 0; i < maxSteps && !condition(); i++)
                yield return PhysicsTick;
            Assert.That(condition(), Is.True, failure);
        }

        static IEnumerator FixedSteps(int count)
        {
            for (int i = 0; i < count; i++)
                yield return PhysicsTick;
        }

        static int[] Stock(CrewBase pawn)
        {
            var stock = new int[LootTypes.Length];
            for (int i = 0; i < stock.Length; i++)
                stock[i] = pawn.Inventory.CountUses(LootTypes[i]);
            return stock;
        }

        static int[] ExpectedAfter(int[] before, WeaponId[] announced)
        {
            var result = (int[])before.Clone();
            foreach (WeaponId id in announced)
            {
                int index = Array.IndexOf(LootTypes, id);
                Assert.That(index, Is.GreaterThanOrEqualTo(0), "列表只能含真实可用的补给武器");
                Assert.That(result[index], Is.LessThan(int.MaxValue));
                result[index]++;
            }
            return result;
        }

        static WeaponId[] Copy(IReadOnlyList<WeaponId> values)
        {
            var snapshot = new WeaponId[values.Count];
            for (int i = 0; i < values.Count; i++)
                snapshot[i] = values[i];
            return snapshot;
        }
    }
}
