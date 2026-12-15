using System.Collections;
using CheckersBrawl.Settings;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace CheckersBrawl.UI
{
    // MainMenuController 的像素比例段：设置页「像素比例」三档选项块的接线，
    // 以及切 3× / 4× 的三道保护——改前可读性警告、应用后倒计时还原、设置卡比画布高时上顶
    // （底部「返回」始终够得着）。
    //
    // 【流程】
    //   · 点 2×：立即生效并落盘；
    //   · 点 3× / 4×：先弹可读性警告（确定 / 取消 / × / Esc），确认才应用并落盘；
    //   · 3× / 4× 应用后弹倒计时卡（与分辨率切换确认同款）：15 秒内不按 ▶ 保留，或按了 ■ / Esc，
    //     就还原到切换前的档并落盘。高倍档会把设置卡裁出画布，这张卡永远居中可见，
    //     是玩家找回设置的保险。
    public sealed partial class MainMenuController
    {
        [Header("像素比例（真接线；3×/4× 先警告、应用后倒计时还原）")]
        [SerializeField] Button pixelScale2Button;
        [SerializeField] Button pixelScale3Button;
        [SerializeField] Button pixelScale4Button;
        [Tooltip("设置卡本体（带标题窗体）。比画布高时由本控制器上顶，让底部的「返回」够得着。")]
        [SerializeField] RectTransform settingsCard;
        [SerializeField] GameObject pixelScaleWarningPanel;
        [SerializeField] Button pixelScaleWarningOkButton;
        [SerializeField] Button pixelScaleWarningCancelButton;
        [SerializeField] Button pixelScaleWarningCloseButton;
        [SerializeField] GameObject pixelScaleConfirmPanel;
        [SerializeField] Button pixelScaleKeepButton;
        [SerializeField] Button pixelScaleRevertButton;
        [SerializeField] Image pixelScaleCountdownFill;

        /// <summary>上次写进设置卡的纵向偏移（NaN = 尚未写过）。</summary>
        float _settingsCardOffsetY = float.NaN;

        /// <summary>警告框里等待确认的目标档。</summary>
        int _pixelScalePending;

        /// <summary>倒计时确认要还原到的档（本次切换之前已应用的档）。</summary>
        int _pixelScalePrevious;

        Coroutine _pixelScaleCountdown;

        /// <summary>烘焙期回写（由 <see cref="Bind"/> 调）。</summary>
        void BindPixelScale(UiScreenBuilder.MainMenuRefs refs)
        {
            pixelScale2Button = refs.PixelScale2Button;
            pixelScale3Button = refs.PixelScale3Button;
            pixelScale4Button = refs.PixelScale4Button;
            settingsCard = refs.SettingsCard;
            pixelScaleWarningPanel = refs.PixelScaleWarningPanel;
            pixelScaleWarningOkButton = refs.PixelScaleWarningOkButton;
            pixelScaleWarningCancelButton = refs.PixelScaleWarningCancelButton;
            pixelScaleWarningCloseButton = refs.PixelScaleWarningCloseButton;
            pixelScaleConfirmPanel = refs.PixelScaleConfirmPanel;
            pixelScaleKeepButton = refs.PixelScaleKeepButton;
            pixelScaleRevertButton = refs.PixelScaleRevertButton;
            pixelScaleCountdownFill = refs.PixelScaleCountdownFill;
        }

        /// <summary>运行期接线：三枚选项块、警告框的三条关闭途径、倒计时卡的两枚图标钮。</summary>
        void WirePixelScale()
        {
            WirePixelScaleChip(pixelScale2Button, 2);
            WirePixelScaleChip(pixelScale3Button, 3);
            WirePixelScaleChip(pixelScale4Button, 4);
            WirePixelScaleButton(pixelScaleWarningOkButton, ConfirmPixelScaleWarning);
            WirePixelScaleButton(pixelScaleWarningCancelButton, CancelPixelScaleWarning);
            WirePixelScaleButton(pixelScaleWarningCloseButton, CancelPixelScaleWarning);
            WirePixelScaleButton(pixelScaleKeepButton, KeepPixelScale);
            WirePixelScaleButton(pixelScaleRevertButton, RevertPixelScale);

            if (pixelScaleWarningPanel != null)
                pixelScaleWarningPanel.SetActive(false);
            if (pixelScaleConfirmPanel != null)
                pixelScaleConfirmPanel.SetActive(false);
        }

        /// <summary>监听用 lambda 捕获：按钮与本控制器同生同灭，组件销毁时随之失效，无需手动退订。</summary>
        void WirePixelScaleButton(Button button, System.Action action)
        {
            if (button == null)
                return;

            button.onClick.AddListener(() =>
            {
                RuntimeUiBuilder.ButtonFeedback(button, true, _motion);
                action();
            });
        }

        void WirePixelScaleChip(Button chip, int scale)
        {
            if (chip == null)
                return;

            chip.onClick.AddListener(() =>
            {
                RuntimeUiBuilder.ButtonFeedback(chip, true, _motion);
                OnPixelScaleChipClicked(scale);
            });
        }

        /// <summary>点选项块：2× 立即生效；3× / 4× 先弹可读性警告，确认后才应用。</summary>
        void OnPixelScaleChipClicked(int scale)
        {
            if (!PixelScaleStore.IsSelectable(scale) || scale == PixelScaleService.AppliedUnit)
            {
                RefreshPixelScaleChips();   // 点的就是当前档：无事可做，选中态对齐真值
                return;
            }

            if (!PixelScaleStore.NeedsReadabilityWarning(scale))
            {
                ApplyPixelScale(scale);
                return;
            }

            // 3× / 4×：先警告。选中态不动（仍指向当前档），取消时控件自然停在原值。
            _pixelScalePending = scale;
            _pixelScalePrevious = PixelScaleService.AppliedUnit;
            if (_modalStack != null)
                _modalStack.Push(pixelScaleWarningPanel, onEsc: CancelPixelScaleWarning);
            else if (pixelScaleWarningPanel != null)
                RuntimeUiBuilder.OpenPanel(pixelScaleWarningPanel, _motion);
        }

        /// <summary>警告框「确定」：应用新档并立即落盘，再套倒计时还原。</summary>
        void ConfirmPixelScaleWarning()
        {
            ClosePixelScaleWarning();
            ApplyPixelScale(_pixelScalePending);
            ShowPixelScaleConfirm();
        }

        /// <summary>警告框「取消」/ × / Esc：什么都没改，控件回到原值。</summary>
        void CancelPixelScaleWarning()
        {
            ClosePixelScaleWarning();
            RefreshPixelScaleChips();
        }

        void ClosePixelScaleWarning()
        {
            if (_modalStack != null)
                _modalStack.Pop(pixelScaleWarningPanel);
            else if (pixelScaleWarningPanel != null)
                RuntimeUiBuilder.ClosePanel(pixelScaleWarningPanel, _motion);
        }

        /// <summary>
        /// 高倍档应用后的倒计时确认（与分辨率确认同口径）：15 秒内不保留就自动还原。
        /// 卡居中 140×56，任何档位下都整张在画布内。
        /// </summary>
        void ShowPixelScaleConfirm()
        {
            if (pixelScaleConfirmPanel == null)
                return;

            if (pixelScaleCountdownFill != null)
                pixelScaleCountdownFill.rectTransform.sizeDelta = new Vector2(ResolutionTrackWidth, 0f);

            if (_modalStack != null)
                _modalStack.Push(pixelScaleConfirmPanel, onEsc: RevertPixelScale);
            else
                pixelScaleConfirmPanel.SetActive(true);

            // 默认焦点给「保留」：回车即确认；Tab 可在两钮间切换。
            if (EventSystem.current != null && pixelScaleKeepButton != null)
                EventSystem.current.SetSelectedGameObject(pixelScaleKeepButton.gameObject);

            StopPixelScaleCountdown();
            _pixelScaleCountdown = StartCoroutine(PixelScaleCountdownRoutine());
        }

        IEnumerator PixelScaleCountdownRoutine()
        {
            float remaining = ResolutionConfirmSeconds;
            while (remaining > 0f)
            {
                remaining -= Time.unscaledDeltaTime;
                if (pixelScaleCountdownFill != null)
                {
                    float t = Mathf.Clamp01(remaining / ResolutionConfirmSeconds);
                    pixelScaleCountdownFill.rectTransform.sizeDelta =
                        new Vector2(Mathf.Round(ResolutionTrackWidth * t), 0f);
                }
                yield return null;
            }

            _pixelScaleCountdown = null;
            RevertPixelScale();
        }

        void StopPixelScaleCountdown()
        {
            if (_pixelScaleCountdown == null)
                return;
            StopCoroutine(_pixelScaleCountdown);
            _pixelScaleCountdown = null;
        }

        /// <summary>保留新档（▶）：关确认卡。新档在应用时已经落盘。</summary>
        void KeepPixelScale()
        {
            StopPixelScaleCountdown();
            ClosePixelScaleConfirm();
        }

        /// <summary>还原上一档（■ / Esc / 倒计时走完）：应用上一档并立即落盘。</summary>
        void RevertPixelScale()
        {
            StopPixelScaleCountdown();
            ClosePixelScaleConfirm();
            ApplyPixelScale(_pixelScalePrevious);
        }

        void ClosePixelScaleConfirm()
        {
            if (_modalStack != null)
                _modalStack.Pop(pixelScaleConfirmPanel);
            else if (pixelScaleConfirmPanel != null)
                RuntimeUiBuilder.ClosePanel(pixelScaleConfirmPanel, _motion);
        }

        /// <summary>应用一个档位：立即重应用 + 落盘 + 刷新选项块。恢复默认也走这里。</summary>
        void ApplyPixelScale(int scale)
        {
            _pixelScaleSavePending = !PixelScaleService.ApplyAndSave(scale);
            RefreshPixelScaleChips();
        }

        /// <summary>像素比例选项块对齐到已应用的档（真源 <see cref="PixelScaleService.AppliedUnit"/>）。</summary>
        void RefreshPixelScaleChips()
        {
            int scale = PixelScaleService.AppliedUnit;
            SetChipSelected(pixelScale2Button, scale == 2);
            SetChipSelected(pixelScale3Button, scale == 3);
            SetChipSelected(pixelScale4Button, scale == 4);
        }

        /// <summary>
        /// 设置卡按 <see cref="SettingsCardRules"/> 落位：比画布高时（3× / 4× 档，或窗口很小）整体上顶，
        /// 底部的「恢复默认 / 返回」始终够得着。每帧比对、变了才写；面板关着时照常算，
        /// 打开的第一帧就已经落位。
        /// </summary>
        void LateUpdate()
        {
            RectTransform card = settingsCard;
            RectTransform viewport = settingsPanel != null ? settingsPanel.transform as RectTransform : null;
            if (card == null || viewport == null)
                return;

            float viewportHeight = viewport.rect.height;
            if (viewportHeight <= 1f)
                return;   // 画布尺寸还没就绪：不动，下一帧再算

            float offsetY = SettingsCardRules.VerticalOffset(card.rect.height, viewportHeight);
            if (Mathf.Approximately(offsetY, _settingsCardOffsetY))
                return;

            _settingsCardOffsetY = offsetY;
            Vector2 position = card.anchoredPosition;
            position.y = offsetY;
            card.anchoredPosition = position;
        }
    }
}
