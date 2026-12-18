using CheckersBrawl.Battle;
using CheckersBrawl.Core;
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
        readonly BattleActionFeedback _guideFeedback = new();
        int _lastFeedbackRevision = -1, _lastCoinsRemaining;
        bool _lastHandoffVisible;

        void SubscribeGuideFeedback()
        {
            EventBus.Subscribe(BattleEvents.BattleStarted, OnGuideBattleStarted);
            EventBus.Subscribe(BattleEvents.TurnStarted, OnGuideTurnStarted);
            EventBus.Subscribe(BattleEvents.AiActionPreparing, _guideFeedback.PrepareAi);
            EventBus.Subscribe(BattleEvents.ThrowBegan, _guideFeedback.BeginThrow);
            EventBus.Subscribe(BattleEvents.ThrowResolved, OnGuideThrowResolved);
            EventBus.Subscribe(BattleEvents.CrewDied, _guideFeedback.RecordExit);
        }

        void UnsubscribeGuideFeedback()
        {
            EventBus.Unsubscribe(BattleEvents.BattleStarted, OnGuideBattleStarted);
            EventBus.Unsubscribe(BattleEvents.TurnStarted, OnGuideTurnStarted);
            EventBus.Unsubscribe(BattleEvents.AiActionPreparing, _guideFeedback.PrepareAi);
            EventBus.Unsubscribe(BattleEvents.ThrowBegan, _guideFeedback.BeginThrow);
            EventBus.Unsubscribe(BattleEvents.ThrowResolved, OnGuideThrowResolved);
            EventBus.Unsubscribe(BattleEvents.CrewDied, _guideFeedback.RecordExit);
        }

        void OnGuideBattleStarted(BattleStartedPayload battle)
        {
            // 开局冻结冒险棋号和队列席位，之后没有必要查找已退场的角色。
            _guideFeedback.StartBattle();
            for (int side = 0; side < battle.TeamCount; side++)
            {
                var team = BattleApi.Team(side);
                for (int i = 0; i < team.UnitCount; i++)
                {
                    var unit = team.UnitAt(i);
                    if (unit.IsValid)
                        _guideFeedback.AddSeat(unit.CrewId, side, i + 1, BattleApi.RunPieceId(unit),
                            side == 0 && BattleApi.Objective.GuardFirst && BattleApi.HasCrown(unit));
                }
            }
        }

        void OnGuideThrowResolved(ThrowFeedbackPayload result) =>
            _guideFeedback.ResolveThrow(result, Time.unscaledTime);

        void OnGuideTurnStarted(TurnStartedPayload turn)
        {
            int team = turn.TeamNumber - 1;
            _guideFeedback.StartTurn(team, BattleApi.Team(team).AiControlled, Time.unscaledTime);
        }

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
            var team = BattleApi.CurrentTeam;
            var actor = BattleApi.Selection.Unit;
            int coins = actor.IsValid && actor.TeamIndex == team.TeamIndex && !team.AiControlled
                ? actor.CoinThrowsRemaining : 0;

            int feedbackRevision = _guideFeedback.Revision;
            float now = Time.unscaledTime;
            bool handoffVisible = _guideFeedback.ShowsHandoff(stage, now);
            if (!force && _lastGuideStage == stage && _lastGuideWarning == warning
                && _lastFeedbackRevision == feedbackRevision && _lastCoinsRemaining == coins
                && _lastHandoffVisible == handoffVisible) return;
            _lastGuideStage = stage;
            _lastGuideWarning = warning;
            _lastFeedbackRevision = feedbackRevision;
            _lastCoinsRemaining = coins;
            _lastHandoffVisible = handoffVisible;
            var size = FieldSize;
            var dock = BattleGuideRules.PlaceAt(size.x, size.y);
            if (guide.fontSize != dock.Font)
            {
                guide.font = UiKit.ResolvePixelFont(dock.Font, guide.font);
                guide.fontSize = dock.Font;
            }

            bool small = dock.AboveControls && size.y < 162f;
            float padding = small ? 1f : 6f;
            guide.lineSpacing = small ? 0f : 2f;
            UiKit.Stretch(guide.rectTransform, padding);
            if (small)
            {
                guide.rectTransform.offsetMin = new Vector2(3f, padding);
                guide.rectTransform.offsetMax = new Vector2(-3f, -padding);
            }
            string text = _guideFeedback.Text(stage, warning, coins, now);
            if (stage == BattleGuideStage.PickRed && _round == 1 && BattleApi.Objective.GuardFirst && team.UnitCount > 0)
            {
                int pieceId = BattleApi.RunPieceId(team.UnitAt(0));
                text = BattleGuideRules.ProtectOpening(pieceId > 0 ? pieceId : 1);
            }
            guide.text = small ? BattleGuideRules.ShortGuide(stage, warning, coins, text) : text;
            // Actual TMP font metrics bound the card, including Latin key labels.
            // The bottom guide grows by lines; it doesn't squeeze or truncate the words.
            float textHeight = guide.GetPreferredValues(guide.text, dock.Width - (small ? 6f : 12f), Mathf.Infinity).y;
            // 小字号图集实际行框为整 12 格；TMP 浮点尾差不能再抢走下单栏前一格空隙。
            float height = small ? Mathf.Max(14f, Mathf.Round(textHeight) + 2f)
                : Mathf.Max(28f, Mathf.Ceil(textHeight) + 12f);
            _legend.sizeDelta = new Vector2(dock.Width, height);
            // A collapsed minimap still owns its 14 px round ribbon and top margin.
            float bottom = small ? Mathf.Clamp(size.y - height - 21f, 8f, 85f) : dock.Bottom(size.y, height);
            _legend.anchoredPosition = new Vector2(-8f, bottom);
        }

        static BattleGuideAimWarning FootingWarning(bool forLanding) =>
            BattleApi.FootingAdvice(forLanding) switch
            {
                BattleFootingAdvice.ExposedEdge => BattleGuideAimWarning.ExposedEdge,
                BattleFootingAdvice.SharedImpact => BattleGuideAimWarning.SharedImpact,
                _ => BattleGuideAimWarning.None
            };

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
                    if (aim.Weapon == WeaponId.TidalWave) return BattleGuideStage.Tide;
                    if (aim.Weapon == WeaponId.Anchor)
                        return aim.AnchorFriendlies > 0 ? BattleGuideStage.AnchorFriendly : BattleGuideStage.Anchor;
                    return aim.Weapon == WeaponId.Seagull ? BattleGuideStage.GullRoute : BattleGuideStage.Field;
                }
                if (aim.IsLineLaunch) return BattleGuideStage.LineLaunch;

                if (aim.TargetClamped) warning = BattleGuideAimWarning.OutOfRange;
                else if (aim.ImpactIsFall)
                    warning = aim.IsWeapon ? BattleGuideAimWarning.Fall : BattleGuideAimWarning.JumpFall;
                else if (aim.ImpactIsWater)
                    warning = aim.IsWeapon ? BattleGuideAimWarning.Water : BattleGuideAimWarning.JumpWater;
                else if (aim.PathObstructed) warning = BattleGuideAimWarning.Blocked;
                else if (!aim.IsWeapon) warning = FootingWarning(forLanding: true);
                if (BattleApi.BattleAimMode == AimMode.Drag) return BattleGuideStage.Manual;
                return aim.IsWeapon ? BattleGuideStage.PointThrow : BattleGuideStage.PointJump;
            }

            if (selection.IsExecuting)
            {
                if (BattleApi.CanClickDetonateBanana) return BattleGuideStage.BananaClick;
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
                if (actor.CanThrow) warning = FootingWarning(forLanding: false);
                if (actor.CanThrow && actor.CanUseItem)
                    return actor.CanChangeSelection ? BattleGuideStage.PickAction : BattleGuideStage.RepeatJump;
                if (actor.CanUseItem) return BattleGuideStage.ActionAfterJump;
                return actor.CanThrow ? BattleGuideStage.JumpOnly : BattleGuideStage.EndOnly;
            }
            return team.TeamIndex == 0 ? BattleGuideStage.PickRed : BattleGuideStage.PickBlue;
        }
    }
}
