using System;
using System.Collections;
using System.Collections.Generic;
using CheckersBrawl.Campaign;
using CheckersBrawl.Roguelike;
using CheckersBrawl.Core;
using CheckersBrawl.CrewManagement;
using CheckersBrawl.Audio;
using CheckersBrawl.Battle;
using CheckersBrawl.Combat;
using CheckersBrawl.Data;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using CheckersBrawl.UI.Skin;

namespace CheckersBrawl.UI
{
    /// <summary>
    /// 战斗 HUD 的**结算面板**分区（<see cref="BattleHud"/> 的 partial 之一）：
    /// 结算乐句决策口、结算行渲染（SettlementPanelRules 规则消费）。
    /// </summary>
    public sealed partial class BattleHud
    {
        /// <summary>
        /// 结算乐句的唯一决策口（纯函数；音频层裁决对 HUD 生效，含「2P 热座蓝队胜不放乐句」口径）。
        /// </summary>
        public static bool SettlementJingleFor(int outcome, bool team1IsAi, out SfxId jingle)
        {
            bool hasMusic = AudioEventMapper.MusicForMatchOutcome(
                (MatchOutcome)outcome, team1IsAi, out jingle);
            return hasMusic;
        }

        /// <summary>结算面板：胜负大字 + 得分 / 战役明细行。</summary>
        void ShowSettlement(MatchFinishedPayload finished)
        {
            if (settlementPanelRoot == null)
                return;

            if (HotSeatSession.InMatch && !finished.Team1IsAi)
            {
                ShowHotSeatSettlement((MatchOutcome)finished.Outcome);
                return;
            }

            // 「显示哪几行 / 亮几颗星」是纯规则（SettlementPanelRules，可无头测）；
            // 本方法只负责：读数据源 → 交给规则 → 把行种类渲染成文本 → 摆 UI。
            CampaignSettlement settlement = CampaignApi.LastSettlement ?? default;
            bool hasCampaignSettlement = CampaignApi.LastSettlement != null;
            CrewRewardPayload? reward = CampaignApi.LastReward;

            var input = new SettlementPanelRules.PanelInput(
                finished.Score,
                _campaignBattle,
                hasCampaignSettlement,
                settlement.Stars,
                settlement.FirstClear,
                reward != null,
                reward?.UnlockedCrewIds?.Length ?? 0);

            if (settlementTitleText != null)
            {
                UiTextUtil.SetText(settlementTitleText,
                    UiTextRules.OutcomeTitle((MatchOutcome)finished.Outcome, finished.Team1IsAi));
            }

            List<SettlementPanelRules.RowKind> rows = SettlementPanelRules.RowsFor(input);
            var lines = new List<string>(rows.Count);
            for (int i = 0; i < rows.Count; i++)
            {
                string line = SettlementRowText(rows[i], input, settlement, reward);
                if (line != null)
                    lines.Add(line);
            }

            if (BattleApi.IsPlayerRunBattle && RoguelikeRunApi.LastBattle != null)
            {
                var result = RoguelikeRunApi.LastBattle;
                var run = RoguelikeRunApi.Run;
                lines.Clear();
                string stage = $"第 {run.CurrentChapter} 章   第 {run.CurrentLevel} 关";
                if (run.RunComplete && settlementTitleText != null)
                    UiTextUtil.SetText(settlementTitleText, run.RunFailed
                        ? BattleApi.PlayerConcededRun ? UiStrings.RunConcededTitle
                            : BattleApi.LostCrown ? "红冠失守" : "闯关失败"
                        : "三章通关");
                if (run.RunComplete)
                    stage += $"    已过 {run.CurrentStageIndex + (run.RunFailed ? 0 : 1)} 战";
                else if (run.IsCurrentBossLevel)
                    stage += "    首领已败";
                lines.Add(stage);
                // 急救也包含在 RevivedPieceIds 之内，不把它算成第二次救援。
                var viaQuota = new List<int>(result.RevivedPieceIds);
                foreach (int id in result.FirstAidKitUsedPieceIds) viaQuota.Remove(id);
                string used = viaQuota.Count == 0 ? "" : $" (-{result.ReviveQuotaSpent})   复活 {string.Join("/", viaQuota)} 号";
                lines.Add($"复活额度 {result.ReviveQuotaAfter}" + used);
                var roster = new List<string>(2);
                if (result.FirstAidKitUsedPieceIds.Count > 0)
                    roster.Add($"急救 {string.Join("/", result.FirstAidKitUsedPieceIds)} 号");
                if (result.PermanentDeathPieceIds.Count > 0)
                    roster.Add($"永久减员 {string.Join("/", result.PermanentDeathPieceIds)} 号");
                if (roster.Count > 0) lines.Add(string.Join("   ", roster));
                if (RoguelikeRunApi.HasUnsavedUnlocks)
                    lines.Add("解锁未保存，回选关重试。");
                var label = settlementBackButton != null ? RuntimeUiBuilder.GetButtonLabel(settlementBackButton) : null;
                if (label != null) label.text = BattleApi.PlayerConcededRun
                    ? UiStrings.RunConcedeReturn : run.RunComplete ? "返回选关" : "领取奖励";
            }

            if (settlementLinesText != null)
                UiTextUtil.SetText(settlementLinesText, string.Join("\n", lines));

            OpenSettlement();
            if (LocalDuel.IsProbe)
                Debug.Log($"[LocalDuel] settlement active={settlementPanelRoot.activeInHierarchy} titleBound={settlementTitleText != null}");

            bool played = SettlementJingleFor(finished.Outcome, finished.Team1IsAi, out SfxId jingle)
                          && AudioService.PlayMusic(jingle);
            if (!played)
                AudioService.PlayUi(SfxId.UiPanelOpen);
        }

        // The baked VBox controls height only. LayoutElement preferredWidth alone leaves the
        // two TMP rects at their 100px defaults, so a receipt can wrap into its title/buttons.
        void OpenSettlement()
        {
            OpenModal(settlementPanelRoot, settlementCard);
            FitSettlement();
        }

        void FitSettlement()
        {
            if (settlementCard == null || !settlementCard.gameObject.activeInHierarchy) return;
            var viewport = FieldSize;
            bool compact = viewport.x < 214f || viewport.y < 150f;
            int size = compact ? UiSkin.Font.Hint : UiSkin.Font.Body;
            var lines = settlementLinesText as TextMeshProUGUI;
            if (lines == null) return;
            lines.font = UiKit.ResolvePixelFont(size, lines.font);
            lines.fontSize = size;
            bool twoPlayers = _hotSeatExit != null;
            float buttonsNeed = LayoutSettlementButtons(viewport.x - 26f, compact);
            float minWidth = Mathf.Max(twoPlayers ? 212f : 200f, buttonsNeed + 24f);
            float content = Mathf.Max(minWidth, Mathf.Ceil(lines.GetPreferredValues(lines.text).x) + 24f);
            float width = Mathf.Floor(Mathf.Min(viewport.x - 4f, content));
            settlementCard.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
            float inner = width - 18f;
            // A title and one text row can use different pixel tiers; never scale the window.
            if (settlementTitleText is TextMeshProUGUI title)
            {
                int titleSize = compact ? UiSkin.Font.Body : UiSkin.Font.Banner;
                title.font = UiKit.ResolvePixelFont(titleSize, title.font);
                title.fontSize = titleSize;
                SetReceiptSize(title, inner);
            }
            SetReceiptSize(lines, inner);
            if (settlementBackButton != null && settlementBackButton.transform.parent is RectTransform row)
                UiIcons.FitHorizontalButtonRow(row, minWidth: inner, maxWidth: inner);
            LayoutRebuilder.ForceRebuildLayoutImmediate(settlementCard);
        }

        float LayoutSettlementButtons(float maxRowWidth, bool compact)
        {
            float height = settlementBackButton != null
                ? ((RectTransform)settlementBackButton.transform).rect.height
                : UiSkin.Px.Button;
            if (height < 8f) height = UiSkin.Px.Button;

            var backLabel = RuntimeUiBuilder.GetButtonLabel(settlementBackButton);
            string backIcon = backLabel != null && backLabel.text == "领取奖励" ? "ui_trophy" : "ui_back";

            var buttons = new[] { settlementRestartButton, settlementBackButton, _hotSeatExit };
            var icons = new[] { "ui_restart", backIcon, "ui_quit" };

            // 先按含图标的最小偶数宽估算总宽；窄画布装不下时自动退让为纯字宽，保住不裁切。
            float totalWithIcons = 0f;
            int activeCount = 0;
            for (int i = 0; i < buttons.Length; i++)
            {
                var btn = buttons[i];
                if (btn == null || !btn.gameObject.activeSelf) continue;
                var lbl = RuntimeUiBuilder.GetButtonLabel(btn);
                totalWithIcons += UiIcons.MinButtonWidthWithIcon(lbl, 12);
                activeCount++;
            }
            if (activeCount > 1) totalWithIcons += 4f * (activeCount - 1);
            bool showIcons = !compact && totalWithIcons <= maxRowWidth;

            for (int i = 0; i < buttons.Length; i++)
            {
                var btn = buttons[i];
                if (btn == null || !btn.gameObject.activeSelf) continue;
                UiKit.FitToLabel(btn, height);
                if (showIcons)
                    UiIcons.ApplyButtonIcon(btn, icons[i], 12, expandToFit: true);
                else
                    UiIcons.ApplyButtonIcon(btn, icons[i], 12, expandToFit: false);
            }

            if (settlementBackButton != null && settlementBackButton.transform.parent is RectTransform row)
                return UiIcons.FitHorizontalButtonRow(row, maxWidth: maxRowWidth);
            return totalWithIcons;
        }

        static void SetReceiptSize(TextMeshProUGUI label, float width)
        {
            label.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
            float height = Mathf.Ceil(label.GetPreferredValues(label.text, width, 4096f).y) + 1f;
            UiLayout.Element(label.gameObject, width, height);
        }

        Button _hotSeatExit;

        void ShowHotSeatSettlement(MatchOutcome outcome)
        {
            if (settlementTitleText != null)
                UiTextUtil.SetText(settlementTitleText, UiTextRules.OutcomeTitle(outcome, false));
            if (settlementLinesText != null)
                UiTextUtil.SetText(settlementLinesText,
                    $"系列赛比分\n红方 {HotSeatSession.RedWins}    蓝方 {HotSeatSession.BlueWins}    平局 {HotSeatSession.Draws}");
            var again = RuntimeUiBuilder.GetButtonLabel(settlementRestartButton);
            var change = RuntimeUiBuilder.GetButtonLabel(settlementBackButton);
            if (again != null) again.text = "同图再战";
            if (change != null) change.text = "换图";
            if (_hotSeatExit == null && settlementBackButton != null &&
                settlementBackButton.transform.parent is RectTransform row)
            {
                float height = ((RectTransform)settlementBackButton.transform).rect.height;
                if (height < 8f) height = UiSkin.Px.Button;
                row.sizeDelta = new Vector2(188f, row.sizeDelta.y);
                _hotSeatExit = UiKit.ActionButton("HotSeatExit", row, "退出热座", Vector2.zero,
                    new Vector2(60f, height), change != null ? change.font : null);
                _hotSeatExit.onClick.AddListener(() =>
                {
                    HotSeatSession.Exit();
                    BattleApi.ForceResume();
                    OnBackClicked();
                });
            }
            OpenSettlement();
            if (LocalDuel.IsProbe)
                Debug.Log($"[LocalDuel] settlement active={settlementPanelRoot.activeInHierarchy} titleBound={settlementTitleText != null}");
        }

        /// <summary>把一行行种类渲染成文本（文案全部来自 <see cref="UiTextRules"/>，本方法只做映射）。</summary>
        static string SettlementRowText(SettlementPanelRules.RowKind kind,
            in SettlementPanelRules.PanelInput input, in CampaignSettlement settlement, CrewRewardPayload? reward)
        {
            switch (kind)
            {
                case SettlementPanelRules.RowKind.Score:
                    return UiTextRules.SettlementScore(input.Score);
                case SettlementPanelRules.RowKind.Level:
                    return UiTextRules.SettlementLevel(UiTextRules.MapDisplayName(settlement.MapId));
                case SettlementPanelRules.RowKind.Stars:
                    return UiTextRules.SettlementStars(settlement.Stars, StarRules.MaxStars);
                case SettlementPanelRules.RowKind.Unlock:
                    // 规则只在 HasReward 时才会给出 Unlock 行；这里再守一道，避免数据源中途变了就 NRE。
                    return reward.HasValue
                        ? UiTextRules.SettlementUnlock(string.Join("、", UiTextRules.CrewDisplayNames(reward.Value.UnlockedCrewIds)))
                        : null;
                case SettlementPanelRules.RowKind.FirstClear:
                    return UiStrings.SettlementRowFirstClear;
                default:
                    return null;
            }
        }

        // 世界图名 / 单位显示名统一走 UiTextRules（MapDisplayName / CrewDisplayNames，
        // 与选关、单位管理同源），本类只做调用。
    }
}
