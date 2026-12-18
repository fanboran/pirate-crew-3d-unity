using System.Collections.Generic;
using CheckersBrawl.Core;
using CheckersBrawl.Data;
using UnityEngine;

namespace CheckersBrawl.Battle
{
    public sealed partial class BattleController
    {
        FieldWeaponAction _fieldAction;

        // 摄影只读已经确认的演出范围，不取当前光标，也不重新预测。
        internal FieldWeaponPlan? ActiveFieldPlan => _fieldAction?.Plan;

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
            // 候选包括敌棋中心和远离自己的偏心落点。大圈能把敌人留在边缘而避开己方。
            int targets = _allCrews.Count * (id == WeaponId.Anchor ? 2 : 4);
            for (int i = 0; i < targets; i++)
            {
                Vector3 target;
                if (id == WeaponId.Anchor)
                {
                    CrewBase enemy = _allCrews[i / 2];
                    if (enemy == null || !enemy.Alive || enemy.TeamIndex == crew.TeamIndex) continue;
                    target = enemy.transform.position;
                    if ((i & 1) != 0)
                    {
                        Vector3 away = target - crew.transform.position;
                        away.y = 0f;
                        target += away.normalized * (FieldWeaponRules.AnchorRadius * .55f);
                    }
                }
                else
                {
                    // 对每个敌方脚面试四个来向；高于目标只会额外淹到其他队员。
                    CrewBase enemy = _allCrews[i / 4];
                    if (enemy == null || !enemy.Alive || enemy.TeamIndex == crew.TeamIndex) continue;
                    target = FieldWeaponRules.WaveEdgeChoice(world, i % 4);
                    target.y = enemy.PhysicsCenter.y - enemy.WorldHalfExtents.y + FieldWeaponRules.WaveFootClearance;
                }
                if (!FieldWeaponRules.TryBuild(world, id, crew.transform.position, target, out var plan)) continue;
                float candidate = 0f;
                for (int j = 0; j < _allCrews.Count; j++)
                {
                    CrewBase unit = _allCrews[j];
                    if (unit == null || !unit.Alive) continue;
                    bool hit = id == WeaponId.Anchor
                        ? FieldWeaponRules.IntersectsAnchor(plan, unit.PhysicsCenter, unit.WorldHalfExtents)
                        : FieldWeaponRules.IntersectsWave(plan, 0f, plan.Length,
                            unit.PhysicsCenter, unit.WorldHalfExtents);
                    if (!hit) continue;
                    float damage = id == WeaponId.Anchor ? FieldWeaponRules.AnchorDamage : FieldWeaponRules.WavePreviewDamage;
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
            _fieldAction.BeginReceipt();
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
            _fieldAction.CompleteReceipt();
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
            internal FieldWeaponPlan Plan => _plan;
            readonly HashSet<int> _hit = new HashSet<int>();
            readonly Dictionary<int, float> _nextWavePulse = new Dictionary<int, float>();
            readonly FieldWeaponView _view;
            BoardActionReceipt _receipt;

            internal void BeginReceipt() => _receipt = new BoardActionReceipt(_battle, _owner, _plan.Weapon);
            internal void CompleteReceipt() => _receipt?.Resolve();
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
                    if (_age >= contactTime && previous < contactTime)
                        HitCrew(0f, 0f, true);
                    return _age >= contactTime + FieldWeaponRules.AnchorRecoverSeconds;
                }

                if (_age >= FieldWeaponRules.WaveTraceSeconds)
                {
                    float before = FieldWeaponRules.WaveFrontAt(_plan, previous);
                    float front = FieldWeaponRules.WaveFrontAt(_plan, _age);
                    if (front > before) HitCrew(Mathf.Max(0f, before - FieldWeaponRules.WaveTail(_plan)), front, false);
                }
                return _age >= FieldWeaponRules.WaveTraceSeconds +
                    (_plan.Length + FieldWeaponRules.WaveTail(_plan)) / FieldWeaponRules.WaveSpeed(_plan)
                    + FieldWeaponRules.WaveLingerSeconds;
            }

            void HitCrew(float a, float b, bool anchor)
            {
                IReadOnlyList<CrewBase> crew = _battle.AllCrews;
                for (int i = 0; i < crew.Count; i++)
                {
                    CrewBase unit = crew[i];
                    if (unit == null || !unit.Alive || (anchor && _hit.Contains(unit.CrewId))) continue;
                    if (!anchor && _nextWavePulse.TryGetValue(unit.CrewId, out float allowed) && _age + .008f < allowed)
                        continue;
                    bool hit = anchor
                        ? FieldWeaponRules.IntersectsAnchor(_plan, unit.PhysicsCenter, unit.WorldHalfExtents)
                        : FieldWeaponRules.IntersectsWave(_plan, a, b, unit.PhysicsCenter, unit.WorldHalfExtents);
                    if (!hit) continue;
                    bool first = _hit.Add(unit.CrewId);
                    int before = unit.Health;
                    Vector3 priorVelocity = unit.CurrentVelocity;
                    if (!anchor)
                    {
                        _nextWavePulse[unit.CrewId] = _age + FieldWeaponRules.WavePulseSeconds;
                        if (first)
                            unit.ApplyImpulseDelta(_plan.Direction * FieldWeaponRules.WavePush + Vector3.up * .65f);
                    }
                    unit.SubtractHealth(anchor ? FieldWeaponRules.AnchorDamage : FieldWeaponRules.WavePulseDamage);
                    _receipt?.Contact(unit, before, priorVelocity);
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
