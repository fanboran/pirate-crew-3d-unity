using System;
using System.Collections.Generic;
using System.IO;
using CheckersBrawl.Battle;
using CheckersBrawl.Battle.Terrain;
using CheckersBrawl.Data.Levels;
using NUnit.Framework;
using UnityEngine;

namespace CheckersBrawl.Tests.Battle
{
    public sealed class SupplyLandingRulesTests
    {
        static readonly Vector3 Half = new Vector3(0.27f, 0.5f, 0.27f);

        static SupplyLandingRules.Actor Actor(int id, int team, float x, float z = 12f, float y = 0f) =>
            new SupplyLandingRules.Actor(id, team, new Vector3(x, y + Half.y + 0.002f, z), Half);

        static BattlePhysicsWorld World(ITerrainCollision terrain, params SupplyLandingRules.Actor[] actors)
        {
            var world = new BattlePhysicsWorld();
            world.Configure(terrain, -0.4f, 52f, 32f);
            AddObstacles(world, actors);
            return world;
        }

        static void AddObstacles(BattlePhysicsWorld world, IReadOnlyList<SupplyLandingRules.Actor> actors)
        {
            for (int i = 0; i < actors.Count; i++)
            {
                var a = actors[i];
                world.AddObstacle(new PhysicsObstacle(a.CrewId, a.Center - a.HalfExtents,
                    a.Center + a.HalfExtents, true));
            }
        }

        [Test]
        public void SameSnapshotAndSeedAreDeterministicAndFloorIsFairToBothSides()
        {
            var r = Actor(1, 0, 7f);
            var b = Actor(2, 1, 23f);
            var actors = new[] { r, b };
            var world = World(new FlatPlaneTerrain(0f), actors);
            Assert.That(SupplyLandingRules.TryFind(world, actors, 71, null, out var floor, out var red, out var blue), Is.True);
            Assert.That(SupplyLandingRules.TryFind(world, actors, 71, null, out var again, out _, out _), Is.True);
            Assert.That(floor, Is.EqualTo(again));
            Assert.That(floor.y, Is.EqualTo(0f));
            Assert.That(floor.x, Is.InRange(13.5f, 16.5f));

            AssertProof(world, r, floor, red);
            AssertProof(world, b, floor, blue);
        }

        [Test]
        public void ChangesSeedWithoutReturningOccupiedPositionsOrDroppingAtAUnitsFeet()
        {
            var actors = new[] { Actor(1, 0, 7f), Actor(2, 1, 23f), Actor(3, 0, 15f, 12f) };
            var world = World(new FlatPlaneTerrain(0f), actors);
            Assert.That(SupplyLandingRules.TryFind(world, actors, 10, null, out var first, out _, out _), Is.True);
            Assert.That(Planar(first, actors[2].Center), Is.GreaterThanOrEqualTo(2.65f));
            Assert.That(SupplyLandingRules.TryFind(world, actors, 11, new[] { first }, out var another, out _, out _), Is.True);
            Assert.That(Planar(first, another), Is.GreaterThanOrEqualTo(2.2f));
            foreach (var a in actors)
                Assert.That(Planar(another, a.Center), Is.GreaterThanOrEqualTo(2.65f));
        }

        [Test]
        public void CanLandOnAnUnoccupiedMiddlePlatformAcrossWater()
        {
            var r = Actor(1, 0, 7f);
            var b = Actor(2, 1, 23f);
            var actors = new[] { r, b };
            var world = World(new BandedFloor(new Vector2(5f, 8f), new Vector2(13f, 17f), new Vector2(22f, 25f)), actors);

            Assert.That(SupplyLandingRules.TryFind(world, actors, 41, null, out var floor, out var red, out var blue), Is.True);
            Assert.That(floor.x, Is.InRange(13.62f, 16.38f));
            AssertProof(world, r, floor, red);
            AssertProof(world, b, floor, blue);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void RejectsWaterOrAThinRidgeRatherThanOfferAFalseContest(bool ridge)
        {
            var actors = new[] { Actor(1, 0, 7f), Actor(2, 1, 23f) };
            var bands = new List<Vector2> { new Vector2(5f, 9f), new Vector2(21f, 25f) };
            if (ridge) bands.Add(new Vector2(14.7f, 15.3f));
            var world = World(new BandedFloor(bands.ToArray()), actors);
            Assert.That(SupplyLandingRules.TryFind(world, actors, 41, null, out _, out _, out _), Is.False);
        }

        [Test]
        public void DoesNotAcceptALandingBehindATallWallOrABoxOverlap()
        {
            var r = Actor(1, 0, 7f);
            var b = Actor(2, 1, 23f);
            var actors = new[] { r, b };
            var world = World(new BandedFloor(new Vector2(5f, 8f), new Vector2(13f, 17f), new Vector2(22f, 25f)), actors);
            Vector3 floor = new Vector3(15f, 0f, 12f);
            Assert.That(SupplyLandingRules.TryPlanJump(world, r, floor, out _), Is.True);
            world.AddObstacle(new PhysicsObstacle(-1, new Vector3(10f, -0.3f, 0f), new Vector3(10.5f, 9f, 32f), false));
            Assert.That(SupplyLandingRules.TryPlanJump(world, r, floor, out _), Is.False);
            Assert.That(SupplyLandingRules.TryFind(world, actors, 41, null, out _, out _, out _), Is.False);

            var boxed = World(new BandedFloor(new Vector2(5f, 8f), new Vector2(13f, 17f), new Vector2(22f, 25f)), actors);
            boxed.AddObstacle(new PhysicsObstacle(-2, new Vector3(12.9f, 0f, 0f), new Vector3(17.1f, 1.8f, 32f), false));
            Assert.That(SupplyLandingRules.TryFind(boxed, actors, 41, null, out _, out _, out _), Is.False);
        }

        [Test]
        public void RequiresLivingSupportedOpponentsWithinTheTwoJumpEnvelopes()
        {
            var r = Actor(1, 0, 7f);
            var far = Actor(2, 1, 36f);
            var airborne = Actor(2, 1, 23f, y: 2f);
            var world = World(new FlatPlaneTerrain(0f));
            Assert.That(SupplyLandingRules.TryFind(world, new[] { r }, 0, null, out _, out _, out _), Is.False);
            Assert.That(SupplyLandingRules.TryFind(world, new[] { r, far }, 0, null, out _, out _, out _), Is.False);
            Assert.That(SupplyLandingRules.TryFind(world, new[] { r, airborne }, 0, null, out _, out _, out _), Is.False);
        }

        // These are plan/data proxies, not native mesh acceptance. The test runs the real solver with the
        // authored polygon tops/holes and carries a swept-volume proxy instead of assuming every rectangle is land.
        [TestCase("cloud_walk")]
        [TestCase("flywheel")]
        [TestCase("ink_pass")]
        [TestCase("polar_orrery")]
        [TestCase("sand_rift")]
        [TestCase("sunfall")]
        [TestCase("switchyard")]
        [Category("SupplyPreview")]
        public void ReportAuthoredOpeningCandidatesForNativeProbe(string scene)
        {
            string project = Environment.GetEnvironmentVariable("SUPPLY_TEST_PROJECT");
            if (string.IsNullOrEmpty(project))
                project = FindProject(TestContext.CurrentContext.TestDirectory)
                    ?? FindProject(Directory.GetCurrentDirectory());
            Assert.That(project, Is.Not.Null.And.Not.Empty, "set SUPPLY_TEST_PROJECT for offline runs");
            string json = Path.Combine(project, "Assets", "Data", "Levels", "_golden", scene + ".json");
            var level = LevelAssetJson.ReadLevel(File.ReadAllText(json));
            Assert.That(level, Is.Not.Null);
            var plan = LevelGeometry.BuildBattlePlan(level.ToLevelData());
            var terrain = new AuthoredTopProxy(level.terrain.islands);
            var world = new BattlePhysicsWorld();
            world.Configure(terrain, level.waterWorldY, plan.WorldWidth, plan.WorldDepth);

            // Visual crew prefab capsule as at the benchmark baseline. Live result uses instantiated world extents.
            Vector3 half = new Vector3(0.3f, 1.01605f, 0.3f);
            Vector3 centerOffset = new Vector3(0f, 0.76605f, 0f);
            var bodies = new List<CrewSpawnRules.Body>();
            foreach (var entry in plan.Entries)
                bodies.Add(new CrewSpawnRules.Body(entry.WorldPosition, centerOffset, half));

            Assert.That(CrewSpawnRules.TryPlan(world, bodies, out Vector3[] roots, out int failed), Is.True,
                scene + " authored proxy spawn " + failed);

            var actors = new List<SupplyLandingRules.Actor>();
            for (int i = 0; i < roots.Length; i++)
                actors.Add(new SupplyLandingRules.Actor(i, plan.Entries[i].TeamIndex, roots[i] + centerOffset, half));
            AddObstacles(world, actors);

            bool saw = false;
            foreach (int seed in new[] { 17, 41, 71 })
            {
                if (!SupplyLandingRules.TryFind(world, actors, seed, null, out var floor, out var red, out var blue))
                {
                    TestContext.WriteLine($"{scene} seed={seed}: no one-jump contest on authored proxy");
                    continue;
                }

                saw = true;
                TestContext.WriteLine($"{scene} seed={seed} floor=({floor.x:F3},{floor.y:F3},{floor.z:F3}) " +
                    $"red={red.CrewId} {red.Seconds:F2}s velocity={red.Velocity} " +
                    $"blue={blue.CrewId} {blue.Seconds:F2}s velocity={blue.Velocity}");
                AssertProof(world, actors[red.CrewId], floor, red);
                AssertProof(world, actors[blue.CrewId], floor, blue);
            }

            Assert.That(saw, Is.True, "all seeds failed to find a contest in authored-top proxy for " + scene);
        }

        static string FindProject(string directory)
        {
            while (!string.IsNullOrEmpty(directory))
            {
                if (Directory.Exists(Path.Combine(directory, "Assets", "Data", "Levels", "_golden")))
                    return directory;
                directory = Path.GetDirectoryName(directory);
            }
            return null;
        }
        sealed class AuthoredTopProxy : ITerrainCollision
        {
            readonly List<TerrainIsland> _islands;
            public AuthoredTopProxy(List<TerrainIsland> islands)
            {
                _islands = islands;
                foreach (var island in islands) MaxHeight = Mathf.Max(MaxHeight, island.topY);
            }

            public float MaxHeight { get; }

            static bool InRing(IReadOnlyList<float> ring, float x, float z)
            {
                if (ring == null || ring.Count < 6) return false;
                bool inside = false;
                for (int i = 0, j = ring.Count - 2; i < ring.Count; j = i, i += 2)
                {
                    float si = ring[i + 1], sj = ring[j + 1];
                    if ((si > z) != (sj > z) && x < (ring[j] - ring[i]) * (z - si) / (sj - si) + ring[i])
                        inside = !inside;
                }
                return inside;
            }

            static bool HeightAt(TerrainIsland island, float x, float z, out float y)
            {
                y = island.topY;
                if (!InRing(island.outline, x, z) || InRing(island.holes, x, z)) return false;
                if (!island.HasHeights) return true;

                int px = Mathf.FloorToInt(x / LevelAssetSchema.RasterCellSize) - island.heightCol0;
                int pz = Mathf.FloorToInt(z / LevelAssetSchema.RasterCellSize) - island.heightRow0;
                if (px < 0 || pz < 0 || px >= island.heightCols || pz >= island.heightRows) return false;
                y = island.heights[pz * island.heightCols + px];
                return y > 0f;
            }

            public bool SampleTopY(float x, float z, float fromY, out float y)
            {
                y = float.NegativeInfinity;
                foreach (var island in _islands)
                    if (HeightAt(island, x, z, out float height) && height <= fromY + 0.0001f && height > y)
                        y = height;
                return !float.IsNegativeInfinity(y);
            }

            public bool Raycast(Vector3 from, Vector3 direction, float length, out BallisticHit hit)
            {
                hit = BallisticHit.None;
                if (direction.y >= 0f ||
                    !SampleTopY(from.x, from.z, from.y, out float h) || from.y - h > length)
                    return false;
                var point = new Vector3(from.x, h, from.z);
                hit = new BallisticHit(BallisticHitKind.Floor, (from.y - h) / length, point, point, Vector3.up);
                return true;
            }

            public bool BoxCast(Vector3 from, Vector3 to, Vector3 half, out BallisticHit hit)
            {
                hit = BallisticHit.None;
                if (to.y > from.y) return false;
                // Sample actual box footprint at the collision time, not just the end position.
                float top = float.NegativeInfinity;
                float startFoot = from.y - half.y;
                float endFoot = to.y - half.y;
                for (int x = -1; x <= 1; x++)
                for (int z = -1; z <= 1; z++)
                {
                    foreach (var island in _islands)
                    {
                        var a = new Vector3(from.x + x * half.x, from.y, from.z + z * half.z);
                        float h = island.topY;
                        if (island.HasHeights &&
                            !HeightAt(island, to.x + x * half.x, to.z + z * half.z, out h))
                            continue;
                        if (h <= top || h > startFoot + 0.0001f || h < endFoot)
                            continue;
                        float t = (startFoot - h) / Mathf.Max(0.00001f, startFoot - endFoot);
                        Vector3 hitAt = a + (to - from) * t;
                        if (HeightAt(island, hitAt.x, hitAt.z, out float exact) &&
                            Mathf.Abs(h - exact) < 0.001f)
                            top = h;
                    }
                }

                if (float.IsNegativeInfinity(top)) return false;
                float fraction = Mathf.Clamp01((startFoot - top) / Mathf.Max(0.00001f, startFoot - endFoot));
                Vector3 center = from + (to - from) * fraction;
                hit = new BallisticHit(BallisticHitKind.Floor, fraction, center,
                    new Vector3(center.x, top, center.z), Vector3.up);
                return true;
            }
        }

        static void AssertProof(BattlePhysicsWorld world, SupplyLandingRules.Actor actor,
            Vector3 floor, SupplyLandingRules.Jump jump)
        {
            Assert.That(jump.CrewId, Is.EqualTo(actor.CrewId));
            Assert.That(jump.Seconds, Is.GreaterThan(0f));
            var actualInput = PointAimRules.SelectJump(world, actor.Center, floor, actor.HalfExtents,
                actor.CrewId, new Vector3[48]);
            Assert.That(jump.Velocity, Is.EqualTo(actualInput));
            Assert.That(JumpRules.PredictLanding(world, actor.Center, jump.Velocity, actor.HalfExtents,
                actor.CrewId, new Vector3[48], out _, out var hit, out _, out bool blocked), Is.True);
            Assert.That(hit.Kind, Is.EqualTo(BallisticHitKind.Floor));
            Assert.That(blocked, Is.False);
            Assert.That(Planar(jump.LandingFloor, floor), Is.LessThanOrEqualTo(SupplyLandingRules.MaxLandingError));
        }

        static float Planar(Vector3 a, Vector3 b)
        {
            float x = a.x - b.x, z = a.z - b.z;
            return Mathf.Sqrt(x * x + z * z);
        }

        sealed class BandedFloor : ITerrainCollision
        {
            readonly FlatPlaneTerrain _flat = new FlatPlaneTerrain(0f);
            readonly Vector2[] _bands;
            public BandedFloor(params Vector2[] bands) => _bands = bands;
            public float MaxHeight => 0f;

            bool OnBand(float x)
            {
                foreach (Vector2 r in _bands)
                    if (x >= r.x && x <= r.y) return true;
                return false;
            }

            public bool SampleTopY(float x, float z, float fromY, out float y) =>
                _flat.SampleTopY(x, z, fromY, out y) && OnBand(x);
            public bool Raycast(Vector3 origin, Vector3 direction, float length, out BallisticHit hit) =>
                _flat.Raycast(origin, direction, length, out hit) && OnBand(hit.Point.x);
            public bool BoxCast(Vector3 from, Vector3 to, Vector3 half, out BallisticHit hit) =>
                _flat.BoxCast(from, to, half, out hit) && OnBand(hit.Point.x);
        }
    }
}
