using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using CheckersBrawl.Battle;
using CheckersBrawl.Battle.Levels;
using CheckersBrawl.Rendering.Pixelart;
using CheckersBrawl.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace CheckersBrawl.Tests
{
    public sealed partial class NaturalRoguelikeChapterTests
    {
        // Device shim only: like FreeCameraInputTests, give the existing LateUpdate consumer
        // the pixels from a short middle-button drag. It cannot set view, hit or action state.
        [DefaultExecutionOrder(-1000)]
        sealed class CameraMouseAdapter : MonoBehaviour
        {
            static readonly FieldInfo IntentField = typeof(BattleInteractionController)
                .GetField("_intent", BindingFlags.Instance | BindingFlags.NonPublic);
            BattleInteractionController _controller;
            Vector2? _drag;
            public int Delivered { get; private set; }

            public void Bind(BattleInteractionController input)
            {
                Assert.NotNull(IntentField, "战斗鼠标采样槽变化，不能绕开正式玩家镜头验证");
                _controller = input;
            }

            public IEnumerator DeliverMiddleDrag(Vector2 pixels)
            {
                Assert.IsFalse(_drag.HasValue);
                int frame = Time.frameCount, before = Delivered;
                double start = Time.realtimeSinceStartupAsDouble;
                _drag = pixels;
                // A wall-clock delay alone is not an input frame. Wait for LateUpdate on
                // the existing controller, once, even if the machine slept during that frame.
                do { yield return null; }
                while (Time.frameCount == frame && Delivered == before &&
                    Time.realtimeSinceStartupAsDouble - start < 1);
                double elapsed = Time.realtimeSinceStartupAsDouble - start;
                if (elapsed >= .20 || Delivered != before + 1)
                    Debug.Log($"[RunDrag] frame={frame}→{Time.frameCount} wall={elapsed:F3} " +
                        $"delivered={before}→{Delivered} bound={_controller != null} enabled={isActiveAndEnabled}");
                Assert.AreEqual(before + 1, Delivered, "中键导航输入没有通过正常相机消费帧");
                // The original pan cadence includes the delivery frame. Do not add .2s to it.
                if (elapsed < .20)
                    yield return new WaitForSecondsRealtime((float)(.20 - elapsed));
            }

            void LateUpdate()
            {
                if (!_drag.HasValue || _controller == null) return;
                BattleIntentFrame sampled = _controller.LastIntent;
                sampled.MiddleDragHeld = true;
                sampled.MiddlePanDelta = _drag.Value;
                _drag = null;
                IntentField.SetValue(_controller, sampled);
                Delivered++;
            }
        }

        static IEnumerator ReframeVisiblePoint(CameraMouseAdapter mouse, TacticalPlayerPolicy tactical,
            Command cmd, Vector3 target, BattleTrace trace)
        {
            var driver = Object.FindObjectOfType<BattleCameraDriver>();
            var camera = Camera.main;
            if (driver == null || camera == null) yield break;
            float yawBefore = driver.FocusYawDegrees;
            Vector3 goalBefore = driver.GoalPosition;
            tactical.ReadOpenPointer(cmd.Crew, target, out var initial, out _, out string firstBlock);
            var hits = new List<RaycastResult>(10);

            for (int sweep = 0; sweep < 3; sweep++)
            {
                if (tactical.ReadOpenPointer(cmd.Crew, target, out _, out _, out _)) break;
                Rect rect = camera.pixelRect;
                if (!FindUncoveredPointer(rect, hits, out Vector2 destination)) break;
                var projection = camera.WorldToScreenPoint(target);
                Vector2 cursor = PixelScaleContract.ViewToZoomed((Vector2)projection, rect.center,
                    Mathf.Max(1f, PixelartZoom.Current));
                Vector2 delta = destination - cursor;
                // Middle drag projects ground motion onto the screen. Pitch makes its
                // vertical component shorter; after each real drag, measure instead of teleporting.
                delta.y /= Mathf.Clamp(Mathf.Abs(camera.transform.forward.y), .30f, 1f);
                Vector2 drag = Vector2.ClampMagnitude(delta, Mathf.Min(rect.width, rect.height) * .43f);
                if (drag.sqrMagnitude < 16f) break;
                yield return mouse.DeliverMiddleDrag(drag);
            }

            bool clear = tactical.ReadOpenPointer(cmd.Crew, target, out var finalCursor, out var surface, out string afterBlock);
            trace.Log("中键移镜 " + (clear ? "恢复可点" : "仍不可点") + $" 世界={target:F2} " +
                $"yaw={yawBefore:F1}→{driver.FocusYawDegrees:F1} 焦点={goalBefore:F2}→{driver.GoalPosition:F2} " +
                $"前={initial:F1} [{firstBlock}] 后={finalCursor:F1} [{afterBlock ?? "真实地形 " + surface.Point.ToString("F2")}]");
            if (clear && firstBlock != null)
            {
                Assert.IsTrue(driver.IsManualCamera, "恢复可点必须来自玩家手动移镜");
                Assert.That(Vector2.Distance(initial, finalCursor), Is.GreaterThan(2f));
            }
        }

        sealed class SurveyView
        {
            public bool OpenedOverview;
            public readonly List<Vector2> Drags = new List<Vector2>(2);
        }

        // Read only the rendered HUD markers, rounded to a coarse direction. A dot can
        // steer a drag, never supply a firing point, elevation or visibility verdict.
        static Vector3 SurveyFocus(Vector3 fallback, BattlePhysicsWorld world)
        {
            var map = Object.FindObjectOfType<BattleMinimap>();
            if (map == null || !map.isActiveAndEnabled || map.DotLayer == null) return fallback;
            var frame = MinimapFramingRules.ForArena(world.WorldWidth, world.WorldDepth).Mapping;
            var red = new List<Vector3>();
            var blue = new List<Vector3>();
            foreach (var dot in map.DotLayer.GetComponentsInChildren<Image>())
            {
                if (!dot.isActiveAndEnabled || dot.canvasRenderer.cull || dot.color.a < .99f ||
                    !dot.name.StartsWith("MinimapDot_")) continue;
                Vector2 uv = dot.rectTransform.anchorMin - Vector2.one * .5f;
                var coarse = new Vector3(Mathf.Round(uv.x * frame.CoverX / 2f) * 2f, 0f,
                    Mathf.Round(-uv.y * frame.CoverZ / 2f) * 2f);
                (dot.color.b > dot.color.r ? blue : red).Add(fallback + coarse);
            }
            float nearest = float.PositiveInfinity;
            Vector3 focus = fallback;
            foreach (var enemy in blue)
                foreach (var ally in red)
                {
                    float distance = (enemy - ally).sqrMagnitude;
                    if (distance >= nearest) continue;
                    nearest = distance;
                    focus = Vector3.Lerp(enemy, ally, .20f);
                }
            return focus;
        }

        static IEnumerator ScoutVisibleFarBank(CameraMouseAdapter mouse, BattleController battle, SurveyView visit,
            bool shotFirst = false)
        {
            var driver = Object.FindObjectOfType<BattleCameraDriver>();
            var hud = Object.FindObjectOfType<BattleHud>();
            var camera = Camera.main;
            if (driver == null || hud == null || camera == null) yield break;
            var overview = SerializedButton(hud, "overviewButton");
            visit.OpenedOverview = !driver.OverviewActive;
            if (visit.OpenedOverview)
            {
                Click(overview, "侦察：真实战局远景");
                yield return new WaitForSecondsRealtime(.30f);
                Assert.IsTrue(driver.OverviewActive, "使用正式远景而不是暗改投影");
            }

            // Control pans to board center. Shot-first may use the visible minimap instead.
            var world = battle.PhysicsWorld;
            Vector3 boardCenter = new Vector3(world.WorldWidth * .5f, driver.FocusPoint.y, world.WorldDepth * .5f);
            if (shotFirst) boardCenter = SurveyFocus(boardCenter, world);
            for (int step = 0; step < 2; step++)
            {
                Rect view = camera.pixelRect;
                Vector2 center = PixelScaleContract.ViewToZoomed((Vector2)camera.WorldToScreenPoint(boardCenter),
                    view.center, Mathf.Max(1f, PixelartZoom.Current));
                Vector2 clearMiddle = view.min + Vector2.Scale(view.size, new Vector2(.50f, .55f));
                Vector2 pixels = clearMiddle - center;
                pixels.y /= Mathf.Clamp(Mathf.Abs(camera.transform.forward.y), .30f, 1f);
                pixels = Vector2.ClampMagnitude(pixels, Mathf.Min(view.width, view.height) * .32f);
                if (pixels.sqrMagnitude < 15f * 15f) break;
                visit.Drags.Add(pixels);
                yield return mouse.DeliverMiddleDrag(pixels);
            }
        }

        static IEnumerator DepartSurvey(CameraMouseAdapter mouse, SurveyView visit)
        {
            for (int i = visit.Drags.Count - 1; i >= 0; i--)
            {
                yield return mouse.DeliverMiddleDrag(-visit.Drags[i]);
            }
            if (visit.OpenedOverview)
            {
                var hud = Object.FindObjectOfType<BattleHud>();
                Click(SerializedButton(hud, "overviewButton"), "侦察结束：恢复真实取景");
                yield return new WaitForSecondsRealtime(.28f);
            }
        }

        // The ordinary Center button just looks back at the nearest red pawn.
        // Spend the same single retry on an unread enemy's real health-bar button instead.
        static CrewBase FocusUnseenEnemy(BattleHud hud, BattleController battle, TacticalPlayerPolicy tactical, int firstSlot,
            CrewBase previouslyObserved = null)
        {
            var bar = typeof(BattleHud).GetField("teamBarBlue", BindingFlags.Instance | BindingFlags.NonPublic)
                ?.GetValue(hud) as BattleHud.TeamBarView;
            var events = EventSystem.current;
            if (bar?.segments == null || events == null) return null;
            var hits = new List<RaycastResult>(12);
            var roster = battle.GetTeam(1).Characters;
            int count = Mathf.Min(roster.Count, bar.segments.Length);
            for (int i = 0; i < count; ++i)
            {
                int slot = (firstSlot + i) % count;
                var foe = roster[slot];
                if (foe == null) continue;
                var button = bar.segments[slot]?.button;
                if (!foe.Alive || button == null || !button.isActiveAndEnabled || !button.IsInteractable() ||
                    (previouslyObserved != null ? previouslyObserved != foe : tactical.SeenFromCurrentView(foe))) continue;
                var graphic = button.targetGraphic;
                if (graphic == null || graphic.canvas == null) continue;
                var canvas = graphic.canvas.rootCanvas;
                var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
                var rect = (RectTransform)button.transform;
                Vector2 screen = RectTransformUtility.WorldToScreenPoint(camera, rect.TransformPoint(rect.rect.center));
                var pointer = new PointerEventData(events)
                {
                    button = PointerEventData.InputButton.Left,
                    position = screen,
                    pressPosition = screen,
                    eligibleForClick = true
                };
                events.RaycastAll(pointer, hits);
                if (hits.Count == 0 || ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject)
                    != button.gameObject) continue;
                pointer.pointerCurrentRaycast = pointer.pointerPressRaycast = hits[0];
                if (ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerClickHandler))
                    return foe;
            }
            return null;
        }

        static void LogBloodbarFrame(BattleTrace trace, CrewBase foe, float sinceClick, string frame)
        {
            var driver = Object.FindObjectOfType<BattleCameraDriver>();
            var camera = Camera.main;
            if (foe == null || driver == null || camera == null) return;
            Vector3 raw = camera.WorldToScreenPoint(foe.PhysicsCenter);
            Vector2 pixel = PixelScaleContract.ViewToZoomed((Vector2)raw, camera.pixelRect.center,
                Mathf.Max(1f, PixelartZoom.Current));
            trace.Log($"蓝血条帧 {frame} +{Time.realtimeSinceStartup - sinceClick:F3}s id={foe.CrewId}" +
                $" alive={foe.Alive} ground={foe.IsGrounded} world={foe.PhysicsCenter:F3} cursor={pixel:F1} z={raw.z:F2}" +
                $" cam={camera.transform.position:F3} yaw={driver.FocusYawDegrees:F1} focus={driver.FocusPoint:F3}" +
                $" goal={driver.GoalPosition:F3} overview={driver.OverviewActive}");
        }

        static IEnumerator LogBloodbarEarlyFrame(BattleTrace trace, CrewBase foe, float sinceClick)
        {
            while (Time.realtimeSinceStartup - sinceClick < .10f) yield return null;
            LogBloodbarFrame(trace, foe, sinceClick, "0.10");
        }

        static bool FindUncoveredPointer(Rect viewport, List<RaycastResult> hits, out Vector2 point)
        {
            // Find empty screen space after the operation card really appears, not a
            // predetermined map point or a guess about the player's HUD dimensions.
            foreach (var uv in new[]
            {
                new Vector2(.50f, .53f), new Vector2(.50f, .63f),
                new Vector2(.38f, .57f), new Vector2(.62f, .57f), new Vector2(.40f, .68f)
            })
            {
                point = viewport.min + Vector2.Scale(viewport.size, uv);
                var events = EventSystem.current;
                if (events == null) continue;
                events.RaycastAll(new PointerEventData(events) { position = point }, hits);
                if (!hits.Exists(h => h.module is GraphicRaycaster)) return true;
            }
            point = default;
            return false;
        }
    }
}
