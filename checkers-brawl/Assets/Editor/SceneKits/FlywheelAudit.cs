using System;
using System.Collections.Generic;
using CheckersBrawl.Battle;
using CheckersBrawl.Battle.Terrain;
using CheckersBrawl.SceneArt;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CheckersBrawl.EditorTools
{
    /// <summary>在实际场景、真实棋子尺寸上核对往返，不以平面中心距当作接通。</summary>
    static class FlywheelAudit
    {
        static IEnumerable<Vector2> Fractions
        {
            get
            {
                foreach(float f in new[] {0,.49f,.82f}) yield return new Vector2(f,f);
                foreach(float f in new[] {.23f,.41f,.63f,.77f,.89f})
                foreach(float g in new[] {.36f,.69f,.82f})
                    yield return new Vector2(f,g);
            }
        }

        public static void Routes(BattleController controller)
        {
            Physics.SyncTransforms();
            var world = new BattlePhysicsWorld();
            var live = controller.PhysicsWorld;
            world.Configure(new SceneTerrainCollision(BattleLayers.TerrainMask), live.WaterWorldY,
                live.WorldWidth, live.WorldDepth);
            var half = controller.AllCrews[0].WorldHalfExtents;
            var perDeck = new Dictionary<string,List<Vector3>>();
            var mask = BattleLayers.TerrainMask;
            const QueryTriggerInteraction Ignore = QueryTriggerInteraction.Ignore;
            foreach(var marker in Object.FindObjectsOfType<TerrainSurfaceMarker>())
            {
                if (!marker.name.StartsWith("Deck_",StringComparison.Ordinal)) continue;
                var b = marker.GetComponentInChildren<MeshCollider>().bounds;
                var choices = new List<Vector3>();
                bool Clear(Vector3 p)
                {
                    if (!Physics.Raycast(p+Vector3.up*.11f,Vector3.down,out var hit,.22f,mask,Ignore))
                        return false;
                    return hit.collider.transform.parent==marker.transform;
                }
                // 扩宽的工位不能只看对角线：一端靠近边缘时，另一轴往往要避开箱角。
                foreach(var span in Fractions)
                for(int i=-1;i<=1;i++)
                for(int j=-1;j<=1;j++)
                {
                    if (span.x==0 ? i!=0 || j!=0 : i==0 && j==0) continue;
                    Vector3 p=new Vector3(b.center.x+span.x*b.extents.x*i,b.max.y,b.center.z+span.y*b.extents.z*j);
                    if(choices.Contains(p+Vector3.up*(half.y+.005f))) continue;
                    Vector3 corner=new Vector3(half.x+.07f,0,half.z+.07f);
                    if (!Clear(p) || !Clear(p+corner) || !Clear(p-corner)) continue;
                    corner.x = -corner.x;
                    if (!Clear(p+corner) || !Clear(p-corner)) continue;
                    p.y+=half.y+.005f;
                    if (Physics.CheckBox(p+Vector3.up*.045f,half,Quaternion.identity,mask,Ignore)) continue;
                    choices.Add(p);
                }
                if (choices.Count==0) throw new InvalidOperationException("找不到站稳位置："+marker.name);
                perDeck.Add(marker.name,choices);
            }
            var keys = new List<string>(perDeck.Keys);
            int size=keys.Count;
            if (size<2) throw new InvalidOperationException("承重甲板加载不完整");
            var connected=new bool[size,size];
            var samples=new Vector3[260];
            int tries=0;
            bool Fly(Vector3 a,Vector3 b,string name)
            {
                tries++;
                if (!JumpRules.PredictLanding(world,a,JumpRules.LaunchVelocity(a,b),half,-1,
                        samples,out _,out var land,out _,out _)) return false;
                if (land.Kind!=BallisticHitKind.Floor || (land.Point-b).sqrMagnitude>.45f*.45f)
                    return false;
                return Physics.Raycast(land.Point,Vector3.down,out var hit,half.y+.15f,mask,Ignore)
                    && hit.collider.transform.parent.name==name;
            }
            bool Cross(string from,string to)
            {
                foreach(var a in perDeck[from])
                foreach(var b in perDeck[to])
                {
                    JumpRules.ClampTarget(a,b,out bool clamped);
                    if (!clamped && Fly(a,b,to) && Fly(b,a,from)) return true;
                }
                return false;
            }
            int links=0;
            for (int i=0;i<size;i++)
            for (int j=i+1;j<size;j++)
            {
                if (!Cross(keys[i],keys[j])) continue;
                connected[i,j]=connected[j,i]=true;
                links++;
            }
            // 关键分流口须实跳双向成立，不能仅凭新增边抵消原线路的丢失。
            foreach(string pair in ("Scanner/Winch Pack/Winch Sensor/Turntable RollOut/Turntable " +
                "RollIn/Turntable Dies/Turntable Outrigger/Stock Operator/Stock Cable/Stock Receipt/Spool " +
                "Freight/Spool Elbow/Spool Kiln/Sensor Gallery/Sensor Bed/Sensor Gauge/Scanner Packer/RollOut " +
                "Outrigger/RollOut Elbow/RollOut Dies/RollOut Pack/RollIn Kiln/RollIn Gauge/RollIn Elbow/RollIn " +
                "Packer/Receipt Outrigger/Packer Cable/Packer Elbow/Pack Chiller/Pack Cable/Outrigger " +
                "Hammer/Operator Dies/Operator Bed/Kiln Hammer/Hoist Gallery/Hoist Bed/Hoist Dies/Gallery " +
                "Bed/Gallery Chiller/Freight Chiller/Elbow").Split(' '))
            {
                var ends=pair.Split('/');
                int a=keys.IndexOf("Deck_"+ends[0]),b=keys.IndexOf("Deck_"+ends[1]);
                if(a<0 || b<0 || !connected[a,b])
                    throw new InvalidOperationException("原有双向跳线断开："+pair);
            }
            int minimum=size, cut=0;
            for(int omit=-1;omit<size;omit++)
            {
                var seen=new HashSet<int>();
                var queue=new Queue<int>();
                queue.Enqueue(omit==0?1:0);
                while(queue.Count>0)
                {
                    var i=queue.Dequeue();
                    if (!seen.Add(i)) continue;
                    int exits=0;
                    for(int j=0;j<size;j++)
                    {
                        if (!connected[i,j]) continue;
                        exits++;
                        if (j!=omit && !seen.Contains(j)) queue.Enqueue(j);
                    }
                    if (omit<0) minimum=Math.Min(minimum,exits);
                }
                if(seen.Count==size-(omit<0?0:1)) continue;
                if(omit<0)
                {
                    var disconnected=new List<string>();
                    for(int i=0;i<size;i++) if (!seen.Contains(i)) disconnected.Add(keys[i]);
                    throw new InvalidOperationException("未接通："+string.Join(",",disconnected));
                }
                Debug.Log("[Flywheel] 必经点 "+keys[omit]);
                cut++;
            }
            Debug.Log($"[Flywheel] 实跳测算 {tries} 次；{size} 块主甲板，双向边 {links}，最少双向出口 {minimum}，必经甲板 {cut}");
            if (minimum<2 || cut>0) throw new InvalidOperationException("缺少不经原路的回撤线路");
        }

        /// <summary>在临时 Play 对局里模拟收工：正常前进、常驻物阻塞、边缘和另一队。</summary>
        public static void Transfer(BattleController controller,FlywheelTransfer lineSet)
        {
            var turns=Object.FindFirstObjectByType<TurnManager>();
            var crew=controller.AllCrews[0];
            var other=controller.AllCrews[1];
            foreach(var c in controller.AllCrews)
                if (c.TeamNumber!=crew.TeamNumber) { other=c; break; }
            Vector3 a=crew.transform.position,b=other.transform.position;
            void Place(CrewBase unit, Vector3 centre)
            {
                unit.transform.position=centre-unit.ColliderCenterOffset;
                if (unit.Body!=null) unit.Body.position=unit.transform.position;
            }
            void End()
            {
                if (turns.CurrentTeam.Number != crew.TeamNumber)
                    throw new InvalidOperationException("输送带试验未轮到指定棋子");
                Physics.SyncTransforms();
                turns.RequestEndTurn();
                turns.RequestEndTurn();
            }
            void Near(Vector3 p, string message)
            {
                if ((p-crew.PhysicsCenter).sqrMagnitude>.0025f)
                    throw new InvalidOperationException(message+" 预期 "+p+" 实际 "+crew.PhysicsCenter+
                        " 接地 "+crew.IsGrounded+" 静止 "+!crew.IsMoving());
            }
            if (turns.CurrentTeam.Number!=crew.TeamNumber) turns.RequestEndTurn();
            foreach (var line in lineSet.lines)
            {
                var floor=line.floor.bounds;
                var step=line.Direction*line.step;
                Vector3 centre=new Vector3(floor.center.x,floor.max.y+crew.WorldHalfExtents.y+.005f,
                    floor.center.z);
                Place(crew,centre-step);
                End();
                Near(centre,"工件车没有前进一格");
                int blocker=controller.PersistentObjects.Register(
                    new PersistentObjectEntry(0,default,centre+step*.53f,Vector3.one*.29f,-1));
                End();
                Near(centre,"工件车穿过了常驻物");
                if (!controller.PersistentObjects.Remove(blocker))
                    throw new InvalidOperationException("常驻物移除失败");
                Place(other,centre+step);
                End();
                Near(centre,"工件车穿过了另一名棋子");
                Place(other,b+other.ColliderCenterOffset);
                End();
                Near(centre+step,"阻塞解除后无法出货");
                End();
                Near(centre+step,"卸货口没有停车");
                Debug.Log("[Flywheel] "+line.floor.name+" 进位、阻挡、释放与末端停车检查通过");
            }
            Place(crew,a+crew.ColliderCenterOffset);
            Physics.SyncTransforms();
            controller.SyncPhysicsObstacles(true);
        }
    }
}
