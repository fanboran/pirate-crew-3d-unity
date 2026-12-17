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
        // 舱体与触地冲击是两圈。按棋盘米数固定，不随镜头缩放改变玩法。
        public const float AnchorHullRadius = 2.72f;
        public const float AnchorRadius = 8.5f;
        public const float AnchorDropHeight = 9.6f;
        public const float AnchorMarkSeconds = .34f;
        public const float AnchorFallSeconds = .72f;
        public const float AnchorRecoverSeconds = .51f;
        public const float AnchorDamage = 60f;
        public const float AnchorImpactHeight = 2.10f;

        // 水面是相对海拔零点。上限覆盖正式战场最高可站台面，保留脚底浮动余量。
        public const float WaveMinRise = .2f;
        public const float WaveMaxRise = 11f;
        public const float WaveFootClearance = .15f;
        public const float WaveTraceSeconds = .43f;
        public const float WaveLingerSeconds = .24f;
        public const float WavePulseSeconds = .14f;
        public const float WaveWindowSeconds = .54f;
        public const float WavePulseDamage = 6f;
        public const float WavePreviewDamage = 24f;
        public const float WavePush = 3.5f;
        const int WaveLanes = 23;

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

            if (id == WeaponId.Anchor)
            {
                float dropY = world.SampleSurfaceY(pointer.x, pointer.z, out bool wet, out bool absent);
                if (wet || absent) return false;
                // An anchor descends from above, not through the edge of a slightly higher adjacent roof.
                Vector3 top = new Vector3(pointer.x, dropY + AnchorDropHeight + 1.2f, pointer.z);
                Vector3 bottom = new Vector3(pointer.x, dropY, pointer.z);
                Vector3 half = new Vector3(1.22f, .11f, 1.22f);
                if (world.TerrainCollision.BoxCast(top, bottom, half, out var contact))
                    dropY = Mathf.Max(dropY, contact.Point.y - half.y);

                plan = new FieldWeaponPlan(id, new Vector3(pointer.x, dropY, pointer.z), Vector3.forward,
                    0f, AnchorRadius, dropY, dropY + AnchorDropHeight);
                return true;
            }

            // Pick the nearest outside edge in normalized board space. The wave starts there and
            // runs through the entire board, not from the owner to the cursor.
            if (world.WorldWidth <= 1f || world.WorldDepth <= 1f) return false;
            float nx = pointer.x / world.WorldWidth - .5f, nz = pointer.z / world.WorldDepth - .5f;
            bool alongX = Mathf.Abs(nx) >= Mathf.Abs(nz);
            Vector3 direction = alongX ? Vector3.right * (nx <= 0f ? 1f : -1f)
                : Vector3.forward * (nz <= 0f ? 1f : -1f);
            float span = alongX ? world.WorldWidth : world.WorldDepth;
            float width = alongX ? world.WorldDepth : world.WorldWidth;
            float waterY = world.WaterWorldY;
            const float outside = .35f;
            Vector3 start = new Vector3(world.WorldWidth * .5f, waterY, world.WorldDepth * .5f)
                - direction * (span * .5f + outside);
            float crest = ClampWaveCrest(world, pointer.y);
            float length = span + outside * 2f;
            var laneStops = new float[WaveLanes];
            for (int lane = 0; lane < WaveLanes; lane++) laneStops[lane] = length;
            plan = new FieldWeaponPlan(id, start, direction, length, width * .5f, waterY, crest, laneStops);
            return true;
        }

        public static float ClampWaveCrest(BattlePhysicsWorld world, float y) =>
            Mathf.Clamp(y, world.WaterWorldY + WaveMinRise, world.WaterWorldY + WaveMaxRise);

        public static float WavePointerHeight(BattlePhysicsWorld world, float pointY, int vertical,
            float seconds, ref float trim)
        {
            float surface = ClampWaveCrest(world, pointY + WaveFootClearance);
            float crest = ClampWaveCrest(world, surface + trim + vertical * 2.5f * seconds);
            // 到顶或到底后，反向微调立即生效。
            trim = crest - surface;
            return crest;
        }

        public static float WaveSpeed(in FieldWeaponPlan plan) => Mathf.Max(8f, plan.Length / 5.1f);
        public static float WaveTail(in FieldWeaponPlan plan) => WaveSpeed(plan) * WaveWindowSeconds;

        public static Vector3 WaveEdgeChoice(BattlePhysicsWorld world, int side)
        {
            float y = world.WaterWorldY + Mathf.Clamp(Mathf.Min(world.WorldWidth, world.WorldDepth) * .09f, 3.2f, 6.75f);
            return side switch
            {
                0 => new Vector3(.05f, y, world.WorldDepth * .5f),
                1 => new Vector3(world.WorldWidth - .05f, y, world.WorldDepth * .5f),
                2 => new Vector3(world.WorldWidth * .5f, y, .05f),
                _ => new Vector3(world.WorldWidth * .5f, y, world.WorldDepth - .05f)
            };
        }

        /// <summary>On touchdown, affect everyone in the same low volume, including caster and allies.</summary>
        public static bool IntersectsAnchor(in FieldWeaponPlan plan, Vector3 center, Vector3 half)
        {
            if (plan.Weapon != WeaponId.Anchor || center.y < plan.Floor - .06f ||
                center.y > plan.Floor + AnchorImpactHeight + .14f)
                return false;
            float dx = center.x - plan.Origin.x;
            float dz = center.z - plan.Origin.z;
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
            return along - span <= front && along + span >= 0f && along - span <= plan.Length;
        }

        public static float AnchorBottomAt(in FieldWeaponPlan plan, float elapsed)
        {
            float t = Mathf.Clamp01((elapsed - AnchorMarkSeconds) / AnchorFallSeconds);
            return t >= 1f ? plan.Floor : Mathf.Lerp(plan.Crest, plan.Floor, t * t);
        }

        public static float WaveFrontAt(in FieldWeaponPlan plan, float elapsed) =>
            Mathf.Clamp((elapsed - WaveTraceSeconds) * WaveSpeed(plan), 0f, plan.Length + WaveTail(plan));

        static bool Finite(Vector3 p) =>
            !(float.IsNaN(p.x) || float.IsInfinity(p.x) || float.IsNaN(p.y) || float.IsInfinity(p.y)
              || float.IsNaN(p.z) || float.IsInfinity(p.z));
    }
}
