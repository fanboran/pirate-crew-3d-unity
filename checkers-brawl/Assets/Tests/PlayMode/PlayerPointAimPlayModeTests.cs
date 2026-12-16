using System.Collections;
using System.Linq;
using System.Reflection;
using CheckersBrawl.ArtReview;
using CheckersBrawl.Battle;
using CheckersBrawl.Battle.Levels;
using CheckersBrawl.Battle.Terrain;
using CheckersBrawl.Core;
using CheckersBrawl.Data;
using CheckersBrawl.Rendering.Pixelart;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace CheckersBrawl.Tests
{
    public sealed class PlayerPointAimPlayModeTests
    {
        BattleController _battle;
        BattleInteractionController _input;
        BattleCameraDriver _driver;
        Camera _camera;
        AimMode _previousMode;
        int _previousReview;
        readonly Vector3[] _arc = new Vector3[StandardThrowRules.PreviewMaxSteps];

        [SetUp]
        public void StartProbe()
        {
            HeadlessFrustumNoise.Suppress();
            _previousMode = AimSettings.Mode;
            _previousReview = ArtReviewCaptureOverride.LevelNumber;
            AimSettings.SetCached(AimMode.Point);
            ArtReviewCaptureOverride.LevelNumber = 0;
        }

        [TearDown]
        public void EndProbe()
        {
            if (_input != null) _input.ReviewPointAimScreenPosition = null;
            AimSettings.SetCached(_previousMode);
            ArtReviewCaptureOverride.LevelNumber = _previousReview;
            PendingLevel.ClearPending();
            BattleApi.ForceResume();
        }

        [UnityTest]
        public IEnumerator PolarRealScreenPointerKeepsTheRaisedShelfAndJumpLandsThere()
        {
            yield return LoadPolarBattle();
            Assert.IsTrue(FindRaisedRoute(true, out var actor, out var floor),
                "极夜正式地形必须能从一个真实开局席位跳过槽隙，落在较高冰台。");
            yield return FindScreenSpot(actor, floor);
            Assert.IsTrue(_input.SelectUnit(actor));
            BattleApi.SelectThrowSelf();
            yield return null;
            yield return null;
            Assert.That(Vector3.Distance(_input.AimTarget, floor), Is.LessThan(.17f));
            var locked = _input.AimTarget;
            BallisticHit preview = _input.AimImpactHit;
            Assert.AreEqual(BallisticHitKind.Floor, preview.Kind);
            Assert.That(Vector3.Distance(preview.SurfacePoint, floor), Is.LessThan(.6f));

            // Keep the screen pointer unchanged while the actual rendered camera moves.
            // A fresh ray must name a different board point or this is not a jitter test.
            bool rayActuallyMoved = false;
            float yaw = _driver.FocusYawDegrees;
            for (int i = 0; i < 8; i++)
            {
                _driver.ApplyCaptureYaw(yaw + (i % 2 == 0 ? 2f : -2f),
                    floor + Vector3.right * (i % 2 == 0 ? .55f : -.55f));
                yield return null;
                if (!TryScreenPick(_input.ReviewPointAimScreenPosition.Value, actor, out Vector3 repick)
                    || Vector3.Distance(repick, locked) > .30f)
                    rayActuallyMoved = true;
                Assert.That(Vector3.Distance(_input.AimTarget, locked), Is.LessThan(.005f),
                    "静止指针不是重新取样另一个台面。");
                Assert.That(Vector3.Distance(_input.AimImpactHit.SurfacePoint, preview.SurfacePoint),
                    Is.LessThan(.035f), "真实预览落脚点也不能漂。");
            }
            Assert.IsTrue(rayActuallyMoved, "测试必须让未锁定的真实射线足够改变世界落点。");

            BattleApi.ConfirmOperation();
            Assert.AreEqual(InteractionState.Executing, _input.State);
            bool lifted = false;
            for (int i = 0; i < 90 && actor.Alive; i++)
            {
                yield return new WaitForFixedUpdate();
                lifted |= !actor.IsGrounded;
                if (lifted && actor.IsGrounded) break;
            }
            Assert.IsTrue(lifted && actor.Alive && actor.IsGrounded);
            var foot = actor.PhysicsCenter - Vector3.up * actor.WorldHalfExtents.y;
            Assert.That(Vector3.Distance(foot, preview.SurfacePoint), Is.LessThan(.24f));
        }

        [UnityTest]
        public IEnumerator PolarNearRaisedShelfCanBeHitByARealPlayerShot()
        {
            yield return LoadPolarBattle();
            Assert.IsTrue(FindRaisedRoute(false, out var actor, out var floor),
                "极夜正式地形必须有一个靠近且能以玩家同档力度投到的较高台面。");
            yield return FindScreenSpot(actor, floor);
            Assert.IsTrue(_input.SelectUnit(actor));
            Assert.IsTrue(BattleApi.SelectWeapon((int)WeaponId.Cannonball));
            yield return null;
            yield return null;

            Assert.That(Vector3.Distance(_input.AimTarget, floor), Is.LessThan(.17f));
            var preview = _input.AimImpactHit;
            Assert.AreEqual(BallisticHitKind.Floor, preview.Kind);
            Assert.IsFalse(_input.AimTargetClamped);
            Assert.That(Vector3.Distance(preview.SurfacePoint, floor), Is.LessThan(.60f));
            Assert.That(_input.CurrentParams.Power, Is.InRange(StandardThrowRules.MinPower, StandardThrowRules.MaxPower));

            Vector3? actual = null;
            void OnBlast(ProjectileDetonatedPayload hit)
            {
                if (hit.Weapon == WeaponId.Cannonball) actual = hit.Position;
            }
            EventBus.Subscribe(BattleEvents.ProjectileDetonated, OnBlast);
            try
            {
                BattleApi.ConfirmOperation();
                Assert.AreEqual(InteractionState.Executing, _input.State);
                for (int i = 0; i < 125 && !actual.HasValue; i++) yield return new WaitForFixedUpdate();
                Assert.IsTrue(actual.HasValue, "真投掷必须实际触地而非只画了预览。");
                Assert.That(new Vector2(actual.Value.x - preview.SurfacePoint.x,
                    actual.Value.z - preview.SurfacePoint.z).magnitude, Is.LessThan(.85f));
                Assert.That(Mathf.Abs(actual.Value.y - preview.SurfacePoint.y), Is.LessThan(1f));
            }
            finally { EventBus.Unsubscribe(BattleEvents.ProjectileDetonated, OnBlast); }
        }

        [UnityTest]
        public IEnumerator PolarCanSwitchPointToManualDuringTheSameAimAndReleaseAtFortyFive()
        {
            yield return LoadPolarBattle();
            Assert.IsTrue(FindRaisedRoute(false, out var actor, out var floor));
            yield return FindScreenSpot(actor, floor);
            Assert.IsTrue(_input.SelectUnit(actor));
            Assert.IsTrue(BattleApi.SelectWeapon((int)WeaponId.Cannonball));
            yield return null;
            yield return null;
            Assert.That(Vector3.Distance(_input.AimTarget, floor), Is.LessThan(.17f));
            Assert.IsTrue(BattleApi.ToggleAimMode()); // same command Q uses
            Assert.AreEqual(AimMode.Drag, BattleApi.BattleAimMode);
            Assert.AreEqual(AimMode.Point, AimSettings.Mode, "切换不回写偏好。");
            Assert.IsTrue(_input.IsOperationActive && actor.CurrentAction.CanShoot);

            // Substitute held time at the seam used by the keyboard sampler. Unity batch
            // cannot send a physical key. The public confirmation and projectile are real.
            var step = _input.GetType().GetMethod("AdvanceManualAim", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.NotNull(step);
            float move = 45f - _input.CurrentParams.ElevationDegrees;
            if (Mathf.Abs(move) > .001f)
                step.Invoke(_input, new object[] { 0, move > 0f ? 1 : -1, 0,
                    Mathf.Abs(move) / StandardThrowRules.ElevationRateDegreesPerSecond });
            step.Invoke(_input, new object[] { 0, 0, 1, 2f });
            Assert.That(_input.CurrentParams.ElevationDegrees, Is.EqualTo(45f).Within(.001f));
            Assert.That(_input.CurrentParams.Power, Is.EqualTo(1f).Within(.001f));
            BattleApi.ConfirmOperation();
            var shot = _battle.AllProjectiles.Single(p => p != null && p.WeaponId == WeaponId.Cannonball);
            var velocityField = shot.GetType().GetField("_velocity", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.NotNull(velocityField);
            Vector3 released = (Vector3)velocityField.GetValue(shot);
            Assert.That(released.magnitude, Is.EqualTo(StandardThrowRules.MaxLaunchSpeed).Within(.001f));
            Assert.That(released.y, Is.EqualTo(new Vector2(released.x, released.z).magnitude).Within(.001f));
        }

        IEnumerator LoadPolarBattle()
        {
            Assert.IsTrue(PendingLevel.SetPending(6));
            void OnLoad(Scene scene, LoadSceneMode mode)
            {
                if (scene.name != SceneNames.Battle) return;
                var b = Object.FindObjectOfType<BattleController>();
                if (b != null)
                {
                    b.GetTeam(0).AiControlled = false;
                    b.GetTeam(1).AiControlled = false;
                }
            }
            SceneManager.sceneLoaded += OnLoad;
            try { yield return SceneManager.LoadSceneAsync(SceneNames.Battle); }
            finally { SceneManager.sceneLoaded -= OnLoad; }
            _battle = Object.FindObjectOfType<BattleController>();
            _input = Object.FindObjectOfType<BattleInteractionController>();
            _driver = Object.FindObjectOfType<BattleCameraDriver>();
            _camera = Camera.main;
            Assert.NotNull(_battle);
            Assert.NotNull(_input);
            Assert.NotNull(_driver);
            Assert.NotNull(_camera);
            Assert.AreEqual(6, _battle.LevelNumber);
            Assert.That(_battle.PhysicsWorld.TerrainCollision, Is.InstanceOf<SceneTerrainCollision>());
            for (int i = 0; i < 38 && _battle.IsAnythingActive(); i++) yield return new WaitForFixedUpdate();
            Physics.SyncTransforms();
        }

        bool FindRaisedRoute(bool jump, out CrewBase actor, out Vector3 floor)
        {
            var world = _battle.PhysicsWorld;
            var terrain = world.TerrainCollision;
            var profile = ProjectileProfile.FromStats(WeaponCatalog.Get(WeaponId.Cannonball));
            foreach (var pawn in _battle.CurrentTeam.Characters)
            {
                if (pawn == null || !pawn.Alive || !pawn.IsGrounded) continue;
                var at = pawn.PhysicsCenter - Vector3.up * pawn.WorldHalfExtents.y;
                for (int ring = 4; ring <= 10; ring++)
                for (int area = 0; area < 32; area++)
                {
                    Vector3 dir = Quaternion.Euler(0, area * 11.25f, 0) * Vector3.forward;
                    Vector3 target = at + dir * ring;
                    if (!terrain.SampleTopY(target.x, target.z, at.y + 3.2f, out target.y)
                        || target.y < at.y + .55f) continue;
                    bool openGap = false;
                    for (int i = 2; i <= 8; i++)
                    {
                        Vector3 along = Vector3.Lerp(at, target, .1f * i);
                        if (!terrain.SampleTopY(along.x, along.z, at.y + 3.2f, out float mid) || mid < at.y - .55f)
                            openGap = true;
                    }
                    if (!openGap) continue;
                    if (jump)
                    {
                        var v = PointAimRules.SelectJump(world, pawn.PhysicsCenter, target, pawn.WorldHalfExtents, pawn.CrewId, _arc);
                        if (!JumpRules.PredictLanding(world, pawn.PhysicsCenter, v, pawn.WorldHalfExtents, pawn.CrewId,
                            _arc, out _, out var hit, out _, out bool blocked) || blocked ||
                            hit.Kind != BallisticHitKind.Floor || Vector3.Distance(hit.SurfacePoint, target) > .42f)
                            continue;
                    }
                    else
                    {
                        var origin = StandardThrowRules.ThrowOrigin(pawn.transform.position);
                        var half = new Vector3(profile.HalfWidth, profile.HalfHeight, profile.HalfDepth);
                        var v = PointAimRules.SelectThrow(world, origin, new PointAimSurface(target, Vector3.up),
                            half, pawn.CrewId, profile.TwangMax, StandardThrowRules.LaunchGravityY,
                            _arc, out _, out bool clamped);
                        if (clamped || !ThrowTrajectory.Simulate(world, origin, v, half, StandardThrowRules.LaunchGravityY,
                            true, 0f, 0f, 0, pawn.CrewId, _arc, out _, out var hit, out _) ||
                            hit.Kind != BallisticHitKind.Floor || Vector3.Distance(hit.SurfacePoint, target) > .42f)
                            continue;
                    }
                    if (!FindView(pawn, target, out _)) continue;
                    actor = pawn;
                    floor = target;
                    return true;
                }
            }
            actor = null;
            floor = default;
            return false;
        }

        IEnumerator FindScreenSpot(CrewBase actor, Vector3 floor)
        {
            Assert.IsTrue(FindView(actor, floor, out Vector2 pointer));
            _input.ReviewPointAimScreenPosition = pointer;
            // The real render lens is committed on the next frame.
            yield return null;
            Assert.IsTrue(FindView(actor, floor, out pointer));
            _input.ReviewPointAimScreenPosition = pointer;
        }

        bool FindView(CrewBase actor, Vector3 floor, out Vector2 pointer)
        {
            var focus = Vector3.Lerp(actor.PhysicsCenter, floor, .68f);
            Rect rect = _camera.pixelRect;
            float zoom = Mathf.Max(1f, PixelartZoom.Current);
            for (int i = 0; i < 4; i++)
            {
                _driver.ApplyCaptureYaw(25f + i * 90f, focus);
                Vector3 px = _camera.WorldToScreenPoint(floor);
                pointer = PixelScaleContract.ViewToZoomed((Vector2)px, rect.center, zoom);
                if (px.z > 0f && rect.Contains(pointer)
                    && TryScreenPick(pointer, actor, out var hit)
                    && Vector3.Distance(hit, floor) < .10f) return true;
            }
            pointer = default;
            return false;
        }

        bool TryScreenPick(Vector2 screen, CrewBase actor, out Vector3 hit)
        {
            Rect rect = _camera.pixelRect;
            Vector2 p = PixelScaleContract.ZoomToView(screen, rect.center, Mathf.Max(1f, PixelartZoom.Current));
            Ray ray = _camera.ScreenPointToRay(p);
            return _battle.PhysicsWorld.Raycast(ray.origin, ray.direction, 500f, out hit, out _, out _, actor.CrewId);
        }
    }
}
