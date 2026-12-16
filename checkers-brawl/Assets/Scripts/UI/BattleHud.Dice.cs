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
        const float RollSeconds = 1.6f;
        RectTransform _rollPanel;
        TMPro.TextMeshProUGUI _rollText, _rollSecondText, _rollBill;
        float _rollUntil, _rollWidth;
        Image _rollIcon, _rollSecondIcon;
        DieRoll _visibleRoll;

        void UpdateRoll()
        {
            if (_rollPanel == null || !_rollPanel.gameObject.activeSelf) return;
            float remaining = _rollUntil - Time.unscaledTime;
            if (remaining <= 0 || (_panelVisible && BattleApi.Selection.IsSelectedIdle))
            {
                _rollPanel.gameObject.SetActive(false);
                return;
            }
            FitDiceResult();
            float progress = Mathf.Clamp01((RollSeconds - remaining) / 0.48f);
            int frame = Mathf.Min(7, Mathf.FloorToInt(8f * progress * (2f - progress)));
            if (_rollIcon.enabled) _rollIcon.sprite = BattleApi.DieIcon(_visibleRoll.First.Kind, frame);
            if (_rollSecondIcon.enabled && _visibleRoll.Second is DieFace second)
                _rollSecondIcon.sprite = BattleApi.DieIcon(second.Kind, frame);
        }

        void ShowRoll(DieRoll result)
        {
            if (weaponPanelRoot == null) return;
            if (_rollPanel == null)
            {
                _rollPanel = UiKit.CreatePanel("DiceResult", weaponPanelRoot.transform.parent,
                    Vector2.zero, Vector2.zero, new Vector2(6f, 8f), Vector2.zero);
                var gate = _rollPanel.gameObject.AddComponent<CanvasGroup>();
                gate.blocksRaycasts = gate.interactable = false;
                TMPro.TextMeshProUGUI Text(string name, int size)
                {
                    var label = UiKit.CreateText(name, _rollPanel, "", size,
                        TMPro.TextAlignmentOptions.MidlineLeft, PixelSkin.PaperWhite, null, wrap: false);
                    label.raycastTarget = false;
                    return label;
                }
                Image Icon(string name)
                {
                    var image = UiKit.CreateRect(name, _rollPanel).gameObject.AddComponent<Image>();
                    image.raycastTarget = false;
                    return image;
                }
                _rollText = Text("Result", UiSkin.Font.Body);
                _rollSecondText = Text("SecondResult", UiSkin.Font.Body);
                _rollBill = Text("DiceCost", UiSkin.Font.Hint);
                _rollIcon = Icon("Die");
                _rollSecondIcon = Icon("SecondDie");
            }
            _visibleRoll = result;
            ApplyFace(result.First, _rollText, _rollIcon);
            bool paired = result.Second is DieFace;
            _rollSecondText.gameObject.SetActive(paired);
            _rollSecondIcon.gameObject.SetActive(paired);
            if (result.Second is DieFace partner) ApplyFace(partner, _rollSecondText, _rollSecondIcon);
            var cost = result.Cost;
            _rollBill.text = cost.WeaponDestroyed ? "骰组耗尽 · 组与升级已移除"
                : cost.FreeByRule ? $"永动免扣 · 组余 {cost.AmmoRemainingAfter}"
                : $"本次扣 {(paired ? 2 : 1)} 颗 · 组余 {cost.AmmoRemainingAfter}";
            _rollPanel.SetAsLastSibling();
            _rollPanel.gameObject.SetActive(true);
            _rollUntil = Time.unscaledTime + RollSeconds;
            FitDiceResult(force: true);
        }

        static void ApplyFace(DieFace face, TMPro.TextMeshProUGUI label, Image icon)
        {
            icon.sprite = BattleApi.DieIcon(face.Kind);
            icon.enabled = icon.sprite != null;
            string result = face.IsDud ? "落空" : face.IsMaximum ? $"{face.Value}×2" : face.Value.ToString();
            label.text = $"{DieLabel(face.Kind)}  {result}" + (face.GrantsBonus ? " +锚" : "");
            label.color = face.IsMaximum || face.GrantsBonus ? new Color32(225, 184, 95, 255) : PixelSkin.PaperWhite;
        }

        internal static Vector2 DiceResultSize(float width, bool paired)
        {
            float w = Mathf.Max(1f, Mathf.Floor(Mathf.Min(paired ? 224f : 156f, width - 12f)));
            return new Vector2(w, paired && w < 212f ? 67f : 43f);
        }

        void FitDiceResult(bool force = false)
        {
            float width = FieldSize.x;
            if (!force && width == _rollWidth) return;
            _rollWidth = width;
            bool paired = _visibleRoll.Second.HasValue;
            var size = DiceResultSize(width, paired);
            bool stacked = paired && size.y > 43f;
            _rollPanel.sizeDelta = size;
            float lane = paired && !stacked ? Mathf.Floor(size.x * .5f) : size.x;
            void Line(Image icon, TMPro.TextMeshProUGUI label, float left, float top)
            {
                Vector2 nativeSize = icon.enabled ? icon.sprite.rect.size : Vector2.zero;
                UiKit.PlaceTopLeft(icon.rectTransform, left + 5f, top, nativeSize);
                float labelLeft = icon.enabled ? 9f + nativeSize.x : 6f;
                UiKit.PlaceTopLeft(label.rectTransform, left + labelLeft, top + 2f,
                    new Vector2(Mathf.Max(1f, lane - labelLeft - 4f), 16f));
            }
            Line(_rollIcon, _rollText, 0, 3f);
            if (paired) Line(_rollSecondIcon, _rollSecondText, stacked ? 0 : lane, stacked ? 27f : 3f);
            UiKit.PlaceTopLeft(_rollBill.rectTransform, 6f, stacked ? 50f : 26f, new Vector2(size.x - 12f, 15f));
        }

        readonly Image[] _diceIcons = new Image[(int)DieKind.Percentile + 1];
        readonly SketchButton[] _diceButtons = new SketchButton[(int)DieKind.Percentile + 1];
        SketchButton _pairPrompt;
        CanvasGroup _pairPromptGate;
        readonly SketchButton[] _setTabs = new SketchButton[3];
        readonly CanvasGroup[] _setGates = new CanvasGroup[3];
        readonly int[] _setIds = new int[3];

        static string DieLabel(DieKind kind) => kind == DieKind.Percentile ? "D%" : kind.ToString();

        internal static string DescribeDie(DieKind kind, int setNumber, int group, int available,
            bool loaded, bool upgradedPair, bool pairing, bool free) =>
            BuildDieHint(kind, setNumber, group, available, loaded, upgradedPair, pairing, free, compact: false);

        internal static string DescribeCompactDie(DieKind kind, int setNumber, int group, int available,
            bool loaded, bool upgradedPair, bool pairing, bool free) =>
            BuildDieHint(kind, setNumber, group, available, loaded, upgradedPair, pairing, free, compact: true);

        static string BuildDieHint(DieKind kind, int setNumber, int group, int available,
            bool loaded, bool upgradedPair, bool pairing, bool free, bool compact)
        {
            DieFace low = DieFace.Resolve(kind, 1, loaded);
            DieFace high = DieFace.Resolve(kind, low.Sides, loaded);
            string effect = kind == DieKind.Percentile ? "随机伤一枚活棋，含自己与队友。"
                : "投掷爆炸，点数是伤害上限。";
            int bonusAt = 1;
            if (loaded)
                while (!DieFace.Resolve(kind, bonusAt, true).GrantsBonus) bonusAt++;
            string roll = $"满面×2（{high.Score}）；" + (low.IsDud ? "掷1落空。" : $"灌铅：1有效，{bonusAt}+加重锚。");
            bool pair = upgradedPair && group >= 2;
            int spends = pair ? 2 : 1;
            string pick = pairing ? "是第二颗" : pair ? "先选两颗" : upgradedPair ? "余1，改投单颗" : "选一颗";
            string bill = free ? "永动免扣" : $"确认扣{spends}颗";
            bool depleted = !free && group <= spends;
            if (!compact)
            {
                string last = depleted ? "\n本次耗尽，骰组连同升级消失。" : "";
                return $"{effect}\n{roll}\n组{setNumber}余{group} · 本格×{available} · {pick}，{bill}。{last}";
            }

            string use = kind == DieKind.Percentile ? "随机伤1枚活棋，含自己与队友" : "点数是爆炸伤害上限";
            string odds = $"满面×2（{high.Score}） · " + (low.IsDud ? "掷1落空" : "1有效");
            string amount = $"组{setNumber}余{group}";
            if (available != group) amount += $" · 本格×{available}";
            string stock = loaded
                ? $"灌铅 {bonusAt}+加重锚" + (available == group ? " · " : "\n") + amount
                : amount;
            string action = upgradedPair && group == 1 ? "改投单颗" : pick;
            string warning = depleted ? "\n骰组连同升级消失" : "";
            return $"{use}\n{odds}\n{stock}\n{action}，{bill}{warning}";
        }

        static bool DiceFreeByFrame()
        {
            var selection = BattleApi.Selection.Unit;
            int id = BattleApi.RunPieceId(selection);
            var run = RoguelikeRunApi.HasPlayerRun ? RoguelikeRunApi.Run : null;
            if (id == 0 || run == null) return false;
            for (int i = 0; i < run.Pieces.Count; i++)
                if (run.Pieces[i].Id == id)
                    return run.TryGetSlotEffects(i, out var effects) && effects.NoAmmoConsume;
            return false;
        }

        static string DiceBranches(WeaponInstanceState bag)
        {
            bool loaded = bag.HasBranch(RoguelikeCatalog.LoadedDiceBranch);
            bool doubleRoll = bag.HasBranch(RoguelikeCatalog.DoubleRollBranch);
            string mode = doubleRoll ? (bag.CanPair ? "双掷" : "余1单掷") : "单掷";
            return loaded ? "灌铅 · " + mode : mode;
        }

        bool HasDiceControls => BattleApi.CurrentDiceSet != null &&
            ((BattleApi.SelectedDie?.NeedsPartner ?? false) || BattleApi.DiceSets.Count > 1);

        void BindDiceHover(SketchButton button, string title, System.Func<string> description,
            System.Func<string> compactDescription = null)
        {
            var hover = button.gameObject.AddComponent<BattleWeaponHover>();
            hover.BindAction(button, title, description, _canvasRect, _fieldViewport, compactDescription);
        }

        SketchButton CreateDiceControl(string name, TMPro.TMP_FontAsset font, out CanvasGroup gate)
        {
            var button = SketchButton.Create(weaponPanelRoot.transform, name, Vector2.up, Vector2.up,
                Vector2.zero, new Vector2(40f, 14f), font, "", UiSkin.Font.Tiny);
            gate = button.gameObject.AddComponent<CanvasGroup>();
            // 和库存翻页同理：留着图元注册。翻页/配对切态的首帧也要能命中，不漏到 Plate。
            button.image.canvasRenderer.cullTransparentMesh = false;
            var label = button.Label.rectTransform;
            UiKit.Stretch(label);
            label.offsetMin = new Vector2(2f, 1f);
            label.offsetMax = new Vector2(-2f, -1f);
            return button;
        }

        string DescribeSelectedDie(DieKind kind, bool compact = false)
        {
            var bag = BattleApi.CurrentDiceSet;
            if (bag == null) return "";
            var choice = BattleApi.SelectedDie;
            bool pairing = choice != null && choice.NeedsPartner;
            int count = pairing ? BattleApi.PartnerCount(choice, kind) : bag.DiceCount(kind);
            return BuildDieHint(kind, bag.DiceSetNumber, bag.AmmoRemaining, count,
                bag.HasBranch(RoguelikeCatalog.LoadedDiceBranch), bag.HasBranch(RoguelikeCatalog.DoubleRollBranch),
                pairing, DiceFreeByFrame(), compact);
        }

        string DescribeSet(int index)
        {
            foreach (var bag in BattleApi.DiceSets)
                if (bag.InstanceId == _setIds[index])
                    return $"骰组 {bag.DiceSetNumber} · {DiceBranches(bag)} · 共余 {bag.AmmoRemaining} 颗。\n点此切换，不消耗。";
            return "";
        }

        void RefreshSetTabs(bool pairing, TMPro.TMP_FontAsset font)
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
                    if (tab != null) SetRackArrow(tab, _setGates[i], false, false);
                    continue;
                }
                if (tab == null)
                {
                    int index = i;
                    tab = _setTabs[i] = CreateDiceControl("DiceSet" + i, font, out _setGates[i]);
                    tab.onClick.AddListener(() => BattleApi.SwitchDiceSet(_setIds[index]));
                    BindDiceHover(tab, "切换骰组", () => DescribeSet(index));
                }
                var bag = carousel ? sets[(selected + i - 1 + sets.Count) % sets.Count] : sets[i];
                _setIds[i] = bag.InstanceId;
                tab.Sticky = bag == current;
                SetRackArrow(tab, _setGates[i], true, true);
            }
        }

        // 与字段栏共用真实宽度。配对时替换同一行，多组不会在狭窄画幅把控件顶到小地图上。
        void FitDiceControls(float width)
        {
            const float top = 28f, height = 14f;
            if (_pairPrompt != null)
                UiKit.PlaceTopLeft((RectTransform)_pairPrompt.transform, 5f, top, new Vector2(width - 10f, height));
            if (!HasDiceControls) return;
            var choice = BattleApi.SelectedDie;
            if (choice?.NeedsPartner == true && _pairPrompt != null)
            {
                UiTextUtil.SetText(_pairPrompt.Label, width < 155f ? $"{DieLabel(choice.Kind)} · 取消配对"
                    : $"已选 {DieLabel(choice.Kind)}  ·  选第二颗  /  点此取消");
                return;
            }

            var sets = BattleApi.DiceSets;
            int tabs = Mathf.Min(sets.Count, _setTabs.Length);
            if (tabs < 2) return;
            float stride = Mathf.Floor((width - 10f) / tabs);
            for (int i = 0; i < tabs; i++)
            {
                var tab = _setTabs[i];
                if (tab == null || !_setGates[i].blocksRaycasts) continue;
                UiKit.PlaceTopLeft((RectTransform)tab.transform, 5f + i * stride, top,
                    new Vector2(stride - 2f, height));
                foreach (var bag in sets)
                {
                    if (bag.InstanceId != _setIds[i]) continue;
                    string name = stride < 64f ? $"组{bag.DiceSetNumber}" : $"组{bag.DiceSetNumber} · 余{bag.AmmoRemaining}";
                    if (stride >= 130f) name += $" · {DiceBranches(bag)}";
                    if (tabs > 2 && i != 1) name = i == 0 ? "<" + name : name + ">";
                    UiTextUtil.SetText(tab.Label, name);
                    break;
                }
            }
        }

        void LayoutDieRackItem(RectTransform slot, Button button)
        {
            float labelLeft = 3f;
            if (slot.Find("DieIcon") is RectTransform icon && icon.TryGetComponent<Image>(out var image)
                && image.sprite != null)
            {
                Vector2 pixels = image.sprite.rect.size;
                UiKit.PlaceTopLeft(icon, 2f, Mathf.Floor((slot.rect.height - pixels.y) * .5f), pixels);
                labelLeft = 4f + pixels.x;
            }

            // 两行各是原生 8px 字的 12px 行框，不借用图标列的透明边。
            float labelTop = Mathf.Floor((slot.rect.height - 26f) * .5f);
            var labelSize = new Vector2(slot.rect.width - labelLeft - 2f, 26f);
            if (SketchButton.LabelOf(button) is TMPro.TextMeshProUGUI face)
                UiKit.PlaceTopLeft(face.rectTransform, labelLeft, labelTop, labelSize);
            if (slot.Find("LabelShadow") is RectTransform shadow)
                UiKit.PlaceTopLeft(shadow, labelLeft + 1f, labelTop + 1f, labelSize);
        }

        void RefreshDice()
        {
            if (weaponPanelRoot == null || weaponButtons == null || weaponButtons.Length == 0) return;
            var font = SketchButton.LabelOf(weaponButtons[0])?.font;
            var choice = BattleApi.SelectedDie;
            bool pairing = choice?.NeedsPartner == true;
            RefreshSetTabs(pairing, font);
            bool any = BattleApi.CurrentDiceSet != null;
            if (any && _pairPrompt == null)
            {
                _pairPrompt = CreateDiceControl("CancelPair", font, out _pairPromptGate);
                _pairPrompt.onClick.AddListener(() => BattleApi.CancelPair());
                BindDiceHover(_pairPrompt, "取消双骰配对", () => "第一颗只做选择，尚未扣骰。取消后保留骰组和全部余量。");
            }
            if (_pairPrompt != null) SetRackArrow(_pairPrompt, _pairPromptGate, pairing, pairing);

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
                    button = _diceButtons[i] = SketchButton.Create(weaponPanelRoot.transform, "Die_" + kind,
                        Vector2.up, Vector2.up, Vector2.zero, new Vector2(RackDiceSlot, 32f),
                        font, DieLabel(kind), UiSkin.Font.Tiny);
                    button.onClick.AddListener(() => BattleApi.SelectDie(kind));
                    BindDiceHover(button, kind == DieKind.Percentile ? "D% · 百分骰" : $"{DieLabel(kind)} · 赌徒骰组",
                        () => DescribeSelectedDie(kind), () => DescribeSelectedDie(kind, compact: true));
                    var sprite = BattleApi.DieIcon(kind);
                    if (sprite != null)
                    {
                        var icon = UiKit.CreateRect("DieIcon", button.transform);
                        var image = _diceIcons[i] = icon.gameObject.AddComponent<Image>();
                        image.raycastTarget = false;
                        image.sprite = sprite;
                    }
                }
                int count = pairing ? BattleApi.PartnerCount(choice, kind) : BattleApi.DiceCount(kind);
                button.gameObject.SetActive(true);
                button.interactable = count > 0;
                bool hasIcon = _diceIcons[i] != null;
                if (hasIcon) _diceIcons[i].color = count > 0 ? Color.white : new Color(1, 1, 1, 0.33f);
                var face = SketchButton.LabelOf(button);
                UiTextUtil.SetText(face, $"{DieLabel(kind)}\n×{count}");
                if (count == 0 && button.transform.Find("LabelShadow") is RectTransform shadow)
                    UiTextUtil.SetText(shadow.GetComponent<TMPro.TextMeshProUGUI>(), face.text);
            }
        }
    }
}
