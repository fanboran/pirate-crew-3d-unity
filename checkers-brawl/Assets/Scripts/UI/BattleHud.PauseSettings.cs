using CheckersBrawl.Battle;
using CheckersBrawl.UI.Skin;
using UnityEngine;
using UnityEngine.UI;

namespace CheckersBrawl.UI
{
    public sealed partial class BattleHud
    {
        SettingsWindowController _pausedSettings;
        Button _pauseSettingsButton;

        void InstallPauseSettings()
        {
            if (pauseCard == null || resumeButton == null || _canvasRect == null) return;
            var flow = resumeButton.transform.parent;
            var button = UiKit.ActionButton("PauseSettingsButton", flow, UiStrings.MainSettings,
                Vector2.zero, new Vector2(60, 20), UiScreenBuilder.BodyFont);
            var entry = button.GetComponent<LayoutElement>();
            if (entry == null) entry = button.gameObject.AddComponent<LayoutElement>();
            entry.preferredHeight = entry.minHeight = 20f;
            entry.preferredWidth = 60f;
            button.transform.SetSiblingIndex(resumeButton.transform.GetSiblingIndex() + 1);
            button.onClick.AddListener(ShowPausedSettings);
            _pauseSettingsButton = button;
            RefreshPauseButtons();
        }

        /// <summary>暂停面板纵列四钮按统一列宽与图标左起点排齐，避免不同字长导致参差。</summary>
        void RefreshPauseButtons()
        {
            UiIcons.AlignButtonColumn(
                new[] { resumeButton, _pauseSettingsButton, pauseRestartButton, pauseBackButton },
                new[] { "ui_resume", "ui_settings", "ui_restart", "ui_quit" },
                iconSize: 12, gap: 4, equalizeWidth: true);
        }

        void ShowPausedSettings()
        {
            if (!BattleApi.IsPaused || BattleUiBridge.ConfirmDialogOpen) return;
            if (_pausedSettings == null)
                _pausedSettings = SettingsWindowController.CreateInBattle(_canvasRect);
            _pausedSettings.transform.SetAsLastSibling();
            _pausedSettings.OpenSettings();
        }
    }
}
