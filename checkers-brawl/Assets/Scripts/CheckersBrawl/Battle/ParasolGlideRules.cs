using UnityEngine;

namespace CheckersBrawl.Battle
{
    public enum ParasolGestureAction { None, Tap, Fan }

    /// <summary>发射使用的左键不算第二次按下；放开长按时绝不隐式收伞。</summary>
    public struct ParasolFanGesture
    {
        public const float HoldThreshold = .15f;
        bool _pressed, _held;
        float _seconds;

        public ParasolGestureAction Step(bool pressed, bool held, bool released, bool blocked, float unscaledDt)
        {
            if (blocked) { this = default; return ParasolGestureAction.None; }
            if (pressed)
            {
                _pressed = true;
                _held = false;
                _seconds = 0f;
            }
            if (!_pressed) return ParasolGestureAction.None;
            if (released || !held)
            {
                bool tap = released && !_held;
                this = default;
                return tap ? ParasolGestureAction.Tap : ParasolGestureAction.None;
            }
            if (!pressed) _seconds += Mathf.Max(0f, unscaledDt);
            _held |= _seconds >= HoldThreshold;
            return _held ? ParasolGestureAction.Fan : ParasolGestureAction.None;
        }
    }

    /// <summary>飘伞铃：过弧顶开纸伞，低风滑翔。按住从光标一侧吹，短点或期限到后收伞。</summary>
    public static class ParasolGlideRules
    {
        public const float GlideWindow = 2.15f;
        public const float GlideGravityScale = .19f;
        public const float MaxSinkSpeed = 2.65f;
        public const float WindStrength = 2.1f;
        public const float FanGlideSpeed = 4.2f;

        public static Vector3 DirectionAwayFromPointer(Vector3 canopy, Vector3 pointerAtCanopyHeight)
        {
            Vector3 delta = canopy - pointerAtCanopyHeight;
            delta.y = 0f;
            float length = delta.magnitude;
            return length <= .15f ? Vector3.zero : delta / length * Mathf.Clamp01((length - .15f) / .65f);
        }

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

        public static float PrepareStep(ref State state, ref Vector3 velocity, float nominalGravity, float dt, bool close,
            Vector3 fan = default)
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
            fan.y = 0f;
            Vector3 steering = Vector3.ClampMagnitude(fan, 1f) * FanGlideSpeed;
            Vector3 glide = Vector3.Lerp(flat, state.Carry + state.Wind + steering, Mathf.Clamp01(dt * 7f));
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
