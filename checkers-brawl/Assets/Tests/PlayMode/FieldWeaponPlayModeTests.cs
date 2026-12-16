using System;
using System.Collections;
using System.Collections.Generic;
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
            var damage = new List<CrewDamagedPayload>();
            void ObserveDamage(CrewDamagedPayload hit) { if (hit.TeamIndex == 1) damage.Add(hit); }
            EventBus.Subscribe(BattleEvents.CrewDamaged, ObserveDamage);
            try
            {
                // 云端用于验证「真跳进射程再落锚」。潮汐选有低路线的交换机，云端蓝队出生太高。
                int map = int.TryParse(Environment.GetEnvironmentVariable("PC3D_FIELD_MAP"), out int m)
                    ? m : id == WeaponId.Anchor ? 1 : 7;
                Assert.That(PendingLevel.SetPending(map), Is.True, "没有正式战场 " + map);
                yield return SceneManager.LoadSceneAsync(SceneNames.Battle);
                var battle = UnityEngine.Object.FindObjectOfType<BattleController>();
                var input = UnityEngine.Object.FindObjectOfType<BattleInteractionController>();
                Assert.NotNull(battle);
                Assert.NotNull(input);
                Assert.That(battle.LevelNumber, Is.EqualTo(map));
                battle.GetTeam(0).AiControlled = false;
                battle.GetTeam(1).AiControlled = false;
                for (int ticks = 0; ticks < 35 && !battle.AllCrews.All(c => c.Alive && c.IsGrounded); ticks++)
                    yield return new WaitForFixedUpdate();
                Assert.That(battle.AllCrews.All(c => c.Alive && c.IsGrounded), Is.True, "开局要先站稳再评估地势");

                var roster = battle.GetTeam(0).Characters.Where(c => c.Alive && c.Inventory.Contains(id)).ToArray();
                Assert.That(roster, Is.Not.Empty, "场地道具必须来自正式配装，不能注入");
                string OpeningTrace() => string.Join("; ", battle.AllCrews.Select(c =>
                    $"{c.TeamIndex}/{c.CrewId}:{c.transform.position:F2}/{c.Inventory.CountUses(id)}"));
                var direct = roster.Select(c => (unit: c, target: Plan(battle, c, id)))
                    .FirstOrDefault(x => x.target.HasValue);
                bool preferHop = map == 1 && id == WeaponId.Anchor;
                CrewBase owner = direct.unit;
                Vector3? aim = direct.target;
                if (preferHop || !aim.HasValue)
                {
                    var route = FindHop(battle, roster, id, map);
                    Assert.That(route.unit, Is.Not.Null,
                        $"L{map} {id}: 无真实一步跳线可进射程; positions: {OpeningTrace()}");
                    owner = route.unit;
                    Vector3 atStart = owner.PhysicsCenter;
                    AimSettings.SetCached(AimMode.Point);
                    Assert.That(input.SelectUnit(owner), Is.True);
                    input.ReviewPointAimWorldTarget = route.floor;
                    BattleApi.SelectThrowSelf();
                    yield return null;
                    Assert.That(input.IsOperationActive, Is.True);
                    Assert.That(input.AimImpactHit.Kind, Is.EqualTo(BallisticHitKind.Floor));
                    Assert.That(Vector3.Distance(input.AimImpactHit.Point, route.land), Is.LessThan(.45f));
                    BattleApi.ConfirmOperation();
                    input.ReviewPointAimWorldTarget = null;

                    for (int ticks = 0; ticks < 90; ticks++)
                    {
                        yield return new WaitForFixedUpdate();
                        if (!owner.Alive || (owner.IsGrounded && !owner.IsMoving() &&
                            Vector3.Distance(owner.PhysicsCenter, atStart) > 2f))
                            break;
                    }
                    Assert.That(owner.Alive && owner.IsGrounded, Is.True, "真实跳跃必须活着落稳");
                    Assert.That(Vector3.Distance(owner.PhysicsCenter, atStart), Is.GreaterThan(2f));
                    Assert.That(Vector3.Distance(owner.PhysicsCenter, route.land), Is.LessThan(1.25f),
                        "实跳必须与验过的可站落点一致");
                    Assert.That(input.SelectedCharacter, Is.SameAs(owner), "跳后出手必须仍是同一枚棋");
                    Assert.That(owner.CurrentAction.CanShoot, Is.True);
                    // 接地可能比到账/退出执行状态早一拍，不越过玩家仍在等待的输入闸。
                    float until = Time.realtimeSinceStartup + 5f;
                    while ((input.State != InteractionState.SelectedIdle || battle.Supplies?.Busy == true) &&
                           Time.realtimeSinceStartup < until)
                        yield return null;
                    Assert.That(input.State, Is.EqualTo(InteractionState.SelectedIdle), "落地后操作栏没有恢复");
                    Assert.That(input.SelectedCharacter, Is.SameAs(owner));
                    aim = Plan(battle, owner, id);
                    Debug.Log($"[FieldRoute] {id} L{map} crew={owner.CrewId} " +
                        $"jump={atStart:F2}->{owner.PhysicsCenter:F2} aim={aim} opening={OpeningTrace()}");
                }
                Assert.That(aim.HasValue, Is.True, $"L{map} {id}: 到位后没有真实伤害候选 {OpeningTrace()}");
                int uses = owner.Inventory.CountUses(id);
                Assert.That(uses, Is.GreaterThan(0).And.LessThan(int.MaxValue));
                // 即使使用拖拽瞄准设置，场地动作仍必须进专用点选。
                AimSettings.SetCached(AimMode.Drag);
                Assert.That(input.SelectedCharacter == owner || input.SelectUnit(owner), Is.True);
                Assert.That(BattleApi.SelectWeapon((int)id), Is.True);
                Assert.That(input.CurrentModule, Is.EqualTo(OperationModuleKind.FieldTarget));

                input.ReviewPointAimWorldTarget = new Vector3(-2f, 0f, -2f);
                yield return null;
                Assert.That(input.FieldTargetValid, Is.False);
                BattleApi.ConfirmOperation();
                Assert.That(owner.Inventory.CountUses(id), Is.EqualTo(uses));
                Assert.That(battle.IsFieldWeaponActive, Is.False);
                Assert.That(input.IsOperationActive, Is.True, "无效瞄点不该浪费回合");

                input.ReviewPointAimWorldTarget = aim.Value;
                yield return null;
                Assert.That(input.FieldTargetValid, Is.True);
                Assert.That(battle.TryPreviewFieldWeapon(owner, id, aim.Value, out var plan), Is.True);
                damage.Clear();
                int turn = battle.CurrentTeam.TeamIndex;
                int reg = battle.PersistentObjects.All.Count;
                BattleApi.ConfirmOperation();
                input.ReviewPointAimWorldTarget = null;
                Assert.That(battle.IsFieldWeaponActive && battle.IsAnythingActive(), Is.True);
                Assert.That(owner.Inventory.CountUses(id), Is.EqualTo(uses - 1));
                Assert.That(battle.AllProjectiles.Count, Is.Zero, "场地效果没有通用炸弹弹体");
                if (id == WeaponId.Anchor)
                    Assert.That(GameObject.Find("落锚 · 原生云锚"), Is.Not.Null, "正式原生物件未接上");
                yield return new WaitForSeconds(.20f);
                Assert.That(battle.CurrentTeam.TeamIndex, Is.EqualTo(turn), "先兆阶段不提前换队");

                float started = Time.realtimeSinceStartup;
                while (battle.IsFieldWeaponActive && Time.realtimeSinceStartup - started < 5f)
                    yield return null;
                Assert.That(battle.IsFieldWeaponActive, Is.False, "原生演出没有完成");
                Assert.That(damage, Is.Not.Empty, "落位合法但没有产生真实伤害事件");
                foreach (var one in damage.GroupBy(hit => hit.CrewId))
                {
                    Assert.That(one.Count(), Is.EqualTo(1), "单枚棋子不能被连续物理步重复伤害");
                    Assert.That(one.Single().Damage, Is.EqualTo(
                        id == WeaponId.Anchor ? FieldWeaponRules.AnchorDamage : FieldWeaponRules.WaveDamage));
                }
                Assert.That(owner.Inventory.CountUses(id), Is.EqualTo(uses - 1));
                int total = damage.Count;
                Assert.That(battle.PersistentObjects.All.Count, Is.EqualTo(reg), "一次性动作不能成为永久堵路物件");
                Debug.Log($"[FieldWeapon] {id} L{map} point={aim.Value:F2} floor={plan.Floor:F2} crest={plan.Crest:F2} impacted={total}");
            }
            finally
            {
                EventBus.Unsubscribe(BattleEvents.CrewDamaged, ObserveDamage);
                AimSettings.SetCached(mode);
                PendingLevel.ClearPending();
            }
        }

        static (CrewBase unit, Vector3 floor, Vector3 land) FindHop(
            BattleController battle, IReadOnlyList<CrewBase> roster, WeaponId id, int map)
        {
            BattlePhysicsWorld world = battle.PhysicsWorld;
            var foes = battle.GetTeam(1).Characters.Where(c => c.Alive).ToArray();
            var samples = new Vector3[42];
            foreach (CrewBase owner in roster)
            {
                if (!owner.IsGrounded || !owner.CurrentAction.CanThrow || !owner.CurrentAction.CanShoot)
                    continue;
                foreach (Vector3 probe in CandidatePoints(owner, foes, map))
                {
                    float y = world.SampleSurfaceY(probe.x, probe.z, out bool water, out bool absent);
                    if (water || absent) continue;
                    Vector3 floor = new Vector3(probe.x, y, probe.z);
                    Vector3 half = owner.WorldHalfExtents;
                    Vector3 origin = owner.PhysicsCenter;
                    Vector3 destination = JumpRules.ClampTarget(origin, floor + Vector3.up * half.y, out bool clamped);
                    if (clamped || Vector3.Distance(origin, destination) < 2.6f) continue;
                    // 复制玩家从地面点换算到中心的同一入口，只查轨迹，不设置任何单位位置、初速或库存。
                    Vector3 release = JumpRules.LaunchVelocity(origin, destination);
                    if (!JumpRules.PredictLanding(world, origin, release, half, owner.CrewId,
                            samples, out _, out BallisticHit land, out _, out bool blocked)
                        || blocked || land.Kind != BallisticHitKind.Floor
                        || Vector3.Distance(land.Point, destination) > .86f
                        || !StableFeet(world, land.Point, half))
                        continue;
                    Vector3 futurePivot = land.Point - owner.ColliderCenterOffset;
                    if (foes.Any(foe => Reaches(world, id, futurePivot, foe)))
                        return (owner, floor, land.Point);
                }
            }
            return default;
        }

        static IEnumerable<Vector3> CandidatePoints(CrewBase owner, CrewBase[] foes, int map)
        {
            if (map == 1) yield return new Vector3(20f, 0f, 15f); // 云台中央的实际开阔站面
            var pivot = owner.PhysicsCenter;
            foreach (var enemy in foes.OrderBy(foe => (foe.PhysicsCenter - pivot).sqrMagnitude))
            {
                Vector3 towards = enemy.PhysicsCenter - pivot;
                towards.y = 0f;
                if (towards.sqrMagnitude < .001f) continue;
                foreach (float bearing in new[] { 0f, -24f, 24f, -49f, 49f, -76f, 76f })
                    foreach (float distance in new[] { 10.5f, 8.8f, 7.1f, 5.5f, 3.5f })
                        yield return pivot + Quaternion.AngleAxis(bearing, Vector3.up) * towards.normalized * distance;
            }
        }

        static bool StableFeet(BattlePhysicsWorld world, Vector3 center, Vector3 half)
        {
            float floor = center.y - half.y;
            for (int x = -1; x <= 1; x += 2)
                for (int z = -1; z <= 1; z += 2)
                    if (!world.TerrainCollision.SampleTopY(center.x + x * (half.x + .18f),
                            center.z + z * (half.z + .18f), floor + .27f, out float y)
                        || Mathf.Abs(y - floor) > .27f)
                        return false;
            return true;
        }

        static bool Reaches(BattlePhysicsWorld world, WeaponId id, Vector3 pivot, CrewBase foe)
        {
            if (!FieldWeaponRules.TryBuild(world, id, pivot, foe.transform.position, out var plan)) return false;
            return id == WeaponId.Anchor
                ? FieldWeaponRules.IntersectsAnchor(plan, plan.Floor, plan.Crest + 2f,
                    foe.PhysicsCenter, foe.WorldHalfExtents)
                : FieldWeaponRules.IntersectsWave(plan, 0f, plan.Length, foe.PhysicsCenter, foe.WorldHalfExtents);
        }

        static Vector3? Plan(BattleController battle, CrewBase pawn, WeaponId id) =>
            battle.TryPlanFieldWeapon(pawn, id, out var aim, out _) ? aim : (Vector3?)null;
    }
}
