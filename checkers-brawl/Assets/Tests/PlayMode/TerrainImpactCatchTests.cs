using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using CheckersBrawl.ArtReview;
using CheckersBrawl.Battle;
using CheckersBrawl.Battle.Levels;
using CheckersBrawl.Battle.Terrain;
using CheckersBrawl.Combat;
using CheckersBrawl.Core;
using CheckersBrawl.Data;
using CheckersBrawl.Roguelike;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace CheckersBrawl.Tests
{
    /// <summary>实战地形的控变量抽样，不是自然对局出水率。运行时全程使用真实 Terrain 碰撞和棋子步进。</summary>
    public sealed partial class TerrainImpactCatchTests
    {
        const string OptIn = "PC3D_TERRAIN_IMPACTS";
        const int MaxTicks = 175;
        const int NoActorId = int.MaxValue;
        const float Band = .65f;
        const float Dry = .12f;
        const float Corridor = 12f;
        static readonly float[] InboardDistances = { 2f, 3f, 4f, 5f };
        static readonly float[] ExitDistances = { 2.6f, 4f, 6f, 8f, 10f, 11.8f };
        static readonly Vector3[] Directions = Enumerable.Range(0, 8)
            .Select(i => Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward).ToArray();
        static readonly (string Name, float Flat, float Up)[] Profiles =
        {
            ("current", 1f, 1f), ("half_flat_only", .5f, 1f), ("half_all", .5f, .5f)
        };
        static readonly WeaponId[] GameItems = { WeaponId.Cannonball, WeaponId.Dynamite };

        enum Opening { Interior, LipLowerAhead, LipPeerAhead, LipVoid }
        enum Ending { SameBench, SameHeightOtherBank, LowerCatch, HigherCatch, Water, OutOfBounds, Unsettled }
        enum Escape { NotApplicable, ReturnToOriginBench, OtherLegalLanding, NoEscapeFoundInStencil }

        readonly struct Start
        {
            public readonly Vector3 Center, Direction;
            public readonly Opening Context;
            public readonly float LipAt, LowerAheadAt;
            public readonly int MatchedLipCase;
            public Start(Vector3 center, Vector3 direction, Opening context, float lipAt, float lowerAheadAt,
                int matchedLipCase = 0)
            {
                Center = center;
                Direction = direction;
                Context = context;
                LipAt = lipAt;
                LowerAheadAt = lowerAheadAt;
                MatchedLipCase = matchedLipCase;
            }
        }

        readonly struct Trial
        {
            public readonly Ending End;
            public readonly Escape Escape;
            public readonly Vector3 Center, EscapePoint;
            public readonly float Seconds, PeakY;
            public readonly Vector3? FirstGround, FirstLowerGround;
            public Trial(Ending end, Escape escape, Vector3 center, Vector3 escapePoint, float seconds,
                float peakY, Vector3? firstGround, Vector3? firstLowerGround)
            {
                End = end;
                Escape = escape;
                Center = center;
                EscapePoint = escapePoint;
                Seconds = seconds;
                PeakY = peakY;
                FirstGround = firstGround;
                FirstLowerGround = firstLowerGround;
            }

            public bool TerminalLoss => End == Ending.Water || End == Ending.OutOfBounds;
            public bool Settled => !TerminalLoss && End != Ending.Unsettled;
        }

        [UnityTest] public IEnumerator L01_CloudWalk_ImpactAndCatches() => Probe(1);
        [UnityTest] public IEnumerator L05_Sunfall_ImpactAndCatches() => Probe(5);
        [UnityTest] public IEnumerator L06_PolarOrrery_ImpactAndCatches() => Probe(6);
        [UnityTest] public IEnumerator L07_Switchyard_ImpactAndCatches() => Probe(7);
        [UnityTest] public IEnumerator L08_InkPass_ImpactAndCatches() => Probe(8);
        [UnityTest] public IEnumerator L09_Flywheel_ImpactAndCatches() => Probe(9);
        [UnityTest] public IEnumerator L11_SandRift_ImpactAndCatches() => Probe(11);

        static IEnumerator Probe(int level)
        {
            if (Environment.GetEnvironmentVariable(OptIn) != "1")
                Assert.Ignore($"地形因果探针需显式设置 {OptIn}=1。");
            Assert.IsFalse(RoguelikeRunApi.HasPlayerRun || RoguelikeRunApi.BattleRequested, "请单独运行此探针：现有闯关不能冒充自由对局。");
            HeadlessFrustumNoise.Suppress();
            int previousOverride = ArtReviewCaptureOverride.LevelNumber;
            ArtReviewCaptureOverride.LevelNumber = 0;
            try
            {
                Assert.IsTrue(PendingLevel.SetPending(level), $"无法预约正式关 {level}。");
                // Awake 装配并生成真实碰撞；在 Start 前关掉双方输入，不使用测试平面或直接加载美术预览。
                void OnLoaded(Scene scene, LoadSceneMode mode)
                {
                    if (scene.name != SceneNames.Battle) return;
                    var b = Object.FindObjectOfType<BattleController>();
                    if (b == null || b.LevelNumber != level) return;
                    var red = b.GetTeam(0);
                    var blue = b.GetTeam(1);
                    if (red != null) red.AiControlled = false;
                    if (blue != null) blue.AiControlled = false;
                }

                SceneManager.sceneLoaded += OnLoaded;
                try { yield return SceneManager.LoadSceneAsync(SceneNames.Battle); }
                finally { SceneManager.sceneLoaded -= OnLoaded; }

                var battle = Object.FindObjectOfType<BattleController>();
                Assert.NotNull(battle);
                Assert.AreEqual(level, battle.LevelNumber);
                var pawn = battle.AllCrews.FirstOrDefault(c => c != null && c.Alive);
                Assert.NotNull(pawn, $"关卡 {level} 无真实开局棋子可取碰撞尺寸。");
                var live = battle.PhysicsWorld;
                Assert.That(live.TerrainCollision, Is.InstanceOf<SceneTerrainCollision>());
                Assert.Greater(live.WorldWidth, 0);
                Assert.Greater(live.WorldDepth, 0);
                Physics.SyncTransforms();
                // 复用原生 MeshCollider、水与出界尺寸；隔离别的棋子和物件，比较的是地形加冲击，不是架势。
                var world = new BattlePhysicsWorld();
                world.Configure(live.TerrainCollision, live.WaterWorldY, live.WorldWidth, live.WorldDepth);
                var watch = System.Diagnostics.Stopwatch.StartNew();
                RunStudy(level, world, pawn.WorldHalfExtents, pawn.ColliderCenterOffset,
                    battle.AllCrews.Select(c => c.PhysicsCenter), Time.fixedDeltaTime, watch);
            }
            finally
            {
                ArtReviewCaptureOverride.LevelNumber = previousOverride;
                PendingLevel.ClearPending();
            }
        }

        static void RunStudy(int level, BattlePhysicsWorld world, Vector3 half, Vector3 offset,
            IEnumerable<Vector3> birthCenters, float dt, System.Diagnostics.Stopwatch watch)
        {
            Assert.Greater(dt, 0);
            Assert.Greater(half.x * half.y * half.z, 0);
            var starts = SelectStarts(world, half, birthCenters);
            Assert.IsNotEmpty(starts, $"关卡 {level} 原生碰撞没有可站的抽样点，不能输出虚假统计。");

            var lines = new List<string>
            {
                "level\tcase\tcontext\tmatched_lip_case\tstart_center_xyz_m\tyaw_deg\tlip_m\tlower_ahead_m\titem\tprofile\tdelta_v_xyz_mps"
                + "\tend\tfinal_center_xyz_m\tfinal_delta_y_m\tsim_s\tpeak_rise_m\tfirst_ground_center_xyz_m"
                + "\tfirst_lower_ground_center_xyz_m\tescape\tescape_landing_center_xyz_m"
            };
            var counts = new Dictionary<(string profile, Ending end), int>();
            var pairs = new Dictionary<(string profile, Opening opening, string change), int>();
            int caseNum = 0, controls = 0;
            foreach (Start start in starts)
            {
                caseNum++;
                Start point = start;
                var still = Simulate(world, point, half, Vector3.zero, dt, measureEscape: false);
                Assert.AreEqual(Ending.SameBench, still.End, $"L{level}, {V(point.Center)} 零冲击未站住。");
                Assert.Less(Vector3.Distance(point.Center, still.Center), .08f);
                controls++;
                foreach (WeaponId item in GameItems)
                {
                    Vector3 input = GameImpulse(item, point.Center - offset, point.Direction);
                    Trial reference = default;
                    foreach (var profile in Profiles)
                    {
                        Vector3 v = new Vector3(input.x * profile.Flat, input.y * profile.Up, input.z * profile.Flat);
                        Trial trial = Simulate(world, point, half, v, dt, measureEscape: true);
                        if (profile.Flat == 1f) reference = trial;
                        else Add(pairs, (profile.Name, point.Context, Compare(reference, trial)));
                        Add(counts, (profile.Name, trial.End));
                        lines.Add(Row(level, caseNum, point, item, profile.Name, v, trial));
                    }
                }
            }

            string directory = Path.Combine(Path.GetTempPath(), "pc3d-terrain-impact-catches");
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, $"L{level:00}-{DateTime.UtcNow:yyyyMMdd-HHmmss-fff}.tsv");
            File.WriteAllLines(path, lines);
            string opening = string.Join(", ", ((Opening[])Enum.GetValues(typeof(Opening)))
                .Select(o => $"{o}={starts.Count(s => s.Context == o)}"));
            string endings = string.Join("; ", counts.Select(k => $"{k.Key.profile}:{k.Key.end}={k.Value}"));
            string differences = string.Join("; ", pairs.Select(k =>
                $"{k.Key.profile}:{k.Key.opening}:{k.Key.change}={k.Value}"));
            Debug.Log($"[TerrainImpact] L{level:00} native initial state; dt={F(dt)};"
                + $" water={F(world.WaterWorldY)}m arena={F(world.WorldWidth)}x{F(world.WorldDepth)}m"
                + $" bodyHalf={V(half)}; idleControls={controls}; trials={lines.Count - 1}; {watch.Elapsed.TotalSeconds:F2}s;"
                + $" starts [{opening}]; TSV {path}\n  end [{endings}]\n  paired [{differences}]");
        }

        static List<Start> SelectStarts(BattlePhysicsWorld world, Vector3 half, IEnumerable<Vector3> births)
        {
            // 在固定网格和真实出生点普查；不依据试验结果挑点。各类选两个不同高度且不同地点的代表。
            var ground = new List<Vector3>();
            foreach (Vector3 b in births)
                if (TryStand(world, b, b.y + 1.5f, b.y - 1.5f, half, out var stand))
                    ground.Add(stand);
            float step = Mathf.Clamp(Mathf.Max(world.WorldWidth, world.WorldDepth) / 26f, 1.65f, 3f);
            float from = world.TerrainCollision.MaxHeight + half.y + 2f;
            for (float z = step * .4f; z < world.WorldDepth; z += step)
                for (float x = step * .65f; x < world.WorldWidth; x += step)
                    if (TryStand(world, new Vector3(x, 0f, z), from, world.WaterWorldY, half, out var stand))
                        ground.Add(stand);

            var candidates = new List<Start>();
            foreach (Vector3 p in ground)
                foreach (Vector3 dir in Directions)
                    if (ClassifyStart(world, half, p, dir, out Start s))
                        candidates.Add(s);

            var selected = new List<Start>();
            Vector3 mapCenter = new Vector3(world.WorldWidth * .5f, 0f, world.WorldDepth * .5f);
            foreach (Opening opening in (Opening[])Enum.GetValues(typeof(Opening)))
            {
                var group = candidates.Where(s => s.Context == opening).ToList();
                if (group.Count == 0) continue; // 零是地形/布点信息，不用别类的例子填空。
                // 同一高度片优先靠近场内而非地图装饰边缘；成对的离台方向在同处固定。
                Start high = group.OrderByDescending(s => s.Center.y).ThenBy(s => FlatSqr(s.Center - mapCenter)).First();
                selected.Add(high);
                var distinct = group.Where(s => FlatSqr(s.Center - high.Center) >= 9f).ToList();
                if (distinct.Count != 0)
                    selected.Add(distinct.OrderBy(s => s.Center.y).ThenBy(s => FlatSqr(s.Center - mapCenter)).First());
            }
            int baseCount = selected.Count;
            for (int i = 0; i < baseCount; i++)
            {
                Start lip = selected[i];
                if (lip.Context == Opening.Interior) continue;
                // 同一台后退几步，再沿同一方向受同样冲击；将水/台结果差异对照到距沿而非另取地图。
                foreach (float d in InboardDistances)
                {
                    if (!TryStand(world, lip.Center - lip.Direction * d,
                            lip.Center.y + Band, lip.Center.y - Band, half, out var inside)
                        || !SameBenchAlongChord(world, half, lip.Center, inside)
                        || !ClassifyStart(world, half, inside, lip.Direction, out var check)
                        || check.Context != Opening.Interior)
                        continue;
                    selected.Add(new Start(inside, lip.Direction, Opening.Interior, -1f, -1f, i + 1));
                    break;
                }
            }
            return selected;
        }

        static bool ClassifyStart(BattlePhysicsWorld world, Vector3 half, Vector3 p, Vector3 dir, out Start start)
        {
            float lipAt = -1f;
            for (float d = .8f; d <= 3.21f; d += .8f)
                if (!TryStand(world, p + dir * d, p.y + Band, p.y - Band, half, out _))
                {
                    lipAt = d;
                    break;
                }
            if (lipAt < 0f)
            {
                start = new Start(p, dir, Opening.Interior, -1f, -1f);
                return true;
            }
            // 只采离沿近的方向。只在沿前已失去原层时，比较同层隔岸或更低的可站落点。
            start = default;
            if (lipAt > 1.61f) return false;
            float lower = -1f;
            bool peer = false;
            float lowest = world.WaterWorldY + half.y + Dry;
            for (float d = lipAt; d <= Corridor; d += .8f)
            {
                Vector3 point = p + dir * d;
                if (TryStand(world, point, p.y - Band, lowest, half, out _))
                {
                    lower = d;
                    break;
                }
                if (d > lipAt + .79f && TryStand(world, point, p.y + Band, p.y - Band, half, out _))
                    peer = true;
            }
            start = new Start(p, dir, lower >= 0 ? Opening.LipLowerAhead : peer ? Opening.LipPeerAhead : Opening.LipVoid,
                lipAt, lower);
            return true;
        }

        static bool TryStand(BattlePhysicsWorld world, Vector3 xz, float fromCenterY, float limitCenterY,
            Vector3 half, out Vector3 center)
        {
            center = default;
            if (fromCenterY <= limitCenterY || xz.x < 0 || xz.x > world.WorldWidth
                || xz.z < 0 || xz.z > world.WorldDepth) return false;
            var start = new Vector3(xz.x, fromCenterY, xz.z);
            var end = new Vector3(xz.x, limitCenterY, xz.z);
            var terrain = world.TerrainCollision;
            if (!terrain.BoxCast(start, end, half, out BallisticHit floor) || floor.Kind != BallisticHitKind.Floor
                || floor.Normal.y < .75f || floor.Point.y - half.y <= world.WaterWorldY + Dry)
                return false;
            // 中心也要踩在该面，不把盒子仅角尖擦到岩壁算作一块可用站位。
            if (!terrain.Raycast(start, Vector3.down, fromCenterY - floor.Point.y + half.y + .4f, out var underCenter)
                || underCenter.Kind != BallisticHitKind.Floor
                || Mathf.Abs(underCenter.Point.y - (floor.Point.y - half.y)) > .24f)
                return false;
            center = floor.Point + Vector3.up * .002f;
            return CrewPhysicsRules.HasGroundSupport(world, center, half, NoActorId);
        }

        static Vector3 GameImpulse(WeaponId item, Vector3 pawnRoot, Vector3 direction)
        {
            var stats = WeaponCatalog.Get(item);
            // 同高度、半径一半的规范化命中，不猜自然对局中各种距离或落地爆心高度的分布。
            float d = LevelGeometry.PixelsToUnits(ExplosionResolver.Radius(stats.ExplosionSize)) * .5f;
            Vector3 center = pawnRoot - direction * d;
            Vector2 targetPx = LevelGeometry.ArenaToPixel(pawnRoot);
            Vector2 centerPx = LevelGeometry.ArenaToPixel(center);
            float height = LevelGeometry.UnitsToPixels(pawnRoot.y);
            var hit = ExplosionResolver.Resolve(stats.ExplosionSize, stats.ExplosionMaxDamage, centerPx.x,
                centerPx.y, height, new[] { new ExplosionTarget(targetPx.x, targetPx.y, height, true) }).Hits.Single();
            var delta = LevelGeometry.FlashVelocityDeltaToArena(hit.DeltaVx, hit.DeltaVy);
            delta.y = hit.DeltaVUp * LevelGeometry.FlashSpeedScale;
            return delta;
        }

        static Trial Simulate(BattlePhysicsWorld world, Start start, Vector3 half, Vector3 v, float dt, bool measureEscape)
        {
            Vector3 p = start.Center;
            float peak = p.y;
            Vector3? firstGround = null, firstLower = null;
            int settled = 0;
            for (int tick = 1; tick <= MaxTicks; tick++)
            {
                CrewPhysicsRules.SimulateStep(world, ref p, ref v, half, dt, NoActorId,
                    out bool grounded, out bool water, out bool outside);
                peak = Mathf.Max(peak, p.y);
                if (water || outside)
                    return new Trial(water ? Ending.Water : Ending.OutOfBounds, Escape.NotApplicable,
                        p, default, tick * dt, peak, firstGround, firstLower);

                if (grounded)
                {
                    if (!firstGround.HasValue) firstGround = p;
                    if (!firstLower.HasValue && p.y < start.Center.y - Band) firstLower = p;
                }
                settled = grounded && v.sqrMagnitude <= .0025f ? settled + 1 : 0;
                if (settled < 3) continue;

                Ending ending = p.y < start.Center.y - Band ? Ending.LowerCatch :
                    p.y > start.Center.y + Band ? Ending.HigherCatch :
                    SameBenchAlongChord(world, half, start.Center, p) ? Ending.SameBench : Ending.SameHeightOtherBank;
                Vector3 returnPoint = default;
                Escape escape = measureEscape && ending != Ending.SameBench
                    ? FindEscape(world, half, p, start.Center, out returnPoint) : Escape.NotApplicable;
                return new Trial(ending, escape, p, returnPoint, tick * dt, peak, firstGround, firstLower);
            }
            return new Trial(Ending.Unsettled, Escape.NotApplicable, p, default, MaxTicks * dt, peak, firstGround, firstLower);
        }

        static bool SameBenchAlongChord(BattlePhysicsWorld world, Vector3 half, Vector3 a, Vector3 b)
        {
            // 这里的“原台”是实测高度连续的直连面；MeshCollider 可把整张地图合一，不能用实例 id 代替。
            int segments = Mathf.Max(1, Mathf.CeilToInt(Mathf.Sqrt(FlatSqr(b - a)) / .48f));
            for (int i = 1; i < segments; i++)
            {
                Vector3 p = Vector3.Lerp(a, b, i / (float)segments);
                if (!TryStand(world, p, p.y + Band, p.y - Band, half, out _)) return false;
            }
            return true;
        }

        static Escape FindEscape(BattlePhysicsWorld world, Vector3 half, Vector3 from, Vector3 origin, out Vector3 point)
        {
            var path = new Vector3[StandardThrowRules.PreviewMaxSteps];
            if (JumpLands(world, half, from, origin, path, out point)
                && SameBenchAlongChord(world, half, origin, point))
                return Escape.ReturnToOriginBench;

            Vector3? alternative = null;
            float heading = Mathf.Atan2(origin.x - from.x, origin.z - from.z) * Mathf.Rad2Deg;
            float min = world.WaterWorldY + half.y + Dry;
            for (int sector = 0; sector < 16; sector++)
            {
                Vector3 dir = Quaternion.Euler(0f, heading + sector * 22.5f, 0f) * Vector3.forward;
                foreach (float d in ExitDistances)
                {
                    Vector3 xz = from + dir * d;
                    // 从当前落脚层之上取各高度带，不只取整列最高屋顶。
                    foreach (float height in new[] { from.y + 3.2f, from.y + .5f, from.y - Band })
                    {
                        if (!TryStand(world, xz, height, min, half, out var target)
                            || !JumpLands(world, half, from, target, path, out var reached))
                            continue;
                        if (Mathf.Abs(reached.y - origin.y) <= Band &&
                            SameBenchAlongChord(world, half, origin, reached))
                        {
                            point = reached;
                            return Escape.ReturnToOriginBench;
                        }
                        if (!alternative.HasValue) alternative = reached;
                    }
                }
            }
            point = alternative ?? default;
            return alternative.HasValue ? Escape.OtherLegalLanding : Escape.NoEscapeFoundInStencil;
        }

        static bool JumpLands(BattlePhysicsWorld world, Vector3 half, Vector3 from, Vector3 target,
            Vector3[] path, out Vector3 reached)
        {
            reached = default;
            JumpRules.ClampTarget(from, target, out bool clamped);
            if (clamped || FlatSqr(target - from) < 2.25f) return false;
            var v = JumpRules.LaunchVelocity(from, target);
            if (!JumpRules.PredictLanding(world, from, v, half, NoActorId, path, out _, out var land, out _, out _)
                || land.Kind != BallisticHitKind.Floor || FlatSqr(land.Point - target) > 1f
                || Mathf.Abs(land.Point.y - target.y) > Band
                || FlatSqr(land.Point - from) < 2.25f
                || !CrewPhysicsRules.HasGroundSupport(world, land.Point, half, NoActorId))
                return false;
            reached = land.Point;
            return true;
        }

        static string Compare(Trial reference, Trial trial)
        {
            if (reference.TerminalLoss && trial.Settled) return "loss_to_dry";
            if (reference.Settled && trial.TerminalLoss) return "dry_to_loss";
            if (reference.TerminalLoss && trial.TerminalLoss) return "still_loss";
            if (reference.Settled && trial.Settled) return "still_dry";
            return "unresolved";
        }

        static void Add<T>(Dictionary<T, int> counts, T key)
        {
            counts.TryGetValue(key, out int n);
            counts[key] = n + 1;
        }

        static float FlatSqr(Vector3 v) => v.x * v.x + v.z * v.z;
        static string F(float v) => v.ToString("0.000", CultureInfo.InvariantCulture);
        static string V(Vector3 v) => $"{F(v.x)},{F(v.y)},{F(v.z)}";
        static string Maybe(Vector3? v) => v.HasValue ? V(v.Value) : "";
        static string Row(int level, int id, Start start, WeaponId item, string profile, Vector3 v, Trial r) =>
            string.Join("\t", level.ToString(CultureInfo.InvariantCulture), id.ToString(CultureInfo.InvariantCulture),
                start.Context.ToString(), start.MatchedLipCase == 0 ? "" : start.MatchedLipCase.ToString(CultureInfo.InvariantCulture),
                V(start.Center), F(Mathf.Atan2(start.Direction.x, start.Direction.z) * Mathf.Rad2Deg),
                start.LipAt < 0 ? "" : F(start.LipAt), start.LowerAheadAt < 0 ? "" : F(start.LowerAheadAt),
                item.ToString(), profile, V(v), r.End.ToString(), V(r.Center), F(r.Center.y - start.Center.y),
                F(r.Seconds), F(r.PeakY - start.Center.y), Maybe(r.FirstGround), Maybe(r.FirstLowerGround),
                r.Escape.ToString(), r.Escape == Escape.ReturnToOriginBench || r.Escape == Escape.OtherLegalLanding
                    ? V(r.EscapePoint) : "");
    }
}
