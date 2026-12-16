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
    public sealed class CherrySplitPlayModeTests
    {
        [UnityTest]
        public IEnumerator RealInventory_PlayerLetsFruitRollWithoutGenericExplosion()
        {
            if (Environment.GetEnvironmentVariable("PC3D_CHERRY") != "1")
                Assert.Ignore("正式开局配装后设置 PC3D_CHERRY=1。");
            HeadlessFrustumNoise.Suppress();
            Assert.That(PendingLevel.SetPending(1), Is.True);
            var beforeAim = AimSettings.Mode;
            bool cherryExplosion = false;
            void OnExplosion(ProjectileDetonatedPayload p) { if (p.Weapon == WeaponId.CherryBomb) cherryExplosion = true; }
            EventBus.Subscribe(BattleEvents.ProjectileDetonated, OnExplosion);
            try
            {
                yield return SceneManager.LoadSceneAsync(SceneNames.Battle);
                yield return new WaitForSeconds(.4f);
                AimSettings.SetCached(AimMode.Point);
                var battle = UnityEngine.Object.FindObjectOfType<BattleController>();
                var interaction = UnityEngine.Object.FindObjectOfType<BattleInteractionController>();
                Assert.NotNull(battle);
                Assert.NotNull(interaction);
                var actor = battle.GetTeam(0).Characters.FirstOrDefault(c => c.Alive && c.Inventory.Contains(WeaponId.CherryBomb));
                Assert.NotNull(actor, "未给正式开局棋子配樱桃甜果。");
                int count = actor.Inventory.CountUses(WeaponId.CherryBomb);
                Assert.That(count, Is.GreaterThan(0).And.LessThan(int.MaxValue));
                Vector3 target = FindInnerGround(battle, actor);
                Assert.IsTrue(interaction.SelectUnit(actor));
                Assert.IsTrue(BattleApi.SelectWeapon((int)WeaponId.CherryBomb));
                BattleApi.CancelOperation();
                Assert.AreEqual(count, actor.Inventory.CountUses(WeaponId.CherryBomb), "取消不收钱");
                Assert.IsTrue(BattleApi.SelectWeapon((int)WeaponId.CherryBomb));
                interaction.ReviewPointAimWorldTarget = target;
                yield return null;
                BattleApi.ConfirmOperation();
                interaction.ReviewPointAimWorldTarget = null;
                Assert.AreEqual(count - 1, actor.Inventory.CountUses(WeaponId.CherryBomb));
                Assert.NotNull(GameObject.Find("CherryFruitFlight"), "既有原创甜果未进入实战");
                int turn = battle.CurrentTeam.TeamIndex;
                float end = Time.realtimeSinceStartup + 5f;
                while (!battle.IsCherrySplitActive && Time.realtimeSinceStartup < end) yield return null;
                Assert.IsTrue(battle.IsCherrySplitActive, "母果未在真实台面开瓣");
                Assert.IsTrue(battle.IsAnythingActive(), "子果应保持当前回合");
                Assert.AreEqual(turn, battle.CurrentTeam.TeamIndex);
                var red = GameObject.Find("珊瑚甜果");
                var mint = GameObject.Find("青露甜果");
                Assert.NotNull(red); Assert.NotNull(mint);
                yield return new WaitForSeconds(.15f);
                Assert.Greater(Vector3.Distance(red.transform.position, mint.transform.position), .35f);
                while (battle.IsCherrySplitActive && Time.realtimeSinceStartup < end) yield return null;
                Assert.IsFalse(battle.IsCherrySplitActive, "两颗分枝无法阻塞下一回合");
                Assert.IsFalse(cherryExplosion, "不能顺手走一次通用爆炸");
                Debug.Log("[CherrySplit] 真实装备、取消、扣件、分枝、滚动与退场完成");
            }
            finally
            {
                AimSettings.SetCached(beforeAim);
                EventBus.Unsubscribe(BattleEvents.ProjectileDetonated, OnExplosion);
                PendingLevel.ClearPending();
            }
        }

        static Vector3 FindInnerGround(BattleController battle, CrewBase actor)
        {
            foreach (float r in new[] { 3.8f, 5.0f, 6.0f })
            for (int angle = 0; angle < 16; angle++)
            {
                Vector3 p = actor.transform.position + Quaternion.Euler(0f, angle * 22.5f, 0f) * Vector3.forward * r;
                float y = battle.PhysicsWorld.SampleSurfaceY(p.x, p.z, out bool wet, out bool missing);
                if (wet || missing || Mathf.Abs(y - actor.transform.position.y) > 1.2f) continue;
                p.y = y + .04f;
                return p;
            }
            Assert.Fail("没有可用于实战落地验证的相邻同高地表");
            return default;
        }
    }
}
