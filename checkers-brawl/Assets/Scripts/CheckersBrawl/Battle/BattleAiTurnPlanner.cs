using System.Collections.Generic;
using CheckersBrawl.Combat;
using CheckersBrawl.Data;
using UnityEngine;

namespace CheckersBrawl.Battle
{
    public enum BattleAiActionKind { Shoot, Jump }

    /// <summary>供 AI 只读规划，不持有场景单位或改变库存。</summary>
    public readonly struct BattleAiActor
    {
        public readonly int CrewId;
        public readonly Vector3 Pivot, Center, HalfExtents;
        public readonly WeaponInventory Inventory;
        public readonly bool CanJump, CanShoot;

        public BattleAiActor(int crewId, Vector3 pivot, Vector3 center, Vector3 halfExtents,
            WeaponInventory inventory, bool canJump, bool canShoot)
        {
            CrewId = crewId;
            Pivot = pivot;
            Center = center;
            HalfExtents = halfExtents;
            Inventory = inventory;
            CanJump = canJump;
            CanShoot = canShoot;
        }
    }

    public readonly struct BattleAiPlan
    {
        public readonly BattleAiActionKind Kind;
        public readonly int CrewId;
        public readonly WeaponId Weapon;
        public readonly Vector3 Velocity, LandingCenter;

        internal BattleAiPlan(BattleAiActionKind kind, int id, WeaponId weapon, Vector3 velocity, Vector3 landingCenter)
        {
            Kind = kind;
            CrewId = id;
            Weapon = weapon;
            Velocity = velocity;
            LandingCenter = landingCenter;
        }
    }

    /// <summary>全队择机：原地安全射击优先，其次跳后可射击，最后才尝试推进位置。</summary>
    public sealed class BattleAiTurnPlanner
    {
        // 查询预算：每人最多 24 个表面样点，取优先的 8 个做跳跃模拟，最多 3 次落点试射。
        static readonly float[] Spokes = { 0f, 45f, -45f, 90f, -90f, 135f, -135f, 180f };
        static readonly float[] Rings = { 0.43f, 0.67f, 0.92f };
        const int JumpSamplesPerActor = 8;
        const int FollowUpChecksPerActor = 3;
        const float MinProgress = 0.8f;
        const float MaxLandingError = 0.95f;
        const float MaxSupportHeightDifference = 0.27f;

        readonly List<Vector3> _otherAllies = new List<Vector3>(8);
        readonly List<LandingCandidate> _candidates = new List<LandingCandidate>(24);
        readonly HashSet<WeaponId> _checkedWeapons = new HashSet<WeaponId>();
        readonly Vector3[] _jumpSamples = new Vector3[48];

        readonly struct LandingCandidate
        {
            public readonly Vector3 Center;
            public readonly float Priority;
            public LandingCandidate(Vector3 center, float priority)
            {
                Center = center;
                Priority = priority;
            }
        }

        public bool TryPlan(IReadOnlyList<BattleAiActor> actors, IReadOnlyList<Vector3> enemies,
            BattlePhysicsWorld world, int? lockedCrewId, bool allowReposition, out BattleAiPlan plan)
        {
            plan = default;
            if (actors == null || enemies == null || enemies.Count == 0 || world == null) return false;

            float bestShot = 0f;
            for (int i = 0; i < actors.Count; i++)
            {
                BattleAiActor a = actors[i];
                if (!Eligible(a, lockedCrewId)) continue;
                LookUpAllies(actors, a.CrewId);
                float shot = BestShot(a, a.Pivot, enemies, world, out var weapon, out var velocity);
                if (shot <= bestShot) continue;
                bestShot = shot;
                plan = new BattleAiPlan(BattleAiActionKind.Shoot, a.CrewId, weapon, velocity, default);
            }
            if (bestShot > 0f) return true;
            if (!allowReposition || world.TerrainCollision == null) return false;

            float bestReposition = 0f;
            for (int i = 0; i < actors.Count; i++)
            {
                BattleAiActor a = actors[i];
                if (!a.CanJump || !Eligible(a, lockedCrewId)) continue;
                LookUpAllies(actors, a.CrewId);
                float currentRange = TargetRange(a.Center, enemies, out var nearest);
                GatherLandings(a, nearest, enemies, world);
                int followUps = FollowUpChecksPerActor;
                int count = Mathf.Min(_candidates.Count, JumpSamplesPerActor);
                for (int j = 0; j < count; j++)
                {
                    Vector3 target = _candidates[j].Center;
                    if (!TrySafeLanding(world, a, target, out Vector3 velocity, out Vector3 landing))
                        continue;

                    float range = TargetRange(landing, enemies, out _);
                    // 不向敌人脚下硬挤。真正进攻由下一次稳定后的重新瞄准决定。
                    if (range < 1.4f) continue;
                    float progress = currentRange - range;
                    float rise = Mathf.Clamp(landing.y - a.Center.y, -2f, 2f);
                    float motion = Mathf.Sqrt(HorizontalDistanceSquared(a.Center, landing));
                    float positional = progress + 0.30f * rise - 0.08f * motion;
                    float followUp = 0f;
                    if (followUps > 0)
                    {
                        followUps--;
                        Vector3 nextPivot = landing + (a.Pivot - a.Center);
                        followUp = BestShot(a, nextPivot, enemies, world, out _, out _);
                    }

                    if (followUp <= 0f && (progress < MinProgress || positional <= 0f)) continue;
                    // 先比较可兑现的攻击，再比较出手位置；只靠近而不能打的跳位不得压过有打击机会的跳位。
                    float score = followUp > 0f ? 100f + Mathf.Min(followUp, 99f) + positional * 0.01f
                        : positional;
                    if (score <= bestReposition) continue;
                    bestReposition = score;
                    plan = new BattleAiPlan(BattleAiActionKind.Jump, a.CrewId, default, velocity, landing);
                }
            }
            return bestReposition > 0f;
        }

        static bool Eligible(in BattleAiActor actor, int? lockedCrewId)
        {
            if (!actor.CanShoot || actor.Inventory == null || (lockedCrewId.HasValue && actor.CrewId != lockedCrewId.Value))
                return false;
            for (int i = 0; i < actor.Inventory.Count; i++)
                if (actor.Inventory.TryGetWeaponAt(i, out var id) && WeaponAvailability.IsPlayable(id))
                    return true;
            return false;
        }

        void LookUpAllies(IReadOnlyList<BattleAiActor> actors, int self)
        {
            _otherAllies.Clear();
            for (int i = 0; i < actors.Count; i++)
                if (actors[i].CrewId != self) _otherAllies.Add(actors[i].Pivot);
        }

        float BestShot(in BattleAiActor actor, Vector3 pivot, IReadOnlyList<Vector3> enemies,
            BattlePhysicsWorld world, out WeaponId weapon, out Vector3 velocity)
        {
            weapon = default;
            velocity = default;
            float best = 0f;
            _checkedWeapons.Clear();
            for (int i = 0; i < actor.Inventory.Count; i++)
            {
                if (!actor.Inventory.TryGetWeaponAt(i, out var id) || !WeaponAvailability.IsPlayable(id)
                    || !_checkedWeapons.Add(id))
                    continue;
                WeaponStats stats = WeaponCatalog.Get(id);
                if (!BattleAiRules.TryPlanThrow(pivot, actor.CrewId, enemies, _otherAllies, world, stats,
                        out var shot, out var quality))
                    continue;

                ProjectileTriggerRules.ResolveExplosionParams(stats, out _, out float damage);
                float score = quality * damage;
                if (score <= best) continue;
                best = score;
                weapon = id;
                velocity = shot;
            }
            return best;
        }

        void GatherLandings(in BattleAiActor actor, Vector3 nearest, IReadOnlyList<Vector3> enemies, BattlePhysicsWorld world)
        {
            _candidates.Clear();
            Vector3 heading = nearest - actor.Center;
            heading.y = 0f;
            heading = heading.sqrMagnitude > 0.001f ? heading.normalized : Vector3.forward;

            for (int i = 0; i < Spokes.Length; i++)
            {
                float angle = Spokes[i] * Mathf.Deg2Rad;
                float c = Mathf.Cos(angle), s = Mathf.Sin(angle);
                Vector3 dir = new Vector3(heading.x * c - heading.z * s, 0f, heading.x * s + heading.z * c);
                for (int j = 0; j < Rings.Length; j++)
                {
                    Vector3 sample = actor.Center + dir * (JumpRules.MaxHorizontalDistance * Rings[j]);
                    if (!TryTerrainHeight(world, sample.x, sample.z, out float height)) continue;
                    sample.y = height + actor.HalfExtents.y;
                    float range = TargetRange(sample, enemies, out _);
                    if (range < 1.4f) continue;
                    float lift = Mathf.Clamp(sample.y - actor.Center.y, -2f, 2f);
                    float priority = -range + 0.4f * lift - Rings[j] * 0.35f;
                    _candidates.Add(new LandingCandidate(sample, priority));
                }
            }

            // 稳定排序：相同分值保持固定方向顺序，避免同一战局测试结果随机。
            for (int i = 1; i < _candidates.Count; i++)
            {
                LandingCandidate item = _candidates[i];
                int slot = i;
                while (slot > 0 && item.Priority > _candidates[slot - 1].Priority)
                {
                    _candidates[slot] = _candidates[slot - 1];
                    slot--;
                }
                _candidates[slot] = item;
            }
        }

        bool TrySafeLanding(BattlePhysicsWorld world, in BattleAiActor actor, Vector3 target,
            out Vector3 velocity, out Vector3 center)
        {
            center = default;
            velocity = JumpRules.LaunchVelocity(actor.Center, target);
            // AI 不借高差反解出远超普通跳跃的竖直初速；撞墙后偶然停稳也不是安全路线。
            float speedLimit = JumpRules.MaxLaunchSpeed * 1.05f;
            if (velocity.sqrMagnitude > speedLimit * speedLimit ||
                !JumpRules.PredictLanding(world, actor.Center, velocity, actor.HalfExtents, actor.CrewId,
                    _jumpSamples, out _, out var hit, out _, out bool blocked)
                || blocked || hit.Kind != BallisticHitKind.Floor
                || HorizontalDistanceSquared(hit.Point, target) > MaxLandingError * MaxLandingError)
                return false;

            // 不凭盒扫挂住悬崖一角即可算站稳；四角都需有余量且不能靠踩棋子或活动障碍立足。
            float dx = actor.HalfExtents.x + 0.18f, dz = actor.HalfExtents.z + 0.18f;
            for (int x = -1; x <= 1; x += 2)
            for (int z = -1; z <= 1; z += 2)
                if (!TryTerrainHeight(world, hit.Point.x + x * dx, hit.Point.z + z * dz, out float y)
                    || Mathf.Abs(y - hit.SurfacePoint.y) > MaxSupportHeightDifference)
                    return false;
            center = hit.Point;
            return true;
        }

        static bool TryTerrainHeight(BattlePhysicsWorld world, float x, float z, out float height)
        {
            height = 0f;
            if (world.WorldWidth > 0f && world.WorldDepth > 0f
                && (x < 0f || z < 0f || x > world.WorldWidth || z > world.WorldDepth))
                return false;
            height = world.SampleSurfaceY(x, z, out bool water, out bool outside);
            return !water && !outside && height > world.WaterWorldY + 0.08f;
        }

        static float TargetRange(Vector3 point, IReadOnlyList<Vector3> enemies, out Vector3 nearest)
        {
            nearest = default;
            float best = float.PositiveInfinity;
            for (int i = 0; i < enemies.Count; i++)
            {
                float distance = HorizontalDistanceSquared(point, enemies[i]);
                if (distance >= best) continue;
                best = distance;
                nearest = enemies[i];
            }
            return Mathf.Sqrt(best);
        }

        static float HorizontalDistanceSquared(Vector3 a, Vector3 b)
        {
            float x = a.x - b.x, z = a.z - b.z;
            return x * x + z * z;
        }
    }
}
