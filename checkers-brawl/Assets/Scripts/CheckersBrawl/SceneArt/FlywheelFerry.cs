using System.Collections.Generic;
using CheckersBrawl.Battle;
using UnityEngine;

namespace CheckersBrawl.SceneArt
{
    /// <summary>
    /// 外海的可选渡台。双方都行动过才算一轮，每站等两轮，最后两轮警示。
    /// 只移动这张地图的真实地形代理和脚下确实有支撑的棋子。主路、回合和胜负规则不依赖它。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class FlywheelFerry : MonoBehaviour
    {
        public Transform deck, cabin, go, last;
        public Transform[] fans;
        const int LastRound=8, Period=10;
        const float Duration=1.42f;
        // 与静态甲板分开的一条水道；第一站直接取模型原点。X / 高度 / Y 是套件本地坐标。
        readonly Vector3[] _route={
            default, new Vector3(.70f,5.68f,-28.72f),
            new Vector3(11.65f,5.68f,-24.15f),new Vector3(23.65f,5.68f,-22.70f)
        };
        readonly List<CrewBase> _riders = new List<CrewBase>(8);
        readonly Vector3[] _arms=new Vector3[4];
        readonly Quaternion[] _rest=new Quaternion[4];
        static readonly string[] Names={"红库","放线盘","蓝盘","交付台"};
        BattleController _battle;
        TurnManager _turns;
        MeshCollider _surface;
        Vector3 _from, _to;
        int _round;
        float _seconds=Duration, _angle;

        public int StopIndex => _round>=1 && _round<=LastRound ? (_round-1)/2 : -1;
        public int RoundsLeft => StopIndex<0 ? 0 : LastRound+1-_round;
        public int UntilMove => StopIndex<0 ? 0 : 2-(_round-1)%2;
        public bool IsFlying => _seconds<Duration;
        public bool Visible => deck.gameObject.activeSelf;
        public bool LastCall => RoundsLeft==1 || RoundsLeft==2;
        public string Destination => StopIndex<0 ? "离场" : LastCall ? "离场" : Names[StopIndex+1];
        public string CurrentStop => StopIndex<0 ? "离场" : Names[StopIndex];
        public Vector3 Top => deck.position;
        public bool HasPassenger
        {
            get
            {
                if (_battle==null || !Visible) return false;
                foreach(var c in _battle.AllCrews) if (Aboard(c)) return true;
                return false;
            }
        }

        void Awake()
        {
            _route[0]=deck.localPosition;
            for(int i=0;i<fans.Length;i++)
            {
                _arms[i]=fans[i].localPosition-deck.localPosition;
                _rest[i]=fans[i].localRotation;
            }
            Show(false);
        }

        void Start()
        {
            _battle=transform.root.GetComponentInChildren<BattleController>(true);
            _turns=transform.root.GetComponentInChildren<TurnManager>(true);
            _surface=deck.GetComponentInChildren<MeshCollider>(true);
            if(_battle==null || _turns==null || _surface==null) return;
            _turns.TurnEnded+=OnTurnEnded;
            gameObject.AddComponent<FlywheelFerryNotice>().Bind(this);
        }

        void OnDestroy()
        {
            if (_turns!=null) _turns.TurnEnded-=OnTurnEnded;
        }

        void Show(bool on)
        {
            deck.gameObject.SetActive(on);
            cabin.gameObject.SetActive(on);
            foreach(var fan in fans) fan.gameObject.SetActive(on);
            go.gameObject.SetActive(on && !LastCall);
            last.gameObject.SetActive(on && LastCall);
        }

        public bool Aboard(CrewBase c)
        {
            if (_surface==null || !_surface.enabled || !Visible ||
                c==null || !c.Alive || !c.IsGrounded || c.IsJumping || c.IsBlastKnockback) return false;
            Vector3 h=c.WorldHalfExtents;
            Vector3 foot=c.PhysicsCenter-Vector3.up*h.y;
            if (Mathf.Abs(foot.y-deck.position.y)>.11f) return false;
            // 刚好踩在切角上时，中心射线可能落空，用与支撑判定同宽的脚盒。
            h.y=.017f;
            return Physics.BoxCast(foot+Vector3.up*.14f,h,Vector3.down,out var contact,
                Quaternion.identity,.26f,BattleLayers.TerrainMask,QueryTriggerInteraction.Ignore)
                && contact.collider==_surface && contact.normal.y>.5f;
        }

        void OnTurnEnded(int team)
        {
            if (!isActiveAndEnabled || _battle.IsMatchOver) return;
            // 玩家快速连跳回合时，先落到已经承诺的站点，再调下一班。
            if (IsFlying) Advance(Duration);
            if (team!=2) return;
            _round=(_round+1)%Period;
            if (_round==0) return;
            if (_round==LastRound+1)
            {
                _riders.Clear();
                foreach(var c in _battle.AllCrews) if (Aboard(c)) _riders.Add(c);
                // 所有留乘棋子一起结算，最后再判胜负，避免同船双方都只剩一人时先后手偏差。
                foreach(var rider in _riders) rider.Kill();
                _battle.SyncPhysicsObstacles(true);
                _battle.CheckMatchOver();
                _surface.enabled=false;
                _from=deck.localPosition;
                _to=new Vector3(53,15,-41);
            }
            else if (_round==1)
            {
                _from=new Vector3(-49,12,-38);
                _to=_route[0];
                _surface.enabled=false;
                Show(true);
                Place(_from);
            }
            else if (_round%2==1)
            {
                _from=deck.localPosition;
                _to=_route[StopIndex];
                Show(true);
            }
            else return;
            _seconds=0;
        }

        void Place(Vector3 p)
        {
            deck.localPosition=cabin.localPosition=go.localPosition=last.localPosition=p;
            for(int i=0;i<fans.Length;i++) fans[i].localPosition=p+_arms[i];
        }

        void FixedUpdate()
        {
            if (!Visible || BattlePause.IsPaused) return;
            if (IsFlying) Advance(Mathf.Min(Duration,_seconds+Time.fixedDeltaTime));
        }

        void Update()
        {
            if (!Visible || BattlePause.IsPaused) return;
            _angle=Mathf.Repeat(_angle+Time.deltaTime*(IsFlying ? 497f : 319f),360f);
            for(int i=0;i<fans.Length;++i)
                fans[i].localRotation=Quaternion.AngleAxis(i==0 || i==3 ? _angle : -_angle,Vector3.up)*_rest[i];
            // 最后两轮：先常红，最后一轮交替闪烁。不会用绿灯提示离场。
            last.gameObject.SetActive(StopIndex<0 || (LastCall &&
                (RoundsLeft>1 || Mathf.Repeat(Time.time,.72f)<.50f)));
        }

        void Advance(float elapsed)
        {
            _seconds=elapsed;
            bool leaving=_round>LastRound;
            if(!leaving)
            {
                _riders.Clear();
                if (_round>1)
                    foreach(var c in _battle.AllCrews) if(Aboard(c)) _riders.Add(c);
            }
            Vector3 p=Vector3.Lerp(_from,_to,Mathf.SmoothStep(0,1,_seconds/Duration));
            Vector3 delta=transform.TransformVector(p-deck.localPosition);
            Place(p);
            foreach(var c in _riders)
            {
                if(c==null) continue;
                c.transform.position+=delta;
                if(c.Body!=null) c.Body.position=c.transform.position;
            }
            if(!IsFlying)
            {
                if(leaving) Show(false);
                _surface.enabled=!leaving;
                _riders.Clear();
            }
            Physics.SyncTransforms();
            _battle.SyncPhysicsObstacles(true);
        }
    }
}
