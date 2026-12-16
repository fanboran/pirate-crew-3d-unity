using System;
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
    public sealed class PolarProjectileRangePlayModeTests
    {
        static readonly Vector3 Seat = new Vector3(34.9f, 7.5f, 42.7f); // Perihelion opening
        static readonly (string, Vector3)[] Surfaces =
        {
            ("Meridian", new Vector3(37.25f, 9f, 51.52f)),
            ("Transit", new Vector3(59.70f, 3f, 34.65f)),
            ("EastSpur", new Vector3(67.8f, 6f, 46.3f)),
        };
        static readonly WeaponId Item = WeaponId.Cannonball;
        static readonly int Weapon = (int)Item;
        static readonly ProjectileProfile Profile = ProjectileProfile.FromStats(WeaponCatalog.Get(Item));
        static readonly Vector3 Half = new Vector3(Profile.HalfWidth, Profile.HalfHeight, Profile.HalfDepth);
        static readonly float G = StandardThrowRules.LaunchGravityY * Profile.GravityScale;
        readonly Vector3[] _samples = new Vector3[StandardThrowRules.PreviewMaxSteps];
        BattleController _battle;
        BattleInteractionController _input;
        BattleCameraDriver _driver;
        Camera _camera;
        CrewBase _actor;
        AimMode _original;
        int _review;
        Vector3 Origin => StandardThrowRules.ThrowOrigin(_actor.transform.position);

        [SetUp]
        public void Start()
        {
            HeadlessFrustumNoise.Suppress();
            _original = AimSettings.Mode;
            _review = ArtReviewCaptureOverride.LevelNumber;
            AimSettings.SetCached(AimMode.Point);
            ArtReviewCaptureOverride.LevelNumber = 0;
        }

        [TearDown]
        public void Finish()
        {
            if (_input != null) _input.ReviewPointAimScreenPosition = null;
            PendingLevel.ClearPending();
            AimSettings.SetCached(_original);
            ArtReviewCaptureOverride.LevelNumber = _review;
            BattleApi.ForceResume();
        }

        [UnityTest]
        public IEnumerator PolarSameSeatReportsProjectionFrontImpactAndRangeLimitSeparately()
        {
            yield return LoadBattle();
            Assert.IsTrue(BattleApi.SelectWeapon(Weapon));
            int checkedPoints = 0;
            foreach (var (name, authored) in Surfaces)
            {
                if (!_battle.PhysicsWorld.TerrainCollision.SampleTopY(authored.x, authored.z, authored.y + .8f, out float height))
                    continue;
                Vector3 ground = new Vector3(authored.x, height, authored.z);
                if (!ChooseScreen(ground, out Vector2 p, out Vector3 exact))
                {
                    Note($"{name}: no unobstructed camera ray from the four sampled angles; no 'aim failed' inference");
                    continue;
                }
                _input.ReviewPointAimScreenPosition = p;
                yield return null;
                yield return null;
                var start = Origin;
                float wanted = Flat(exact - start);
                float ideal = Profile.TwangMax / -G * Mathf.Sqrt(Mathf.Max(0f, Profile.TwangMax * Profile.TwangMax
                    - 2f * -G * (exact.y + Half.y - start.y)));
                var legacyTarget = BallisticAimRules.ClampToReachable(start, exact, Profile.TwangMax, G, out bool oldClamp);
                Assert.IsTrue(BallisticAimRules.TrySolveVelocity(start, legacyTarget, Profile.TwangMax, G, out var low));
                var old = Predict(low);
                var manual = Predict(StandardThrowRules.LaunchVelocity(new ThrowParams(Yaw(exact - start), 45f, 1f)));
                ThrowParams parameters = _input.CurrentParams;
                var auto = Predict(StandardThrowRules.LaunchVelocity(parameters));
                checkedPoints++;
                Note(FormattableString.Invariant(
                    $"{name} exact={V(exact)} pickError={Vector3.Distance(ground, exact):F3} wanted={wanted:F2} ideal={ideal:F2} old={Describe(old)} oldClamp={oldClamp} oldAngle={Pitch(low):F2} auto={Describe(auto)} autoClamp={_input.AimTargetClamped} autoAngle={parameters.ElevationDegrees:F2} autoPower={parameters.Power:F3} manual45={Describe(manual)}"));
                if (!_input.AimTargetClamped)
                    Assert.That(Vector3.Distance(exact, _input.AimTarget), Is.LessThan(.12f), "不能把真实拾取混成穿到下层。");
                Assert.That(StandardThrowRules.IsLegalWeaponVelocity(StandardThrowRules.LaunchVelocity(parameters)));
                Assert.That(auto.Kind, Is.EqualTo(_input.AimImpactHit.Kind));
                Assert.That(Vector3.Distance(auto.SurfacePoint, _input.AimImpactHit.SurfacePoint), Is.LessThan(.12f),
                    "手动正向重放同参数，与默认点瞄显示同一实际首次接触。");
                if (wanted > ideal + .35f) Assert.IsTrue(_input.AimTargetClamped, "超过理论范围必须叫作超程。");
            }
            Assert.That(checkedPoints, Is.GreaterThanOrEqualTo(2), "实测至少两个不同跨台距离；没投影就不能声称通过地表检查。");
        }

        [UnityTest]
        public IEnumerator PolarNativeManualFortyFiveImpactCanBeHitFromTheSameSeatInPointMode()
        {
            yield return LoadBattle();
            Vector3 start = Origin;
            float? chosen = null;
            for (int i = 0; i < 32; i++)
            {
                float yaw = i * 11.25f;
                var forecast = Predict(StandardThrowRules.LaunchVelocity(new ThrowParams(yaw, 45f, 1f)));
                if (forecast.Kind != BallisticHitKind.Floor || Flat(forecast.SurfacePoint - start) < 15f
                    || !ChooseScreen(forecast.SurfacePoint, out _, out _)) continue;
                chosen = yaw;
                break;
            }
            Assert.IsTrue(chosen.HasValue, "起始席位需要有一个真实的 45° 干地首碰方向。");
            Assert.IsTrue(BattleApi.SelectWeapon(Weapon));
            Assert.IsTrue(BattleApi.ToggleAimMode());
            Assert.AreEqual(AimMode.Drag, BattleApi.BattleAimMode);
            yield return null;
            SetManual(chosen.Value);
            Assert.That(_input.CurrentParams.Power, Is.EqualTo(1f).Within(.001f));
            Assert.That(_input.CurrentParams.ElevationDegrees, Is.EqualTo(45f).Within(.001f));
            Vector3 manualImpact = default;
            yield return FireResult(p => manualImpact = p);
            Assert.IsTrue(_battle.PhysicsWorld.TerrainCollision.SampleTopY(manualImpact.x, manualImpact.z,
                manualImpact.y + .25f, out float groundY), "首次实际接触须落在真实干地。");
            Vector3 manualSurface = new Vector3(manualImpact.x, groundY, manualImpact.z);

            yield return LoadBattle();
            Assert.That(Vector3.Distance(start, Origin), Is.LessThan(.06f), "对照必须用同一开局席位。");
            Assert.AreEqual(AimMode.Point, BattleApi.BattleAimMode);
            Assert.IsTrue(ChooseScreen(manualSurface, out var pXy, out var exact));
            _input.ReviewPointAimScreenPosition = pXy;
            Assert.IsTrue(BattleApi.SelectWeapon(Weapon));
            yield return null;
            yield return null;
            Assert.IsFalse(_input.AimTargetClamped, "同位手动真实打到的台面不是默认模式的超程区。");
            Assert.That(Vector3.Distance(exact, _input.AimTarget), Is.LessThan(.10f));
            Assert.That(_input.AimImpactHit.Kind, Is.EqualTo(BallisticHitKind.Floor));
            Assert.That(Vector3.Distance(_input.AimImpactHit.SurfacePoint, manualSurface), Is.LessThan(.45f));
            ThrowParams selected = _input.CurrentParams;
            Vector3 actualAuto = default;
            yield return FireResult(p => actualAuto = p);
            Note(FormattableString.Invariant($"roundtrip manual45={V(manualImpact)} auto={V(actualAuto)} planarError={Flat(actualAuto - manualImpact):F3} aimAngle={selected.ElevationDegrees:F2} aimPower={selected.Power:F3}"));
            Assert.That(Flat(actualAuto - manualImpact), Is.LessThan(.50f));
            Assert.That(Mathf.Abs(actualAuto.y - manualImpact.y), Is.LessThan(.50f));
        }

        IEnumerator LoadBattle()
        {
            Assert.IsTrue(PendingLevel.SetPending(6));
            void Loaded(Scene scene, LoadSceneMode mode)
            {
                if (scene.name != SceneNames.Battle) return;
                var b = Object.FindObjectOfType<BattleController>();
                if (b == null) return;
                b.GetTeam(0).AiControlled = b.GetTeam(1).AiControlled = false;
            }
            SceneManager.sceneLoaded += Loaded;
            try { yield return SceneManager.LoadSceneAsync(SceneNames.Battle); }
            finally { SceneManager.sceneLoaded -= Loaded; }
            _battle = Object.FindObjectOfType<BattleController>();
            _input = Object.FindObjectOfType<BattleInteractionController>();
            _driver = Object.FindObjectOfType<BattleCameraDriver>();
            _camera = Camera.main;
            Assert.That(_battle.LevelNumber, Is.EqualTo(6));
            Assert.That(_battle.PhysicsWorld.TerrainCollision, Is.InstanceOf<SceneTerrainCollision>());
            for (int i = 0; i < 40 && _battle.IsAnythingActive(); i++) yield return new WaitForFixedUpdate();
            _actor = _battle.CurrentTeam.Characters.Where(c => c != null && c.Alive && c.IsGrounded)
                .OrderBy(c => Flat(c.transform.position - Seat)).FirstOrDefault();
            Assert.NotNull(_actor);
            Assert.That(Flat(_actor.transform.position - Seat), Is.LessThan(.55f));
            Physics.SyncTransforms();
            Assert.IsTrue(_input.SelectUnit(_actor));
        }

        IEnumerator FireResult(Action<Vector3> finished)
        {
            Vector3? impact = null;
            void OnBlast(ProjectileDetonatedPayload hit) { if (hit.Weapon == Item) impact = hit.Position; }
            EventBus.Subscribe(BattleEvents.ProjectileDetonated, OnBlast);
            try
            {
                BattleApi.ConfirmOperation();
                Assert.That(_input.State, Is.EqualTo(InteractionState.Executing));
                for (int i = 0; i < 135 && !impact.HasValue; i++) yield return new WaitForFixedUpdate();
            }
            finally { EventBus.Unsubscribe(BattleEvents.ProjectileDetonated, OnBlast); }
            Assert.IsTrue(impact.HasValue, "必须真实开火并触到台面。");
            finished(impact.Value);
        }

        void SetManual(float yaw)
        {
            var step = _input.GetType().GetMethod("AdvanceManualAim", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.NotNull(step);
            // Only the duration of held keys is substituted; mode switch, shot and contacts stay native.
            float turn = Mathf.DeltaAngle(_input.CurrentParams.YawDegrees, yaw);
            step.Invoke(_input, new object[] { turn >= 0f ? 1 : -1, 0, 0,
                Mathf.Abs(turn) / StandardThrowRules.YawRateDegreesPerSecond });
            float pitch = 45f - _input.CurrentParams.ElevationDegrees;
            step.Invoke(_input, new object[] { 0, pitch >= 0f ? 1 : -1, 0,
                Mathf.Abs(pitch) / StandardThrowRules.ElevationRateDegreesPerSecond });
            step.Invoke(_input, new object[] { 0, 0, 1, 3f });
        }

        bool ChooseScreen(Vector3 ground, out Vector2 pointer, out Vector3 exact)
        {
            Rect rect = _camera.pixelRect;
            float zoom = Mathf.Max(1f, PixelartZoom.Current);
            for (int k = 0; k < 4; k++)
            {
                float angle = 18f + k * 90f;
                // Avoid putting every world sample on the exact same pointer pixel; the
                // production stable cursor legitimately will not repick an unmoved cursor.
                Vector3 right = Quaternion.Euler(0f, angle, 0f) * Vector3.right;
                _driver.ApplyCaptureYaw(angle, ground + right * ((ground.x - 45f) * .085f));
                Vector3 screen = _camera.WorldToScreenPoint(ground);
                pointer = PixelScaleContract.ViewToZoomed((Vector2)screen, rect.center, zoom);
                Vector2 underlying = PixelScaleContract.ZoomToView(pointer, rect.center, zoom);
                Ray ray = _camera.ScreenPointToRay(underlying);
                if (screen.z > 0f && rect.Contains(pointer) &&
                    _battle.PhysicsWorld.Raycast(ray.origin, ray.direction, 500f,
                        out exact, out _, out bool water, _actor.CrewId) &&
                    !water && Vector3.Distance(exact, ground) < .12f)
                    return true;
            }
            pointer = default;
            exact = default;
            return false;
        }

        BallisticHit Predict(Vector3 velocity)
        {
            return ThrowTrajectory.Simulate(_battle.PhysicsWorld, Origin, velocity, Half, G, true, 0f, 0f,
                0, _actor.CrewId, _samples, out _, out var hit, out _) ? hit : BallisticHit.None;
        }

        string Describe(BallisticHit h) => $"{h.Kind}/{Flat(h.SurfacePoint - Origin):F2}m/{V(h.SurfacePoint)}";
        static float Flat(Vector3 p) => new Vector2(p.x, p.z).magnitude;
        static float Yaw(Vector3 p) => Mathf.Atan2(p.x, p.z) * Mathf.Rad2Deg;
        static float Pitch(Vector3 p) => Mathf.Atan2(p.y, Flat(p)) * Mathf.Rad2Deg;
        static string V(Vector3 p) => FormattableString.Invariant($"({p.x:F2},{p.y:F2},{p.z:F2})");
        static void Note(string text) { TestContext.WriteLine(text); Debug.Log("[POLAR RANGE] " + text); }
    }
}
