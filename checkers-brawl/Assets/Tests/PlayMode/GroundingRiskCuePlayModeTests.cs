using System.Collections;
using System.Linq;
using CheckersBrawl.Battle;
using CheckersBrawl.Battle.Levels;
using CheckersBrawl.Battle.Terrain;
using CheckersBrawl.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace CheckersBrawl.Tests
{
    public sealed class GroundingRiskCuePlayModeTests
    {
        BattleController _battle;
        BattleInteractionController _input;
        GroundingRiskCue _cue;
        AimMode _before;

        IEnumerator Load(int map)
        {
            HeadlessFrustumNoise.Suppress();
            _before = AimSettings.Mode;
            AimSettings.SetCached(AimMode.Point);
            PendingLevel.ClearPending();
            Assert.That(PendingLevel.SetPending(map), Is.True);
            yield return SceneManager.LoadSceneAsync(SceneNames.Battle);
            _battle = Object.FindObjectOfType<BattleController>();
            _input = Object.FindObjectOfType<BattleInteractionController>();
            _cue = Object.FindObjectOfType<GroundingRiskCue>();
            Assert.That(_battle, Is.Not.Null);
            Assert.That(_battle.LevelNumber, Is.EqualTo(map));
            Assert.That(_input, Is.Not.Null);
            Assert.That(_cue, Is.Not.Null, "正式 BattleRig 必须实际连脚边提示");
            Assert.That(_battle.PhysicsWorld.TerrainCollision, Is.InstanceOf<SceneTerrainCollision>());
            _battle.GetTeam(0).AiControlled = false;
            _battle.GetTeam(1).AiControlled = false;
            for (int i = 0; i < 5; i++) yield return new WaitForFixedUpdate();
        }

        [TearDown]
        public void After()
        {
            if (_input != null) _input.ReviewPointAimWorldTarget = null;
            BattleApi.ForceResume();
            AimSettings.SetCached(_before);
            PendingLevel.ClearPending();
        }

        [UnityTest]
        public IEnumerator L01_RealBenchEdgeAndPredictedFootingRespectSelectionAndPause()
        {
            yield return Load(1);
            CrewBase pawn = _battle.GetTeam(0).FirstAlive();
            BattlePhysicsWorld world = _battle.PhysicsWorld;
            Vector3 interior = FootAt(world, 20f, 15f);
            Vector3 lip = FootAt(world, 23.9f, 15f);
            var half = pawn.WorldHalfExtents;
            Assert.That(GroundingCueRules.TryFind(world, interior, half, out _), Is.False);
            Assert.That(GroundingCueRules.TryFind(world, lip, half, out var warning), Is.True);
            Assert.That(warning.Kind, Is.EqualTo(GroundingEdgeKind.OpenDrop));
            Assert.That(Vector3.Dot(warning.Outward, Vector3.right), Is.GreaterThan(.65f));
            Assert.That(_cue.DisplayedStanding.HasValue || _cue.DisplayedLanding.HasValue, Is.False,
                "自由镜头没有在所有边缘刷标");

            PlacePawn(pawn, interior);
            yield return new WaitForFixedUpdate();
            Assert.That(_input.SelectUnit(pawn), Is.True);
            // Real selected unit, normal camera center command, normal Jump operation. Only the pointer world point is injected.
            EventBus.Publish(BattleEvents.CameraFocusRequested, pawn.transform);
            yield return new WaitForSeconds(.36f);
            Assert.That(_cue.DisplayedStanding.HasValue, Is.False);

            _input.ReviewPointAimWorldTarget = lip;
            BattleApi.SelectThrowSelf();
            yield return new WaitForSeconds(.32f);
            Assert.That(_input.AimImpactHit.Kind, Is.EqualTo(BallisticHitKind.Floor));
            Assert.That(_input.AimPathObstructed || _input.AimTargetClamped, Is.False);
            Assert.That(_cue.DisplayedLanding.HasValue, Is.True,
                $"正常屏内真落点应有地形标，预览={_input.AimImpactHit.SurfacePoint:F2}");
            Assert.That(_cue.DisplayedLanding.Value.Kind, Is.EqualTo(GroundingEdgeKind.OpenDrop));
            yield return DemoCapture.Observe("23-grounding-L1-predict");

            _input.CancelOperation();
            _input.ReviewPointAimWorldTarget = null;
            PlacePawn(pawn, lip); // Changing only the standing samples, not the terrain or cue state.
            EventBus.Publish(BattleEvents.CameraFocusRequested, pawn.transform);
            yield return new WaitForSeconds(.48f);
            Assert.That(pawn.IsGrounded, Is.True);
            Assert.That(_cue.DisplayedStanding.HasValue, Is.True, "不能只在瞄准时提示，脚下实地优先");
            Assert.That(_cue.DisplayedLanding.HasValue, Is.False);
            Assert.That(_cue.DisplayedStanding.Value.Kind, Is.EqualTo(GroundingEdgeKind.OpenDrop));
            yield return DemoCapture.Observe("24-grounding-L1-standing");

            BattleApi.Pause();
            yield return null;
            yield return null;
            Assert.That(_cue.DisplayedStanding.HasValue || _cue.DisplayedLanding.HasValue, Is.False);
        }

        [UnityTest]
        public IEnumerator L08_RealLowerTerraceIsNotAnOpenDrop()
        {
            yield return Load(8);
            var world = _battle.PhysicsWorld;
            CrewBase pawn = _battle.GetTeam(0).FirstAlive();
            var half = pawn.WorldHalfExtents;
            // Bench sampled in the separate native terrain catch audit, then resampled from current PhysX.
            Vector3? at = null;
            GroundingEdge hint = default;
            for (float dz = -.5f; dz <= 2f && !at.HasValue; dz += .22f)
            for (float dx = -1f; dx <= 1f && !at.HasValue; dx += .22f)
            {
                float x = 16.95f + dx, z = 34.20f + dz;
                float top = world.SampleSurfaceY(x, z, out bool water, out bool absent);
                if (water || absent || top < 8f) continue;
                var trial = new Vector3(x, top, z);
                if (!CrewPhysicsRules.HasGroundSupport(world, trial + Vector3.up * (half.y + .003f),
                        half, pawn.CrewId) ||
                    !GroundingCueRules.TryFind(world, trial, half, out var edge) ||
                    edge.Kind != GroundingEdgeKind.LowerLanding) continue;
                at = trial;
                hint = edge;
            }
            Assert.That(at.HasValue, Is.True, "这张正式水墨图应能在近边看见真实较低层");
            Assert.That(Enumerable.Range(1, 10).Any(i =>
            {
                Vector3 q = hint.Edge + hint.Outward * (i * .20f);
                return world.TerrainCollision.SampleTopY(q.x, q.z, hint.Foot.y - .43f, out float lower) &&
                    lower > world.WaterWorldY + .075f;
            }), Is.True, "低层标必须有真实干燥承接，不来自美术贴图");

            PlacePawn(pawn, at.Value);
            yield return new WaitForFixedUpdate();
            Assert.That(_input.SelectUnit(pawn), Is.True);
            EventBus.Publish(BattleEvents.CameraFocusRequested, pawn.transform);
            yield return new WaitForSeconds(.56f);
            Assert.That(_cue.DisplayedStanding.HasValue, Is.True, $"视口内脚边低层应出短标；脚底 {at.Value:F2}");
            Assert.That(_cue.DisplayedStanding.Value.Kind, Is.EqualTo(GroundingEdgeKind.LowerLanding));
            Debug.Log($"[GroundingCue] L8 foot={at.Value:F2} edge={hint.Edge:F2} dir={hint.Outward:F2} kind={hint.Kind}");
            yield return DemoCapture.Observe("25-grounding-L8-lower-terrace");
        }

        static Vector3 FootAt(BattlePhysicsWorld world, float x, float z)
        {
            float y = world.SampleSurfaceY(x, z, out bool water, out bool absent);
            Assert.That(water || absent, Is.False, $"没有正式站面 ({x},{z})");
            return new Vector3(x, y, z);
        }

        static void PlacePawn(CrewBase pawn, Vector3 floor)
        {
            Vector3 position = floor + Vector3.up * (pawn.WorldHalfExtents.y + .006f) - pawn.ColliderCenterOffset;
            if (pawn.Body != null) pawn.Body.position = position;
            pawn.transform.position = position;
            Physics.SyncTransforms();
        }
    }
}
