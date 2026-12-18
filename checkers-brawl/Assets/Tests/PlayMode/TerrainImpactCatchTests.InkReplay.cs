using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CheckersBrawl.ArtReview;
using CheckersBrawl.Battle;
using CheckersBrawl.Battle.Levels;
using CheckersBrawl.Battle.Terrain;
using CheckersBrawl.Core;
using CheckersBrawl.Roguelike;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace CheckersBrawl.Tests
{
    public sealed partial class TerrainImpactCatchTests
    {
        const string InkOptIn = "PC3D_INK_IMPACT_REPLAY";
        const int InkLevel = 8;
        const float LateralCap = 16f;
        const int HighHpThreshold = 70;
        const float HighHpPlanarScale = .75f;
        static readonly float[] ShiftBack = { 1.2f, 2.4f, 3.6f, 4.8f, 6f, 7.2f };
        static readonly float[] ShiftSide = { 0f, 1.2f, -1.2f, 2.4f, -2.4f };
        static readonly float[] TierOffsets = { 1.7f, 2.7f, 4.1f, 5.5f, 7.3f, 9.2f };

        // 仅固定提供的棋盘状态。脚下点、首次离地速度、受击后 HP 和出局类别，不含对局、玩家或棋子标识。
        static readonly (string Tag, Vector3 Feet, Vector3 FirstVelocity, int Hp, Ending Expected)[] InkCases =
        {
            ("A", new Vector3(65.456f, 2.502f, 35.757f), new Vector3(23.548f, 19.246f, 4.709f), 43, Ending.OutOfBounds),
            ("B", new Vector3(36.464f, 7.502f, 20.908f), new Vector3(6.689f, 22.350f, -21.916f), 50, Ending.OutOfBounds),
            ("C", new Vector3(24.797f, 3.002f, 55.910f), new Vector3(-3.492f, 7.663f, 7.814f), 81, Ending.Water),
            ("D", new Vector3(54.142f, 5.002f, 18.787f), new Vector3(5.286f, 6.235f, -4.715f), 85, Ending.Water),
        };

        [UnityTest]
        public IEnumerator L08_InkPass_ReplayFourLiveTerrainKnockbacks()
        {
            if (Environment.GetEnvironmentVariable(InkOptIn) != "1")
                Assert.Ignore($"真实受击定向对照需显式设置 {InkOptIn}=1。");
            Assert.IsFalse(RoguelikeRunApi.HasPlayerRun || RoguelikeRunApi.BattleRequested,
                "请单独运行这条正式自由对局探针。");
            HeadlessFrustumNoise.Suppress();
            int review = ArtReviewCaptureOverride.LevelNumber;
            ArtReviewCaptureOverride.LevelNumber = 0;
            try
            {
                Assert.IsTrue(PendingLevel.SetPending(InkLevel));
                void MuteTeams(Scene scene, LoadSceneMode mode)
                {
                    if (scene.name != SceneNames.Battle) return;
                    var b = Object.FindObjectOfType<BattleController>();
                    if (b == null || b.LevelNumber != InkLevel) return;
                    if (b.GetTeam(0) != null) b.GetTeam(0).AiControlled = false;
                    if (b.GetTeam(1) != null) b.GetTeam(1).AiControlled = false;
                }
                SceneManager.sceneLoaded += MuteTeams;
                try { yield return SceneManager.LoadSceneAsync(SceneNames.Battle); }
                finally { SceneManager.sceneLoaded -= MuteTeams; }

                var battle = Object.FindObjectOfType<BattleController>();
                Assert.NotNull(battle);
                Assert.AreEqual(InkLevel, battle.LevelNumber);
                var shapes = battle.GetTeam(0).Characters.Where(c => c != null && c.Alive)
                    .Select(c => c.WorldHalfExtents).ToArray();
                Assert.IsNotEmpty(shapes);
                Vector3 half = shapes[0];
                Assert.IsTrue(shapes.All(s => (s - half).sqrMagnitude <= .0001f),
                    "红队碰撞体形状不一致；输入只有脚下点，不能擅猜使用哪个盒体。");
                var actual = battle.PhysicsWorld;
                Assert.That(actual.TerrainCollision, Is.InstanceOf<SceneTerrainCollision>());
                Physics.SyncTransforms();
                // 隔离二次碰撞和外加弹体；不改地图，只复用原生碰撞、真实水面与实际棋盘边界。
                var world = new BattlePhysicsWorld();
                world.Configure(actual.TerrainCollision, actual.WaterWorldY, actual.WorldWidth, actual.WorldDepth);
                CompareInkCases(world, half, Time.fixedDeltaTime);
            }
            finally
            {
                ArtReviewCaptureOverride.LevelNumber = review;
                PendingLevel.ClearPending();
            }
        }

        static void CompareInkCases(BattlePhysicsWorld world, Vector3 half, float dt)
        {
            Assert.Greater(dt, 0f);
            Assert.Greater(half.x * half.y * half.z, 0f);
            var lines = new List<string>
            {
                "case\tvariant\tvalue_timing_model\tobserved_end\tobserved_hp\tobserved_feet_xyz"
                + "\tsample_feet_xyz\tstart_height_change_from_observed_m\tforward_contiguous_m\tfirst_recorded_v_xyz"
                + "\tinput_v_xyz\tresult\tfinal_feet_xyz\tboundary_margin_m\tfixed_s\tpeak_feet_y_m"
                + "\tfirst_confirmed_ground_xyz\tfirst_confirmed_lower_xyz\tfollowup_jump\tfollowup_feet_xyz"
            };
            int reconstructedMatches = 0, anyTimingMatches = 0;
            var mismatches = new List<string>();
            foreach (var c in InkCases)
            {
                Vector3 center = c.Feet + Vector3.up * half.y;
                if (!CrewPhysicsRules.HasGroundSupport(world, center, half, NoActorId)
                    && (!TryStand(world, center, center.y + .22f, center.y - .18f, half, out center)
                        || Mathf.Abs((center.y - half.y) - c.Feet.y) > .12f))
                {
                    RecordUnavailable(lines, c.Tag, "original_ground", c.Expected, c.Hp, c.Feet, c.FirstVelocity);
                    mismatches.Add(c.Tag + ": exact seat unavailable");
                    continue;
                }

                var flat = new Vector3(c.FirstVelocity.x, 0f, c.FirstVelocity.z);
                Vector3 dir = flat.normalized;
                // 首次离地观察通常已含一次 g*dt：还原一次物理步前速度，并另保留原读数直接起步作为敏感性对照。
                Vector3 firstStep = c.FirstVelocity - Vector3.up * (StandardThrowRules.LaunchGravityY * dt);
                var from = MakeStart(world, half, center, dir);
                var restored = RecordInk(lines, world, half, from, "original_inverse_one_step", "inverse_one_step",
                    c.Tag, c.Expected, c.Hp, c.Feet, c.FirstVelocity, firstStep, dt);
                var literal = RecordInk(lines, world, half, from, "original_read_as_initial", "read_as_initial",
                    c.Tag, c.Expected, c.Hp, c.Feet, c.FirstVelocity, c.FirstVelocity, dt);
                bool matches = restored.End == c.Expected;
                bool literalMatches = literal.End == c.Expected;
                if (matches) reconstructedMatches++;
                if (matches || literalMatches) anyTimingMatches++;
                else mismatches.Add($"{c.Tag}: expected {c.Expected}, got {restored.End}/{literal.End}");
                bool useLiteral = !matches && literalMatches;
                string timing = useLiteral ? "read_as_initial" : "inverse_one_step";
                Vector3 anchor = useLiteral ? c.FirstVelocity : firstStep;

                // 一次只改一轴：下列站位使用原冲击；后两行回到原站位，只改平推，保留向上分量。
                if (PickInboard(world, half, center, dir, out Vector3 inward))
                    _ = Record("same_bench_inboard", inward, anchor);
                else RecordUnavailable(lines, c.Tag, "same_bench_inboard", c.Expected, c.Hp, c.Feet, c.FirstVelocity);
                if (PickOtherTier(world, half, center, -1, out Vector3 below))
                    _ = Record("reachable_lower_start", below, anchor);
                else RecordUnavailable(lines, c.Tag, "reachable_lower_start", c.Expected, c.Hp, c.Feet, c.FirstVelocity);
                if (PickOtherTier(world, half, center, 1, out Vector3 above))
                    _ = Record("reachable_higher_start", above, anchor);
                else RecordUnavailable(lines, c.Tag, "reachable_higher_start", c.Expected, c.Hp, c.Feet, c.FirstVelocity);

                float sideSpeed = Mathf.Sqrt(FlatSqr(anchor));
                var cap = Record("cap_planar_16", center,
                    ScaleFlat(anchor, sideSpeed > LateralCap ? LateralCap / sideSpeed : 1f));
                var highHp = Record("high_hp_only_planar_75pct", center,
                    ScaleFlat(anchor, c.Hp >= HighHpThreshold ? HighHpPlanarScale : 1f));

                Debug.Log($"[InkImpactReplay] sample={c.Tag} foot={V(c.Feet)} hp={c.Hp} observed={c.Expected}; " +
                    $"original={restored.End}/{literal.End} reference={timing}; cap={cap.End} " +
                    $"highHp={highHp.End} (capApplied={sideSpeed > LateralCap}, highHpApplied={c.Hp >= HighHpThreshold})");
                Trial Record(string variant, Vector3 start, Vector3 velocity) => RecordInk(
                    lines, world, half, MakeStart(world, half, start, dir), variant, timing,
                    c.Tag, c.Expected, c.Hp, c.Feet, c.FirstVelocity, velocity, dt);
            }

            string target = Path.Combine(Path.GetTempPath(), "pc3d-ink-impact-replay");
            Directory.CreateDirectory(target);
            string report = Path.Combine(target, $"L08-{DateTime.UtcNow:yyyyMMdd-HHmmss-fff}.tsv");
            File.WriteAllLines(report, lines);
            Debug.Log($"[InkImpactReplay] restored={reconstructedMatches}/4 either_timing={anyTimingMatches}/4 " +
                $"dt={F(dt)} half={V(half)} world={F(world.WorldWidth)}x{F(world.WorldDepth)} " +
                $"water={F(world.WaterWorldY)}; TSV {report}");
            Assert.AreEqual(4, anyTimingMatches, "在两种明示采样时机中都未复现的原状，不能当成已验证的救援反事实："
                + string.Join("; ", mismatches) + "；详细实验仍保留在 " + report);
        }

        static Vector3 ScaleFlat(Vector3 v, float ratio) => new Vector3(v.x * ratio, v.y, v.z * ratio);

        static Start MakeStart(BattlePhysicsWorld world, Vector3 half, Vector3 center, Vector3 dir) =>
            ClassifyStart(world, half, center, dir, out var s) ? s : new Start(center, dir, Opening.Interior, -1, -1);

        static float SupportedAhead(BattlePhysicsWorld world, Vector3 half, Vector3 p, Vector3 dir)
        {
            float total = 0f;
            for (float d = .35f; d <= 9f; d += .35f)
            {
                if (!TryStand(world, p + dir * d, p.y + .40f, p.y - .40f, half, out _)) break;
                total = d;
            }
            return total;
        }

        static bool PickInboard(BattlePhysicsWorld world, Vector3 half, Vector3 origin, Vector3 dir, out Vector3 inboard)
        {
            inboard = default;
            Vector3 side = Vector3.Cross(Vector3.up, dir);
            float best = SupportedAhead(world, half, origin, dir) + .69f;
            float nearest = float.PositiveInfinity;
            foreach (float back in ShiftBack)
                foreach (float lateral in ShiftSide)
                {
                    Vector3 request = origin - dir * back + side * lateral;
                    if (!TryStand(world, request, origin.y + .48f, origin.y - .48f, half, out var at)
                        || !SameBenchAlongChord(world, half, origin, at))
                        continue;
                    float length = SupportedAhead(world, half, at, dir);
                    float distance = FlatSqr(at - origin);
                    if (length + .02f < best || Mathf.Abs(length - best) <= .02f && distance >= nearest) continue;
                    best = length;
                    nearest = distance;
                    inboard = at;
                }
            return !float.IsPositiveInfinity(nearest);
        }

        static bool PickOtherTier(BattlePhysicsWorld world, Vector3 half, Vector3 origin, int sign, out Vector3 tier)
        {
            tier = default;
            var jumpSamples = new Vector3[StandardThrowRules.PreviewMaxSteps];
            var seen = new List<Vector3>();
            float lowest = world.WaterWorldY + half.y + Dry;
            foreach (float d in TierOffsets)
                for (int sector = 0; sector < 16; sector++)
                {
                    Vector3 dir = Quaternion.Euler(0f, 22.5f * sector, 0f) * Vector3.forward;
                    Vector3 point = origin + d * dir;
                    float top = sign < 0 ? origin.y - Band : origin.y + 5f;
                    float bottom = sign < 0 ? lowest : origin.y + Band;
                    if (!TryStand(world, point, top, bottom, half, out var at)
                        || seen.Exists(a => (a - at).sqrMagnitude < .16f))
                        continue;
                    seen.Add(at);
                    if (!JumpLands(world, half, origin, at, jumpSamples, out Vector3 arrive)
                        || sign * (arrive.y - origin.y) <= Band)
                        continue;
                    tier = arrive;
                    return true; // 按距离取首个有实际跳跃证据的层位，不按冲击结局挑赢家。
                }
            return false;
        }

        static Trial RecordInk(List<string> lines, BattlePhysicsWorld world, Vector3 half, Start start,
            string variant, string timing, string tag, Ending expected, int hp, Vector3 observedFeet,
            Vector3 measured, Vector3 input, float dt)
        {
            Trial r = Simulate(world, start, half, input, dt, measureEscape: true);
            Vector3 lift = Vector3.up * half.y;
            Vector3 feet = start.Center - lift;
            Vector3 final = r.Center - lift;
            Escape escape = r.Escape;
            Vector3 jump = r.EscapePoint;
            if (r.Settled && escape == Escape.NotApplicable)
                escape = FindEscape(world, half, r.Center, start.Center, out jump);
            float margin = Mathf.Min(Mathf.Min(final.x, world.WorldWidth - final.x),
                Mathf.Min(final.z, world.WorldDepth - final.z));
            lines.Add(string.Join("\t", tag, variant, timing, expected.ToString(), hp.ToString(), V(observedFeet),
                V(feet), F(feet.y - observedFeet.y), F(SupportedAhead(world, half, start.Center, start.Direction)),
                V(measured), V(input), r.End.ToString(), V(final), F(margin), F(r.Seconds),
                F(r.PeakY - half.y), Maybe(r.FirstGround - lift), Maybe(r.FirstLowerGround - lift),
                escape.ToString(), escape == Escape.ReturnToOriginBench || escape == Escape.OtherLegalLanding
                    ? V(jump - lift) : ""));
            return r;
        }

        static void RecordUnavailable(List<string> lines, string tag, string variant, Ending expected,
            int hp, Vector3 feet, Vector3 measured)
        {
            lines.Add(string.Join("\t", tag, variant, "", expected.ToString(), hp.ToString(), V(feet), "", "", "",
                V(measured), "", "NoVerifiedSite", "", "", "", "", "", "", "", ""));
        }
    }
}
