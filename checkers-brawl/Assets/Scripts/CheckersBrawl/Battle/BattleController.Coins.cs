using CheckersBrawl.Core;
using CheckersBrawl.Data;
using UnityEngine;

namespace CheckersBrawl.Battle
{
    public sealed partial class BattleController
    {
        // 一次瞄准即决定整组的方向与力度。发射节奏跟物理步走，不依赖帧率或前一枚碰撞。
        // 首枚走交互/AI 的普通回调；其余枚各有真实弹体和独立回执，不重复扣包或发行动。
        const int CoinIntervalSteps = 4; // 25 Hz 下每 160 ms 一枚
        CrewBase _coinOwner;
        Vector3 _coinVelocity;
        int _coinDelay;

        internal bool TryThrowCoin(CrewBase owner, Vector3 origin, Vector3 velocity)
        {
            if (owner == null || !owner.Alive || !owner.IsGrounded || _coinOwner != null
                || CurrentTeam?.SelectedCharacter != owner || owner.CoinThrowsRemaining != 0
                || IsMatchOver || BattlePause.IsPaused || Supplies?.Busy == true)
                return false;

            if (!owner.TryReleaseCoin()) return false;
            if (SpawnWeaponProjectiles(WeaponCatalog.Get(WeaponId.PiecesOfEight), owner, origin, velocity) != 1)
            {
                owner.FinishCoinVolley();
                return false;
            }
            if (owner.CoinThrowsRemaining > 0)
            {
                _coinOwner = owner;
                _coinVelocity = velocity;
                _coinDelay = CoinIntervalSteps;
            }
            return true;
        }

        void StepCoinVolley()
        {
            CrewBase owner = _coinOwner;
            if (owner == null) return;
            if (!owner.Alive || IsMatchOver || CurrentTeam?.SelectedCharacter != owner
                || owner.CoinThrowsRemaining <= 0)
            {
                FinishCoinBurst();
                return;
            }
            if (--_coinDelay > 0) return;
            // 自身被撞时仍从真实棋位出手。方向不追人；提前出局就停，不从旧位置代发。
            if (!owner.TryReleaseCoin() ||
                SpawnWeaponProjectiles(WeaponCatalog.Get(WeaponId.PiecesOfEight), owner,
                    StandardThrowRules.ThrowOrigin(owner.transform.position), _coinVelocity) != 1)
            {
                FinishCoinBurst();
                return;
            }
            EventBus.Publish(BattleEvents.ShotReleased, _coinVelocity.magnitude);
            _coinDelay = CoinIntervalSteps;
            if (owner.CoinThrowsRemaining <= 0) FinishCoinBurst();
        }

        void FinishCoinBurst()
        {
            if (_coinOwner != null) _coinOwner.FinishCoinVolley();
            _coinOwner = null;
            _coinDelay = 0;
        }
    }
}
