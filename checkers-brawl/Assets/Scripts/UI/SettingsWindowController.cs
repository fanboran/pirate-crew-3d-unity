using System.Collections;
using System.Collections.Generic;
using CheckersBrawl.Battle;
using CheckersBrawl.Core;
using CheckersBrawl.Audio;
using CheckersBrawl.Data;
using CheckersBrawl.Settings;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using CheckersBrawl.UI.Skin;

namespace CheckersBrawl.UI
{

    /// <summary>主菜单和暂停时的同一设置窗。只处理设置，不读关卡或更改对局生命周期。</summary>
    public partial class SettingsWindowController : MonoBehaviour
    {
        [SerializeField] protected TextMeshProUGUI statusText;
        [Header("设置面板（真接线）")]
        [Tooltip("设置面板根节点；默认隐藏，由「设置」按钮开关。")]
        [SerializeField] protected GameObject settingsPanel;
        [SerializeField] Button settingsBackButton;
        [SerializeField] Button settingsCloseButton;
        [SerializeField] Button settingsRestoreButton;
        [SerializeField] Stick.Controls.SketchSlider masterVolumeSlider;
        [SerializeField] Stick.Controls.SketchSlider sfxVolumeSlider;
        [SerializeField] Stick.Controls.SketchSlider musicVolumeSlider;
        [SerializeField] Stick.Controls.SketchSlider ambientVolumeSlider;
        [SerializeField] Button qualityHighButton;
        [SerializeField] Button qualitySmoothButton;
        [SerializeField] Button fullscreenOnButton;
        [SerializeField] Button fullscreenOffButton;
        [SerializeField] Button aimPointButton;
        [SerializeField] Button aimDragButton;

        /// <summary>设置页的待保存瞄准方式（关面板时统一落盘）。</summary>
        AimMode _pendingAimMode = AimSettingsStore.DefaultMode;
        bool _editedAim;
        bool _settingsSaveFailed;
        bool _pixelScaleSavePending;

        [Header("分辨率（真接线）")]
        [Tooltip("分辨率循环钮：点击在 跟随系统 → 各可选分辨率 间循环；真源 VideoSettingsService。")]
        [SerializeField] Button resolutionButton;

        [Header("分辨率切换确认（倒计时还原）")]
        [SerializeField] GameObject resolutionConfirmPanel;
        [SerializeField] Button resolutionKeepButton;
        [SerializeField] Button resolutionRevertButton;
        [SerializeField] Image resolutionCountdownFill;

        /// <summary>倒计时时长（秒）：走完自动还原。</summary>
        const float ResolutionConfirmSeconds = 15f;
        /// <summary>倒计时条满宽（画布单位，与 UiScreenBuilder 的条宽同源）。</summary>
        const float ResolutionTrackWidth = 116f;

        /// <summary>
        /// 倒计时确认的还原点：一次变更前的设置快照。显示三项（分辨率 / 全屏 / 画质）是倒计时
        /// 要兜底的部分——切坏了会黑屏，用户够得着的只有自动还原；像素比例、音量与瞄准方式只为
        /// 「恢复默认」的整体撤销而入镜：它一次重置全部设置，还原不能只退一半。
        /// </summary>
        struct SettingsSnapshot
        {
            public int Width;
            public int Height;
            public bool Fullscreen;
            public int Quality;
            public int PixelScale;
            public float Master;
            public float Sfx;
            public float Music;
            public float Ambient;
            public AimMode Aim;
        }

        /// <summary>倒计时确认的还原点（变更前的设置快照）。</summary>
        SettingsSnapshot _settingsPrevious;

        Coroutine _resolutionCountdown;

        /// <summary>面板开合动效驱动（菜单 juice 与战斗内同口径；数值/曲线全在 UiMotionRules）。</summary>
        protected UiMotion _motion;

        /// <summary>菜单模态浮层栈（设置/退出确认共用；Esc 由栈统一解析）。</summary>
        protected UiModalStack _modalStack;


        internal bool HasOverlay => _modalStack != null && _modalStack.IsOpen;

        internal static SettingsWindowController CreateInBattle(Transform canvas)
        {
            var panel = RuntimeUiBuilder.CreateRect("BattleSettingsOverlay", canvas);
            RuntimeUiBuilder.Stretch(panel);
            var refs = new UiScreenBuilder.MainMenuRefs();
            UiScreenBuilder.BuildSettingsWindows(panel, refs);
            var controller = panel.gameObject.AddComponent<SettingsWindowController>();
            controller._motion = panel.gameObject.AddComponent<UiMotion>();
            controller._modalStack = UiModalStack.Ensure(panel, controller._motion);
            UiKeyboardFocus.Ensure(panel, controller._modalStack);
            controller.BindSettings(refs);
            controller.WireSettings();
            return controller;
        }

        protected void BindSettings(UiScreenBuilder.MainMenuRefs refs)
        {
            settingsPanel = refs.SettingsPanel;
            settingsBackButton = refs.SettingsBackButton;
            settingsCloseButton = refs.SettingsCloseButton;
            settingsRestoreButton = refs.SettingsRestoreButton;
            masterVolumeSlider = refs.MasterSlider;
            sfxVolumeSlider = refs.SfxSlider;
            musicVolumeSlider = refs.MusicSlider;
            ambientVolumeSlider = refs.AmbientSlider;
            qualityHighButton = refs.QualityHighButton;
            qualitySmoothButton = refs.QualitySmoothButton;
            fullscreenOnButton = refs.FullscreenOnButton;
            fullscreenOffButton = refs.FullscreenOffButton;
            resolutionButton = refs.ResolutionButton;
            aimPointButton = refs.AimPointButton;
            aimDragButton = refs.AimDragButton;
            BindPixelScale(refs);
            resolutionConfirmPanel = refs.ResolutionConfirmPanel;
            resolutionKeepButton = refs.ResolutionKeepButton;
            resolutionRevertButton = refs.ResolutionRevertButton;
            resolutionCountdownFill = refs.ResolutionCountdownFill;
        }

        protected void WireSettings()
        {
            if (settingsBackButton != null)
                settingsBackButton.onClick.AddListener(CloseSettings);
            if (settingsCloseButton != null)
                settingsCloseButton.onClick.AddListener(CloseSettings);   // 标题带右上 ×：同返回
            if (settingsRestoreButton != null)
                settingsRestoreButton.onClick.AddListener(RestoreDefaults);

            WireVolumeSlider(masterVolumeSlider, AudioCategory.Master);
            WireVolumeSlider(sfxVolumeSlider, AudioCategory.Sfx);
            WireVolumeSlider(musicVolumeSlider, AudioCategory.Music);
            WireVolumeSlider(ambientVolumeSlider, AudioCategory.Ambient);

            if (qualityHighButton != null)
                qualityHighButton.onClick.AddListener(() =>
                {
                    RuntimeUiBuilder.ButtonFeedback(qualityHighButton, true, _motion);
                    SetQuality(VideoSettingsStore.QualityHigh);
                });
            if (qualitySmoothButton != null)
                qualitySmoothButton.onClick.AddListener(() =>
                {
                    RuntimeUiBuilder.ButtonFeedback(qualitySmoothButton, true, _motion);
                    SetQuality(VideoSettingsStore.QualitySmooth);
                });
            if (fullscreenOnButton != null)
                fullscreenOnButton.onClick.AddListener(() =>
                {
                    RuntimeUiBuilder.ButtonFeedback(fullscreenOnButton, true, _motion);
                    SetFullscreen(true);
                });
            if (fullscreenOffButton != null)
                fullscreenOffButton.onClick.AddListener(() =>
                {
                    RuntimeUiBuilder.ButtonFeedback(fullscreenOffButton, true, _motion);
                    SetFullscreen(false);
                });

            WirePixelScale();

            if (resolutionButton != null)
                resolutionButton.onClick.AddListener(() =>
                {
                    RuntimeUiBuilder.ButtonFeedback(resolutionButton, true, _motion);
                    CycleResolution();
                });
            if (aimPointButton != null)
                aimPointButton.onClick.AddListener(() =>
                {
                    RuntimeUiBuilder.ButtonFeedback(aimPointButton, true, _motion);
                    SetAimMode(AimMode.Point);
                });
            if (aimDragButton != null)
                aimDragButton.onClick.AddListener(() =>
                {
                    RuntimeUiBuilder.ButtonFeedback(aimDragButton, true, _motion);
                    SetAimMode(AimMode.Drag);
                });
            if (resolutionKeepButton != null)
            {
                UiIcons.SetButtonGlyph(resolutionKeepButton, "cmd_confirm", 12);
                resolutionKeepButton.onClick.AddListener(ConfirmResolution);
            }
            if (resolutionRevertButton != null)
            {
                UiIcons.SetButtonGlyph(resolutionRevertButton, "cmd_cancel", 12);
                resolutionRevertButton.onClick.AddListener(RevertResolution);
            }
            if (settingsPanel != null)
                settingsPanel.SetActive(false);
            if (settingsCard != null)
                AdaptiveSettingsSheet.Install(settingsCard, settingsRestoreButton, settingsBackButton);
        }

        protected void UnwireSettings()
        {
            if (settingsBackButton != null)
                settingsBackButton.onClick.RemoveListener(CloseSettings);
            if (settingsCloseButton != null)
                settingsCloseButton.onClick.RemoveListener(CloseSettings);
            if (settingsRestoreButton != null)
                settingsRestoreButton.onClick.RemoveListener(RestoreDefaults);
            if (resolutionKeepButton != null)
                resolutionKeepButton.onClick.RemoveListener(ConfirmResolution);
            if (resolutionRevertButton != null)
                resolutionRevertButton.onClick.RemoveListener(RevertResolution);
        }

        // ------------------------------------------------------------------
        // 设置（真接线）
        // ------------------------------------------------------------------

        internal void OpenSettings()
        {
            if (settingsPanel == null)
                return;

            RefreshSettingsControls();
            if (_modalStack != null)
                _modalStack.Push(settingsPanel, onClosed: SaveSettingsOnClose);
            else
                RuntimeUiBuilder.OpenPanel(settingsPanel, _motion);
        }

        void CloseSettings()
        {
            RuntimeUiBuilder.ButtonFeedback(settingsBackButton, true, _motion);
            RuntimeUiBuilder.ButtonFeedback(settingsCloseButton, true, _motion);

            if (_modalStack != null)
                _modalStack.Pop(settingsPanel);   // 出栈回调统一落盘
            else
            {
                SaveSettingsOnClose();
                RuntimeUiBuilder.ClosePanel(settingsPanel, _motion);
            }
        }

        /// <summary>关面板统一落盘：拖动滑条的过程不写盘，避免一次拖动几十次 IO。
        /// 按钮返回、窗控钮 ×、Esc 三条关闭路径共用（浮层栈的出栈回调）。</summary>
        void SaveSettingsOnClose()
        {
            bool saved = SaveSlot9.TryUpdate(SaveManager.Instance, "游戏设置", WriteMenuSettings);
            _settingsSaveFailed = !saved;
            if (saved)
            {
                _pixelScaleSavePending = false;
                AimSettings.Invalidate();
                if (_editedAim)
                {
                    BattleApi.UseConfiguredAim();
                    _editedAim = false;
                }
            }

            if (statusText != null)
                statusText.text = saved ? UiStrings.MainStatusSettingsSaved : UiStrings.MainStatusSettingsSaveFailed;
        }

        void WriteMenuSettings(SaveData data)
        {
            AudioService.WriteVolumesTo(data);
            if (VideoSettingsService.Instance != null)
                VideoSettingsService.Instance.WriteTo(data);
            AimSettingsStore.WriteTo(data, _pendingAimMode);
            if (_pixelScaleSavePending)
                PixelScaleStore.WriteTo(data, PixelScaleService.AppliedUnit);
        }

        void RestoreDefaults()
        {
            RuntimeUiBuilder.ButtonFeedback(settingsRestoreButton, true, _motion);
            VideoSettingsService video = VideoSettingsService.Instance;
            SettingsSnapshot previous = CaptureSettings();

            AudioService.SetVolume(AudioCategory.Master, AudioSettingsStore.DefaultMasterVolume);
            AudioService.SetVolume(AudioCategory.Sfx, AudioSettingsStore.DefaultSfxVolume);
            AudioService.SetVolume(AudioCategory.Music, AudioSettingsStore.DefaultMusicVolume);
            AudioService.SetVolume(AudioCategory.Ambient, AudioSettingsStore.DefaultAmbientVolume);

            ApplyPixelScale(PixelScaleStore.ScaleDefault);   // 回默认 2×：立即生效并落盘

            // 显示三项恢复默认同样可能黑屏：有变化时走与分辨率 / 全屏钮同一套倒计时确认。
            bool displayChanges = video != null
                && (video.Fullscreen != VideoSettingsStore.DefaultFullscreen
                    || video.QualityIndex != VideoSettingsStore.DefaultQuality
                    || video.ResolutionWidth > 0 || video.ResolutionHeight > 0);

            if (video != null)
            {
                video.SetFullscreen(VideoSettingsStore.DefaultFullscreen);
                video.SetQuality(VideoSettingsStore.DefaultQuality);
                video.SetResolution(0, 0);   // 跟随系统
            }
            RefreshSettingsControls();
            // Refresh 会从旧存档重读瞄准方式；恢复默认要把它覆盖回出厂值（关面板时统一落盘）。
            _editedAim = true;
            _pendingAimMode = AimSettingsStore.DefaultMode;
            RefreshAimChips();

            if (displayChanges)
                ShowResolutionConfirm(previous);
        }

        /// <summary>接线一条音量滑条：源口径整数 0..100，
        /// 回调里折回 0..1 归一音量喂 AudioService。ValueChanged 只在用户操作时发
        /// （程序设值走 <see cref="SetSliderNoNotify"/>）。</summary>
        void WireVolumeSlider(Stick.Controls.SketchSlider slider, AudioCategory category)
        {
            if (slider == null)
                return;

            slider.ValueChanged += value => AudioService.SetVolume(category, value / 100f);
        }

        void SetQuality(int qualityIndex)
        {
            if (VideoSettingsService.Instance != null)
                VideoSettingsService.Instance.SetQuality(qualityIndex);
            RefreshVideoChips();
        }

        /// <summary>全屏钮：与分辨率切换同一套倒计时确认——全屏切换同样可能黑屏，真变了才弹。</summary>
        void SetFullscreen(bool fullscreen)
        {
            VideoSettingsService video = VideoSettingsService.Instance;
            bool changes = video != null && video.Fullscreen != fullscreen;
            SettingsSnapshot previous = CaptureSettings();

            if (video != null)
                video.SetFullscreen(fullscreen);
            RefreshVideoChips();

            if (changes)
                ShowResolutionConfirm(previous);
        }

        void SetAimMode(AimMode mode)
        {
            _editedAim = true;
            _pendingAimMode = mode;
            RefreshAimChips();
        }

        void RefreshAimChips()
        {
            SetChipSelected(aimPointButton, _pendingAimMode == AimMode.Point);
            SetChipSelected(aimDragButton, _pendingAimMode == AimMode.Drag);
        }

        /// <summary>当前分辨率候选（跟随系统 + 按宽高去重的可用清单，编辑器下通常只有当前档）。</summary>
        static List<(int Width, int Height)> ResolutionChoices()
        {
            var choices = new List<(int Width, int Height)> { (0, 0) };   // 0 = 跟随系统
            foreach (Resolution r in Screen.resolutions)
            {
                var size = (r.width, r.height);
                if (!choices.Contains(size))
                    choices.Add(size);
            }
            return choices;
        }

        (int Width, int Height) _currentResolutionChoice;

        /// <summary>循环切换分辨率：跟随系统 → 候选 1 → … → 候选 N → 回到跟随系统。</summary>
        void CycleResolution()
        {
            var choices = ResolutionChoices();
            int index = choices.IndexOf(_currentResolutionChoice);
            (int Width, int Height) previous = _currentResolutionChoice;
            SettingsSnapshot snapshot = CaptureSettings();
            _currentResolutionChoice = choices[(index + 1) % choices.Count];

            if (_currentResolutionChoice.Width == previous.Width
                && _currentResolutionChoice.Height == previous.Height)
            {
                RefreshVideoChips();
                return;   // 只有一档（编辑器常见）：没有变化就不弹确认
            }

            if (VideoSettingsService.Instance != null)
                VideoSettingsService.Instance.SetResolution(
                    _currentResolutionChoice.Width, _currentResolutionChoice.Height);

            RefreshVideoChips();
            ShowResolutionConfirm(snapshot);
        }

        /// <summary>取当前设置快照：显示三项以服务真值为准（服务缺席时分辨率取本地记录、其余取出厂值）。</summary>
        SettingsSnapshot CaptureSettings()
        {
            VideoSettingsService video = VideoSettingsService.Instance;
            return new SettingsSnapshot
            {
                Width = video != null ? video.ResolutionWidth : _currentResolutionChoice.Width,
                Height = video != null ? video.ResolutionHeight : _currentResolutionChoice.Height,
                Fullscreen = video != null ? video.Fullscreen : VideoSettingsStore.DefaultFullscreen,
                Quality = video != null ? video.QualityIndex : VideoSettingsStore.DefaultQuality,
                PixelScale = PixelScaleService.AppliedUnit,
                Master = GetVolumeOr(AudioCategory.Master),
                Sfx = GetVolumeOr(AudioCategory.Sfx),
                Music = GetVolumeOr(AudioCategory.Music),
                Ambient = GetVolumeOr(AudioCategory.Ambient),
                Aim = _pendingAimMode,
            };
        }

        /// <summary>显示设置变更后弹倒计时确认（分辨率 / 全屏 / 恢复默认共用）：
        /// 15 秒内不保留就自动还原到 <paramref name="previous"/>（防黑屏/超采样锁死）。</summary>
        void ShowResolutionConfirm(SettingsSnapshot previous)
        {
            _settingsPrevious = previous;
            if (resolutionCountdownFill != null)
                resolutionCountdownFill.rectTransform.sizeDelta = new Vector2(ResolutionTrackWidth, 0f);

            if (_modalStack != null)
                _modalStack.Push(resolutionConfirmPanel, onEsc: RevertResolution);
            else if (resolutionConfirmPanel != null)
                resolutionConfirmPanel.SetActive(true);

            // 默认焦点给「保留」：回车即确认；Tab 可在两钮间切换。
            if (EventSystem.current != null && resolutionKeepButton != null)
                EventSystem.current.SetSelectedGameObject(resolutionKeepButton.gameObject);

            StopResolutionCountdown();
            _resolutionCountdown = StartCoroutine(ResolutionCountdownRoutine());
        }

        IEnumerator ResolutionCountdownRoutine()
        {
            float remaining = ResolutionConfirmSeconds;
            while (remaining > 0f)
            {
                remaining -= Time.unscaledDeltaTime;
                if (resolutionCountdownFill != null)
                {
                    float t = Mathf.Clamp01(remaining / ResolutionConfirmSeconds);
                    resolutionCountdownFill.rectTransform.sizeDelta =
                        new Vector2(Mathf.Round(ResolutionTrackWidth * t), 0f);
                }
                yield return null;
            }

            _resolutionCountdown = null;
            RevertResolution();
        }

        void StopResolutionCountdown()
        {
            if (_resolutionCountdown == null)
                return;
            StopCoroutine(_resolutionCountdown);
            _resolutionCountdown = null;
        }

        /// <summary>保留新设置（▶）：关确认框，落盘仍走设置面板关闭时的统一保存。</summary>
        void ConfirmResolution()
        {
            RuntimeUiBuilder.ButtonFeedback(resolutionKeepButton, true, _motion);
            StopResolutionCountdown();
            if (_modalStack != null)
                _modalStack.Pop(resolutionConfirmPanel);
            else if (resolutionConfirmPanel != null)
                resolutionConfirmPanel.SetActive(false);
        }

        /// <summary>还原到变更前（■ / Esc / 倒计时走完）：写回快照里的全部设置并刷新读数。</summary>
        void RevertResolution()
        {
            RuntimeUiBuilder.ButtonFeedback(resolutionRevertButton, true, _motion);
            StopResolutionCountdown();

            SettingsSnapshot previous = _settingsPrevious;
            AudioService.SetVolume(AudioCategory.Master, previous.Master);
            AudioService.SetVolume(AudioCategory.Sfx, previous.Sfx);
            AudioService.SetVolume(AudioCategory.Music, previous.Music);
            AudioService.SetVolume(AudioCategory.Ambient, previous.Ambient);
            _pendingAimMode = previous.Aim;
            ApplyPixelScale(previous.PixelScale);   // 像素比例立即生效并落盘，还原同理

            VideoSettingsService video = VideoSettingsService.Instance;
            if (video != null)
            {
                // 分辨率最后写：它带着最终的全屏态一并下发给引擎。
                video.SetFullscreen(previous.Fullscreen);
                video.SetQuality(previous.Quality);
                video.SetResolution(previous.Width, previous.Height);
            }
            _currentResolutionChoice = (previous.Width, previous.Height);

            if (_modalStack != null)
                _modalStack.Pop(resolutionConfirmPanel);
            else if (resolutionConfirmPanel != null)
                resolutionConfirmPanel.SetActive(false);

            RefreshVolumeSliders();
            RefreshAimChips();
            RefreshVideoChips();
            RefreshPixelScaleChips();
        }

        /// <summary>打开面板时把控件对齐到真实状态（音量 ← AudioService，画质/全屏 ← VideoSettingsService）。</summary>
        void RefreshSettingsControls()
        {
            RefreshVolumeSliders();

            RefreshVideoChips();

            if (!_settingsSaveFailed)
                _pendingAimMode = AimSettingsStore.TryLoad(out AimMode loaded)
                    ? loaded
                    : AimSettingsStore.DefaultMode;
            RefreshAimChips();
            RefreshPixelScaleChips();
        }

        /// <summary>音量四条滑条对齐到 AudioService 的当前值（服务缺席时取出厂值）。</summary>
        void RefreshVolumeSliders()
        {
            SetSliderNoNotify(masterVolumeSlider, GetVolumeOr(AudioCategory.Master));
            SetSliderNoNotify(sfxVolumeSlider, GetVolumeOr(AudioCategory.Sfx));
            SetSliderNoNotify(musicVolumeSlider, GetVolumeOr(AudioCategory.Music));
            SetSliderNoNotify(ambientVolumeSlider, GetVolumeOr(AudioCategory.Ambient));
        }

        static float GetVolumeOr(AudioCategory category)
        {
            if (AudioService.IsAvailable)
                return AudioService.GetVolume(category);

            return category switch
            {
                AudioCategory.Master => AudioSettingsStore.DefaultMasterVolume,
                AudioCategory.Sfx => AudioSettingsStore.DefaultSfxVolume,
                AudioCategory.Music => AudioSettingsStore.DefaultMusicVolume,
                _ => AudioSettingsStore.DefaultAmbientVolume,
            };
        }

        void RefreshVideoChips()
        {
            int quality = VideoSettingsService.Instance != null
                ? VideoSettingsService.Instance.QualityIndex
                : VideoSettingsStore.DefaultQuality;
            bool fullscreen = VideoSettingsService.Instance != null
                ? VideoSettingsService.Instance.Fullscreen
                : VideoSettingsStore.DefaultFullscreen;

            SetChipSelected(qualityHighButton, quality == VideoSettingsStore.QualityHigh);
            SetChipSelected(qualitySmoothButton, quality == VideoSettingsStore.QualitySmooth);
            SetChipSelected(fullscreenOnButton, fullscreen);
            SetChipSelected(fullscreenOffButton, !fullscreen);

            // 分辨率循环钮：标签 = 当前选择（锁定值优先取服务真值，未走服务的刷新路径回落本地记录）。
            int width = VideoSettingsService.Instance != null
                ? VideoSettingsService.Instance.ResolutionWidth : _currentResolutionChoice.Width;
            int height = VideoSettingsService.Instance != null
                ? VideoSettingsService.Instance.ResolutionHeight : _currentResolutionChoice.Height;
            if (VideoSettingsService.Instance != null)
                _currentResolutionChoice = (width, height);
            if (resolutionButton != null && resolutionButton is Stick.Controls.SketchButton sketch
                && sketch.Label != null)
            {
                sketch.Label.text = width > 0 && height > 0
                    ? $"{width}×{height}"
                    : UiStrings.SettingsOptionResolutionFollow;
            }
        }

        /// <summary>编程改值走静默通道：SketchSlider 的 Value01 setter 内部是源 setValue
        /// 语义（不发 Change 信号），不会把「刷新」误当成一次用户输入。</summary>
        static void SetSliderNoNotify(Stick.Controls.SketchSlider slider, float value)
        {
            if (slider == null)
                return;

            slider.Value01 = Mathf.Clamp01(value);
        }

        /// <summary>
        /// 选项块选中态。**theme buttonset_item**（<see cref="Stick.Controls.SketchButtonSet"/>）：当前值换 hot 件——
        /// 更亮面 + 底边下沉的**无彩色**件（theme <c>state="selected"</c> 的映射，语义见控件类注释）。
        /// 画质/窗口模式两组选项一律出 SketchButtonSet
        /// （MenuUiBuilder.BuildSettingsRow），不走 tone Plate 选项钮。
        /// </summary>
        static void SetChipSelected(Button chip, bool selected)
        {
            if (chip == null)
                return;

            if (chip is Stick.Controls.SketchButtonSet set)
                set.Active = selected;   // theme buttonset_item：当前值换 hot 件（无彩色）
        }

    }
}
