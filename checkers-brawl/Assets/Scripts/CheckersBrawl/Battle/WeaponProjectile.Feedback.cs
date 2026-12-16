using CheckersBrawl.Core;

namespace CheckersBrawl.Battle
{
    // A nearby chain reaction can resolve synchronously inside our explosion; turn order
    // or "last damage" is not attribution. Only count actual contacts of this object.
    public sealed partial class WeaponProjectile
    {
        int _token, _sourceId, _sourceTeam, _directDamage, _pushOnly;
        int _soleVictim, _directCount;

        internal void BeginFeedback(int token, CrewBase owner)
        {
            _token = token;
            _sourceId = owner.CrewId;
            _sourceTeam = owner.TeamIndex;
            _directDamage = _pushOnly = _directCount = 0;
            EventBus.Publish(BattleEvents.ThrowBegan, new ThrowFeedbackPayload(
                token, _sourceId, _sourceTeam, _stats.Id));
        }

        internal void CountDirectContact(int victim, int removedHp, bool pushed)
        {
            if (_token == 0 || (removedHp <= 0 && !pushed)) return;
            if (removedHp > 0) _directDamage += removedHp;
            else _pushOnly++;
            _soleVictim = victim;
            _directCount++;
        }

        void FinishFeedback(ThrowEndKind reason)
        {
            int token = _token;
            if (token == 0) return;
            _token = 0;
            EventBus.Publish(BattleEvents.ThrowResolved, new ThrowFeedbackPayload(
                token, _sourceId, _sourceTeam, _stats.Id, reason, _directDamage, _pushOnly,
                _directCount == 1 ? _soleVictim : -1,
                reason == ThrowEndKind.Burst ? transform.position : (UnityEngine.Vector3?)null));
        }
    }
}
