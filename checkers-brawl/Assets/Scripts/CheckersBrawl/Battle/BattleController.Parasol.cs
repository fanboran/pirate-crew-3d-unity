namespace CheckersBrawl.Battle
{
    public sealed partial class BattleController
    {
        internal WeaponProjectile CurrentPlayerParasol
        {
            get
            {
                var team = CurrentTeam;
                var actor = team?.SelectedCharacter;
                if (team == null || team.AiControlled || actor == null || !actor.Alive || IsMatchOver
                    || BattlePause.IsPaused || BattleUiBridge.ConfirmDialogOpen || Supplies?.Busy == true)
                    return null;
                foreach (var shot in _projectiles)
                    if (shot != null && shot.CanReceiveParasolFan(actor)) return shot;
                return null;
            }
        }
    }
}
