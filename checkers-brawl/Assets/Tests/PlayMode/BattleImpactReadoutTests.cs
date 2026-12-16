using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using CheckersBrawl.Battle;
using CheckersBrawl.Battle.Levels;
using CheckersBrawl.Core;
using CheckersBrawl.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace CheckersBrawl.Tests
{
    public sealed class BattleImpactReadoutTests
    {
        [Test]
        public void ImpactLayout_StaysOnPixelGridAndClearsReticleEvenAtScreenEdges()
        {
            foreach (var view in new[] { new Vector2(160f, 120f), new Vector2(426f, 240f), new Vector2(960f, 540f) })
                foreach (var target in new[] { new Vector2(-12f, -9f), new Vector2(view.x + 31f, view.y + 9f),
                    new Vector2(view.x * .5f, view.y * .5f) })
                {
                    var size = new Vector2(78f, 37f);
                    var blocked = new List<Rect>
                    {
                        ImpactReadoutLayout.BoundsAt(view * .5f, new Vector2(30f, 28f))
                    };
                    Assert.That(ImpactReadoutLayout.TryPlace(view, size, target, blocked, out var one), Is.True);
                    Rect card = ImpactReadoutLayout.BoundsAt(one, size);
                    Assert.That(card.Overlaps(blocked[0]), Is.False, "弹字不得盖住准星");
                    Assert.That(one.x, Is.EqualTo(Mathf.Round(one.x)));
                    Assert.That(one.y, Is.EqualTo(Mathf.Round(one.y)));
                    Assert.That(card.min.x >= 5f && card.min.y >= 5f &&
                        card.max.x <= view.x - 5f && card.max.y <= view.y - 5f, Is.True);
                    blocked.Add(card);
                    Assert.That(ImpactReadoutLayout.TryPlace(view, size, target, blocked, out var two), Is.True);
                    Assert.That(ImpactReadoutLayout.BoundsAt(two, size).Overlaps(card), Is.False,
                        "相邻或连续读数不能互盖");
                }
        }

        [UnityTest]
        public IEnumerator ImpactFeedback_RealHealthLossPushWaterAndBoundsReadDifferently()
        {
            HeadlessFrustumNoise.Suppress();
            HotSeatSession.Exit();
            var health = new List<CrewDamagedPayload>();
            var deaths = new List<CrewDiedPayload>();
            var pushes = new List<CrewPushedPayload>();
            void Hit(CrewDamagedPayload e) => health.Add(e);
            void Died(CrewDiedPayload e) => deaths.Add(e);
            void Pushed(CrewPushedPayload e) => pushes.Add(e);

            try
            {
                yield return SceneFlowTests.LoadBootstrapperFresh();
                yield return SceneFlowTests.WaitForScene(SceneNames.MainMenu);
                yield return SceneFlowTests.WaitForTransitionEnd();
                Assert.That(PendingLevel.SetPending(1), Is.True);
                EventBus.Publish(SceneEvents.ChangeScene, SceneNames.Battle);
                yield return SceneFlowTests.WaitForScene(SceneNames.Battle);
                yield return SceneFlowTests.WaitForTransitionEnd();
                var battle = Object.FindObjectOfType<BattleController>();
                var hud = Object.FindObjectOfType<BattleHud>();
                Assert.NotNull(battle);
                Assert.NotNull(hud);
                Assert.NotNull(Camera.main);
                var canvas = hud.GetComponentInParent<Canvas>().GetComponent<RectTransform>();
                var pawns = battle.GetTeam(0).Characters.Where(c => c.Alive).OrderBy(c =>
                {
                    var p = Camera.main.WorldToViewportPoint(c.transform.position);
                    return (new Vector2(p.x, p.y) - Vector2.one * .5f).sqrMagnitude;
                }).ToArray();
                Assert.That(pawns.Length, Is.EqualTo(4));
                int wetNumber = battle.GetTeam(0).IndexOf(pawns[2]) + 1;
                int outsideNumber = battle.GetTeam(0).IndexOf(pawns[3]) + 1;
                EventBus.Subscribe(BattleEvents.CrewDamaged, Hit);
                EventBus.Subscribe(BattleEvents.CrewDied, Died);
                EventBus.Subscribe(BattleEvents.CrewPushed, Pushed);
                var hit = pawns[0];
                health.Clear();
                int old = hit.Health;
                hit.SubtractHealth(9f);
                hit.SubtractHealth(12f);
                Assert.That(health.Select(h => h.HealthRemoved), Is.EqualTo(new[] { 9, 12 }));
                Assert.That(hit.Health, Is.EqualTo(old - 21));
                var damage = Cue(canvas, hit, "Damage");
                Assert.That(Text(damage, "Value"), Is.EqualTo("-21"));
                StringAssert.Contains("×2", Text(damage, "Detail"));

                var pushed = pawns[1];
                old = pushed.Health;
                pushed.ApplyImpulseDelta(new Vector3(1.1f, .6f, .18f), reportPushOnly: true);
                Assert.That(pushed.Health, Is.EqualTo(old));
                Assert.That(pushes.Any(p => p.CrewId == pushed.CrewId), Is.True);
                Assert.That(Text(Cue(canvas, pushed, "Push"), "Value"), Is.EqualTo("击退"));
                Assert.That(health.Any(h => h.CrewId == pushed.CrewId), Is.False);

                var wet = pawns[2];
                wet.SubtractHealth(33f);
                int remaining = wet.Health;
                var dip = wet.transform.position;
                dip.y = battle.WaterWorldY - .18f;
                wet.transform.position = dip;
                Assert.That(wet.CheckWaterDeath(battle.WaterWorldY), Is.True);
                var waterEvent = deaths.Single(d => d.CrewId == wet.CrewId);
                Assert.That(waterEvent.Cause, Is.EqualTo(CrewExitKind.Water));
                Assert.That(waterEvent.RemainingHealth, Is.EqualTo(remaining));
                var drowned = Cue(canvas, wet, "Exit");
                AssertExitTitle(drowned, $"红#{wetNumber} 落水");
                Assert.That(Text(drowned, "Detail"), Is.EqualTo($"余血损失 {remaining}"));
                Assert.That(Text(Cue(canvas, wet, "Damage"), "Value"), Is.EqualTo("-33"),
                    "前一击与落水失去的余血不可合计");
                Assert.That(health.Count(d => d.CrewId == wet.CrewId), Is.EqualTo(1),
                    "落水绝不能新增伪伤害广播");

                int lastHealth = hit.Health;
                hit.SubtractHealth(lastHealth + 250f);
                Assert.That(hit.Health, Is.Zero);
                Assert.That(health.Last().HealthRemoved, Is.EqualTo(lastHealth));
                Assert.That(health.Last().Damage, Is.GreaterThan(lastHealth), "原攻击结算量仍归游戏逻辑");
                Assert.That(deaths.Single(d => d.CrewId == hit.CrewId).Cause, Is.EqualTo(CrewExitKind.Health));
                Assert.That(Text(damage, "Detail"), Is.EqualTo("生命耗尽"));
                Assert.That(Text(damage, "Value"), Is.EqualTo("-" + (lastHealth + 21)),
                    "快速连续实伤可合计，但不得写出过量攻击值");
                Assert.That(damage.GetComponent<CanvasGroup>().blocksRaycasts, Is.False);

                var outside = pawns[3];
                int offHealth = outside.Health;
                var world = battle.PhysicsWorld;
                Assert.That(world.WorldWidth > 0f && world.WorldDepth > 0f, Is.True, "正式地图须配边界");
                float limit = world.WorldWidth + CrewPhysicsRules.DefaultOutOfBoundsMargin;
                var start = new Vector3(limit - .48f, world.WaterWorldY + 7f, world.WorldDepth * .5f);
                var root = start - outside.ColliderCenterOffset;
                Assert.NotNull(outside.Body);
                Assert.That(outside.Body.isKinematic, Is.True, "须由正式棋子自己积分");
                // kinematic + Interpolate 持有物理姿态：只写 Transform 会在固定步被原刚体姿态盖回。
                outside.Body.position = root;
                outside.transform.position = root;
                Physics.SyncTransforms();
                Assert.That(outside.PhysicsCenter.x, Is.EqualTo(start.x).Within(.02f));
                CrewPhysicsRules.CheckBounds(world, outside.PhysicsCenter, out bool wetAtStart, out bool farAtStart);
                Assert.That(wetAtStart || farAtStart, Is.False, "棋子起步在干燥边界内，随后实际跨过去");
                float launchTick = Time.fixedTime;
                outside.ApplyLaunchVelocity(Vector3.right * 10f);
                for (int tick = 0; tick < 24 && outside.Alive; tick++)
                    yield return new WaitForFixedUpdate();
                string trace = $"pos={outside.PhysicsCenter:F2} limit={limit:F2} v={outside.CurrentVelocity:F2} " +
                    $"rigid={outside.Body.position:F2} water={outside.Drowned} fixed={Time.fixedTime - launchTick:F3}";
                Assert.That(Time.fixedTime, Is.GreaterThan(launchTick), trace);
                Assert.That(outside.WentOutOfBounds, Is.True, "须经过真实确定性物理边界：" + trace);
                var outNotice = deaths.Single(d => d.CrewId == outside.CrewId);
                Assert.That(outNotice.Cause, Is.EqualTo(CrewExitKind.OutOfBounds));
                Assert.That(outNotice.Position.x + outside.ColliderCenterOffset.x, Is.GreaterThan(limit));
                var outCue = Cue(canvas, outside, "Exit");
                AssertExitTitle(outCue, $"红#{outsideNumber} 出界");
                Assert.That(Text(outCue, "Detail"), Is.EqualTo($"余血损失 {offHealth}"));
                Assert.That(health.Any(h => h.CrewId == outside.CrewId), Is.False);
                yield return null;
                AssertShownWithin(outCue, canvas);
                AssertShownWithin(drowned, canvas);

            }
            finally
            {
                EventBus.Unsubscribe(BattleEvents.CrewDamaged, Hit);
                EventBus.Unsubscribe(BattleEvents.CrewDied, Died);
                EventBus.Unsubscribe(BattleEvents.CrewPushed, Pushed);
                PendingLevel.ClearPending();
            }
        }

        static RectTransform Cue(RectTransform canvas, CrewBase pawn, string kind)
        {
            var r = canvas.Find($"ImpactReadouts/Impact_{kind}_{pawn.TeamIndex}_{pawn.CrewId}");
            Assert.NotNull(r, $"缺 {kind} 信号：{pawn.CrewId}");
            return (RectTransform)r;
        }

        static void AssertExitTitle(RectTransform cue, string expected)
        {
            Assert.That(Text(cue, "Value"), Is.EqualTo(expected));
            var label = cue.Find("Value").GetComponent<MaskableGraphic>();
            var preferred = (float)label.GetType().GetProperty("preferredWidth").GetValue(label);
            Assert.That(preferred, Is.InRange(.1f, label.rectTransform.rect.width + .5f),
                "原字号和原宽度必须容纳队伍、棋号和原因");
        }

        static string Text(RectTransform cue, string field)
        {
            var g = cue.Find(field).GetComponent<MaskableGraphic>();
            return (string)g.GetType().GetProperty("text").GetValue(g);
        }

        static void AssertShownWithin(RectTransform cue, RectTransform canvas)
        {
            Assert.That(cue.GetComponent<CanvasGroup>().alpha, Is.GreaterThan(.75f), "离屏淘汰仍须给可见数字");
            var c = new Vector3[4];
            cue.GetWorldCorners(c);
            foreach (Vector3 corner in c)
                Assert.That(canvas.rect.Contains((Vector2)canvas.InverseTransformPoint(corner)), Is.True,
                    "边角读数不能被裁掉");
        }
    }
}
