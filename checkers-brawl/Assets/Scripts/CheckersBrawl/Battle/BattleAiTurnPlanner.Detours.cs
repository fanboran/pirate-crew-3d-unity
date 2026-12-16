using System.Collections.Generic;
using UnityEngine;

namespace CheckersBrawl.Battle
{
    public sealed partial class BattleAiTurnPlanner
    {
        // 收支分开：试射仍计入原有全局预算；绕行最多三段，每回合实际仍只起跳一次。
        const int DetourDepthLimit = 3;
        const int DetourBeamWidth = 4;
        public const int DetourLandingProbeLimit = 108;
        const int DetourActors = 2;
        const float DetourMinAdvance = 3.6f;
        const float DetourNodeSpacing = 1.8f;
        // 方位分区保留至少一条横向/后向的完整起跳，不让朝敌人的四个半径吃光整个采样预算。
        static readonly float[] DetourAngles = { 0f, 60f, -60f, 120f, -120f, 180f, 30f, -30f, 90f, -90f, 150f, -150f };
        static readonly float[] DetourRings = { .94f, .68f, .43f, .23f };
        // Start by leaning around the same cover. If the firing slit is still blocked,
        // spend two existing slots looking for a genuinely new angle across a nearby deck,
        // not on almost identical points at the same edge. Bearings rotate with the target.
        const float CoverDeepStep = JumpRules.MaxHorizontalDistance * .875f;
        static readonly (float Angle, float Distance)[] CoverSamples =
        {
            (180f, 2.25f), (180f, 2f), (173f, 2.25f),
            (173f, CoverDeepStep), (-173f, CoverDeepStep),
            (-173f, 2.25f), (173f, 2f), (-173f, 2f),
            (105f, 2.25f), (-105f, 2.25f), (105f, 2f), (-105f, 2f),
            (53f, 2.25f), (-53f, 2.25f), (0f, 2.25f), (0f, 2f),
        };
        const int CoverLandingLimit = 16;
        const int CoverShotChecks = 5;

        readonly List<int> _detourActors = new List<int>(8);
        readonly List<DetourNode> _detourFront = new List<DetourNode>(48);
        readonly List<DetourNode> _detourNext = new List<DetourNode>(48);
        readonly List<Vector3> _detourVisited = new List<Vector3>(48);
        readonly Dictionary<int, Vector3> _lastDetourDeparture = new Dictionary<int, Vector3>(8);
        BattlePhysicsWorld _detourWorld;
        public int LastDetourLandingProbes { get; private set; }

        readonly struct DetourNode
        {
            public readonly Vector3 Center, FirstLanding, FirstVelocity;
            public readonly float FirstRange, Range, Exposure, Priority;

            public DetourNode(Vector3 center, Vector3 firstLanding, Vector3 firstVelocity, float firstRange,
                float range, float exposure, float priority)
            {
                Center = center;
                FirstLanding = firstLanding;
                FirstVelocity = firstVelocity;
                FirstRange = firstRange;
                Range = range;
                Exposure = exposure;
                Priority = priority;
            }
        }

        void ResetDetourCounters(BattlePhysicsWorld world)
        {
            LastDetourLandingProbes = 0;
            if (ReferenceEquals(world, _detourWorld)) return;
            _detourWorld = world;
            _lastDetourDeparture.Clear();
        }

        // 只在执行层发起本回合正常跳跃后记录；试算或未能出手不能修改下一回合。
        internal void RecordExecutedDetour(int crewId, Vector3 origin) => _lastDetourDeparture[crewId] = origin;

        bool ReturnsToDetourOrigin(int crewId, Vector3 point) =>
            _lastDetourDeparture.TryGetValue(crewId, out var origin) && SameDetourArea(origin, point);

        static bool SameDetourArea(Vector3 a, Vector3 b) => Mathf.Abs(a.y - b.y) < .8f &&
            BattleAiTacticalTerrain.HorizontalDistanceSquared(a, b) < DetourNodeSpacing * DetourNodeSpacing;

        void RankDetourActors(IReadOnlyList<Vector3> enemies)
        {
            _detourActors.Clear();
            for (int i = 0; i < _situations.Count; i++)
                if (_situations[i].Actor.CanJump) _detourActors.Add(i);
            _detourActors.Sort((a, b) =>
            {
                float rankA = DetourActorPriority(_situations[a], enemies);
                float rankB = DetourActorPriority(_situations[b], enemies);
                int diff = rankA.CompareTo(rankB);
                return diff != 0 ? diff : a.CompareTo(b);
            });
        }

        // Masses of terrain can block both shots and the straight approach. Look for an
        // actual firing lane from a short change of footing, including away from the foe.
        // A safe jump alone is not evidence: do not move unless the same pawn can shoot.
        bool TryFindCoverStep(IReadOnlyList<BattleAiActor> actors, IReadOnlyList<Vector3> enemies,
            BattlePhysicsWorld world, ref int remaining, ref int remainingSteps, out BattleAiPlan plan)
        {
            plan = default;
            RankDetourActors(enemies);
            int checkedShots = 0;
            for (int i = 0; i < Mathf.Min(DetourActors, _detourActors.Count); i++)
            {
                var current = _situations[_detourActors[i]];
                var actor = current.Actor;
                TargetRange(actor.Center, enemies, out var nearest);
                Vector3 forward = nearest - actor.Center;
                forward.y = 0f;
                forward = forward.sqrMagnitude > .001f ? forward.normalized : Vector3.forward;
                LookUpAllies(actors, actor.CrewId);

                // Divide both quotas between actors and keep most of the ordinary detour
                // budget for a genuine relay if a short change of angle doesn't work.
                int landingEnd = CoverLandingLimit * (i + 1) / Mathf.Min(DetourActors, _detourActors.Count);
                int shotEnd = CoverShotChecks * (i + 1) / Mathf.Min(DetourActors, _detourActors.Count);
                foreach (var sample in CoverSamples)
                {
                    if (LastDetourLandingProbes >= landingEnd || checkedShots >= shotEnd ||
                        remaining <= 8 || remainingSteps <= 220) break;
                    float a = sample.Angle * Mathf.Deg2Rad;
                    float c = Mathf.Cos(a), s = Mathf.Sin(a);
                    Vector3 target = actor.Center +
                        new Vector3(forward.x * c - forward.z * s, 0f, forward.x * s + forward.z * c) * sample.Distance;
                    if (!TryTerrainHeight(world, target.x, target.z, actor.Center.y + 2.8f, out float y)) continue;
                    target.y = y + actor.HalfExtents.y;
                    LastDetourLandingProbes++;
                    if (!TrySafeLanding(world, actor, target, out var velocity, out var landing, out float flight) ||
                        BattleAiTacticalTerrain.HorizontalDistanceSquared(actor.Center, landing) < 1.6f * 1.6f ||
                        ReturnsToDetourOrigin(actor.CrewId, landing) || TargetRange(landing, enemies, out _) < 2f)
                        continue;
                    var danger = BattleAiTacticalTerrain.At(world, landing, actor.HalfExtents, enemies);
                    bool crown = actor.HasCrown && _objective.ProtectCrown;
                    if (danger.Value > (crown ? .24f : .43f) ||
                        danger.Value > current.Exposure.Value + (crown ? .035f : .16f))
                        continue;

                    checkedShots++;
                    int shotBudget = Mathf.Min(12, remaining - 8), stepBudget = Mathf.Min(250, remainingSteps - 220);
                    int left = shotBudget, leftSteps = stepBudget;
                    Shot shot = BestShot(actor, landing + (actor.Pivot - actor.Center), enemies, world, ref left, ref leftSteps);
                    remaining -= shotBudget - left;
                    remainingSteps -= stepBudget - leftSteps;
                    if (!shot.CanFire || CombatValue(shot, danger, actor) <= RepositionCost(flight))
                        continue;

                    plan = new BattleAiPlan(BattleAiActionKind.Jump, actor.CrewId, default, velocity, landing,
                        isDetour: true);
                    return true; // enough to resume the fight; don't optimize every bolt around the same rock
                }
            }
            return false;
        }

        bool TryFindDetour(IReadOnlyList<BattleAiActor> actors, IReadOnlyList<Vector3> enemies, BattlePhysicsWorld world,
            ref int remainingTrajectories, ref int remainingSteps, out BattleAiPlan plan)
        {
            plan = default;
            RankDetourActors(enemies);

            float best = float.NegativeInfinity;
            int actorCount = Mathf.Min(_detourActors.Count, DetourActors);
            for (int i = 0; i < actorCount; i++)
            {
                var situation = _situations[_detourActors[i]];
                int probeEnd = DetourLandingProbeLimit * (i + 1) / actorCount;
                SearchDetour(situation, actors, enemies, world, probeEnd, ref remainingTrajectories,
                    ref remainingSteps, ref best, ref plan);
            }
            return !float.IsNegativeInfinity(best);
        }

        float DetourActorPriority(in ActorSituation a, IReadOnlyList<Vector3> enemies) =>
            TargetRange(a.Actor.Center, enemies, out _) + a.Exposure.Value * 10f +
            (a.Actor.HasCrown && _objective.ProtectCrown ? 12f : 0f);

        void SearchDetour(in ActorSituation situation, IReadOnlyList<BattleAiActor> actors,
            IReadOnlyList<Vector3> enemies, BattlePhysicsWorld world, int probeEnd, ref int remaining, ref int remainingSteps,
            ref float bestValue, ref BattleAiPlan plan)
        {
            var actor = situation.Actor;
            float rootRange = TargetRange(actor.Center, enemies, out _);
            float exposureLimit = actor.HasCrown && _objective.ProtectCrown ? .27f : .54f;
            _detourVisited.Clear();
            _detourFront.Clear();
            _detourVisited.Add(actor.Center);
            _detourFront.Add(new DetourNode(actor.Center, default, default, rootRange, rootRange,
                situation.Exposure.Value, 0f));
            LookUpAllies(actors, actor.CrewId);
            int rootProbe = LastDetourLandingProbes;
            for (int depth = 1; depth <= DetourDepthLimit && _detourFront.Count > 0; depth++)
            {
                int depthEnd = rootProbe + (probeEnd - rootProbe) * depth / DetourDepthLimit;
                _detourNext.Clear();
                int width = Mathf.Min(DetourBeamWidth, _detourFront.Count);
                for (int n = 0; n < width && LastDetourLandingProbes < depthEnd; n++)
                {
                    int nodeEnd = LastDetourLandingProbes + (depthEnd - LastDetourLandingProbes) / (width - n);
                    ExpandDetour(actor, _detourFront[n], depth, enemies, world, exposureLimit, nodeEnd);
                }
                _detourNext.Sort(CompareDetourNodes);
                for (int n = 0; n < Mathf.Min(DetourBeamWidth, _detourNext.Count); n++)
                {
                    var node = _detourNext[n];
                    float gain = rootRange - node.Range;
                    // 绕行不是「能跳就跳」：要有验证过的炮位，或有第二个真实落脚把棋子带进更近的区域。
                    bool genuineProgress = depth >= 2 && gain >= DetourMinAdvance &&
                        node.FirstRange - node.Range >= DetourMinAdvance;
                    float value = genuineProgress ? gain - depth * 2f - 9f * node.Exposure : float.NegativeInfinity;
                    if (n < 2 && remaining > 0 && remainingSteps > 0 && node.Range < 34f)
                    {
                        int tries = Mathf.Min(6, remaining), steps = Mathf.Min(200, remainingSteps);
                        int triesLeft = tries, stepsLeft = steps;
                        Shot shot = BestShot(actor, node.Center + (actor.Pivot - actor.Center), enemies, world,
                            ref triesLeft, ref stepsLeft);
                        remaining -= tries - triesLeft;
                        remainingSteps -= steps - stepsLeft;
                        if (shot.CanFire)
                        {
                            // 有实际炮位的路线优先，短路线优先；预测只用于选第一跳。
                            value = Mathf.Max(value, 30f + shot.Attack - depth * 6f - 9f * node.Exposure);
                        }
                    }
                    if (value <= bestValue) continue;
                    bestValue = value;
                    plan = new BattleAiPlan(BattleAiActionKind.Jump, actor.CrewId, default, node.FirstVelocity,
                        node.FirstLanding, isDetour: true);
                }

                _detourFront.Clear();
                _detourFront.AddRange(_detourNext);
            }
        }

        void ExpandDetour(in BattleAiActor actor, in DetourNode parent, int depth, IReadOnlyList<Vector3> enemies,
            BattlePhysicsWorld world, float exposureLimit, int nodeEnd)
        {
            TargetRange(parent.Center, enemies, out var nearest);
            Vector3 forward = nearest - parent.Center;
            forward.y = 0f;
            forward = forward.sqrMagnitude > .001f ? forward.normalized : Vector3.forward;
            var walker = new BattleAiActor(actor.CrewId, parent.Center + (actor.Pivot - actor.Center), parent.Center,
                actor.HalfExtents, actor.Inventory, actor.CanJump, actor.CanShoot, actor.HasCrown);
            for (int spoke = 0; spoke < DetourAngles.Length && LastDetourLandingProbes < nodeEnd; spoke++)
            {
                float angle = DetourAngles[spoke] * Mathf.Deg2Rad;
                float sin = Mathf.Sin(angle), cos = Mathf.Cos(angle);
                var heading = new Vector3(forward.x * cos - forward.z * sin, 0f, forward.x * sin + forward.z * cos);
                for (int r = 0; r < DetourRings.Length && LastDetourLandingProbes < nodeEnd; r++)
                {
                    Vector3 sample = parent.Center + heading * (JumpRules.MaxHorizontalDistance * DetourRings[r]);
                    if (!TryTerrainHeight(world, sample.x, sample.z, parent.Center.y + 2.8f, out float y)) continue;
                    sample.y = y + actor.HalfExtents.y;
                    if (AlreadyVisited(sample) || (depth == 1 && ReturnsToDetourOrigin(actor.CrewId, sample))) continue;
                    LastDetourLandingProbes++;
                    if (!TrySafeLanding(world, walker, sample, out var velocity, out var landing, out float flight) ||
                        AlreadyVisited(landing) || (depth == 1 && ReturnsToDetourOrigin(actor.CrewId, landing)))
                        continue;
                    float range = TargetRange(landing, enemies, out _);
                    if (range < 1.4f) continue;
                    float exposure = BattleAiTacticalTerrain.At(world, landing, actor.HalfExtents, enemies).Value;
                    if (exposure > exposureLimit && exposure > parent.Exposure + .12f) continue;
                    _detourVisited.Add(landing);
                    _detourNext.Add(new DetourNode(landing, depth == 1 ? landing : parent.FirstLanding,
                        depth == 1 ? velocity : parent.FirstVelocity, depth == 1 ? range : parent.FirstRange,
                        range, exposure, -range - 10f * exposure - flight + .3f * landing.y));
                    break; // 每个方位只留下一个落点，让余量优先覆盖不同方向。
                }
            }
        }

        bool AlreadyVisited(Vector3 point)
        {
            for (int i = 0; i < _detourVisited.Count; i++)
                if (SameDetourArea(_detourVisited[i], point)) return true;
            return false;
        }

        static int CompareDetourNodes(DetourNode a, DetourNode b)
        {
            int priority = b.Priority.CompareTo(a.Priority);
            if (priority != 0) return priority;
            int x = a.Center.x.CompareTo(b.Center.x);
            return x != 0 ? x : a.Center.z.CompareTo(b.Center.z);
        }
    }
}
