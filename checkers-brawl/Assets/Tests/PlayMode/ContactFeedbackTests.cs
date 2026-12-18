using System.Collections;
using System.Linq;
using CheckersBrawl.Battle;
using CheckersBrawl.Battle.Levels;
using CheckersBrawl.Core;
using CheckersBrawl.Visual;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace CheckersBrawl.Tests
{
    public class ContactFeedbackTests
    {
        BattleController _battle;
        [UnitySetUp]
        public IEnumerator SetUp()
        {
            HeadlessFrustumNoise.Suppress();
            Assert.IsTrue(PendingLevel.SetPending(1));
            yield return SceneManager.LoadSceneAsync(SceneNames.Battle);
            _battle = Object.FindObjectOfType<BattleController>();
            Assert.NotNull(_battle);
            _battle.GetTeam(0).AiControlled = false;
            _battle.GetTeam(1).AiControlled = false;
            yield return new WaitForSeconds(.4f);
        }

        [TearDown]
        public void ClearPending() => PendingLevel.ClearPending();

        [UnityTest]
        public IEnumerator Contact_ChipHitThenRealLaunchThenExit_AreDifferentStates()
        {
            var pawn = _battle.GetTeam(0).Characters.First(c => c.IsGrounded);
            var animator = pawn.GetComponent<CrewVisualAnimator>();
            var rig = pawn.GetComponentInChildren<CrewVisualRig>();
            Assert.NotNull(animator);
            bool chip = false, air = false, landing = false, recovered = false, died = false;
            float launch = 0, tiltAtRest = 0, lowest = 0;
            // 出生防相交会留出微量净空，不能把初始脚底错误当作地表。垂直试验按真实地形测量。
            var start = rig.transform.position;
            float floorY = _battle.PhysicsWorld.SampleSurfaceY(start.x, start.z, out var water, out var empty);
            Assert.IsFalse(water || empty);
            Assert.Less(Mathf.Abs(start.y - floorY), .08f);
            float lowestLocal = 0f;
            CrewVisualState previous = animator.CurrentState;
            yield return DemoCapture.Sequence("10-hit-states", 98, frame =>
            {
                if (frame == 3) Assert.IsFalse(pawn.SubtractHealth(11));
                if (frame == 18)
                {
                    _battle.ResolveExplosion(pawn.transform.position, 8f, 18f, null);
                    launch = pawn.CurrentVelocity.magnitude;
                }
                if (frame == 67) Assert.IsTrue(pawn.SubtractHealth(pawn.Health));
                var state = animator.CurrentState;
                if (state != previous)
                {
                    Debug.Log($"[Impulse] frame={frame} {state}; hp={pawn.Health}; velocity={pawn.CurrentVelocity}");
                    previous = state;
                }
                if (frame < 18)
                {
                    chip |= state == CrewVisualState.Hit;
                    Assert.AreNotEqual(CrewVisualState.KnockedDown, state);
                }
                if (frame >= 18 && frame < 67)
                {
                    air |= state == CrewVisualState.KnockbackAir;
                    if (state == CrewVisualState.KnockedDown)
                    {
                        landing = true;
                        tiltAtRest = Vector3.Angle(Vector3.up, rig.Body.up);
                    }
                    if (landing) recovered |= state == CrewVisualState.Idle;
                    var up = rig.Body.up;
                    var rim = rig.Body.position.y - Vector3.Cross(up, Vector3.up).magnitude
                        * CrewMeshLibrary.BodyBottomRadius * rig.TorsoPivot.lossyScale.x;
                    var head = rig.HeadPivot.position.y - CrewMeshLibrary.HeadSphereRadius
                        * Mathf.Max(rig.HeadPivot.lossyScale.x, rig.HeadPivot.lossyScale.y);
                    float support = Mathf.Min(rim, head);
                    if (support - floorY < lowest)
                    {
                        Vector3 now = rig.transform.position;
                        float live = _battle.PhysicsWorld.SampleSurfaceY(now.x, now.z, out _, out _);
                        Debug.Log($"[ContactFoot] frame={frame} state={state} still={pawn.IsGrounded} foot={support:F5} root={now.y:F5} ground={live:F5} physics={pawn.PhysicsCenter.y-pawn.WorldHalfExtents.y:F5} dx={now.x-start.x:F5} dz={now.z-start.z:F5} relative={support-live:F5}");
                    }
                    lowest = Mathf.Min(lowest, support - floorY);
                    lowestLocal = Mathf.Min(lowestLocal, support - rig.transform.position.y);
                }
                if (frame > 67)
                {
                    died |= state == CrewVisualState.Death;
                    Assert.AreNotEqual(CrewVisualState.BounceUp, state);
                }
            });
            Debug.Log($"[Impulse] chip={chip}, launch={launch:F2}, air={air}, land={landing}, recovered={recovered}, tilt={tiltAtRest:F1}, minimum={lowest:F4}, local={lowestLocal:F4}, initialGap={start.y-floorY:F4}, death={died}");
            Assert.IsTrue(chip && air && landing && recovered && died);
            Assert.Less(tiltAtRest, 8f, "竖直冲量不应把幸存棋子拍平");
            Assert.GreaterOrEqual(lowest, -.002f, "落地承力和回正时不得穿板");
            Assert.GreaterOrEqual(lowestLocal, -.002f, "棋身和球头不得穿过脚底支撑平面");
            Assert.IsFalse(rig.Body.gameObject.activeInHierarchy);
        }

        [UnityTest]
        public IEnumerator BoardContact_RealPrefabHasNoBuriedHeadOrPersistentFragment()
        {
            var pawn = _battle.GetTeam(0).Characters.First(c => c.IsGrounded);
            var rig = pawn.GetComponentInChildren<CrewVisualRig>();
            Assert.NotNull(rig);
            var origin = rig.transform.position;
            var lowest = float.PositiveInfinity;
            float maxTilt = 0;
            int fellAt = -1;
            yield return DemoCapture.Sequence("09-contact", 44, frame =>
            {
                // 固定伤害事件是退场复现夹具，不作为正常出手击败对手的证据。
                if (frame == 2) Assert.IsFalse(pawn.SubtractHealth(32));
                if (frame == 14)
                {
                    Assert.IsTrue(pawn.SubtractHealth(pawn.Health));
                    Assert.IsFalse(pawn.BodyCollider.enabled);
                }
                if (frame < 15 || !rig.Body.gameObject.activeInHierarchy) return;
                var forward = rig.Body.up;
                float tilt = Vector3.Angle(forward, Vector3.up);
                maxTilt = Mathf.Max(maxTilt, tilt);
                var edge = rig.Body.position.y - Vector3.Cross(forward, Vector3.up).magnitude
                    * CrewMeshLibrary.BodyBottomRadius * rig.Body.lossyScale.x;
                var head = rig.HeadPivot.position.y - CrewMeshLibrary.HeadSphereRadius * rig.HeadPivot.lossyScale.x;
                float clearance = Mathf.Min(edge, head) - origin.y;
                lowest = Mathf.Min(lowest, clearance);
                Assert.GreaterOrEqual(clearance, -.003f, "真实棋子决不能绕脚底转进地面，帧 " + frame);
                if (tilt > 83f && fellAt < 0) fellAt = frame;
            });
            Assert.IsFalse(rig.Body.gameObject.activeInHierarchy, "不能留下缩成一粒的棋子");
            Assert.IsFalse(pawn.Alive);
            Assert.That(lowest, Is.LessThan(1f));
            Debug.Log($"[Contact] min-clearance={lowest:F3}; maximum tilt={maxTilt:F1}; landed={fellAt}");
        }

        [UnityTest]
        public IEnumerator Drop_StopSinkingAfterExit_AndNeverLeaveThePawnActive()
        {
            var pawn = _battle.GetTeam(0).Characters.First(c => c.IsGrounded);
            var rig = pawn.GetComponentInChildren<CrewVisualRig>();
            var point = pawn.transform.position;
            point.y = _battle.WaterWorldY - .04f;
            pawn.transform.position = point;
            pawn.Body.position = point;
            Assert.IsTrue(pawn.CheckWaterDeath(_battle.WaterWorldY));
            Assert.IsTrue(pawn.Drowned);
            Assert.IsFalse(pawn.WentOutOfBounds);
            Assert.IsFalse(pawn.BodyCollider.enabled);
            yield return new WaitForSeconds(CrewExitMotion.WaterSeconds + .24f);
            Assert.IsFalse(rig.Body.gameObject.activeInHierarchy);
            point = pawn.transform.position;
            yield return new WaitForSeconds(.4f);
            Assert.Less(Vector3.Distance(point, pawn.transform.position), .001f);
        }

        [UnityTest]
        public IEnumerator Victory_InformGameImmediately_ButHoldPanelUntilLastExit()
        {
            var visible = Object.FindObjectOfType<CheckersBrawl.UI.BattleHud>();
            var field = typeof(CheckersBrawl.UI.BattleHud).GetField("settlementPanelRoot",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            Assert.NotNull(field);
            var panel = field.GetValue(visible) as GameObject;
            Assert.NotNull(panel);
            foreach (var pawn in _battle.GetTeam(1).Characters)
                pawn.SubtractHealth(pawn.Health);
            _battle.CheckMatchOver();
            Assert.IsTrue(_battle.IsMatchOver);
            yield return new WaitForSeconds(.35f);
            Assert.IsFalse(panel.activeInHierarchy, "最后一击不应被结算挡住");
            yield return new WaitForSeconds(CrewExitMotion.GateSeconds);
            Assert.IsTrue(panel.activeInHierarchy);
        }
    }
}
