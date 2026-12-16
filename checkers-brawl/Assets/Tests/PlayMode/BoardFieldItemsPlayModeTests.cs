using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using CheckersBrawl.Battle;
using CheckersBrawl.Battle.Levels;
using CheckersBrawl.Combat;
using CheckersBrawl.Core;
using CheckersBrawl.Data;
using CheckersBrawl.Roguelike;
using CheckersBrawl.Rendering.Pixelart;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace CheckersBrawl.Tests
{
    public sealed class BoardFieldItemsPlayModeTests
    {
        BattleController _battle;
        BattleInteractionController _input;
        AimMode _mode;

        [SetUp]
        public void Begin()
        {
            HeadlessFrustumNoise.Suppress();
            _mode = AimSettings.Mode;
            AimSettings.SetCached(AimMode.Point);
        }

        [TearDown]
        public void End()
        {
            if (_input != null)
            {
                _input.ReviewPointAimWorldTarget = null;
                _input.ReviewExecutingPointer = null;
            }
            PendingLevel.ClearPending();
            AimSettings.SetCached(_mode);
            BattleApi.ForceResume();
        }

        [UnityTest]
        public IEnumerator GlowSpriteStandardShotRestsAcrossTurnAndWarnsForAnActualJump()
        {
            yield return Open();
            Assert.IsTrue(ChooseRealShot(WeaponId.Mine, out var owner, out var aim));
            int team = owner.TeamIndex;
            yield return FireRealKit(WeaponId.Mine, owner, aim);
            var mine = _battle.AllProjectiles.Single(p => p != null && p.WeaponId == WeaponId.Mine);
            yield return Until(() => mine != null && mine.IsGlowResting, "感应萤石没有在实际碰撞上落稳。");
            Assert.IsFalse(mine.IsInFlight, "待机的萤石不能占用回合锁。");

            yield return Until(() => _battle.CurrentTeam.TeamIndex != team, "待机萤石造成回合不推进。");
            Assert.IsTrue(mine != null && mine.IsGlowResting, "萤石未跨回合保留。");
            Object.FindObjectOfType<TurnManager>().RequestEndTurn();
            yield return Until(() => _battle.CurrentTeam.TeamIndex == team && _input.State == InteractionState.FreeCamera,
                "未交回原队合法跳跃窗口。");

            Vector3 at = mine.transform.position - Vector3.up * ProjectileProfile.FromStats(WeaponCatalog.Get(WeaponId.Mine)).HalfHeight;
            Assert.IsTrue(ChooseJumpOver(owner, at, out var floor), "应有一个真实跳跃经过同层感应区域。");
            Assert.IsTrue(_input.SelectUnit(owner));
            BattleApi.SelectThrowSelf();
            Assert.IsTrue(BattleApi.Selection.IsOperationActive);
            _input.ReviewPointAimWorldTarget = floor;
            yield return Until(() => (_input.AimTarget - floor).sqrMagnitude < .0025f, "目标没有进入正式跳跃预览。");
            BattleApi.ConfirmOperation();
            yield return Until(() => mine != null && mine.IsGlowWarning, "真实跳跃未触发乱入预警。");
            Assert.IsTrue(mine.IsInFlight, "短预警期间应等待色波处理。");
            yield return Until(() => mine == null, "发完色波后萤石未从场景中退场。");
        }

        [UnityTest]
        public IEnumerator DyeBottleStandardShotPaintsDryFloorBothWaysAndSurvivesTurnBoundary()
        {
            yield return Open();
            Assert.IsTrue(ChooseRealShot(WeaponId.RumBottle, out var owner, out var aim));
            int team = owner.TeamIndex;
            yield return FireRealKit(WeaponId.RumBottle, owner, aim);
            yield return Until(() => Object.FindObjectOfType<BoardDyeTrail>() is BoardDyeTrail paint
                && paint.VisiblePointCount > 12, "真实染色瓶未形成两条有长度的色线。");
            var trace = Object.FindObjectOfType<BoardDyeTrail>();
            foreach (string arm in new[] { "DyeLeft", "DyeRight" })
            {
                var filter = trace.transform.Find(arm).GetComponent<MeshFilter>();
                Assert.Greater(filter.sharedMesh.vertexCount, 8, $"{arm} 必须是一段实际展开的色线。");
                foreach (Vector3 v in filter.sharedMesh.vertices)
                    Assert.IsTrue(BoardFieldRules.TryFloorNear(_battle.PhysicsWorld, filter.transform.TransformPoint(v), .10f, out _),
                        $"{arm} 渲染节点对应真实干地，而不是悬空。");
            }
            yield return Until(() => _battle.CurrentTeam.TeamIndex != team, "色线不应挡住换边。");
            Assert.IsTrue(trace != null && trace.VisiblePointCount > 0, "换边后色线仍应在棋盘上。");
        }

        [UnityTest]
        public IEnumerator ParasolChimeGlidesAndPlayerClickFoldsWithoutDetonatingInAir()
        {
            yield return Open();
            var item = WeaponId.ParachuteBomb;
            Assert.IsTrue(ChooseParasolShot(.72f, out var owner, out var target));
            yield return FireRealKit(item, owner, target);
            var chime = _battle.AllProjectiles.Single(p => p != null && p.WeaponId == item);
            yield return Until(() => chime != null && chime.IsParasolGliding, "未在真实投掷下降段开伞。");
            _battle.RequestClickDetonateForCurrentPlayer();
            yield return Until(() => chime == null || !chime.IsParasolGliding, "正常操作点击未收伞。");
            Assert.IsTrue(chime != null && chime.IsInFlight, "收伞应恢复下落，而不是空中引爆。");
        }

        [UnityTest]
        public IEnumerator ParasolChimeHoldFansReleaseKeepsCanopyAndAnExplicitTapFolds()
        {
            yield return Open(6);
            var item = WeaponId.ParachuteBomb;
            Assert.IsTrue(ChooseParasolShot(1.16f, out var owner, out var target),
                "极夜应有真正能开伞并维持操控窗口的一次出手。");
            yield return FireRealKit(item, owner, target);
            var chime = _battle.AllProjectiles.Single(p => p != null && p.WeaponId == item);
            _input.ReviewExecutingPointer = new BattleIntentFrame { PrimaryHeld = true };
            yield return Until(() => chime != null && chime.IsParasolGliding, "未开伞。");
            Assert.IsTrue(BattleApi.ParasolFanAvailable);
            Assert.IsFalse(BattleApi.IsFanningParasol, "发射动作留下的按住不是一次新按下。");

            var cam = Camera.main;
            Object.FindObjectOfType<BattleCameraDriver>().ApplyCaptureYaw(24f, chime.transform.position);
            Vector3 axis = cam.transform.right;
            axis.y = 0f;
            axis.Normalize();
            Vector2 PointerFromLeft() => PixelScaleContract.ViewToZoomed(
                (Vector2)cam.WorldToScreenPoint(chime.transform.position - axis * 2.6f),
                cam.pixelRect.center, Mathf.Max(1f, PixelartZoom.Current));

            _input.ReviewExecutingPointer = new BattleIntentFrame { PrimaryReleased = true };
            yield return null;
            _input.ReviewExecutingPointer = new BattleIntentFrame
            {
                PrimaryPressed = true, PrimaryHeld = true, PointerScreenPosition = PointerFromLeft()
            };
            yield return null;
            while (chime != null && chime.IsParasolGliding && !chime.IsPlayerFanning)
            {
                _input.ReviewExecutingPointer = new BattleIntentFrame
                {
                    PrimaryHeld = true, PointerScreenPosition = PointerFromLeft()
                };
                yield return null;
            }
            Assert.IsTrue(chime != null && chime.IsPlayerFanning, "执行输入的长按未对真实弹体施风。");
            var stateField = chime.GetType().GetField("_parasol", BindingFlags.Instance | BindingFlags.NonPublic);
            var vField = chime.GetType().GetField("_velocity", BindingFlags.Instance | BindingFlags.NonPublic);
            var baseline = (ParasolGlideRules.State)stateField.GetValue(chime);
            Vector3 noFan = (Vector3)vField.GetValue(chime);
            ParasolGlideRules.PrepareStep(ref baseline, ref noFan, StandardThrowRules.LaunchGravityY,
                Time.fixedDeltaTime, false);
            yield return new WaitForFixedUpdate();
            Assert.IsTrue(chime != null && chime.IsParasolGliding);
            Assert.That(Vector3.Dot((Vector3)vField.GetValue(chime) - noFan, axis), Is.GreaterThan(.35f),
                "不是只有特效：比较同一时刻免风对照后的真实速度必须背离指针。");

            _input.ReviewExecutingPointer = new BattleIntentFrame { PrimaryReleased = true };
            yield return Until(() => chime != null && !chime.IsPlayerFanning, "松手未停风。");
            Assert.IsTrue(chime.IsParasolGliding, "长按后松手不得连带收伞。");
            _input.ReviewExecutingPointer = new BattleIntentFrame
            {
                PrimaryPressed = true, PrimaryHeld = true, PointerScreenPosition = PointerFromLeft()
            };
            yield return null;
            _input.ReviewExecutingPointer = new BattleIntentFrame { PrimaryReleased = true };
            yield return Until(() => chime != null && !chime.IsParasolGliding, "短按抬手必须收伞。");
            Assert.IsTrue(chime.IsInFlight);
        }

        bool ChooseParasolShot(float minFlight, out CrewBase owner, out Vector3 target)
        {
            owner = null;
            target = default;
            var world = _battle.PhysicsWorld;
            var item = WeaponId.ParachuteBomb;
            var profile = ProjectileProfile.FromStats(WeaponCatalog.Get(item));
            var half = new Vector3(profile.HalfWidth, profile.HalfHeight, profile.HalfDepth);
            var samples = new Vector3[StandardThrowRules.PreviewMaxSteps];
            ProjectileContactRules.Resolve(item, out float friction, out float bounce);
            foreach (var crew in _battle.CurrentTeam.Characters.Where(c => c.Alive && c.IsGrounded))
            {
                Vector3 hand = StandardThrowRules.ThrowOrigin(crew.transform.position);
                foreach (var candidate in CandidateFloors(world, crew.transform.position, 4f, minFlight > 1f ? 24f : 13f))
                {
                    if (!BallisticAimRules.TrySolveVelocity(hand, candidate, StandardThrowRules.MaxLaunchSpeed,
                            StandardThrowRules.LaunchGravityY, out var v)
                        || !ParasolGlideRules.PredictLanding(world, hand, v, half, _battle.LevelNumber,
                            StandardThrowRules.LaunchGravityY, friction, bounce, crew.CrewId, samples,
                            out _, out var hit, out float t, out _)
                        || t < minFlight || hit.Kind != BallisticHitKind.Floor) continue;
                    owner = crew;
                    target = candidate;
                    break;
                }
                if (owner != null) break;
            }
            return owner != null;
        }

        IEnumerator Open(int level = 1)
        {
            Assert.IsFalse(RoguelikeRunApi.HasPlayerRun || RoguelikeRunApi.BattleRequested);
            Assert.IsTrue(PendingLevel.SetPending(level));
            yield return SceneManager.LoadSceneAsync(SceneNames.Battle);
            _battle = Object.FindObjectOfType<BattleController>();
            _input = Object.FindObjectOfType<BattleInteractionController>();
            Assert.NotNull(_battle);
            Assert.NotNull(_input);
            Assert.AreEqual(level, _battle.LevelNumber);
            _battle.GetTeam(0).AiControlled = _battle.GetTeam(1).AiControlled = false;
            yield return Until(() => _battle.CurrentTeam != null && _battle.CurrentTeam.Characters.Any(c => c.IsGrounded),
                "自由对局没有可行动的真实队伍。");
        }

        IEnumerator FireRealKit(WeaponId item, CrewBase owner, Vector3 aim)
        {
            var receipt = new SupplyReceipt();
            Assert.IsTrue(receipt.TryStart(owner.Inventory, new[] { item }, 0), "正式战术物件未配置可领。");
            Assert.IsTrue(receipt.Tick(.01f, out var awarded));
            CollectionAssert.AreEqual(new[] { item }, awarded);
            int before = owner.Inventory.CountUses(item);
            Assert.IsTrue(_input.SelectUnit(owner));
            Assert.IsTrue(BattleApi.SelectWeapon((int)item));
            _input.ReviewPointAimWorldTarget = aim;
            yield return Until(() => (_input.AimTarget - aim).sqrMagnitude < .0025f, "未进入正常投掷目标。");
            BattleApi.ConfirmOperation();
            Assert.AreEqual(before - 1, owner.Inventory.CountUses(item));
            Assert.IsTrue(_battle.AllProjectiles.Any(p => p != null && p.WeaponId == item));
            _input.ReviewPointAimWorldTarget = null;
        }

        bool ChooseRealShot(WeaponId item, out CrewBase owner, out Vector3 aim)
        {
            var world = _battle.PhysicsWorld;
            var stats = WeaponCatalog.Get(item);
            var profile = ProjectileProfile.FromStats(stats);
            bool dye = item == WeaponId.RumBottle;
            var arm = new List<Vector3>();
            foreach (var crew in _battle.CurrentTeam.Characters.Where(c => c.Alive && c.IsGrounded))
            {
                Vector3 hand = StandardThrowRules.ThrowOrigin(crew.transform.position);
                foreach (var point in CandidateFloors(world, crew.transform.position, dye ? 3f : 4.6f, 10.5f))
                {
                    if (!BallisticAimRules.TrySolveVelocity(hand, point, StandardThrowRules.MaxLaunchSpeed,
                            StandardThrowRules.LaunchGravityY, out var v)
                        || !PredictSeat(world, item, profile, crew.CrewId, hand, v, out var seat))
                        continue;
                    if (!dye)
                    {
                        if (_battle.AllCrews.Any(c => c.Alive && BoardFieldRules.SameShelfNearby(
                                c.PhysicsCenter - Vector3.up * c.WorldHalfExtents.y,
                                seat, ProjectileTriggerRules.ProximityRadiusUnits + .4f)))
                            continue;
                        if (!ChooseJumpOver(crew, seat, out _)) continue;
                    }
                    else
                    {
                        Vector3 axis = Vector3.Cross(Vector3.up, v);
                        BoardFieldRules.TraceDyeArm(world, seat, axis, arm);
                        if (arm.Count < 9) continue;
                        BoardFieldRules.TraceDyeArm(world, seat, -axis, arm);
                        if (arm.Count < 9) continue;
                    }
                    owner = crew;
                    aim = point;
                    return true;
                }
            }
            owner = null;
            aim = default;
            return false;
        }

        static bool PredictSeat(BattlePhysicsWorld world, WeaponId item, ProjectileProfile profile, int id,
            Vector3 p, Vector3 v, out Vector3 seat)
        {
            bool dye = item == WeaponId.RumBottle;
            ProjectileContactRules.Resolve(item, out float friction, out float bounce);
            var half = new Vector3(profile.HalfWidth, profile.HalfHeight, profile.HalfDepth);
            for (int i = 0; i < 120; i++)
            {
                bool hitNow = world.SimulateStep(ref p, ref v, half, StandardThrowRules.LaunchGravityY * profile.GravityScale,
                    LevelGeometry.FrameSeconds, id, dye, friction, bounce, out var hit);
                if (hitNow && (hit.Kind == BallisticHitKind.Water || hit.Kind == BallisticHitKind.OutOfBounds)) break;
                if (dye)
                {
                    if (hitNow)
                    {
                        if (hit.Kind == BallisticHitKind.Floor &&
                            BoardFieldRules.TryFloorNear(world, hit.SurfacePoint, .24f, out seat)) return true;
                        break;
                    }
                    continue;
                }
                bool floor = hitNow && hit.Kind == BallisticHitKind.Floor;
                Vector3 foot = floor ? hit.SurfacePoint : p - Vector3.up * half.y;
                if (v.sqrMagnitude <= .16f && BoardFieldRules.TryFloorNear(world, foot, floor ? .20f : .075f, out seat))
                    return true;
            }
            seat = default;
            return false;
        }

        bool ChooseJumpOver(CrewBase actor, Vector3 seat, out Vector3 floor)
        {
            var world = _battle.PhysicsWorld;
            var steps = new Vector3[StandardThrowRules.PreviewMaxSteps];
            foreach (var point in CandidateFloors(world, seat, .55f, 2.4f))
            {
                if (!BoardFieldRules.SameShelfNearby(point, seat, 2.45f)) continue;
                Vector3 target = point + Vector3.up * actor.WorldHalfExtents.y;
                JumpRules.ClampTarget(actor.PhysicsCenter, target, out bool clamp);
                if (clamp) continue;
                var v = JumpRules.LaunchVelocity(actor.PhysicsCenter, target);
                if (!JumpRules.PredictLanding(world, actor.PhysicsCenter, v, actor.WorldHalfExtents, actor.CrewId, steps,
                        out int n, out var landing, out _, out _)
                    || landing.Kind != BallisticHitKind.Floor || n < 3) continue;
                for (int i = 1; i < n - 1; i++)
                    if (BoardFieldRules.SameShelfNearby(steps[i] - Vector3.up * actor.WorldHalfExtents.y,
                        seat, ProjectileTriggerRules.ProximityRadiusUnits - .2f))
                    {
                        floor = point;
                        return true;
                    }
            }
            floor = default;
            return false;
        }

        static IEnumerable<Vector3> CandidateFloors(BattlePhysicsWorld world, Vector3 anchor, float min, float max)
        {
            for (float r = min; r <= max; r += .55f)
                for (int sector = 0; sector < 16; sector++)
                {
                    Vector3 at = anchor + Quaternion.Euler(0f, sector * 22.5f, 0f) * Vector3.forward * r;
                    if (BoardFieldRules.TryFloorNear(world, at, 2.1f, out var floor)) yield return floor;
                }
        }

        static IEnumerator Until(Func<bool> condition, string reason)
        {
            float deadline = Time.realtimeSinceStartup + 12f;
            while (!condition())
            {
                if (Time.realtimeSinceStartup >= deadline) Assert.Fail(reason);
                yield return null;
            }
        }
    }
}
