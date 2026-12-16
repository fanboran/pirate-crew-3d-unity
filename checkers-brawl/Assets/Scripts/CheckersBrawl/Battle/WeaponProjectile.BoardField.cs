using CheckersBrawl.Core;
using CheckersBrawl.Data;
using UnityEngine;

namespace CheckersBrawl.Battle
{
    public sealed partial class WeaponProjectile
    {
        Vector3 _glowSeat;
        bool _glowSeated;
        int _fieldFlightTicks;
        BoardFieldItemView _boardItemView;

        public bool IsGlowResting => _stats.Id == WeaponId.Mine && _glowSeated && !_fuseArmed && !_detonated;
        public bool IsGlowWarning => _stats.Id == WeaponId.Mine && _glowSeated && _fuseArmed && !_detonated;

        void InitializeBoardField()
        {
            _glowSeated = false;
            _fieldFlightTicks = 0;
            if (_stats.Id == WeaponId.ParachuteBomb) { InitializeParasolChime(); return; }
            if (_stats.Id == WeaponId.RumBottle) { InitializeDyeBottle(); return; }
            if (_stats.Id != WeaponId.Mine) return;
            _boardItemView = BoardFieldItemView.Attach(transform, "GlowSprite", _halfExtents);
        }

        bool HandleBoardFieldStep(bool hitNow, in BallisticHit hit)
        {
            if (_stats.Id == WeaponId.RumBottle) return HandleDyeBottleStep(hitNow, hit);
            if (_stats.Id != WeaponId.Mine) return false;
            if (_battle == null) { Vanish(); return true; }

            if (!_glowSeated)
            {
                if (++_fieldFlightTicks > 250) { Vanish(); return true; }
                Vector3 foot = hitNow && hit.Kind == BallisticHitKind.Floor ? hit.SurfacePoint
                    : _position - Vector3.up * _halfExtents.y;
                float seatTolerance = hitNow && hit.Kind == BallisticHitKind.Floor ? .20f : .075f;
                if (_velocity.sqrMagnitude > .16f
                    || !BoardFieldRules.TryFloorNear(_battle.PhysicsWorld, foot, seatTolerance, out _glowSeat))
                {
                    if (_placed) { _placed = false; _inFlight = true; }
                    return true;
                }
                _glowSeated = _placed = true;
                _inFlight = false;
                _velocity = Vector3.zero;
                _position = _glowSeat + Vector3.up * (_halfExtents.y + .005f);
                transform.position = _position;
                if (body != null) body.MovePosition(_position);
            }
            if (!BoardFieldRules.TryFloorNear(_battle?.PhysicsWorld, _glowSeat, .24f, out _))
            {
                _glowSeated = _placed = _fuseArmed = false;
                _inFlight = true;
                _ignoreProximityFrames = ProjectileTriggerRules.ProximityIgnoreFrames;
                if (_boardItemView != null) _boardItemView.Glow(false, 0f, _glowSeat);
                return true;
            }

            float radius = ProjectileTriggerRules.ProximityRadiusUnits;
            bool anyoneMoving = false;
            foreach (var crew in _battle.AllCrews)
            {
                if (crew == null || !crew.Alive || !crew.IsMoving()) continue;
                Vector3 feet = crew.PhysicsCenter - Vector3.up * crew.WorldHalfExtents.y;
                if (!BoardFieldRules.SameShelfNearby(feet, _glowSeat, radius)) continue;
                anyoneMoving = true;
                break;
            }
            ProjectileTriggerRules.StepProximityFuse(
                ref _fuseArmed, ref _fuseFramesRemaining, ref _ignoreProximityFrames, anyoneMoving);
            float charge = 1f - _fuseFramesRemaining / (float)ProjectileTriggerRules.ProximityFuseFrames;
            if (_boardItemView != null) _boardItemView.Glow(_fuseArmed, charge, _glowSeat);
            if (!_fuseArmed || _fuseFramesRemaining > 0) return true;

            BoardGlowPulseView.Spawn(_battle.transform, _glowSeat, radius);
            foreach (var crew in _battle.AllCrews)
            {
                if (crew == null || !crew.Alive) continue;
                Vector3 feet = crew.PhysicsCenter - Vector3.up * crew.WorldHalfExtents.y;
                var motion = BoardFieldRules.GlowWaveDelta(feet, _glowSeat, radius, crew.CrewId);
                if (motion.sqrMagnitude > 0f) crew.ApplyImpulseDelta(motion, reportPushOnly: true);
            }
            EventBus.Publish(BattleEvents.ProjectileDetonated, new ProjectileDetonatedPayload(_stats.Id, _glowSeat));
            Vanish();
            return true;
        }
    }
}
