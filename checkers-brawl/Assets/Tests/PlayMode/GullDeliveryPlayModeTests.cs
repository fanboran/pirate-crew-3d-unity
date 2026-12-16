using System;
using System.Collections;
using System.Linq;
using CheckersBrawl.Battle;
using CheckersBrawl.Battle.Levels;
using CheckersBrawl.Core;
using CheckersBrawl.Data;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace CheckersBrawl.Tests
{
    public sealed class GullDeliveryPlayModeTests
    {
        [UnityTest]
        public IEnumerator GullPlayerCancelsFreeThenPaysOnceAndWorldClickDropsOnlyOneParcel() => Exercise(true);

        [UnityTest]
        public IEnumerator GullLeavesUnreleasedWithoutRefundOrPermanentTurnLock() => Exercise(false);

        static IEnumerator Exercise(bool release)
        {
            if (Environment.GetEnvironmentVariable("PC3D_GULL") != "1")
                Assert.Ignore("正式开局配装合入后启用 PC3D_GULL=1。");
            HeadlessFrustumNoise.Suppress();
            int map = int.TryParse(Environment.GetEnvironmentVariable("PC3D_FIELD_MAP"), out int m) ? m : 1;
            Assert.That(PendingLevel.SetPending(map), Is.True);
            try
            {
                yield return SceneManager.LoadSceneAsync(SceneNames.Battle);
                yield return new WaitForSeconds(.45f);
                var battle = UnityEngine.Object.FindObjectOfType<BattleController>();
                var input = UnityEngine.Object.FindObjectOfType<BattleInteractionController>();
                Assert.NotNull(battle);
                Assert.NotNull(input);
                var actor = battle.GetTeam(0).Characters.FirstOrDefault(x => x.Alive && x.Inventory.Contains(WeaponId.Seagull));
                Assert.NotNull(actor, "需要正式配装的单件投递鸥");
                int before = actor.Inventory.CountUses(WeaponId.Seagull);
                Assert.That(before, Is.GreaterThan(0).And.LessThan(int.MaxValue));
                Assert.IsTrue(input.SelectUnit(actor));
                Assert.IsTrue(BattleApi.SelectWeapon((int)WeaponId.Seagull));
                Assert.AreEqual(OperationModuleKind.FieldTarget, input.CurrentModule);
                BattleApi.CancelOperation();
                Assert.AreEqual(before, actor.Inventory.CountUses(WeaponId.Seagull));
                Assert.IsTrue(BattleApi.SelectWeapon((int)WeaponId.Seagull));
                var point = ChoosePath(battle, actor);
                input.ReviewPointAimWorldTarget = point;
                yield return null;
                Assert.IsTrue(input.FieldTargetValid);
                BattleApi.ConfirmOperation();
                input.ReviewPointAimWorldTarget = null;
                Assert.AreEqual(before - 1, actor.Inventory.CountUses(WeaponId.Seagull));
                Assert.IsTrue(battle.IsGullDeliveryActive && battle.IsAnythingActive());
                Assert.IsFalse(input.HandleExecutingWorldRelease(false), "第一下不得同帧错误释放货物");

                float stop = Time.realtimeSinceStartup + 6f;
                while (!battle.CanReleaseGullCargo && battle.IsGullDeliveryActive && Time.realtimeSinceStartup < stop)
                    yield return null;

                Assert.IsTrue(battle.CanReleaseGullCargo, "在真实台面上未有任何合法投递时刻");
                Assert.IsFalse(input.HandleExecutingWorldRelease(true), "HUD 捕获下来的点击不能投下");
                Assert.IsTrue(battle.CanReleaseGullCargo);
                Assert.IsNotNull(GameObject.Find("投递鸥 · 展翼"), "海鸥应使用实际可见模型");
                Vector3 floor = battle.GullCargoPoint;
                Assert.IsNull(GameObject.Find("投递鸥 · 果囊"), "未点击不得提前显示果囊");
                if (release)
                {
                    Assert.IsTrue(input.HandleExecutingWorldRelease(false));
                    var parcel = GameObject.Find("投递鸥 · 果囊");
                    Assert.NotNull(parcel, "有效投递同帧即显示果囊，不依赖下一物理步");
                    Assert.IsTrue(parcel.GetComponentsInChildren<Renderer>().Any(r => r.enabled),
                        "必须激活实际果囊模型，而不是只建空节点");
                    Assert.That(parcel.transform.position.y, Is.GreaterThan(floor.y));
                    Assert.IsFalse(input.HandleExecutingWorldRelease(false), "只能放下一件，重复世界点击无效");
                    Assert.IsFalse(battle.CanReleaseGullCargo);
                    Assert.AreSame(parcel, GameObject.Find("投递鸥 · 果囊"));
                }

                Assert.That(battle.AllProjectiles.Count, Is.Zero, "不走标准武器通用弹体");
                while (battle.IsGullDeliveryActive && Time.realtimeSinceStartup < stop) yield return null;
                Assert.IsFalse(battle.IsGullDeliveryActive, "释放/不释放都不该锁死对局");
                Assert.AreEqual(before - 1, actor.Inventory.CountUses(WeaponId.Seagull));
                Debug.Log($"[CourierGull] L{map} route={point:F2} release={release} dropGround={floor:F2}");
            }
            finally { PendingLevel.ClearPending(); }
        }

        static Vector3 ChoosePath(BattleController battle, CrewBase actor)
        {
            for (int a = 0; a < 24; a++)
            {
                Vector3 p = actor.transform.position + Quaternion.Euler(0f, a * 15f, 0f) * Vector3.forward * 9.5f;
                if (!battle.TryPreviewGull(actor, p, out var route)) continue;
                if (GullDeliveryRules.TryGround(battle.PhysicsWorld, route.At(2.8f) - Vector3.up * .32f, out _))
                    return p;
            }
            Assert.Fail("没有合法测试航线；检查该地图开局的地形与设计");
            return default;
        }
    }
}
