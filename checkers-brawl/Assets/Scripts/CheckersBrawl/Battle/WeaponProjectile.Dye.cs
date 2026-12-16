using CheckersBrawl.Core;
using CheckersBrawl.Data;
using UnityEngine;

namespace CheckersBrawl.Battle
{
    public sealed partial class WeaponProjectile
    {
        Vector3 _dyeSplitAxis;

        void InitializeDyeBottle()
        {
            Vector3 flat = new Vector3(_velocity.x, 0f, _velocity.z);
            _dyeSplitAxis = flat.sqrMagnitude > .01f ? Vector3.Cross(Vector3.up, flat).normalized : Vector3.right;
            _boardItemView = BoardFieldItemView.Attach(transform, "DyeFlask", _halfExtents);
        }

        bool HandleDyeBottleStep(bool hitNow, in BallisticHit hit)
        {
            if (++_fieldFlightTicks > 250) { VanishFromMiss(BallisticHitKind.None, _position); return true; }
            if (!hitNow) return true;
            Vanish();

            CrewBase direct = null;
            if (hit.Kind == BallisticHitKind.Obstacle && hit.ObstacleId >= 0 && _battle != null)
                foreach (var pawn in _battle.AllCrews)
                    if (pawn != null && pawn.Alive && pawn.CrewId == hit.ObstacleId) { direct = pawn; break; }

            int damage = 0;
            Vector3? paintPoint = null;
            if (direct != null)
            {
                // Start on the directly-hit pawn's actual shelf, not on the elevated projectile contact.
                Vector3 feet = direct.PhysicsCenter - Vector3.up * direct.WorldHalfExtents.y;
                if (BoardDyeTrail.TrySpawn(_battle, feet, _dyeSplitAxis, direct.CrewId, out var floor))
                    paintPoint = floor;
                int before = direct.Health;
                direct.SubtractHealth(BoardFieldRules.DyeContactDamage);
                damage = before - direct.Health;
            }
            else if (hit.Kind == BallisticHitKind.Floor &&
                BoardDyeTrail.TrySpawn(_battle, hit.SurfacePoint, _dyeSplitAxis, -1, out var floor))
                paintPoint = floor;

            PublishDyeImpact(hit.Kind, hit.SurfacePoint, direct != null ? direct.CrewId : -1, damage, paintPoint);
            return true;
        }

        void VanishFromMiss(BallisticHitKind kind, Vector3 position)
        {
            Vanish(kind == BallisticHitKind.Water ? ThrowEndKind.Water :
                kind == BallisticHitKind.OutOfBounds ? ThrowEndKind.Outside : ThrowEndKind.Other);
            if (_stats.Id == WeaponId.RumBottle) PublishDyeImpact(kind, position, -1, 0, null);
        }

        static void PublishDyeImpact(BallisticHitKind kind, Vector3 position, int crewId, int damage, Vector3? paintPoint)
        {
            EventBus.Publish(BattleEvents.DyeBottleImpact,
                new DyeBottleImpactPayload(kind, position, crewId, damage, paintPoint));
        }
    }
}
