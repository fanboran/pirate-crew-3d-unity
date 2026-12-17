using System.Collections.Generic;
using CheckersBrawl.Combat;
using CheckersBrawl.Data;
using UnityEngine;

namespace CheckersBrawl.Battle
{
    public enum BattleAiActionKind { Shoot, Jump, FieldWeapon }

    /// <summary>由真实武器装配路径在当前棋位求得，不是投掷物也不是未来落点预言。</summary>
    public readonly struct BattleAiFieldOption
    {
        public readonly int CrewId;
        public readonly WeaponId Weapon;
        public readonly Vector3 Aim;
        public readonly float Score;

        public BattleAiFieldOption(int crewId, WeaponId weapon, Vector3 aim, float score)
        {
            CrewId = crewId;
            Weapon = weapon;
            Aim = aim;
            Score = score;
        }

        public static bool IsSupported(WeaponId id) => id == WeaponId.Anchor || id == WeaponId.TidalWave || id == WeaponId.Seagull;
    }

    /// <summary>供 AI 只读规划，不持有场景单位或改变库存。</summary>
    public readonly struct BattleAiActor
    {
        public readonly int CrewId;
        public readonly Vector3 Pivot, Center, HalfExtents;
        public readonly WeaponInventory Inventory;
        public readonly bool CanJump, CanShoot, HasCrown;

        public BattleAiActor(int crewId, Vector3 pivot, Vector3 center, Vector3 halfExtents,
            WeaponInventory inventory, bool canJump, bool canShoot, bool hasCrown = false)
        {
            CrewId = crewId;
            Pivot = pivot;
            Center = center;
            HalfExtents = halfExtents;
            Inventory = inventory;
            CanJump = canJump;
            CanShoot = canShoot;
            HasCrown = hasCrown;
        }
    }

    public readonly struct BattleAiPlan
    {
        public readonly BattleAiActionKind Kind;
        public readonly int CrewId;
        public readonly WeaponId Weapon;
        public readonly Vector3 Velocity, LandingCenter, FieldAim;
        public readonly int TargetIndex;
        public readonly bool IsDetour;

        internal BattleAiPlan(BattleAiActionKind kind, int id, WeaponId weapon, Vector3 velocity, Vector3 landingCenter,
            int targetIndex = -1, Vector3 fieldAim = default, bool isDetour = false)
        {
            Kind = kind;
            CrewId = id;
            Weapon = weapon;
            Velocity = velocity;
            LandingCenter = landingCenter;
            TargetIndex = targetIndex;
            FieldAim = fieldAim;
            IsDetour = isDetour;
        }

        public static BattleAiPlan Reposition(int crewId, Vector3 velocity, Vector3 landingCenter)
            => new BattleAiPlan(BattleAiActionKind.Jump, crewId, default, velocity, landingCenter);
    }

    /// <summary>比较原地攻击与一跳后同一棋子的兑现机会。补给和回合执行仍由 TurnManager 决定。</summary>
    public sealed partial class BattleAiTurnPlanner
    {
        static readonly float[] Spokes = { 0f, 45f, -45f, 90f, -90f, 135f, -135f, 180f };
        // 离散反解不再提前约一帧落地；第二环按原实际落点 4.8 m 保留侧台的整脚余量。
        static readonly float[] Rings = { .20f, .40f, .67f, .92f };
        const int JumpSamplesPerActor = 8;
        const int FollowUpsPerActor = 2;
        const int FollowUpsPerTurn = 7;
        public const int SpeculativeTrajectoryLimit = 72;
        public const int SpeculativeStepLimit = 1800;
        const int TrajectoriesPerFollowUp = 16;
        const int StepsPerFollowUp = 420;
        const float MinProgress = 1.9f;
        const float MaxLandingError = .95f;
        const float MaxSupportHeightDifference = .27f;
        const float DangerThreshold = BattleAiTacticalTerrain.NoticeableExposure;
        const float ExpectedLossAtEdge = 27f;
        const float RescuingTeammateValue = 10f;
        const float MoveAdvantage = 1.25f;
        const float MaxRepositionFlight = 2f * JumpRules.MaxLaunchSpeed / -StandardThrowRules.LaunchGravityY;

        readonly List<Vector3> _otherAllies = new List<Vector3>(8);
        readonly List<Vector3> _visibleEnemyPivots = new List<Vector3>(8);
        readonly List<float> _weights = new List<float>(8);
        IReadOnlyList<BattleAiTarget> _targetInfo;
        BattleAiObjective _objective;
        readonly List<LandingCandidate> _candidates = new List<LandingCandidate>(32);
        readonly List<MoveCandidate> _verifiedMoves = new List<MoveCandidate>(40);
        readonly List<ActorSituation> _situations = new List<ActorSituation>(8);
        readonly HashSet<WeaponId> _checkedWeapons = new HashSet<WeaponId>();
        readonly Vector3[] _jumpSamples = new Vector3[48];
        readonly Dictionary<int, int> _followUpCount = new Dictionary<int, int>(8);

        public int LastSpeculativeTrajectoryCount { get; private set; }
        public int LastSpeculativePhysicsSteps { get; private set; }
        public int LastRepositionProbes { get; private set; }

        readonly struct Shot
        {
            public readonly WeaponId Weapon;
            public readonly Vector3 Velocity;
            public readonly float Attack, RingOut, Damage;
            public readonly Vector3 Impact;
            public readonly int Target;
            public bool CanFire => Attack > 0f;

            public Shot(WeaponId weapon, Vector3 velocity, float attack, int target, float ringOut, float damage, Vector3 impact)
            {
                Weapon = weapon;
                Velocity = velocity;
                Attack = attack;
                Target = target;
                RingOut = ringOut;
                Damage = damage;
                Impact = impact;
            }
        }

        readonly struct ActorSituation
        {
            public readonly BattleAiActor Actor;
            public readonly BattleAiTacticalTerrain.Exposure Exposure;
            public readonly Shot Shot;

            public ActorSituation(in BattleAiActor actor, in BattleAiTacticalTerrain.Exposure exposure, in Shot shot)
            {
                Actor = actor;
                Exposure = exposure;
                Shot = shot;
            }
        }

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

        readonly struct MoveCandidate
        {
            public readonly int Situation;
            public readonly Vector3 Landing, Velocity;
            public readonly BattleAiTacticalTerrain.Exposure Exposure;
            public readonly float Flight, PositionValue, Priority;
            public readonly bool RepeatOnly;

            public MoveCandidate(int situation, Vector3 landing, Vector3 velocity,
                in BattleAiTacticalTerrain.Exposure exposure, float flight, float positionValue, float priority, bool repeatOnly)
            {
                Situation = situation;
                Landing = landing;
                Velocity = velocity;
                Exposure = exposure;
                Flight = flight;
                PositionValue = positionValue;
                Priority = priority;
                RepeatOnly = repeatOnly;
            }
        }

        public bool TryPlan(IReadOnlyList<BattleAiActor> actors, IReadOnlyList<Vector3> enemies,
            BattlePhysicsWorld world, int? lockedCrewId, bool allowReposition, out BattleAiPlan plan)
        {
            _targetInfo = null;
            _objective = default;
            return TryPlanCore(actors, enemies, world, lockedCrewId, allowReposition, null, null, out plan);
        }

        public bool TryPlan(IReadOnlyList<BattleAiActor> actors, IReadOnlyList<BattleAiTarget> enemies,
            BattlePhysicsWorld world, int? lockedCrewId, bool allowReposition, in BattleAiObjective objective,
            BattleAiPlan? reachableSupply, out BattleAiPlan plan)
        {
            return TryPlan(actors, enemies, world, lockedCrewId, allowReposition, objective,
                reachableSupply, null, out plan);
        }

        public bool TryPlan(IReadOnlyList<BattleAiActor> actors, IReadOnlyList<BattleAiTarget> enemies,
            BattlePhysicsWorld world, int? lockedCrewId, bool allowReposition, in BattleAiObjective objective,
            BattleAiPlan? reachableSupply, IReadOnlyList<BattleAiFieldOption> fieldOptions, out BattleAiPlan plan,
            BattleAiRepeatPressure.Evidence? repeat = null)
        {
            _targetInfo = enemies;
            _objective = objective;
            _visibleEnemyPivots.Clear();
            _weights.Clear();
            if (enemies != null)
                for (int i = 0; i < enemies.Count; i++)
                {
                    _visibleEnemyPivots.Add(enemies[i].Pivot);
                    _weights.Add(BattleAiCombatPreference.TargetWeight(enemies[i], objective));
                }
            return TryPlanCore(actors, _visibleEnemyPivots, world, lockedCrewId,
                allowReposition, reachableSupply, fieldOptions, out plan, repeat);
        }

        bool TryPlanCore(IReadOnlyList<BattleAiActor> actors, IReadOnlyList<Vector3> enemies,
            BattlePhysicsWorld world, int? lockedCrewId, bool allowReposition, BattleAiPlan? reachableSupply,
            IReadOnlyList<BattleAiFieldOption> fieldOptions, out BattleAiPlan plan,
            BattleAiRepeatPressure.Evidence? repeat = null)
        {
            plan = default;
            LastSpeculativeTrajectoryCount = LastSpeculativePhysicsSteps = LastRepositionProbes = 0;
            ResetDetourCounters(world);
            if (actors == null || enemies == null || enemies.Count == 0 || world == null) return false;

            _situations.Clear();
            _verifiedMoves.Clear();
            _followUpCount.Clear();
            float bestValue = float.NegativeInfinity;
            bool hasDirect = false;
            Shot leadShot = default;
            BattleAiActor leadActor = default;
            for (int i = 0; i < actors.Count; i++)
            {
                BattleAiActor a = actors[i];
                if (!Eligible(a, lockedCrewId, fieldOptions)) continue;
                LookUpAllies(actors, a.CrewId);
                int directBudget = int.MaxValue, directSteps = int.MaxValue;
                Shot shot = BestShot(a, a.Pivot, enemies, world, ref directBudget, ref directSteps);
                var danger = !allowReposition && lockedCrewId.HasValue
                    ? new BattleAiTacticalTerrain.Exposure(0f, -1)
                    : BattleAiTacticalTerrain.At(world, a.Center, a.HalfExtents, enemies);
                _situations.Add(new ActorSituation(a, danger, shot));
                if (shot.CanFire)
                {
                    float value = CombatValue(shot, danger, a);
                    if (!hasDirect || value > bestValue)
                    {
                        hasDirect = true;
                        bestValue = value;
                        leadShot = shot;
                        leadActor = a;
                        plan = new BattleAiPlan(BattleAiActionKind.Shoot, a.CrewId, shot.Weapon,
                            shot.Velocity, default, shot.Target);
                    }
                }
                if (fieldOptions == null) continue;
                for (int j = 0; j < fieldOptions.Count; j++)
                {
                    var field = fieldOptions[j];
                    if (!AvailableField(a, field)) continue;
                    int stock = a.Inventory.CountUses(field.Weapon);
                    float cost = stock == int.MaxValue ? 0f : stock <= 1 ? 9f : 5f;
                    // Estimated activity on current positions isn't a guaranteed hit or future displacement.
                    float value = field.Score * .78f - cost - ExpectedLossAtEdge * danger.Value *
                        BattleAiCombatPreference.RiskWeight(a, _objective);
                    if (value <= 0f || (hasDirect && value <= bestValue + MoveAdvantage)) continue;
                    hasDirect = true;
                    bestValue = value;
                    plan = new BattleAiPlan(BattleAiActionKind.FieldWeapon, a.CrewId, field.Weapon,
                        default, default, fieldAim: field.Aim);
                }
            }

            if (!allowReposition || world.TerrainCollision == null)
                return hasDirect;

            // 普通开火/撤位规则保留，只有当前最优直炮与连续两次真实小伤的爆点相同才给其他棋试位。
            bool repeatedChip = repeat.HasValue && hasDirect && plan.Kind == BattleAiActionKind.Shoot &&
                !lockedCrewId.HasValue && _targetInfo != null &&
                repeat.Value.Matches(leadActor, _targetInfo[leadShot.Target], leadShot.Weapon,
                    leadShot.Impact, leadShot.Damage, world);

            // 有安全直接炮时，不为几分更好的纯伤害拖长回合。紧邻水缘且可能被向外推出的棋子才主动比较撤位。
            float bestFallback = float.NegativeInfinity;
            bool fallbackIsRescue = false;
            BattleAiPlan fallback = default;
            for (int i = 0; i < _situations.Count; i++)
            {
                var current = _situations[i];
                BattleAiActor actor = current.Actor;
                float caution = BattleAiCombatPreference.RiskWeight(actor, _objective);
                bool explore = repeatedChip && actor.CrewId != leadActor.CrewId;
                bool normalMove = !hasDirect || current.Exposure.Value * caution >= DangerThreshold;
                if (!actor.CanJump || (!normalMove && !explore))
                    continue;
                float currentRange = TargetRange(actor.Center, enemies, out var nearest);
                GatherLandings(actor, nearest, enemies, world, current.Exposure);
                int count = Mathf.Min(_candidates.Count, JumpSamplesPerActor);
                for (int j = 0; j < count; j++)
                {
                    LastRepositionProbes++;
                    if (!TrySafeLanding(world, actor, _candidates[j].Center, out var velocity, out var landing,
                            out float flight))
                        continue;
                    float range = TargetRange(landing, enemies, out _);
                    if (range < 1.4f) continue;
                    var after = BattleAiTacticalTerrain.At(world, landing, actor.HalfExtents, enemies);
                    float safetyGain = current.Exposure.Value - after.Value;
                    bool repeatOnly = hasDirect && (!normalMove || safetyGain < .12f);
                    if (repeatOnly && (!explore || after.Value > (caution > 1f ? .24f : .43f) ||
                            safetyGain < (caution > 1f ? -.035f : -.16f) ||
                            ReturnsToDetourOrigin(actor.CrewId, landing)))
                        continue;

                    float progress = currentRange - range;
                    float rise = Mathf.Clamp(landing.y - actor.Center.y, -2f, 2f);
                    float moveLength = Mathf.Sqrt(BattleAiTacticalTerrain.HorizontalDistanceSquared(actor.Center, landing));
                    float positionValue = progress + .30f * rise - .08f * moveLength;
                    float priority = positionValue * .72f + 12f * safetyGain -
                        .5f * (after.Value + flight) + .08f * current.Shot.Attack;
                    // 先让一次近挪看清射角，不因单纯更近就让长跳吃完现有试炮名额。
                    if (repeatOnly && moveLength <= 3.2f) priority += 3f;
                    _verifiedMoves.Add(new MoveCandidate(i, landing, velocity, after, flight, positionValue,
                        priority, repeatOnly));

                    // 没有炮也允许向下回合推进；若原地明显可能被推落，可先撤到真正安全且不远离战局太多的台面。
                    bool usefulAdvance = progress >= MinProgress && moveLength >= 3f &&
                        positionValue > 0f && safetyGain >= -.18f;
                    bool necessaryRetreat = safetyGain >= .40f && after.Value <= .20f && progress >= -6f;
                    // 不能把上次为绕路特意离开的原位再记成无炮推进。
                    if (!hasDirect && (usefulAdvance || necessaryRetreat) && priority > bestFallback &&
                        (necessaryRetreat || !ReturnsToDetourOrigin(actor.CrewId, landing)))
                    {
                        bestFallback = priority;
                        fallbackIsRescue = necessaryRetreat;
                        fallback = new BattleAiPlan(BattleAiActionKind.Jump, actor.CrewId, default, velocity, landing);
                    }
                }
            }

            _verifiedMoves.Sort(CompareMoves);
            int remaining = SpeculativeTrajectoryLimit;
            int remainingSteps = SpeculativeStepLimit;
            int followUps = 0;
            bool movedWithShot = false;
            bool mayNeedDetour = !hasDirect && float.IsNegativeInfinity(bestFallback);
            int reserveShots = mayNeedDetour ? 18 : 0;
            int reserveSteps = mayNeedDetour ? 520 : 0;
            for (int i = 0; i < _verifiedMoves.Count && followUps < FollowUpsPerTurn &&
                remaining > reserveShots && remainingSteps > reserveSteps; i++)
            {
                MoveCandidate move = _verifiedMoves[i];
                var current = _situations[move.Situation];
                BattleAiActor actor = current.Actor;
                _followUpCount.TryGetValue(actor.CrewId, out int actorChecks);
                if (actorChecks >= FollowUpsPerActor)
                    continue;
                _followUpCount[actor.CrewId] = actorChecks + 1;
                followUps++;
                LookUpAllies(actors, actor.CrewId);
                Vector3 nextPivot = move.Landing + (actor.Pivot - actor.Center);
                int thisBudget = Mathf.Min(remaining - reserveShots, TrajectoriesPerFollowUp);
                int thisStepBudget = Mathf.Min(remainingSteps - reserveSteps, StepsPerFollowUp);
                int unused = thisBudget, unusedSteps = thisStepBudget;
                Shot after = BestShot(actor, nextPivot, enemies, world, ref unused, ref unusedSteps);
                remaining -= thisBudget - unused;
                remainingSteps -= thisStepBudget - unusedSteps;
                if (!after.CanFire) continue;
                if (move.RepeatOnly && after.Damage < repeat.Value.Damage + 5f &&
                    after.Damage < _targetInfo[after.Target].Health + 1f && after.RingOut < .18f)
                    continue; // 真换打法须有明显收益：够打、够补刀，或确有环出机会。
                // 若另一位安全棋子也能开炮，撤走受威胁队员仍有全队收益；伤害显著占优时仍选直接炮。
                float rescue = RescuingTeammateValue * (current.Exposure.Value - move.Exposure.Value) *
                    BattleAiCombatPreference.RiskWeight(actor, _objective);
                float value = CombatValue(after, move.Exposure, actor) - RepositionCost(move.Flight) + rescue +
                    Mathf.Clamp(move.PositionValue, -2f, 2f) * .28f;
                if (value <= bestValue + MoveAdvantage) continue;
                bestValue = value;
                movedWithShot = true;
                plan = new BattleAiPlan(BattleAiActionKind.Jump, actor.CrewId, default, move.Velocity, move.Landing);
            }
            bool supplied = TryChooseSupply(actors, enemies, world, lockedCrewId, reachableSupply,
                hasDirect || movedWithShot ? bestValue : bestFallback, out var supply);
            BattleAiPlan detour = default;
            // 高跳会让掩体顶面变成「靠近但仍无炮」的合法保底位。不能仅因这一步
            // 抹掉同一回合能侧移后真开炮的机会。已有炮、救命撤位和抢箱均不改；
            // 只用剩下的投掷/物理配额看掩体侧边，不为普通推进重开多跳寻路。
            bool compareCover = !hasDirect && !movedWithShot && !supplied && !fallbackIsRescue &&
                (mayNeedDetour || actors.Count == 1);
            bool detourFound = compareCover &&
                (TryFindCoverStep(actors, enemies, world, ref remaining, ref remainingSteps, out detour) ||
                (mayNeedDetour && TryFindDetour(actors, enemies, world, ref remaining, ref remainingSteps, out detour)));
            LastSpeculativeTrajectoryCount = SpeculativeTrajectoryLimit - remaining;
            LastSpeculativePhysicsSteps = SpeculativeStepLimit - remainingSteps;

            if (supplied)
            {
                plan = supply;
                return true;
            }
            if (hasDirect || movedWithShot) return true;
            if (detourFound)
            {
                plan = detour;
                return true;
            }
            if (float.IsNegativeInfinity(bestFallback)) return false;
            plan = fallback;
            return true;
        }

        static int CompareMoves(MoveCandidate a, MoveCandidate b)
        {
            // 已存在的正常撤位不被临时查重挤出预算。
            int ordinary = a.RepeatOnly.CompareTo(b.RepeatOnly);
            if (ordinary != 0) return ordinary;
            int priority = b.Priority.CompareTo(a.Priority);
            if (priority != 0) return priority;
            int actor = a.Situation.CompareTo(b.Situation);
            if (actor != 0) return actor;
            int x = a.Landing.x.CompareTo(b.Landing.x);
            return x != 0 ? x : a.Landing.z.CompareTo(b.Landing.z);
        }

        static float RepositionCost(float flight)
        {
            // 起跳后必须等同一个棋子落稳，并等正常空闲门槛再规划武器；无免费连招。
            float settleDelay = (BattleFlowRules.InactivityThreshold + 1) * LevelGeometry.FrameSeconds;
            return 2.8f + (flight + settleDelay) * 2.5f;
        }

        float CombatValue(in Shot shot, in BattleAiTacticalTerrain.Exposure danger, in BattleAiActor actor)
        {
            // 若这发正好把主要威胁向缺地处推开，可抵掉部分留边成本；没有把估值兑现成必死。
            float suppress = shot.Target == danger.ThreatIndex ? .45f * shot.RingOut : 0f;
            return shot.Attack - ExpectedLossAtEdge * danger.Value * (1f - suppress) *
                BattleAiCombatPreference.RiskWeight(actor, _objective);
        }

        bool TryChooseSupply(IReadOnlyList<BattleAiActor> actors, IReadOnlyList<Vector3> enemies,
            BattlePhysicsWorld world, int? lockedCrewId, BattleAiPlan? reachableSupply, float rivalValue,
            out BattleAiPlan plan)
        {
            plan = default;
            if (lockedCrewId.HasValue || !reachableSupply.HasValue || reachableSupply.Value.Kind != BattleAiActionKind.Jump)
                return false;
            var supply = reachableSupply.Value;
            for (int i = 0; i < actors.Count; i++)
            {
                BattleAiActor actor = actors[i];
                if (actor.CrewId != supply.CrewId || !actor.CanJump || !actor.CanShoot || actor.Inventory == null)
                    continue;
                // 用箱子的真实同一棋路线，但只看抵达处的虚实与敌距，不看未来奖品。
                var here = BattleAiTacticalTerrain.At(world, actor.Center, actor.HalfExtents, enemies);
                var there = BattleAiTacticalTerrain.At(world, supply.LandingCenter, actor.HalfExtents, enemies);
                float score = BattleAiCombatPreference.SupplyValue(actor, _objective, here.Value, there.Value,
                    TargetRange(supply.LandingCenter, enemies, out _));
                if (score <= rivalValue + MoveAdvantage)
                    return false;
                plan = supply;
                return true;
            }
            return false;
        }

        static bool AvailableField(in BattleAiActor actor, in BattleAiFieldOption field) =>
            field.CrewId == actor.CrewId && field.Score > 0f &&
            !float.IsInfinity(field.Score) && BattleAiFieldOption.IsSupported(field.Weapon) &&
            actor.Inventory.Contains(field.Weapon);

        static bool Eligible(in BattleAiActor actor, int? lockedCrewId,
            IReadOnlyList<BattleAiFieldOption> fieldOptions)
        {
            if (!actor.CanShoot || actor.Inventory == null || (lockedCrewId.HasValue && actor.CrewId != lockedCrewId.Value))
                return false;
            for (int i = 0; i < actor.Inventory.Count; i++)
                if (actor.Inventory.TryGetWeaponAt(i, out var id) && BattleAiRules.CanPlanThrow(id))
                    return true;
            if (fieldOptions != null)
                for (int i = 0; i < fieldOptions.Count; i++)
                    if (AvailableField(actor, fieldOptions[i])) return true;
            return false;
        }

        void LookUpAllies(IReadOnlyList<BattleAiActor> actors, int self)
        {
            _otherAllies.Clear();
            for (int i = 0; i < actors.Count; i++)
                if (actors[i].CrewId != self) _otherAllies.Add(actors[i].Pivot);
        }

        Shot BestShot(in BattleAiActor actor, Vector3 pivot, IReadOnlyList<Vector3> enemies,
            BattlePhysicsWorld world, ref int budget, ref int stepBudget)
        {
            Shot best = default;
            _checkedWeapons.Clear();
            for (int i = 0; i < actor.Inventory.Count && budget > 0 && stepBudget > 0; i++)
            {
                if (!actor.Inventory.TryGetWeaponAt(i, out var id) || !BattleAiRules.CanPlanThrow(id)
                    || !_checkedWeapons.Add(id))
                    continue;
                WeaponStats stats = WeaponCatalog.Get(id);
                if (!BattleAiRules.TryPlanThrow(pivot, actor.CrewId, enemies, _otherAllies, world, stats,
                        _targetInfo != null ? _weights : null, ref budget, ref stepBudget,
                        out var velocity, out var quality, out var impact, out var target))
                    continue;

                ProjectileTriggerRules.ResolveExplosionParams(stats, out _, out float damage);
                float ring = BattleAiTacticalTerrain.RingOutOpportunity(world, impact, enemies[target], quality);
                float score = _targetInfo != null
                    ? BattleAiCombatPreference.ShotValue(_targetInfo[target], _objective,
                        quality * damage, ring, id == WeaponId.PiecesOfEight
                            ? actor.Inventory.CoinPackCount : actor.Inventory.CountUses(id))
                    : quality * damage + 13f * ring;
                if (score > best.Attack)
                    best = new Shot(id, velocity, score, target, ring, quality * damage, impact);
            }
            return best;
        }

        void GatherLandings(in BattleAiActor actor, Vector3 nearest, IReadOnlyList<Vector3> enemies,
            BattlePhysicsWorld world, in BattleAiTacticalTerrain.Exposure danger)
        {
            _candidates.Clear();
            Vector3 heading = nearest - actor.Center;
            heading.y = 0f;
            heading = heading.sqrMagnitude > .001f ? heading.normalized : Vector3.forward;
            bool lookingForRetreat = danger.ThreatIndex >= 0 &&
                danger.Value * BattleAiCombatPreference.RiskWeight(actor, _objective) >= DangerThreshold;

            for (int i = 0; i < Spokes.Length; i++)
            {
                float angle = Spokes[i] * Mathf.Deg2Rad;
                float c = Mathf.Cos(angle), s = Mathf.Sin(angle);
                Vector3 dir = new Vector3(heading.x * c - heading.z * s, 0f, heading.x * s + heading.z * c);
                for (int j = 0; j < Rings.Length; j++)
                {
                    Vector3 sample = actor.Center + dir * (JumpRules.MaxHorizontalDistance * Rings[j]);
                    if (!TryJumpSurface(world, sample.x, sample.z, actor.Center.y, out float height)) continue;
                    sample.y = height + actor.HalfExtents.y;
                    float range = TargetRange(sample, enemies, out _);
                    if (range < 1.4f) continue;
                    float lift = Mathf.Clamp(sample.y - actor.Center.y, -2f, 2f);
                    float priority = -range + .4f * lift - Rings[j] * .35f;
                    if (lookingForRetreat)
                    {
                        // 对危险位先让内撤候选进跳跃预算，而不全被离敌更近的样点占满。
                        float hazard = BattleAiTacticalTerrain.CoarseLandingRisk(
                            world, sample, actor.HalfExtents, enemies[danger.ThreatIndex]);
                        priority = -.28f * range + .2f * lift - Rings[j] * 1.25f - 9f * hazard;
                    }
                    _candidates.Add(new LandingCandidate(sample, priority));
                }
            }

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
            out Vector3 velocity, out Vector3 center, out float flight)
        {
            center = default;
            flight = 0f;
            velocity = PointAimRules.SelectJump(world, actor.Center, target - Vector3.up * actor.HalfExtents.y,
                actor.HalfExtents, actor.CrewId, _jumpSamples, out bool clamped);
            if (clamped ||
                !JumpRules.PredictLanding(world, actor.Center, velocity, actor.HalfExtents, actor.CrewId,
                    _jumpSamples, out _, out var hit, out flight, out bool blocked)
                || blocked || hit.Kind != BallisticHitKind.Floor || flight > MaxRepositionFlight
                || Mathf.Abs(hit.Point.y - target.y) > MaxSupportHeightDifference
                || BattleAiTacticalTerrain.HorizontalDistanceSquared(hit.Point, target) > MaxLandingError * MaxLandingError)
                return false;

            // 四角读落地层本身；头顶另有平台不干扰这次站面核验。
            float dx = actor.HalfExtents.x + .18f, dz = actor.HalfExtents.z + .18f;
            for (int x = -1; x <= 1; x += 2)
            for (int z = -1; z <= 1; z += 2)
                if (!TryTerrainHeight(world, hit.Point.x + x * dx, hit.Point.z + z * dz,
                        hit.SurfacePoint.y + MaxSupportHeightDifference, out float y)
                    || Mathf.Abs(y - hit.SurfacePoint.y) > MaxSupportHeightDifference)
                    return false;
            center = hit.Point;
            return true;
        }

        // 叠层先保留原有廊下/下台承接，不用上方屋檐覆盖；空列再向高层找。
        static bool TryJumpSurface(BattlePhysicsWorld world, float x, float z, float centerY, out float height) =>
            TryTerrainHeight(world, x, z, centerY + 2.8f, out height) ||
            TryTerrainHeight(world, x, z, centerY + JumpRules.MaxRise, out height);

        static bool TryTerrainHeight(BattlePhysicsWorld world, float x, float z, float fromY, out float height)
        {
            height = 0f;
            if (world.TerrainCollision == null || CrewPhysicsRules.IsOutOfBounds(
                    new Vector3(x, fromY, z), world.WorldWidth, world.WorldDepth, world.WaterWorldY))
                return false;
            return world.TerrainCollision.SampleTopY(x, z, fromY, out height) &&
                   height > world.WaterWorldY + .08f;
        }

        static float TargetRange(Vector3 point, IReadOnlyList<Vector3> enemies, out Vector3 nearest)
        {
            nearest = default;
            float best = float.PositiveInfinity;
            for (int i = 0; i < enemies.Count; i++)
            {
                float distance = BattleAiTacticalTerrain.HorizontalDistanceSquared(point, enemies[i]);
                if (distance >= best) continue;
                best = distance;
                nearest = enemies[i];
            }
            return Mathf.Sqrt(best);
        }
    }
}
