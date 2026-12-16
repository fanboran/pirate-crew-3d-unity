using System;
using System.Collections.Generic;
using System.IO;
using CheckersBrawl.Battle;
using CheckersBrawl.Battle.Terrain;
using CheckersBrawl.Core;
using CheckersBrawl.SceneArt;
using CheckersBrawl.Data.Levels;
using CheckersBrawl.Rendering.Pixelart;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CheckersBrawl.EditorTools
{
    /// <summary>从独立场景实际进战斗，在 PostLine 帧缓冲中取整图、局部和路线的读图依据。</summary>
    [InitializeOnLoad]
    public static class SwitchyardCapture
    {
        const string Armed = "SwitchyardCapture.Live";
        static int _frames, _motionCursor, _lastMotionFrame;
        static bool _recording;
        static double _timeout;
        static string Folder => Environment.GetEnvironmentVariable("PC3D_SWITCHYARD_OUT")
            ?? Path.GetFullPath(Path.Combine(Application.dataPath, "../../temp/scene-review/switchyard"));

        static SwitchyardCapture()
        {
            if (SessionState.GetBool(Armed, false)) Arm();
        }

        public static void BuildAndCapture()
        {
            SwitchyardBaker.Build();
            Capture();
        }

        public static void Capture()
        {
            EditorSceneManager.OpenScene(SceneNames.PathOf(SceneNames.PixelartSwitchyard));
            SessionState.SetBool(Armed, true);
            Arm();
            EditorApplication.isPlaying = true;
        }

        static void Arm()
        {
            _timeout = EditorApplication.timeSinceStartup + 160;
            _frames = _motionCursor = 0;
            _lastMotionFrame = -1;
            _recording = Environment.GetEnvironmentVariable("PC3D_SWITCHYARD_CLIP")=="1";
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
        }

        static void Tick()
        {
            try
            {
                if (EditorApplication.timeSinceStartup > _timeout)
                    throw new TimeoutException("独立场景没有进入可拍摄的战斗状态");
                if (!EditorApplication.isPlaying) return;
                if (_recording && Time.captureFramerate!=12) Time.captureFramerate=12;
                if (++_frames < 14) return;
                var controller = Object.FindFirstObjectByType<BattleController>();
                if (controller == null || Camera.main == null) return;
                var level = AssetDatabase.LoadAssetAtPath<LevelDefinition>(SwitchyardBaker.LevelPath).Data;
                if (controller.LevelNumber != level.levelNumber || controller.AllCrews.Count != level.units.Count)
                    throw new InvalidOperationException("实际进入关卡 " + controller.LevelNumber +
                        "，出生人数 " + controller.AllCrews.Count);
                Directory.CreateDirectory(Folder);
                var center = new Vector3(level.sizeX/2f,0,level.sizeZ/2f);
                var main = Camera.main;
                if (_motionCursor==0)
                    Shot(main, center, "default-battle", 0, 0, 0, 30, 45, main.orthographicSize, 1920,1080,true);
                if (_recording)
                {
                    if (Time.frameCount==_lastMotionFrame) return;
                    _lastMotionFrame=Time.frameCount;
                    var motion = Directory.CreateDirectory(Path.Combine(Folder,"motion"));
                    string id=_motionCursor.ToString("D3");
                    Shot(main,center,Path.Combine("motion","core-"+id),0,0,1.58f,30,45,7.5f,1920,1080);
                    Shot(main,center,Path.Combine("motion","whole-"+id),0,1.5f,5.5f,30,45,22,3840,2160);
                    Shot(main,center,Path.Combine("motion","reader-"+id),-12.7f,14.8f,2.3f,30,45,7.5f,1920,1080);
                    Shot(main,center,Path.Combine("motion","archive-"+id),-28.1f,1.4f,1.4f,30,45,7.5f,1920,1080);
                    if (++_motionCursor==24 || _motionCursor==48)
                    {
                        var turns=Object.FindFirstObjectByType<TurnManager>();
                        turns.RequestEndTurn();
                        turns.RequestEndTurn();
                    }
                    if (_motionCursor<48) return;
                    _recording=false;
                    Time.captureFramerate=0;
                    Debug.Log("[Switchyard] 动画核验 48 帧，目录 "+motion.FullName);
                    // 先做完对局验收；动画状态与实时镜头不互相替代。
                }
                Debug.Log("[Switchyard] 实战 " + controller.LevelNumber + "，角色数 " + controller.AllCrews.Count);
                Shot(main, center, "overview", 0, 2, 5.85f, 30, 45, 21.55f, 3840, 2160);
                Shot(main, center, "routes", 0, 2.1f, 1.4f, 73, 45, 27.3f, 3200, 2160);
                Shot(main, center, "relay", 0, 20.7f, 4.62f, 30, 45, 7.5f, 1920,1080);
                Shot(main, center, "exchange", 0, 11.3f, 2.05f, 30, 45, 7.5f, 1920,1080);
                Shot(main, center, "west", -21.3f, 4.3f, 2.0f, 30, 67, 7.5f, 1920,1080);
                Shot(main, center, "processor", 0, 0, 1.28f, 30, 45, 8.6f, 1920,1080);
                Shot(main, center, "archive", -28.1f, 1.4f, 1.4f, 30, 45, 7.5f, 1920,1080);
                Shot(main, center, "induction", 26.2f, 1.4f, 1.4f, 30, 45, 7.5f, 1920,1080);
                Shot(main, center, "handoff", -12.7f, 14.8f, 2.3f, 30, 45, 7.5f, 1920,1080);
                Shot(main, center, "reset", .1f, -14.3f, 1.55f, 30, 37, 7.5f, 1920,1080);
                Shot(main, center, "reverse", 0, 17.5f, 2.8f, 30, 222, 7.5f, 1920,1080);
                if (ShaderUtil.ShaderHasError(Shader.Find("CheckersBrawl/PixelSwitchyard")))
                    throw new InvalidOperationException("D3D 实拍发现材质编译错误");
                VerifyRoundTrips(controller,main,center);
                Finish(0);
            }
            catch (Exception e)
            {
                Debug.LogError("[Switchyard] " + e);
                Finish(1);
            }
        }

        static void Shot(Camera main, Vector3 center, string name, float u, float v, float h,
            float elevation, float yaw, float size, int width, int height, bool original = false)
        {
            var root = new GameObject("SwitchyardCapture");
            var target = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
            var old = RenderTexture.active;
            var texture = new Texture2D(width,height,TextureFormat.RGB24,false);
            try
            {
                var cam = root.AddComponent<Camera>();
                cam.CopyFrom(main);
                cam.enabled = false;
                cam.targetTexture = target;
                cam.aspect = (float)width/height;
                cam.orthographic = true;
                cam.orthographicSize = size;
                cam.nearClipPlane = .25f;
                cam.farClipPlane = 222;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(.012f,.055f,.028f);
                Vector3 offset = PixelartPilotScene.CameraDirection(elevation,yaw);
                Vector3 focus = center + new Vector3(-(u+v)*.70710678f,h,(u-v)*.70710678f);
                root.transform.position = focus + offset*80;
                root.transform.rotation = Quaternion.LookRotation(-offset);
                if (original) root.transform.SetPositionAndRotation(main.transform.position, main.transform.rotation);
                root.SetActive(false);
                var rig = root.AddComponent<PixelartCameraRig>();
                rig.sun = RenderSettings.sun;
                rig.deriveOrthographicSize = false;
                rig.pixelScale = 2;
                root.SetActive(true);
                cam.orthographicSize = size;
                rig.PushLightGlobals();
                cam.Render();
                RenderTexture.active = target;
                texture.ReadPixels(new Rect(0,0,width,height),0,0,false);
                texture.Apply(false,false);
                string file = Path.Combine(Folder,name+".png");
                if (_recording && name.StartsWith("motion",StringComparison.Ordinal))
                {
                    // 同母题格子的出图口径。每个艺术像素只采一次，不做滤波或二次插值。
                    var cells = new Texture2D(width/2,height/2,TextureFormat.RGB24,false);
                    try
                    {
                        var source = texture.GetRawTextureData<byte>();
                        var dest = cells.GetRawTextureData<byte>();
                        int index=0;
                        for (int row=0;row<height;row+=2)
                        for (int col=0;col<width;col+=2)
                        {
                            int src=(row*width+col)*3;
                            dest[index++]=source[src];
                            dest[index++]=source[src+1];
                            dest[index++]=source[src+2];
                        }
                        cells.Apply(false,false);
                        File.WriteAllBytes(file,cells.EncodeToPNG());
                    }
                    finally { Object.DestroyImmediate(cells); }
                }
                else File.WriteAllBytes(file,texture.EncodeToPNG());
                if (!_recording) Debug.Log("[Switchyard] " + file);
                cam.targetTexture = null;
            }
            finally
            {
                RenderTexture.active = old;
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(texture);
                RenderTexture.ReleaseTemporary(target);
            }
        }

        // 只在无头出图临时对局里推进回合，分别检验空插孔切换和有棋子时保留跳线。
        static void VerifyRoundTrips(BattleController controller,Camera main,Vector3 center)
        {
            var bus = Object.FindFirstObjectByType<SwitchyardCrossbar>();
            var turns = Object.FindFirstObjectByType<TurnManager>();
            if (bus==null || turns==null || bus.Phase!=0)
                throw new InvalidOperationException("初始相位错误");
            void Check(int phase, int retained)
            {
                int live=0, locked=0;
                foreach (var p in bus.ports)
                {
                    if (p.retained.activeSelf) locked++;
                    bool visible = p.plate.gameObject.activeInHierarchy;
                    if (visible) live++;
                    var c = p.plate.GetComponentInChildren<MeshCollider>(true);
                    if (c==null || (c.enabled && c.gameObject.activeInHierarchy)!=visible ||
                        p.conduit.activeSelf!=visible || p.idle.activeSelf==visible)
                        throw new InvalidOperationException("开关的碰撞与可见状态不一致");
                }
                if (bus.Phase!=phase || live!=2+retained || locked!=retained)
                    throw new InvalidOperationException("交换相位异常: "+bus.Phase+" 接通 "+live+" 保留 "+locked);
                Debug.Log("[Switchyard] 回合交换 "+phase+"，接通 "+live+"，保留 "+locked);
            }
            Check(0,0);
            bool phaseZeroConnected = VerifyRoutes(controller);
            turns.RequestEndTurn();
            Check(0,0);
            turns.RequestEndTurn();
            Check(1,0);
            Shot(main,center,"phase-1",0,2,5.85f,30,45,21.55f,3840,2160);
            bool phaseOneConnected = VerifyRoutes(controller);
            var unit = controller.AllCrews[0];
            Vector3 old = unit.transform.position;
            var surface=bus.ports[2].plate.bounds;
            unit.transform.position = new Vector3(surface.center.x,surface.max.y+unit.WorldHalfExtents.y,
                surface.center.z) - unit.ColliderCenterOffset;
            Physics.SyncTransforms();
            turns.RequestEndTurn();
            turns.RequestEndTurn();
            Check(0,1);
            Shot(main,center,"latch",-9.2f,0,1.81f,30,45,7.5f,1920,1080);
            unit.transform.position=old;
            Physics.SyncTransforms();
            for (int i=0;i<4;i++) turns.RequestEndTurn();
            Check(0,0);
            // 两个横向口同时留置。使用真实注册表的无归属占位盒，半个盒子贴着圆盘边沿。
            var props=controller.PersistentObjects;
            int Hold(int index)
            {
                var b=bus.ports[index].plate.bounds;
                var point=new Vector3(b.max.x-.10f,b.max.y+.245f,b.center.z);
                return props.Register(new PersistentObjectEntry(0,default,point,Vector3.one*.245f,-1));
            }
            int north=Hold(0),south=Hold(1);
            turns.RequestEndTurn();
            turns.RequestEndTurn();
            Check(1,2);
            if (!props.Remove(north) || !props.Remove(south))
                throw new InvalidOperationException("测试占位物未登记");
            for (int i=0;i<4;i++) turns.RequestEndTurn();
            Check(1,0);
            Debug.Log("[Switchyard] 双插口边沿占位及释放通过");
            if (!phaseZeroConnected || !phaseOneConnected)
                throw new InvalidOperationException("至少一个交换相位没有通过逐跳连通性验证");
        }

        // 不用“中心距足够”替代物理。用本关 MeshCollider、棋子的真实盒子和实战跳跃预测走双向网络。
        static bool VerifyRoutes(BattleController controller)
        {
            Physics.SyncTransforms();
            var world = new BattlePhysicsWorld();
            var live = controller.PhysicsWorld;
            world.Configure(new SceneTerrainCollision(BattleLayers.TerrainMask),live.WaterWorldY,
                live.WorldWidth,live.WorldDepth);
            var half = controller.AllCrews[0].WorldHalfExtents;
            var boards = new List<Vector3>();
            var names = new List<string>();
            foreach (var marker in Object.FindObjectsOfType<TerrainSurfaceMarker>())
            {
                if (!marker.name.StartsWith("Deck_", StringComparison.Ordinal)) continue;
                var b = marker.GetComponentInChildren<MeshCollider>().bounds;
                boards.Add(new Vector3(b.center.x,b.max.y+half.y+.005f,b.center.z));
                names.Add(marker.name);
            }
            var samples = new Vector3[256];
            var pairs = new bool[boards.Count, boards.Count];
            // 第一优先级始终是按中心跳跃。若受外壳遮挡，再取离中心 0.9 米的四个备选落点。
            // 仍要求从中心起跳、在目标甲板上着地并且落点和预瞄位置一致。
            bool Reaches(Vector3 a, Vector3 b,int dest)
            {
                JumpRules.ClampTarget(a,b,out var clamped);
                if (clamped || !JumpRules.PredictLanding(world,a,JumpRules.LaunchVelocity(a,b),half,-1,
                        samples,out _,out var landing,out _,out _)) return false;
                if (landing.Kind != BallisticHitKind.Floor || (landing.Point-b).sqrMagnitude > .55f*.55f)
                    return false;
                return Physics.Raycast(landing.Point, Vector3.down, out var hit, half.y+.12f,
                    BattleLayers.TerrainMask, QueryTriggerInteraction.Ignore)
                    && hit.collider.transform.parent.name == names[dest];
            }
            int tries = 0, good = 0, direct = 0;
            for (int i=0;i<boards.Count;i++)
            for (int j=0;j<boards.Count;j++)
            {
                if (i == j) continue;
                var a = boards[i];
                var b = boards[j];
                JumpRules.ClampTarget(a,b,out var clamped);
                if (clamped) continue;
                tries++;
                if (Reaches(a,b,j)) direct++;
                else
                {
                    var forward = Vector3.ProjectOnPlane(b-a, Vector3.up).normalized*.9f;
                    var right = Vector3.Cross(forward, Vector3.up);
                    if (!Reaches(a,b+right,j) && !Reaches(a,b-right,j)
                        && !Reaches(a,b-forward,j) && !Reaches(a,b+forward,j))
                    {
                        Debug.Log("[Switchyard] 跳跃未落稳: " + names[i]+" -> "+names[j]);
                        continue;
                    }
                }
                pairs[i,j] = true;
                good++;
            }
            if (boards.Count != 26) throw new InvalidOperationException("实战甲板数量错误: "+boards.Count);
            int min = boards.Count;
            int fails = 0;
            for (int omit=-1;omit<boards.Count;omit++)
            {
                var seen = new HashSet<int>();
                var queue = new Queue<int>();
                queue.Enqueue(omit==0?1:0);
                while (queue.Count>0)
                {
                    int i=queue.Dequeue();
                    if (!seen.Add(i)) continue;
                    int count=0;
                    for(int j=0;j<boards.Count;j++)
                    {
                        if (!pairs[i,j] || !pairs[j,i]) continue;
                        count++;
                        if (j!=omit && !seen.Contains(j)) queue.Enqueue(j);
                    }
                    if (omit<0 && count <= 2) Debug.Log("[Switchyard] 窄接点: " + names[i]+": "+count);
                    min=Math.Min(min,count);
                }
                if (seen.Count == boards.Count-(omit<0?0:1)) continue;
                if (omit<0)
                {
                    var missing = new List<string>();
                    for (int i=0;i<boards.Count;i++) if (!seen.Contains(i)) missing.Add(names[i]);
                    Debug.LogError("[Switchyard] 实际往返断路: " + string.Join(",",missing));
                    return false;
                }
                Debug.Log("[Switchyard] 断路枢纽: " + names[omit]);
                fails++;
            }
            Debug.Log("[Switchyard] 空场逐跳: " + good + "/" + tries + "，中心直达 " + direct +
                "，甲板 " + boards.Count + "，最少双向出口 " + min + "，单板失效断路数 " + fails);
            return fails==0;
        }

        static void Finish(int code)
        {
            EditorApplication.update -= Tick;
            SessionState.SetBool(Armed,false);
            EditorApplication.Exit(code);
        }
    }
}
