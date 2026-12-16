using System;
using System.Collections.Generic;
using System.IO;
using CheckersBrawl.Battle;
using CheckersBrawl.Battle.Terrain;
using CheckersBrawl.Data.Levels;
using CheckersBrawl.EditorTools.SceneKits;
using CheckersBrawl.Rendering.Pixelart;
using CheckersBrawl.SceneArt;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CheckersBrawl.EditorTools
{
    public static class PolarOrreryReview
    {
        const string ScenePath = "Assets/Scenes/Pixelart/PixelartPolarOrrery.unity";
        const string Log = "[Polar]";

        [MenuItem("CheckersBrawl/烘焙/极夜星仪")]
        public static void Build()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            LevelDataMigrator.MigrateAll();
            LevelAssetLibrary.Reset();
            SceneKitBakeRegistry.BuildOne(PolarOrreryBaker.Key);
            if (!LevelAssetLibrary.TryGetLevel(PolarOrreryBaker.Number, out var level))
                throw new InvalidDataException("关卡未加载：" + LevelAssetLibrary.Diagnostic);
            var kit = AssetDatabase.LoadAssetAtPath<LevelSceneKitCatalog>("Assets/Data/Levels/SceneKitCatalog.asset");
            var placement = level.bakedPieces[0];
            if (!kit.TryFindPiece(level.levelNumber, placement.pieceId, out var prefab))
                throw new InvalidDataException("关卡套件未登记");
            var root = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            root.transform.position = new Vector3(placement.x,placement.y,placement.z);
            root.transform.rotation = Quaternion.Euler(0,placement.yawDeg,0);
            var sun = PixelartStageKit.CreateSunAndAmbient(null,true);
            sun.shadowStrength = 1f;
            RenderSettings.sun = sun;
            int count = TerrainSurfaceRules.EnsureColliders(root);
            Physics.SyncTransforms();
            var target = root.transform.position + Vector3.up*6f;
            var units = new GameObject("Crew");
            var head = PixelartStageKit.CrewHead();
            var red = PixelartStageKit.CrewRed();
            var blue = PixelartStageKit.CrewBlue();
            for (int i=0; i<level.units.Count; ++i)
            {
                var u = level.units[i];
                Vector3 top = new Vector3(u.x,60,u.z);
                if (!Physics.Raycast(top, Vector3.down, out var hit, 70, BattleLayers.TerrainMask)
                    || hit.point.y <= level.waterWorldY)
                    throw new InvalidDataException("出生点落空 " + top);
                Vector3 d = target - hit.point;
                var crew = PixelartStageKit.PlaceCrew(units.transform,u.typeName+"_"+i,hit.point,
                    Mathf.Atan2(d.x,d.z)*Mathf.Rad2Deg, u.teamIndex == 0 ? red : blue, head, Log);
                if (crew == null) throw new InvalidDataException("角色装配失败");
                Debug.Log(Log+" 出生点 "+i+" "+hit.point+" "+hit.transform.parent.name);
            }
            var go = new GameObject("PolarCamera");
            go.SetActive(false);
            go.tag = "MainCamera";
            var cam = go.AddComponent<Camera>();
            cam.orthographic = true;
            cam.nearClipPlane = .1f;
            cam.farClipPlane = 180;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(.025f,.0625f,.125f);
            Pose(cam,target,35,4,34f);
            var rig = go.AddComponent<PixelartCameraRig>();
            rig.deriveOrthographicSize = false;
            rig.sun = sun;
            rig.runInEditMode = true;
            go.SetActive(true);
            PixelartStageKit.AttachDebugOrbit(go,target);
            if (!EditorSceneManager.SaveScene(root.scene,ScenePath)) throw new IOException(ScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log($"{Log} 已保存 {ScenePath}，碰撞 {count}。");
        }

        static void Pose(Camera camera, Vector3 target, float pitch, float yaw, float size)
        {
            camera.orthographicSize = size;
            camera.transform.rotation = Quaternion.Euler(pitch,yaw,0);
            camera.transform.position = target - camera.transform.forward*60;
        }

        public static void BuildAndCapture()
        {
            Build();
            Capture();
        }

        static void CheckDressing(Transform root)
        {
            foreach (string erased in new[] { "Bastion_Atlas","Tropic","Bastion_Crescent_Sextant",
                "Zodiac","Compass","Bastion_FrozenLens","StarRay","Fin_L","Fin_R" })
                if (root.Find(erased) != null) throw new InvalidDataException("已撤陈设仍在场景："+erased);
            var baseRing = root.Find("Bastion_SnowHouse");
            if (baseRing == null) throw new InvalidDataException("北站圆雪屋缺失");
            for (int i=0; i<24; ++i)
            {
                float a = i*Mathf.PI/12f;
                Vector3 p = baseRing.position + new Vector3(Mathf.Cos(a)*2.14f,12f,Mathf.Sin(a)*2.14f);
                bool hasSupport = false;
                foreach (var hit in Physics.RaycastAll(p, Vector3.down, 15f, BattleLayers.TerrainMask))
                    if (hit.transform.parent.name == "Shelf_NorthPost" &&
                        Mathf.Abs(hit.point.y-baseRing.position.y) < .03f)
                        hasSupport = true;
                if (!hasSupport) throw new InvalidDataException("北站圆屋底圈外露："+p);
            }
            int birds = 0;
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>())
            {
                if (!r.name.StartsWith("PenguinBody_",StringComparison.Ordinal)) continue;
                if (r.transform.position.y >= -.4f || r.GetComponent<TerrainSurfaceMarker>() != null)
                    throw new InvalidDataException("企鹅进入了可打区域："+r.name);
                birds++;
            }
            if (birds!=5) throw new InvalidDataException("背风搁冰企鹅数量不符");
            Debug.Log(Log+" 北站圆屋整圈有冰架支撑（24/24），5 只企鹅处于落水线下，无战斗碰撞。");
        }

        public static void Capture()
        {
            EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            var motion = Object.FindObjectOfType<PolarOrreryMotion>();
            var cam = Camera.main;
            var glaze = PixelartShaders.Load("CheckersBrawl/PolarOrreryGlaze");
            if (glaze == null) throw new InvalidDataException("未找到冰层着色器");
            var rig = cam.GetComponent<PixelartCameraRig>();
            Vector3 c = motion.transform.position;
            var rt = new RenderTexture(2640,1980,24);
            var frame = new Texture2D(rt.width, rt.height, TextureFormat.RGB24,false);
            var old = RenderTexture.active;
            var folder = Path.GetFullPath("../temp/polar");
            Directory.CreateDirectory(folder);
            try
            {
                rig.enabled=false;
                cam.targetTexture=rt;
                rig.enabled=true;
                void Shot(string name, Vector3 aim,float angle,float azimuth,float halfHeight)
                {
                    Pose(cam, c+aim,angle,azimuth,halfHeight);
                    motion.Sample(1.45f,azimuth);
                    rig.PushLightGlobals();
                    cam.Render();
                    cam.Render();
                    // 部分变体在相机首帧才编译，错误时保留上一次可看的实拍。
                    if (ShaderUtil.ShaderHasError(glaze))
                        throw new InvalidDataException("冰层着色器编译失败：" + glaze.name);
                    RenderTexture.active=rt;
                    frame.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);
                    frame.Apply();
                    File.WriteAllBytes(Path.Combine(folder,name+".png"),frame.EncodeToPNG());
                    Debug.Log(Log+" 实拍 "+name);
                }
                Shot("overview",new Vector3(-3.5f,7.3f,1.0f),33,-3,34.4f);
                Shot("chart",new Vector3(-3.65f,5.5f,1.8f),76,0,38.7f);
                Shot("meridian",new Vector3(-20.25f,13.55f,11.25f),26,10,8.5f);
                Shot("village",new Vector3(-22.75f,7.6f,-4.6f),28,-9,9.2f);
                Shot("arena",new Vector3(-3.5f,3.9f,-10.15f),30,7,7.5f);
                Shot("wind",new Vector3(11.7f,7.75f,13.4f),29,14,4.8f);
                Shot("archive",new Vector3(-5.98f,11.8f,29.75f),27,-17,9.2f);
                Shot("gables",new Vector3(-35.8f,9.89f,-3.5f),28,-21,11.15f);
                Shot("boatyard",new Vector3(16.25f,4.93f,-23.5f),27,159,10.4f);
                Shot("workshop",new Vector3(-9.9f,5.43f,-9.1f),31,-17,5.46f);
                Shot("penguins",new Vector3(5.6f,-1.88f,-15.35f),32,24,2.15f);
                Shot("station",new Vector3(15,2.9f,-9.5f),30,24,7.5f);
                Shot("rift",new Vector3(-2.5f,6.4f,0),40,-25,36.4f);
                Shot("shelter",new Vector3(-25.07f,-2.12f,-12.0f),32,-9,2.24f);
#if UNITY_EDITOR
                // 与运行时雪层的编辑器探针同开关。离线编译的运行时程序集不包含 ReviewContact。
                var snow = motion.GetComponent<PolarOrrerySnow>();
                // 用定长接地点复核材质，不给普通实拍加假脚印。先验冰面，再验雪面、腾空与拖行。
                if (snow.ReviewContact(-1,c+new Vector3(-2.6f,3.5f,-12f),.4f,true) != 0)
                    throw new InvalidDataException("湖冰不应写入雪印");
                Vector3 contact = c+new Vector3(6.5f,2.5f,-13.9f);
                int first = snow.ReviewContact(-1,contact,.4f,true);
                if (first == 0 || snow.ReviewContact(-1,contact + Vector3.up,.4f,false) != first)
                    throw new InvalidDataException("雪面着地或腾空记号错误");
                int last = first;
                for (int step=0; step<=20; ++step)
                {
                    float u = step/20f;
                    var path = new Vector3(2+u*2.35f,0,.15f+.54f*u*u);
                    last = snow.ReviewContact(-1,contact+path,.4f,true);
                }
                if (last <= first*2) throw new InvalidDataException("未形成滑痕");
                Debug.Log($"{Log} 雪壳接触采样 {first}→{last}，冰面和跳跃间隙未写入。");
                Shot("snow-test",new Vector3(8.55f,2.6f,-13f),40,9,3.9f);
#endif
            }
            finally
            {
                RenderTexture.active=old;
                cam.targetTexture=null;
                rt.Release();
                Object.DestroyImmediate(rt);
                Object.DestroyImmediate(frame);
            }
            if (!LevelAssetLibrary.TryGetLevel(PolarOrreryBaker.Number, out var data)) throw new InvalidDataException("关卡未加载");
            Physics.SyncTransforms();
            CheckDressing(motion.transform);
            PolarOrreryRoutes.Check(motion.gameObject, data);
            var report = LevelAssetValidator.Validate();
            if (report.Errors.Count>0) throw new InvalidDataException(string.Join("\n",report.Errors));
            Debug.Log(Log+" 关卡资产、套件、内容校验通过");
        }
    }
}
