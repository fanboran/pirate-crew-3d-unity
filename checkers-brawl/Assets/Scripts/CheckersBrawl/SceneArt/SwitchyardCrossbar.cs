using System;
using System.Collections.Generic;
using CheckersBrawl.Battle;
using UnityEngine;

namespace CheckersBrawl.SceneArt
{
    /// <summary>偶数相位接通南北两段横弦，奇数相位接通东西两段纵弦。切换只在完整一轮的边界发生。</summary>
    [DisallowMultipleComponent]
    public sealed class SwitchyardCrossbar : MonoBehaviour
    {
        [Serializable]
        public sealed class Port
        {
            public int phase;
            public MeshRenderer plate;
            public GameObject conduit;
            public GameObject idle;
            public GameObject retained;

            public void Set(bool live, bool latched)
            {
                plate.gameObject.SetActive(live);
                conduit.SetActive(live);
                idle.SetActive(!live);
                retained.SetActive(latched);
            }

            // 占位按实际盒子，而非中心点；贴边的棋子或常驻物也必须有支撑。
            public bool Occupied(IReadOnlyList<PhysicsObstacle> objects)
            {
                if (!plate.gameObject.activeSelf) return false;
                var bounds = plate.bounds;
                bounds.Expand(new Vector3(.20f,.34f,.20f));
                foreach (var obj in objects)
                {
                    var box = new Bounds((obj.Min+obj.Max)*.5f, obj.Max-obj.Min);
                    if (bounds.Intersects(box)) return true;
                }
                return false;
            }
        }

        public Port[] ports;
        public int Phase { get; private set; }
        BattleController _battle;
        TurnManager _turns;
        SwitchyardSignal _signal;

        void Start()
        {
            _signal = GetComponent<SwitchyardSignal>();
            _battle = FindFirstObjectByType<BattleController>();
            _turns = FindFirstObjectByType<TurnManager>();
            if (_battle == null || _turns == null) return;
            _turns.TurnStarted += AtTurnStart;
            AtTurnStart(1);
        }

        void OnDestroy()
        {
            if (_turns != null) _turns.TurnStarted -= AtTurnStart;
        }

        void AtTurnStart(int team)
        {
            if (team != 1 || _battle == null || !isActiveAndEnabled) return;
            int phase = Mathf.Max(0,_battle.GetTeam(0).TotalTurnsTaken - 1) % 2;
            if (Phase == phase) return;
            Phase = phase;
            _battle.SyncPhysicsObstacles(true);
            var occupied = _battle.PhysicsWorld.Obstacles;
            foreach (Port port in ports)
            {
                bool scheduled = port.phase == phase;
                bool latched = !scheduled && port.Occupied(occupied);
                port.Set(scheduled || latched, latched);
            }
            Physics.SyncTransforms();
            if (_signal != null) _signal.OnRerouted(phase);
        }
    }
}
