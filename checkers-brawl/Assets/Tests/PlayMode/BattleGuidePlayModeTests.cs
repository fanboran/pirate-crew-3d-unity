using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using CheckersBrawl.ArtReview;
using CheckersBrawl.Battle;
using CheckersBrawl.Battle.Levels;
using CheckersBrawl.Core;
using CheckersBrawl.Data;
using CheckersBrawl.Rendering.Pixelart;
using CheckersBrawl.UI;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace CheckersBrawl.Tests
{
    public sealed class BattleGuidePlayModeTests
    {
        BattleController _battle;
        BattleInteractionController _input;
        Canvas _canvas;
        RectTransform _orders, _field, _legend;
        TextMeshProUGUI _guide;
        AimMode _oldAim;
        int _oldScale, _oldReview;

        [SetUp]
        public void Begin()
        {
            HeadlessFrustumNoise.Suppress();
            _oldAim = AimSettings.Mode;
            _oldScale = PixelScaleService.AppliedUnit;
            _oldReview = ArtReviewCaptureOverride.LevelNumber;
            AimSettings.SetCached(AimMode.Point);
            ArtReviewCaptureOverride.LevelNumber = 0;
        }

        [TearDown]
        public void End()
        {
            if (_input != null) _input.ReviewPointAimWorldTarget = null;
            PixelScaleService.SetScale(_oldScale);
            AimSettings.SetCached(_oldAim);
            ArtReviewCaptureOverride.LevelNumber = _oldReview;
            PendingLevel.ClearPending();
            BattleApi.ForceResume();
        }

        [UnityTest]
        public IEnumerator CloudWalkOpeningCanSpreadOutHitBlueAndGetTheTurnBack()
        {
            yield return Open();
            var actor = _battle.GetTeam(0).FirstAlive();
            Assert.IsTrue(_input.SelectUnit(actor));
            yield return Until(() => _guide.text.Contains("队友挤在同层") || _guide.text.Contains("别扎堆"),
                "真实开局同层站位会被一个坠星舱覆盖，应当在出招前提醒");
            Assert.AreEqual(BattleFootingAdvice.SharedImpact, BattleApi.FootingAdvice(forLanding: false));
            FindButton("ThrowSelfButton").onClick.Invoke();

            // 从正式出生点跨沟到主台，或退到另一侧上层。两个方向都读实际台面，不移棋、不注入速度。
            Vector3 departure = actor.PhysicsCenter;
            var world = _battle.PhysicsWorld;
            Vector3 destination = default;
            foreach (var xz in new[] { new Vector2(20, 15), new Vector2(18.8f, 15.9f),
                new Vector2(20.2f, 15.2f), new Vector2(33.2f, 25.2f), new Vector2(33.4f, 24.4f) })
            {
                float floor = world.SampleSurfaceY(xz.x, xz.y, out bool water, out bool absent);
                if (water || absent) continue;
                _input.ReviewPointAimWorldTarget = new Vector3(xz.x, floor, xz.y);
                yield return null;
                yield return null;
                if (_input.AimImpactHit.Normal.y < .55f ||
                    _input.AimImpactHit.Kind != BallisticHitKind.Floor ||
                    _input.AimPathObstructed || _input.AimTargetClamped ||
                    BattleApi.FootingAdvice(forLanding: true) != BattleFootingAdvice.None)
                    continue;
                if (Vector3.Distance(_input.AimImpactHit.Point, departure) < 6f) continue;
                destination = _input.AimImpactHit.SurfacePoint;
                break;
            }
            Assert.AreNotEqual(Vector3.zero, destination, "开局既有真实可跳路线，不能只显示‘有危险’");
            Assert.That(_guide.text, Does.Not.Contain("成团").And.Not.Contain("靠边"));
            BattleApi.ConfirmOperation();
            _input.ReviewPointAimWorldTarget = null;
            yield return Until(() => _input.State == InteractionState.SelectedIdle && actor.IsGrounded,
                "真实跳跃未按预告落定");
            Assert.That(Vector3.Distance(actor.PhysicsCenter - Vector3.up * actor.WorldHalfExtents.y, destination),
                Is.LessThan(.75f));
            Assert.AreEqual(actor.CrewId, BattleApi.Selection.Unit.CrewId);
            Assert.IsTrue(BattleApi.Selection.Unit.CanUseItem, "找好站位仍明确拥有出手机会");

            // 正常玩家用一次落舱反制，真实 CPU 拿到下一手；不调用任何强制胜负或伤害接口。
            var blue = _battle.GetTeam(1);
            var target = blue.FirstAlive();
            int before = target.Health;
            blue.AiControlled = true;
            Assert.IsTrue(BattleApi.SelectWeapon((int)WeaponId.Anchor));
            _input.ReviewPointAimWorldTarget = target.transform.position;
            yield return Until(() => _input.FieldTargetValid, "跳后没有可用的正常出手");
            Assert.AreEqual(0, BattleApi.Aim.AnchorFriendlies, "先分散再出手，不以自伤换用例过关");
            yield return Until(() => _guide.text.Contains("同层") && _guide.text.Contains("自己"),
                "即使圈内暂时没有友军，也应在落舱前知道同层会伤到自己。");
            Assert.That(_guide.text, Does.Contain("回车确认").And.Not.Contain("粉色棋"));
            yield return null;
            Canvas.ForceUpdateCanvases();
            _guide.ForceMeshUpdate();
            Assert.AreEqual(2, _guide.textInfo.lineCount, "风险与确认键各占一行，不让末字掉到下一行");
            Assert.That(_guide.textBounds.size.x, Is.LessThanOrEqualTo(_guide.rectTransform.rect.width + .6f));
            yield return DemoCapture.Observe("battle-anchor-risk");
            int blueMoves = 0;
            void Action(ActionSelectedPayload p)
            {
                if (p.TeamIndex == 1 && p.Kind != BattleActionKind.EndGo) blueMoves++;
            }
            EventBus.Subscribe(BattleEvents.ActionSelected, Action);
            try
            {
                BattleApi.ConfirmOperation();
                _input.ReviewPointAimWorldTarget = null;
                yield return Until(() => target.Health < before, "真实落舱应命中对方");
                yield return Until(() => _battle.CurrentTeam.TeamIndex == 1, "自然交给电脑方");
                yield return Until(() => _battle.CurrentTeam.TeamIndex == 0 && !_battle.IsAnythingActive(),
                    "电脑正常行动并落定后，应归还红方", 14f);
                Assert.Greater(blueMoves, 0, "验证一次真实 CPU 跳或道具链，不能跳过敌方");
                Assert.IsNull(_battle.CurrentTeam.SelectedCharacter, "还手后仍由玩家选棋");
            }
            finally { EventBus.Unsubscribe(BattleEvents.ActionSelected, Action); }
        }

        [UnityTest]
        public IEnumerator FirstRedTurnTeachesPlanAndKeysThenTheSamePawnCanShootAfterJump()
        {
            yield return Open();
            Assert.That(_guide.text, Does.Contain("左键选红棋").And.Not.Contain("Q "));
            yield return DemoCapture.Observe("46-select");
            var red = _battle.CurrentTeam.Characters.First(c => c.Alive && c.IsGrounded);
            Assert.IsTrue(_input.SelectUnit(red));
            yield return Until(() => _guide.text.Contains("先跳再用道具"), "选中后的行动选择没有显示。");

            Button jump = FindButton("ThrowSelfButton");
            jump.onClick.Invoke();
            yield return Until(() => _guide.text.Contains("左键起跳"), "没有给默认落点模式的具体操作。");
            Assert.That(_guide.text, Does.Contain("回车").And.Contain("Q 切手动").And.Not.Contain("W/S"));
            yield return DemoCapture.Observe("47-map-aim");
            Assert.IsTrue(BattleApi.ToggleAimMode());
            yield return Until(() => _guide.text.Contains("W/S"), "切到手动后没有换快捷键提示。");
            Assert.That(_guide.text, Does.Contain("A/D").And.Contain("空格").And.Contain("Shift").And.Contain("回车"));
            yield return DemoCapture.Observe("48-angles");
            int allGuides = _canvas.GetComponentsInChildren<TMP_Text>()
                .Count(t => t.gameObject.activeInHierarchy && t.text.Contains("Q 切"));
            Assert.That(allGuides, Is.EqualTo(1), "同一个切换键不在标题和提示条各写一次。");
            Assert.IsTrue(BattleApi.ToggleAimMode());
            _input.ReviewPointAimWorldTarget = red.PhysicsCenter - Vector3.up * red.WorldHalfExtents.y;
            yield return Until(() => _input.AimImpactHit.Kind == BallisticHitKind.Floor, "正式碰撞中没有找到支持。");
            BattleApi.ConfirmOperation();
            Assert.AreEqual(InteractionState.Executing, _input.State);
            _input.ReviewPointAimWorldTarget = null;
            yield return Until(() => _input.State == InteractionState.SelectedIdle && _guide.text.Contains("还能用道具"),
                "正常落地后没有给同一棋子的下一步。");
            Assert.That(BattleApi.Selection.Unit.CrewId, Is.EqualTo(red.CrewId));
            yield return DemoCapture.Observe("49-walk-or-item");
            Assert.IsFalse(jump.interactable);
            Assert.IsTrue(BattleApi.Selection.Unit.CanUseItem);
            FindButton("EndGoButton").onClick.Invoke();
            yield return Until(() => _battle.CurrentTeam.TeamIndex == 1 && _guide.text.Contains("左键选蓝棋"),
                "热座蓝方应接手并显示可选蓝棋。");
            _battle.GetTeam(1).AiControlled = true;
            yield return Until(() => _guide.text == "蓝方行动中", "AI 轮不能显示给人类的按键提示。");
        }

        [UnityTest]
        public IEnumerator ActionHoverAndNarrowManualGuideStayReadableAndDoNotInterceptCommands()
        {
            yield return Open();
            Assert.IsTrue(PixelScaleService.SetScale(4));
            _field.anchorMin = _field.anchorMax = _field.pivot = Vector2.zero;
            _field.anchoredPosition = Vector2.zero;
            // Same 640×480 @ 4X role as the live rack regression.
            _field.sizeDelta = new Vector2(160f, 120f);
            yield return null;
            Canvas.ForceUpdateCanvases();

            Assert.IsTrue(_input.SelectUnit(_battle.CurrentTeam.Characters.First(c => c.Alive)));
            yield return Until(() => _orders.gameObject.activeInHierarchy, "没有显示选中操作面板。");
            yield return Until(() => _guide.text.Contains("先跳再用道具"), "最窄档首手说明丢失。");
            Canvas.ForceUpdateCanvases();
            Assert.That(Edges(_legend).yMin, Is.GreaterThanOrEqualTo(Edges(_orders).yMax + .5f),
                "首手提示不能盖住红方编号与生命值");
            Assert.That(Edges(_legend).yMax, Is.LessThanOrEqualTo(_field.rect.yMax - 20.5f),
                "首手提示不能被回合条遮住");
            var jump = FindButton("ThrowSelfButton");
            var end = FindButton("EndGoButton");
            yield return CheckTip(jump, "跳跃", "落地后仍可用道具");
            yield return CheckTip(end, "结束回合", "落定后");
            Assert.IsTrue(BattleApi.ToggleAimMode());
            jump.onClick.Invoke();
            yield return Until(() => _guide.text.Contains("W/S"), "窄窗手动说明消失。");
            _guide.ForceMeshUpdate();
            Canvas.ForceUpdateCanvases();

            Assert.That(_guide.text, Does.Contain("Shift").And.Contain("回车").And.Contain("Q 切落点"));
            Assert.IsFalse(_guide.isTextOverflowing, "实际字体在紧凑画幅内不能截断。");
            Assert.That(_guide.textBounds.size.x, Is.LessThanOrEqualTo(_guide.rectTransform.rect.width + .6f));
            Assert.That(_guide.textBounds.size.y, Is.LessThanOrEqualTo(_guide.rectTransform.rect.height + .6f));
            var operation = _field.Find("OperationPanel") as RectTransform;
            Assert.NotNull(operation);
            Assert.That(Edges(_legend).yMin, Is.GreaterThanOrEqualTo(Edges(operation).yMax + .5f),
                "最窄时提示应在操作窗上方而非盖在按钮上。");
            Assert.That(Edges(_legend).yMax, Is.LessThanOrEqualTo(_field.rect.yMax - 20.5f),
                "最窄手动提示不能被回合条遮住");
            yield return DemoCapture.Observe("49-narrow-manual-guide");
            Assert.IsFalse(_legend.GetComponent<CanvasGroup>().blocksRaycasts);
            Assert.IsFalse(_guide.raycastTarget);
            CanvasRayDoesNotHit(_legend);
        }

        IEnumerator Open()
        {
            Assert.IsTrue(PendingLevel.SetPending(1));
            void Loaded(Scene scene, LoadSceneMode mode)
            {
                if (scene.name != SceneNames.Battle) return;
                var battle = Object.FindObjectOfType<BattleController>();
                if (battle != null) battle.GetTeam(0).AiControlled = battle.GetTeam(1).AiControlled = false;
            }
            SceneManager.sceneLoaded += Loaded;
            try { yield return SceneManager.LoadSceneAsync(SceneNames.Battle); }
            finally { SceneManager.sceneLoaded -= Loaded; }

            _battle = Object.FindObjectOfType<BattleController>();
            _input = Object.FindObjectOfType<BattleInteractionController>();
            var hud = Object.FindObjectOfType<BattleHud>();
            Assert.NotNull(hud);
            _canvas = hud.GetComponentInParent<Canvas>();
            _orders = _canvas.GetComponentsInChildren<RectTransform>(true).Single(t => t.name == "WeaponPanel");
            _field = (RectTransform)_orders.parent;
            _legend = (RectTransform)_field.Find("ControlLegend");
            Assert.NotNull(_legend, "使用已有战斗提示区，不另建页面。");
            _guide = _legend.GetComponentInChildren<TextMeshProUGUI>(true);
            Assert.NotNull(_guide);
            yield return Until(() => _battle.CurrentTeam != null && !_battle.IsAnythingActive() &&
                _guide.text.Contains("左键选红棋"), "正式开局未显示可执行的第一个输入。");
        }

        Button FindButton(string name) => _orders.GetComponentsInChildren<Button>(true).Single(b => b.name == name);

        IEnumerator CheckTip(Button source, string title, string body)
        {
            var hover = source.GetComponent<BattleWeaponHover>();
            Assert.NotNull(hover);
            hover.OnPointerEnter(null);
            yield return Until(() => _canvas.transform.Find("BattleWeaponTooltip") != null, title + " 没有悬停说明。");
            var card = (RectTransform)_canvas.transform.Find("BattleWeaponTooltip");
            Assert.That(card.Find("Name").GetComponent<TMP_Text>().text, Is.EqualTo(title));
            Assert.That(card.Find("Use").GetComponent<TMP_Text>().text, Does.Contain(body));
            Assert.IsFalse(card.GetComponent<CanvasGroup>().blocksRaycasts);
            CanvasRayDoesNotHit(card);
            hover.OnPointerExit(null);
            yield return null;
        }

        Rect Edges(RectTransform rect)
        {
            var corners = new Vector3[4];
            rect.GetWorldCorners(corners);
            return Rect.MinMaxRect(corners.Min(v => _field.InverseTransformPoint(v).x),
                corners.Min(v => _field.InverseTransformPoint(v).y),
                corners.Max(v => _field.InverseTransformPoint(v).x),
                corners.Max(v => _field.InverseTransformPoint(v).y));
        }

        void CanvasRayDoesNotHit(RectTransform item)
        {
            Canvas.ForceUpdateCanvases();
            var cam = _canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : _canvas.worldCamera;
            var point = RectTransformUtility.WorldToScreenPoint(cam, item.TransformPoint(item.rect.center));
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = point }, hits);
            Assert.IsFalse(hits.Any(h => h.gameObject.transform == item || h.gameObject.transform.IsChildOf(item)));
        }

        static IEnumerator Until(Func<bool> ok, string failure, float seconds = 10f)
        {
            float deadline = Time.realtimeSinceStartup + seconds;
            while (!ok() && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.IsTrue(ok(), failure);
        }
    }
}
