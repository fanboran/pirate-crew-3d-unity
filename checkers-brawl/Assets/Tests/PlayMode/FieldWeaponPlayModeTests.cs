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
    /// <summary>真实场景内验证玩家点击所用的入口；使用生产库存，不注入装备。</summary>
    public sealed class FieldWeaponPlayModeTests
    {
        [UnityTest]
        public IEnumerator Anchor_PlayerAimRejectsInvalidAndPaysForOneDirectImpact() => Exercise(WeaponId.Anchor);

        [UnityTest]
        public IEnumerator Tide_PlayerAimPaysForOneSweepAndDoesNotSpawnStandardBomb() => Exercise(WeaponId.TidalWave);

        static IEnumerator Exercise(WeaponId id)
        {
            if (Environment.GetEnvironmentVariable("PC3D_FIELD_WEAPONS") != "1")
                Assert.Ignore("测试正式配装合入后设置 PC3D_FIELD_WEAPONS=1。");
            HeadlessFrustumNoise.Suppress();
            AimMode mode = AimSettings.Mode;
            try
            {
                // 拖拽模式下照样进场地点选，武器不伪装成标准投掷。
                AimSettings.SetCached(AimMode.Drag);
                int map = int.TryParse(Environment.GetEnvironmentVariable("PC3D_FIELD_MAP"), out int m) ? m : 1;
                Assert.That(PendingLevel.SetPending(map), Is.True, "没有正式战场 " + map);
                yield return SceneManager.LoadSceneAsync(SceneNames.Battle);
                yield return new WaitForSeconds(.25f);
                AimSettings.SetCached(AimMode.Drag);
                var battle = UnityEngine.Object.FindObjectOfType<BattleController>();
                var input = UnityEngine.Object.FindObjectOfType<BattleInteractionController>();
                Assert.NotNull(battle);
                Assert.NotNull(input);
                var owner = battle.GetTeam(0).Characters.Where(c => c.Alive && c.Inventory.Contains(id))
                    .Select(c => (unit: c, target: Plan(battle, c, id)))
                    .FirstOrDefault(x => x.target.HasValue);
                Assert.NotNull(owner.unit, "核对正式配装及该图开局有无可打目标：" + id + " L" + map);
                int uses = owner.unit.Inventory.CountUses(id);
                Assert.That(uses, Is.GreaterThan(0).And.LessThan(int.MaxValue));
                Assert.That(input.SelectUnit(owner.unit), Is.True);
                Assert.That(BattleApi.SelectWeapon((int)id), Is.True);
                Assert.That(input.CurrentModule, Is.EqualTo(OperationModuleKind.FieldTarget));

                input.ReviewPointAimWorldTarget = new Vector3(-2f, 0f, -2f);
                yield return null;
                Assert.That(input.FieldTargetValid, Is.False);
                BattleApi.ConfirmOperation();
                Assert.That(owner.unit.Inventory.CountUses(id), Is.EqualTo(uses));
                Assert.That(battle.IsFieldWeaponActive, Is.False);
                Assert.That(input.IsOperationActive, Is.True, "无效瞄点不该浪费回合");

                input.ReviewPointAimWorldTarget = owner.target.Value;
                yield return null;
                Assert.That(input.FieldTargetValid, Is.True);
                Assert.That(battle.TryPreviewFieldWeapon(owner.unit, id, owner.target.Value, out var plan), Is.True);
                var before = battle.AllCrews.ToDictionary(c => c.CrewId, c => c.Health);
                int turn = battle.CurrentTeam.TeamIndex;
                int reg = battle.PersistentObjects.All.Count;
                BattleApi.ConfirmOperation();
                input.ReviewPointAimWorldTarget = null;
                Assert.That(battle.IsFieldWeaponActive && battle.IsAnythingActive(), Is.True);
                Assert.That(owner.unit.Inventory.CountUses(id), Is.EqualTo(uses - 1));
                Assert.That(battle.AllProjectiles.Count, Is.Zero, "场地效果没有通用炸弹弹体");
                if (id == WeaponId.Anchor)
                    Assert.That(GameObject.Find("落锚 · 原生云锚"), Is.Not.Null, "正式原生物件未接上");
                yield return new WaitForSeconds(.20f);
                Assert.That(battle.CurrentTeam.TeamIndex, Is.EqualTo(turn), "先兆阶段不提前换队");

                float started = Time.realtimeSinceStartup;
                while (battle.IsFieldWeaponActive && Time.realtimeSinceStartup - started < 5f)
                    yield return null;
                Assert.That(battle.IsFieldWeaponActive, Is.False, "原生演出没有完成");
                int total = battle.GetTeam(1).Characters.Count(c => c.Health < before[c.CrewId]);
                Assert.That(total, Is.GreaterThan(0), "落位合法但没有产生真实命中");
                foreach (var enemy in battle.GetTeam(1).Characters)
                    Assert.That(before[enemy.CrewId] - enemy.Health, Is.LessThanOrEqualTo(
                        id == WeaponId.Anchor ? FieldWeaponRules.AnchorDamage : FieldWeaponRules.WaveDamage),
                        "单枚棋子不能被连续物理步重复伤害");
                Assert.That(battle.PersistentObjects.All.Count, Is.EqualTo(reg), "一次性动作不能成为永久堵路物件");
                Debug.Log($"[FieldWeapon] {id} L{map} point={owner.target.Value:F2} floor={plan.Floor:F2} crest={plan.Crest:F2} impacted={total}");
            }
            finally
            {
                AimSettings.SetCached(mode);
                PendingLevel.ClearPending();
            }
        }

        static Vector3? Plan(BattleController battle, CrewBase pawn, WeaponId id) =>
            battle.TryPlanFieldWeapon(pawn, id, out var aim, out _) ? aim : (Vector3?)null;
    }
}
