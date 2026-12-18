using System;
using System.Collections.Generic;
using CheckersBrawl.Battle;
using UnityEngine;

namespace CheckersBrawl.SceneArt
{
    /// <summary>
    /// 轮到一队收工时，他们站稳在辊道上的棋子向前走一个箭头。轨道本身始终存在。
    /// 只带完整落在带面内的棋子；前方有人、常驻物或到了卸货口，不把人挤出边缘。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class FlywheelTransfer : MonoBehaviour
    {
        [Serializable]
        public sealed class Line
        {
            public MeshRenderer floor;
            public Transform chain;
            public Transform lights;
            public Transform treads;
            public Vector3 localDirection;
            public float step;
            [NonSerialized] public Vector3 rest, slatRest;

            public Vector3 Direction => floor.transform.parent.TransformDirection(localDirection).normalized;

            public bool Inside(Vector3 center, Vector3 half)
            {
                var b = floor.bounds;
                return Mathf.Abs(center.y-half.y-b.max.y) <= .09f &&
                    center.x-half.x >= b.min.x+.51f && center.x+half.x <= b.max.x-.51f &&
                    center.z-half.z >= b.min.z+.51f && center.z+half.z <= b.max.z-.51f;
            }
        }

        public Line[] lines;
        const float ShiftSeconds = .54f;
        readonly List<(CrewBase crew, Line line, Vector3 from)> _travel =
            new List<(CrewBase crew, Line line, Vector3 from)>();
        BattleController _battle;
        TurnManager _turns;
        float _elapsed = ShiftSeconds;

        void Start()
        {
            foreach (var line in lines)
            {
                line.rest = line.chain.localPosition;
                line.slatRest = line.treads.localPosition;
            }
            _battle = transform.root.GetComponentInChildren<BattleController>(true);
            _turns = transform.root.GetComponentInChildren<TurnManager>(true);
            if (_battle != null && _turns != null) _turns.TurnEnded += Dispatch;
        }

        void OnDestroy()
        {
            if (_turns != null) _turns.TurnEnded -= Dispatch;
        }

        public static bool PathClear(Vector3 start, Vector3 end, Vector3 half, int id,
            IReadOnlyList<PhysicsObstacle> obstacles)
        {
            // 两条辊道严格平行世界轴，因此扫掠盒就是两个端点盒的并集外包络。
            Vector3 lo = Vector3.Min(start,end) - half - Vector3.one*.02f;
            Vector3 hi = Vector3.Max(start,end) + half + Vector3.one*.02f;
            for (int i=0; i<obstacles.Count; ++i)
            {
                var obj=obstacles[i];
                if (obj.IsCrew && obj.Id==id) continue;
                if (obj.Min.x<=hi.x && obj.Max.x>=lo.x && obj.Min.y<=hi.y &&
                    obj.Max.y>=lo.y && obj.Min.z<=hi.z && obj.Max.z>=lo.z) return false;
            }
            return true;
        }

        static bool Resting(CrewBase c) => c != null && c.Alive && c.IsGrounded &&
            !c.IsJumping && !c.IsBlastKnockback && !c.IsMoving();

        void Dispatch(int team)
        {
            if (!isActiveAndEnabled || _battle.IsMatchOver) return;
            // 快速连续跳过回合：先结清上一次合法的行程，再按此刻真实占用判定。
            if (_elapsed < ShiftSeconds) Advance(ShiftSeconds);
            _battle.SyncPhysicsObstacles(true);
            foreach (var c in _battle.AllCrews)
            {
                if (c.TeamNumber != team || !Resting(c)) continue;
                Vector3 start=c.PhysicsCenter, half=c.WorldHalfExtents;
                foreach (var l in lines)
                {
                    if (!l.Inside(start,half)) continue;
                    Vector3 end=start+l.Direction*l.step;
                    if (l.Inside(end,half) && PathClear(start,end,half,c.CrewId,_battle.PhysicsWorld.Obstacles))
                        _travel.Add((c,l,start));
                    break;
                }
            }
            _elapsed=0;
        }

        void FixedUpdate()
        {
            if (_elapsed<ShiftSeconds && !BattlePause.IsPaused)
                Advance(Mathf.Min(_elapsed+Time.fixedDeltaTime,ShiftSeconds));
        }

        void Advance(float time)
        {
            float last = Mathf.SmoothStep(0f,1f,_elapsed/ShiftSeconds);
            _elapsed=time;
            float t = Mathf.SmoothStep(0f,1f,time/ShiftSeconds);
            foreach (var l in lines)
            {
                // 一格是十片。只有压在护盖下的首尾片做回卷，方向标固定在读图坐标上。
                float travel = time>=ShiftSeconds ? 0f : Mathf.Repeat(t*l.step,.55f);
                l.treads.localPosition=l.slatRest+l.localDirection*travel;
                l.chain.localPosition=l.rest+l.localDirection*(Mathf.Sin(t*Mathf.PI)*.87f);
                l.lights.gameObject.SetActive(time>=ShiftSeconds || Mathf.FloorToInt(time*12)%2==0);
            }
            if (_travel.Count==0) return;
            _battle.SyncPhysicsObstacles(true);
            for (int i=_travel.Count-1; i>=0; --i)
            {
                var (c,l,from)=_travel[i];
                Vector3 delta=l.Direction*l.step;
                var next=from+t*delta;
                if (!Resting(c) || (from+last*delta-c.PhysicsCenter).sqrMagnitude>.02f ||
                    !l.Inside(c.PhysicsCenter,c.WorldHalfExtents) ||
                    !PathClear(c.PhysicsCenter,next,c.WorldHalfExtents,c.CrewId,_battle.PhysicsWorld.Obstacles))
                {
                    _travel.RemoveAt(i);
                    continue;
                }
                c.transform.position += delta*(t-last);
                if (c.Body!=null) c.Body.position=c.transform.position;
            }
            Physics.SyncTransforms();
            _battle.SyncPhysicsObstacles(true);
            if (time>=ShiftSeconds) _travel.Clear();
        }
    }
}
