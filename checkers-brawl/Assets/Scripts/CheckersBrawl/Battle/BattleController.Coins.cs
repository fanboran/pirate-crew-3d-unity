using CheckersBrawl.Data;
using UnityEngine;

namespace CheckersBrawl.Battle
{
    public sealed partial class BattleController
    {
        // 人类和 AI 共用真弹、真库存。上枚未落定时不允许同帧叠加；骰子虽复用币的弹道数据，
        // 由其独立命令生成，不能碰金币库存也不能开启连掷。
        internal bool TryThrowCoin(CrewBase owner, Vector3 origin, Vector3 velocity)
        {
            if (owner == null || !owner.Alive || !owner.IsGrounded ||
                CurrentTeam?.SelectedCharacter != owner || IsMatchOver ||
                BattlePause.IsPaused || Supplies?.Busy == true)
                return false;

            for (int i = 0; i < _projectiles.Count; i++)
                if (_projectiles[i] != null && _projectiles[i].WeaponId == WeaponId.PiecesOfEight &&
                    _projectiles[i].IsInFlight)
                    return false;

            if (!owner.TryReleaseCoin()) return false;
            return SpawnWeaponProjectiles(WeaponCatalog.Get(WeaponId.PiecesOfEight), owner, origin, velocity) == 1;
        }
    }
}
