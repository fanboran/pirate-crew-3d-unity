using UnityEngine;

namespace CheckersBrawl.Battle
{
    /// <summary>飘伞铃是纯棋盘曲线：过弧顶开纸伞，跟定向低风滑翔；提前收伞或期限到后回普通下坠。</summary>
    public static class ParasolGlideRules
    {
        public const float GlideWindow = 2.15f;
        public const float GlideGravityScale = .19f;
        public const float MaxSinkSpeed = 2.65f;
        public const float WindStrength = 2.1f;

        public struct State
        {
            public Vector3 Carry, Wind;
            public float Age;
            public bool Open, Spent;
        }

        public static State Begin(Vector3 launch, int stage)
        {
            Vector3 forward = new Vector3(launch.x, 0f, launch.z);
            if (forward.sqrMagnitude < .01f) forward = Vector3.forward;
            Vector3 drift = Vector3.Cross(Vector3.up, forward.normalized);
            if ((stage & 1) == 0) drift = -drift;
            return new State
            {
                Carry = Vector3.ClampMagnitude(forward * .25f, 6.1f),
                Wind = drift * WindStrength
            };
        }

        public static float PrepareStep(ref State state, ref Vector3 velocity, float nominalGravity, float dt, bool close)
        {
            if (state.Spent || dt <= 0f) return nominalGravity;
            if (!state.Open)
            {
                if (velocity.y > 0f) return nominalGravity;
                state.Open = true;
            }
            if (close || state.Age >= GlideWindow)
            {
                state.Open = false;
                state.Spent = true;
                velocity.y = Mathf.Min(-2.0f, velocity.y);
                return nominalGravity;
            }

            state.Age += dt;
            Vector3 flat = new Vector3(velocity.x, 0f, velocity.z);
            Vector3 glide = Vector3.Lerp(flat, state.Carry + state.Wind, Mathf.Clamp01(dt * 7f));
            velocity.x = glide.x;
            velocity.z = glide.z;
            velocity.y = Mathf.Max(velocity.y, -MaxSinkSpeed);
            return nominalGravity * GlideGravityScale;
        }

        public static bool PredictLanding(BattlePhysicsWorld world, Vector3 origin, Vector3 velocity, Vector3 half,
            int level, float nominalGravity, float friction, float bounce, int ignoreCrewId, Vector3[] samples,
            out int count, out BallisticHit hit, out float seconds, out bool blocked)
        {
            count = 0;
            seconds = 0f;
            blocked = false;
            hit = BallisticHit.None;
            if (world == null || samples == null) return false;
            var state = Begin(velocity, level);
            Vector3 p = origin;
            int limit = Mathf.Min(samples.Length, StandardThrowRules.PreviewMaxSteps);
            while (count < limit)
            {
                float dt = LevelGeometry.FrameSeconds;
                float gravity = PrepareStep(ref state, ref velocity, nominalGravity, dt, close: false);
                bool contact = world.SimulateStep(ref p, ref velocity, half, gravity, dt, ignoreCrewId,
                    stopOnContact: true, friction, bounce, out hit);
                samples[count++] = p;
                seconds = count * dt;
                if (!contact) continue;
                blocked = hit.Kind == BallisticHitKind.Wall || hit.Kind == BallisticHitKind.Ceiling
                    || hit.Kind == BallisticHitKind.Obstacle;
                return true;
            }
            return false;
        }
    }
}
