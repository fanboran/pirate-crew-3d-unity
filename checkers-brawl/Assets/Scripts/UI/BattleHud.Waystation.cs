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
            _visitStation.transform.SetAsFirstSibling();
            UiKit.FitToLabel(_visitStation, h);
            _visitStation.onClick.AddListener(EnterStation);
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
            var parent = _fieldViewport != null ? _fieldViewport : _canvasRect;
            foreach (Transform child in parent)
                if (!transform.IsChildOf(child) && child != settlementPanelRoot.transform)
                    child.gameObject.SetActive(false);
            _stationHud = new StationHud(station, parent, OnBackClicked);
            EscapeRouter.Register(_stationHud);
        }

        sealed class StationHud : IEscapeHandler
        {
            readonly BattleWaystation _station;
            readonly RoguelikeRunState _run = RoguelikeRunApi.Run;
            readonly Action _back;
            readonly RectTransform _root;
            readonly Camera _view;
            readonly RectTransform[] _gates = new RectTransform[2], _pins = new RectTransform[2];
            readonly RouteDoor[] _doors = new RouteDoor[2];
            readonly List<Button> _actions = new List<Button>();
            RectTransform _page, _pawn;
            RouteDoor _workshop;
            AttachmentId? _replace;
            Vector2 _size;
            bool _leaving, _flying;
            int _standing, _bagIndex;
            string _result = "";

            public StationHud(BattleWaystation station, Transform parent, Action back)
            {
                _station = station;
                _back = back;
                _root = RuntimeUiBuilder.CreateRect("Waystation", parent);
                RuntimeUiBuilder.Stretch(_root);
                _view = Camera.main;
                Refresh();
            }

            public int EscapePriority => 110;
            public bool HandleEscape()
            {
                if (!_leaving)
                {
                    if (BattleApi.IsPaused) BattleApi.Resume();
                    else BattleApi.Pause();
                    Refresh();
                }
                return true;
            }

            PieceState Pawn => _run.Pieces[_station.Selected];
            bool Exploring => !_run.HasPendingLoot && !_run.WorkshopPending;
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
                _back();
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
                    Action("StationResume", "继续试跳", () => HandleEscape());
                    Action("StationBack", "返回选关", Leave);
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
                var next = Button("StationSwitch", $"换棋 {Pawn.Id}号", () =>
                {
                    if (!_station.Select((_station.Selected + 1) % _run.PieceCount)) return;
                    _replace = null;
                    Refresh();
                });
                next.interactable = !_flying && _run.PieceCount > 1;
                UiKit.PlaceTopLeft((RectTransform)next.transform, 3, 2, new Vector2(76, 24));
                var home = Button("StationRecall", "回位", () =>
                {
                    _station.Recall();
                    Refresh();
                });
                home.interactable = !_flying;
                UiKit.PlaceTopLeft((RectTransform)home.transform, 81, 2, new Vector2(44, 24));
                var exit = Button("StationBack", "回选关", Leave);
                UiKit.PlaceTopLeft((RectTransform)exit.transform, _size.x - 61, 2, new Vector2(58, 24));
                string inventory = $"复活{_run.ReviveQuota}";
                foreach (var item in Pawn.Attachments)
                    inventory += "  " + RoguelikeCatalog.GetAttachment(item).DisplayName;
                if (_size.x > 242)
                    TextBar("StationKit", inventory, 128, 4, _size.x - 192, 20);

                _pawn = TextBar("StationPawn", Pawn.Id + "号", 0, 0, 26, 16);
                string hint;
                if (_run.HasPendingLoot) hint = Loot();
                else if (_run.WorkshopPending) hint = Workshop();
                else hint = Explore(gates);
                Arrange(_size.y - 14);
                TextBar("StationHint", hint, 3, _size.y - 46, _size.x - 6, 17);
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
                    return "精英奖励   双骰连掷或灌铅保底";
                }
                if (RoguelikeRunApi.HasDiceUpgradeLoot)
                    return Upgrades(false);
                if (_replace.HasValue)
                {
                    var replace = _replace.Value;
                    foreach (var old in new HashSet<AttachmentId>(Pawn.Attachments))
                    {
                        if (old == replace) continue;
                        Action("StationReplace" + old, "换下" + Short(old), () => Equip(replace, old));
                    }
                    Action("StationCancel", "取消", () => { _replace = null; Refresh(); });
                    return $"给{Pawn.Id}号装{Short(replace)}   换下哪件？";
                }
                foreach (var item in RoguelikeRunApi.LootPool)
                {
                    if (!RoguelikeRunApi.Unlocks.IsUnlocked(item)) continue;
                    if (item == AttachmentId.SpringBoots && Pawn.HasAttachment(item)) continue;
                    Action("StationLoot" + item, Short(item), () =>
                    {
                        if (Pawn.Attachments.Count < RoguelikeRules.MaxAttachmentsPerPiece) Equip(item, null);
                        else { _replace = item; Refresh(); }
                    });
                }
                if (RoguelikeRunApi.CanClaimDiceSet)
                    Action("StationLootDice", "七骰", () => Apply(RoguelikeRunApi.TryClaimDiceSet(), "全队共享七骰"));
                return $"给{Pawn.Id}号领奖   急救免复活费  甲防推  靴可二跳";
            }

            static string Short(AttachmentId id) => id == AttachmentId.SpringBoots ? "跳靴"
                : id == AttachmentId.ArmorShell ? "装甲" : "急救";

            void Equip(AttachmentId item, AttachmentId? replace) =>
                Apply(RoguelikeRunApi.TryClaimAttachment(Pawn.Id, item, replace), $"{Pawn.Id}号已装{Short(item)}");

            string Workshop()
            {
                var text = Upgrades(true);
                if (text == null)
                    Action("StationWorkshopDice", "组装七骰", () => Apply(
                        RoguelikeRunApi.TryWorkshopDice(), "全队共享七骰"));
                Action("StationSupply", $"复活+{RoguelikeRules.WorkshopReviveQuotaBonus}", () =>
                    Apply(RoguelikeRunApi.TryWorkshopResupply(), "已补给"));
                return text ?? "工坊   共享七骰或补充复活额度";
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
                if (bags.Count == 0) return hasBag ? $"已进化满   补给另加每组{RoguelikeRules.WorkshopTotalAmmoBonus}骰" : null;
                var bag = bags[_bagIndex % bags.Count];
                int id = bag.InstanceId;
                if (bags.Count > 1) Action("StationSwitchBag", "换组", () => { ++_bagIndex; Refresh(); });
                if (!bag.HasBranch(RoguelikeCatalog.DoubleRollBranch))
                    Action("StationDouble", "双骰", () => Apply(workshop ? RoguelikeRunApi.TryWorkshopDoubleRoll(id)
                        : RoguelikeRunApi.TryClaimDiceUpgrade(id, RoguelikeCatalog.DoubleRollBranch), "可双骰连掷"));
                if (!bag.HasBranch(RoguelikeCatalog.LoadedDiceBranch))
                    Action("StationLoaded", "灌铅", () => Apply(workshop ? RoguelikeRunApi.TryWorkshopLoadedDice(id)
                        : RoguelikeRunApi.TryClaimDiceUpgrade(id, RoguelikeCatalog.LoadedDiceBranch), "已灌铅保底"));
                return $"骰组{bag.DiceSetNumber}  余{bag.AmmoRemaining}   " + (workshop
                    ? $"升级或补给·每组+{RoguelikeRules.WorkshopTotalAmmoBonus}骰" : "双骰连掷或灌铅保底");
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
                    Action("StationConfirm", "前往" + MapName(door.MapNumber), () =>
                    {
                        if (_station.StandingAt == index && Exploring && RoguelikeRunApi.TryChooseDoor(door)) Leave();
                    });
                    string reward = door.NodeType == NodeType.Elite ? "护住排首·胜取骰组进化"
                        : door.NodeType == NodeType.Boss ? "首领战" : "清场·胜取战利品";
                    return door.Following.Left > 0 && !Compact
                        ? reward + $"   后继 {MapName(door.Following.Left)} / {MapName(door.Following.Right)}" : reward;
                }
                if (_flying) return "落稳再决定";
                if (_station.Rescued) return "已接回原位   不耗复活";
                return _result + "   点地试跳，点景窗跳往门前";
            }

            static string MapName(int map) => LevelAssetLibrary.TryGetLevel(map, out var asset)
                ? asset.displayName : "地图" + map;

            void CreateGate(int index, RouteDoor door)
            {
                var pin = RuntimeUiBuilder.CreateRect("StationFoot" + index, _page);
                var link = pin.gameObject.AddComponent<Image>();
                link.raycastTarget = false;
                link.color = _standing == index ? new Color32(255, 213, 99, 255) : PixelSkin.PaperWhite;
                _pins[index] = pin;
                var gate = Button("StationGate" + index, "", () =>
                {
                    if (Exploring && _station.JumpToDoor(index)) Refresh();
                });
                gate.interactable = !_flying;
                float width = Compact ? 81 : 106;
                float height = Compact ? 44 : 65;
                var rect = (RectTransform)gate.transform;
                rect.sizeDelta = new Vector2(width, height);
                _gates[index] = rect;
                var imageRoot = RuntimeUiBuilder.CreateRect("Destination", rect);
                UiKit.PlaceTopLeft(imageRoot, 3, 3, new Vector2(width - 6, height - 20));
                var image = imageRoot.gameObject.AddComponent<RawImage>();
                image.raycastTarget = false;
                image.texture = LevelSelectController.DestinationArt(door.MapNumber);
                if (image.texture != null)
                {
                    float aspect = (width - 6) / (height - 20);
                    float ratio = (float)image.texture.width / image.texture.height / aspect;
                    image.uvRect = ratio > 1 ? new Rect((1 - 1 / ratio) / 2, 0, 1 / ratio, 1)
                        : new Rect(0, (1 - ratio) / 2, 1, ratio);
                }
                string type = door.NodeType == NodeType.Elite ? "精英" : door.NodeType == NodeType.Boss ? "首领" : "普通";
                var label = UiKit.CreateText("GateName", rect, type + " " + MapName(door.MapNumber), UiSkin.Font.Hint,
                    TextAlignmentOptions.Center, PixelSkin.PaperWhite, null, wrap: false);
                UiKit.PlaceTopLeft(label.rectTransform, 1, height - 18, new Vector2(width - 2, 16));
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
                UiKit.PlaceTopLeft(_pawn, here.x - 13, here.y + 1, new Vector2(26, 16));
                if (!Exploring) return;
                for (int i = 0; i < 2; i++)
                {
                    if (_gates[i] == null) continue;
                    var rect = _gates[i];
                    var size = rect.sizeDelta;
                    Vector2 point = ProjectPoint(_station.Door(i));
                    float left = i == 0 ? 4 : _size.x - size.x - 4;
                    float top = Mathf.Clamp(point.y - size.y - 14, 28, Mathf.Max(28, _size.y - size.y - 48));
                    UiKit.PlaceTopLeft(rect, left, top, size);
                    var start = new Vector2(left + size.x * .5f, top + size.y - 2);
                    Vector2 line = point - start;
                    var pin = _pins[i];
                    pin.anchorMin = pin.anchorMax = Vector2.up;
                    pin.pivot = new Vector2(0, .5f);
                    pin.sizeDelta = new Vector2(line.magnitude, 2);
                    pin.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(-line.y, line.x) * Mathf.Rad2Deg);
                    pin.anchoredPosition = new Vector2(start.x, -start.y);
                }
            }

            RectTransform TextBar(string name, string label, float x, float y, float w, float h)
            {
                var panel = UiKit.CreatePanel(name, _page, Vector2.up, Vector2.up, new Vector2(x, -y), new Vector2(w, h));
                panel.gameObject.AddComponent<CanvasGroup>().blocksRaycasts = false;
                var caption = UiKit.CreateText("Caption", panel, label, UiSkin.Font.Hint,
                    TextAlignmentOptions.Center, PixelSkin.PaperWhite, null, wrap: false);
                UiKit.Stretch(caption.rectTransform);
                return panel;
            }

            Button Button(string name, string text, Action click)
            {
                var button = UiKit.ActionButton(name, _page, text, Vector2.zero, new Vector2(80, 24), null);
                var owner = _page;
                button.onClick.AddListener(() => { if (!_leaving && _page == owner) click(); });
                return button;
            }

            void Action(string name, string text, Action click)
            {
                var b = Button(name, text, click);
                UiKit.FitToLabel(b, 24);
                b.interactable = !_flying || BattleApi.IsPaused;
                _actions.Add(b);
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
