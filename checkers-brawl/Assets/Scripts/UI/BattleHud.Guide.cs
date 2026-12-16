using CheckersBrawl.Battle;
using CheckersBrawl.Data;
using CheckersBrawl.UI.Skin;
using CheckersBrawl.UI.Stick.Controls;
using TMPro;
using UnityEngine;

namespace CheckersBrawl.UI
{
    public sealed partial class BattleHud
    {
        BattleGuideStage _lastGuideStage;
        BattleGuideAimWarning _lastGuideWarning;

        void RefreshBattleGuide(bool force = false)
        {
            if (_legend == null || !(sideHint is TextMeshProUGUI guide)) return;
            BattleGuideStage stage = GuideStage(out var warning);
            bool show = stage != BattleGuideStage.Hidden;
            if (_legend.gameObject.activeSelf != show) _legend.gameObject.SetActive(show);
            if (!show)
            {
                _lastGuideStage = BattleGuideStage.Hidden;
                return;
            }
            if (!force && _lastGuideStage == stage && _lastGuideWarning == warning) return;
            _lastGuideStage = stage;
            _lastGuideWarning = warning;
            var size = FieldSize;
            var dock = BattleGuideRules.PlaceAt(size.x, size.y);
            if (guide.fontSize != dock.Font)
            {
                guide.font = UiKit.ResolvePixelFont(dock.Font, guide.font);
                guide.fontSize = dock.Font;
            }

            const float Padding = 6f;
            string text = BattleGuideRules.Text(stage, warning);
            guide.text = text;
            // Actual TMP font metrics bound the card, including Latin key labels.
            // The bottom guide grows by lines; it doesn't squeeze or truncate the words.
            float textHeight = guide.GetPreferredValues(text, dock.Width - Padding * 2f, Mathf.Infinity).y;
            float height = Mathf.Max(28f, Mathf.Ceil(textHeight) + Padding * 2f);
            _legend.sizeDelta = new Vector2(dock.Width, height);
            _legend.anchoredPosition = new Vector2(-8f, dock.Bottom(size.y, height));
        }

        static BattleGuideStage GuideStage(out BattleGuideAimWarning warning)
        {
            warning = BattleGuideAimWarning.None;
            var team = BattleApi.CurrentTeam;
            if (!team.IsBound || BattleApi.IsPaused || BattleUiBridge.ConfirmDialogOpen || BattleApi.IsMatchDecided)
                return BattleGuideStage.Hidden;
            if (BattleApi.SupplyReceiptInProgress) return BattleGuideStage.Supply;
            if (team.AiControlled) return team.TeamIndex == 0 ? BattleGuideStage.RedAi : BattleGuideStage.BlueAi;

            var selection = BattleApi.Selection;
            var actor = selection.Unit;
            if (selection.IsOperationActive)
            {
                var aim = BattleApi.Aim;
                if (aim.IsPlacement)
                    return aim.HasPlaced ? BattleGuideStage.PlaceMore : BattleGuideStage.PlaceFirst;
                if (aim.IsField)
                {
                    if (aim.Weapon == WeaponId.VoodooDoll)
                        return aim.WaitingForPawn ? BattleGuideStage.DollPawn : BattleGuideStage.DollFloor;
                    return aim.Weapon == WeaponId.Seagull ? BattleGuideStage.GullRoute : BattleGuideStage.Field;
                }
                if (aim.IsLineLaunch) return BattleGuideStage.LineLaunch;

                if (aim.TargetClamped) warning = BattleGuideAimWarning.OutOfRange;
                else if (aim.ImpactIsWater)
                    warning = aim.IsWeapon ? BattleGuideAimWarning.Water : BattleGuideAimWarning.JumpWater;
                else if (aim.PathObstructed) warning = BattleGuideAimWarning.Blocked;
                if (BattleApi.BattleAimMode == AimMode.Drag) return BattleGuideStage.Manual;
                return aim.IsWeapon ? BattleGuideStage.PointThrow : BattleGuideStage.PointJump;
            }

            if (selection.IsExecuting)
            {
                if (BattleApi.ParasolFanAvailable)
                    return BattleApi.IsFanningParasol ? BattleGuideStage.ParasolBlowing : BattleGuideStage.Parasol;
                if (BattleApi.GullCargoInFlight)
                    return BattleApi.GullCargoRemaining <= 0 ? BattleGuideStage.GullEmpty
                        : BattleApi.MayDropGullCargo ? BattleGuideStage.GullReady : BattleGuideStage.GullWaiting;
                if (team.IsTurnComplete) return BattleGuideStage.PassingTurn;
                return actor.CanUseItem && !actor.CanChangeSelection ? BattleGuideStage.SettlingJump : BattleGuideStage.SettlingAction;
            }
            if (team.IsTurnComplete) return BattleGuideStage.PassingTurn;
            if (selection.IsSelectedIdle)
            {
                if (BattleApi.SelectedDie?.NeedsPartner == true) return BattleGuideStage.PairDice;
                if (actor.CoinThrowsRemaining > 0) return BattleGuideStage.ContinueCoins;
                if (actor.CanThrow && actor.CanUseItem)
                    return actor.CanChangeSelection ? BattleGuideStage.PickAction : BattleGuideStage.RepeatJump;
                if (actor.CanUseItem) return BattleGuideStage.ActionAfterJump;
                return actor.CanThrow ? BattleGuideStage.JumpOnly : BattleGuideStage.EndOnly;
            }
            return team.TeamIndex == 0 ? BattleGuideStage.PickRed : BattleGuideStage.PickBlue;
        }
    }
}
