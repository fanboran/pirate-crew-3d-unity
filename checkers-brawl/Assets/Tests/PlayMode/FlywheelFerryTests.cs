using System.Collections;
using CheckersBrawl.Battle;
using CheckersBrawl.Battle.Levels;
using CheckersBrawl.Combat;
using CheckersBrawl.Core;
using CheckersBrawl.SceneArt;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace CheckersBrawl.Tests
{
    public sealed class FlywheelFerryTests
    {
        FlywheelFerry _ship;
        BattleController _battle;
        TurnManager _turns;

        [UnitySetUp]
        public IEnumerator Load()
        {
            HeadlessFrustumNoise.Suppress();
            PendingLevel.ClearPending();
            Assert.IsTrue(PendingLevel.SetPending(9));
            yield return SceneManager.LoadSceneAsync(SceneNames.Battle);
            for(int i=0;i<4;++i) yield return new WaitForFixedUpdate();
            _ship=Object.FindObjectOfType<FlywheelFerry>();
            _battle=Object.FindObjectOfType<BattleController>();
            _turns=Object.FindObjectOfType<TurnManager>();
            Assert.NotNull(_ship);
            Assert.IsFalse(_ship.Visible);
            Assert.AreEqual(8,_battle.AllCrews.Count);
        }

        [UnityTearDown]
        public IEnumerator Release()
        {
            PendingLevel.ClearPending();
            yield return null;
        }

        void Round()
        {
            _turns.RequestEndTurn();
            _turns.RequestEndTurn();
        }

        IEnumerator Arrive()
        {
            for(int i=0;i<150 && _ship.IsFlying;++i) yield return new WaitForFixedUpdate();
            Assert.IsFalse(_ship.IsFlying);
        }

        [UnityTest]
        public IEnumerator RealJump_Transfer_Disembark_And_Departure()
        {
            _turns.RequestEndTurn();
            Assert.IsFalse(_ship.Visible,"第一队交手后不能提前换位");
            _turns.RequestEndTurn();
            yield return Arrive();
            Assert.AreEqual(0,_ship.StopIndex);
            var red=_battle.AllCrews[4];
            var blue=_battle.AllCrews[5];
            Assert.AreNotEqual(red.TeamNumber,blue.TeamNumber);
            Vector3 aim=_ship.Top+Vector3.up*red.WorldHalfExtents.y;
            JumpRules.ClampTarget(red.PhysicsCenter,aim,out bool clamped);
            Assert.IsFalse(clamped);
            red.ApplyLaunchVelocity(JumpRules.LaunchVelocity(red.PhysicsCenter,aim));
            red.MarkThrowSelf();
            for(int i=0;i<80 && !_ship.Aboard(red);++i) yield return new WaitForFixedUpdate();
            Assert.IsTrue(_ship.Aboard(red),"原生红库站位跳上首站");

            // 第二名乘客单独摆在顶板另一端，检验是否分队、公平释放和同船多人。
            Vector3 root=_ship.Top+_ship.transform.TransformVector(1.82f,blue.WorldHalfExtents.y+.006f,0)-
                blue.ColliderCenterOffset;
            blue.transform.position=root;
            if(blue.Body!=null) blue.Body.position=root;
            Physics.SyncTransforms();
            _battle.SyncPhysicsObstacles(true);
            yield return new WaitForFixedUpdate();
            Assert.IsTrue(_ship.Aboard(blue));
            int count=0;
            red.Died+=c=>count++;
            Vector3 redRest=red.PhysicsCenter-_ship.Top;
            Vector3 blueRest=blue.PhysicsCenter-_ship.Top;
            for(int j=1;j<=3;++j)
            {
                Round();
                Assert.AreEqual(1,_ship.UntilMove);
                Round();
                Assert.IsTrue(_ship.IsFlying);
                yield return Arrive();
                Assert.AreEqual(j,_ship.StopIndex);
                Assert.Less((red.PhysicsCenter-_ship.Top-redRest).magnitude,.03f);
                Assert.Less((blue.PhysicsCenter-_ship.Top-blueRest).magnitude,.03f);
            }
            Assert.IsTrue(_ship.LastCall);
            Assert.AreEqual(2,_ship.RoundsLeft);
            Vector3 end=_ship.transform.TransformPoint(24f,2.25f+blue.WorldHalfExtents.y,-11.18f);
            JumpRules.ClampTarget(blue.PhysicsCenter,end,out bool over);
            Assert.IsFalse(over);
            blue.ApplyLaunchVelocity(JumpRules.LaunchVelocity(blue.PhysicsCenter,end));
            blue.MarkThrowSelf();
            for(int i=0;i<90 && !blue.IsGrounded;++i) yield return new WaitForFixedUpdate();
            Assert.IsTrue(blue.Alive && blue.IsGrounded && !_ship.Aboard(blue),"从离场站跳到交付台");
            Round();
            Assert.AreEqual(1,_ship.RoundsLeft);
            Round();
            Assert.AreEqual(1,count);
            Assert.IsFalse(red.Alive);
            Assert.IsTrue(blue.Alive);
            yield return Arrive();
            Assert.IsFalse(_ship.Visible);
            Round();
            Assert.IsFalse(_ship.Visible);
            Round();
            yield return Arrive();
            Assert.AreEqual(0,_ship.StopIndex);
            Assert.AreEqual(1,count);
            Assert.IsFalse(_ship.HasPassenger);
        }

        [UnityTest]
        public IEnumerator NobodyBoards_AllSpawnsStaySafe_NormalOutcomeOnce()
        {
            int count=0, result=-1;
            void Finished(MatchFinishedPayload p){ count++; result=p.Outcome; }
            EventBus.Subscribe(BattleEvents.MatchFinished,Finished);
            try
            {
                for(int i=0;i<11;++i)
                {
                    Round();
                    Assert.IsFalse(_ship.HasPassenger);
                    foreach(var c in _battle.AllCrews) Assert.IsTrue(c.Alive);
                }
                yield return Arrive();
                Assert.IsFalse(_battle.IsMatchOver);
                // 不借渡台改胜负。通过原有受伤结算让蓝队全员退场。
                foreach(var c in _battle.GetTeam(1).Characters) c.SubtractHealth(c.Health);
                _battle.CheckMatchOver();
                _battle.CheckMatchOver();
                Assert.IsTrue(_battle.IsMatchOver);
                Assert.AreEqual(1,count);
                Assert.AreEqual((int)MatchOutcome.Team0Win,result);
            }
            finally
            {
                EventBus.Unsubscribe(BattleEvents.MatchFinished,Finished);
            }
        }
    }
}
