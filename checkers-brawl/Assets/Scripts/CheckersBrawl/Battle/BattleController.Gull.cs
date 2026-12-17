using System.Collections.Generic;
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
        public int GullCargoRemaining => _gullAction?.Remaining ?? 0;
        public int GullCargoReleased => _gullAction?.Released ?? 0;
        public int GullCargoLanded => _gullAction?.Landed ?? 0;

        /// <summary>放飞提示到离场前的实际鸟身坐标；只剩果囊时不再跟随。</summary>
        public bool TryGetGullPosition(out Vector3 position)
        {
            position = default;
            return _gullAction != null && _gullAction.TryGetPosition(out position);
        }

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
            _gullAction.BeginReceipt();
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

        /// <summary>The CPU samples the same full routes, same roofs and same ground pulse as a human.</summary>
        public bool TryPlanGull(CrewBase owner, out Vector3 aim, out float score)
        {
            aim = default;
            score = 0f;
            if (owner == null || !owner.Alive || !owner.IsGrounded || !owner.CurrentAction.CanShoot
                || owner.Inventory?.Contains(WeaponId.Seagull) != true) return false;
            var world = PhysicsWorld;
            for (int i = 0; i < _allCrews.Count; i++)
            {
                var foe = _allCrews[i];
                if (foe == null || !foe.Alive || foe.TeamIndex == owner.TeamIndex) continue;
                Vector3 p = foe.PhysicsCenter;
                if (!TryPreviewGull(owner, p, out var pass)) continue;
                float meter = Vector3.Dot(p - pass.Start, pass.Direction);
                if (!GullDeliveryRules.IsReleasePosition(pass, meter, world, out _, out Vector3 floor)) continue;
                float value = GullPulseScore(world, owner, floor);
                if (value <= score) continue;
                score = value;
                aim = p;
            }
            return score > 0f;
        }

        float GullPulseScore(BattlePhysicsWorld world, CrewBase owner, Vector3 floor)
        {
            float value = 0f;
            foreach (var unit in _allCrews)
            {
                if (unit == null || !unit.Alive) continue;
                Vector3 foot = unit.PhysicsCenter - Vector3.up * unit.WorldHalfExtents.y;
                if (!GullDeliveryRules.CanPulse(world, floor, foot)) continue;
                if (unit.TeamIndex == owner.TeamIndex)
                    value -= GullDeliveryRules.Damage * (HasCrown(unit) ? 20f : 2.3f);
                else
                    value += GullDeliveryRules.Damage + (unit.Health <= GullDeliveryRules.Damage ? 16f : 0f)
                        + (HasCrown(unit) ? 24f : 0f);
            }
            return value;
        }

        void StepGullAction(float dt)
        {
            if (_gullAction == null || !_gullAction.Step(dt)) return;
            _gullAction.CompleteReceipt();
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
            readonly List<Parcel> _parcels = new List<Parcel>(GullDeliveryRules.CargoPerTrip);
            float _age, _meter, _nextRelease;
            int _lastReleaseFrame = -1;
            bool _grounded, _loggedDeparture;
            BoardActionReceipt _receipt;

            internal void BeginReceipt() => _receipt = new BoardActionReceipt(_battle, _owner, WeaponId.Seagull);
            internal void CompleteReceipt() => _receipt?.Resolve();

            sealed class Parcel
            {
                internal Vector3 Position, Floor;
                internal float Age, Velocity, Hold;
                internal bool Done, Landed;
            }

            internal bool TryGetPosition(out Vector3 position)
            {
                position = _pass.At(_meter);
                return !_loggedDeparture;
            }

            internal Vector3 Ground { get; private set; }
            internal int Remaining => GullDeliveryRules.CargoPerTrip - _parcels.Count;
            internal int Released => _parcels.Count;
            internal int Landed { get; private set; }
            internal bool CanRelease => _owner != null && _owner.Alive && Remaining > 0 && _grounded && _age + .001f >= _nextRelease
                && Time.frameCount > _startFrame && Time.frameCount != _lastReleaseFrame;

            internal GullAction(BattleController battle, CrewBase owner, GullPass pass)
            {
                _battle = battle;
                _owner = owner;
                _pass = pass;
                _startFrame = Time.frameCount;
                _view = GullCourierView.Create(battle.transform);
                _view.Animate(pass, pass.Start, 0f, true, false, default, Remaining);
                _view.DrawPreview(pass, owner.transform.position);
            }

            internal bool TryRelease(CrewBase owner)
            {
                if (!CanRelease || owner == null || owner != _owner || !owner.Alive) return false;
                if (!GullDeliveryRules.IsReleasePosition(_pass, _meter, _battle.PhysicsWorld,
                    out Vector3 from, out Vector3 floor)) return false;
                _parcels.Add(new Parcel { Position = from, Floor = floor });
                _nextRelease = _age + GullDeliveryRules.ReleaseInterval;
                _lastReleaseFrame = Time.frameCount;
                Ground = floor;
                LocalDuelTrace.Gull(_owner, "released", from);
                DrawView(passDone: false);
                return true;
            }

            internal bool Step(float dt)
            {
                _age += dt;
                if (_age < GullDeliveryRules.StartCue) return false;
                _meter += GullDeliveryRules.TravelSpeed(_pass) * dt;
                var world = _battle.PhysicsWorld;
                Vector3 floor = default;
                _grounded = Remaining > 0 && GullDeliveryRules.IsReleasePosition(_pass, _meter, world, out _, out floor);
                Ground = _grounded ? floor : Vector3.zero;
                bool passDone = _meter >= _pass.Length;
                if (_owner != null && _battle.CurrentTeam?.AiControlled == true && CanRelease &&
                    _battle.GullPulseScore(world, _owner, Ground) > 0f)
                    TryRelease(_owner);

                bool cargoPending = false;
                foreach (var parcel in _parcels)
                {
                    if (!parcel.Done)
                    {
                        parcel.Age += dt;
                        parcel.Velocity += GullDeliveryRules.CargoGravity * dt;
                        Vector3 next = parcel.Position - Vector3.up * (parcel.Velocity * dt);
                        if (world.TerrainCollision.BoxCast(parcel.Position, next, Vector3.one * GullDeliveryRules.ParcelRadius,
                            out var contact) && contact.Normal.y > .4f)
                        {
                            parcel.Floor = contact.Point - Vector3.up * GullDeliveryRules.ParcelRadius;
                            parcel.Position = contact.Point;
                            parcel.Done = parcel.Landed = true;
                            parcel.Hold = GullDeliveryRules.DropPause;
                            Landed++;
                            LocalDuelTrace.Gull(_owner, "landed", parcel.Floor);
                            ApplyPulse(world, parcel.Floor);
                        }
                        else if (next.y <= world.WaterWorldY + GullDeliveryRules.ParcelRadius || parcel.Age > 5f)
                        {
                            parcel.Position = next;
                            parcel.Done = true;
                            parcel.Hold = .10f;
                            LocalDuelTrace.Gull(_owner, "lost", parcel.Position);
                        }
                        else parcel.Position = next;
                    }
                    else parcel.Hold -= dt;
                    cargoPending |= !parcel.Done || parcel.Hold > 0f;
                }

                if (passDone && !_loggedDeparture)
                {
                    _loggedDeparture = true;
                    if (Remaining > 0) LocalDuelTrace.Gull(_owner, "departed-with-cargo", _pass.At(_meter));
                }
                DrawView(passDone);
                return passDone && !cargoPending;
            }

            void DrawView(bool passDone)
            {
                _view.Animate(_pass, _pass.At(_meter), _age, !passDone, CanRelease, Ground, Remaining);
                if (CanRelease)
                {
                    foreach (var unit in _battle.AllCrews)
                    {
                        if (unit == null || !unit.Alive) continue;
                        Vector3 foot = unit.PhysicsCenter - Vector3.up * unit.WorldHalfExtents.y;
                        if (GullDeliveryRules.CanPulse(_battle.PhysicsWorld, Ground, foot))
                            _view.MarkExposed(foot, unit.TeamIndex == _owner.TeamIndex);
                    }
                }
                for (int i = 0; i < _parcels.Count; i++)
                {
                    var parcel = _parcels[i];
                    _view.ShowParcel(i, parcel.Position, parcel.Age, !parcel.Done,
                        parcel.Floor, parcel.Landed && parcel.Hold > 0f);
                }
                _view.Flush();
            }

            void ApplyPulse(BattlePhysicsWorld world, Vector3 floor)
            {
                foreach (var unit in _battle.AllCrews)
                {
                    if (unit == null || !unit.Alive) continue;
                    Vector3 foot = unit.PhysicsCenter - Vector3.up * unit.WorldHalfExtents.y;
                    if (!GullDeliveryRules.CanPulse(world, floor, foot)) continue;
                    Vector3 push = _pass.Direction * 5.75f + Vector3.up * .6f;
                    int before = unit.Health;
                    Vector3 priorVelocity = unit.CurrentVelocity;
                    unit.ApplyImpulseDelta(push);
                    unit.SubtractHealth(GullDeliveryRules.Damage);
                    _receipt?.Contact(unit, before, priorVelocity);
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
