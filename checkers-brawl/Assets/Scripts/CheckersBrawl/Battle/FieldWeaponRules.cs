using System;
using CheckersBrawl.Data;
using UnityEngine;

namespace CheckersBrawl.Battle
{
    /// <summary>冻结一次场地瞄准的空间与停止边界；预览、判定和战场 AI 共用。</summary>
    public readonly struct FieldWeaponPlan
    {
        readonly float[] _laneStops;
        public readonly WeaponId Weapon;
        public readonly Vector3 Origin, Direction;
        public readonly float Length, HalfWidth, Floor, Crest;

        internal FieldWeaponPlan(WeaponId weapon, Vector3 origin, Vector3 direction,
            float length, float halfWidth, float floor, float crest, float[] laneStops = null)
        {
            Weapon = weapon;
            Origin = origin;
            Direction = direction;
            Length = length;
            HalfWidth = halfWidth;
            Floor = floor;
            Crest = crest;
            _laneStops = laneStops;
        }

        public Vector3 Side => Vector3.Cross(Vector3.up, Direction);
        public int LaneCount => _laneStops?.Length ?? 0;
        public float LaneSide(int lane) => Mathf.Lerp(-HalfWidth, HalfWidth, lane / (float)(LaneCount - 1));
        public float LaneStop(int lane) => _laneStops[lane];

        public float StopAt(float side)
        {
            if (LaneCount < 2) return 0f;
            float t = Mathf.Clamp01((side + HalfWidth) / (2f * HalfWidth)) * (LaneCount - 1);
            int i = Mathf.Min(LaneCount - 2, Mathf.FloorToInt(t));
            return Mathf.Lerp(_laneStops[i], _laneStops[i + 1], t - i);
        }
    }

    public static class FieldWeaponRules
    {
        public const float AnchorRange = 17f;
        public const float AnchorRadius = 1.32f;
        public const float AnchorDropHeight = 9.6f;
        public const float AnchorMarkSeconds = .34f;
        public const float AnchorFallSeconds = .60f;
        public const float AnchorRecoverSeconds = .37f;
        public const float AnchorDamage = 60f;

        public const float WaveRange = 18f;
        public const float WaveHalfWidth = 2.55f;
        public const float WaveTraceSeconds = .30f;
        public const float WaveTravelSpeed = 11f;
        public const float WaveLingerSeconds = .18f;
        public const float WaveDamage = 22f;
        public const float WavePush = 7.4f;

        const int WaveLanes = 11;
        const float MinimumWaveLength = 5f;

        public static bool Handles(WeaponId id) => id == WeaponId.Anchor || id == WeaponId.TidalWave
            || id == WeaponId.VoodooDoll || id == WeaponId.Seagull;

        public static bool TryBuild(BattlePhysicsWorld world, WeaponId id, Vector3 owner, Vector3 pointer,
            out FieldWeaponPlan plan)
        {
            plan = default;
            if (world?.TerrainCollision == null || (id != WeaponId.Anchor && id != WeaponId.TidalWave) ||
                !Finite(owner) || !Finite(pointer) ||
                pointer.x < 0f || pointer.z < 0f || pointer.x > world.WorldWidth || pointer.z > world.WorldDepth)
                return false;

            Vector3 flat = pointer - owner;
            flat.y = 0f;
            float distance = flat.magnitude;
            if (id == WeaponId.Anchor)
            {
                if (distance > AnchorRange) return false;
                float dropY = world.SampleSurfaceY(pointer.x, pointer.z, out bool wet, out bool absent);
                if (wet || absent) return false;
                // An anchor descends from above, not through the edge of a slightly higher adjacent roof.
                Vector3 top = new Vector3(pointer.x, dropY + AnchorDropHeight + 1.2f, pointer.z);
                Vector3 bottom = new Vector3(pointer.x, dropY, pointer.z);
                Vector3 half = new Vector3(.49f, .10f, .49f);
                if (world.TerrainCollision.BoxCast(top, bottom, half, out var contact))
                    dropY = Mathf.Max(dropY, contact.Point.y - half.y);

                plan = new FieldWeaponPlan(id, new Vector3(pointer.x, dropY, pointer.z), Vector3.forward,
                    0f, AnchorRadius, dropY, dropY + AnchorDropHeight);
                return true;
            }

            if (distance < 1.6f || distance > WaveRange) return false;
            Vector3 direction = flat / distance;
            // The caster chooses a low lane by the clicked surface, within an arena-wide tide band.
            // Higher balconies do not increase the tide past this cap.
            float surface = world.SampleSurfaceY(pointer.x, pointer.z, out bool water, out bool vacancy);
            float waterY = world.WaterWorldY;
            float crest = Mathf.Clamp((vacancy || water ? waterY : surface) + .95f, waterY + 3.15f, waterY + 6.55f);
            Vector3 start = new Vector3(owner.x, waterY, owner.z) + direction * 1.35f;
            float length = Mathf.Clamp(distance + 2.25f - 1.35f, MinimumWaveLength, WaveRange);
            Vector3 side = Vector3.Cross(Vector3.up, direction);
            var laneStops = new float[WaveLanes];
            float longest = 0f;
            for (int lane = 0; lane < WaveLanes; lane++)
            {
                float offset = Mathf.Lerp(-WaveHalfWidth, WaveHalfWidth, lane / (float)(WaveLanes - 1));
                laneStops[lane] = WaveStop(world, start + side * offset, direction, length, crest);
                longest = Mathf.Max(longest, laneStops[lane]);
            }

            if (longest < 1.5f) return false;
            plan = new FieldWeaponPlan(id, start, direction, longest, WaveHalfWidth, waterY, crest, laneStops);
            return true;
        }

        static float WaveStop(BattlePhysicsWorld world, Vector3 start, Vector3 direction, float length, float crest)
        {
            // A real blocking cliff at crest height occludes only the lanes it intersects.
            var probe = new Vector3(start.x, crest - .12f, start.z);
            if (world.TerrainCollision.Raycast(probe, direction, length + .5f, out var hit))
                length = Mathf.Clamp(Vector3.Dot(hit.Point - probe, direction) - .11f, 0f, length);
            // Do not draw or affect anything past the actual arena rectangle.
            float x = direction.x > .001f ? (world.WorldWidth - start.x) / direction.x
                : direction.x < -.001f ? -start.x / direction.x : float.PositiveInfinity;
            float z = direction.z > .001f ? (world.WorldDepth - start.z) / direction.z
                : direction.z < -.001f ? -start.z / direction.z : float.PositiveInfinity;
            return Mathf.Max(0f, Mathf.Min(length, Mathf.Min(x, z)));
        }

        public static bool IntersectsAnchor(in FieldWeaponPlan plan, float lower, float upper,
            Vector3 center, Vector3 half)
        {
            if (plan.Weapon != WeaponId.Anchor || center.y + half.y < lower || center.y - half.y > upper)
                return false;
            float dx = Mathf.Max(0f, Mathf.Abs(center.x - plan.Origin.x) - half.x);
            float dz = Mathf.Max(0f, Mathf.Abs(center.z - plan.Origin.z) - half.z);
            return dx * dx + dz * dz <= plan.HalfWidth * plan.HalfWidth;
        }

        public static bool IntersectsWave(in FieldWeaponPlan plan, float previousFront, float front,
            Vector3 center, Vector3 half)
        {
            if (plan.Weapon != WeaponId.TidalWave || center.y - half.y > plan.Crest ||
                center.y + half.y < plan.Floor) return false;
            Vector3 relative = center - plan.Origin;
            float along = Vector3.Dot(relative, plan.Direction);
            float cross = Vector3.Dot(relative, plan.Side);
            float span = Mathf.Abs(plan.Direction.x) * half.x + Mathf.Abs(plan.Direction.z) * half.z;
            float sideSpan = Mathf.Abs(plan.Side.x) * half.x + Mathf.Abs(plan.Side.z) * half.z;
            if (Mathf.Abs(cross) > plan.HalfWidth + sideSpan || along + span < previousFront) return false;
            float stop = plan.StopAt(cross);
            return stop > .001f && along - span <= Mathf.Min(front, stop) && along + span >= 0f;
        }

        public static float AnchorBottomAt(in FieldWeaponPlan plan, float elapsed)
        {
            float t = Mathf.Clamp01((elapsed - AnchorMarkSeconds) / AnchorFallSeconds);
            return t >= 1f ? plan.Floor : Mathf.Lerp(plan.Crest, plan.Floor, t * t);
        }

        public static float WaveFrontAt(in FieldWeaponPlan plan, float elapsed) =>
            Mathf.Clamp((elapsed - WaveTraceSeconds) * WaveTravelSpeed, 0f, plan.Length);

        static bool Finite(Vector3 p) =>
            !(float.IsNaN(p.x) || float.IsInfinity(p.x) || float.IsNaN(p.y) || float.IsInfinity(p.y)
              || float.IsNaN(p.z) || float.IsInfinity(p.z));
    }
}
