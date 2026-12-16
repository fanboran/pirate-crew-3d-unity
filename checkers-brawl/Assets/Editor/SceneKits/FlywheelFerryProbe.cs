using System;
using System.IO;
using CheckersBrawl.Battle;
using CheckersBrawl.SceneArt;
using UnityEngine;
using Object=UnityEngine.Object;

namespace CheckersBrawl.EditorTools
{
    /// <summary>每一帧都从真正的 PlayMode 读取。只向现有回合系统请求结束，绝不直接改飞行相位。</summary>
    internal sealed class FlywheelFerryProbe
    {
        const float Dt=.08f;
        readonly FlywheelFerry _ferry=Object.FindFirstObjectByType<FlywheelFerry>();
        readonly TurnManager _turns=Object.FindFirstObjectByType<TurnManager>();
        readonly BattleController _battle=Object.FindFirstObjectByType<BattleController>();
        readonly CrewBase _crew;
        Vector3 _offset;
        int _frame, _stage, _wait, _dead;
        float _focus=-15.3f;
        bool _tookOff;
        int _last=-1;

        public FlywheelFerryProbe()
        {
            Time.captureDeltaTime=Dt;
            if(_turns.CurrentTeam.Number==2) _turns.RequestEndTurn();
            for(int i=0; i<12 && (_ferry.Visible || _ferry.IsFlying); ++i) EndRound();
            if (_ferry.Visible || _ferry.IsFlying)
                throw new InvalidOperationException("飞渡号未离港");
            float distance=999;
            Vector3 start=_ferry.transform.TransformPoint(-16.15f,2.5f,-16.9f);
            foreach(var c in _battle.AllCrews)
                if (c.Alive && Vector3.Distance(c.PhysicsCenter,start)<distance)
                {
                    distance=Vector3.Distance(c.PhysicsCenter,start);
                    _crew=c;
                }
            if(distance>2) throw new InvalidOperationException("红库原始出生位被打乱："+start);
            _crew.Died+=c=>_dead++;
            Debug.Log("[Flywheel] 渡台测试开始，红库原生棋子："+_crew.CrewId);
        }

        void EndRound()
        {
            _turns.RequestEndTurn();
            _turns.RequestEndTurn();
            Physics.SyncTransforms();
        }

        void Jump()
        {
            Vector3 at=_crew.PhysicsCenter;
            var trace=new Vector3[180];
            string reason="";
            foreach(float u in new[]{0f,1.53f,-1.53f,2.17f,-2.17f})
            foreach(float v in new[]{0f,.76f,1.29f,-.76f})
            {
                Vector3 dest=_ferry.Top+Vector3.up*_crew.WorldHalfExtents.y+
                    _ferry.transform.TransformVector(u,0,v);
                JumpRules.ClampTarget(at,dest,out bool clamped);
                if(clamped) continue;
                Vector3 launch=JumpRules.LaunchVelocity(at,dest);
                bool predicted=JumpRules.PredictLanding(_battle.PhysicsWorld,at,launch,_crew.WorldHalfExtents,
                    _crew.CrewId,trace,out _,out var hit,out _,out _);
                if(predicted && hit.Kind==BallisticHitKind.Floor &&
                    Physics.Raycast(hit.Point,Vector3.down,out var support,_crew.WorldHalfExtents.y+.18f,
                        BattleLayers.TerrainMask,QueryTriggerInteraction.Ignore) &&
                    support.collider.transform.parent==_ferry.deck)
                {
                    Debug.Log("[Flywheel] 预计乘客着陆 "+hit.Point+" 目标 "+dest);
                    _crew.ApplyLaunchVelocity(launch);
                    _crew.MarkThrowSelf();
                    _tookOff=true;
                    return;
                }
                reason+=dest+" / "+hit.Kind+" @ "+hit.Point+"; ";
            }
            throw new InvalidOperationException("从实际红库出生位不能跳上渡台："+at+" 到 "+reason);
        }

        public bool Tick(Camera main,Vector3 center,string folder)
        {
            if(_frame>290) throw new TimeoutException("渡台循环未完成，阶段 "+_stage+" "+_ferry.StopIndex);
            if(_frame==0)
            {
                Directory.CreateDirectory(Path.Combine(folder,"motionFerry"));
                Directory.CreateDirectory(Path.Combine(folder,"motionFerryMap"));
            }
            Vector3 local=_ferry.deck.localPosition;
            float goal=Mathf.Clamp(local.x,-15.3f,23.65f);
            _focus=Mathf.MoveTowards(_focus,goal,.98f);
            float y=Mathf.Clamp(local.z,-28.61f,-22.7f)+2.56f;
            void Shot(string id,float size,float x,float v) =>
                FlywheelCapture.Shot(main,center,id,x,v,5.6f,30,45,size,1920,1080);
            Shot(Path.Combine("motionFerry","frame_"+_frame.ToString("D4")),9.16f,_focus,y);
            FlywheelCapture.Shot(main,center,Path.Combine("motionFerryMap","frame_"+_frame.ToString("D4")),
                0,0,8.5f,30,45,24.2f,2560,1440);
            int fn=_frame++;
            if(_stage==0 && fn==4)
            {
                for(int i=0;i<3 && !_ferry.Visible;i++) EndRound();
                if(!_ferry.IsFlying || _ferry.StopIndex!=0) throw new InvalidOperationException("没有真实进场");
                _stage=1;
            }
            if (_stage==1 && !_ferry.IsFlying)
            {
                if(++_wait==3)
                {
                    Jump();
                    _stage=2;
                    _wait=0;
                }
            }
            if(_stage==2 && _tookOff && _ferry.Aboard(_crew))
            {
                _offset=_crew.PhysicsCenter-_ferry.Top;
                _stage=3;
                Debug.Log("[Flywheel] 红库原生棋子实跳上机："+_crew.PhysicsCenter);
            }
            if(_stage==3)
            {
                if (!_crew.Alive || !_ferry.Aboard(_crew) ||
                    (_crew.PhysicsCenter-_ferry.Top-_offset).sqrMagnitude>.01f)
                    throw new InvalidOperationException("飞行中丢失乘客，帧 "+fn+" "+_crew.PhysicsCenter+
                        " 顶板 "+_ferry.Top+" 接地 "+_crew.IsGrounded);
                if(!_ferry.IsFlying && _ferry.StopIndex!=_last)
                {
                    _last=_ferry.StopIndex;
                    Debug.Log("[Flywheel] 渡台停靠 "+_last+" 乘客 "+_crew.PhysicsCenter+" 余轮 "+_ferry.RoundsLeft);
                    Shot("ferry-stop"+_last,7.45f,local.x,local.z+1.34f);
                    Shot("ferry-player"+_last,main.orthographicSize,local.x,local.z+.62f);
                    if(_last==1)
                        FlywheelCapture.Shot(main,center,"ferry-map",0,0,8.5f,30,45,24.20f,3840,2160);
                }
                if(!_ferry.IsFlying && ++_wait>=7)
                {
                    _wait=0;
                    if (_ferry.RoundsLeft==1)
                    {
                        Shot("ferry-last",7.45f,local.x,local.z+1.34f);
                        _stage=4;
                    }
                    EndRound();
                }
            }
            if(_stage==4 && !_ferry.IsFlying)
            {
                if (_crew.Alive || _dead!=1 || _ferry.Visible || _last!=3)
                    throw new InvalidOperationException("未正确离场或重复结算："+_dead);
                if (++_wait>=5)
                {
                    Debug.Log("[Flywheel] 四站同乘、离场淘汰一次，开始等下一班");
                    EndRound();
                    if(_ferry.Visible) throw new InvalidOperationException("应有完整无机轮");
                    EndRound();
                    if(!_ferry.Visible || !_ferry.IsFlying || _ferry.StopIndex!=0)
                        throw new InvalidOperationException("第二班未到");
                    _focus=-15.3f;
                    _stage=5;
                    _wait=0;
                }
            }
            if (_stage!=5 || _ferry.IsFlying || ++_wait<7) return false;
            if(_ferry.HasPassenger || _dead!=1 || !_ferry.Visible || _ferry.StopIndex!=0 ||
                !Physics.Raycast(_ferry.Top+Vector3.up,Vector3.down,out var h,1.2f,
                    BattleLayers.TerrainMask,QueryTriggerInteraction.Ignore) || h.collider.transform.parent!=_ferry.deck)
                throw new InvalidOperationException("第二班残留乘客或无真实站面");
            var times=new string[_frame];
            for(int i=0;i<_frame;i++) times[i]=i+" "+(i*Dt).ToString("F3",System.Globalization.CultureInfo.InvariantCulture);
            File.WriteAllLines(Path.Combine(folder,"motionFerry","frames.txt"),times);
            File.WriteAllLines(Path.Combine(folder,"motionFerryMap","frames.txt"),times);
            Debug.Log("[Flywheel] 第二班空车、地形恢复，实机循环通过，共 "+_frame+" 帧");
            return true;
        }
    }
}
