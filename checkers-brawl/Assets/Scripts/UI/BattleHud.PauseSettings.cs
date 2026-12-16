using CheckersBrawl.Battle;
using CheckersBrawl.UI.Skin;
using UnityEngine;
using UnityEngine.UI;

namespace CheckersBrawl.UI
{
    public sealed partial class BattleHud
    {
        SettingsWindowController _pausedSettings;

        void InstallPauseSettings()
        {
            if (pauseCard == null || resumeButton == null || _canvasRect == null) return;
            var flow = resumeButton.transform.parent;
            var button = UiKit.ActionButton("PauseSettingsButton", flow, UiStrings.MainSettings,
                Vector2.zero, new Vector2(42, 20), UiScreenBuilder.BodyFont);
            var entry = button.GetComponent<LayoutElement>();
            if (entry == null) entry = button.gameObject.AddComponent<LayoutElement>();
            entry.preferredHeight = entry.minHeight = 20f;
            entry.preferredWidth = 42f;
            button.transform.SetSiblingIndex(resumeButton.transform.GetSiblingIndex() + 1);
            button.onClick.AddListener(ShowPausedSettings);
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
