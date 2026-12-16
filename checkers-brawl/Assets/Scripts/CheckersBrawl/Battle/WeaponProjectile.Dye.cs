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
            if (++_fieldFlightTicks > 250) { Vanish(); return true; }
            if (!hitNow) return true; // 未触地，继续走真实通用弹道。
            if (hit.Kind == BallisticHitKind.Floor &&
                BoardFieldRules.TryFloorNear(_battle?.PhysicsWorld, hit.SurfacePoint, .24f, out Vector3 floor))
                BoardDyeTrail.Spawn(_battle, floor, _dyeSplitAxis);
            // 墙或侧面接触只收掉瓶子，不会从空中制造伪地板，亦不走普通大半径爆炸。
            EventBus.Publish(BattleEvents.ProjectileDetonated, new ProjectileDetonatedPayload(_stats.Id, hit.SurfacePoint));
            Vanish();
            return true;
        }
    }
}
