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
            void ObserveDamage(CrewDamagedPayload hit) { if (id == WeaponId.TidalWave || hit.TeamIndex == 1) damage.Add(hit); }
            EventBus.Subscribe(BattleEvents.CrewDamaged, ObserveDamage);
            try
            {
                // 云端验证从出生位即可点选远处；潮汐选有实战低层棋子的交换机。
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
                var direct = roster.Select(c => (unit: c, target: id == WeaponId.TidalWave
                        ? PlayerTidePoint(battle, c) : Plan(battle, c, id)))
                    .FirstOrDefault(x => x.target.HasValue);
                CrewBase owner = direct.unit;
                Vector3? aim = direct.target;
                if (!aim.HasValue && id == WeaponId.Anchor)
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

                if (id == WeaponId.TidalWave)
                {
                    Assert.IsTrue(input.ConsumesWasdForOperation, "调高低时不能同时推镜头。");
                    Vector3 shallow = aim.Value;
                    shallow.y = battle.PhysicsWorld.WaterWorldY + FieldWeaponRules.WaveMinRise;
                    input.ReviewPointAimWorldTarget = shallow;
                    yield return null;
                    Assert.That(input.AimHeightDelta, Is.EqualTo(FieldWeaponRules.WaveMinRise).Within(.001f));
                    Assert.That(owner.Inventory.CountUses(id), Is.EqualTo(uses));
                }
                input.ReviewPointAimWorldTarget = aim.Value;
                yield return null;
                Assert.That(input.FieldTargetValid, Is.True);
                Assert.That(battle.TryPreviewFieldWeapon(owner, id, aim.Value, out var plan), Is.True);
                var expectedWet = Array.Empty<CrewBase>();
                if (id == WeaponId.TidalWave)
                {
                    Assert.That(plan.Length, Is.GreaterThanOrEqualTo(Mathf.Min(battle.PhysicsWorld.WorldWidth, battle.PhysicsWorld.WorldDepth)));
                    Assert.That(input.AimHeightDelta, Is.EqualTo(plan.Crest - plan.Floor).Within(.001f));
                    var preview = UnityEngine.Object.FindObjectOfType<FieldWeaponView>();
                    Assert.NotNull(preview);
                    var mesh = preview.GetComponent<MeshFilter>().sharedMesh;
                    int atCrest = mesh.vertices.Count(p => Mathf.Abs(preview.transform.TransformPoint(p).y - plan.Crest) < .001f);
                    Assert.That(atCrest, Is.GreaterThan(100), "可见潮线必须落在实际判定海拔。");
                    expectedWet = CoveredByTide(battle, plan).ToArray();
                    Assert.That(expectedWet.Any(c => c.TeamIndex == 0) && expectedWet.Any(c => c.TeamIndex == 1), Is.True,
                        "正式几何需命中低位的双方，而不是为通过测试移走友军。");
                }
                else if (map == 1)
                {
                    Vector3 flatDelta = plan.Origin - owner.PhysicsCenter; flatDelta.y = 0f;
                    Assert.That(flatDelta.magnitude, Is.GreaterThan(17f), "云端远方落锚不应受旧局部半径限制。");
                }
                damage.Clear();
                int turn = battle.CurrentTeam.TeamIndex;
                int reg = battle.PersistentObjects.All.Count;
                BattleApi.ConfirmOperation();
                input.ReviewPointAimWorldTarget = null;
                Assert.That(battle.IsFieldWeaponActive && battle.IsAnythingActive(), Is.True);
                Assert.That(owner.Inventory.CountUses(id), Is.EqualTo(uses - 1));
                Assert.That(battle.AllProjectiles.Count, Is.Zero, "场地效果没有通用炸弹弹体");
                if (id == WeaponId.Anchor)
                {
                    var body = GameObject.Find("落锚 · 原生云锚");
                    Assert.IsNotNull(body, "未生成重坠的实际物件");
                    Assert.IsNotNull(body.transform.Find("OrbitalDerelict(Clone)"), "不能以旧扁片替代卫星");
                    var renders = body.GetComponentsInChildren<Renderer>();
                    Assert.That(renders.Length, Is.GreaterThan(15));
                    Bounds volume = renders[0].bounds;
                    foreach (var renderer in renders) volume.Encapsulate(renderer.bounds);
                    Assert.That(Mathf.Min(volume.size.x, volume.size.y, volume.size.z), Is.GreaterThan(1.5f),
                        "三个轴都须有实厚，不能只有正面轮廓。");
                }
                yield return new WaitForSeconds(.20f);
                Assert.That(battle.CurrentTeam.TeamIndex, Is.EqualTo(turn), "先兆阶段不提前换队");
                Assert.That(damage, Is.Empty, "显示先兆时不能提前扣血。");

                float started = Time.realtimeSinceStartup;
                while (battle.IsFieldWeaponActive && Time.realtimeSinceStartup - started < 11f)
                    yield return null;
                Assert.That(battle.IsFieldWeaponActive, Is.False, "原生演出没有完成");
                Assert.That(damage, Is.Not.Empty, "落位合法但没有产生真实伤害事件");
                if (id == WeaponId.TidalWave)
                {
                    var observedIds = damage.Select(hit => hit.CrewId).Distinct().ToArray();
                    Assert.That(observedIds, Is.EquivalentTo(expectedWet.Select(c => c.CrewId)),
                        "无人中途移动时，降到低潮带的双方棋子都必须实际扣血，带外棋不能被误伤。");
                    Assert.That(damage.Any(hit => hit.TeamIndex == 0) && damage.Any(hit => hit.TeamIndex == 1), Is.True);
                    Assert.That(damage.GroupBy(hit => hit.CrewId).Any(hits => hits.Count() > 1), Is.True,
                        "持续潮带不该退化成一次通用撞击。");
                }
                foreach (var one in damage.GroupBy(hit => hit.CrewId))
                {
                    if (id == WeaponId.Anchor)
                    {
                        Assert.That(one.Count(), Is.EqualTo(1), "锚只允许判一次直接撞击。");
                        Assert.That(one.Single().Damage, Is.EqualTo(FieldWeaponRules.AnchorDamage));
                    }
                    else
                    {
                        Assert.That(one.Count(), Is.InRange(1, 6), "潮水按有限脉冲重复，不能每个物理步刷掉血量。");
                        Assert.That(one.All(hit => hit.Damage == FieldWeaponRules.WavePulseDamage), Is.True);
                    }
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

        [UnityTest]
        public IEnumerator Anchor_TouchdownCanHitCasterAndBothTeamsInOneRealActivation()
        {
            if (Environment.GetEnvironmentVariable("PC3D_FIELD_WEAPONS") != "1")
                Assert.Ignore("以 PC3D_FIELD_WEAPONS=1 执行正式场地输入。");
            HeadlessFrustumNoise.Suppress();
            Assert.IsTrue(PendingLevel.SetPending(1));
            yield return SceneManager.LoadSceneAsync(SceneNames.Battle);
            var battle = UnityEngine.Object.FindObjectOfType<BattleController>();
            var input = UnityEngine.Object.FindObjectOfType<BattleInteractionController>();
            battle.GetTeam(0).AiControlled = battle.GetTeam(1).AiControlled = false;
            for (int i = 0; i < 12; i++) yield return new WaitForFixedUpdate();
            var owner = battle.GetTeam(0).Characters.First(c => c.Alive && c.IsGrounded && c.Inventory.Contains(WeaponId.Anchor));
            var enemy = battle.GetTeam(1).FirstAlive();
            var ally = battle.GetTeam(0).Characters.First(c => c != owner && c.Alive);
            var world = battle.PhysicsWorld;
            Vector3 center = owner.transform.position;
            float floor = world.SampleSurfaceY(center.x, center.z, out bool water, out bool empty);
            Assert.IsFalse(water || empty);
            // One true dry shelf, two optional test seats. Only positioning/pre-hit HP is arranged;
            // no damage, outcome, inventory spending or effect is injected.
            Layout(enemy, center + Vector3.right * 1.35f);
            Layout(ally, center - Vector3.right * 1.35f);
            Physics.SyncTransforms();
            for (int i = 0; i < 3; i++) yield return new WaitForFixedUpdate();
            Assert.That(owner.IsGrounded && ally.IsGrounded && enemy.IsGrounded, Is.True);
            int before = owner.Inventory.CountUses(WeaponId.Anchor);
            var observations = new List<CrewDamagedPayload>();
            void Hit(CrewDamagedPayload item) => observations.Add(item);
            var receipts = new List<ThrowFeedbackPayload>();
            void Effect(ThrowFeedbackPayload p)
            {
                if (p.CrewId == owner.CrewId && p.Weapon == WeaponId.Anchor) receipts.Add(p);
            }
            EventBus.Subscribe(BattleEvents.CrewDamaged, Hit);
            EventBus.Subscribe(BattleEvents.ThrowResolved, Effect);
            try
            {
                Assert.IsTrue(input.SelectUnit(owner));
                Assert.IsTrue(BattleApi.SelectWeapon((int)WeaponId.Anchor));
                var aim = new Vector3(center.x, floor, center.z);
                input.ReviewPointAimWorldTarget = aim;
                yield return null;
                Assert.IsTrue(input.FieldTargetValid);
                Assert.IsTrue(battle.TryPreviewFieldWeapon(owner, WeaponId.Anchor, aim, out var zone));
                int expectedFriends = battle.GetTeam(0).Characters.Count(c => c.Alive &&
                    FieldWeaponRules.IntersectsAnchor(zone, c.PhysicsCenter, c.WorldHalfExtents));
                Assert.GreaterOrEqual(expectedFriends, 2, "提示包括队友和施放者");
                Assert.AreEqual(expectedFriends, BattleApi.Aim.AnchorFriendlies);
                yield return null;
                Assert.IsTrue(UnityEngine.Object.FindObjectsOfType<TMPro.TMP_Text>()
                    .Any(t => t.isActiveAndEnabled && t.text.Contains("粉色棋也会受伤")));
                Assert.AreEqual(before, owner.Inventory.CountUses(WeaponId.Anchor));
                BattleApi.ConfirmOperation();
                Assert.AreEqual(0, BattleApi.Aim.AnchorFriendlies);
                input.ReviewPointAimWorldTarget = null;
                Assert.AreEqual(before - 1, owner.Inventory.CountUses(WeaponId.Anchor));
                yield return new WaitForSeconds(.5f);
                Assert.That(observations, Is.Empty, "卫星还没触地，不该沿下降路径提前伤人。");
                Assert.That(receipts, Is.Empty, "已确认不代表已经结算，更不应报空结果");
                float deadline = Time.realtimeSinceStartup + 7f;
                while (battle.IsFieldWeaponActive && Time.realtimeSinceStartup < deadline) yield return null;
                foreach (var pawn in new[] { owner, ally, enemy })
                {
                    var hits = observations.Where(x => x.CrewId == pawn.CrewId).ToArray();
                    Assert.AreEqual(1, hits.Length, "同一组触地必须包含己方、敌方和操作者，每枚只结一次。");
                    Assert.That(hits[0].Damage, Is.EqualTo(FieldWeaponRules.AnchorDamage));
                }
                var receipt = receipts.Single();
                Assert.AreEqual(ThrowEndKind.FieldComplete, receipt.End);
                Assert.AreEqual(observations.Sum(d => d.HealthRemoved), receipt.Damage);
                Assert.AreEqual(-1, receipt.VictimId, "多人伤害不能全归到最后一枚棋");
            }
            finally
            {
                EventBus.Unsubscribe(BattleEvents.CrewDamaged, Hit);
                EventBus.Unsubscribe(BattleEvents.ThrowResolved, Effect);
                if (input != null) input.ReviewPointAimWorldTarget = null;
                PendingLevel.ClearPending();
            }

            void Layout(CrewBase pawn, Vector3 wanted)
            {
                float actualY = world.SampleSurfaceY(wanted.x, wanted.z, out bool wet, out bool absent);
                Assert.IsFalse(wet || absent);
                Assert.That(actualY, Is.EqualTo(floor).Within(.17f), "夹具必须同台，不能造假悬空");
                Vector3 pos = new Vector3(wanted.x, actualY + pawn.WorldHalfExtents.y + .14f, wanted.z)
                    - pawn.ColliderCenterOffset;
                pawn.transform.position = pos;
                if (pawn.Body != null) pawn.Body.position = pos;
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
                ? FieldWeaponRules.IntersectsAnchor(plan, foe.PhysicsCenter, foe.WorldHalfExtents)
                : FieldWeaponRules.IntersectsWave(plan, 0f, plan.Length, foe.PhysicsCenter, foe.WorldHalfExtents);
        }

        static Vector3? PlayerTidePoint(BattleController battle, CrewBase owner)
        {
            var world = battle.PhysicsWorld;
            // AI rejects bad trades. A human may deliberately flood both teams; choose for
            // physical coverage, then exercise the same paid selection/confirm as a player.
            for (int side = 0; side < 4; side++)
            {
                Vector3 aim = FieldWeaponRules.WaveEdgeChoice(world, side);
                if (!battle.TryPreviewFieldWeapon(owner, WeaponId.TidalWave, aim, out var plan)) continue;
                var covered = CoveredByTide(battle, plan);
                if (covered.Exists(c => c.TeamIndex == 0) && covered.Exists(c => c.TeamIndex == 1))
                    return aim;
            }
            return null;
        }

        static List<CrewBase> CoveredByTide(BattleController battle, FieldWeaponPlan plan) =>
            battle.AllCrews.Where(c => c.Alive &&
                FieldWeaponRules.IntersectsWave(plan, 0f, plan.Length, c.PhysicsCenter, c.WorldHalfExtents)).ToList();

        static Vector3? Plan(BattleController battle, CrewBase pawn, WeaponId id) =>
            battle.TryPlanFieldWeapon(pawn, id, out var aim, out _) ? aim : (Vector3?)null;
    }
}
