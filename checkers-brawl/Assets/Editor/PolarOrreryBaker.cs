using System;
using System.Collections.Generic;
using System.IO;
using CheckersBrawl.Battle.Terrain;
using CheckersBrawl.Data.Levels;
using CheckersBrawl.EditorTools.SceneKits;
using CheckersBrawl.Rendering.Pixelart;
using CheckersBrawl.Rendering.PostLine;
using CheckersBrawl.SceneArt;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Element = CheckersBrawl.SceneArt.PolarOrreryMotion.Element;
using Object = UnityEngine.Object;

namespace CheckersBrawl.EditorTools
{
    /// <summary>星仪套件。本地运动枢轴控制星仪；冰雕面与碰撞代理独立，站立面不随外观磨削改动。</summary>
    [SceneKitBaker(PolarOrreryBaker.Key, PolarOrreryBaker.Number, new[] {1}, PolarOrreryBaker.Model, PolarOrreryBaker.Piece, "tools/blender/scene/polar/assemble.py")]
    public static class PolarOrreryBaker
    {
        public const int Number = 6;
        public const string Key = "polar_orrery";
        public const string Model = "Assets/Art/Models/SceneKit/PolarOrrery.fbx";
        public const string Piece = "Assets/Art/Models/SceneKit/PolarOrrery.prefab";
        const string Materials = "Assets/Art/Materials/PolarOrrery";

        public static void Bake()
        {
            var source = AssetImporter.GetAtPath(Model) as ModelImporter;
            if (source == null) throw new FileNotFoundException(Model);
            if (!source.useFileScale || !source.bakeAxisConversion || source.importAnimation ||
                source.materialImportMode != ModelImporterMaterialImportMode.ImportStandard ||
                source.importNormals != ModelImporterNormals.Import)
            {
                source.useFileScale = true;
                source.importNormals = ModelImporterNormals.Import;
                source.bakeAxisConversion = true;
                source.importAnimation = false;
                source.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
                source.SaveAndReimport();
            }
            if (!AssetDatabase.IsValidFolder(Materials))
                AssetDatabase.CreateFolder("Assets/Art/Materials", "PolarOrrery");

            var instance = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Model));
            instance.name = "PolarOrrery";
            try
            {
                var bodies = new List<PolarOrreryMotion.Body>();
                var converted = new Dictionary<string, Material>();
                Renderer sky = null;
                int count = 0;
                var blankets = new List<MeshRenderer>();
                var collisionMeshes = ReadCollisionMeshes(instance);
                foreach (var r in instance.GetComponentsInChildren<MeshRenderer>(true))
                {
                    string id = r.name;
                    var mats = r.sharedMaterials;
                    for (int i = 0; i < mats.Length; i++)
                    {
                        string slot = mats[i].name;
                        if (!converted.TryGetValue(slot, out var mapped))
                        {
                            mapped = MapMaterial(slot);
                            converted.Add(slot, mapped);
                        }
                        mats[i] = mapped;
                    }
                    r.sharedMaterials = mats;
                    if (id == "PolarBackdrop")
                    {
                        sky = r;
                        r.shadowCastingMode = ShadowCastingMode.Off;
                        r.receiveShadows = false;
                        continue;
                    }
                    if (id.StartsWith("Horizon_"))
                    {
                        r.shadowCastingMode = ShadowCastingMode.Off;
                        r.receiveShadows = false;
                        bodies.Add(new PolarOrreryMotion.Body { node = r.transform,
                            origin = r.transform.localPosition, rotation = r.transform.localRotation, element = Element.Distant });
                        continue;
                    }
                    if (id.StartsWith("RoofDrift_") || id.StartsWith("EaveIce_"))
                        r.shadowCastingMode = ShadowCastingMode.Off;
                    if (id.StartsWith("Powder_"))
                    {
                        r.shadowCastingMode = ShadowCastingMode.Off;
                        blankets.Add(r);
                    }
                    if (id.StartsWith("Shelf_"))
                    {
                        count++;
                        if (r.GetComponent<MeshFilter>().sharedMesh.vertexCount < 1400)
                            throw new InvalidDataException("冰崖显示网格不足以保连续轮廓：" + id);
                    }
                    if (collisionMeshes.TryGetValue(id,out var proxy))
                    {
                        if ((r.transform.localPosition-proxy.origin).sqrMagnitude > 1e-6f ||
                            Quaternion.Angle(r.transform.localRotation, proxy.rotation) > .001f ||
                            (r.transform.localScale-proxy.scale).sqrMagnitude > 1e-6f)
                            throw new InvalidDataException("冰架可见件与碰撞坐标不一致：" + id);
                        r.gameObject.AddComponent<TerrainSurfaceMarker>().collisionMesh = proxy.mesh;
                        collisionMeshes.Remove(id);
                    }
                    if (id.StartsWith("Mist_") || id.StartsWith("Calves_") ||
                        id.StartsWith("Sastrugi_") || id.StartsWith("Inlay_") || id.StartsWith("Chart_") || id == "Compass")
                        r.shadowCastingMode = ShadowCastingMode.Off;
                    if (id.StartsWith("Beacon_"))
                        r.gameObject.AddComponent<OutlineSeparate>();
                    else
                        r.gameObject.AddComponent<OutlineGroup>();
                    if (Moving(id, out var element))
                        bodies.Add(new PolarOrreryMotion.Body { node = r.transform, origin = r.transform.localPosition,
                            rotation = r.transform.localRotation, element = element });
                }
                if (collisionMeshes.Count != 0)
                    throw new InvalidDataException("没有显示件的冰架代理：" + string.Join(",",collisionMeshes.Keys));
                if (sky == null || count == 0) throw new InvalidDataException("星幕后景或冰架缺失");
                if (blankets.Count == 0 || !LevelAssetLibrary.TryGetLevel(Number, out var level))
                    throw new InvalidDataException("积雪表皮或关卡尺寸缺失");
                instance.AddComponent<PolarOrrerySnow>().Bind(blankets.ToArray(),
                    new Vector2(level.sizeX,level.sizeZ));
                var snow = MakeSnow(instance.transform);
                var opening = new GameObject("PolarBattleOpening").transform;
                opening.SetParent(instance.transform,false);
                opening.localPosition = new Vector3(-8f,4.1f,1.85f);
                instance.AddComponent<PolarOrreryMotion>().Bind(bodies.ToArray(), sky, snow, opening);
                instance.AddComponent<SceneSunShadow>();
                if (PrefabUtility.SaveAsPrefabAsset(instance, Piece) == null)
                    throw new IOException("极夜星仪 prefab 写入失败");
                Debug.Log($"[Polar] {count} 座冰架，{bodies.Count} 个运动部件。");
            }
            finally { Object.DestroyImmediate(instance); }
        }

        // 显示用 Blender 高模，站立与抛物线沿用原关卡碰撞。代理材质和渲染器不进 prefab。
        static Dictionary<string,(Mesh mesh, Vector3 origin, Quaternion rotation, Vector3 scale)>
            ReadCollisionMeshes(GameObject root)
        {
            var map = new Dictionary<string,(Mesh,Vector3,Quaternion,Vector3)>();
            foreach (var filter in root.GetComponentsInChildren<MeshFilter>(true))
            {
                const string key = "Collision_";
                if (!filter.name.StartsWith(key,StringComparison.Ordinal)) continue;
                Mesh mesh = filter.sharedMesh;
                if (mesh == null) throw new InvalidDataException("空碰撞网格：" + filter.name);
                var t = filter.transform;
                map.Add(filter.name.Substring(key.Length),(mesh,t.localPosition,t.localRotation,t.localScale));
                Object.DestroyImmediate(filter.gameObject);
            }
            return map;
        }

        static bool Moving(string name, out Element element)
        {
            if (name.StartsWith("Mist_")) element = Element.Mist;
            else if (name.StartsWith("Calves_")) element = Element.Ice;
            else if (name.StartsWith("Pennon_")) element = Element.Pennon;
            else if (name.StartsWith("Beacon_")) element = Element.Beacon;
            else if (name.StartsWith("PenguinHead_")) element = Element.PenguinLook;
            else { element = default; return false; }
            return true;
        }

        static Material MapMaterial(string name)
        {
            string[] parts = name.Split('_');
            if (parts.Length != 3 || parts[0] != "Polar" || !ColorUtility.TryParseHtmlString("#" + parts[2], out Color c))
                throw new InvalidDataException("未知极夜星仪材质：" + name);
            string key = parts[1];
            Material m;
            switch (key)
            {
                case "Sky":
                    m = NewMaterial("CheckersBrawl/PixelAuroraBackdrop");
                    // Battle 相机在不透明物体之后绘制 Skybox；原极光四边形不写深度。
                    // 保留它的远平面深度测试，放到天空盒之后、雪花之前，避免实战把夜色抹掉。
                    m.renderQueue = (int)RenderQueue.Transparent - 80;
                    m.SetFloat("_Intensity",1.66f);
                    m.SetFloat("_FlowSpeed",.65f);
                    break;
                case "FarLip": case "FarBlue": case "FarCold": case "FarNight":
                    m = NewMaterial("CheckersBrawl/PolarOrreryIcefall");
                    m.SetColor("_BaseColor",c);
                    break;
                case "Fracture":
                    m = NewMaterial("CheckersBrawl/PolarOrreryGlaze");
                    m.SetColor("_BaseColor",c);
                    m.SetColor("_ShadeColor",Hex("223A7D"));
                    m.SetColor("_SubsurfaceColor",Hex("6ADCF4"));
                    m.SetColor("_CrackColor",Hex("BBF3FF"));
                    m.SetFloat("_SnowBlend",.22f);
                    m.SetFloat("_CreaseMode",0f);
                    m.SetFloat("_OutlinePriority",PixelartMaterialFactory.OutlinePriorityGround);
                    break;
                case "SeaGlass": case "Lake":
                    m = NewMaterial("CheckersBrawl/PolarOrreryGlaze");
                    m.SetColor("_BaseColor",c);
                    m.SetColor("_ShadeColor",key == "Lake" ? Hex("305099") : Hex("1375AD"));
                    m.SetColor("_SubsurfaceColor",key == "Lake" ? Hex("79E7F6") : Hex("B1FEEF"));
                    m.SetColor("_CrackColor",Hex("F1FEFF"));
                    m.SetFloat("_SnowBlend",.45f);
                    // 连续冰面留剪影线，不因坡度内部自动起棱线。
                    m.SetFloat("_CreaseMode", 0f);
                    m.SetFloat("_OutlinePriority", PixelartMaterialFactory.OutlinePriorityGround);
                    break;
                case "RoofDrift":
                    m = NewMaterial("CheckersBrawl/PolarOrreryGlaze");
                    m.SetFloat("_SnowBlend",.964f);
                    m.SetFloat("_DrySnow",1f);
                    m.SetColor("_SnowColor",Hex("D6EBF9"));
                    m.SetColor("_SnowShadowColor",Hex("6F92B9"));
                    m.SetColor("_BaseColor",Hex("516992"));
                    m.SetColor("_ShadeColor",Hex("3F5376"));
                    m.SetColor("_CrackColor",Hex("EAF6FF"));
                    m.SetColor("_SubsurfaceColor",Hex("8AB5C8"));
                    m.SetFloat("_CreaseMode",0f);
                    m.SetFloat("_OutlinePriority",PixelartMaterialFactory.OutlinePriorityGround);
                    break;
                case "RoofSnow": case "LipSnow":
                    m = NewMaterial("CheckersBrawl/PolarOrreryGlaze");
                    m.SetFloat("_SnowBlend",.84f);
                    m.SetFloat("_DrySnow",1f);
                    m.SetColor("_SnowColor",Color.Lerp(c,Hex("A9D0EC"),.26f));
                    m.SetColor("_SnowShadowColor",Hex("7398C5"));
                    m.SetColor("_BaseColor",Hex("7A9DB7"));
                    m.SetColor("_ShadeColor",Hex("435E80"));
                    m.SetColor("_SubsurfaceColor",Hex("8AB5C8"));
                    m.SetColor("_CrackColor",Hex("C8DFF0"));
                    m.SetFloat("_OutlinePriority",PixelartMaterialFactory.OutlinePriorityGround);
                    break;
                case "PenguinBack": case "PenguinBreast": case "PenguinFeet": case "PenguinBeak": case "PenguinEye":
                case "Spruce": case "Oak": case "Gable": case "Slate": case "Iron":
                case "Stone": case "StonePale": case "Brownstone": case "Mullion":
                    // 普通木石在背光也要读得出，避免与发光冰使用同一亮度，也不压成黑皮。
                    m = PixelartMaterialFactory.Create("Polar_"+key,c,5f);
                    m.SetFloat("_UseToneColors",1f);
                    bool mineral = key == "Stone" || key == "StonePale" || key == "Brownstone";
                    m.SetColor("_HighlightColor",new Color(1.17f,1.19f,1.20f));
                    m.SetColor("_ShadowColor",mineral ? new Color(.75f,.79f,.9f) :
                        new Color(.69f,.75f,.86f));
                    m.SetFloat("_ThresholdGradientSize",.45f);
                    break;
                case "Amber": case "WarmInner":
                    m = PixelartMaterialFactory.Create("Polar_"+key,c,5f);
                    m.SetFloat("_UseToneColors",1f);
                    m.SetColor("_HighlightColor",key == "Amber" ? Hex("E5CDB0") : Hex("857585"));
                    m.SetColor("_ShadowColor",key == "Amber" ? Hex("AA8067") : Hex("5C506C"));
                    break;
                case "Powder": case "Snow": case "Cornice": case "Rime":
                case "Wall": case "Deep": case "Glass": case "Keel":
                    m = NewMaterial("CheckersBrawl/PolarOrreryGlaze");
                    bool powder = key == "Powder" || key == "Snow" || key == "Rime" || key == "Cornice";
                    bool deep = key == "Deep" || key == "Keel";
                    bool crystal = key == "Glass";
                    m.SetFloat("_SnowBlend", key == "Powder" ? 1f : powder ? .93f : crystal ? .32f : deep ? 0f : .16f);
                    m.SetColor("_SnowColor", key == "Snow" || key == "Powder" ? Hex("EAF7FC") : c);
                    m.SetColor("_SnowShadowColor", Hex("729ADC"));
                    m.SetColor("_BaseColor", powder ? Hex("65C5F8") : c);
                    m.SetColor("_ShadeColor", deep ? Hex("182C66") : crystal ? Hex("096AB6") : Hex("184B9C"));
                    m.SetColor("_CrackColor", powder ? Hex("89E4F5") : Hex("BBFEFF"));
                    m.SetColor("_SubsurfaceColor", deep ? Hex("158DD9") : Hex("4AF4F0"));
                    // 连续冰面留剪影线，不因坡度内部自动起棱线。
                    m.SetFloat("_CreaseMode", 0f);
                    m.SetFloat("_OutlinePriority", PixelartMaterialFactory.OutlinePriorityGround);
                    break;
                default:
                    m = PixelartMaterialFactory.Create("Polar_"+key,c,4f);
                    if (key == "Core" || key == "Light")
                    {
                        m.SetFloat("_UseToneColors",1f);
                        m.SetColor("_HighlightColor",key == "Core" ? Hex("C6FFF5") : Hex("FFF2BC"));
                        m.SetColor("_ShadowColor",key == "Core" ? Hex("1394AD") :
                            Hex("FFAF61"));
                        m.SetColor("_RimLightColor",new Color(1,.99f,.8f,.55f));
                    }
                    break;
            }
            return Persist(m, key);
        }

        static Color Hex(string code)
        {
            if (!ColorUtility.TryParseHtmlString("#"+code, out var color)) throw new FormatException(code);
            return color;
        }

        static Material NewMaterial(string name)
        {
            Shader shader = PixelartShaders.Load(name);
            if (shader == null) throw new InvalidDataException("缺少着色器 " + name);
            return new Material(shader);
        }

        static Material Persist(Material m, string key)
        {
            m.name = "Polar_" + key;
            var path = Materials + "/" + m.name + ".mat";
            var old = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (old == null)
            {
                AssetDatabase.CreateAsset(m, path);
                return m;
            }
            EditorUtility.CopySerialized(m,old);
            EditorUtility.SetDirty(old);
            Object.DestroyImmediate(m);
            return old;
        }

        static ParticleSystem MakeSnow(Transform parent)
        {
            var go = new GameObject("DiamondDust");
            go.transform.SetParent(parent,false);
            go.transform.localPosition = new Vector3(2,17,0);
            go.transform.localRotation = Quaternion.Euler(90,0,0);
            var snow = go.AddComponent<ParticleSystem>();
            snow.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            snow.useAutoRandomSeed = false;
            snow.randomSeed = 271828;
            var main = snow.main;
            main.playOnAwake = true;
            main.duration = 20;
            main.loop = true;
            main.prewarm = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(16,22);
            main.startSpeed = new ParticleSystem.MinMaxCurve(.85f,1.14f);
            main.startSize = new ParticleSystem.MinMaxCurve(.085f,.182f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(.59f,.94f,1,.72f),Color.white);
            main.maxParticles = 1980;
            var breeze = snow.noise;
            breeze.enabled = true;
            breeze.strength = .26f;
            breeze.frequency = .44f;
            breeze.scrollSpeed = .31f;
            breeze.quality = ParticleSystemNoiseQuality.Low;
            var shape = snow.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(61,45,.2f);
            var drift = snow.velocityOverLifetime;
            drift.enabled = true;
            drift.space = ParticleSystemSimulationSpace.World;
            drift.x = -.34f;
            drift.y = 0;
            drift.z = .16f;
            var emission = snow.emission;
            emission.rateOverTime = 96;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.sharedMaterial = Persist(NewMaterial("CheckersBrawl/PolarOrreryFlurry"), "Flake");
            return snow;
        }
    }
}
