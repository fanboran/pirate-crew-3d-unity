using System;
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
    public static class FlywheelCapture
    {
        const string Armed = "FlywheelCapture.Live";
        static int _frames, _motionCursor, _lastMotionFrame;
        const int FrameCount = 65;
        static float FrameStep => MechDemoRig.PressPeriod / FrameCount;
        static bool _recording, _checkingTravel;
        static CrewBase _rider;
        static FlywheelFerryProbe _probe;
        static Vector3 _stop;
        static int _steps;
        const float StepDuration=.04f;
        const int StepFrames=39;
        static double _timeout;
        static string Folder => Environment.GetEnvironmentVariable("PC3D_FLYWHEEL_OUT")
            ?? Path.GetFullPath(Path.Combine(Application.dataPath, "../../temp/scene-review/flywheel"));

        static FlywheelCapture()
        {
            if (SessionState.GetBool(Armed, false)) Arm();
        }

        public static void BuildAndCapture()
        {
            FlywheelBaker.Build();
            Capture();
        }

        public static void Capture()
        {
            EditorSceneManager.OpenScene(SceneNames.PathOf(SceneNames.PixelartFlywheel));
            SessionState.SetBool(Armed, true);
            Arm();
            EditorApplication.isPlaying = true;
        }

        static void Arm()
        {
            _timeout = EditorApplication.timeSinceStartup + 160;
            _frames = _motionCursor = _steps = 0;
            _checkingTravel=false;
            _probe=null;
            _lastMotionFrame = -1;
            _recording = Environment.GetEnvironmentVariable("PC3D_FLYWHEEL_CLIP")=="1";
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
                if (_recording) Time.captureDeltaTime=FrameStep;
                if (++_frames < 14) return;
                var controller = Object.FindFirstObjectByType<BattleController>();
                if (controller == null || Camera.main == null) return;
                var level = AssetDatabase.LoadAssetAtPath<LevelDefinition>(FlywheelBaker.Definition).Data;
                if (controller.LevelNumber != level.levelNumber || controller.AllCrews.Count != level.units.Count)
                    throw new InvalidOperationException("实际进入关卡 " + controller.LevelNumber +
                        "，出生人数 " + controller.AllCrews.Count);
                Directory.CreateDirectory(Folder);
                var center = new Vector3(level.sizeX/2f,0,level.sizeZ/2f);
                var main = Camera.main;
                if (_probe!=null)
                {
                    if (_lastMotionFrame==Time.frameCount) return;
                    _lastMotionFrame=Time.frameCount;
                    if (_probe.Tick(main,center,Folder))
                    {
                        Time.captureDeltaTime=0;
                        Finish(0);
                    }
                    return;
                }
                if (_checkingTravel)
                {
                    FixedStepRun(main,center);
                    return;
                }
                if (_recording)
                {
                    if (_lastMotionFrame==Time.frameCount) return;
                    _lastMotionFrame=Time.frameCount;
                    // 先定下一个实际渲染帧的零相位。操作廊与原生冲床按同一游戏时钟推进。
                    if (_motionCursor==0)
                    {
                        foreach (string sub in new[] {"motion","motionAll"})
                            Directory.CreateDirectory(Path.Combine(Folder,sub));
                        MechDemoMotion.TimeOffset=Time.time+FrameStep;
                        _motionCursor++;
                        return;
                    }
                    string label = "frame_"+(_motionCursor-1).ToString("D4");
                    Shot(main,center,Path.Combine("motion", label),
                        -15.1f,10.0f,9.6f,30,45,11.7f,1920,1080);
                    Shot(main,center,Path.Combine("motionAll", label),
                        0,0,9.1f,30,45,23.1f,2560,1440);
                    if (++_motionCursor<=FrameCount) return;
                    foreach (string sub in new[] {"motion","motionAll"})
                    {
                        var times = new string[FrameCount];
                        for (int i=0;i<FrameCount;i++) times[i]=i+" "+
                            (i*FrameStep).ToString("F3", System.Globalization.CultureInfo.InvariantCulture);
                        File.WriteAllLines(Path.Combine(Folder,sub,"frames.txt"),times);
                    }
                    MechDemoMotion.TimeOffset=0;
                    Time.captureDeltaTime=0;
                    _recording=false;
                }
                Debug.Log("[Flywheel] 实战关卡 "+controller.LevelNumber+"，角色 "+controller.AllCrews.Count);
                Shot(main,center,"overview",0,0,9.1f,30,45,23.1f,3840,2160);
                Shot(main,center,"battle",0,0,0,30,45,main.orthographicSize,1920,1080,true);
                Shot(main,center,"plan",0,0,3.4f,72,45,32f,3200,2304);
                Shot(main,center,"flywheel",-15.6f,14.8f,10.65f,30,45,9.3f,1920,1080);
                Shot(main,center,"press",-20,-5,6.1f,30,45,7.5f,1920,1080);
                Shot(main,center,"quench",-.2f,17,6.65f,30,45,7.5f,1920,1080);
                Shot(main,center,"stock",-19.95f,-19.5f,4.53f,30f,45f,6.97f,1920,1080);
                Shot(main,center,"blue",23.9f,8.1f,5.47f,30f,45f,8.13f,1920,1080);
                Shot(main,center,"assembly",0,-3,3.3f,30,45,7.5f,1920,1080);
                Shot(main,center,"crane",18f,12,6.7f,30,45,7.5f,1920,1080);
                Shot(main,center,"delivery",4,-15,3f,30,45,7.5f,1920,1080);
                Shot(main,center,"junction",13f,-4f,3.68f,30f,45f,6.81f,1920,1080);
                Shot(main,center,"elbow",10.9f,-2.8f,3.20f,54f,42f,6.13f,1920,1080);
                Shot(main,center,"throat",-9.8f,2.9f,4.9f,43,55,5.57f,1920,1080);
                Shot(main,center,"joint",-2.18f,8.8f,4.35f,47,67,5.54f,1920,1080);
                Shot(main,center,"sill",-.18f,4.9f,3.24f,16,44,4.53f,1920,1080);
                Shot(main,center,"bay",17.08f,4.80f,3.40f,45,28,6.68f,1920,1080);
                Shot(main,center,"underside",6.55f,-12.93f,1.55f,14,66,4.60f,1920,1080);
                Shot(main,center,"frame",-16.12f,-9.30f,2.67f,18,46,5.77f,1920,1080);
                var belt = Object.FindFirstObjectByType<FlywheelTransfer>();
                Debug.Log("[Flywheel] 挂接 "+belt.transform.root.name+"，战斗 "+
                    belt.transform.root.GetComponentInChildren<BattleController>(true)+"，回合 "+
                    belt.transform.root.GetComponentInChildren<TurnManager>(true));
                foreach(var r in belt.GetComponentsInChildren<MeshRenderer>())
                    foreach(var mat in r.sharedMaterials)
                        if (mat==null || mat.shader==null || !mat.shader.isSupported ||
                            mat.shader.name.Contains("Error") || ShaderUtil.ShaderHasError(mat.shader))
                            throw new InvalidDataException("材质异常："+r.name);
                FlywheelAudit.Transfer(controller,belt);
                FlywheelAudit.Routes(controller);
                // 最后让一个棋子真的随物理帧走完全程。上面的快速跨回合覆盖不了此分支。
                _rider=controller.AllCrews[0];
                var turns=Object.FindFirstObjectByType<TurnManager>();
                // 只隔离本场景副本最后一次运输取样：避免下一队在落点检查帧恰好出手。
                // 不暂停时间、不短路实际 TurnEnded/FixedUpdate，不回写资产或对局规则。
                var mode=new SerializedObject(turns);
                mode.FindProperty("autoResolveAiTurns").boolValue=false;
                mode.ApplyModifiedPropertiesWithoutUndo();
                if (turns.CurrentTeam.Number!=_rider.TeamNumber) turns.RequestEndTurn();
                var line=belt.lines[0];
                var bounds=line.floor.bounds;
                _stop=new Vector3(bounds.center.x,bounds.max.y+_rider.WorldHalfExtents.y,bounds.center.z);
                _rider.transform.position=_stop-line.Direction*line.step-_rider.ColliderCenterOffset;
                if (_rider.Body!=null) _rider.Body.position=_rider.transform.position;
                Physics.SyncTransforms();
                controller.SyncPhysicsObstacles(true);
                Time.captureDeltaTime=StepDuration;
                _checkingTravel=true;
                _lastMotionFrame=Time.frameCount;
            }
            catch (Exception e)
            {
                Debug.LogError("[Flywheel] " + e);
                Finish(1);
            }
        }

        static void FixedStepRun(Camera main, Vector3 center)
        {
            if (_lastMotionFrame==Time.frameCount) return;
            _lastMotionFrame=Time.frameCount;
            if (_steps==9)
                Object.FindFirstObjectByType<TurnManager>().RequestEndTurn();
            bool frames=Environment.GetEnvironmentVariable("PC3D_FLYWHEEL_CLIP")=="1";
            if (frames)
            {
                Directory.CreateDirectory(Path.Combine(Folder,"motionBelt"));
                Shot(main,center,Path.Combine("motionBelt","frame_"+_steps.ToString("D4")),
                    -3.54f,-6.5f,4.07f,30,45,5.15f,1920,1080);
            }
            if (++_steps<StepFrames) return;
            if (frames)
            {
                var times=new string[StepFrames];
                for (int i=0;i<times.Length;i++)
                    times[i]=i+" "+(i*StepDuration).ToString("F3", System.Globalization.CultureInfo.InvariantCulture);
                File.WriteAllLines(Path.Combine(Folder,"motionBelt","frames.txt"),times);
            }
            if ((_rider.PhysicsCenter-_stop).sqrMagnitude>.0025f || !_rider.IsGrounded)
                throw new InvalidOperationException("逐物理帧进位异常，预期 "+_stop+" 实际 "+_rider.PhysicsCenter+
                    " 接地 "+_rider.IsGrounded+" 受冲击 "+_rider.IsBlastKnockback);
            Debug.Log("[Flywheel] 回合结束逐物理帧进位、终点站稳通过 "+_rider.PhysicsCenter);
            if (Environment.GetEnvironmentVariable("PC3D_FLYWHEEL_FERRY")=="1")
            {
                _probe=new FlywheelFerryProbe();
                return;
            }
            Time.captureDeltaTime=0;
            Finish(0);
        }

        internal static void Shot(Camera main, Vector3 center, string name, float u, float v, float h,
            float elevation, float yaw, float size, int width, int height, bool original = false)
        {
            var root = new GameObject("FlywheelCapture");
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
                cam.backgroundColor = PixelartStageKit.Hex("1E7381");
                Vector3 offset = PixelartPilotScene.CameraDirection(elevation,yaw);
                Vector3 focus = center + new Vector3(-v,h,u);
                root.transform.position = focus + offset*31f;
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
                bool flight=name.StartsWith("ferry",StringComparison.Ordinal) ||
                            name.StartsWith("motionFerry",StringComparison.Ordinal);
                var notice=flight ? Object.FindFirstObjectByType<FlywheelFerryNotice>() : null;
                if (notice!=null) notice.Present(cam,true);
                cam.Render();
                if (notice!=null) notice.Present(main);
                RenderTexture.active = target;
                texture.ReadPixels(new Rect(0,0,width,height),0,0,false);
                texture.Apply(false,false);
                string file = Path.Combine(Folder,name+".png");
                if (name.StartsWith("motion",StringComparison.Ordinal))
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
                if (!_recording && !_checkingTravel) Debug.Log("[Flywheel] " + file);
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

        static void Finish(int code)
        {
            EditorApplication.update -= Tick;
            SessionState.SetBool(Armed,false);
            EditorApplication.Exit(code);
        }
    }
}
