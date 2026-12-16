using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CheckersBrawl.Data;
using CheckersBrawl.Rendering;
using CheckersBrawl.Rendering.Pixelart;
using CheckersBrawl.Roguelike;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace CheckersBrawl.EditorTools
{
    /// <summary>道具只负责外观。本装配器生成原生材质、纯渲染 prefab 和独立陈列，不进入关卡注册。</summary>
    public static class GameplayPropGallery
    {
        const string ModelFolder = "Assets/Art/Models/GameplayProps";
        const string MaterialFolder = "Assets/Art/Materials/GameplayProps";
        const string PrefabFolder = "Assets/Prefabs/CheckersBrawl/GameplayProps";
        public const string ScenePath = "Assets/Scenes/Lab/GameplayPropGallery.unity";

        [Serializable] sealed class Entry
        {
            public string name, label, group, key, pivot;
            public int triangles;
            public string[] slots;
        }
        [Serializable] sealed class Slot
        {
            public string slot, hex;
        }
        [Serializable] sealed class Catalog
        {
            public Entry[] items;
            public Slot[] palette;
        }
        static readonly string[] Groups = { "空投·待领", "空投·触发", "空投", "武器", "投掷物", "弹药", "构筑" };
        static readonly string[] Captions = { "01_空投待领", "02_空投触发", "03_箱形对照", "04_武器", "05_投掷物", "06_弹药", "07_构筑" };
        static readonly Vector3 View = new Vector3(.292f,.5f,-.815f).normalized;
        static readonly Quaternion CameraPose = Quaternion.LookRotation(-View,Vector3.up);
        static readonly Vector3 Right = CameraPose * Vector3.right;
        static readonly Vector3 Away = new Vector3(-View.x,0,-View.z).normalized;

        [MenuItem("CheckersBrawl/道具图鉴/重建材质、预制体和图鉴")]
        public static void Build()
        {
            Bake(ReadCatalog(), null);
        }

        [MenuItem("CheckersBrawl/道具图鉴/重建并抓 PostLine 图")]
        public static void BuildAndCapture()
        {
            string output = Environment.GetEnvironmentVariable("PC3D_PROPS_OUT");
            if (string.IsNullOrWhiteSpace(output))
                output = Path.GetFullPath(Path.Combine(Application.dataPath,"../../temp/scene-review/gameplay-props"));
            Bake(ReadCatalog(),output);
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }

        static Catalog ReadCatalog()
        {
            var data=AssetDatabase.LoadAssetAtPath<TextAsset>(ModelFolder+"/prop-index.json");
            if (data==null) throw new InvalidOperationException("[GameplayProp] 请先从 Blender 导出模型及索引");
            var catalog=JsonUtility.FromJson<Catalog>(data.text);
            if (catalog?.items==null || catalog.items.Length==0 || catalog.palette==null ||
                catalog.items.Select(x=>x.name).Distinct().Count()!=catalog.items.Length)
                throw new InvalidOperationException("[GameplayProp] 造型索引缺项或文件名重复");
            foreach (Entry e in catalog.items)
            {
                if (!Groups.Contains(e.group) || e.triangles<=0 || e.slots==null || e.slots.Length>8 ||
                    (e.pivot!="ground" && e.pivot!="center"))
                    throw new InvalidOperationException("[GameplayProp] 资产声明无效 "+e.name);
                foreach (var k in e.key.Split(';'))
                {
                    bool valid=
                        k.StartsWith("WeaponId.",StringComparison.Ordinal) ?
                            Enum.TryParse<WeaponId>(k.Substring(9),false,out _) :
                        k.StartsWith("RoguelikeWeaponId.",StringComparison.Ordinal) ?
                            Enum.TryParse<RoguelikeWeaponId>(k.Substring(18),false,out _) :
                        k.StartsWith("AttachmentId.",StringComparison.Ordinal) ?
                            Enum.TryParse<AttachmentId>(k.Substring(13),false,out _) :
                        k.StartsWith("BreakFrameId.",StringComparison.Ordinal) ?
                            Enum.TryParse<BreakFrameId>(k.Substring(13),false,out _) :
                        !k.Contains('.');
                    if (!valid) throw new InvalidOperationException("[GameplayProp] 未知内容键 "+k);
                }
            }
            return catalog;
        }

        static void Bake(Catalog data,string output)
        {
            PixelartStageKit.EnsureFolder(MaterialFolder);
            PixelartStageKit.EnsureFolder(PrefabFolder);
            var shader=PixelartShaders.Load(RenderGlobals.ToonLitShaderName);
            if (shader==null) throw new InvalidOperationException("没有可用于道具的 PostLine 物体材质");
            var used=new HashSet<string>(data.items.SelectMany(x=>x.slots),StringComparer.Ordinal);
            var materials=new Dictionary<string,Material>(StringComparer.Ordinal);
            foreach (var slot in data.palette)
            {
                if (!used.Contains(slot.slot)) continue;
                if (!ColorUtility.TryParseHtmlString(slot.hex,out Color color))
                    throw new InvalidOperationException("[GameplayProp] 无效颜色 "+slot.slot);
                string path=MaterialFolder+"/"+slot.slot+".mat";
                var mat=AssetDatabase.LoadAssetAtPath<Material>(path);
                if (mat==null)
                {
                    mat=new Material(shader){name=slot.slot};
                    AssetDatabase.CreateAsset(mat,path);
                }
                mat.shader=shader;
                PixelartMaterialFactory.Configure(mat,color,3f,1f,1f);
                EditorUtility.SetDirty(mat);
                materials.Add(slot.slot,mat);
            }
            var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var shots=new Dictionary<Entry,GameObject>();
            var rows=new GameObject[Groups.Length];
            for (int r=0;r<Groups.Length;r++)
            {
                var root=rows[r]=new GameObject(Captions[r]);
                var group=data.items.Where(x=>x.group==Groups[r]).ToArray();
                int count=group.Length;
                for(int i=0;i<count;i++)
                {
                    var entry=group[i];
                    var prefab=WritePrefab(entry,materials);
                    var instance=(GameObject)PrefabUtility.InstantiatePrefab(prefab,root.transform);
                    Vector3 p=Right*((i-(count-1)/2f)*2.12f)+Away*(((Groups.Length-1)*.5f-r)*3.45f);
                    var visual=BoundsOf(instance);
                    instance.transform.position=p-Vector3.up*visual.min.y;
                    // Game 层级的中文标签不混进资产名，用户可以按名字筛选。
                    instance.name=entry.label+" · "+entry.name;
                    shots.Add(entry,instance);
                }
            }
            var sun=PixelartStageKit.CreateSunAndAmbient(null,true);
            var main=CreateCamera(sun);
            Vector3 center=Vector3.up*.38f;
            SetCamera(main,center,View,7.0f,3840,2160);
            if (!EditorSceneManager.SaveScene(scene,ScenePath))
                throw new InvalidOperationException("[GameplayProp] 不能保存独立图鉴");
            AssetDatabase.SaveAssets();
            if (output==null)
            {
                Debug.Log("[GameplayProp] 图鉴可用："+ScenePath);
                return;
            }

            Directory.CreateDirectory(output);
            var native=Path.Combine(output,"unity");
            Directory.CreateDirectory(native);
            Capture(main,native,"overview",3840,2160);
            for (int r=0;r<rows.Length;r++)
            {
                for (int k=0;k<rows.Length;k++) rows[k].SetActive(k==r);
                // 1080p、2×、原生 36 艺术像素/世界米，用于核对实际战斗尺寸。
                var pos=Away*(((Groups.Length-1)*.5f-r)*3.45f)+Vector3.up*.52f;
                SetCamera(main,pos,View,7.5f,1920,1080);
                Capture(main,native,"native-"+r,1920,1080);
                SetCamera(main,pos,View,3.55f,1920,1080);
                Capture(main,native,"group-"+r,1920,1080);
            }

            foreach (GameObject row in rows) row.SetActive(true);
            var detail=Path.Combine(native,"detail");
            Directory.CreateDirectory(detail);
            foreach(var kv in shots)
            {
                foreach (var other in shots.Values) other.SetActive(other==kv.Value);
                Bounds b=BoundsOf(kv.Value);
                float zoom=Mathf.Max(b.size.x, b.size.z, b.size.y)*.65f;
                SetCamera(main,b.center,View,zoom,480,360);
                Capture(main,detail,kv.Key.name,480,360);
            }
            if (ShaderUtil.ShaderHasError(shader))
                throw new InvalidOperationException("[GameplayProp] PostLine 物体材质出图报错");
            // 恢复场景中的正式陈列，验收取景不写回。
            foreach (var o in shots.Values) o.SetActive(true);
            SetCamera(main,center,View,7.0f,3840,2160);
            EditorSceneManager.SaveScene(scene,ScenePath);
            Debug.Log("[GameplayProp] "+data.items.Length+" 个模型、"+materials.Count+" 份槽材质，原生实拍 "+native);
        }

        static GameObject WritePrefab(Entry e,Dictionary<string,Material> materials)
        {
            string modelPath=ModelFolder+"/"+e.name+".fbx";
            var importer=AssetImporter.GetAtPath(modelPath) as ModelImporter;
            if (importer==null) throw new InvalidOperationException("[GameplayProp] 缺 FBX "+modelPath);
            if (!importer.useFileScale || !importer.bakeAxisConversion || importer.importAnimation || importer.importCameras ||
                importer.importLights || importer.materialImportMode!=ModelImporterMaterialImportMode.ImportStandard)
            {
                importer.useFileScale=true;
                importer.useFileUnits=true;
                importer.bakeAxisConversion=true;
                importer.importAnimation=false;
                importer.importCameras=false;
                importer.importLights=false;
                importer.importNormals=ModelImporterNormals.Import;
                importer.materialImportMode=ModelImporterMaterialImportMode.ImportStandard;
                importer.SaveAndReimport();
            }
            var model=AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            var root=new GameObject(e.name);
            try
            {
                var visual=(GameObject)PrefabUtility.InstantiatePrefab(model,root.transform);
                var renderers=visual.GetComponentsInChildren<MeshRenderer>(true);
                if(renderers.Length!=1 || visual.GetComponentsInChildren<Collider>(true).Length!=0 ||
                    visual.GetComponentsInChildren<Rigidbody>(true).Length!=0)
                    throw new InvalidOperationException("[GameplayProp] 纯模型结构不合规 "+e.name);
                var renderer=renderers[0];
                var slots=renderer.sharedMaterials;
                if (slots.Length!=e.slots.Length)
                    throw new InvalidOperationException("[GameplayProp] FBX 与索引槽数不符 "+e.name);
                for (int i=0;i<slots.Length;i++)
                {
                    string name=slots[i]!=null ? slots[i].name : "";
                    if (!e.slots.Contains(name) || !materials.TryGetValue(name,out var painted))
                        throw new InvalidOperationException("[GameplayProp] FBX 未登记材质 "+e.name+"/"+name);
                    slots[i]=painted;
                }
                renderer.sharedMaterials=slots;
                int submesh=renderer.GetComponent<MeshFilter>().sharedMesh.subMeshCount;
                if(submesh!=slots.Length)
                    throw new InvalidOperationException("[GameplayProp] 子网格数与槽数不一致 "+e.name);
                var b=renderer.bounds;
                if (b.size.y<.08f || b.size.y>3f ||
                    Math.Abs(e.pivot=="center" ? b.center.y : b.min.y)>.03f)
                    throw new InvalidOperationException("[GameplayProp] 工程单位或枢轴不符 "+e.name+" "+b);
                string path=PrefabFolder+"/"+e.name+".prefab";
                var built=PrefabUtility.SaveAsPrefabAsset(root,path,out bool saved);
                if (!saved || built==null) throw new InvalidOperationException("[GameplayProp] 预制体未保存 "+path);
                return built;
            }
            finally { Object.DestroyImmediate(root); }
        }

        static Bounds BoundsOf(GameObject obj) => obj.GetComponentInChildren<MeshRenderer>(true).bounds;

        static Camera CreateCamera(Light sun)
        {
            var go=new GameObject("PostLine 图鉴相机"){tag="MainCamera"};
            go.SetActive(false);
            var cam=go.AddComponent<Camera>();
            var rig=go.AddComponent<PixelartCameraRig>();
            rig.runInEditMode=true;
            rig.deriveOrthographicSize=false;
            rig.sun=sun;
            go.SetActive(true);
            return cam;
        }

        static void SetCamera(Camera cam,Vector3 focus,Vector3 direction,float size,int width,int height)
        {
            cam.transform.SetPositionAndRotation(focus+direction*15f,Quaternion.LookRotation(-direction,Vector3.up));
            cam.aspect=(float)width/height;
            cam.orthographic=true;
            cam.orthographicSize=size;
            cam.nearClipPlane=.2f;
            cam.farClipPlane=55f;
            cam.clearFlags=CameraClearFlags.SolidColor;
            cam.backgroundColor=new Color32(49,57,76,255);
        }

        static void Capture(Camera cam,string folder,string key,int w,int h)
        {
            var target=RenderTexture.GetTemporary(w,h,24,RenderTextureFormat.ARGB32);
            var old=RenderTexture.active;
            var image=new Texture2D(w,h,TextureFormat.RGB24,false);
            var rig=cam.GetComponent<PixelartCameraRig>();
            try
            {
                // 离屏出图不跨 Update。先挂 RT 再重启图鉴自身的 rig，不能沿用窗口缓存的画布。
                rig.enabled=false;
                cam.targetTexture=target;
                rig.enabled=true;
                if (rig.RenderWidth!=w/rig.PixelScale || rig.RenderHeight!=h/rig.PixelScale)
                    throw new InvalidOperationException("[GameplayProp] 离屏画布尺寸不符 "+key);
                rig.PushLightGlobals();
                cam.Render();
                RenderTexture.active=target;
                image.ReadPixels(new Rect(0,0,w,h),0,0,false);
                image.Apply(false,false);
                RequireFramedModel(image,key);
                File.WriteAllBytes(Path.Combine(folder,key+".png"),image.EncodeToPNG());
            }
            finally
            {
                rig.enabled=false;
                cam.targetTexture=null;
                rig.enabled=true;
                RenderTexture.active=old;
                RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(image);
            }
        }

        static void RequireFramedModel(Texture2D image,string key)
        {
            var background=image.GetPixel(0,0);
            int different=0;
            for(int y=image.height/10;y<image.height*9/10;y+=4)
            for(int x=image.width/10;x<image.width*9/10;x+=4)
            {
                var c=image.GetPixel(x,y);
                var delta=Mathf.Abs(c.r-background.r)+Mathf.Abs(c.g-background.g)+Mathf.Abs(c.b-background.b);
                if (delta>.05f && ++different>=8) return;
            }
            throw new InvalidOperationException("[GameplayProp] 取景为空或只在边缘 "+key);
        }
    }
}
