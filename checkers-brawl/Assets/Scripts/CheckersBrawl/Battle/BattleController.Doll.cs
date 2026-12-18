using CheckersBrawl.Core;
using CheckersBrawl.Data;
using UnityEngine;

namespace CheckersBrawl.Battle
{
    public sealed partial class BattleController
    {
        DollAction _dollAction;
        readonly Vector3[] _dollPreviewSamples = new Vector3[DollMoveRules.MaxSteps];

        public bool CanLinkDoll(CrewBase owner, CrewBase target)
        {
            return owner != null && target != null && owner.Alive && target.Alive &&
                owner.TeamIndex != target.TeamIndex && target.IsGrounded &&
                DollMoveRules.CanLink(owner.PhysicsCenter, target.PhysicsCenter);
        }

        public bool TryPreviewDoll(CrewBase owner, CrewBase target, Vector3 pointer, out DollMovePlan plan)
        {
            plan = default;
            return CanLinkDoll(owner, target) &&
                DollMoveRules.TryBuild(PhysicsWorld, target.CrewId, target.PhysicsCenter,
                    target.WorldHalfExtents, pointer, _dollPreviewSamples, out plan);
        }

        public bool TryUseDoll(CrewBase owner, CrewBase target, Vector3 pointer)
        {
            var team = CurrentTeam;
            if (IsFieldWeaponActive || team == null || team.SelectedCharacter != owner ||
                owner == null || !owner.Alive || !owner.IsGrounded || !owner.CurrentAction.CanShoot ||
                BattlePause.IsPaused || IsMatchOver || Supplies?.Busy == true || !CanLinkDoll(owner, target))
                return false;
            var samples = new Vector3[DollMoveRules.MaxSteps];
            if (!DollMoveRules.TryBuild(PhysicsWorld, target.CrewId, target.PhysicsCenter,
                target.WorldHalfExtents, pointer, samples, out var plan) ||
                !owner.Inventory.EquipFirst(WeaponId.VoodooDoll))
                return false;

            if (!owner.MarkUseWeapon(out var used) || used != WeaponId.VoodooDoll) return false;
            _dollAction = new DollAction(this, owner, target, plan);
            AnnounceBoardAction(owner, used);
            NotifyActionSelected(owner, BattleActionKind.UseWeapon);
            EventBus.Publish(BattleEvents.ShotReleased, 0f);
            return true;
        }

        sealed class DollAction
        {
            readonly CrewBase _owner, _target;
            readonly DollMovePlan _plan;
            readonly FieldWeaponView _view;
            float _elapsed;
            float _finishedFor;
            bool _launched;

            internal DollAction(BattleController battle, CrewBase owner, CrewBase target, DollMovePlan plan)
            {
                _owner = owner;
                _target = target;
                _plan = plan;
                _view = FieldWeaponView.Create(battle.transform);
                _view.ShowDoll(owner, target, plan, true, 0f);
            }

            internal bool Step(float dt)
            {
                _elapsed += dt;
                if (_target == null || !_target.Alive) return true;
                _view?.ShowDoll(_owner, _target, _plan, !_launched, _elapsed);
                if (_elapsed < DollMoveRules.CueSeconds) return false;
                if (!_launched)
                {
                    _launched = true;
                    // This turn paid for one forced displacement only. Do not call MarkThrowSelf:
                    // it would spend the target's own action points and expose it to a controller.
                    _target.BeginForcedJump(_plan.Velocity);
                    return false;
                }

                if (_target.IsGrounded && !_target.IsJumping)
                    _finishedFor += dt;
                else
                    _finishedFor = 0f;
                return _finishedFor >= DollMoveRules.TailSeconds ||
                    _elapsed > DollMoveRules.CueSeconds + _plan.Seconds + 2.4f;
            }

            internal void Dispose()
            {
                if (_view != null) Object.Destroy(_view.gameObject);
            }
        }
    }
}
