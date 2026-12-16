using CheckersBrawl.Core;
using CheckersBrawl.Data;
using UnityEngine;

namespace CheckersBrawl.Battle
{
    public sealed partial class BattleController
    {
        GullAction _gullAction;

        public bool IsGullDeliveryActive => _gullAction != null;
        public bool CanReleaseGullCargo => _gullAction?.CanRelease == true;
        public Vector3 GullCargoPoint => _gullAction?.Ground ?? Vector3.zero;

        public bool TryPreviewGull(CrewBase unit, Vector3 point, out GullPass pass)
        {
            pass = default;
            return unit != null && unit.Alive && GullDeliveryRules.TryBuild(PhysicsWorld,
                unit.transform.position, point, out pass);
        }

        public bool TryStartGullDelivery(CrewBase owner, Vector3 point)
        {
            var team = CurrentTeam;
            if (IsFieldWeaponActive || team == null || team.SelectedCharacter != owner ||
                owner == null || !owner.Alive || !owner.IsGrounded || !owner.CurrentAction.CanShoot ||
                BattlePause.IsPaused || BattleUiBridge.ConfirmDialogOpen || Supplies?.Busy == true ||
                IsMatchOver || !TryPreviewGull(owner, point, out var pass) ||
                !owner.Inventory.EquipFirst(WeaponId.Seagull))
                return false;
            if (!owner.MarkUseWeapon(out WeaponId id) || id != WeaponId.Seagull) return false;
            _gullAction = new GullAction(this, owner, pass);
            NotifyActionSelected(owner, BattleActionKind.UseWeapon);
            EventBus.Publish(BattleEvents.ShotReleased, 0f);
            return true;
        }

        /// <summary>A command from one world click during the flight; UI never calls this.</summary>
        public bool TryReleaseGullCargo()
        {
            var team = CurrentTeam;
            if (team == null || team.AiControlled || BattlePause.IsPaused ||
                BattleUiBridge.ConfirmDialogOpen || Supplies?.Busy == true)
                return false;
            return _gullAction?.TryRelease(team.SelectedCharacter) == true;
        }

        void StepGullAction(float dt)
        {
            if (_gullAction == null || !_gullAction.Step(dt)) return;
            _gullAction.Dispose();
            _gullAction = null;
        }

        void ClearGullAction()
        {
            _gullAction?.Dispose();
            _gullAction = null;
        }

        sealed class GullAction
        {
            readonly BattleController _battle;
            readonly CrewBase _owner;
            readonly GullPass _pass;
            readonly GullCourierView _view;
            readonly int _startFrame;
            float _age, _meter, _fallVel, _afterImpact, _parcelAge;
            bool _spent, _hit, _grounded;
            Vector3 _parcel;
            internal Vector3 Ground { get; private set; }
            internal bool CanRelease => !_spent && _grounded && _meter > .3f && _meter < _pass.Length - .3f
                && Time.frameCount > _startFrame;

            internal GullAction(BattleController battle, CrewBase owner, GullPass pass)
            {
                _battle = battle;
                _owner = owner;
                _pass = pass;
                _startFrame = Time.frameCount;
                _view = GullCourierView.Create(battle.transform);
                _view.DrawPreview(pass);
            }

            internal bool TryRelease(CrewBase owner)
            {
                if (!CanRelease || owner == null || owner != _owner || !owner.Alive) return false;
                Vector3 from = _pass.At(_meter) + Vector3.down * .32f;
                if (!GullDeliveryRules.TryGround(_battle.PhysicsWorld, from, out Vector3 floor)) return false;
                _spent = true;
                _parcel = from;
                Ground = floor;
                LocalDuelTrace.Gull(_owner, "released", from);
                // A valid click is visible immediately, even when this render frame has no physics step.
                DrawView(passDone: false);
                return true;
            }

            internal bool Step(float dt)
            {
                _age += dt;
                if (_age < GullDeliveryRules.StartCue) return false;
                _meter += GullDeliveryRules.FlightSpeed * dt;
                Vector3 point = _pass.At(_meter);
                if (!_spent)
                {
                    _grounded = GullDeliveryRules.TryGround(_battle.PhysicsWorld, point - Vector3.up * .32f, out var floor);
                    Ground = _grounded ? floor : Vector3.zero;
                }
                if (_spent && !_hit)
                {
                    _parcelAge += dt;
                    _fallVel += 29f * dt;
                    Vector3 next = _parcel - Vector3.up * (_fallVel * dt);
                    var world = _battle.PhysicsWorld;
                    var cube = Vector3.one * GullDeliveryRules.ParcelRadius;
                    if (world.TerrainCollision.BoxCast(_parcel, next, cube, out var hit))
                    {
                        Ground = hit.Point - Vector3.up * GullDeliveryRules.ParcelRadius;
                        _parcel = hit.Point;
                        _hit = true;
                        _afterImpact = GullDeliveryRules.DropPause;
                        LocalDuelTrace.Gull(_owner, "landed", Ground);
                        ApplyPulse();
                    }
                    else if (next.y <= world.WaterWorldY + GullDeliveryRules.ParcelRadius || _parcelAge > 2f)
                    {
                        _parcel = next;
                        _hit = true;
                        _afterImpact = .1f;
                        LocalDuelTrace.Gull(_owner, "lost", _parcel);
                    }
                    else _parcel = next;
                }
                else if (_hit) _afterImpact -= dt;

                bool passDone = _meter > _pass.Length + 1.1f;
                DrawView(passDone);
                if (passDone && !_spent) LocalDuelTrace.Gull(_owner, "departed-with-cargo", _pass.At(_meter));
                return passDone && (!_spent || (_hit && _afterImpact <= 0f));
            }

            void DrawView(bool passDone) => _view.Animate(_pass, _pass.At(_meter), _age, !passDone,
                CanRelease, Ground, _spent && !_hit, _parcel, _hit && _afterImpact > 0f);

            void ApplyPulse()
            {
                var world = _battle.PhysicsWorld;
                foreach (var unit in _battle.AllCrews)
                {
                    if (unit == null || !unit.Alive) continue;
                    Vector3 foot = unit.PhysicsCenter - Vector3.up * unit.WorldHalfExtents.y;
                    if (!GullDeliveryRules.CanPulse(world, Ground, foot)) continue;
                    Vector3 push = _pass.Direction * 5.75f + Vector3.up * .6f;
                    unit.ApplyImpulseDelta(push);
                    unit.SubtractHealth(GullDeliveryRules.Damage);
                    if (_owner != null) _owner.AddEvilness(.65f);
                }
            }

            internal void Dispose()
            {
                if (_view != null) Object.Destroy(_view.gameObject);
            }
        }
    }
}
