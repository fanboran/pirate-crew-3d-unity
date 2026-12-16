using System;
using System.Collections.Generic;
using UnityEngine;

namespace CheckersBrawl.Battle
{
    /// <summary>正式战斗的动态补给箱。棋子统一跑确定性步进，不能只挂 PhysX 触发器等待穿过。</summary>
    [DefaultExecutionOrder(350)]
    [DisallowMultipleComponent]
    public sealed class SupplyCrateBody : MonoBehaviour, IDisposable
    {
        const float LandingSkin = .009f;
        static readonly Vector3 CeramicHalf = new Vector3(.66f, .62f, .66f);
        static readonly Vector3 MatrixHalf = new Vector3(.80f, .285f, .80f);
        static readonly Vector3 IceHalf = new Vector3(.97f, .41f, .83f);

        readonly Dictionary<int, Vector3> _previousCrew = new Dictionary<int, Vector3>(8);
        readonly List<CrewBase> _stepCrew = new List<CrewBase>(8);
        readonly List<SupplyCrateMotion.PawnStep> _stepPawn = new List<SupplyCrateMotion.PawnStep>(8);
        BattleController _battle;
        SupplyCrateMotion _motion;
        Action<CrewBase> _onTouch;
        Action _onOutOfBounds;
        bool _claimed;
        bool _disposed;
        Vector3 _previousBox;

        /// <summary>不插值的世界空间物理中心（触箱和爆炸的真源）。</summary>
        public Vector3 Position => _motion != null ? _motion.Position : transform.position;
        public Vector3 Velocity => _motion != null ? _motion.Velocity : Vector3.zero;

        /// <summary>以箱底心为原点跟随视觉，不要使用带半高的物理中心。</summary>
        public Vector3 Floor => Position - Vector3.up * HalfExtents.y;
        public Vector3 HalfExtents => _motion != null ? _motion.HalfExtents : Vector3.zero;
        public bool IsSettled => _motion != null && _motion.IsSettled;

        /// <summary>仅表现用的两步间插值位置；首次触达、领奖或离场逻辑应读取 <see cref="Floor"/>。</summary>
        public Vector3 VisualFloor
        {
            get
            {
                if (_motion == null) return Floor;
                float step = Mathf.Max(.001f, Time.fixedDeltaTime);
                float blend = Mathf.Clamp01((Time.time - Time.fixedTime) / step);
                return Vector3.Lerp(_previousBox, Position, blend) - Vector3.up * HalfExtents.y;
            }
        }

        /// <summary>闭合舱体的保守包络（米）；盖片展开属于表现，不把它变成新的占地障碍。</summary>
        public static Vector3 HalfExtentsForLevel(int levelNumber)
        {
            // Blender airdrop_shapes 各 Ready 外缘，含默认取向后的外接盒。
            switch (levelNumber)
            {
                case 6: return IceHalf;
                case 7:
                case 9: return MatrixHalf;
                default: return CeramicHalf;
            }
        }

        /// <summary>在已经选好的落点组装实体；若当前位置被棋子占住就贴邻落地，或从其上方实际落下。</summary>
        public static SupplyCrateBody Spawn(BattleController battle, Vector3 floor,
            Action<CrewBase> onTouch, Action onOutOfBounds)
        {
            if (battle == null)
                return null;
            Vector3 half = HalfExtentsForLevel(battle.LevelNumber);
            BattlePhysicsWorld world = battle.PhysicsWorld;
            if (!TryChooseSpawn(battle, world, floor, half, out Vector3 safeCenter))
                return null;

            var host = new GameObject(nameof(SupplyCrateBody));
            host.transform.SetParent(battle.transform, false);
            host.transform.position = safeCenter;
            var crate = host.AddComponent<SupplyCrateBody>();
            crate._battle = battle;
            crate._previousBox = safeCenter;
            crate._motion = new SupplyCrateMotion(safeCenter, half);
            crate._onTouch = onTouch;
            crate._onOutOfBounds = onOutOfBounds;
            foreach (CrewBase pawn in battle.AllCrews)
                if (pawn != null && pawn.Alive)
                    crate._previousCrew[pawn.CrewId] = pawn.PhysicsCenter;
            return crate;
        }

        public void ApplyExplosion(Vector3 origin, float radius, float maxDamage)
        {
            if (!_disposed)
                _motion?.ApplyExplosion(origin, radius, maxDamage);
        }

        public void Dispose()
        {
            if (_disposed)
                return;
            _disposed = true;
            _onTouch = null;
            _onOutOfBounds = null;
            enabled = false;
            Destroy(gameObject);
        }

        void FixedUpdate()
        {
            if (_disposed || _battle == null || _motion == null)
                return;

            _stepCrew.Clear();
            _stepPawn.Clear();
            foreach (CrewBase pawn in _battle.AllCrews)
            {
                if (pawn == null || !pawn.Alive)
                    continue;
                Vector3 to = pawn.PhysicsCenter;
                if (!_previousCrew.TryGetValue(pawn.CrewId, out Vector3 from))
                    from = to;
                _stepCrew.Add(pawn);
                _stepPawn.Add(new SupplyCrateMotion.PawnStep(pawn.CrewId, from, to, pawn.WorldHalfExtents));
            }

            _previousBox = Position;
            float dt = Time.fixedDeltaTime > 0f ? Time.fixedDeltaTime : LevelGeometry.FrameSeconds;
            var result = _motion.Step(_battle.PhysicsWorld, dt, _stepPawn);
            transform.position = Position;

            CrewBase winner = null;
            bool movedCrew = false;
            _previousCrew.Clear();
            for (int i = 0; i < _stepCrew.Count; i++)
            {
                CrewBase pawn = _stepCrew[i];
                var step = _stepPawn[i];
                if (step.Id == result.FirstCrewId)
                    winner = pawn;

                Vector3 nudge = step.Resolved - step.To;
                if (nudge.sqrMagnitude > .000001f)
                {
                    // CrewBase 的下一步从实际根坐标读回；同步它的运动学刚体，不在地形层新增站面。
                    Vector3 root = pawn.transform.position + nudge;
                    if (pawn.Body != null)
                        pawn.Body.position = root;
                    pawn.transform.position = root;
                    movedCrew = true;
                }
                Vector3 impulse = step.VelocityDelta;
                if (pawn.IsGrounded && impulse.y < 0f)
                    impulse.y = 0f;
                if (impulse.sqrMagnitude > .0075f)
                    pawn.ApplyImpulseDelta(impulse, reportPushOnly: true);
                _previousCrew[step.Id] = pawn.PhysicsCenter;
            }
            if (movedCrew)
            {
                Physics.SyncTransforms();
                _battle.SyncPhysicsObstacles(force: true);
            }

            // 同一物理步先将首个真实接触交给业务锁奖，然后才通知箱已出界。
            // 对回调重入安全：解锁/领奖过程中 Dispose 可以在这里同步发生。
            if (!_claimed && winner != null)
            {
                _claimed = true;
                var touch = _onTouch;
                _onTouch = null;
                touch?.Invoke(winner);
            }
            if (result.Exited && !_disposed)
            {
                var outOfBounds = _onOutOfBounds;
                _onOutOfBounds = null;
                try { outOfBounds?.Invoke(); }
                finally { Dispose(); }
            }
        }

        static bool TryChooseSpawn(BattleController battle, BattlePhysicsWorld world, Vector3 floor,
            Vector3 half, out Vector3 center)
        {
            Vector3 Preferred(Vector3 p) => p + Vector3.up * (half.y + LandingSkin);
            center = Preferred(floor);
            if (Vacant(battle, world, center, half))
                return true;

            // 仍使用提案站面附近的真实支撑，不因为棋子恰好走过就把箱跨平台挪到另一层。
            for (int ring = 1; ring <= 4; ring++)
            for (int i = 0; i < 8; i++)
            {
                float angle = i * (Mathf.PI * .25f);
                float radius = ring * .28f;
                Vector3 adjacent = floor + radius * new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                if (world.TerrainCollision == null ||
                    !world.TerrainCollision.SampleTopY(adjacent.x, adjacent.z, floor.y + .22f, out float y)
                    || Mathf.Abs(y - floor.y) > .22f || y <= world.WaterWorldY)
                    continue;
                adjacent.y = y;
                Vector3 test = Preferred(adjacent);
                if (Vacant(battle, world, test, half))
                {
                    center = test;
                    return true;
                }
            }

            // 小台面没有横向位置时，从真正分离开的上方释放；不凭空复位/击退台面上的单位。
            for (int i = 1; i <= 24; i++)
            {
                Vector3 test = center + Vector3.up * (i * .16f);
                if (Vacant(battle, world, test, half))
                {
                    center = test;
                    return true;
                }
            }
            return false;
        }

        static bool Vacant(BattleController battle, BattlePhysicsWorld world, Vector3 center, Vector3 half)
        {
            if (CrewPhysicsRules.IsOutOfBounds(center, world.WorldWidth, world.WorldDepth, world.WaterWorldY) ||
                center.y - half.y < world.WaterWorldY)
                return false;
            // 略收查询外皮，允许站面接触但不准穿墙出生。
            if (Physics.CheckBox(center, half - Vector3.one * .002f, Quaternion.identity,
                    BattleLayers.TerrainMask, QueryTriggerInteraction.Ignore))
                return false;

            foreach (CrewBase pawn in battle.AllCrews)
                if (pawn != null && pawn.Alive && SupplyCrateMotion.OverlapNormal(
                    center - pawn.PhysicsCenter, half + pawn.WorldHalfExtents + Vector3.one * LandingSkin,
                    out _))
                    return false;

            foreach (PhysicsObstacle obs in world.Obstacles)
                if (!obs.IsCrew && SupplyCrateMotion.OverlapNormal(
                    center - (obs.Min + obs.Max) * .5f,
                    half + (obs.Max - obs.Min) * .5f + Vector3.one * LandingSkin, out _))
                    return false;
            return true;
        }
    }
}
