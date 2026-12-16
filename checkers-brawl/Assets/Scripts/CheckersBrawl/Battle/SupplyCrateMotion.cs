using System.Collections.Generic;
using CheckersBrawl.Combat;
using UnityEngine;

namespace CheckersBrawl.Battle
{
    /// <summary>供应箱的 25 Hz 物理。箱不属于地形、固定武器或跳跃落点的预测障碍。</summary>
    public sealed class SupplyCrateMotion
    {
        const float Skin = .003f;
        const float TieTime = .00002f;
        const float MaxSpeed = 21f;
        const int MaxContacts = 8;

        /// <summary>棋子本物理步真实起止中心；修正从活动端点开始，不重积分棋子动作。</summary>
        public struct PawnStep
        {
            public readonly int Id;
            public readonly Vector3 From;
            public readonly Vector3 To;
            public readonly Vector3 Half;
            public Vector3 Resolved;
            public Vector3 VelocityDelta;

            public PawnStep(int id, Vector3 from, Vector3 to, Vector3 half)
            {
                Id = id;
                From = from;
                To = Resolved = to;
                Half = half;
                VelocityDelta = Vector3.zero;
            }
        }

        public readonly struct Result
        {
            /// <summary>本步最先发生的有效实体接触，-1 表示无接触。</summary>
            public readonly int FirstCrewId;
            public readonly bool Exited;

            public Result(int firstCrewId, bool exited)
            {
                FirstCrewId = firstCrewId;
                Exited = exited;
            }
        }

        readonly List<Vector3> _contactNormals = new List<Vector3>(8);

        public Vector3 Position { get; private set; }
        public Vector3 Velocity { get; private set; }
        public Vector3 HalfExtents { get; }
        public bool IsSettled { get; private set; }
        public bool Exited { get; private set; }

        public SupplyCrateMotion(Vector3 position, Vector3 halfExtents)
        {
            Position = position;
            HalfExtents = halfExtents;
        }

        /// <summary>按实体包络与爆心的最短距离计算冲量；爆炸只动箱，不发接触通知或产出奖励。</summary>
        public void ApplyExplosion(Vector3 origin, float radius, float maxDamage)
        {
            if (Exited || radius <= 0f || maxDamage <= 0f)
                return;
            Vector3 delta = origin - Position;
            Vector3 gap = delta - new Vector3(
                Mathf.Clamp(delta.x, -HalfExtents.x, HalfExtents.x),
                Mathf.Clamp(delta.y, -HalfExtents.y, HalfExtents.y),
                Mathf.Clamp(delta.z, -HalfExtents.z, HalfExtents.z));
            float distance = gap.magnitude;
            if (distance >= radius)
                return;
            float power = Mathf.Min(15f, 1.5f + maxDamage * .19f) * (1f - distance / radius);
            Vector3 away = Position - origin;
            if (away.sqrMagnitude < .0001f)
                away = Vector3.up;
            Velocity = Vector3.ClampMagnitude(Velocity + away.normalized * power + Vector3.up * (.28f * power), MaxSpeed);
            IsSettled = false;
        }

        public Result Step(BattlePhysicsWorld world, float dt, IList<PawnStep> pawns)
        {
            if (Exited || world == null || dt <= 0f)
                return new Result(-1, Exited);

            _contactNormals.Clear();
            for (int i = 0; i < pawns.Count; i++)
                _contactNormals.Add(Vector3.zero);

            Vector3 center = Position;
            Vector3 velocity = Velocity;
            velocity.y += StandardThrowRules.LaunchGravityY * dt;
            float clock = 0f;
            int first = -1;

            for (int pass = 0; pass < MaxContacts && clock < .99999f; pass++)
            {
                float leftover = 1f - clock;
                Vector3 to = center + velocity * (dt * leftover);
                bool blocked = SweepWorld(world, center, to, HalfExtents, out var surface);
                float blockTime = blocked ? surface.TimeFraction : 2f;
                float exitTime = ExitFraction(center, to, world);

                float crewTime = 2f;
                int crewIndex = -1;
                Vector3 normal = Vector3.zero;
                for (int i = 0; i < pawns.Count; i++)
                {
                    if (_contactNormals[i] != Vector3.zero)
                        continue;
                    PawnStep pawn = pawns[i];
                    Vector3 pawnAtClock = Vector3.LerpUnclamped(pawn.From, pawn.To, clock);
                    if (!SweepBoxes(center, to, HalfExtents, pawnAtClock, pawn.To, pawn.Half,
                            out float candidate, out Vector3 axis))
                        continue;
                    if (!IsEarlier(candidate, pawn.Id, crewTime, crewIndex < 0 ? -1 : pawns[crewIndex].Id))
                        continue;
                    crewTime = candidate;
                    crewIndex = i;
                    normal = axis;
                }

                // 与实体同一时刻出界优先确认实体接触；早于接触的出界则不授予一个不存在的碰撞。
                if (crewIndex >= 0 && crewTime <= exitTime + TieTime && crewTime <= blockTime + TieTime)
                {
                    PawnStep pawn = pawns[crewIndex];
                    center = Vector3.LerpUnclamped(center, to, crewTime);
                    clock += leftover * crewTime;
                    Vector3 pawnAtHit = Vector3.LerpUnclamped(pawn.From, pawn.To, clock);
                    if (first < 0)
                        first = pawn.Id;
                    _contactNormals[crewIndex] = normal;

                    float closing = Mathf.Max(0f, Vector3.Dot((pawn.To - pawn.From) / dt - velocity, normal));
                    float push = Mathf.Min(13f, closing * .82f);
                    float lift = Mathf.Abs(normal.y) < .5f && closing > 2f
                        ? Mathf.Min(3.4f, (closing - 2f) * .27f) : 0f;
                    velocity = Vector3.ClampMagnitude(velocity + normal * push + Vector3.up * lift, MaxSpeed);
                    if (Vector3.Dot(velocity - (pawn.To - pawn.From) / dt, normal) < 0f)
                        velocity = Vector3.ClampMagnitude(velocity + normal * (.18f * closing), MaxSpeed);
                    pawn.VelocityDelta -= normal * Mathf.Min(3.6f, closing * .23f);
                    pawns[crewIndex] = pawn;

                    // 解决本就贴在一起的数值接触，移不动时留给末端分离，不准把箱推进墙。
                    float gap = Separation(center, HalfExtents, pawnAtHit, pawn.Half, normal);
                    if (gap > 0f)
                        center = MoveAgainstTerrain(world, center, center + normal * gap, HalfExtents);
                    continue;
                }

                if (exitTime <= blockTime && exitTime <= 1f)
                {
                    Position = Vector3.LerpUnclamped(center, to, exitTime);
                    return FinishExit(first);
                }

                if (!blocked)
                {
                    center = to;
                    break;
                }

                center = surface.Point + surface.Normal * Skin;
                float into = Vector3.Dot(velocity, surface.Normal);
                if (into < 0f)
                {
                    float rebound = surface.Normal.y >= .5f ? .18f : .24f;
                    velocity -= surface.Normal * ((1f + rebound) * into);
                    if (surface.Normal.y >= .5f)
                    {
                        velocity.x *= .82f;
                        velocity.z *= .82f;
                        if (Mathf.Abs(velocity.y) < .50f)
                            velocity.y = 0f;
                    }
                }
                // 连续碰撞仍要走过这一步的时间，不因 t=0 的贴面数值停止推进。
                clock += leftover * Mathf.Max(.001f, surface.TimeFraction);
            }

            // 快棋子这一帧可能已经跑到箱另一边。优先把箱让开；箱被墙卡住才截掉棋子的入射分量。
            ResolveEndSeparation(world, ref center, pawns);
            Position = center;
            if (ExitFraction(center, center, world) <= 1f)
                return FinishExit(first);

            Velocity = velocity.sqrMagnitude < .0025f ? Vector3.zero : velocity;
            IsSettled = Velocity.sqrMagnitude < .015f &&
                TerrainBoxCast(world, center + Vector3.up * .01f,
                    center - Vector3.up * .035f, HalfExtents, out var support) && support.Normal.y >= .5f;
            return new Result(first, false);
        }

        Result FinishExit(int first)
        {
            Exited = true;
            IsSettled = false;
            Velocity = Vector3.zero;
            return new Result(first, true);
        }

        void ResolveEndSeparation(BattlePhysicsWorld world, ref Vector3 center, IList<PawnStep> pawns)
        {
            for (int pass = 0; pass < 2; pass++)
            for (int i = 0; i < pawns.Count; i++)
            {
                PawnStep pawn = pawns[i];
                Vector3 normal = _contactNormals[i];
                if (normal == Vector3.zero)
                {
                    if (!OverlapNormal(center - pawn.Resolved, HalfExtents + pawn.Half, out normal))
                        continue;
                }
                else if (!SharesContactPlane(center - pawn.Resolved, HalfExtents + pawn.Half, normal))
                {
                    continue; // 切向已经绕开，不按原接触面把人拉回。
                }

                float gap = Separation(center, HalfExtents, pawn.Resolved, pawn.Half, normal);
                if (gap <= 0f)
                    continue;
                Vector3 target = center + normal * gap;
                // 箱体不能为了离开一个棋子穿进另一棋子、地形或常驻掩体。
                float free = 1f;
                if (SweepWorld(world, center, target, HalfExtents, out var wall))
                    free = Mathf.Clamp01(wall.TimeFraction - Skin / gap);
                for (int j = 0; j < pawns.Count; j++)
                {
                    if (j == i) continue;
                    PawnStep other = pawns[j];
                    if (SweepBoxes(center, target, HalfExtents, other.Resolved, other.Resolved, other.Half,
                            out float time, out _))
                        free = Mathf.Min(free, Mathf.Clamp01(time - Skin / gap));
                }

                center = Vector3.LerpUnclamped(center, target, free);
                gap = Separation(center, HalfExtents, pawn.Resolved, pawn.Half, normal);
                if (gap <= Skin * .1f)
                    continue;
                Vector3 adjusted = MovePawnAgainstWorld(world, pawn, pawn.Resolved - normal * gap);
                if (Separation(center, HalfExtents, adjusted, pawn.Half, normal) > .01f &&
                    SharesContactPlane(center - adjusted, HalfExtents + pawn.Half, normal))
                {
                    // 刚好夹在墙与箱之间，回到本步已知起点，不去推到墙背面。
                    if (Separation(center, HalfExtents, pawn.From, pawn.Half, normal) <= Skin)
                        adjusted = pawn.From;
                }
                pawn.Resolved = adjusted;
                pawns[i] = pawn;
            }
        }

        static Vector3 MovePawnAgainstWorld(BattlePhysicsWorld world, in PawnStep pawn, Vector3 target)
        {
            Vector3 from = pawn.Resolved;
            Vector3 delta = target - from;
            // 用地形与场内常驻物；不把水面算作墙，也不从已经纠正后的透明箱上获得站面。
            if (SweepWorld(world, from, target, pawn.Half, out BallisticHit hit))
                return from + delta * Mathf.Clamp01(hit.TimeFraction - Skin / Mathf.Max(Skin, delta.magnitude));
            return target;
        }

        static Vector3 MoveAgainstTerrain(BattlePhysicsWorld world, Vector3 from, Vector3 target, Vector3 half)
        {
            Vector3 delta = target - from;
            if (SweepWorld(world, from, target, half, out BallisticHit hit))
                return from + delta * Mathf.Clamp01(hit.TimeFraction - Skin / Mathf.Max(Skin, delta.magnitude));
            return target;
        }

        static bool TerrainBoxCast(BattlePhysicsWorld world, Vector3 from, Vector3 to, Vector3 half, out BallisticHit hit)
        {
            var terrain = world.TerrainCollision;
            if (terrain != null)
                return terrain.BoxCast(from, to, half, out hit);
            hit = BallisticHit.None;
            return false;
        }

        static bool SweepWorld(BattlePhysicsWorld world, Vector3 from, Vector3 to, Vector3 half, out BallisticHit hit)
        {
            bool found = TerrainBoxCast(world, from, to, half, out hit);
            // PhysX 对相切/初始接触可返回零距离及反向法线；不要把沿地面/边缘滑动当成撞墙。
            if (found && Vector3.Dot(to - from, hit.Normal) >= -.00001f)
            {
                hit = BallisticHit.None;
                found = false;
            }
            var objects = world.Obstacles;
            for (int i = 0; i < objects.Count; i++)
            {
                var other = objects[i];
                if (other.IsCrew) continue;
                Vector3 middle = (other.Min + other.Max) * .5f;
                if (SweepBoxes(from, to, half, middle, middle, (other.Max - other.Min) * .5f,
                        out float time, out Vector3 norm) && (!found || time < hit.TimeFraction))
                {
                    Vector3 point = Vector3.LerpUnclamped(from, to, time);
                    hit = new BallisticHit(BallisticHitKind.Obstacle, time, point, point, norm);
                    found = true;
                }
            }
            return found;
        }

        float ExitFraction(Vector3 from, Vector3 to, BattlePhysicsWorld world)
        {
            float margin = CrewPhysicsRules.DefaultOutOfBoundsMargin;
            float exit = ExitAxis(from.y, to.y, world.WaterWorldY - HalfExtents.y, float.PositiveInfinity);
            if (world.WorldWidth > 0f && world.WorldDepth > 0f)
            {
                exit = Mathf.Min(exit, ExitAxis(from.x, to.x, -margin, world.WorldWidth + margin));
                exit = Mathf.Min(exit, ExitAxis(from.z, to.z, -margin, world.WorldDepth + margin));
            }
            return exit;
        }

        static float ExitAxis(float from, float to, float lo, float hi)
        {
            if (from < lo || from > hi) return 0f;
            if (to < lo) return (lo - from) / (to - from);
            if (to > hi) return (hi - from) / (to - from);
            return 2f;
        }

        static bool IsEarlier(float time, int id, float candidate, int candidateId)
            => time < candidate - TieTime || (Mathf.Abs(time - candidate) <= TieTime && id < candidateId);

        static float Separation(Vector3 center, Vector3 half, Vector3 pawn, Vector3 pawnHalf, Vector3 axis)
        {
            Vector3 total = half + pawnHalf;
            return Mathf.Abs(Vector3.Dot(total, axis)) + Skin - Vector3.Dot(center - pawn, axis);
        }

        static bool SharesContactPlane(Vector3 relative, Vector3 extent, Vector3 axis)
        {
            for (int i = 0; i < 3; i++)
                if (Mathf.Abs(axis[i]) < .5f && Mathf.Abs(relative[i]) >= extent[i] - Skin * .2f)
                    return false;
            return true;
        }

        public static bool OverlapNormal(Vector3 relative, Vector3 extent, out Vector3 normal)
        {
            normal = Vector3.zero;
            float depth = float.PositiveInfinity;
            for (int i = 0; i < 3; i++)
            {
                float penetration = extent[i] - Mathf.Abs(relative[i]);
                if (penetration <= 0f) return false;
                if (penetration < depth)
                {
                    depth = penetration;
                    normal = Axis(i, relative[i] < 0f ? -1f : 1f);
                }
            }
            return true;
        }

        /// <summary>相对运动 Minkowski 扫掠：两实体一起走，也不能在两个物理采样之间互相穿过去。</summary>
        public static bool SweepBoxes(Vector3 from, Vector3 to, Vector3 half,
            Vector3 pawnFrom, Vector3 pawnTo, Vector3 pawnHalf, out float time, out Vector3 normal)
        {
            Vector3 begin = from - pawnFrom;
            Vector3 delta = (to - from) - (pawnTo - pawnFrom);
            Vector3 extent = half + pawnHalf;
            if (OverlapNormal(begin, extent, out normal))
            {
                time = 0f;
                return Vector3.Dot(delta, normal) < -.00001f;
            }

            float enter = -1f, leave = 1f;
            normal = Vector3.zero;
            for (int i = 0; i < 3; i++)
            {
                float e = extent[i];
                if (Mathf.Abs(delta[i]) < .000001f)
                {
                    if (Mathf.Abs(begin[i]) > e) { time = 0f; return false; }
                    continue;
                }
                float near = (-e - begin[i]) / delta[i];
                float far = (e - begin[i]) / delta[i];
                if (near > far) (near, far) = (far, near);
                if (near > enter)
                {
                    enter = near;
                    normal = Axis(i, delta[i] > 0f ? -1f : 1f);
                }
                leave = Mathf.Min(leave, far);
                if (enter > leave) { time = 0f; return false; }
            }
            time = enter;
            return time >= 0f && time <= 1f && leave >= 0f && normal != Vector3.zero;
        }

        static Vector3 Axis(int i, float sign)
            => i == 0 ? new Vector3(sign, 0f, 0f)
                : i == 1 ? new Vector3(0f, sign, 0f) : new Vector3(0f, 0f, sign);
    }
}
