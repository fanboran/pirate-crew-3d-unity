using CheckersBrawl.Data.Levels;
using System;
using CheckersBrawl.Battle.Levels;
using CheckersBrawl.Battle;
using CheckersBrawl.Roguelike;
using CheckersBrawl.UI.Controls;
using CheckersBrawl.UI.Skin;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CheckersBrawl.UI
{
    /// <summary>战役页只编排舞台；预览不会改变出战、物品或路线归属。保留原堆栈作为小视口落位。</summary>
    public sealed partial class LevelSelectController
    {
        static readonly Color32 Navy = new Color32(21, 23, 32, 255);
        static readonly Color32 Slate = new Color32(33, 37, 50, 255);
        static readonly Color32 Seam = new Color32(67, 76, 94, 255);
        static readonly Color32 Dim = new Color32(171, 185, 202, 255);
        static readonly Color32 Frost = new Color32(130, 214, 232, 255);
        static readonly Color32 Brass = new Color32(244, 196, 112, 255);

        RectTransform _manifest, _lobby, _actions, _wall, _rule, _bottomRule, _inset, _squadBackground;
        TextMeshProUGUI _name, _mode, _tip, _chapter;
        RectTransform _manifestScroll;
        Image _manifestPlate;
        Sprite _manifestWindow;
        Vector2 _manifestOffsetMin, _manifestOffsetMax;
        readonly string[] _expeditionHints = new string[3];
        RawImage _vista;
        readonly Image[] _track = new Image[RoguelikeRules.ChapterCount * RoguelikeRules.LevelsPerChapter];
        bool _wide, _micro;
        Vector2 _viewport;
        int _actualRows;
        int _homeMap;
        int _previewMap;
        float CurrentRowHeight => _micro ? 26f : !_wide ? RowHeight : _viewport.y >= 426 ? 30f : 22f;

        static RectTransform Block(string name, Transform parent, Color tint)
        {
            var rect = UiKit.CreateRect(name, parent);
            var fill = rect.gameObject.AddComponent<Image>();
            fill.raycastTarget = false;
            fill.color = tint;
            return rect;
        }

        TextMeshProUGUI Caption(string name, int size, Color tint) =>
            UiKit.CreateText(name, _wall, string.Empty, size, TextAlignmentOptions.Left, tint, bodyFont);

        void MountManifest()
        {
            var root = transform.parent as RectTransform;
            if (root == null || titleText == null || listTitleText == null || headerText == null ||
                chapterNameText == null || fixedArenaHintText == null || statusText == null || backButton == null)
                return;
            _lobby = root;
            _manifest = root.Find("LevelList") as RectTransform;
            _actions = (RectTransform)backButton.transform.parent;
            if (_manifest == null || _actions == null) return;
            _manifestScroll = _manifest.Find("ListScroll") as RectTransform;
            _manifestPlate = _manifest.Find("Plate")?.GetComponent<Image>();
            if (_manifestPlate != null) _manifestWindow = _manifestPlate.sprite;
            if (_manifestScroll != null)
            {
                _manifestOffsetMin = _manifestScroll.offsetMin;
                _manifestOffsetMax = _manifestScroll.offsetMax;
            }
            var ground = Block("NavigationInk", root, Navy);
            ground.SetSiblingIndex(titleText.transform.GetSiblingIndex());
            UiKit.Stretch(ground);
            _wall = UiKit.CreateRect("Lookout", ground);
            UiKit.Stretch(_wall);
            _squadBackground = Block("Formation", _wall, Slate);
            _inset = Block("Field", _wall, Slate);
            _rule = Block("TopRule", _wall, Seam);
            _bottomRule = Block("BottomRule", _wall, Seam);
            _vista = UiKit.CreateRect("Map", _wall).gameObject.AddComponent<RawImage>();
            _vista.raycastTarget = false;
            _mode = Caption("Mode", UiSkin.Font.Body, Frost);
            _name = Caption("Name", UiSkin.Font.Title, PixelSkin.PaperWhite);
            _chapter = Caption("Progress", UiSkin.Font.Body, Brass);
            _tip = Caption("Brief", UiSkin.Font.Body, Dim);
            for (int i = 0; i < _track.Length; ++i)
                _track[i] = Block("Stage" + i, _wall, Seam).GetComponent<Image>();
            titleText.text = "小队整备";
            if (crewButton != null) crewButton.gameObject.SetActive(false);
            fixedArenaHintText.color = Dim;
            statusText.color = Brass;
            chapterNameText.color = Frost;
            ArrangeManifest();
        }

        void LateUpdate()
        {
            if (_wall != null && _lobby != null)
            {
                if (_viewport != _lobby.rect.size) ArrangeManifest();
                if (_micro && HaveMicroHintsChanged()) ArrangeMicroManifest();
            }
            UpdateFormationPreview();
        }

        void ArrangeManifest()
        {
            if (_wall == null || _lobby == null) return;
            _viewport = _lobby.rect.size;
            _wide = _viewport.x >= 628 && _viewport.y >= 330;
            _micro = _viewport.x < 320 || _viewport.y < 248;
            _wall.gameObject.SetActive(_wide);
            if (_layout != null) _layout.enabled = !_wide && !_micro;
            ApplyMicroStyle();
            // 切档不重建可点击对象，避免换分辨率时吞掉键盘焦点、拖拽或滚动位置。
            if (levelListContainer != null)
                foreach (Transform row in levelListContainer)
                {
                    if (!row.TryGetComponent(out LayoutElement size)) continue;
                    size.minHeight = size.preferredHeight = CurrentRowHeight;
                }
            if (_micro)
            {
                ArrangeMicroManifest();
                return;
            }
            if (!_wide)
            {
                var anchor = new Vector2(.5f, 1f);
                foreach (var rect in new[] { titleText.rectTransform, headerText.rectTransform,
                    chapterNameText.rectTransform, _manifest, _actions,
                    fixedArenaHintText.rectTransform, statusText.rectTransform })
                {
                    rect.anchorMin = rect.anchorMax = rect.pivot = anchor;
                    rect.anchoredPosition = new Vector2(0f, rect.anchoredPosition.y);
                }
                _actions.sizeDelta = new Vector2(_actions.sizeDelta.x, UiSkin.Px.Button);
                titleText.rectTransform.sizeDelta = new Vector2(300f, 15f);
                fixedArenaHintText.rectTransform.sizeDelta = statusText.rectTransform.sizeDelta =
                    new Vector2(334, ScreenStacks.LevelSelectFooterHintHeight);
                chapterNameText.rectTransform.sizeDelta = new Vector2(334, ScreenStacks.LevelSelectChapterHintHeight);
                if (_layout != null) _layout.SetListRows(_actualRows);
                return;
            }

            bool tall = _viewport.y >= 426;
            float width = Mathf.Min(880, _viewport.x - 36), height = Mathf.Min(466, _viewport.y - 24);
            float x = Mathf.Round((_viewport.x - width) / 2), y = Mathf.Round((_viewport.y - height) / 2);
            float left = Mathf.Clamp(Mathf.Round(width * .43f), 292, 350);
            float cut = x + left + (tall ? 24 : 14), right = x + width - cut;
            float footer = y + height - 36;
            void Box(RectTransform rect, float px, float py, float w, float h) =>
                UiKit.PlaceTopLeft(rect, Mathf.Round(px), Mathf.Round(py), new Vector2(Mathf.Round(w), Mathf.Round(h)));
            Box(_rule, x, y, width, 1);
            Box(_bottomRule, x, footer, width, 1);
            Box(titleText.rectTransform, x, y + 6, left, 22);
            Box(_squadBackground, x, y + 31, left, tall ? 84 : 73);
            Box(headerText.rectTransform, x, y + (tall ? 39 : 33), left, 50);
            Box(chapterNameText.rectTransform, x, y + (tall ? 93 : 84), left, ScreenStacks.LevelSelectChapterHintHeight);
            float listY = y + (tall ? 126 : 111);
            Box(_manifest, x, listY, left, Mathf.Min(footer - listY - 9,
                38f + Mathf.Max(3, _actualRows) * (CurrentRowHeight + 1)));
            Box(_actions, x, footer + 7, left, 24);
            Box(fixedArenaHintText.rectTransform, cut, footer + 3, right, ScreenStacks.LevelSelectFooterHintHeight);
            Box(statusText.rectTransform, cut, footer + 19, right, ScreenStacks.LevelSelectFooterHintHeight);
            Box(_mode.rectTransform, cut + 2, y + 6, right, 22);

            float insetTop = y + 31, insetH = footer - insetTop - 9;
            Box(_inset, cut, insetTop, right, insetH);
            float inner = right - 20;
            float picture = Mathf.Min(Mathf.Round(inner * 9f / 16f), insetH - (tall ? 119 : 104));
            Box(_vista.rectTransform, cut + 10, insetTop + 10, inner, picture);
            float baseline = insetTop + 14 + picture;
            Box(_name.rectTransform, cut + 12, baseline, inner, 25);
            Box(_tip.rectTransform, cut + 12, baseline + 25, inner - 4, tall ? 40 : 32);
            float slots = _track.Length;
            float step = Mathf.Floor((inner - 16) / slots);
            float rail = insetTop + insetH - 12;
            Box(_chapter.rectTransform, cut + 12, rail - 23, inner, 16);
            for (int i = 0; i < _track.Length; i++)
                Box(_track[i].rectTransform, cut + 10 + i * step + 8 * (i / RoguelikeRules.LevelsPerChapter),
                    rail, step - 2, 4);
            CropVista();
        }

        bool HaveMicroHintsChanged() =>
            _expeditionHints[0] != chapterNameText.text ||
            _expeditionHints[1] != statusText.text ||
            _expeditionHints[2] != fixedArenaHintText.text;

        void ApplyMicroStyle()
        {
            if (_manifestPlate != null)
                _manifestPlate.sprite = _micro ? PixelSkin.Ase("menu") : _manifestWindow;
            if (_manifestScroll != null)
            {
                _manifestScroll.offsetMin = _micro ? new Vector2(3, 3) : _manifestOffsetMin;
                _manifestScroll.offsetMax = _micro ? new Vector2(-3, -3) : _manifestOffsetMax;
            }
            listTitleText.gameObject.SetActive(!_micro);
            titleText.gameObject.SetActive(!_micro);
            if (!_micro)
            {
                statusText.gameObject.SetActive(true);
                fixedArenaHintText.gameObject.SetActive(true);
                chapterNameText.gameObject.SetActive(true);
                if (_formation.Count > 0)
                {
                    ((RectTransform)chapterContainer).sizeDelta = new Vector2(FormationPiece.Step * _formation.Count, 50);
                    foreach (var piece in _formation)
                    {
                        piece.Arrange(FormationPiece.Step, 50);
                        var number = piece.transform.Find("Number")?.GetComponent<TextMeshProUGUI>();
                        if (number == null) continue;
                        CompactText(number, UiSkin.Font.Body);
                        number.rectTransform.anchoredPosition = new Vector2(14, -13);
                    }
                }
            }
            CompactText(chapterNameText, UiSkin.Font.Section);
            CompactText(statusText, UiSkin.Font.Hint);
            CompactText(fixedArenaHintText, UiSkin.Font.Hint);

            if (levelListContainer != null)
                foreach (Transform row in levelListContainer)
                {
                    var label = row.Find("Label")?.GetComponent<TextMeshProUGUI>();
                    if (label == null) continue;
                    CompactText(label, UiSkin.Font.Body);
                    label.enableWordWrapping = _micro;
                    var box = label.rectTransform;
                    box.sizeDelta = new Vector2(box.sizeDelta.x, CurrentRowHeight);
                    if (row.Find("Mode")?.GetComponent<TextMeshProUGUI>() is TextMeshProUGUI side)
                    {
                        CompactText(side, UiSkin.Font.Hint);
                        side.gameObject.SetActive(!_micro);
                    }
                }

            void CompactText(TextMeshProUGUI text, int fullSize)
            {
                int size = _micro ? UiSkin.Font.Tiny : fullSize;
                text.font = UiKit.ResolvePixelFont(size, text.font);
                text.fontSize = size;
            }
        }

        void ArrangeMicroManifest()
        {
            const int margin = 4, pawnHeight = 30, actionsHeight = 24;
            int width = Mathf.Max(1, Mathf.FloorToInt(_viewport.x) - margin * 2);
            int bottom = Mathf.FloorToInt(_viewport.y) - margin;
            bool hasPawns = _formation.Count > 0;
            int headerHeight = hasPawns ? pawnHeight : 16;
            Box(headerText.rectTransform, margin, margin, width, headerHeight);
            var strip = (RectTransform)chapterContainer;
            int step = hasPawns ? Mathf.Min(FormationPiece.Step, Mathf.Max(1, width / _formation.Count)) : 1;
            if (hasPawns)
            {
                strip.sizeDelta = new Vector2(step * _formation.Count, pawnHeight);
                foreach (var piece in _formation)
                {
                    piece.Arrange(step, pawnHeight);
                    var number = piece.transform.Find("Number")?.GetComponent<TextMeshProUGUI>();
                    if (number == null) continue;
                    number.font = UiKit.ResolvePixelFont(UiSkin.Font.Tiny, bodyFont);
                    number.fontSize = UiSkin.Font.Tiny;
                    number.rectTransform.anchoredPosition = new Vector2(12, -9);
                }
            }
            int y = margin + headerHeight + 1;
            Stack(chapterNameText, true);
            Stack(statusText, true);

            // 先留出棋子、关卡行与返回；宽裕时才常驻一般状态。
            const int minList = 32;
            int footer = bottom - actionsHeight;
            bool showHint = footer - y - minList >= TextHeight(fixedArenaHintText);
            Stack(fixedArenaHintText, showHint);
            Box(_manifest, margin, y, width, Mathf.Max(1, footer - y));
            Box(_actions, margin, footer, width, actionsHeight);
            _expeditionHints[0] = chapterNameText.text;
            _expeditionHints[1] = statusText.text;
            _expeditionHints[2] = fixedArenaHintText.text;
            _manifestScroll?.GetComponent<UiScrollList>()?.Refresh();

            int TextHeight(TMP_Text text) => string.IsNullOrEmpty(text.text) ? 0
                : Mathf.CeilToInt(text.GetPreferredValues(text.text, width, 4096).y) + 2;

            void Stack(TextMeshProUGUI text, bool visible)
            {
                int height = TextHeight(text);
                text.gameObject.SetActive(visible && height > 0);
                if (!visible || height <= 0) return;
                Box(text.rectTransform, margin, y, width, height);
                y += height;
            }

            static void Box(RectTransform rect, int x, int y, int w, int h) =>
                UiKit.PlaceTopLeft(rect, x, y, new Vector2(w, h));
        }

        void CropVista()
        {
            if (_vista == null || _vista.texture == null) return;
            var size = _vista.rectTransform.rect.size;
            if (size.y <= 0 || size.x <= 0) return;
            float source = _vista.texture.width / (float)_vista.texture.height;
            float goal = size.x / size.y;
            float u = Mathf.Min(1f, goal / source), v = Mathf.Min(1f, source / goal);
            _vista.uvRect = new Rect((1 - u) / 2f, (1 - v) / 2f, u, v);
        }

        void StartManifest()
        {
            if (_wall == null) return;
            if (HotSeatSession.Active)
            {
                var maps = BuildLevelList();
                _homeMap = maps.Count > 0 ? maps[0].LevelNumber : 0;
                _chapter.text = $"本系列  红 {HotSeatSession.RedWins}  /  蓝 {HotSeatSession.BlueWins}  /  平 {HotSeatSession.Draws}";
                return;
            }
            bool active = RoguelikeRunApi.HasPlayerRun && !RoguelikeRunApi.Run.RunComplete;
            var run = active ? RoguelikeRunApi.Run : null;
            int chapter = run?.CurrentChapter ?? 1;
            int floor = run?.CurrentLevel ?? 1;
            if (run != null && run.HasPendingRoute)
            {
                chapter = run.RouteTargetChapter;
                floor = run.RouteTargetLevel;
            }
            _homeMap = run?.CurrentMapNumber ?? 0;
            if (_homeMap <= 0)
            {
                var deck = PendingLevel.RunMaps();
                if (deck.Count > 0) _homeMap = deck[0];
            }
            titleText.text = run == null ? "小队整备" : run.HasPendingLoot ? "战后补给" :
                run.WorkshopPending ? "整备工坊" : run.HasPendingRoute ? "下一站" : "小队整备";
            _chapter.text = $"第 {chapter} 章     第 {floor} 战";
            int current = (chapter - 1) * RoguelikeRules.LevelsPerChapter + floor - 1;
            for (int i = 0; i < _track.Length; i++)
                _track[i].color = i < current ? Frost : i == current ? Brass : Seam;
        }

        void AddChoice(RectTransform row, TextMeshProUGUI text, string key, string label, int index)
        {
            if (_wall == null) return;
            var flow = row.GetComponent<HorizontalLayoutGroup>();
            if (flow != null) flow.padding = new RectOffset(11, 7, 0, 0);
            // 点击区仍是整行。主体、用途和所属地图分层；不靠颜色单独传达风险。
            bool free = key != null && key.StartsWith("FreeBattle", StringComparison.Ordinal);
            bool route = key != null && key.StartsWith("Route", StringComparison.Ordinal);
            bool begin = key == "EnterRunBattle";
            bool chosen = _chosenLoot.HasValue && key == "Loot" + _chosenLoot.Value;
            bool utility = key == null || key == "CancelReplacement";
            int map = _homeMap;
            if ((free || route) && int.TryParse(key.Substring(free ? 10 : 5), out int number)) map = number;
            var accent = begin || chosen ? Brass : free || utility ? Dim : Frost;
            var stripe = Block("Rail", row, accent);
            UiLayout.Ignore(stripe.gameObject);
            stripe.anchorMin = Vector2.zero;
            stripe.anchorMax = Vector2.up;
            stripe.offsetMin = new Vector2(3, 3);
            stripe.offsetMax = new Vector2(5, -3);
            var plate = row.GetComponent<Image>();
            if (plate != null)
                plate.color = begin || chosen ? new Color32(77, 59, 32, 255) : index % 2 == 0
                    ? new Color32(38, 41, 48, 255) : new Color32(32, 35, 41, 255);
            text.color = begin || chosen ? Brass : utility ? Dim : PixelSkin.PaperWhite;
            text.enableWordWrapping = false;
            text.overflowMode = TextOverflowModes.Ellipsis;

            string[] parts = label.Split(new[] { "    " }, StringSplitOptions.RemoveEmptyEntries);
            if (free && parts.Length > 1)
            {
                text.text = parts[1];
                var side = UiKit.CreateText("Mode", row, HotSeatSession.Active ? "同机双人" : "自由对战", UiSkin.Font.Hint,
                    TextAlignmentOptions.Right, Dim, bodyFont, wrap: false);
                UiLayout.Ignore(side.gameObject);
                UiKit.SetAnchored(side.rectTransform, new Vector2(1, .5f), new Vector2(58, 14), new Vector2(-8, 0));
            }

            var choice = row.gameObject.AddComponent<ExpeditionChoice>();
            choice.Inspect = () => Inspect(map, key, label, begin, free, route);
            if (index == 0 || chosen) choice.Inspect();
        }

        internal static Texture2D DestinationArt(int map)
        {
            string art = map switch
            {
                1 => "CloudWalk", 5 => "Volcano", 6 => "Snowfield", 7 => "Switchyard",
                8 => "InkPass", 9 => "EngineHall", 11 => "SandRift", _ => null
            };
            return art != null ? Resources.Load<Texture2D>("MainMenu/" + art) : null;
        }

        void Inspect(int map, string key, string text, bool begin, bool free, bool route)
        {
            if (_name == null) return;
            if (_previewMap != map || _vista.texture == null)
            {
                _previewMap = map;
                _vista.texture = DestinationArt(map);
                _vista.enabled = _vista.texture != null;
                CropVista();
            }
            bool battle = free || route || begin;
            for (int i = 0; i < _track.Length; i++) _track[i].enabled = !free;
            _chapter.enabled = !free;
            string[] parts = text.Split(new[] { "    " }, StringSplitOptions.RemoveEmptyEntries);
            var heading = parts.Length == 0 ? text : parts[0];
            if (battle)
            {
                _name.text = LevelAssetLibrary.TryGetLevel(map, out var field) ? field.displayName : heading;
                if (HotSeatSession.Active && free)
                {
                    _mode.text = "同机双人    /    红蓝轮流";
                    _chapter.enabled = true;
                    _tip.text = "双方使用这一场的原有阵容和同一套操作，不消耗闯关进度。";
                    return;
                }
                _mode.text = free ? "自由对战    /    独立对局" : begin ? "闯关    /    三章十二战"
                    : $"闯关    /    {heading}    /    {(parts.Length > 2 ? parts[2] : "挑战")}";
                var run = RoguelikeRunApi.HasPlayerRun ? RoguelikeRunApi.Run : null;
                _tip.text = free ? "使用这张地图的初始阵容，不改变闯关进度。"
                    : begin ? run != null && !run.RunComplete ? GoalText(RunObjective.For(run.CurrentNode, run.CurrentChapter))
                        : "把蓝棋打下场。悬停看席位道具。"
                    : statusText.text;
                if (route && run != null)
                    foreach (var option in run.RouteDoors)
                        if (!option.IsWorkshop && option.MapNumber == map)
                        {
                            _tip.text = GoalText(RunObjective.For(option.NodeType, run.RouteTargetChapter));
                            var next = option.Following;
                            if (next.Left > 0 && LevelAssetLibrary.TryGetLevel(next.Left, out var left)
                                && LevelAssetLibrary.TryGetLevel(next.Right, out var right))
                            {
                                string choices = $"{left.displayName} / {right.displayName}";
                                _tip.text += "\n胜后可选：" + choices;
                                if (!_wide)
                                {
                                    var goal = RunObjective.For(option.NodeType, run.RouteTargetChapter);
                                    string aim = goal.EnemyCrowns > 0
                                        ? goal.EnemyCrowns == 2 ? "夺双冠" : "夺冠"
                                        : goal.GuardFirst ? "护冠清场" : "清场";
                                    statusText.text = $"{aim}后选 {choices}";
                                }
                            }
                        }
                return;
            }
            if (!_wide && key == "VisitWorkshop")
                statusText.text = "整备后原路线保留";
            _mode.text = listTitleText.text;
            _name.text = heading == "已选" && parts.Length > 1 ? parts[1] : heading;
            if (key == "TradeArmor" || key == "TradeBoots")
            {
                _name.text = key == "TradeArmor" ? "临战护甲" : "临战双跳";
                _tip.text = (key == "TradeArmor" ? "生命 +40，击退减半。" : "每回合可跳两次。") +
                    "点棋子换人。\n入战扣骰，战后失效，不占挂件位。";
            }
            else if (key == "CancelTrade")
                _tip.text = "本战装备跟着棋子换席。开战前可撤回。";
            else if (key == "OpeningBoots")
                _tip.text = "首胜解锁。排首棋子每回合能跳两次。\n换位时靴子跟着棋子走。";
            else if (key == "OpeningDice")
                _tip.text = "首次消耗复活额度解锁。全队共享七颗。\n跨战保留，用完消失。";
            else if (key == "OpeningStandard")
                _tip.text = "撤销出发装备，恢复全部初始复活额度。";
            else if (key == "LootGamblerDice")
                _tip.text = "全队共用一套骰子。选一颗掷出，点数决定结果。";
            else if (key == "LootArmorShell")
                _tip.text = "每件都加生命，击退只减半一次。\n选好后点左侧棋子装备。";
            else if (key == "LootSpringBoots" || key == "LootFirstAidKit")
                _tip.text = parts[parts.Length - 1] + "。选好后，点左边的棋子装备。";
            else if (key == "VisitWorkshop")
                _tip.text = WorkshopPreview(RoguelikeRunApi.Run, true);
            else if (key == "WorkshopPersonalAnchor")
                _tip.text = "贴身重锚：" + UiTextRules.PersonalAnchorAmmo(RoguelikeRunApi.PersonalAnchorCharges) +
                    "。占当前棋子的挂件位和本次工坊；满格须先选换下哪件。";
            else if (key == "WorkshopResupply" && OwnsDiceSet(RoguelikeRunApi.Run))
                _tip.text = $"每套补 {RoguelikeRules.WorkshopTotalAmmoBonus} 颗，先补最少的种类。\n用完的骰组不会恢复。";
            else
                _tip.text = parts.Length > 1 ? string.Join("，", parts, 1, parts.Length - 1) : chapterNameText.text;
        }
    }
}
