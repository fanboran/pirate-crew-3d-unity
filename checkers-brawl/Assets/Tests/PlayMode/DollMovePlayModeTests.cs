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
    public sealed class DollMovePlayModeTests
    {
        [UnityTest]
        public IEnumerator Doll_PlayerLocksVisiblePiece_CancelsFree_ThenPaysForOneForcedJump()
        {
            if (Environment.GetEnvironmentVariable("PC3D_DOLL") != "1")
                Assert.Ignore("正式配装合入后启用 PC3D_DOLL=1。");
            HeadlessFrustumNoise.Suppress();
            int map = int.TryParse(Environment.GetEnvironmentVariable("PC3D_DOLL_MAP"), out var value) ? value : 6;
            Assert.That(PendingLevel.SetPending(map), Is.True);
            try
            {
                yield return SceneManager.LoadSceneAsync(SceneNames.Battle);
                yield return new WaitForSeconds(.4f);
                var battle = UnityEngine.Object.FindObjectOfType<BattleController>();
                var input = UnityEngine.Object.FindObjectOfType<BattleInteractionController>();
                Assert.NotNull(battle);
                Assert.NotNull(input);
                var ally = battle.GetTeam(0);
                var blue = battle.GetTeam(1);
                var actor = ally.Characters.FirstOrDefault(c => c.Alive && c.Inventory.Contains(WeaponId.VoodooDoll));
                Assert.NotNull(actor, "正式配装中缺少影偶");
                int ammo = actor.Inventory.CountUses(WeaponId.VoodooDoll);
                Assert.That(ammo, Is.GreaterThan(0).And.LessThan(int.MaxValue));
                Assert.That(input.SelectUnit(actor), Is.True);
                // 普通玩家可以切全图找目标。先等待镜头过渡，仍按实际第一命中与遮挡判定。
                EventBus.Publish(BattleEvents.CameraOverviewToggleRequested);
                yield return new WaitForSeconds(1.05f);
                Assert.That(BattleApi.SelectWeapon((int)WeaponId.VoodooDoll), Is.True);

                CrewBase target = null;
                Vector3 aim = default;
                foreach (CrewBase candidate in blue.Characters)
                {
                    Debug.Log($"[Doll] from={actor.PhysicsCenter} to={candidate.PhysicsCenter} link={battle.CanLinkDoll(actor, candidate)}");
                    if (!battle.CanLinkDoll(actor, candidate) ||
                        !FindMove(battle, actor, candidate, out aim)) continue;
                    input.ReviewDollPickerWorldPoint = candidate.PhysicsCenter;
                    yield return null;
                    BattleApi.ConfirmOperation(); // choose only, not paid
                    if (!input.DollTargetLocked) continue;
                    Assert.That(actor.Inventory.CountUses(WeaponId.VoodooDoll), Is.EqualTo(ammo));
                    target = candidate;
                    break;
                }
                Assert.NotNull(target, "当前镜头无可见且可挪动的真实敌棋；换测试地图或检查目标可读性");
                BattleApi.CancelOperation();
                Assert.That(input.DollTargetLocked, Is.False);
                Assert.That(actor.Inventory.CountUses(WeaponId.VoodooDoll), Is.EqualTo(ammo));

                Assert.That(BattleApi.SelectWeapon((int)WeaponId.VoodooDoll), Is.True);
                input.ReviewDollPickerWorldPoint = target.PhysicsCenter;
                yield return null;
                BattleApi.ConfirmOperation();
                Assert.That(input.DollTargetLocked, Is.True);
                var before = target.PhysicsCenter;
                bool hadThrow = target.CurrentAction.Thrown;
                var ownAmmo = target.Inventory.Count;
                input.ReviewPointAimWorldTarget = aim;
                yield return null;
                Assert.That(input.FieldTargetValid, Is.True, "合法实际落位预览不可确认");
                BattleApi.ConfirmOperation();
                input.ReviewPointAimWorldTarget = null;
                input.ReviewDollPickerWorldPoint = null;
                Assert.That(actor.Inventory.CountUses(WeaponId.VoodooDoll), Is.EqualTo(ammo - 1));
                Assert.That(battle.IsFieldWeaponActive, Is.True);
                Assert.That(battle.AllProjectiles.Count, Is.Zero);
                yield return new WaitForSeconds(.20f);
                Assert.That(battle.CurrentTeam.TeamIndex, Is.Zero, "绑线演出时不能推进蓝队");

                float stop = Time.realtimeSinceStartup + 5f;
                bool sawMotion = false;
                while (battle.IsFieldWeaponActive && Time.realtimeSinceStartup < stop)
                {
                    sawMotion |= target.IsJumping;
                    yield return null;
                }
                Assert.That(battle.IsFieldWeaponActive, Is.False);
                Assert.That(sawMotion, Is.True);
                Assert.That(Vector3.Distance(before, target.PhysicsCenter), Is.GreaterThan(.65f));
                Assert.That(target.CurrentAction.Thrown, Is.EqualTo(hadThrow));
                Assert.That(target.Inventory.Count, Is.EqualTo(ownAmmo));
                Debug.Log($"[Doll] L{map} target={target.CrewId} before={before} after={target.PhysicsCenter} alive={target.Alive}");
            }
            finally { PendingLevel.ClearPending(); }
        }

        static bool FindMove(BattleController battle, CrewBase owner, CrewBase target, out Vector3 point)
        {
            for (int i = 0; i < 8; i++)
            for (int r = 3; r <= 7; r += 2)
            {
                Vector3 p = target.transform.position + Quaternion.Euler(0f, 45f * i, 0f) * Vector3.forward * r;
                if (!battle.TryPreviewDoll(owner, target, p, out var plan)
                    || plan.Destination.Kind != BallisticHitKind.Floor) continue;
                point = p;
                return true;
            }
            point = default;
            return false;
        }
    }
}
