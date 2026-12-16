using System.Collections;
using System.Collections.Generic;
using CheckersBrawl.Battle;
using CheckersBrawl.Rendering.Pixelart;
using CheckersBrawl.UI.Skin;
using CheckersBrawl.Visual;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CheckersBrawl.UI
{
    public sealed partial class BattleHud
    {
        enum ImpactKind { Push, Damage, Exit }

        sealed class ImpactCue
        {
            public ImpactKind Kind;
            public RectTransform Root;
            public CanvasGroup Opacity;
            public Image Stripe;
            public TextMeshProUGUI Value, Detail;
            public BattleUnitView Unit;
            public Vector3 World;
            public Vector2 Size;
            public float Age, Lifetime;
            public int Loss, Hits;
            public bool Visible, Terminal, PriorTurn;
        }

        readonly Dictionary<(int team, int id, ImpactKind kind), ImpactCue> _impactByCrew = new();
        readonly List<ImpactCue> _impacts = new();
        readonly List<Rect> _impactAvoid = new();
        RectTransform _impactLayer;
        Camera _impactCamera;
        bool _settling;

        ImpactCue StartImpact(ImpactKind kind, int team, int id, Vector3? position = null)
        {
            if (_canvasRect == null) return null;
            var key = (team, id, kind);
            if (!_impactByCrew.TryGetValue(key, out var cue))
            {
                if (_impactLayer == null)
                {
                    _impactLayer = UiKit.CreateRect("ImpactReadouts", _canvasRect);
                    UiKit.Stretch(_impactLayer);
                    _impactLayer.SetAsFirstSibling();
                    _impactLayer.gameObject.AddComponent<ImpactProjectionPass>().Owner = this;
                }
                var root = UiKit.CreatePanel($"Impact_{kind}_{team}_{id}", _impactLayer,
                    Vector2.zero, Vector2.one * .5f, Vector2.zero, Vector2.one);
                var plate = root.Find("Plate").GetComponent<Image>();
                plate.raycastTarget = false;
                var opacity = root.gameObject.AddComponent<CanvasGroup>();
                opacity.blocksRaycasts = false;
                opacity.interactable = false;
                var stripe = UiKit.CreateRect("Kind", root).gameObject.AddComponent<Image>();
                stripe.raycastTarget = false;
                cue = new ImpactCue
                {
                    Kind = kind, Root = root, Opacity = opacity, Stripe = stripe,
                    Value = ImpactText("Value", root, UiSkin.Font.Body),
                    Detail = ImpactText("Detail", root, UiSkin.Font.Hint)
                };
                _impactByCrew.Add(key, cue);
            }
            if (!cue.Visible)
            {
                cue.Visible = true;
                cue.Root.gameObject.SetActive(true);
                cue.Opacity.alpha = 0f;
                cue.Age = float.PositiveInfinity;
                _impacts.Add(cue);
            }
            var side = BattleApi.Team(team);
            for (int i = 0; i < side.UnitCount; i++)
            {
                var unit = side.UnitAt(i);
                if (!unit.IsValid || unit.CrewId != id) continue;
                cue.Unit = unit;
                break;
            }
            cue.PriorTurn = false;
            cue.World = position ?? cue.Unit.Position;
            return cue;
        }

        static TextMeshProUGUI ImpactText(string name, RectTransform root, int size)
        {
            var text = UiKit.CreateText(name, root, "", size, TextAlignmentOptions.Center,
                PixelSkin.PaperWhite, null, wrap: false);
            text.raycastTarget = false;
            text.overflowMode = TextOverflowModes.Overflow;
            return text;
        }

        static void StyleImpact(ImpactCue cue, string value, string detail, Color32 color, float width, float life)
        {
            cue.Age = 0f;
            cue.Lifetime = life;
            bool two = detail.Length > 0;
            width = Mathf.Ceil(width * .5f) * 2f;
            float height = two ? 38f : 24f;
            cue.Size = new Vector2(width, height);
            cue.Root.sizeDelta = cue.Size;
            cue.Stripe.color = color;
            UiKit.PlaceTopLeft(cue.Stripe.rectTransform, 2f, 3f, new Vector2(2f, height - 6f));
            cue.Value.color = color;
            cue.Value.text = value;
            UiKit.PlaceTopLeft(cue.Value.rectTransform, 5f, 2f, new Vector2(width - 8f, 19f));
            cue.Detail.text = detail;
            cue.Detail.gameObject.SetActive(two);
            if (two) UiKit.PlaceTopLeft(cue.Detail.rectTransform, 5f, 20f, new Vector2(width - 8f, 14f));
        }

        void ReportDamage(CrewDamagedPayload damage)
        {
            if (damage.HealthRemoved <= 0) return;
            var cue = StartImpact(ImpactKind.Damage, damage.TeamIndex, damage.CrewId);
            if (cue == null) return;
            if (cue.Age > .32f || cue.Terminal) { cue.Loss = 0; cue.Hits = 0; }
            cue.Loss += damage.HealthRemoved;
            cue.Hits++;
            cue.Terminal = false;
            StyleImpact(cue, "-" + cue.Loss, cue.Hits > 1 ? $"连击 ×{cue.Hits}" : "",
                new Color32(255, 223, 153, 255), cue.Hits > 1 ? 62f : 45f, 1.02f);
        }

        void OnCrewPushed(CrewPushedPayload push)
        {
            var cue = StartImpact(ImpactKind.Push, push.TeamIndex, push.CrewId, push.Position);
            if (cue == null) return;
            cue.Terminal = false;
            StyleImpact(cue, "击退", "", new Color32(174, 230, 252, 255), 43f, .78f);
        }

        void ReportExit(CrewDiedPayload exit)
        {
            if (exit.Cause == CrewExitKind.Health &&
                _impactByCrew.TryGetValue((exit.TeamIndex, exit.CrewId, ImpactKind.Damage), out var damage) &&
                damage.Visible)
            {
                damage.World = exit.Position;
                damage.Terminal = true;
                StyleImpact(damage, "-" + damage.Loss, "生命耗尽", new Color32(255, 201, 115, 255), 67f, 1.28f);
                return;
            }

            var cue = StartImpact(ImpactKind.Exit, exit.TeamIndex, exit.CrewId, exit.Position);
            if (cue == null) return;
            cue.Terminal = true;
            var kind = _guideFeedback.ExitTitle(exit.CrewId, exit.TeamIndex, exit.Cause);
            string detail = (exit.Cause == CrewExitKind.Water || exit.Cause == CrewExitKind.OutOfBounds) &&
                exit.RemainingHealth > 0 ? $"余血损失 {exit.RemainingHealth}" : "";
            var color = exit.Cause == CrewExitKind.Water ? new Color32(166, 230, 255, 255)
                : new Color32(255, 213, 127, 255);
            StyleImpact(cue, kind, detail, color, detail.Length > 0 || kind.Contains("#") ? 88f : 70f, 1.46f);
        }

        // 换手后旧出局信息只作短时回执；不要让切镜把“红 3 出局”贴到另一枚活棋头上。
        // 仍按本来的寿命退场，不延长、阻断输入或盖住按钮。
        void DockPreviousExits()
        {
            foreach (ImpactCue cue in _impacts)
                if (cue.Terminal) cue.PriorTurn = true;
        }

        internal void PresentImpacts()
        {
            if (_impacts.Count == 0 || _canvasRect == null || BattleApi.IsPaused) return;
            if (_impactCamera == null) _impactCamera = Camera.main;
            if (_impactCamera == null) return;
            Vector2 size = _canvasRect.rect.size;
            _impactAvoid.Clear();
            AvoidImpactPanel(_mapFrame);
            AvoidImpactPanel(_objectiveRibbon);
            AvoidImpactPanel(teamBarRed?.segmentRoot);
            AvoidImpactPanel(teamBarBlue?.segmentRoot);
            AvoidImpactPanel(weaponPanelRoot?.transform as RectTransform);
            AvoidImpactPanel(operationPanelRoot?.transform as RectTransform);
            AvoidImpactPanel(centerButton?.transform as RectTransform);
            AvoidImpactPanel(overviewButton?.transform as RectTransform);
            AvoidImpactPanel(_legend);
            if (interaction != null && interaction.IsOperationActive)
            {
                var aim = interaction.AimImpactHit;
                if (aim.Kind != BallisticHitKind.None || interaction.AimTarget != Vector3.zero)
                {
                    Vector3 focus = aim.Kind != BallisticHitKind.None ? aim.Point : interaction.AimTarget;
                    if (ProjectImpact(focus, size, out var at))
                        _impactAvoid.Add(ImpactReadoutLayout.BoundsAt(at, new Vector2(36f, 36f)));
                }
            }

            for (int i = _impacts.Count - 1; i >= 0; i--)
            {
                var cue = _impacts[i];
                cue.Age += Time.deltaTime;
                if (cue.Age < cue.Lifetime) continue;
                cue.Root.gameObject.SetActive(false);
                cue.Visible = false;
                _impacts.RemoveAt(i);
            }

            // 多枚连续命中时，先保证出局和真扣血数，后排不携带生命信息的击退签。
            for (int pass = 0; pass < 3; pass++)
                for (int i = _impacts.Count - 1; i >= 0; i--)
                {
                    var cue = _impacts[i];
                    int priority = cue.Terminal ? 0 : cue.Kind == ImpactKind.Damage ? 1 : 2;
                    if (priority == pass) PlaceImpact(cue, size);
                }
        }

        void PlaceImpact(ImpactCue cue, Vector2 size)
        {
            if (!cue.Terminal && cue.Unit.IsValid && cue.Unit.Alive)
                cue.World = cue.Unit.Position;
            var head = cue.World + Vector3.up * (cue.Terminal ? 1.5f : CameraFraming.UnitVisualHeight + .28f);
            bool inFront = ProjectImpact(head, size, out var anchor);
            if (!cue.Terminal && (!inFront || anchor.x < -15f || anchor.x > size.x + 15f ||
                anchor.y < -15f || anchor.y > size.y + 15f))
            {
                cue.Opacity.alpha = 0f;
                return;
            }

            // 本体上缘只是候选锚，若改成从侧边或下方放，仍要让开实际棋子像素。
            Vector2 feet = default;
            bool avoidOwnBody = !cue.Terminal && inFront && ProjectImpact(cue.World, size, out feet);
            if (avoidOwnBody)
            {
                Vector2 low = Vector2.Min(anchor, feet) - new Vector2(11f, 4f);
                Vector2 high = Vector2.Max(anchor, feet) + new Vector2(11f, 4f);
                _impactAvoid.Add(Rect.MinMaxRect(low.x, low.y, high.x, high.y));
            }
            float lift = Mathf.Floor(7f * Mathf.Clamp01(cue.Age / .32f));
            float gap = cue.Terminal ? 6f : 8f;
            var suggested = cue.PriorTurn ? Vector2.zero : anchor + Vector2.up * (cue.Size.y * .5f + gap + lift);
            bool fit = ImpactReadoutLayout.TryPlace(size, cue.Size, suggested, _impactAvoid, out var position);
            if (avoidOwnBody) _impactAvoid.RemoveAt(_impactAvoid.Count - 1);
            cue.Opacity.alpha = fit ? Mathf.Clamp01((cue.Lifetime - cue.Age) / .22f) : 0f;
            if (!fit) return;
            cue.Root.anchoredPosition = position;
            _impactAvoid.Add(ImpactReadoutLayout.BoundsAt(position, cue.Size + new Vector2(4f, 4f)));
        }

        bool ProjectImpact(Vector3 world, Vector2 size, out Vector2 point)
        {
            Vector3 viewport = _impactCamera.WorldToViewportPoint(world);
            Vector2 xy = new Vector2(viewport.x, viewport.y);
            if (viewport.z <= 0f) xy = Vector2.one - xy; // 镜头背面的出局仍落在对应的屏幕边
            xy = PixelScaleContract.ViewToZoomed(xy, Vector2.one * .5f, Mathf.Max(1f, PixelartZoom.Current));
            point = Vector2.Scale(xy, size);
            if (float.IsNaN(point.x) || float.IsNaN(point.y))
            {
                point = new Vector2(size.x * .5f, size.y * .26f);
                return false;
            }
            return viewport.z > 0f;
        }

        void AvoidImpactPanel(RectTransform panel)
        {
            if (panel == null || !panel.gameObject.activeInHierarchy || panel.rect.width <= 0f) return;
            Vector2 shift = -_canvasRect.rect.min;
            Vector2 a = (Vector2)_canvasRect.InverseTransformPoint(panel.TransformPoint(panel.rect.min)) + shift;
            Vector2 b = (Vector2)_canvasRect.InverseTransformPoint(panel.TransformPoint(panel.rect.max)) + shift;
            _impactAvoid.Add(Rect.MinMaxRect(a.x - 3f, a.y - 3f, b.x + 3f, b.y + 3f));
        }

        IEnumerator SettleAfterExit(MatchFinishedPayload result)
        {
            // 胜负已提交，只推迟遮住最后一次反馈的结算遮罩。
            _settling = true;
            yield return new WaitForSeconds(CrewExitMotion.GateSeconds);
            if (isActiveAndEnabled) ShowSettlement(result);
        }
    }
}
