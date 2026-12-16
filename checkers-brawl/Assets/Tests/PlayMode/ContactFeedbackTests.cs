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
