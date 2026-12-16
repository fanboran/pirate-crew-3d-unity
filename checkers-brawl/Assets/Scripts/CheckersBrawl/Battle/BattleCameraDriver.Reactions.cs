using UnityEngine;

namespace CheckersBrawl.Battle
{
    public sealed partial class BattleCameraDriver
    {
        // A beat has one identifiable subject. Follow its consequence, not each particle or
        // each damage number, then leave the scene at its most recent useful composition.
        enum ReactionPhase { None, Travel, Hold }
        ReactionPhase _reactionPhase;
        CrewBase _reactionCrew;
        Vector3 _reactionOrigin, _reactionFocus, _reactionTrail;
        float _reactionWeight, _reactionBegin, _reactionTime, _reactionQuiet, _reactionEnd;
        bool _reactionExit;
        CrewBase _preparedActor;
        float _preparationEnd;

        /// <summary>摄影中的已知行动者与受击者，只用于诊断现有实况。</summary>
        public int PreparedCrewId => _preparedActor != null && _preparedActor.Alive && _filmTime < _preparationEnd
            ? _preparedActor.CrewId : -1;
        public int ReactionCrewId => _reactionCrew != null ? _reactionCrew.CrewId : -1;

        void OnAiActionPreparing(int crewId)
        {
            if (!CanDirectShot || battle == null || battle.IsMatchOver ||
                battle.CurrentTeam?.AiControlled != true) return;
            CrewBase actor = FindCrew(crewId);
            if (actor == null || !actor.Alive || battle.CurrentTeam.SelectedCharacter != actor) return;
            _preparedActor = actor;
            _preparationEnd = _filmTime + .74f;
            ClearOpeningFrame();
            CancelFollow();
            if (_impact.Priority < CameraComposition.Impact.Exit) _impact = default;
            if (!IsSafeOnScreen(actor.PhysicsCenter + Vector3.up * .5f, _cleanPosition) ||
                !IsSafeOnScreen(actor.PhysicsCenter, _goalPosition))
                _goalPosition = ComposeShot(actor.PhysicsCenter, null, CameraComposition.EstablishingAnchor);
        }

        void OnCrewPushed(CrewPushedPayload pushed)
        {
            var crew = FindCrew(pushed.CrewId);
            if (CanDirectShot && crew != null && crew.Alive && crew.IsBlastKnockback && ReadableReaction(crew))
                BeginReaction(crew, 1f);
        }

        bool ReadableReaction(CrewBase crew) =>
            _followState == CameraFollowState.FollowProjectile ||
            (battle != null && battle.IsFieldWeaponActive) || _reactionCrew == crew ||
            IsSafeOnScreen(crew.PhysicsCenter, _cleanPosition);

        void BeginReaction(CrewBase crew, float weight)
        {
            if (_reactionCrew == crew && _reactionPhase == ReactionPhase.Travel)
            {
                _reactionWeight = Mathf.Max(_reactionWeight, weight);
                _reactionQuiet = 0f;
                return;
            }

            if (_reactionPhase != ReactionPhase.None && _reactionCrew != crew)
            {
                // Simultaneous hits may share the frame, not push the camera back and forth.
                // A substantially stronger primary hit may win only in the initial cluster.
                if (_reactionExit || _filmTime - _reactionBegin > .14f || weight < _reactionWeight + 8f)
                    return;
            }

            _reactionCrew = crew;
            _reactionPhase = ReactionPhase.Travel;
            _reactionExit = false;
            _reactionOrigin = _reactionTrail = crew.PhysicsCenter;
            _reactionFocus = ComposeShot(crew.PhysicsCenter,
                _followState == CameraFollowState.FollowProjectile ? _followLastPosition : (Vector3?)null,
                CameraComposition.EstablishingAnchor);
            _reactionBegin = _filmTime;
            _reactionTime = _reactionQuiet = 0f;
            _reactionWeight = weight;
        }

        bool TryFrameExit(CrewBase crew, in CrewDiedPayload payload, bool final)
        {
            bool same = _reactionCrew == crew;
            if (!same && !final && _reactionPhase != ReactionPhase.None)
                return false;
            if (!same && !final && _followCrew != crew && !ReadableReaction(crew))
                return false;

            Vector3 point = payload.Cause == CrewExitKind.None ? crew.PhysicsCenter : payload.Position;
            if (payload.Cause == CrewExitKind.Water || (payload.Cause == CrewExitKind.None && crew.Drowned))
                point.y = Mathf.Max(point.y, battle.WaterWorldY) + .43f;
            else
                point.y += .42f;

            Vector3? context = same ? ReactionContext(point) :
                _followCrew == crew ? _flightOrigin : (Vector3?)null;
            if (!same || !ReactionFits(point, point, _reactionFocus))
                _reactionFocus = ComposeShot(point, context, CameraComposition.EstablishingAnchor);
            _reactionCrew = crew;
            _reactionPhase = ReactionPhase.Hold;
            _reactionExit = true;
            _reactionEnd = _filmTime + (final ? 1.10f : .58f);
            CancelFollow();
            _impact = default;
            _impactCrew = null;
            return true;
        }

        void AdvanceReaction(float scaledDt)
        {
            if (_reactionPhase == ReactionPhase.None)
                return;
            if (_reactionPhase == ReactionPhase.Hold)
            {
                if (_filmTime < _reactionEnd) return;
                _goalPosition = _reactionFocus;
                ClearReaction();
                return;
            }
            if (_reactionCrew == null)
            {
                ClearReaction();
                return;
            }
            if (!_reactionCrew.Alive)
            {
                // CrewDied normally replaces travel in the same step. A disabled event
                // source must still release the framing rather than strand it forever.
                _reactionPhase = ReactionPhase.Hold;
                _reactionEnd = _filmTime + .15f;
                return;
            }

            _reactionTime += scaledDt;
            bool settled = _reactionCrew.IsGrounded && !_reactionCrew.IsBlastKnockback &&
                !_reactionCrew.IsMoving(.25f);
            _reactionQuiet = settled ? _reactionQuiet + scaledDt : 0f;
            Vector3 point = _reactionCrew.PhysicsCenter;
            if ((point - _reactionTrail).sqrMagnitude > 5f * 5f)
                _reactionTrail = Vector3.Lerp(_reactionTrail, point, .44f);

            Vector3 lookAhead = point + CameraComposition.Anticipation(_reactionCrew.CurrentVelocity, pawn: true);
            if (!ReactionFits(point, lookAhead, _reactionFocus))
            {
                // Compose dead-zone shots rather than parenting the camera to a tumbling mesh.
                // When the original bank fits, keep it; otherwise a trailing piece of the path
                // is better than snapping back to the old player or staring at an empty splash.
                Vector3 frame = ComposeShot(point, ReactionContext(point), CameraComposition.AirborneAnchor);
                Vector3 led = frame + (lookAhead - point) * .55f;
                _reactionFocus = IsSafeOnScreen(point, led) ? led : frame;
            }

            if (_reactionQuiet >= .15f || _reactionTime >= 3.5f)
            {
                _reactionPhase = ReactionPhase.Hold;
                _reactionEnd = _filmTime + .26f;
                CancelFollow();
                _impact = default;
                _impactCrew = null;
            }
        }

        Vector3? ReactionContext(Vector3 point)
        {
            var visible = EffectiveVisibleSize();
            var basis = ShotBasis();
            return CameraComposition.ReactionContext(point, _reactionOrigin, _reactionTrail,
                basis * Vector3.right, basis * Vector3.up, visible);
        }

        bool ReactionFits(Vector3 point, Vector3 ahead, Vector3 focus)
        {
            var basis = ShotBasis();
            return CameraComposition.ReactionFits(point, ahead, focus, basis * Vector3.right,
                basis * Vector3.up, EffectiveVisibleSize());
        }

        void ClearReaction()
        {
            _reactionPhase = ReactionPhase.None;
            _reactionCrew = null;
            _reactionExit = false;
        }

        bool IsReactionExitActive => _reactionExit && _reactionPhase == ReactionPhase.Hold && _filmTime < _reactionEnd;
    }
}
