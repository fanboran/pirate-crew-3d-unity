using System.Collections.Generic;
using System.Linq;
using CheckersBrawl.Battle;
using CheckersBrawl.Combat;
using CheckersBrawl.Data;
using CheckersBrawl.Rendering.Pixelart;
using CheckersBrawl.Roguelike;
using UnityEngine;
using UnityEngine.EventSystems;

namespace CheckersBrawl.Tests
{
    public sealed partial class NaturalRoguelikeChapterTests
    {
        // Red player model: compare visible footing, plausible impacts, and the consequences of knockback.
        // Never set another actor's position, velocity, health, choice, dice, or result.
        sealed class TacticalPlayerPolicy
        {
            const float FinishValue = 86f;
            static readonly float[] LaunchOffsets = { 0f, .60f, 1.30f, 2.24f, 3.10f };
            static readonly float[] JumpRadii = { 3.5f, 7.2f, 10.8f };
            static readonly Vector3[] Compass = Enumerable.Range(0, 8)
                .Select(i => Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward).ToArray();
            // Same 24 terrain points as normal movement: stagger the outside ring so
            // a useful bank between two spokes isn't systematically missed.
            static readonly float[] GuardRings = { .30f, .71f, .78f };
            static readonly Quaternion GuardStagger = Quaternion.Euler(0f, 45f / 4f, 0f);
            readonly Vector3[] _flight = new Vector3[StandardThrowRules.PreviewMaxSteps + 2];
            readonly Vector3[] _jumps = new Vector3[DollMoveRules.MaxSteps + 4];
            readonly HashSet<WeaponId> _weapons = new HashSet<WeaponId>();
            readonly List<CrewBase> _foes = new List<CrewBase>(8);
            readonly List<CrewBase> _allies = new List<CrewBase>(8);
            IReadOnlyList<CrewBase> _redSlots;
            readonly List<CrewBase> _all = new List<CrewBase>(16);
            readonly List<ExplosionTarget> _blastTargets = new List<ExplosionTarget>(16);
            readonly HashSet<int> _crowned;
            readonly CrewBase _guard;
            readonly bool _guardOpening, _shotFirst, _rearSupport, _armorBoots, _readContour;
            BattlePhysicsWorld _world;
            Camera _camera;
            readonly HashSet<(int Crew, WeaponId Weapon, bool Jump)> _triedOperations =
                new HashSet<(int, WeaponId, bool)>();
            readonly List<RaycastResult> _uiHits = new List<RaycastResult>(12);
            PointerEventData _uiPointer;
            int _choiceTurn = -1;
            int _cameraAttempts;
            bool _surveying;
            public float VisibleAttackScore { get; private set; }
            public float ChosenScore { get; private set; }
            public bool GuardFollowupDeclined { get; private set; }
            public bool TakeCameraRecovery() => _cameraAttempts++ < 2;
            public int TriedOperations => _triedOperations.Count;

            public void Decline(Command cmd) => _triedOperations.Add((cmd.Crew.CrewId, cmd.Weapon, cmd.Jump));
            public void Accepted() => _triedOperations.Clear();
            bool CanTry(CrewBase unit, WeaponId weapon, bool jump = false) =>
                !_triedOperations.Contains((unit.CrewId, weapon, jump));

            public TacticalPlayerPolicy(CrewBase[] crowns, CrewBase guard, bool guardOpening = false,
                bool shotFirst = false, bool rearSupport = false, bool armorBoots = false, bool readContour = false)
            {
                _crowned = new HashSet<int>(crowns.Where(c => c != null).Select(c => c.CrewId));
                _guard = guard;
                _guardOpening = guardOpening;
                _shotFirst = shotFirst;
                _rearSupport = rearSupport;
                _armorBoots = armorBoots;
                _readContour = readContour;
            }

            public bool TryChoose(BattleController battle, out Command chosen, Command? opened = null, bool survey = false)
            {
                chosen = default;
                VisibleAttackScore = ChosenScore = 0f;
                GuardFollowupDeclined = false;
                _surveying = survey || _shotFirst;
                _world = battle.PhysicsWorld;
                _camera = Camera.main;
                if (_camera == null || _world?.TerrainCollision == null) return false;
                var team = battle.GetTeam(0);
                if (_choiceTurn != team.TotalTurnsTaken)
                {
                    _choiceTurn = team.TotalTurnsTaken;
                    _cameraAttempts = 0;
                    _triedOperations.Clear();
                }
                _redSlots = team.Characters;
                var acting = team.SelectedCharacter;
                bool locked = acting != null && !TurnRules.CanSwitchSelection(acting.CurrentAction);
                _foes.Clear();
                _allies.Clear();
                _all.Clear();
                _blastTargets.Clear();
                foreach (var unit in battle.AllCrews)
                {
                    if (unit == null || !unit.Alive) continue;
                    (unit.TeamIndex == 0 ? _allies : _foes).Add(unit);
                    _all.Add(unit);
                    var p = unit.transform.position;
                    var px = LevelGeometry.ArenaToPixel(p);
                    _blastTargets.Add(new ExplosionTarget(px.x, px.y, LevelGeometry.UnitsToPixels(p.y), true));
                }
                if (_foes.Count == 0) return false;

                if (_guardOpening && !survey && !locked && team.TotalTurnsTaken == 1 &&
                    battle.Objective.GuardFirst && _guard != null && _guard.Alive && _guard.IsGrounded &&
                    !_guard.Thrown && _guard.CurrentAction.CanThrow && _guard.CurrentAction.CanShoot &&
                    _guard.CoinThrowsRemaining == 0 && CanTry(_guard, default, jump: true) &&
                    (!opened.HasValue || opened.Value.GuardOpening) && TryGuardOpening(out chosen))
                    return true;
                if (_armorBoots && !survey && locked && acting == _guard && _guard != null && _guard.Alive &&
                    _guard.IsGrounded && _guard.Thrown && _guard.CurrentAction.CanThrow && _guard.CurrentAction.CanShoot &&
                    _guard.CoinThrowsRemaining == 0 && CanTry(_guard, default, jump: true) &&
                    (!opened.HasValue || opened.Value.GuardOpening))
                {
                    if (ShellAndBootsAt(RedSlot(_guard)))
                    {
                        if (TryGuardOpening(out chosen, followup: true)) return true;
                        GuardFollowupDeclined = true;
                    }
                }
                if (opened.HasValue && opened.Value.GuardOpening)
                    return false; // Don't replace a disqualified safety move with a generic jump under the open panel.

                float best = 0f;
                foreach (CrewBase unit in _allies)
                {
                    if (!unit.IsGrounded || (locked && unit != acting) ||
                        (opened.HasValue && unit != opened.Value.Crew)) continue;
                    // Standing still costs the same exposure whether we attack or pass.
                    // Penalise only actual friendly damage here; price movement separately.
                    float exposure = _shotFirst ? 0f : Exposure(unit.PhysicsCenter, unit.WorldHalfExtents);
                    if (unit.CoinThrowsRemaining > 0)
                    {
                        if (CanTry(unit, WeaponId.PiecesOfEight) &&
                            (!opened.HasValue || (!opened.Value.Jump && opened.Value.Weapon == WeaponId.PiecesOfEight)))
                            ConsiderThrow(unit, WeaponId.PiecesOfEight, exposure, ref best, ref chosen);
                        continue;
                    }
                    if (unit.CurrentAction.CanShoot)
                    {
                        _weapons.Clear();
                        for (int i = 0; i < unit.Inventory.Count; i++)
                        {
                            if (!unit.Inventory.TryGetWeaponAt(i, out var weapon) || !_weapons.Add(weapon) ||
                                !CanTry(unit, weapon) ||
                                (opened.HasValue && (opened.Value.Jump || opened.Value.Weapon != weapon))) continue;
                            if (weapon == WeaponId.Anchor || weapon == WeaponId.TidalWave)
                                ConsiderField(battle, unit, weapon, exposure, ref best, ref chosen);
                            else if (weapon == WeaponId.VoodooDoll)
                                ConsiderDoll(battle, unit, exposure, ref best, ref chosen);
                            else if (weapon == WeaponId.Cannonball || weapon == WeaponId.Dynamite ||
                                     weapon == WeaponId.Banana || weapon == WeaponId.PiecesOfEight)
                                ConsiderThrow(unit, weapon, exposure, ref best, ref chosen);
                        }
                    }
                    if (!_shotFirst && unit.CurrentAction.CanThrow && unit.CoinThrowsRemaining == 0 &&
                        CanTry(unit, default, jump: true) && (!opened.HasValue || opened.Value.Jump))
                        ConsiderJump(battle, unit, exposure, ref best, ref chosen);
                }
                if (_shotFirst && best <= 0f && !locked && (!opened.HasValue || opened.Value.Jump))
                    foreach (var unit in _allies)
                    {
                        if (!unit.IsGrounded || !unit.CurrentAction.CanThrow || !unit.CurrentAction.CanShoot ||
                            unit.CoinThrowsRemaining > 0 || !CanTry(unit, default, jump: true) ||
                            (opened.HasValue && opened.Value.Crew != unit)) continue;
                        ConsiderAdvance(battle, unit, ref best, ref chosen);
                    }
                ChosenScore = best;
                return best > 0f;
            }

            void ConsiderThrow(CrewBase unit, WeaponId weapon, float exposure, ref float best, ref Command command)
            {
                var stats = WeaponCatalog.Get(weapon);
                var profile = ProjectileProfile.FromStats(stats);
                Vector3 half = new Vector3(profile.HalfWidth, profile.HalfHeight, profile.HalfDepth);
                Vector3 origin = StandardThrowRules.ThrowOrigin(unit.transform.position);
                float gravity = StandardThrowRules.LaunchGravityY * profile.GravityScale;
                ProjectileContactRules.Resolve(weapon, out float friction, out float bounce);
                bool onContact = (stats.Trigger & CheckersBrawl.Data.WeaponTrigger.OnContact) != 0;
                ProjectileTriggerRules.ResolveExplosionParams(stats, out float size, out float damage);

                foreach (var foe in _foes)
                {
                    Vector3 readable = foe.PhysicsCenter;
                    if (_surveying && !TryReadEnemy(unit, foe, out readable)) continue;
                    Vector3 fromUnit = Flat(foe.PhysicsCenter - unit.PhysicsCenter).normalized;
                    Vector3 tangent = Vector3.Cross(Vector3.up, fromUnit);
                    // Targets include the enemy silhouette and dry ground on either side, not invisible points in air.
                    var aimPoints = new List<Vector3>(16) { readable, foe.PhysicsCenter + Vector3.up * .45f };
                    foreach (float offset in LaunchOffsets)
                    {
                        Ground(fromUnit * -offset);
                        // Keep the original 15-point ceiling. Save the two outermost lateral
                        // cannon guesses per visible opponent for same-pawn landing checks.
                        if (offset >= .60f && !(_shotFirst && weapon == WeaponId.Cannonball &&
                            unit.CurrentAction.CanThrow && offset == LaunchOffsets[LaunchOffsets.Length - 1]))
                        {
                            Ground(tangent * offset);
                            Ground(tangent * -offset);
                        }
                    }

                    foreach (Vector3 point in aimPoints)
                    {
                        if (!Pick(unit, point, out var aim)) continue;
                        Vector3 velocity = PointAimRules.SelectThrow(_world, origin, aim, half, unit.CrewId,
                            profile.TwangMax, gravity, _flight, out _, out _);
                        if (!StandardThrowRules.TryReadWeaponParams(velocity, out var controls)) continue;
                        velocity = StandardThrowRules.LaunchVelocity(controls);
                        if (!FindBlast(origin, velocity, half, gravity, unit.CrewId, onContact, friction, bounce, out var pos))
                            continue;
                        float score = ScoreBlast(unit, pos, size, damage);
                        if (score <= 0f) continue;
                        int stock = unit.Inventory.CountUses(weapon);
                        // A real coin group can follow up with the same shooter, but its first hit must still be useful.
                        if (weapon == WeaponId.PiecesOfEight && unit.CoinThrowsRemaining == 0)
                            score *= 1.24f;
                        if (stock != int.MaxValue && unit.CoinThrowsRemaining == 0)
                            score -= _shotFirst ? .5f : 3f;
                        score -= ExposureCost(unit, exposure);
                        VisibleAttackScore = Mathf.Max(VisibleAttackScore, score);
                        if (score <= best + .01f) continue;
                        best = score;
                        command = new Command(unit, aim.Point, weapon,
                            tactic: $"侧向击退/伤害 {score:F0} 预计爆点={pos:F2}");
                    }

                    void Ground(Vector3 delta)
                    {
                        var p = foe.PhysicsCenter + delta;
                        float y = _world.SampleSurfaceY(p.x, p.z, out bool wet, out bool absent);
                        if (!wet && !absent) aimPoints.Add(new Vector3(p.x, y, p.z));
                    }
                }
            }

            bool FindBlast(Vector3 p, Vector3 velocity, Vector3 half, float gravity, int shooter, bool onContact,
                float friction, float bounce, out Vector3 blast)
            {
                for (int i = 0; i < StandardThrowRules.PreviewMaxSteps; i++)
                {
                    bool hit = _world.SimulateStep(ref p, ref velocity, half, gravity,
                        LevelGeometry.FrameSeconds, shooter, onContact, friction, bounce, out var contact);
                    if (contact.Kind == BallisticHitKind.Water || contact.Kind == BallisticHitKind.OutOfBounds ||
                        LevelGeometry.IsBelowWater(p.y, _world.WaterWorldY)) break;
                    if ((hit && onContact) || (!onContact && velocity.sqrMagnitude < .04f))
                    {
                        blast = p;
                        return true;
                    }
                }
                blast = default;
                return false;
            }

            float ScoreBlast(CrewBase shooter, Vector3 where, float size, float damage)
            {
                var px = LevelGeometry.ArenaToPixel(where);
                var hits = ExplosionResolver.Resolve(size, damage, px.x, px.y, LevelGeometry.UnitsToPixels(where.y),
                    _blastTargets);
                float score = 0;
                foreach (var hit in hits.Hits)
                {
                    var unit = _all[hit.Index];
                    if (unit.TeamIndex != shooter.TeamIndex && !KnownForSurvey(shooter, unit)) continue;
                    bool gone = hit.Damage >= unit.Health;
                    if (!gone && hit.Damage >= 3f)
                    {
                        Vector3 push = LevelGeometry.FlashVelocityDeltaToArena(hit.DeltaVx, hit.DeltaVy);
                        push.y = hit.DeltaVUp * LevelGeometry.FlashSpeedScale;
                        gone = ForecastRemoval(unit, push);
                    }
                    score += MaterialValue(unit, hit.Damage, gone);
                }
                return score;
            }

            bool ForecastRemoval(CrewBase pawn, Vector3 push)
            {
                var run = RoguelikeRunApi.Run;
                if (_crowned.Contains(pawn.CrewId) ||
                    (pawn.TeamIndex == 0 && run.TryGetAttachmentBonusesAtSlot(RedSlot(pawn), out var mods)
                        && mods.ReducesKnockback))
                    push *= .5f;
                Vector3 center = pawn.PhysicsCenter;
                Vector3 velocity = pawn.CurrentVelocity + push;
                for (int i = 0; i < 54; i++)
                {
                    CrewPhysicsRules.SimulateStep(_world, ref center, ref velocity, pawn.WorldHalfExtents,
                        LevelGeometry.FrameSeconds, pawn.CrewId, out bool ground, out bool wet, out bool outside);
                    if (wet || outside) return true;
                    if (ground && velocity.sqrMagnitude < .20f) break;
                }
                return false;
            }

            int RedSlot(CrewBase pawn)
            {
                for (int i = 0; i < _redSlots.Count; i++) if (_redSlots[i] == pawn) return i;
                return -1;
            }

            float MaterialValue(CrewBase pawn, float damage, bool gone)
            {
                float score = Mathf.Min(pawn.Health, damage);
                if (gone) score = Mathf.Max(score, 0.55f * pawn.Health) + FinishValue;
                if (pawn.TeamIndex == 0) return -score * (pawn == _guard ? 5f : 2.25f);
                return score * (_crowned.Count == 0 ? 1f : _crowned.Contains(pawn.CrewId) ? 2.25f : .55f);
            }

            void ConsiderField(BattleController battle, CrewBase unit, WeaponId weapon, float exposure,
                ref float best, ref Command command)
            {
                var points = new List<Vector3>(20);
                if (weapon == WeaponId.TidalWave)
                    for (int i = 0; i < 4; i++) points.Add(FieldWeaponRules.WaveEdgeChoice(_world, i));
                else
                    foreach (var foe in _foes)
                    {
                        if (!KnownForSurvey(unit, foe)) continue;
                        points.Add(foe.transform.position);
                        foreach (Vector3 dir in Compass.Where((_, index) => index % 2 == 0))
                            points.Add(foe.transform.position + dir * 1.36f);
                    }
                foreach (var point in points)
                {
                    Vector3 floor = weapon == WeaponId.Anchor && Floor(point, out var land) ? land : point;
                    if (!Pick(unit, floor, out var aim) ||
                        !battle.TryPreviewFieldWeapon(unit, weapon, aim.Point, out var plan)) continue;
                    float score = (_shotFirst ? -.5f : -3f) - ExposureCost(unit, exposure);
                    foreach (var target in _all)
                    {
                        if ((target.TeamIndex != unit.TeamIndex && !KnownForSurvey(unit, target)) ||
                            !PlayerPolicy.FieldHits(weapon, plan, target)) continue;
                        float damage = weapon == WeaponId.Anchor ? FieldWeaponRules.AnchorDamage : FieldWeaponRules.WavePreviewDamage;
                        bool gone = damage >= target.Health;
                        if (!gone && weapon == WeaponId.TidalWave)
                            gone = ForecastRemoval(target, plan.Direction * FieldWeaponRules.WavePush + Vector3.up * .65f);
                        score += MaterialValue(target, damage, gone);
                    }
                    VisibleAttackScore = Mathf.Max(VisibleAttackScore, score);
                    if (score <= best) continue;
                    best = score;
                    command = new Command(unit, aim.Point, weapon, tactic: $"全图场地 {score:F0}");
                }
            }

            void ConsiderDoll(BattleController battle, CrewBase unit, float exposure, ref float best, ref Command command)
            {
                foreach (CrewBase target in _foes)
                {
                    if (!battle.CanLinkDoll(unit, target) || !Pick(unit, target.PhysicsCenter, out var body) ||
                        Vector3.Distance(body.Point, target.PhysicsCenter) > 1.15f) continue;
                    foreach (var dir in Compass)
                        foreach (float distance in new[] { 4.4f, 7.35f })
                        {
                            var ledge = target.PhysicsCenter + dir * distance;
                            float y = _world.SampleSurfaceY(ledge.x, ledge.z, out bool wet, out bool absent);
                            if (!wet && !absent) continue;
                            ledge.y = Mathf.Max(y, _world.WaterWorldY);
                            if (!Pick(unit, ledge, out var aim) || !aim.Water ||
                                !battle.TryPreviewDoll(unit, target, aim.Point, out var plan) ||
                                plan.Destination.Kind != BallisticHitKind.Water) continue;
                            float score = MaterialValue(target, 0, true) - (_shotFirst ? .5f : 12f) - ExposureCost(unit, exposure);
                            VisibleAttackScore = Mathf.Max(VisibleAttackScore, score);
                            if (score <= best) continue;
                            best = score;
                            command = new Command(unit, aim.Point, WeaponId.VoodooDoll, doll: target,
                                tactic: $"影偶推落·真水 {score:F0}");
                        }
                }
            }

            void ConsiderJump(BattleController battle, CrewBase unit, float exposure, ref float best, ref Command command)
            {
                Vector3 here = unit.PhysicsCenter;
                float currentRange = NearestEnemy(here);
                float currentSpread = ExposureCost(unit, exposure);
                var spots = new List<Vector3>(28);
                foreach (var dir in Compass)
                    foreach (float radius in JumpRadii)
                        if (Floor(here + dir * radius, out var floor)) spots.Add(floor);
                var supply = battle.Supplies;
                if (supply != null && supply.Resting) spots.Add(supply.Floor);
                foreach (var spot in spots)
                {
                    if (!TryVisibleJump(unit, spot, out var aim, out var hit)) continue;
                    float risk = Exposure(hit.Point, unit.WorldHalfExtents);
                    float safety = currentSpread - ExposureCost(unit, risk);
                    float range = NearestEnemy(hit.Point);
                    float approach = unit == _guard ? 0f : Mathf.Clamp(currentRange - range, -10f, 8f) * 1.6f;
                    float loot = supply != null && supply.Resting && Vector3.Distance(hit.SurfacePoint, supply.Floor) < .85f
                        && risk <= exposure + .05f ? 13f : 0f;
                    float score = safety + approach + loot - 8f - Mathf.Max(0, 5.75f - range) * 4f;
                    if (unit == _guard && risk > exposure + .02f) continue;
                    if (score <= best + .01f) continue;
                    best = score;
                    command = new Command(unit, aim.Point, default, jump: true,
                        tactic: $"脚下暴露 {exposure:F2}→{risk:F2} 距敌 {currentRange:F1}→{range:F1}");
                }
            }

            void ConsiderAdvance(BattleController battle, CrewBase unit, ref float best, ref Command command)
            {
                var seen = _foes.Where(f => VisibleEnemy(unit, f)).ToArray();
                if (seen.Length == 0) return;
                Vector3 here = unit.PhysicsCenter, half = unit.WorldHalfExtents;
                float before = Exposure(here, half, seen);
                float Range(Vector3 at) => seen.Min(f => Flat(f.PhysicsCenter - at).magnitude);
                float distance = Range(here);
                var supply = battle.Supplies;
                var moves = new List<(Vector3 Point, Vector3 Landing, float Rank, bool Progress)>(25);
                void Inspect(Vector3 spot)
                {
                    if (!TryVisibleJump(unit, spot, out var aim, out var hit)) return;
                    float risk = Exposure(hit.Point, half, seen);
                    float range = Range(hit.Point);
                    if (range < 5.75f || risk > (unit == _guard ? Mathf.Min(.40f, before + .02f) : .62f)) return;
                    float gain = distance - range;
                    bool pickup = supply != null && supply.Resting && risk <= before + .05f &&
                        Vector3.Distance(hit.SurfacePoint, supply.Floor) < .85f;
                    bool rescue = before >= .40f && before - risk >= .24f;
                    bool closeGap = gain >= 3f && distance > 15f && (unit != _guard || _allies.Count == 1);
                    float rank = gain + (before - risk) * (unit == _guard ? 24f : 12f) +
                        SameLevelClearance(hit.Point, half) * .6f + (pickup ? 6f : 0f);
                    moves.Add((aim.Point, hit.Point, rank, rescue || closeGap || pickup));
                }
                foreach (var dir in Compass)
                    foreach (float radius in JumpRadii)
                        if (Floor(here + dir * radius, out var floor)) Inspect(floor);
                if (supply != null && supply.Resting) Inspect(supply.Floor);

                // Reuse the reserved samples only on our two best landings. A projected
                // angle is a reason to move, not a shot: re-evaluate after real landing.
                int landings = unit.Inventory.Contains(WeaponId.Cannonball) && CanTry(unit, WeaponId.Cannonball) ? 2 : 0;
                foreach (var move in moves.OrderByDescending(m => m.Rank))
                {
                    bool window = landings-- > 0 && HasVisibleCannonWindow(unit, move.Landing, seen, Mathf.Min(2, seen.Length));
                    if (!window && !move.Progress) continue;
                    float rank = move.Rank + (window ? 48f : 0f);
                    if (rank <= best + .01f) continue;
                    best = rank;
                    command = new Command(unit, move.Point, default, jump: true,
                        tactic: (window ? "同棋可续攻" : "推进/脱险/补给") +
                            $" 距敌 {distance:F1}→{Range(move.Landing):F1} 暴露 {before:F2}→{Exposure(move.Landing, half, seen):F2}");
                }
            }

            // Last resort after the ordinary shot, move, and scouting passes. The preview can
            // earn a jump, never a shot; the actual operation still needs a pointer and a new aim.
            public bool TryChooseSideStep(BattleController battle, out Command command, out string evidence)
            {
                command = default;
                evidence = "主镜或地面未就绪";
                if (_camera == null || _world?.TerrainCollision == null) return false;
                var acting = battle.GetTeam(0).SelectedCharacter;
                if (acting != null && !TurnRules.CanSwitchSelection(acting.CurrentAction))
                {
                    evidence = "已锁定操作者，本回合不再试侧移";
                    return false;
                }

                int able = 0, read = 0, dry = 0, lateral = 0, windows = 0;
                float best = float.NegativeInfinity;
                foreach (var unit in _allies)
                {
                    if (!unit.Alive || !unit.IsGrounded || unit == _guard || unit.CoinThrowsRemaining != 0 ||
                        !unit.CurrentAction.CanThrow || !unit.CurrentAction.CanShoot ||
                        !CanTry(unit, default, jump: true) || !CanTry(unit, WeaponId.Cannonball) ||
                        !unit.Inventory.Contains(WeaponId.Cannonball)) continue;
                    able++;
                    Vector3 here = unit.PhysicsCenter, half = unit.WorldHalfExtents;
                    // World transforms are used only by the existing silhouette visibility probe.
                    // After that check, scoring is exclusively against the returned visible points.
                    var readPoints = new List<Vector3>(2);
                    foreach (var foe in _foes)
                    {
                        if (!foe.Alive || !TryReadEnemy(unit, foe, out var point)) continue;
                        readPoints.Add(point);
                        if (readPoints.Count >= 2) break;
                    }
                    read += readPoints.Count;
                    var targets = readPoints.Where(point => !HasSideCannonWindow(unit, here, point)).ToArray();
                    if (targets.Length == 0) continue;

                    int startWidth = SameLevelClearance(here, half);
                    var moves = new List<(Vector3 Aim, Vector3 Land, float Side, int Width, float Rank)>(24);
                    foreach (var dir in Compass)
                        foreach (float radius in JumpRadii)
                        {
                            var bearing = radius == JumpRadii[JumpRadii.Length - 1] ? GuardStagger * dir : dir;
                            if (!Floor(here + bearing * radius, out var floor) ||
                                !TryVisibleJump(unit, floor, out var aim, out var hit)) continue;
                            int width = SameLevelClearance(hit.Point, half);
                            if (width < 5 || width + 1 < startWidth) continue;
                            dry++;
                            var delta = Flat(hit.Point - here);
                            float sideways = targets.Max(point =>
                                Vector3.Cross(Flat(point - here).normalized, delta).magnitude);
                            if (sideways < 2.75f || readPoints.Any(point => Flat(point - hit.Point).sqrMagnitude < 5.75f * 5.75f))
                                continue;
                            lateral++;
                            moves.Add((aim.Point, hit.Point, sideways, width, width * 1.5f + sideways - radius * .18f));
                        }

                    // Bound the expensive throw prediction to two landings and two visible
                    // targets per pawn. A real route still gets re-read after it settles.
                    foreach (var move in moves.OrderByDescending(m => m.Rank).Take(2))
                    {
                        bool opens = targets.Any(point =>
                            Vector3.Cross(Flat(point - here).normalized, Flat(move.Land - here)).magnitude >= 2.75f &&
                            HasSideCannonWindow(unit, move.Land, point));
                        if (!opens) continue;
                        windows++;
                        if (move.Rank <= best) continue;
                        best = move.Rank;
                        command = new Command(unit, move.Aim, default, jump: true,
                            tactic: $"侧移新增炮窗；横向 {move.Side:F1}m，宽面 {startWidth}/8→{move.Width}/8");
                    }
                }

                evidence = $"可跳并续攻棋={able} 读到轮廓={read} 合法宽面={dry} 侧落点={lateral} 新炮窗={windows}";
                return command.Crew != null;
            }

            bool HasSideCannonWindow(CrewBase unit, Vector3 at, Vector3 surfaceVisibleNow)
            {
                if (!Pick(unit, surfaceVisibleNow, out var aim) || aim.Water) return false;
                var stats = WeaponCatalog.Get(WeaponId.Cannonball);
                var profile = ProjectileProfile.FromStats(stats);
                var half = new Vector3(profile.HalfWidth, profile.HalfHeight, profile.HalfDepth);
                var pivot = at - unit.ColliderCenterOffset;
                var origin = StandardThrowRules.ThrowOrigin(pivot);
                float gravity = StandardThrowRules.LaunchGravityY * profile.GravityScale;
                ProjectileContactRules.Resolve(WeaponId.Cannonball, out float friction, out float bounce);
                Vector3 v = PointAimRules.SelectThrow(_world, origin, aim, half, unit.CrewId,
                    profile.TwangMax, gravity, _flight, out _, out _);
                if (!StandardThrowRules.TryReadWeaponParams(v, out var controls) ||
                    !FindBlast(origin, StandardThrowRules.LaunchVelocity(controls), half, gravity,
                        unit.CrewId, true, friction, bounce, out var blast)) return false;
                float radius = BattleAiRules.BlastRadiusWorld(stats);
                return Vector3.Distance(blast, surfaceVisibleNow) < radius * .9f &&
                    Vector3.Distance(blast, pivot) >= radius &&
                    !_allies.Any(ally => ally != unit && Vector3.Distance(blast, ally.transform.position) < radius);
            }

            bool TryVisibleJump(CrewBase unit, Vector3 spot, out PointAimSurface aim, out BallisticHit hit)
            {
                hit = default;
                if (!Pick(unit, spot, out aim) || aim.Water || Vector3.Distance(spot, aim.Point) > .54f)
                    return false;
                Vector3 here = unit.PhysicsCenter;
                Vector3 target = JumpRules.ClampTarget(here, aim.Point, out bool clamped);
                if (clamped) return false;
                Vector3 v = PointAimRules.SelectJump(_world, here, target, unit.WorldHalfExtents, unit.CrewId, _jumps);
                return JumpRules.PredictLanding(_world, here, v, unit.WorldHalfExtents, unit.CrewId, _jumps,
                    out _, out hit, out _, out bool blocked) && !blocked && hit.Kind == BallisticHitKind.Floor &&
                    Vector3.Distance(hit.SurfacePoint, target) <= .9f &&
                    CrewPhysicsRules.HasGroundSupport(_world, hit.Point, unit.WorldHalfExtents, unit.CrewId);
            }

            bool TryGuardOpening(out Command chosen, bool followup = false)
            {
                chosen = default;
                bool hasCannon = _guard.Inventory.Contains(WeaponId.Cannonball);
                if (!followup && !hasCannon) return false;
                var seen = _foes.Where(f => VisibleEnemy(_guard, f)).ToArray();
                if (seen.Length == 0) return false;
                Vector3 here = _guard.PhysicsCenter, half = _guard.WorldHalfExtents;
                float before = Exposure(here, half, seen);
                int originalWidth = SameLevelClearance(here, half);
                if (!followup && before < .33f) return false;
                // Start from the actual second-action position, never a simulated first jump.
                var originalRear = followup && _rearSupport ? VisibleRearSupport(here, half, seen) : default;

                var safe = new List<(Vector3 Point, Vector3 Landing, int Width, float Risk, float Rank)>(24);
                foreach (var direction in Compass)
                    for (int ring = 0; ring < GuardRings.Length; ring++)
                    {
                        float radius = JumpRules.MaxHorizontalDistance * GuardRings[ring];
                        Vector3 dir = ring == GuardRings.Length - 1 ? GuardStagger * direction : direction;
                        if (!Floor(here + dir * radius, out var floor) ||
                            !TryVisibleJump(_guard, floor, out var aim, out var hit)) continue;
                        int width = SameLevelClearance(hit.Point, half);
                        float risk = Exposure(hit.Point, half, seen);
                        if (width < 6 || seen.Min(f => Flat(f.PhysicsCenter - hit.Point).magnitude) < 5.75f)
                            continue;
                        if (followup ? risk > Mathf.Min(.36f, before + .025f) :
                            width < originalWidth || risk > .46f || before - risk < (width > originalWidth ? .16f : .24f))
                            continue;
                        safe.Add((aim.Point, hit.Point, width, risk, (before - risk) * 9f + width - radius * .05f));
                    }
                // Existing landings only. No new jump search or additional trial throws.
                var finalists = safe.OrderByDescending(c => c.Rank).Take(_rearSupport ? 4 : 2)
                    .Select(c => (Move: c, Back: _rearSupport ? VisibleRearSupport(c.Landing, half, seen) : default))
                    .Where(c => !followup || c.Back.Rank > originalRear.Rank ||
                        (c.Back.Rank == originalRear.Rank && c.Move.Width >= originalWidth && before - c.Move.Risk >= .15f))
                    .OrderByDescending(c => c.Back.Rank).Take(2).ToArray();
                if (finalists.Length == 0) return false;

                Command PickOpening(int index, bool shotWindow)
                {
                    var (candidate, back) = finalists[index];
                    string rear = !_rearSupport ? "" : back.Rank == 0 ? "，后侧连续承接未确认" :
                        $"，可见来向后的连续宽面样本 {back.Weak}/{back.Strong}（不是安全保证）";
                    return new Command(_guard, candidate.Point, default, jump: true, guardOpening: true,
                        tactic: $"{(followup ? "甲靴二跳护冠" : "首轮护冠")}：同层支撑 {originalWidth}/8→{candidate.Width}/8，击退暴露 {before:F2}→{candidate.Risk:F2}" +
                            rear + (shotWindow ? "，有同棋可用炮窗" : "，先护冠，落稳再找角度"));
                }

                for (int i = 0; i < finalists.Length && finalists[i].Back.Rank == finalists[0].Back.Rank; i++)
                {
                    if (!hasCannon || !HasVisibleCannonWindow(_guard, finalists[i].Move.Landing, seen)) continue;
                    chosen = PickOpening(i, true);
                    return true;
                }
                if (!followup && finalists[0].Back.Rank == 0) return false;
                chosen = PickOpening(0, false);
                return true;
            }

            readonly struct RearSupport
            {
                public readonly int Weak, Strong;
                // More than one consecutive wide slice before calling it a rear platform.
                public int Rank => (Weak >= 2 ? 8 + Weak : 0) + (Strong >= 2 ? Strong : 0);
                public RearSupport(int weak, int strong) { Weak = weak; Strong = strong; }
            }

            RearSupport VisibleRearSupport(Vector3 landing, Vector3 half, IReadOnlyList<CrewBase> seen)
            {
                // A player can inspect the ice behind a landing relative to a visible blue pawn.
                // This is not a guessed blast center, future path or promise of surviving a hit.
                int weak = 0, strong = 0, count = 0;
                float foot = landing.y - half.y;
                foreach (var enemy in seen.OrderBy(f => Flat(f.PhysicsCenter - landing).sqrMagnitude).Take(2))
                {
                    Vector3 away = Flat(landing - enemy.PhysicsCenter);
                    if (away.sqrMagnitude > 35f * 35f) break;
                    away.Normalize();
                    Vector3 sideways = .90f * Vector3.Cross(Vector3.up, away);
                    int run = 0, longest = 0;
                    float previous = float.NaN;
                    bool Dry(Vector3 p, out float y)
                    {
                        y = default;
                        if (!Floor(p, out var top) || top.y > foot + 1.15f || top.y < foot - 2.75f ||
                            !Pick(_guard, top, out var surface) || surface.Water || surface.Normal.y < .65f ||
                            Vector3.Distance(top, surface.Point) > .4f) return false;
                        y = surface.Point.y;
                        return true;
                    }
                    for (int i = 0; i < 5; i++)
                    {
                        Vector3 at = landing + away * (7.25f + 1.50f * i);
                        if (!Dry(at, out var y) || !Dry(at - sideways, out var left) ||
                            !Dry(at + sideways, out var right) || Mathf.Abs(left - y) > .5f ||
                            Mathf.Abs(right - y) > .5f)
                        {
                            run = 0;
                            continue;
                        }
                        run = run > 0 && Mathf.Abs(previous - y) <= .5f ? run + 1 : 1;
                        previous = y;
                        longest = Mathf.Max(longest, run);
                    }
                    weak = count++ == 0 ? longest : Mathf.Min(weak, longest);
                    strong = Mathf.Max(strong, longest);
                }
                return new RearSupport(count > 1 ? weak : 0, strong);
            }

            int SameLevelClearance(Vector3 center, Vector3 half)
            {
                int dry = 0;
                float foot = center.y - half.y;
                foreach (Vector3 dir in Compass)
                {
                    Vector3 check = center + dir * (2.15f + Mathf.Max(half.x, half.z));
                    if (_world.TerrainCollision.SampleTopY(check.x, check.z, foot + .39f, out float y) &&
                        y > _world.WaterWorldY + .05f && Mathf.Abs(y - foot) <= .39f)
                        dry++;
                }
                return dry;
            }

            bool HasVisibleCannonWindow(CrewBase unit, Vector3 landing, IReadOnlyList<CrewBase> seen, int limit = 4)
            {
                var stats = WeaponCatalog.Get(WeaponId.Cannonball);
                var profile = ProjectileProfile.FromStats(stats);
                var shotHalf = new Vector3(profile.HalfWidth, profile.HalfHeight, profile.HalfDepth);
                Vector3 pivot = landing - unit.ColliderCenterOffset;
                Vector3 origin = StandardThrowRules.ThrowOrigin(pivot);
                float gravity = profile.UsesGravity ? StandardThrowRules.LaunchGravityY * profile.GravityScale : 0f;
                ProjectileContactRules.Resolve(WeaponId.Cannonball, out float friction, out float bounce);
                float radius = BattleAiRules.BlastRadiusWorld(stats);
                foreach (var foe in seen.OrderBy(f => (f.PhysicsCenter - landing).sqrMagnitude).Take(2))
                    foreach (float height in new[] { 0f, .45f })
                    {
                        if (limit-- <= 0) return false;
                        if (!Pick(unit, foe.PhysicsCenter + Vector3.up * height, out var aim) || aim.Water)
                            continue;
                        Vector3 v = PointAimRules.SelectThrow(_world, origin, aim, shotHalf, unit.CrewId,
                            profile.TwangMax, gravity, _flight, out _, out _);
                        if (!StandardThrowRules.TryReadWeaponParams(v, out var controls) ||
                            !FindBlast(origin, StandardThrowRules.LaunchVelocity(controls), shotHalf, gravity,
                                unit.CrewId, true, friction, bounce, out var blast) ||
                            Vector3.Distance(blast, foe.transform.position) >= radius * .9f ||
                            Vector3.Distance(blast, pivot) < radius ||
                            _allies.Any(a => a != unit && Vector3.Distance(blast, a.transform.position) < radius))
                            continue;
                        return true;
                    }
                return false;
            }

            float ExposureCost(CrewBase unit, float risk) => risk * (unit == _guard ? 210f : 90f);

            float Exposure(Vector3 center, Vector3 half, IReadOnlyList<CrewBase> foes = null)
            {
                float danger = 0f;
                float foot = center.y - half.y;
                foreach (var foe in foes ?? _foes)
                {
                    Vector3 delta = Flat(center - foe.PhysicsCenter);
                    float distance = delta.magnitude;
                    if (distance > 35f || distance < .1f) continue;
                    Vector3 direction = delta / distance;
                    float risk = 0f;
                    // Do not call a drop onto a reachable lower deck a certain death.
                    for (int step = 1; step <= 4; step++)
                    {
                        var p = center + direction * (1.75f * step);
                        float loss;
                        if (!_world.TerrainCollision.SampleTopY(p.x, p.z, foot + .35f, out float y) ||
                            y <= _world.WaterWorldY + .05f)
                            loss = 1f;
                        else
                            loss = .35f * Mathf.Clamp01((foot - y - .85f) / 2.9f);
                        risk += loss * (step == 1 ? .34f : step == 2 ? .28f : step == 3 ? .23f : .15f);
                    }
                    danger = Mathf.Max(danger, risk * Mathf.Lerp(1f, .44f, Mathf.Clamp01((distance - 8f) / 27f)));
                }
                return danger;
            }

            float NearestEnemy(Vector3 point) => _foes.Min(foe => Flat(point - foe.PhysicsCenter).magnitude);
            static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

            bool Floor(Vector3 p, out Vector3 floor)
            {
                float y = _world.SampleSurfaceY(p.x, p.z, out bool wet, out bool absent);
                floor = new Vector3(p.x, y, p.z);
                return !wet && !absent;
            }

            public string DescribeFocusedEnemy(BattleController battle, CrewBase enemy)
            {
                if (enemy == null || !enemy.Alive) return "蓝棋已不在场";
                var camera = Camera.main;
                var selected = battle.GetTeam(0).SelectedCharacter;
                bool locked = selected != null && !TurnRules.CanSwitchSelection(selected.CurrentAction);
                var results = new List<string>();
                foreach (var actor in battle.GetTeam(0).Characters)
                {
                    if (actor == null || !actor.Alive || !actor.IsGrounded || (locked && actor != selected) ||
                        (!actor.CurrentAction.CanShoot && !actor.CurrentAction.CanThrow)) continue;
                    bool pick = TryVisiblePoint(_world, camera, actor, enemy.PhysicsCenter, out var cursor,
                        out var aim, out var reject, _uiHits, ref _uiPointer, diagnostics: true);
                    float distance = pick ? Vector3.Distance(aim.Point, enemy.PhysicsCenter) : float.NaN;
                    bool contour = false;
                    Vector3 silhouette = default;
                    if (!pick || distance >= .9f)
                        contour = TryReadContour(actor, enemy, out silhouette);
                    results.Add($"{actor.CrewId}@{cursor:F1} " + (pick
                        ? $"首面={aim.Point:F3} 距中心={distance:F4} 中心可见={distance < .9f}"
                        : reject) + (contour ? $" 轮廓可点={silhouette:F3}" : ""));
                }
                return $"可行动红棋={results.Count} [" + string.Join(" | ", results) + "]";
            }

            // Record only a pawn actually readable from the chosen actor's browsing view.
            // Ground targets can be deliberately offset from a body, but do not infer an
            // enemy from an empty patch or a different floor behind the same screen pixel.
            public CrewBase RememberRivalAt(Command command)
            {
                if (command.Jump || command.Doll != null || FieldWeaponRules.Handles(command.Weapon) ||
                    command.Crew.CoinThrowsRemaining != 0) return null;
                CrewBase remembered = null;
                float nearest = 3.16f * 3.16f; // includes the last intentional lateral offset (3.10 m)
                foreach (CrewBase enemy in _foes)
                {
                    if (!enemy.Alive || !TryReadEnemy(command.Crew, enemy, out var observed)) continue;
                    Vector3 d = observed - command.Point;
                    float planarSq = Flat(d).sqrMagnitude;
                    if (Mathf.Abs(d.y) > 2.1f || planarSq > nearest) continue;
                    nearest = planarSq;
                    remembered = enemy;
                }
                return remembered;
            }

            public bool SeenFromCurrentView(CrewBase enemy) =>
                _allies.Any(actor => actor.IsGrounded && (actor.CurrentAction.CanShoot || actor.CurrentAction.CanThrow)
                    && VisibleEnemy(actor, enemy));

            public string ReadableEnemyIds() =>
                string.Join(",", _foes.Where(SeenFromCurrentView).Select(enemy => enemy.CrewId));

            bool KnownForSurvey(CrewBase actor, CrewBase target) =>
                !_surveying || VisibleEnemy(actor, target);

            bool VisibleEnemy(CrewBase actor, CrewBase target) => TryReadEnemy(actor, target, out _);

            bool TryReadEnemy(CrewBase actor, CrewBase target, out Vector3 sample)
            {
                sample = target.PhysicsCenter;
                if (Pick(actor, sample, out var picked) && (picked.Point - sample).sqrMagnitude < .90f * .90f)
                    return true;
                return _readContour && TryReadContour(actor, target, out sample);
            }

            bool TryReadContour(CrewBase actor, CrewBase target, out Vector3 sample)
            {
                sample = target.PhysicsCenter;
                if (_camera == null) return false;
                var bounds = new Bounds(sample, 2f * target.WorldHalfExtents);
                for (int i = 0; i < 4; i++)
                {
                    var axis = i < 2 ? _camera.transform.up : _camera.transform.right;
                    Vector3 p = bounds.center + Vector3.Scale(axis, bounds.extents) * (i % 2 == 0 ? .80f : -.80f);
                    // A more visible wall or floor adjacent to the pawn still isn't its silhouette.
                    if (!TryVisiblePoint(_world, _camera, actor, p, out _, out _, out _,
                        _uiHits, ref _uiPointer, diagnostics: false, mustHit: bounds)) continue;
                    sample = p;
                    return true;
                }
                return false;
            }

            bool Pick(CrewBase unit, Vector3 world, out PointAimSurface aim)
            {
                return TryVisiblePoint(_world, _camera, unit, world, out _, out aim, out _,
                    _uiHits, ref _uiPointer, diagnostics: false);
            }

            // The ground can remain selectable after a visible passenger has left it.
            // Only the current preview is known; never read a platform's schedule.
            public bool AnchorStillCoversEnemy(BattleController battle, CrewBase unit, Vector3 point)
            {
                if (!battle.TryPreviewFieldWeapon(unit, WeaponId.Anchor, point, out var plan)) return false;
                foreach (var foe in _foes)
                    if (foe != null && foe.Alive && VisibleEnemy(unit, foe) &&
                        PlayerPolicy.FieldHits(WeaponId.Anchor, plan, foe)) return true;
                return false;
            }

            public bool ReadOpenPointer(CrewBase unit, Vector3 point, out Vector2 cursor,
                out PointAimSurface aim, out string reason) =>
                TryVisiblePoint(_world, Camera.main, unit, point, out cursor, out aim, out reason,
                    _uiHits, ref _uiPointer, diagnostics: true);
        }

        static bool TryVisiblePoint(BattlePhysicsWorld world, Camera camera, CrewBase unit, Vector3 desired,
            out Vector2 cursor, out PointAimSurface aim, out string reason, List<RaycastResult> hits,
            ref PointerEventData pointer, bool diagnostics, Bounds? mustHit = null)
        {
            cursor = default;
            aim = default;
            reason = null;
            if (camera == null) { reason = "没有战斗主相机"; return false; }
            Vector3 p = camera.WorldToScreenPoint(desired);
            Rect bounds = camera.pixelRect;
            cursor = PixelScaleContract.ViewToZoomed((Vector2)p, bounds.center, Mathf.Max(1f, PixelartZoom.Current));
            if (p.z < camera.nearClipPlane || p.z > camera.farClipPlane || !bounds.Contains(cursor))
            {
                if (diagnostics) reason = $"屏外/裁切 cursor={cursor:F1} view={bounds} z={p.z:F1}/{camera.farClipPlane:F1}";
                return false;
            }
            if (EventSystem.current != null)
            {
                if (pointer == null) pointer = new PointerEventData(EventSystem.current);
                pointer.position = cursor;
                EventSystem.current.RaycastAll(pointer, hits);
                foreach (var hit in hits)
                {
                    if (!(hit.module is UnityEngine.UI.GraphicRaycaster)) continue;
                    if (diagnostics) reason = $"HUD={hit.gameObject.transform.parent?.name}/{hit.gameObject.name} cursor={cursor:F1}";
                    return false;
                }
            }
            Ray ray = camera.ScreenPointToRay(p);
            if (!world.Raycast(ray.origin, ray.direction, 500f, out var point, out var normal, out bool water, unit.CrewId)
                || Vector3.Distance(point, desired) > .95f)
            {
                if (diagnostics) reason = $"镜头射线首面={point:F2} 期望={desired:F2} cursor={cursor:F1}";
                return false;
            }
            if (mustHit.HasValue && (water || !mustHit.Value.IntersectRay(ray, out float bodyDepth) ||
                Mathf.Abs(bodyDepth - Vector3.Distance(ray.origin, point)) > .025f))
                return false;
            point.x = Mathf.Clamp(point.x, 0f, world.WorldWidth);
            point.z = Mathf.Clamp(point.z, 0f, world.WorldDepth);
            aim = new PointAimSurface(point, normal, water);
            return true;
        }
    }
}
