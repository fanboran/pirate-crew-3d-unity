using CheckersBrawl.Roguelike;
using CheckersBrawl.Rendering.Pixelart;
using CheckersBrawl.Visual;
using UnityEngine;

namespace CheckersBrawl.Battle
{
    public sealed partial class BattleController
    {
        internal BattleWaystation Station { get; private set; }

        internal BattleWaystation VisitStation()
        {
            if (Station != null) return Station;
            if (!IsPlayerRunBattle || !IsMatchOver || crewVisualPrefab == null || battleCamera == null
                || RoguelikeRunApi.LastBattle == null || RoguelikeRunApi.Run.RunComplete
                || !RoguelikeRunApi.Run.HasPendingLoot || !RoguelikeRunApi.Run.HasPendingRoute) return null;

            var rig = crewVisualPrefab.GetComponentInChildren<CrewVisualRig>(true);
            if (rig == null || _runTeam == null || _runTeam.Count == 0) return null;
            var ground = new BattlePhysicsWorld();
            // 复制碰撞查询，不带上场棋子、战斗道具或行动点。不会重新发出复活/阵亡事件。
            ground.Configure(_physicsWorld.TerrainCollision, _physicsWorld.WaterWorldY,
                _physicsWorld.WorldWidth, _physicsWorld.WorldDepth);
            Vector3 right = Quaternion.Euler(0, battleCamera.FocusYawDegrees, 0) * Vector3.right;
            if (!BattleWaystation.TryPlan(ground, crewVisualPrefab.WorldHalfExtents, RoguelikeRunApi.Run.PieceCount,
                    right, out var station)) return null;
            station.Place(rig, _runTeam[0], transform);
            foreach (var old in _allCrews)
                if (old != null) old.gameObject.SetActive(false);
            Station = station;
            battleCamera.Station = station;
            PixelartZoom.Target = PixelScaleContract.CropZoomMin;
            return station;
        }
    }

    /// <summary>沿用本场实际地形、标准跳跃求解与逐步碰撞；驿站没有回合、伤亡或新的战斗单位。</summary>
    public sealed class BattleWaystation
    {
        readonly BattlePhysicsWorld _world;
        readonly Vector3 _half;
        readonly Vector3[] _feet, _start;
        readonly Transform[] _models;
        readonly Vector3[] _samples = new Vector3[StandardThrowRules.PreviewMaxSteps];
        readonly Vector3[] _doors = new Vector3[2];
        Vector3 _velocity, _center, _camp;
        float _clock;
        int _steps;

        public static bool TryPlan(BattlePhysicsWorld world, Vector3 half, int count, Vector3 right,
            out BattleWaystation station)
        {
            station = null;
            if (world?.TerrainCollision == null || count <= 0 || count > 6 || right.sqrMagnitude < .95f) return false;
            var trial = new BattleWaystation(world, half, count);
            if (!trial.FindClearing(right.normalized)) return false;
            station = trial;
            return true;
        }

        BattleWaystation(BattlePhysicsWorld world, Vector3 half, int count)
        {
            _world = world;
            _half = half;
            _feet = new Vector3[count];
            _start = new Vector3[count];
            _models = new Transform[count];
        }

        public const float GateRadius = .85f;
        public int Selected { get; private set; }
        public Vector3 Foot(int slot) => _feet[slot];
        public Vector3 Door(int index) => _doors[index];
        public bool Airborne { get; private set; }
        public bool Rescued { get; private set; }
        public int StandingAt => Airborne ? -1 :
            Vector3.Distance(_feet[Selected], _doors[0]) < GateRadius ? 0 :
            Vector3.Distance(_feet[Selected], _doors[1]) < GateRadius ? 1 : -1;

        internal Vector3 Focus => _camp + Vector3.up * 1.35f
            + Vector3.MoveTowards(Vector3.zero, _feet[Selected] - _camp, 1.5f) * .35f;

        /// <summary>二维相机平面上的拟合。保持可行的原构图，不用把场地标记钉上屏幕边缘。</summary>
        public static Vector2 FitView(Vector2 first, Vector2 second, Vector2 baseSpan, out float minimumScale)
        {
            var low = Vector2.Min(first, second) - new Vector2(GateRadius + .4f, 1.55f);
            var high = Vector2.Max(first, second) + new Vector2(GateRadius + .4f, 2.15f);
            float width = Mathf.Max(.01f, baseSpan.x);
            float height = Mathf.Max(.01f, baseSpan.y);
            minimumScale = Mathf.Max(1f, Mathf.Max((high.x - low.x) / width, (high.y - low.y) / height));
            var half = new Vector2(width, height) * (minimumScale * .5f);
            float Nearest(float min, float max, float extent)
            {
                // 恰好适配时两个边界可能只差浮点舍入。
                float left = max - extent;
                float right = min + extent;
                return left > right ? (left + right) * .5f : Mathf.Clamp(0f, left, right);
            }
            return new Vector2(Nearest(low.x, high.x, half.x), Nearest(low.y, high.y, half.y));
        }

        bool FindClearing(Vector3 right)
        {
            // 先找视野中央的两侧落脚点；中央是空洞时，按同心圈找可达实面。
            var mid = new Vector3(_world.WorldWidth * .5f, 0, _world.WorldDepth * .5f);
            for (int ring = 0; ring <= 12; ++ring)
            {
                int count = Mathf.Max(1, 8 * ring);
                for (int j = 0; j < count; ++j)
                {
                    float angle = j * 2f * Mathf.PI / count;
                    var point = mid + new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle)) * (ring * 2.4f);
                    if (!TryFloor(point, out _camp)) continue;
                    Vector3 offset = Vector3.Cross(right, Vector3.up) * .625f;
                    if (TryArrange(right) || TryArrange((right + offset).normalized)
                        || TryArrange((right - offset).normalized)) return true;
                }
            }
            return false;
        }

        bool TryArrange(Vector3 right)
        {
            Vector3 forward = Vector3.Cross(right, Vector3.up);
            for (int i = 0; i < _feet.Length; ++i)
            {
                float offset = (i - (_feet.Length - 1) / 2f) * .94f;
                if (!TryFloor(_camp + right * offset - forward * .9f, out var floor)
                    || Mathf.Abs(floor.y - _camp.y) > .8f) return false;
                _feet[i] = _start[i] = floor;
            }

            for (int side = 0; side < 2; ++side)
            {
                bool found = false;
                for (float distance = 4.5f; distance >= 2.5f && !found; distance -= 1f)
                {
                    var site = _camp + right * (side == 0 ? -distance : distance) + forward * .8f;
                    if (!TryFloor(site, out var target) || Mathf.Abs(target.y - _camp.y) > 1.8f) continue;
                    found = true;
                    foreach (var foot in _feet)
                        if (!CanReach(foot, target)) { found = false; break; }
                    if (side == 1 && found && (!CanReach(_doors[0], target) || !CanReach(target, _doors[0])))
                        found = false;
                    if (found) _doors[side] = target;
                }
                if (!found) return false;
            }
            return true;
        }

        bool TryFloor(Vector3 point, out Vector3 floor)
        {
            floor = point;
            floor.y = _world.SampleSurfaceY(point.x, point.z, out bool wet, out bool empty);
            if (wet || empty) return false;
            for (int n = 0; n < 4; n++)
            {
                Vector3 offset = (n < 2 ? Vector3.right : Vector3.forward) * (n % 2 == 0 ? .42f : -.42f);
                float height = _world.SampleSurfaceY(floor.x + offset.x, floor.z + offset.z, out wet, out empty);
                if (empty || wet || Mathf.Abs(height - floor.y) > .27f) return false;
            }
            return true;
        }

        bool CanReach(Vector3 foot, Vector3 target)
        {
            Vector3 origin = foot + Vector3.up * _half.y;
            Vector3 velocity = PointAimRules.SelectJump(_world, origin, target, _half, -1, _samples);
            return JumpRules.PredictLanding(_world, origin, velocity, _half, -1, _samples,
                out _, out var hit, out _, out _) && hit.Kind == BallisticHitKind.Floor
                && Vector3.Distance(hit.SurfacePoint, target) < .46f;
        }

        internal void Place(CrewVisualRig prefab, CrewBase source, Transform parent)
        {
            // 只复制已入库的外观，不克隆带生命值和拾取脚本的棋子。
            var original = source != null ? source.GetComponentInChildren<CrewVisualRig>(true) : null;
            var tint = new MaterialPropertyBlock();
            for (int i = 0; i < _models.Length; ++i)
            {
                var visual = Object.Instantiate(prefab, _feet[i], Quaternion.identity, parent);
                visual.name = "StationPiece" + RoguelikeRunApi.Run.Pieces[i].Id;
                _models[i] = visual.transform;
                if (original == null) continue;
                for (int part = 0; part < visual.TeamTintRenderers.Count && part < original.TeamTintRenderers.Count; ++part)
                {
                    original.TeamTintRenderers[part].GetPropertyBlock(tint);
                    visual.TeamTintRenderers[part].SetPropertyBlock(tint);
                }
            }
        }

        public bool Select(int slot)
        {
            if (Airborne || slot < 0 || slot >= _feet.Length) return false;
            Selected = slot;
            Rescued = false;
            return true;
        }

        public void Recall()
        {
            if (Airborne) return;
            Rescued = false;
            _feet[Selected] = _start[Selected];
            if (!ReferenceEquals(_models[Selected], null)) _models[Selected].position = _feet[Selected];
        }

        public bool JumpToDoor(int index) => (uint)index < 2 && Jump(_doors[index]);

        public bool JumpAt(Ray ray)
        {
            if (!_world.Raycast(ray.origin, ray.direction, 4096f, out var target, out _, out _)) return false;
            return Jump(target);
        }

        bool Jump(Vector3 target)
        {
            if (Airborne || Vector3.Distance(target, _feet[Selected]) < .3f) return false;
            _center = _feet[Selected] + Vector3.up * _half.y;
            _velocity = PointAimRules.SelectJump(_world, _center, target, _half, -1, _samples);
            _clock = 0;
            _steps = 0;
            Rescued = false;
            Airborne = true;
            return true;
        }

        public void Tick(float seconds)
        {
            if (!Airborne) return;
            _clock += seconds;
            while (Airborne && _clock >= LevelGeometry.FrameSeconds)
            {
                _clock -= LevelGeometry.FrameSeconds;
                CrewPhysicsRules.SimulateStep(_world, ref _center, ref _velocity, _half,
                    LevelGeometry.FrameSeconds, -1, out bool landed, out bool wet, out bool outside, jumping: true);
                Vector3 foot = _center - Vector3.up * _half.y;
                // 驿站只占据镜头内的小片区域；脱离范围与落水同样接回上一个安全点。
                Rescued = wet || outside || ++_steps >= _samples.Length
                    || (landed && (Vector3.Distance(foot, _camp) > 7f || Mathf.Abs(foot.y - _camp.y) > 3f));
                if (Rescued || landed)
                {
                    Airborne = false;
                    if (!Rescued) _feet[Selected] = foot;
                }
                if (!ReferenceEquals(_models[Selected], null))
                    _models[Selected].position = Airborne ? foot : _feet[Selected];
            }
        }
    }
}
