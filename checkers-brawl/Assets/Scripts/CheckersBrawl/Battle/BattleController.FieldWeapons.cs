using System.Collections.Generic;
using CheckersBrawl.Core;
using CheckersBrawl.Data;
using UnityEngine;

namespace CheckersBrawl.Battle
{
    public sealed partial class BattleController
    {
        FieldWeaponAction _fieldAction;

        /// <summary>Only active effects, not an aiming reticle, hold the turn and delayed settlement.</summary>
        public bool IsFieldWeaponActive => _fieldAction != null || _dollAction != null || IsGullDeliveryActive;

        public bool TryPreviewFieldWeapon(CrewBase crew, WeaponId id, Vector3 pointer, out FieldWeaponPlan plan)
        {
            plan = default;
            return crew != null && crew.Alive && FieldWeaponRules.TryBuild(PhysicsWorld, id,
                crew.transform.position, pointer, out plan);
        }

        /// <summary>Read-only candidate for CPU: never changes selection, turn status or inventory.</summary>
        public bool TryPlanFieldWeapon(CrewBase crew, WeaponId id, out Vector3 aim, out float score)
        {
            aim = default;
            score = 0f;
            if (crew == null || !crew.Alive || !crew.IsGrounded || !crew.CurrentAction.CanShoot ||
                (id != WeaponId.Anchor && id != WeaponId.TidalWave) || crew.Inventory?.Contains(id) != true) return false;

            var world = PhysicsWorld;
            for (int i = 0; i < _allCrews.Count; i++)
            {
                CrewBase enemy = _allCrews[i];
                if (enemy == null || !enemy.Alive || enemy.TeamIndex == crew.TeamIndex) continue;
                Vector3 target = enemy.transform.position;
                if (!FieldWeaponRules.TryBuild(world, id, crew.transform.position, target, out var plan)) continue;
                float candidate = 0f;
                for (int j = 0; j < _allCrews.Count; j++)
                {
                    CrewBase unit = _allCrews[j];
                    if (unit == null || !unit.Alive) continue;
                    bool hit = id == WeaponId.Anchor
                        ? FieldWeaponRules.IntersectsAnchor(plan, plan.Floor, plan.Crest + 2f,
                            unit.PhysicsCenter, unit.WorldHalfExtents)
                        : FieldWeaponRules.IntersectsWave(plan, 0f, plan.Length,
                            unit.PhysicsCenter, unit.WorldHalfExtents);
                    if (!hit) continue;
                    float damage = id == WeaponId.Anchor ? FieldWeaponRules.AnchorDamage : FieldWeaponRules.WaveDamage;
                    if (unit.TeamIndex == crew.TeamIndex)
                        candidate -= damage * (HasCrown(unit) ? 5f : 2.3f);
                    else
                        candidate += damage + (damage >= unit.Health ? 25f : 0f) + (HasCrown(unit) ? 24f : 0f);
                }
                if (candidate <= score) continue;
                score = candidate;
                aim = target;
            }
            return score > 0f;
        }

        /// <summary>One production activation for player and CPU. Invalid/used targets do not spend inventory.</summary>
        public bool TryUseFieldWeapon(CrewBase owner, WeaponId id, Vector3 target)
        {
            BattleTeam team = CurrentTeam;
            if (IsFieldWeaponActive || team == null || team.SelectedCharacter != owner || owner == null ||
                !owner.Alive || !owner.IsGrounded || !owner.CurrentAction.CanShoot ||
                BattlePause.IsPaused || IsMatchOver || Supplies?.Busy == true ||
                !TryPreviewFieldWeapon(owner, id, target, out var plan) || !owner.Inventory.EquipFirst(id))
                return false;

            _fieldAction = new FieldWeaponAction(this, owner, plan);
            if (!owner.MarkUseWeapon(out WeaponId used) || used != id)
            {
                _fieldAction.Dispose();
                _fieldAction = null;
                return false;
            }
            NotifyActionSelected(owner, BattleActionKind.UseWeapon);
            EventBus.Publish(BattleEvents.ShotReleased, 0f);
            return true;
        }

        void StepFieldWeapon(float seconds)
        {
            StepGullAction(seconds);
            if (_dollAction != null && _dollAction.Step(seconds))
            {
                _dollAction.Dispose();
                _dollAction = null;
            }
            if (_fieldAction == null || !_fieldAction.Step(seconds)) return;
            _fieldAction.Dispose();
            _fieldAction = null;
        }

        void ClearFieldWeapon()
        {
            ClearGullAction();
            _fieldAction?.Dispose();
            _fieldAction = null;
            _dollAction?.Dispose();
            _dollAction = null;
        }

        sealed class FieldWeaponAction
        {
            readonly BattleController _battle;
            readonly CrewBase _owner;
            readonly FieldWeaponPlan _plan;
            readonly HashSet<int> _hit = new HashSet<int>();
            readonly FieldWeaponView _view;
            float _age;

            internal FieldWeaponAction(BattleController battle, CrewBase owner, FieldWeaponPlan plan)
            {
                _battle = battle;
                _owner = owner;
                _plan = plan;
                _view = FieldWeaponView.Begin(battle.transform, plan);
            }

            internal bool Step(float seconds)
            {
                float previous = _age;
                _age += seconds;
                _view?.ShowAction(_plan, _age);
                if (_plan.Weapon == WeaponId.Anchor)
                {
                    float contactTime = FieldWeaponRules.AnchorMarkSeconds + FieldWeaponRules.AnchorFallSeconds;
                    if (_age >= FieldWeaponRules.AnchorMarkSeconds && previous < contactTime)
                    {
                        float before = FieldWeaponRules.AnchorBottomAt(_plan, previous);
                        float now = FieldWeaponRules.AnchorBottomAt(_plan, _age);
                        HitCrew(now, before + .55f, true);
                    }
                    return _age >= contactTime + FieldWeaponRules.AnchorRecoverSeconds;
                }

                if (_age >= FieldWeaponRules.WaveTraceSeconds)
                {
                    float before = FieldWeaponRules.WaveFrontAt(_plan, previous);
                    float front = FieldWeaponRules.WaveFrontAt(_plan, _age);
                    if (front > before) HitCrew(before, front, false);
                }
                return _age >= FieldWeaponRules.WaveTraceSeconds +
                    _plan.Length / FieldWeaponRules.WaveTravelSpeed + FieldWeaponRules.WaveLingerSeconds;
            }

            void HitCrew(float a, float b, bool anchor)
            {
                IReadOnlyList<CrewBase> crew = _battle.AllCrews;
                for (int i = 0; i < crew.Count; i++)
                {
                    CrewBase unit = crew[i];
                    if (unit == null || !unit.Alive || _hit.Contains(unit.CrewId)) continue;
                    bool hit = anchor
                        ? FieldWeaponRules.IntersectsAnchor(_plan, a, b, unit.PhysicsCenter, unit.WorldHalfExtents)
                        : FieldWeaponRules.IntersectsWave(_plan, a, b, unit.PhysicsCenter, unit.WorldHalfExtents);
                    if (!hit) continue;
                    _hit.Add(unit.CrewId);
                    if (!anchor)
                        unit.ApplyImpulseDelta(_plan.Direction * FieldWeaponRules.WavePush + Vector3.up * 1.35f);
                    unit.SubtractHealth(anchor ? FieldWeaponRules.AnchorDamage : FieldWeaponRules.WaveDamage);
                    _owner?.AddEvilness(1f);
                }
            }

            internal void Dispose()
            {
                if (_view != null) Object.Destroy(_view.gameObject);
            }
        }
    }
}
