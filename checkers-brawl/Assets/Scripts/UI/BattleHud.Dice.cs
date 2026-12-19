using CheckersBrawl.Battle;
using CheckersBrawl.Roguelike;
using CheckersBrawl.UI.Skin;
using CheckersBrawl.UI.Stick.Controls;
using UnityEngine;
using UnityEngine.UI;

namespace CheckersBrawl.UI
{
    public sealed partial class BattleHud
    {
        void UpdateRoll()
        {
            if (_rollPanel != null && _rollPanel.gameObject.activeSelf)
            {
                float remaining = _rollUntil - Time.unscaledTime;
                if (remaining <= 0) _rollPanel.gameObject.SetActive(false);
                else if (_rollIcon.enabled)
                {
                    float progress = Mathf.Clamp01((1.6f - remaining) / 0.48f);
                    int frame = Mathf.FloorToInt(8f * progress * (2f - progress));
                    _rollIcon.sprite = BattleApi.DieIcon(_rollKind, frame) ?? UiIcons.Die(_rollKind);
                }
            }
        }

        RectTransform _rollPanel;
        TMPro.TextMeshProUGUI _rollText;
        float _rollUntil;
        Image _rollIcon;
        DieKind _rollKind;

        void ShowRoll(DieRoll result)
        {
            var roll = result.First;
            if (weaponPanelRoot == null) return;
            if (_rollPanel == null)
            {
                _rollPanel = UiKit.CreatePanel("DiceResult", weaponPanelRoot.transform.parent,
                    Vector2.zero, Vector2.zero, new Vector2(6, 8), new Vector2(156, 26));
                _rollPanel.gameObject.AddComponent<CanvasGroup>().blocksRaycasts = false;
                _rollText = UiKit.CreateText("Result", _rollPanel, "", UiSkin.Font.Body,
                    TMPro.TextAlignmentOptions.Center, Color.white, null);
                UiKit.Stretch(_rollText.rectTransform);
                var icon = UiKit.CreateRect("Die", _rollPanel);
                UiKit.SetAnchored(icon, new Vector2(0, 0.5f), new Vector2(20, 20), new Vector2(4, 0));
                _rollIcon = icon.gameObject.AddComponent<Image>();
                _rollIcon.raycastTarget = false;
            }
            _rollKind = roll.Kind;
            _rollIcon.sprite = BattleApi.DieIcon(roll.Kind) ?? UiIcons.Die(roll.Kind);
            _rollIcon.enabled = _rollIcon.sprite != null;
            _rollText.rectTransform.offsetMin = new Vector2(_rollIcon.enabled ? 24 : 0, 0);
            string Result(DieFace face) => $"{DieLabel(face.Kind)}  {face.Value}"
                + (face.IsDud ? " 落空" : face.IsMaximum ? " ×2" : "") + (face.GrantsBonus ? " +锚" : "");
            bool paired = result.Second.HasValue;
            _rollPanel.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, paired ? 292 : 180);
            _rollText.color = roll.IsMaximum || roll.GrantsBonus || result.Second?.IsMaximum == true || result.Second?.GrantsBonus == true
                ? new Color32(225, 184, 95, 255) : Color.white;
            _rollText.text = result.Second is DieFace partner
                ? $"{Result(roll)}    +    {Result(partner)}"
                : Result(roll);
            _rollPanel.gameObject.SetActive(true);
            _rollUntil = Time.unscaledTime + 1.6f;
        }

        readonly Image[] _diceIcons = new Image[(int)DieKind.Percentile + 1];
        readonly SketchButton[] _diceButtons = new SketchButton[(int)DieKind.Percentile + 1];

        static string DieLabel(DieKind kind) => kind == DieKind.Percentile ? "D%" : kind.ToString();

        SketchButton _pairPrompt;
        readonly SketchButton[] _setTabs = new SketchButton[3];
        readonly int[] _setIds = new int[3];

        void RefreshSetTabs(bool pairing)
        {
            var sets = BattleApi.DiceSets;
            var current = BattleApi.CurrentDiceSet;
            bool show = !pairing && current != null && sets.Count > 1;
            int selected = 0;
            if (show)
                for (int i = 0; i < sets.Count; i++)
                    if (sets[i] == current) selected = i;

            bool carousel = sets.Count > 2;
            for (int i = 0; i < _setTabs.Length; i++)
            {
                var tab = _setTabs[i];
                if (!show || (!carousel && i == 2))
                {
                    if (tab != null) tab.gameObject.SetActive(false);
                    continue;
                }
                if (tab == null)
                {
                    int index = i;
                    tab = _setTabs[i] = SketchButton.Create(weaponPanelRoot.transform, "DiceSet" + i,
                        Vector2.up, Vector2.zero, new Vector2(2 + 147 * i, 28), new Vector2(145, 20),
                        SketchButton.LabelOf(weaponButtons[0]).font, "", UiSkin.Font.Body);
                    tab.onClick.AddListener(() => BattleApi.SwitchDiceSet(_setIds[index]));
                }
                bool side = carousel && i != 1;
                var rect = (RectTransform)tab.transform;
                rect.anchoredPosition = new Vector2(carousel ? (i == 0 ? 2 : i == 1 ? 76 : 222) : 2 + i * 147, 28);
                rect.sizeDelta = new Vector2(side ? 72 : carousel ? 144 : 145, 20);
                var bag = carousel ? sets[(selected + i - 1 + sets.Count) % sets.Count] : sets[i];
                _setIds[i] = bag.InstanceId;
                tab.gameObject.SetActive(true);
                tab.Sticky = bag == current;
                string mode = bag.CanPair ? "双骰" : "单骰";
                if (bag.HasBranch(RoguelikeCatalog.LoadedDiceBranch)) mode = "灌铅" + mode;
                string name = $"骰组 {bag.DiceSetNumber}";
                UiTextUtil.SetText(tab.Label, side ? (i == 0 ? "< " + name : name + " >")
                    : $"{name}   {mode}   余 {bag.AmmoRemaining}");
            }
        }

        void RefreshDice()
        {
            if (weaponPanelRoot == null || weaponButtons == null || weaponButtons.Length == 0) return;
            var choice = BattleApi.SelectedDie;
            bool pairing = choice != null && choice.NeedsPartner;
            RefreshSetTabs(pairing);
            if (pairing && _pairPrompt == null)
            {
                _pairPrompt = SketchButton.Create(weaponPanelRoot.transform, "CancelPair", Vector2.up, Vector2.zero,
                    new Vector2(2, 28), new Vector2(292, 20), SketchButton.LabelOf(weaponButtons[0]).font,
                    "", UiSkin.Font.Body);
                _pairPrompt.onClick.AddListener(() => BattleApi.CancelPair());
            }
            if (_pairPrompt != null)
            {
                _pairPrompt.gameObject.SetActive(pairing);
                if (pairing) UiTextUtil.SetText(_pairPrompt.Label, $"已选 {DieLabel(choice.Kind)}    选第二颗    点此取消");
            }
            bool any = BattleApi.CurrentDiceSet != null;

            for (int i = 0; i < _diceButtons.Length; i++)
            {
                var kind = (DieKind)i;
                var button = _diceButtons[i];
                if (!any)
                {
                    if (button != null) button.gameObject.SetActive(false);
                    continue;
                }
                if (button == null)
                {
                    var label = SketchButton.LabelOf(weaponButtons[0]);
                    if (label == null) return;
                    button = _diceButtons[i] = SketchButton.Create(weaponPanelRoot.transform, "Die_" + kind,
                        Vector2.up, Vector2.zero, new Vector2(2 + 40 * i, 2), new Vector2(38, RackSlotHeight),
                        label.font, DieLabel(kind), UiSkin.Font.Tiny);
                    button.onClick.AddListener(() => BattleApi.SelectDie(kind));
                    var sprite = BattleApi.DieIcon(kind) ?? UiIcons.Die(kind);
                    if (sprite != null)
                    {
                        // 与武器槽同口径：上 20×20 居中像素图标（y=3..23），下单行读数（y=23..34），避开底边阴影。
                        var icon = UiKit.CreateRect("DieIcon", button.transform);
                        UiKit.PlaceTopLeft(icon, 9f, 3f, new Vector2(20f, 20f));
                        var image = _diceIcons[i] = icon.gameObject.AddComponent<Image>();
                        image.raycastTarget = false;
                        image.preserveAspect = true;
                        image.sprite = sprite;
                        var text = SketchButton.LabelOf(button);
                        UiKit.PlaceTopLeft(text.rectTransform, 1f, 23f, new Vector2(36f, 11f));
                        text.alignment = TMPro.TextAlignmentOptions.Center;
                        text.enableWordWrapping = false;
                        text.overflowMode = TMPro.TextOverflowModes.Overflow;
                    }
                }
                int count = pairing ? BattleApi.PartnerCount(choice, kind) : BattleApi.DiceCount(kind);
                button.gameObject.SetActive(true);
                button.interactable = count != 0;
                bool hasIcon = _diceIcons[i] != null;
                if (hasIcon) _diceIcons[i].color = count > 0 ? Color.white : new Color(1, 1, 1, 0.33f);
                var face = SketchButton.LabelOf(button);
                UiTextUtil.SetText(face, $"{DieLabel(kind)}×{count}");
                if (count == 0 && button.transform.Find("LabelShadow") is RectTransform shadow)
                {
                    shadow.anchorMin = face.rectTransform.anchorMin;
                    shadow.anchorMax = face.rectTransform.anchorMax;
                    shadow.pivot = face.rectTransform.pivot;
                    shadow.sizeDelta = face.rectTransform.sizeDelta;
                    shadow.anchoredPosition = face.rectTransform.anchoredPosition + new Vector2(1, -1);
                    if (shadow.TryGetComponent(out TMPro.TextMeshProUGUI shadowText))
                    {
                        shadowText.alignment = face.alignment;
                        shadowText.enableWordWrapping = false;
                        shadowText.overflowMode = face.overflowMode;
                        UiTextUtil.SetText(shadowText, face.text);
                    }
                }
            }
        }
    }
}
