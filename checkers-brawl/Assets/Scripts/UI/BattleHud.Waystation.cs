using System;
using System.Collections.Generic;
using CheckersBrawl.Battle;
using CheckersBrawl.Battle.Levels;
using CheckersBrawl.Core;
using CheckersBrawl.Data;
using CheckersBrawl.Data.Levels;
using CheckersBrawl.Rendering.Pixelart;
using CheckersBrawl.Roguelike;
using CheckersBrawl.UI.Skin;
using CheckersBrawl.UI.Stick.Controls;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CheckersBrawl.UI
{
    public sealed partial class BattleHud
    {
        StationHud _stationHud;
        Button _visitStation;

        void OfferStation()
        {
            if (_visitStation != null || settlementBackButton == null ||
                !(settlementBackButton.transform.parent is RectTransform row)) return;
            float h = Mathf.Max(UiSkin.Px.Button, ((RectTransform)settlementBackButton.transform).rect.height);
            _visitStation = UiKit.ActionButton("VisitStation", row, "前往驿站", Vector2.zero,
                new Vector2(80, h), RuntimeUiBuilder.GetButtonLabel(settlementBackButton)?.font);
            TrimButtonPadding(_visitStation);
            TrimButtonPadding(settlementBackButton);
            _visitStation.transform.SetAsFirstSibling();
            UiKit.FitToLabel(_visitStation, h);
            _visitStation.onClick.AddListener(EnterStation);
        }

        static void TrimButtonPadding(Button button)
        {
            // UiKit.FitToLabel 只为两侧共留 8 格，不能套用宽菜单默认的每侧 14 格。
            foreach (var label in button.GetComponentsInChildren<TextMeshProUGUI>(true))
            {
                label.rectTransform.offsetMin = new Vector2(4, 3);
                label.rectTransform.offsetMax = new Vector2(-4, -1);
            }
        }

        void EnterStation()
        {
            if (_stationHud != null || _canvasRect == null) return;
            var station = BattleApi.EnterWaystation();
            if (station == null)
            {
                // 无可信落台时不夺走结算和原领奖入口。
                _visitStation.gameObject.SetActive(false);
                return;
            }
            CloseModal(settlementPanelRoot);
            // 旧小地图与战斗视口是并列画布子级，不会随武器栏一同隐藏。
            if (_mapFrame != null) _mapFrame.gameObject.SetActive(false);
            var parent = _fieldViewport != null ? _fieldViewport : _canvasRect;
            foreach (Transform child in parent)
                if (!transform.IsChildOf(child) && child != settlementPanelRoot.transform
                    && (_pausedSettings == null || !_pausedSettings.transform.IsChildOf(child)))
                    child.gameObject.SetActive(false);
            _stationHud = new StationHud(station, parent, this);
            EscapeRouter.Register(_stationHud);
        }

        sealed class StationHud : IEscapeHandler
        {
            readonly BattleWaystation _station;
            readonly RoguelikeRunState _run = RoguelikeRunApi.Run;
            readonly BattleHud _hud;
            readonly RectTransform _root;
            readonly Camera _view;
            readonly RectTransform[] _gates = new RectTransform[2], _pins = new RectTransform[2];
            readonly RectTransform[] _marks = new RectTransform[2];
            readonly RouteDoor[] _doors = new RouteDoor[2];
            readonly List<Button> _actions = new List<Button>();
            RectTransform _page, _pawn;
            RouteDoor _workshop;
            AttachmentId? _replace;
            Vector2 _size;
            bool _leaving, _flying;
            int _standing, _bagIndex;
            string _result = "";

            public StationHud(BattleWaystation station, Transform parent, BattleHud hud)
            {
                _station = station;
                _hud = hud;
                _root = RuntimeUiBuilder.CreateRect("Waystation", parent);
                RuntimeUiBuilder.Stretch(_root);
                _view = Camera.main;
                Refresh();
            }

            public int EscapePriority => 110;
            public bool HandleEscape()
            {
                if (!_leaving && (_hud._pausedSettings == null || !_hud._pausedSettings.HasOverlay))
                {
                    if (BattleApi.IsPaused) BattleApi.Resume();
                    else BattleApi.Pause();
                    Refresh();
                }
                return true;
            }

            PieceState Pawn => _run.Pieces[_station.Selected];
            bool Exploring => !_run.HasPendingLoot && !_run.WorkshopPending;
            bool Tiny => _size.x < 240 || _size.y < 150;
            bool Compact => _size.x < 340 || _size.y < 190;

            public void Tick()
            {
                if (_leaving) return;
                if (!BattleApi.IsPaused) _station.Tick(Time.deltaTime);
                if (_size != _root.rect.size || _flying != _station.Airborne || _standing != _station.StandingAt)
                    Refresh();
                if (!BattleApi.IsPaused) Project();
            }

            void Leave()
            {
                if (_leaving) return;
                _leaving = true;
                BattleApi.ForceResume();
                _hud.OnBackClicked();
            }

            void Refresh()
            {
                if (_page != null)
                {
                    _page.gameObject.SetActive(false);
                    UnityEngine.Object.Destroy(_page.gameObject);
                }
                _page = RuntimeUiBuilder.CreateRect("Trail", _root);
                RuntimeUiBuilder.Stretch(_page);
                _size = _root.rect.size;
                _actions.Clear();
                _standing = _station.StandingAt;
                _flying = _station.Airborne;
                if (BattleApi.IsPaused)
                {
                    UiKit.CreateDimOverlay("Rest", _page);
                    Action("StationResume", Tiny ? "继续" : "继续试跳", () => HandleEscape());
                    Action("StationSettings", "设置", _hud.ShowPausedSettings);
                    Action("StationBack", Tiny ? "选关" : "返回选关", Leave);
                    Arrange(_size.y / 2);
                    return;
                }
                _workshop = null;
                int gates = 0;
                foreach (var door in _run.RouteDoors)
                {
                    if (door.IsWorkshop) _workshop = door;
                    else if (gates < 2) _doors[gates++] = door;
                }
                // 160 宽时前三枚字框按 54 + 36 + 58 排，中间各留至少 2 格。
                float switchWidth = Tiny ? 54 : 116;
                float recallX = switchWidth + 5;
                float recallWidth = Tiny ? 36 : 44;
                var next = Button("StationSwitch", Tiny ? $"当前{Pawn.Id}·换" : $"当前{Pawn.Id}号 · 换棋", () =>
                {
                    if (!_station.Select((_station.Selected + 1) % _run.PieceCount)) return;
                    _replace = null;
                    Refresh();
                }, Tiny ? UiSkin.Font.Tiny : 0);
                next.interactable = !_flying && _run.PieceCount > 1;
                UiKit.PlaceTopLeft((RectTransform)next.transform, 3, 2, new Vector2(switchWidth, 24));
                var home = Button("StationRecall", "回位", () =>
                {
                    _station.Recall();
                    Refresh();
                });
                home.interactable = !_flying;
                UiKit.PlaceTopLeft((RectTransform)home.transform, recallX, 2, new Vector2(recallWidth, 24));
                var exit = Button("StationBack", "回选关", Leave);
                UiKit.PlaceTopLeft((RectTransform)exit.transform, _size.x - 61, 2, new Vector2(58, 24));
                int ammo = 0;
                foreach (var bag in _run.Weapons)
                    if (bag.WeaponId == RoguelikeWeaponId.GamblerDice) ammo += bag.AmmoRemaining;
                string inventory = $"复活{_run.ReviveQuota}";
                if (ammo > 0 && _size.x >= 284) inventory += $"  骰{ammo}";
                foreach (var item in Pawn.Attachments)
                {
                    string more = " " + Short(item);
                    if ((inventory.Length + more.Length) * UiSkin.Font.Hint < _size.x - recallX - recallWidth - 65)
                        inventory += more;
                }
                float kitX = recallX + recallWidth + 3f;
                if (_size.x - kitX >= 119f)
                    CompactBar("StationKit", inventory, kitX, 4, _size.x - kitX - 64f, 20);

                _pawn = TextBar("StationPawn", Pawn.Id + "号", 0, 0, 26, 16);
                string hint;
                if (_run.HasPendingLoot) hint = Loot();
                else if (_run.WorkshopPending) hint = Workshop();
                else hint = Explore(gates);
                Arrange(_size.y - 14);
                if (!(Tiny && Exploring && _actions.Count > 0))
                    CompactBar("StationHint", hint, 3, _size.y - (Tiny && Exploring ? 20 : 46), _size.x - 6, 17,
                        Tiny ? UiSkin.Font.Tiny : UiSkin.Font.Hint);
                Project();
            }

            string Loot()
            {
                if (RoguelikeRunApi.CanForgeDice)
                {
                    Action("StationForgeDouble", "新组·双骰", () => Apply(
                        RoguelikeRunApi.TryForgeDice(RoguelikeCatalog.DoubleRollBranch), "已铸双骰组"));
                    Action("StationForgeLoaded", "新组·灌铅", () => Apply(
                        RoguelikeRunApi.TryForgeDice(RoguelikeCatalog.LoadedDiceBranch), "已铸灌铅组"));
                    return Compact ? "限领一组·点选进化" : "限领一组 · 点选双骰连掷或灌铅保底";
                }
                if (RoguelikeRunApi.HasDiceUpgradeLoot)
                    return Upgrades(false);
                if (_replace.HasValue)
                {
                    var replace = _replace.Value;
                    foreach (var old in new HashSet<AttachmentId>(Pawn.Attachments))
                    {
                        if (old == replace) continue;
                        Action("StationReplace" + old, (Tiny ? "" : "换下") + Short(old), () => Equip(replace, old));
                    }
                    Action("StationCancel", "取消", () => { _replace = null; Refresh(); });
                    return $"给{Pawn.Id}号装{Short(replace)}   换下哪件？";
                }
                int health = RoguelikeCatalog.GetAttachment(AttachmentId.ArmorShell).MaxHealthBonus;
                bool armored = Pawn.HasAttachment(AttachmentId.ArmorShell);
                string armor = Compact
                    ? armored ? $"甲再+{health}·击退不叠" : $"甲血+{health}·击退半"
                    : armored ? $"装甲：最大生命再+{health}，击退减半不叠" : $"装甲：最大生命+{health}，击退减半";
                var effects = new List<string>(4);
                bool replaceItem = Pawn.Attachments.Count >= RoguelikeRules.MaxAttachmentsPerPiece;
                foreach (var item in RoguelikeRunApi.LootPool)
                {
                    if (!RoguelikeRunApi.Unlocks.IsUnlocked(item)) continue;
                    if (item == AttachmentId.SpringBoots && Pawn.HasAttachment(item)) continue;
                    effects.Add(item switch
                    {
                        AttachmentId.FirstAidKit => Compact ? "急救免扣一次" : "急救：第一次复活免扣",
                        AttachmentId.ArmorShell => armor,
                        _ => Compact ? "靴二跳" : "跳靴：每回合可跳两次"
                    });
                    Action("StationLoot" + item, Short(item), () =>
                    {
                        if (Pawn.Attachments.Count < RoguelikeRules.MaxAttachmentsPerPiece) Equip(item, null);
                        else { _replace = item; Refresh(); }
                    });
                }
                if (RoguelikeRunApi.CanClaimDiceSet)
                {
                    effects.Add(Compact ? "七骰共享" : "七骰：全队共享");
                    Action("StationLootDice", "七骰", () => Apply(RoguelikeRunApi.TryClaimDiceSet(), "全队共享七骰"));
                }
                string take = replaceItem ? "满格需换下" : "点即领取";
                string recipient = $"限领一件 · 挂件给{Pawn.Id}号 · {take}";
                // 奖励未提交前就看得到具体效果；窄画幅拆两行，不缩字号或裁字。
                int perRow = Compact || _size.x < 410 ? 2 : 3;
                bool twoRows = effects.Count > perRow;
                CompactBar("StationLootTerms", recipient, 3, _size.y - (twoRows ? 82 : 64), _size.x - 6, 17,
                    Tiny ? UiSkin.Font.Tiny : UiSkin.Font.Hint);
                if (twoRows)
                {
                    CompactBar("StationLootEffects", string.Join("  ", effects.GetRange(0, perRow)),
                        3, _size.y - 64, _size.x - 6, 17, Tiny ? UiSkin.Font.Tiny : UiSkin.Font.Hint);
                    effects.RemoveRange(0, perRow);
                }
                return string.Join("  ", effects);
            }

            static string Short(AttachmentId id) => id switch
            {
                AttachmentId.SpringBoots => "跳靴",
                AttachmentId.ArmorShell => "装甲",
                AttachmentId.FirstAidKit => "急救",
                AttachmentId.SniperScope => "目镜",
                AttachmentId.BlastFuse => "引信",
                AttachmentId.PersonalAnchor => "重锚",
                _ => RoguelikeCatalog.GetAttachment(id).DisplayName,
            };

            void Equip(AttachmentId item, AttachmentId? replace) =>
                Apply(RoguelikeRunApi.TryClaimAttachment(Pawn.Id, item, replace), $"{Pawn.Id}号已装{Short(item)}");

            string Workshop()
            {
                string ammo = UiTextRules.PersonalAnchorAmmo(RoguelikeRunApi.PersonalAnchorCharges);
                string issued = $"{Pawn.Id}号{ammo}";
                if (_replace == AttachmentId.PersonalAnchor)
                {
                    foreach (var old in new HashSet<AttachmentId>(Pawn.Attachments))
                        Action("StationReplace" + old, (Tiny ? "" : "换下") + Short(old), () =>
                            Apply(RoguelikeRunApi.TryWorkshopAnchor(Pawn.Id, old), issued));
                    Action("StationCancel", "取消", () => { _replace = null; Refresh(); });
                    CompactBar("StationWorkshopAnchorTerms", $"贴身重锚·{ammo}", 3, _size.y - 64,
                        _size.x - 6, 17, Tiny ? UiSkin.Font.Tiny : UiSkin.Font.Hint);
                    return $"给{Pawn.Id}号装重锚·换下哪件";
                }

                var text = Upgrades(true);
                if (text == null)
                    Action("StationWorkshopDice", "组装七骰", () => Apply(
                        RoguelikeRunApi.TryWorkshopDice(), "全队共享七骰"));
                Action("StationSupply", Tiny && text != null ? "补给" : $"复活+{RoguelikeRules.WorkshopReviveQuotaBonus}", () =>
                    Apply(RoguelikeRunApi.TryWorkshopResupply(), "已补给"));
                if (RoguelikeRunApi.CanWorkshopAnchor(Pawn.Id))
                {
                    var button = Action("StationWorkshopAnchor", Tiny ? "锚" : $"给{Pawn.Id}号装重锚", () =>
                    {
                        if (Pawn.Attachments.Count >= RoguelikeRules.MaxAttachmentsPerPiece)
                        {
                            _replace = AttachmentId.PersonalAnchor;
                            Refresh();
                        }
                        else
                            Apply(RoguelikeRunApi.TryWorkshopAnchor(Pawn.Id), issued);
                    });
                    if (Tiny) ((RectTransform)button.transform).sizeDelta = new Vector2(22, 24);
                    string anchor = Compact ? $"{issued}·占工坊" : $"{issued} · 占挂件位和本次工坊";
                    CompactBar("StationWorkshopAnchorTerms", anchor, 3, _size.y - 64, _size.x - 6, 17,
                        Tiny ? UiSkin.Font.Tiny : UiSkin.Font.Hint);
                }
                return text ?? $"工坊·全队七骰或复活+{RoguelikeRules.WorkshopReviveQuotaBonus}";
            }

            string Upgrades(bool workshop)
            {
                var bags = new List<WeaponInstanceState>();
                bool hasBag = false;
                foreach (var set in _run.Weapons)
                {
                    if (set.WeaponId != RoguelikeWeaponId.GamblerDice) continue;
                    hasBag = true;
                    if (!set.HasBranch(RoguelikeCatalog.DoubleRollBranch)
                        || !set.HasBranch(RoguelikeCatalog.LoadedDiceBranch)) bags.Add(set);
                }
                string supply = $"复活+{RoguelikeRules.WorkshopReviveQuotaBonus} 每组+{RoguelikeRules.WorkshopTotalAmmoBonus}骰";
                if (bags.Count == 0) return hasBag ? "补给·" + supply : null;
                var bag = bags[_bagIndex % bags.Count];
                int id = bag.InstanceId;
                if (bags.Count > 1) Action("StationSwitchBag", "换组", () => { ++_bagIndex; Refresh(); });
                if (!bag.HasBranch(RoguelikeCatalog.DoubleRollBranch))
                    Action("StationDouble", "双骰", () => Apply(workshop ? RoguelikeRunApi.TryWorkshopDoubleRoll(id)
                        : RoguelikeRunApi.TryClaimDiceUpgrade(id, RoguelikeCatalog.DoubleRollBranch), "可双骰连掷"));
                if (!bag.HasBranch(RoguelikeCatalog.LoadedDiceBranch))
                    Action("StationLoaded", "灌铅", () => Apply(workshop ? RoguelikeRunApi.TryWorkshopLoadedDice(id)
                        : RoguelikeRunApi.TryClaimDiceUpgrade(id, RoguelikeCatalog.LoadedDiceBranch), "已灌铅保底"));
                if (Tiny) return $"组{bag.DiceSetNumber} " + (workshop ? supply : $"余{bag.AmmoRemaining}·连掷或保底");
                return $"骰组{bag.DiceSetNumber}  余{bag.AmmoRemaining}   " + (workshop
                    ? "补给·" + supply : "限选一项·双骰连掷或灌铅保底");
            }

            void Apply(bool accepted, string result)
            {
                if (!accepted) return;
                _result = result;
                _replace = null;
                _bagIndex = 0;
                Refresh();
            }

            string Explore(int gates)
            {
                for (int i = 0; i < gates; i++) CreateGate(i, _doors[i]);
                if (_workshop != null)
                    Action("StationWorkshop", "工坊", () => Apply(RoguelikeRunApi.TryChooseDoor(_workshop), ""));
                if (_standing >= 0 && _standing < gates)
                {
                    int index = _standing;
                    var door = _doors[index];
                    Action("StationConfirm", "去整备", () =>
                    {
                        if (_station.StandingAt == index && Exploring && RoguelikeRunApi.TryChooseDoor(door)) Leave();
                    });
                    return (Compact ? "" : MapName(door.MapNumber) + " · ") + "确认锁定路线 · 先整备，尚未开战";
                }
                if (_flying) return "落稳再决定";
                if (_station.Rescued) return "已接回原位   不耗复活";
                return Tiny ? (string.IsNullOrEmpty(_result) ? "点门跳，落稳才确认" : _result)
                    : _result + "   点地试跳 · 点景窗跳往门前 · 落稳才确认";
            }

            string GateGoal(RouteDoor door)
            {
                var objective = RunObjective.For(door.NodeType, door.TargetChapter);
                string goal = objective.EnemyCrowns > 0 ? $"夺{objective.EnemyCrowns}冠" : "清场";
                if (!objective.GuardFirst) return Compact ? goal : "目标·" + goal;
                int guard = _run.Pieces[0].Id;
                return (Compact ? $"护{guard}号" : $"护排首{guard}号") + "·" + goal;
            }

            string GateReward(RouteDoor door)
            {
                if (door.TargetChapter == RoguelikeRules.ChapterCount &&
                    door.TargetLevel == RoguelikeRules.LevelsPerChapter) return "胜则通关";
                if (door.RewardType != RewardType.BuildTreeUpgrade)
                    return RoguelikeRunApi.Unlocks.IsUnlocked(RoguelikeWeaponId.GamblerDice)
                        ? Compact ? "胜选挂件或骰" : "胜选挂件或共享七骰"
                        : "胜选挂件";
                if (!_run.HasDiceUpgradeTarget) return Compact ? "胜获新进化组" : "胜获新进化骰组";
                return Compact ? "胜升骰或铸新" : "胜升骰组·无可升则铸新";
            }

            static string MapName(int map) => LevelAssetLibrary.TryGetLevel(map, out var asset)
                ? asset.displayName : "地图" + map;

            static string ShortDestination(int map) => map switch
            {
                1 => "云端", 5 => "天炉", 6 => "极夜", 7 => "交换",
                8 => "飞练", 9 => "飞轮", 11 => "鸣沙", _ => MapName(map),
            };

            void CreateGate(int index, RouteDoor door)
            {
                var pin = RuntimeUiBuilder.CreateRect("StationFoot" + index, _page);
                var link = pin.gameObject.AddComponent<Image>();
                link.raycastTarget = false;
                link.color = new Color32(24, 30, 45, 232);
                var ribbon = RuntimeUiBuilder.CreateRect("Guide", pin);
                UiKit.Stretch(ribbon, 1);
                var thread = ribbon.gameObject.AddComponent<Image>();
                thread.raycastTarget = false;
                thread.color = _standing == index ? new Color32(255, 215, 100, 255) : new Color32(96, 223, 247, 255);
                _pins[index] = pin;
                var mark = RuntimeUiBuilder.CreateRect("Landing" + index, _page);
                var area = mark.gameObject.AddComponent<StationLandingMark>();
                area.Occupied = _standing == index;
                _marks[index] = mark;
                var gate = Button("StationGate" + index, "", () =>
                {
                    if (Exploring && _station.JumpToDoor(index)) Refresh();
                });
                gate.interactable = !_flying;
                bool follows = door.Following.Left > 0;
                // 窄档 68 格外宽：七个全宽汉字仍有 64 格字盒，两牌及中缝各自落位。
                float width = Tiny ? Mathf.Min(74, Mathf.Floor((_size.x - 24) / 2)) : Compact ? 107 : 137;
                float artHeight = Tiny ? 10 : Compact ? 21 : 43;
                float rowHeight = Tiny ? 12 : Compact ? 14 : 16;
                float nameY = artHeight + 4;
                float height = nameY + (follows ? 4 : 3) * rowHeight + 2;
                var rect = (RectTransform)gate.transform;
                rect.sizeDelta = new Vector2(width, height);
                _gates[index] = rect;
                var imageRoot = RuntimeUiBuilder.CreateRect("Destination", rect);
                UiKit.PlaceTopLeft(imageRoot, 3, 3, new Vector2(width - 6, artHeight));
                var image = imageRoot.gameObject.AddComponent<RawImage>();
                image.raycastTarget = false;
                image.texture = LevelSelectController.DestinationArt(door.MapNumber);
                if (image.texture != null)
                {
                    float aspect = (width - 6) / artHeight;
                    float ratio = (float)image.texture.width / image.texture.height / aspect;
                    image.uvRect = ratio > 1 ? new Rect((1 - 1 / ratio) / 2, 0, 1 / ratio, 1)
                        : new Rect(0, (1 - ratio) / 2, 1, ratio);
                }
                string type = door.NodeType == NodeType.Elite ? "精英" : door.NodeType == NodeType.Boss ? "首领" : "普通";
                string caption = type + (Tiny ? "" : " ") + MapName(door.MapNumber);
                void Sign(string name, string value, int row, int font, Color color)
                {
                    var label = UiKit.CreateText(name, rect, value, font, TextAlignmentOptions.Center, color, null,
                        wrap: false);
                    UiKit.PlaceTopLeft(label.rectTransform, 2, nameY + row * rowHeight,
                        new Vector2(width - 4, rowHeight));
                }
                int face = Tiny ? UiSkin.Font.Tiny : UiSkin.Font.Hint;
                Sign("GateName", caption, 0, face, PixelSkin.PaperWhite);
                Sign("GateGoal", GateGoal(door), 1, face, PixelSkin.PaperWhite);
                Sign("GateReward", GateReward(door), 2, face, new Color32(255, 219, 148, 255));
                if (follows)
                {
                    string left = Compact ? ShortDestination(door.Following.Left) : MapName(door.Following.Left);
                    string right = Compact ? ShortDestination(door.Following.Right) : MapName(door.Following.Right);
                    Sign("GateFollowing", $"后继·{left}/{right}", 3, UiSkin.Font.Tiny, new Color32(188, 218, 232, 255));
                }
            }

            Vector2 ProjectPoint(Vector3 world)
            {
                Vector3 p = _view.WorldToViewportPoint(world);
                var uv = PixelScaleContract.ViewToZoomed((Vector2)p, Vector2.one * .5f, Mathf.Max(1, PixelartZoom.Current));
                return Vector2.Scale(new Vector2(uv.x, 1 - uv.y), _size);
            }

            void Project()
            {
                if (_view == null || _pawn == null) return;
                Vector2 here = ProjectPoint(_station.Foot(_station.Selected));
                _pawn.gameObject.SetActive(!_flying);
                float clearance = _standing < 0 ? 1 : Mathf.Abs(ProjectPoint(_station.Foot(_station.Selected)
                    + Vector3.Cross(_view.transform.right, Vector3.up) * BattleWaystation.GateRadius).y - here.y) + 3;
                UiKit.PlaceTopLeft(_pawn, here.x - 13, here.y + clearance, new Vector2(26, 16));
                if (!Exploring) return;
                for (int i = 0; i < 2; i++)
                {
                    if (_gates[i] == null) continue;
                    var rect = _gates[i];
                    var size = rect.sizeDelta;
                    Vector2 point = ProjectPoint(_station.Door(i));
                    // 窗沿各自门区移动；一侧只占半屏，转场移镜和窄屏都不挤到另一扇。
                    float half = _size.x * .5f;
                    float gap = Tiny ? 5 : 12;
                    float left = i == 0 ? Mathf.Clamp(point.x - size.x - gap, 4, half - size.x - 4)
                        : Mathf.Clamp(point.x + gap, half + 4, _size.x - size.x - 4);
                    float top = Mathf.Clamp(point.y - size.y - (Compact ? 16 : 32), 28,
                        Mathf.Max(28, _size.y - size.y - (Tiny ? 30 : 48)));
                    UiKit.PlaceTopLeft(rect, left, top, size);
                    bool visible = _view.WorldToViewportPoint(_station.Door(i)).z > 0f &&
                        point.x > 0 && point.x < _size.x && point.y > 0 && point.y < _size.y;
                    var pin = _pins[i];
                    var mark = _marks[i];
                    pin.gameObject.SetActive(visible);
                    mark.gameObject.SetActive(visible);
                    if (!visible) continue;
                    Vector3 edge = _view.transform.right * BattleWaystation.GateRadius;
                    var radius = new Vector2(Mathf.Abs(ProjectPoint(_station.Door(i) + edge).x - point.x),
                        Mathf.Abs(ProjectPoint(_station.Door(i) + Vector3.Cross(edge, Vector3.up)).y - point.y));
                    UiKit.PlaceTopLeft(mark, point.x - radius.x, point.y - radius.y, radius * 2);
                    var start = new Vector2(left + size.x * (i == 0 ? .65f : .35f), top + size.y - 2);
                    Vector2 line = point - start;
                    float length = line.magnitude;
                    // 标签连到椭圆边，不穿过已落稳的棋子。
                    var slope = new Vector2(line.x / Mathf.Max(1, radius.x), line.y / Mathf.Max(1, radius.y));
                    float span = length * (1 - 1 / Mathf.Max(1, slope.magnitude));
                    if (span < 3) { pin.gameObject.SetActive(false); continue; }
                    pin.anchorMin = pin.anchorMax = Vector2.up;
                    pin.pivot = new Vector2(0, .5f);
                    pin.sizeDelta = new Vector2(span, 4);
                    pin.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(-line.y, line.x) * Mathf.Rad2Deg);
                    pin.anchoredPosition = new Vector2(start.x, -start.y);
                }
            }

            void CompactBar(string name, string label, float x, float y, float w, float h,
                int font = UiSkin.Font.Hint)
            {
                if (string.IsNullOrEmpty(label)) return;
                float width = Mathf.Min(w, label.Length * font + 14);
                float left = Mathf.Clamp(Mathf.Floor((_size.x - width) / 2), x, x + w - width);
                TextBar(name, label, left, y, width, h, font);
            }

            RectTransform TextBar(string name, string label, float x, float y, float w, float h,
                int font = UiSkin.Font.Hint)
            {
                var panel = UiKit.CreatePanel(name, _page, Vector2.up, Vector2.up, new Vector2(x, -y), new Vector2(w, h));
                panel.gameObject.AddComponent<CanvasGroup>().blocksRaycasts = false;
                var caption = UiKit.CreateText("Caption", panel, label, font,
                    TextAlignmentOptions.Center, PixelSkin.PaperWhite, null, wrap: false);
                UiKit.Stretch(caption.rectTransform);
                return panel;
            }

            Button Button(string name, string text, Action click, int fontSize = 0)
            {
                var button = SketchButton.Create(_page, name, Vector2.one * .5f, Vector2.one * .5f,
                    Vector2.zero, new Vector2(80, 24), null, text,
                    fontSize > 0 ? fontSize : Tiny ? UiSkin.Font.Hint : UiSkin.Font.Body);
                TrimButtonPadding(button);
                var owner = _page;
                button.onClick.AddListener(() => { if (!_leaving && _page == owner) click(); });
                return button;
            }

            Button Action(string name, string text, Action click)
            {
                var b = Button(name, text, click);
                UiKit.FitToLabel(b, 24);
                b.interactable = !_flying || BattleApi.IsPaused;
                _actions.Add(b);
                return b;
            }

            void Arrange(float y)
            {
                float total = -2;
                foreach (var b in _actions) total += ((RectTransform)b.transform).sizeDelta.x + 2;
                float x = Mathf.Floor((_size.x - total) / 2);
                foreach (var b in _actions)
                {
                    var rect = (RectTransform)b.transform;
                    UiKit.PlaceTopLeft(rect, x, y - 12, rect.sizeDelta);
                    x += rect.sizeDelta.x + 2;
                }
            }
        }
    }
}
