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
using CheckersBrawl.Visual;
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
        public IEnumerator PawnAnticipationHoldsCancelsAndStartsTheRealJumpWithoutMovingTheRoot()
        {
            yield return LoadPolarBattle();
            Assert.IsTrue(FindRaisedRoute(true, out var pawn, out var floor));
            yield return FindScreenSpot(pawn, floor);
            Assert.IsTrue(_input.SelectUnit(pawn));
            var rig = pawn.GetComponentInChildren<CrewVisualRig>(true);
            var visual = pawn.GetComponent<CrewVisualAnimator>();
            Assert.NotNull(rig);
            Assert.NotNull(rig.TorsoPivot);
            Assert.NotNull(visual);
            float upright = rig.TorsoPivot.localScale.y;
            Vector3 root = pawn.transform.position;
            Assert.IsTrue(_input.SelectThrowSelf());
            yield return new WaitForSeconds(.24f);
            Assert.That(rig.TorsoPivot.localScale.y, Is.LessThan(upright * .91f));
            float compressed = rig.TorsoPivot.localScale.y;
            for (int i = 0; i < 5; i++) yield return null;
            Assert.That(rig.TorsoPivot.localScale.y, Is.EqualTo(compressed).Within(.015f));
            Assert.That(Vector3.Distance(root, pawn.transform.position), Is.LessThan(.025f));
            Assert.IsTrue(pawn.IsGrounded);

            BattleApi.CancelOperation();
            yield return new WaitForSeconds(.17f);
            Assert.That(rig.TorsoPivot.localScale.y, Is.GreaterThan(upright * .96f));
            Assert.That(Vector3.Distance(root, pawn.transform.position), Is.LessThan(.025f));

            Assert.IsTrue(_input.SelectThrowSelf());
            yield return new WaitForSeconds(.24f);
            Assert.That(rig.TorsoPivot.localScale.y, Is.LessThan(upright * .91f));
            BattleApi.ConfirmOperation();
            Assert.That(visual.CurrentState, Is.EqualTo(CrewVisualState.JumpAir),
                "视觉蓄势不能延迟真实起飞；确认帧立即离地。");
            Assert.IsFalse(pawn.IsGrounded);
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
        public IEnumerator SwitchyardScreenAimKeepsDeckCircleAndReticleTogetherWhileCameraMoves()
        {
            yield return LoadPointAimBattle(7);
            var seat = new Vector3(24.858f, 2.5f, 12.413f);
            var actor = _battle.CurrentTeam.Characters.First(c => c != null && c.Alive
                && Vector3.Distance(c.transform.position, seat) < 1.5f);
            var deck = new Vector3(53.893f, 1f, 24.144f);
            Assert.IsTrue(_battle.PhysicsWorld.TerrainCollision.SampleTopY(deck.x, deck.z, deck.y + .5f, out deck.y));
            Assert.IsTrue(_input.SelectUnit(actor));
            yield return FindScreenSpot(actor, deck);
            Assert.IsTrue(BattleApi.SelectWeapon((int)WeaponId.Cannonball));
            yield return null;
            yield return null;

            var visual = Object.FindObjectOfType<TrajectoryPreview>();
            var ring = visual.transform.Find("TrajectoryBlastRing").GetComponent<MeshFilter>();
            var reticle = visual.transform.Find("TrajectoryReticle");
            var material = ring.GetComponent<MeshRenderer>().sharedMaterial;
            Assert.AreEqual((float)UnityEngine.Rendering.CompareFunction.Always, material.GetFloat("_ZTest"));
            Assert.Greater(reticle.Find("Crosshair").GetComponent<MeshRenderer>().sharedMaterial.renderQueue,
                material.renderQueue);
            var locked = _input.AimTarget;
            Assert.That(Vector3.Distance(locked, deck), Is.LessThan(.12f));
            Assert.IsFalse(_input.AimTargetClamped);
            var profile = ProjectileProfile.FromStats(WeaponCatalog.Get(WeaponId.Cannonball));
            var first = _input.AimImpactHit;
            Assert.AreEqual(BallisticHitKind.Floor, first.Kind);
            Vector3 bottom = first.Point - Vector3.up * profile.HalfHeight;
            Assert.That(Vector3.Distance(bottom, locked), Is.LessThan(.4f));
            float yaw = _driver.FocusYawDegrees;
            bool rayMoved = false;
            for (int i = 0; i < 8; i++)
            {
                _driver.ApplyCaptureYaw(yaw + i * .2f, deck + Vector3.right * (i * .1f));
                yield return null;
                rayMoved |= !TryScreenPick(_input.ReviewPointAimScreenPosition.Value, actor, out var picked)
                    || Vector3.Distance(picked, locked) > .3f;
                Assert.That(Vector3.Distance(_input.AimTarget, locked), Is.LessThan(.005f));
                Assert.IsTrue(reticle.gameObject.activeInHierarchy && ring.gameObject.activeInHierarchy);
                Assert.Greater(ring.sharedMesh.vertexCount, 0);
                Assert.That(Vector3.Distance(reticle.position, bottom + Vector3.up * TrajectoryPreview.ImpactMarkerLift),
                    Is.LessThan(.12f), "准星应贴着真实首触底心，而非沿扫盒角点游走。");
            }
            Assert.IsTrue(rayMoved);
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


        [UnityTest]
        public IEnumerator InkSurvivesTheDropOntoBrushAndScreenJumpsBackToScriptorium()
        {
            yield return LoadPointAimBattle(8);
            var actor = _battle.CurrentTeam.Characters.First(c => c != null && c.Alive && c.IsGrounded);
            var terrain = _battle.PhysicsWorld.TerrainCollision;
            var low = new Vector3(28.7f, 4f, 38f);
            var high = new Vector3(19.8f, 7f, 38f);
            Assert.IsTrue(terrain.SampleTopY(low.x, low.z, 12f, out var brush));
            Assert.That(brush, Is.EqualTo(low.y).Within(.12f));
            // 轮廓给出的是平台，不是其上陈设。R141 原剖面点正盖着 y=7.410 的凸起。
            // 只在原高岸相邻区域找落脚面，不按跳弧、是否能跳或者测试结果反选坐标。
            bool OnLanding(float x, float z) => terrain.SampleTopY(x, z, 12f, out var y) && Mathf.Abs(y - 7f) < .02f;
            bool found = false;
            for (int radius = 0; radius <= 8 && !found; radius++)
                for (int i = 0; i < 16; i++)
                {
                    var sample = high + Quaternion.Euler(0, 22.5f * i, 0) * Vector3.right * (.22f * radius);
                    if (Vector3.Distance(sample, low) < 8f || !OnLanding(sample.x, sample.z)) continue;
                    bool stable = true;
                    for (int corner = 0; corner < 4; corner++)
                        stable &= OnLanding(sample.x + (corner % 2 == 0 ? -.33f : .33f),
                            sample.z + (corner < 2 ? -.33f : .33f));
                    if (!stable) continue;
                    high = sample;
                    found = true;
                    break;
                }
            Assert.IsTrue(found, "书院邻域没有完整足底支撑的 +3m 平台");
            Debug.Log($"[InkReturn] authored high shelf={InkV(high)}");

            // 只布置脱离高台后的空中起点。落下、弹起、站稳均由原生棋子完成；
            // 不改阵营、行动点、速度、碰撞层或上台目标，不用世界坐标直塞预览。
            var half = actor.WorldHalfExtents;
            Vector3 root = new Vector3(low.x, high.y + half.y, low.z) - actor.ColliderCenterOffset;
            actor.transform.position = root;
            if (actor.Body != null) actor.Body.position = root;
            Physics.SyncTransforms();
            _battle.SyncPhysicsObstacles(true);
            bool falling = false;
            for (int i = 0; i < 120 && actor.Alive; i++)
            {
                yield return new WaitForFixedUpdate();
                falling |= !actor.IsGrounded && actor.CurrentVelocity.y < -1f;
                if (falling && actor.IsGrounded && actor.CurrentVelocity.sqrMagnitude < .001f) break;
            }
            Assert.IsTrue(falling && actor.Alive && actor.IsGrounded && actor.CurrentAction.CanThrow);
            var foot = actor.PhysicsCenter - Vector3.up * half.y;
            Assert.That(Vector3.Distance(foot, low), Is.LessThan(.15f), "失足后先由 Brush 承接");
            Assert.That(actor.CurrentVelocity.sqrMagnitude, Is.LessThan(.001f));
            _battle.SyncPhysicsObstacles(true);

            yield return FindScreenSpot(actor, high);
            Assert.IsTrue(_input.SelectUnit(actor));
            BattleApi.SelectThrowSelf();
            yield return null;
            yield return null;
            Assert.That(Vector3.Distance(_input.AimTarget, high), Is.LessThan(.17f));
            Assert.IsFalse(_input.AimTargetClamped || _input.AimPathObstructed);
            var preview = _input.AimImpactHit;
            Assert.AreEqual(BallisticHitKind.Floor, preview.Kind);
            Assert.That(Vector3.Distance(preview.SurfacePoint, high), Is.LessThan(.25f));

            BattleApi.ConfirmOperation();
            Assert.AreEqual(InteractionState.Executing, _input.State);
            bool lifted = false;
            for (int i = 0; i < 90 && actor.Alive; i++)
            {
                yield return new WaitForFixedUpdate();
                lifted |= !actor.IsGrounded && actor.CurrentVelocity.y > 0f;
                if (lifted && actor.IsGrounded && _input.State == InteractionState.SelectedIdle) break;
            }
            Assert.IsTrue(lifted && actor.Alive && actor.IsGrounded && actor.CurrentAction.CanShoot);
            Assert.AreEqual(InteractionState.SelectedIdle, _input.State);
            var landed = actor.PhysicsCenter - Vector3.up * actor.WorldHalfExtents.y;
            Assert.That(landed.y - foot.y, Is.EqualTo(3f).Within(.15f));
            Assert.That(Vector3.Distance(landed, preview.SurfacePoint), Is.LessThan(.24f));
            Debug.Log($"[InkReturn] low={InkV(foot)} target={InkV(high)} preview={InkV(preview.SurfacePoint)} landed={InkV(landed)}");
        }

        const string InkCandidateOptIn = "PC3D_L8_AIM_CANDIDATES";
        static readonly Vector3 InkAimNatural = new(43.88871f, 5f, 29.0402946f);
        static readonly Vector3 InkAimClick = new(43.8887138f, 5f, 29.0402832f);
        static readonly Vector3 InkOriginNatural = new(48.8384666f, 6.252f, 24.0905323f);
        static readonly Vector3 InkOriginClick = new(48.8384666f, 6.252f, 24.0905342f);

        [UnityTest]
        public IEnumerator InkOriginalFirstThrowContactCandidates()
        {
            if (Environment.GetEnvironmentVariable(InkCandidateOptIn) != "1")
                Assert.Ignore("原生候选诊断显式启用 " + InkCandidateOptIn + "=1");
            Assert.IsTrue(Application.isBatchMode, "不改变交互窗口中的在玩对局。");
            yield return LoadPointAimBattle(8);

            var actor = _battle.AllCrews.Single(c => c.CrewId == 0 && c.TeamIndex == 0);
            var prior = actor.transform.position;
            var openingFloor = new Vector3(48.84f, 5f, 24.09f);
            yield return FindScreenSpot(actor, openingFloor);
            Assert.IsTrue(_input.SelectUnit(actor));
            BattleApi.SelectThrowSelf();
            yield return null;
            yield return null;
            BattleApi.ConfirmOperation();
            bool leftGround = false;
            for (int i = 0; i < 70 && actor.Alive; i++)
            {
                yield return new WaitForFixedUpdate();
                leftGround |= !actor.IsGrounded;
                if (leftGround && actor.IsGrounded && _input.State == InteractionState.SelectedIdle) break;
            }
            Assert.IsTrue(leftGround && actor.Alive && actor.IsGrounded && actor.CurrentAction.CanShoot);
            Assert.That(Vector3.Distance(actor.transform.position, prior), Is.GreaterThan(1.4f));
            Assert.That(Vector3.Distance(StandardThrowRules.ThrowOrigin(actor.transform.position), InkOriginNatural),
                Is.LessThan(.25f), "先确认确实跳回原开局的出手区；原始微米输入由后面的对照单独传入。");

            yield return FindScreenSpot(actor, InkAimNatural);
            Assert.IsTrue(BattleApi.SelectWeapon((int)WeaponId.Banana));
            yield return null;
            yield return null;
            Assert.IsTrue(_input.IsOperationActive && _input.OperationIsWeapon);
            Assert.That(Vector3.Distance(_input.AimTarget, InkAimNatural), Is.LessThan(.18f));
            TraceInkFirstContacts(_battle, _input, actor, (eventName, detail) =>
                Debug.Log("[INK-AIM] " + eventName + " " + detail));
        }

        // Can also be called immediately before normal confirmation in the exact filmed turn.
        // Freeze only the two logged origin/target pairs as queries into the live PhysicsWorld;
        // never move characters, inject a shot, change terrain or change the recorder's aim.
        internal static void TraceInkFirstContacts(BattleController battle, BattleInteractionController input,
            CrewBase actor, Action<string, string> report)
        {
            if (Environment.GetEnvironmentVariable(InkCandidateOptIn) != "1" || battle.LevelNumber != 8
                || input.CurrentWeaponId != WeaponId.Banana) return;

            const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic;
            var snapshot = (PointAimSurface)typeof(BattleInteractionController).GetField("_requestedAim", Instance).GetValue(input);
            var origin = (Vector3)typeof(BattleInteractionController).GetField("_aimOrigin", Instance).GetValue(input);
            var liveVelocity = (Vector3)typeof(BattleInteractionController).GetField("_aimVelocity", Instance).GetValue(input);
            report("ink_aim_live", FormattableString.Invariant(
                $"origin={InkV(origin)} target={InkV(snapshot.Point)} normal={InkV(snapshot.Normal)} water={snapshot.Water} velocity={InkV(liveVelocity)} preview={InkHit(input.AimImpactHit)}"));

            TraceInkChoice("live", battle.PhysicsWorld, actor.CrewId, origin, snapshot, report);
            TraceInkChoice("R62", battle.PhysicsWorld, actor.CrewId, InkOriginNatural,
                new PointAimSurface(InkAimNatural, snapshot.Normal, snapshot.Water), report);
            TraceInkChoice("R63", battle.PhysicsWorld, actor.CrewId, InkOriginClick,
                new PointAimSurface(InkAimClick, snapshot.Normal, snapshot.Water), report);
        }

        static void TraceInkChoice(string sample, BattlePhysicsWorld world, int crew,
            Vector3 origin, PointAimSurface surface, Action<string, string> report)
        {
            var profile = ProjectileProfile.FromStats(WeaponCatalog.Get(WeaponId.Banana));
            var half = new Vector3(profile.HalfWidth, profile.HalfHeight, profile.HalfDepth);
            float gravity = StandardThrowRules.LaunchGravityY * profile.GravityScale;
            var arc = new Vector3[StandardThrowRules.PreviewMaxSteps];
            Vector3 chosen = PointAimRules.SelectThrow(world, origin, surface, half, crew, profile.TwangMax,
                gravity, arc, out var target, out bool clamped);
            report("ink_aim_choice", FormattableString.Invariant(
                $"sample={sample} origin={InkV(origin)} target={InkV(target)} normal={InkV(surface.Normal)} half={InkV(half)} gravity={gravity:R} clamped={clamped} speed={chosen.magnitude:R} chosen={InkV(chosen)}"));
            if (clamped) return;

            const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic;
            var rules = typeof(PointAimRules);
            Vector3 n = surface.Normal;
            float support = Mathf.Abs(n.x) * half.x + Mathf.Abs(n.y) * half.y + Mathf.Abs(n.z) * half.z;
            Vector3 delta = target + (surface.Water ? Vector3.zero : n * support) - origin;
            var args = new object[] { delta, profile.TwangMax, gravity, 0, 0, 0 };
            if (!(bool)rules.GetMethod("GetThrowTimes", Static).Invoke(null, args)) return;
            int primary = (int)args[3], first = (int)args[4], last = (int)args[5];
            int alternatives = (int)rules.GetField("AlternativeTicks", Static).GetRawConstantValue();
            int substeps = (int)rules.GetField("AimSamplesPerStep", Static).GetRawConstantValue();
            float aimTick = LevelGeometry.FrameSeconds / substeps;
            float acceptance = (float)rules.GetField("ClearTargetError", Static).GetRawConstantValue();
            var seen = new System.Collections.Generic.HashSet<int>();

            void Visit(int tick)
            {
                if (!seen.Add(tick)) return;
                Vector3 raw = PointAimRules.VelocityAtTime(delta, gravity, tick * aimTick);
                bool legal = raw.sqrMagnitude <= profile.TwangMax * profile.TwangMax
                    && StandardThrowRules.IsLegalWeaponVelocity(raw);
                if (!legal) return;
                string rawHit = InkTrace(world, crew, origin, raw, half, gravity, target, n, arc,
                    out float error);
                string forward = StandardThrowRules.TryReadWeaponParams(raw, out var parameters)
                    ? InkTrace(world, crew, origin, StandardThrowRules.LaunchVelocity(parameters), half,
                        gravity, target, n, arc, out _) : "unrepresentable";
                report("ink_aim_candidate", FormattableString.Invariant(
                    $"sample={sample} tick={tick} dt={tick * aimTick:R} primary={tick == primary} selected={Vector3.Distance(chosen, raw) < .0001f} clear={error <= acceptance} v={InkV(raw)} raw={rawHit} forward={forward}"));
            }

            Visit(primary);
            for (int i = 1; i <= 8; i++)
            {
                int higher = Mathf.Min(last, primary + i * alternatives);
                int lower = Mathf.Max(first, primary - i * alternatives);
                Visit(higher);
                Visit(lower);
                if (higher == last && lower == first) break;
            }
        }

        static string InkTrace(BattlePhysicsWorld world, int crew, Vector3 origin, Vector3 velocity,
            Vector3 half, float gravity, Vector3 target, Vector3 desiredNormal, Vector3[] arc, out float error)
        {
            bool contact = ThrowTrajectory.Simulate(world, origin, velocity, half, gravity, true, 0f, 0f,
                0, crew, arc, out int count, out BallisticHit hit, out float flight);
            float distance = contact ? Vector3.Distance(hit.SurfacePoint, target) : float.PositiveInfinity;
            float normalPenalty = desiredNormal.y > .65f && hit.Normal.y < .45f ? .75f : 0f;
            error = distance + normalPenalty;
            string collider = "none";
            if (contact && count > 0)
            {
                Vector3 before = count == 1 ? origin : arc[count - 2];
                float step = LevelGeometry.FrameSeconds;
                var stepVelocity = velocity;
                for (int i = 0; i < count; i++) stepVelocity.y += gravity * step;
                Vector3 span = (before + stepVelocity * step) - before;
                float length = span.magnitude;
                if (length > 1e-6f && Physics.BoxCast(before, half, span / length, out var terrainHit,
                    Quaternion.identity, length, BattleLayers.TerrainMask, QueryTriggerInteraction.Ignore))
                {
                    var t = terrainHit.collider.transform;
                    collider = (t.parent != null ? t.parent.name + "/" : "") + t.name;
                    collider += FormattableString.Invariant($"@{terrainHit.distance / length:R}/{InkV(terrainHit.normal)}");
                }
            }
            return FormattableString.Invariant(
                $"({InkHit(hit)} first_s={flight:R} distance={distance:R} normal_penalty={normalPenalty:R} score={error:R} terrain_cast={collider})");
        }

        static string InkHit(BallisticHit hit) => FormattableString.Invariant(
            $"{hit.Kind} id={hit.ObstacleId} t={hit.TimeFraction:R} center={InkV(hit.Point)} surface={InkV(hit.SurfacePoint)} n={InkV(hit.Normal)}");

        static string InkV(Vector3 value) => FormattableString.Invariant($"{value.x:R},{value.y:R},{value.z:R}");

        IEnumerator LoadPolarBattle() => LoadPointAimBattle(6);

        IEnumerator LoadPointAimBattle(int level)
        {
            Assert.IsTrue(PendingLevel.SetPending(level));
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
            Assert.AreEqual(level, _battle.LevelNumber);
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
