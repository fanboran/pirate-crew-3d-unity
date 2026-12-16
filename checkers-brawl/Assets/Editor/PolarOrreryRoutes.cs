using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using CheckersBrawl.Battle;
using CheckersBrawl.Battle.Terrain;
using CheckersBrawl.Data.Levels;
using UnityEditor;
using UnityEngine;

namespace CheckersBrawl.EditorTools
{
    /// <summary>
    /// 用正式点选跳跃、预览积分和实际地形代理检查冰原图。测试的是空场通行性，
    /// 不把临时单位占位算进地形，也不把“距离小于射程”误认成跳得过去。
    /// </summary>
    public static class PolarOrreryRoutes
    {
        public static void Check(GameObject root, LevelAssetPayload level)
        {
            var crew = AssetDatabase.LoadAssetAtPath<GameObject>(PixelartStageKit.CrewPrefabPath)
                .GetComponentInChildren<CrewBase>(true);
            Vector3 half = crew.WorldHalfExtents;
            var floor = new SceneTerrainCollision(BattleLayers.TerrainMask);
            var world = new BattlePhysicsWorld();
            world.Configure(floor, level.waterWorldY,level.sizeX,level.sizeZ);
            var nodes = new SortedDictionary<string,Vector3>();
            foreach (var marker in root.GetComponentsInChildren<TerrainSurfaceMarker>())
            {
                if (!marker.name.StartsWith("Shelf_",StringComparison.Ordinal)) continue;
                Vector3 p = marker.transform.position;
                if (!Physics.Raycast(p+Vector3.up*32,Vector3.down, out var hit,50,BattleLayers.TerrainMask)
                    || hit.transform.parent != marker.transform || Mathf.Abs(p.y-hit.point.y)>.05f)
                    throw new InvalidDataException("冰架中心与实际站立面不符："+marker.name+" "+p+" / "+hit.point);
                nodes.Add(marker.name.Substring(6),p+Vector3.up*(half.y+.002f));
            }
            if (nodes.Count!=level.terrain.islands.Count)
                throw new InvalidDataException("冰架与数据轮廓数量不符");

            var routes = new Dictionary<string,List<string>>();
            var samples = new Vector3[256];
            int total = 0, reversible = 0;
            var details = new StringBuilder();
            foreach (var from in nodes)
            {
                var next = new List<string>();
                routes.Add(from.Key,next);
                foreach (var to in nodes)
                {
                    if (from.Key==to.Key) continue;
                    Vector3 target = JumpRules.ClampTarget(from.Value,to.Value,out bool clamped);
                    if (clamped) continue;
                    Vector3 v = JumpRules.LaunchVelocity(from.Value,target);
                    if (!JumpRules.PredictLanding(world,from.Value,v,half,-1,samples,out _,out var hit,
                        out float duration,out bool blocked) || blocked || hit.Kind != BallisticHitKind.Floor)
                    {
                        Debug.Log($"[PolarRoute] {from.Key} -> {to.Key} 阻挡 {blocked} {hit.Kind} 终点 {hit.SurfacePoint}");
                        continue;
                    }
                    // 离散积分会比连续解稍早落地。检查接触点所在的真实地形，而非半径近似。
                    var foot = hit.Point - Vector3.up*half.y;
                    if (!Physics.Raycast(foot+Vector3.up*.15f,Vector3.down,out var test,.35f,BattleLayers.TerrainMask)
                        || test.transform.parent.name != "Shelf_"+to.Key)
                    {
                        Debug.Log($"[PolarRoute] {from.Key} -> {to.Key} 落在 {test.transform} {foot}");
                        continue;
                    }
                    next.Add(to.Key);
                    total++;
                    details.AppendLine(FormattableString.Invariant(
                        $"{from.Key},{to.Key},{duration:F3},{(hit.Point-target).magnitude:F3}"));
                }
            }
            Directory.CreateDirectory("../temp/polar");
            File.WriteAllText("../temp/polar/jumps.csv","from,to,seconds,offset\n"+details);
            foreach (var from in routes)
            {
                var visited = new HashSet<string>{from.Key};
                var queue = new Queue<string>();
                queue.Enqueue(from.Key);
                foreach (var to in from.Value)
                    if (routes[to].Contains(from.Key)) reversible++;
                while (queue.Count>0)
                {
                    foreach (var to in routes[queue.Dequeue()])
                        if (visited.Add(to)) queue.Enqueue(to);
                }
                if (visited.Count < nodes.Count)
                {
                    var missing = new List<string>(nodes.Keys);
                    missing.RemoveAll(visited.Contains);
                    throw new InvalidDataException($"从 {from.Key} 没有到 {string.Join(",",missing)} 的连续跳跃路线");
                }
            }
            // 即使图仍然连通，任何一座新装饰也不应迫使高脊玩家从另一条冰臂绕回。
            void CheckCrossing(params string[] course)
            {
                for (int i = 1; i < course.Length; ++i)
                {
                    string a = course[i-1], b = course[i];
                    if (!routes[a].Contains(b) || !routes[b].Contains(a))
                        throw new InvalidDataException($"断层跳线已被遮挡：{a} ↔ {b}");
                }
            }
            CheckCrossing("RedShift","Crown","Meridian","Sextant","BlueShift","EastSpur","Key");
            CheckCrossing("Meridian","Perihelion","Dawn","Astrolabe");
            CheckCrossing("BlueShift","Aphelion","Transit","Sound","Moonrise","Dusk");
            CheckCrossing("WestSpur","Harbor","Sunset");
            CheckCrossing("Meridian","NorthPost","Sextant");
            CheckCrossing("Sound","Quarter","Moonrise");
            CheckCrossing("Transit","Moonrise");
            Debug.Log($"[Polar] PhysX 中心点跳跃 {nodes.Count} 座全连通；{total} 条有向直达，{reversible/2} 对双向直达。");
        }
    }
}
