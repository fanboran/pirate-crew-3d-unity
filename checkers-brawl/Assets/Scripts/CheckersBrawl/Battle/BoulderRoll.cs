using System;
using System.Collections.Generic;
using UnityEngine;

namespace CheckersBrawl.Battle
{
    /// <summary>同标准初速和真实碰撞几何的碾压体。无引信、半径伤害或爆炸回调。</summary>
    public sealed class BoulderRoll
    {
        public enum Outcome { Moving, Settled, Lost }
        internal const float MaxSeconds = 5.6f;
        const float GroundDrag = 6.3f;
        const float WallRestitution = .26f;
        const float SettleSpeed = .64f;
        const float MinPushSpeed = .9f;
        readonly HashSet<int> _struck = new HashSet<int>();
        readonly int _ownerId;
        float _age;
        int _quietFloorSteps;
        bool _landed;

        public BoulderRoll(int ownerId) => _ownerId = ownerId;

        /// <summary>
        /// 在准星首触前一帧接续真实滚动；仅读当前盘面，首枚被推动的棋子后不再预测。
        /// 可复用，但绝不改写发射中的巨石、棋子或世界。
        /// </summary>
        public sealed class Forecast
        {
            BoulderRoll _rock;
            readonly Vector3[] _centers = new Vector3[StandardThrowRules.PreviewMaxSteps];
            public int Count { get; private set; }
            public Vector3 this[int index] => _centers[index];
            public bool StruckPawn => Count > 0 && _rock._struck.Count > 0;

            public void Predict(BattlePhysicsWorld world, Vector3 beforeContact, Vector3 launchVelocity,
                Vector3 half, float gravityY, int ownerId, int freeSteps)
            {
                Count = 0;
                if (world == null || freeSteps < 0 || freeSteps >= _centers.Length) return;
                if (_rock == null || _rock._ownerId != ownerId) _rock = new BoulderRoll(ownerId);
                _rock._struck.Clear();
                _rock._age = 0f;
                _rock._quietFloorSteps = 0;
                _rock._landed = false;
                const float dt = LevelGeometry.FrameSeconds;
                // 与逐帧积分保持相同的浮点顺序，不重复扫描整段空中碰撞。
                Vector3 velocity = launchVelocity;
                for (int i = 0; i < freeSteps; i++)
                {
                    velocity.y += gravityY * dt;
                    _rock._age += dt;
                }
                Vector3 p = beforeContact;
                while (_rock._age < MaxSeconds && Count < _centers.Length)
                {
                    Outcome result = _rock.Step(world, ref p, ref velocity, half, gravityY, dt);
                    if (!_rock._landed || result == Outcome.Lost) break;
                    _centers[Count++] = p;
                    if (StruckPawn || result != Outcome.Moving) break;
                }
            }

            public void Clear() => Count = 0;
        }

        public Outcome Step(BattlePhysicsWorld world, ref Vector3 position, ref Vector3 velocity,
            Vector3 halfExtents, float gravityY, float dt, Action<int, Vector3, float> strike = null)
        {
            if (dt <= 0f) return Outcome.Moving;
            _age += dt;
            if (world == null)
            {
                velocity.y += gravityY * dt;
                position += velocity * dt;
                return _age < MaxSeconds ? Outcome.Moving : Outcome.Lost;
            }

            // The normal projectile/preview integrator advances to the first contact.
            // Only the response and unspent fraction of that same physics tick are specialized.
            bool hasHit = world.SimulateStep(ref position, ref velocity, halfExtents, gravityY, dt, _ownerId,
                stopOnContact: true, friction: 0f, bounce: 0f, out BallisticHit hit);
            float remaining = dt;
            bool touchedFloor = false;
            for (int sub = 0; hasHit && sub < 4 && remaining > .00005f; sub++)
            {
                position = hit.Point;
                if (hit.Kind == BallisticHitKind.Water || hit.Kind == BallisticHitKind.OutOfBounds)
                {
                    velocity = Vector3.zero;
                    return Outcome.Lost;
                }

                position += hit.Normal * BattlePhysicsWorld.SurfaceSkinOffset;
                remaining *= 1f - Mathf.Clamp01(hit.TimeFraction);
                float inward = -Vector3.Dot(velocity, hit.Normal);
                if (hit.Kind == BallisticHitKind.Floor)
                {
                    if (inward > 0f)
                        velocity += hit.Normal * inward;
                    if (!_landed)
                    {
                        velocity *= .76f;
                        _landed = true;
                    }
                    if (!touchedFloor)
                        velocity = Vector3.MoveTowards(velocity, Vector3.zero, GroundDrag * dt);
                    touchedFloor = true;
                }
                else if (hit.Kind == BallisticHitKind.Obstacle && hit.ObstacleId >= 0)
                {
                    Vector3 flat = new Vector3(velocity.x, 0f, velocity.z);
                    float speed = flat.magnitude;
                    if (inward > .05f && speed >= MinPushSpeed && _struck.Add(hit.ObstacleId))
                    {
                        Vector3 away = new Vector3(-hit.Normal.x, 0f, -hit.Normal.z);
                        Vector3 direction = (flat.normalized * .72f + away * .28f).normalized;
                        float pushSpeed = Mathf.Clamp(speed * .76f, 1.25f, 10.5f);
                        float damage = Mathf.Clamp(speed / LevelGeometry.FlashSpeedScale * 1.5f, 1f, 36f);
                        strike?.Invoke(hit.ObstacleId, direction * pushSpeed + Vector3.up * .70f, damage);
                        velocity.x *= .48f;
                        velocity.z *= .48f;
                    }
                    else
                    {
                        // Already-hit units remain solid; no per-frame health/impulse loop.
                        // When a pawn is penned against a wall this lets the stone come to rest.
                        velocity.x *= .72f;
                        velocity.z *= .72f;
                    }
                    if (hit.Normal.y > .5f && velocity.y < 0f) velocity.y = 0f;
                    // Pawn started moving this tick, but the world's sweep uses its current snapshot.
                    // Do not consume the remainder through the pawn; next fixed tick sees its new position.
                    break;
                }
                else if (inward > 0f)
                {
                    velocity += hit.Normal * (inward * (1f + WallRestitution));
                    velocity *= .70f;
                }

                if (remaining <= .00005f) break;
                Vector3 next = position + velocity * remaining;
                hasHit = world.SweepStep(position, next, halfExtents, _ownerId, out hit);
                if (!hasHit) position = next;
            }

            if (position.y <= world.WaterWorldY)
            {
                velocity = Vector3.zero;
                return Outcome.Lost;
            }
            if (touchedFloor && velocity.sqrMagnitude < SettleSpeed * SettleSpeed)
                _quietFloorSteps++;
            else
                _quietFloorSteps = 0;

            if (_quietFloorSteps < 3 && _age < MaxSeconds) return Outcome.Moving;
            velocity = Vector3.zero;
            return touchedFloor ? Outcome.Settled : Outcome.Lost;
        }
    }
}
