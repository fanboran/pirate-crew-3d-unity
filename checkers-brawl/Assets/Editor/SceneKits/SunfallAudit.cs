using System;
using System.Collections.Generic;
using System.IO;
using CheckersBrawl.Battle;
using CheckersBrawl.Battle.Terrain;
using CheckersBrawl.Data.Levels;
using CheckersBrawl.Rendering.Pixelart;
using CheckersBrawl.Rendering.PostLine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;
using Props = CheckersBrawl.Rendering.RenderGlobals.MaterialProps;

namespace CheckersBrawl.EditorTools.SceneKits
{
    /// <summary>熔谷验收直接经过实机地形代理、单位碰撞盒和跳跃预测，不把点距合格当成可达。</summary>
    public static class SunfallAudit
    {
        const string Tag = "[SunfallAudit] ";
        const int Limit = 192;

        [MenuItem("CheckersBrawl/关卡/熔日天炉/核对跳跃与描边")]
        public static void Verify()
        {
            if (EditorSceneManager.GetActiveScene().path != SunfallBaker.Scene)
                throw new InvalidOperationException(Tag + "请先打开熔日天炉场景。");
            if (!LevelAssetLibrary.TryGetLevel(SunfallBaker.Number, out var data))
                throw new InvalidDataException(Tag + "未登记");
            Physics.SyncTransforms();
            CheckOutlines();
            var crew = AssetDatabase.LoadAssetAtPath<GameObject>(PixelartStageKit.CrewPrefabPath).GetComponent<CrewBase>();
            var half = crew.WorldHalfExtents;
            var world = new BattlePhysicsWorld();
            world.Configure(new SceneTerrainCollision(BattleLayers.TerrainMask),data.waterWorldY,data.sizeX,data.sizeZ);

            // 点图中的一条边是一记从脚底起算、实测落在目标表面上的跳跃。
            var samples = new List<Vector3>();
            var owners = new List<Transform>();
            void Add(float x, float z, float expectedY = float.NaN)
            {
                if (!Floor(x,z,out var hit) || hit.point.y <= world.WaterWorldY) return;
                if (!float.IsNaN(expectedY) && Mathf.Abs(expectedY - hit.point.y) > .05f) return;
                samples.Add(hit.point + Vector3.up*(half.y + .002f));
                owners.Add(hit.collider.transform.parent);
            }
            foreach (var unit in data.units) Add(unit.x,unit.z);
            int spawns = data.units.Count;
            if (samples.Count != spawns) throw new InvalidDataException(Tag + "出生点失去支撑。");
            foreach (var island in data.terrain.islands)
            {
                var ring = island.outline;
                var c = Vector2.zero;
                for (int i = 0; i < ring.Count; i += 2) c += new Vector2(ring[i],ring[i+1]);
                c *= 2f / ring.Count;
                int start = samples.Count;
                Add(c.x,c.y,island.topY);
                // 斜桥的基准高程只代表中心；两头沿实机斜面分别取样。
                if (samples.Count > start && owners[start].name == "Walk_Span")
                {
                    for (int i = 0; i < ring.Count; i += 2)
                    {
                        Vector2 v = new Vector2(ring[i],ring[i+1]);
                        Vector2 p = Vector2.Lerp(c,v,.58f);
                        Add(p.x,p.y);
                    }
                    continue;
                }
                for (int i = 0; i < ring.Count; i += 4)
                {
                    Vector2 v = new Vector2(ring[i],ring[i+1]);
                    if ((v-c).sqrMagnitude < 7 && samples.Count != start) continue;
                    Vector2 p = Vector2.Lerp(c,v,.54f);
                    Add(p.x,p.y,island.topY);
                }
                // 桥头天然嵌进岩柱，中心可能被更高的桥面挡住。沿六个侧边内缩取点。
                if (start == samples.Count)
                {
                    for (int i = 0; i < ring.Count; i += 2)
                    {
                        int j = (i+2)%ring.Count;
                        Vector2 side = new Vector2(ring[i]+ring[j],ring[i+1]+ring[j+1]) * .5f;
                        Vector2 p = Vector2.Lerp(c,side,.63f);
                        Add(p.x,p.y,island.topY);
                    }
                }
            }
            var surfaces = Object.FindObjectsOfType<TerrainSurfaceMarker>();
            foreach (var m in surfaces)
                if (!owners.Contains(m.transform)) throw new InvalidDataException(Tag + "无实测落点：" + m.name);
            var points = new Vector3[Limit];
            var arcs = new List<int>[samples.Count];
            int valid = 0;
            for (int i = 0; i < samples.Count; i++)
            {
                arcs[i] = new List<int>();
                for (int j = 0; j < samples.Count; j++)
                {
                    if (i == j) continue;
                    Vector3 a = samples[i], b = samples[j];
                    JumpRules.ClampTarget(a,b,out bool clamped);
                    if (clamped) continue;
                    var v = JumpRules.LaunchVelocity(a,b);
                    if (!JumpRules.PredictLanding(world,a,v,half,-1,points,out _,out var hit,out _,out _)
                        || hit.Kind != BallisticHitKind.Floor || Vector3.Distance(b,hit.Point) > .75f) continue;
                    if (!Floor(hit.Point.x,hit.Point.z,out var ground) || ground.transform.parent != owners[j]) continue;
                    arcs[i].Add(j);
                    valid++;
                }
            }
            var failures = new HashSet<string>();
            for (int i = 0; i < spawns; i++)
            {
                HashSet<Transform> forward = Reach(i,arcs,owners,false);
                HashSet<Transform> reverse = Reach(i,arcs,owners,true);
                foreach (var m in surfaces)
                {
                    if (!forward.Contains(m.transform)) failures.Add("无法抵达 " + m.name);
                    if (!reverse.Contains(m.transform)) failures.Add("不能撤回 " + m.name);
                }
                Debug.Log(Tag + "出生 " + i + " 可达 " + forward.Count + "，可回 " + reverse.Count);
            }
            Debug.Log(Tag + "实测 " + samples.Count + " 落点，" + valid + " 条可行单跳，单位半尺寸 " + half);
            if (failures.Count != 0) throw new InvalidDataException(Tag + string.Join("；",failures));
        }

        static HashSet<Transform> Reach(int first, List<int>[] arcs, List<Transform> owners, bool reverse)
        {
            var seen = new HashSet<int> { first };
            var queue = new Queue<int>();
            queue.Enqueue(first);
            var surfaces = new HashSet<Transform>();
            while (queue.Count > 0)
            {
                int from = queue.Dequeue();
                surfaces.Add(owners[from]);
                for (int to = 0; to < arcs.Length; to++)
                {
                    if (reverse ? !arcs[to].Contains(from) : !arcs[from].Contains(to)) continue;
                    if (seen.Add(to)) queue.Enqueue(to);
                }
            }
            return surfaces;
        }

        static bool Floor(float x, float z, out RaycastHit hit)
            => Physics.Raycast(new Vector3(x,60,z),Vector3.down,out hit,100,
                BattleLayers.TerrainMask,QueryTriggerInteraction.Ignore);

        static void CheckOutlines()
        {
            OutlineIdRegistry.Invalidate();
            OutlineIdRegistry.Tick();
            Vector4[] props = Shader.GetGlobalVectorArray(OutlineIdRegistry.PropsId);
            var block = new MaterialPropertyBlock();
            int rock = 0, metal = 0, molten = 0;
            var rims = Shader.GetGlobalVectorArray(OutlineIdRegistry.RimId);
            foreach (var r in Object.FindObjectsOfType<MeshRenderer>())
            {
                if (r.sharedMaterial == null) continue;
                bool floor = r.name.StartsWith("Walk_", StringComparison.Ordinal);
                if (!floor && r.name != "Melt" && r.name != "Falls") continue;
                r.GetPropertyBlock(block);
                int id = Mathf.RoundToInt(block.GetFloat(OutlineIdRegistry.IdProp))+OutlineIdRegistry.BackgroundId;
                if (id == OutlineIdRegistry.BackgroundId || id >= props.Length || id < 0)
                    throw new InvalidDataException(Tag + r.name + " 未取得描边编号");
                Vector4 p = props[id];
                if (!floor)
                {
                    if (p.z != (r.name == "Melt" ? 1 : 0)) throw new InvalidDataException(Tag + "熔岩描边 " + p);
                    molten++;
                }
                else if (r.name == "Walk_Span")
                {
                    Material m = r.sharedMaterial;
                    if (m.shader.name != "CheckersBrawl/PixelMetal" ||
                        ColorUtility.ToHtmlStringRGB(m.GetColor(Props.BaseColor)) != "565E6E" || p.z != 0)
                        throw new InvalidDataException(Tag + "铁砧桥未继承地热格 Forge_Steel。");
                    // 地热格只设置钢底色与描边开关。边光由 PixelMetal 默认值决定。
                    int rimProperty = m.shader.FindPropertyIndex("_RimLightColor");
                    Vector4 expectedRim = ((Color)m.shader.GetPropertyDefaultVectorValue(rimProperty)).linear;
                    if ((rims[id] - expectedRim).sqrMagnitude > 1e-6f)
                        throw new InvalidDataException(Tag + "铁砧桥暖金边光与地热格默认值不同 " + rims[id]);
                    metal++;
                }
                else
                {
                    if (p.x != PixelartMaterialFactory.OutlinePriorityGround ||
                        p.y != PixelartMaterialFactory.CreaseModeBrighten || p.z != 0)
                        throw new InvalidDataException(Tag + r.name + " 轮廓参数 " + p);
                    rock++;
                }
            }
            if (rock == 0 || metal != 1 || molten != 2) throw new InvalidDataException(Tag + "场景结构不完整");
            Debug.Log(Tag + "描边全局数组：玄武岩提亮 " + rock + "，铁砧桥原生暖金边光 " + metal + "；熔岩海关、瀑布开。");
        }
    }
}
