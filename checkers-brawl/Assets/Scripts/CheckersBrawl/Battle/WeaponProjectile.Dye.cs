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
            _dyeSplitAxis = BoardFieldRules.DyeSplitAxis(_velocity);
            _boardItemView = BoardFieldItemView.Attach(transform, "DyeFlask", _halfExtents);
        }

        bool HandleDyeBottleStep(bool hitNow, in BallisticHit hit)
        {
            if (++_fieldFlightTicks > 250) { VanishFromMiss(BallisticHitKind.None, _position); return true; }
            if (!hitNow) return true;
            bool supported = BoardFieldRules.TryDyeContact(_battle, hit, out var direct, out var surface);
            int struck = direct != null ? direct.CrewId : -1;
            Vector3? paintPoint = null;
            if (supported && BoardDyeTrail.TrySpawn(_battle, surface, _dyeSplitAxis, struck, out var floor))
                paintPoint = floor;

            int damage = 0;
            if (direct != null)
            {
                int before = direct.Health;
                direct.SubtractHealth(BoardFieldRules.DyeContactDamage);
                damage = before - direct.Health;
                CountDirectContact(struck, damage, false);
            }
            // 必须先确认真实落色和直伤，再结束本次 token；持续染料日后的伤害不追记到瓶上。
            Vanish(paintPoint.HasValue ? ThrowEndKind.Paint : ThrowEndKind.NoPaint);
            PublishDyeImpact(hit.Kind, hit.SurfacePoint, struck, damage, paintPoint);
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
