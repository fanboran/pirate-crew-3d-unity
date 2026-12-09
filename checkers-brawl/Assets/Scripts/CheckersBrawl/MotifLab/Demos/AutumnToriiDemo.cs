using System;
using System.Collections.Generic;
using CheckersBrawl.Rendering.Pixelart;
using CheckersBrawl.Rendering.PostLine;
using CheckersBrawl.SceneArt;
using UnityEngine;
using MaterialProps = CheckersBrawl.Rendering.RenderGlobals.MaterialProps;
using Object = UnityEngine.Object;

namespace CheckersBrawl.MotifLab.Demos
{
    /// <summary>
    /// 暮秋樱庭（全链路标杆样板）：
    /// Blender 有机苔岩孤岛与外展浅滩池床 + 翘角明神鸟居 + 扭枝林木 + 雪见石灯笼 +
    /// 实算深度接触岸线、真实花瓣落水瞬间触点触发 1px 极细极浅微纹的静水池 +
    /// OutlineGroup/Separate/PixelMetal 亮边/焦点勾玉状态高亮与 SceneSunShadow 实时硬影。
    /// </summary>
    public sealed class AutumnToriiDemo : MotifDemoBase
    {
        const string PondShader = "CheckersBrawl/PixelMirrorPond";
        const float WaterLevelY = -0.35f;
        const float RippleDuration = 1.45f;
        const int MaxPetalRipples = 12;

        static readonly int Lantern0Id = Shader.PropertyToID("_Lantern0");
        static readonly int Lantern1Id = Shader.PropertyToID("_Lantern1");
        static readonly int Lantern2Id = Shader.PropertyToID("_Lantern2");
        static readonly int Lantern3Id = Shader.PropertyToID("_Lantern3");
        static readonly int PetalRipplesId = Shader.PropertyToID("_PetalRipples");

        readonly List<MotifLabMeshUtil.BillboardParticle> _petals = new List<MotifLabMeshUtil.BillboardParticle>(56);
        readonly List<Vector3> _verts = new List<Vector3>(224);
        readonly List<Color32> _colors = new List<Color32>(224);
        readonly List<int> _tris = new List<int>(336);
        readonly List<Vector2> _uvs = new List<Vector2>(224);
        readonly List<(Transform T, Vector3 Home, float Phase)> _lanterns = new List<(Transform, Vector3, float)>(2);
        readonly Vector4[] _lanternAnchors = new Vector4[4];
        readonly Vector4[] _petalRipples = new Vector4[MaxPetalRipples];

        GameObject _sourceModel;
        Transform _relicTransform;
        Vector3 _relicHomePos;
        Material _pondMat;
        Material _relicMat;
        Mesh _petalMesh;
        float _breezeBoost;

        public override string Id => "autumn-torii";

        public override void SetSourceModel(GameObject model)
        {
            _sourceModel = model;
        }

        public override MotifAtmosphere Atmosphere => new MotifAtmosphere
        {
            BackgroundColor = Hex("#1F1220"),
            AmbientColor = Hex("#523442"),
            SunColor = Hex("#FFB36A"),
            SunIntensity = 1.24f,
            SunEuler = new Vector3(34f, 128f, 0f),
            CastShadows = true,
            ShadowStrength = 0.85f,
            UseCloudShadow = false,
            DefaultFocus = new Vector3(0.4f, 1.15f, -0.2f),
            DefaultYaw = 0f,
            OrbitSpanXZ = 16.5f,
        };

        protected override void OnBuild()
        {
            _petals.Clear();
            _lanterns.Clear();
            Array.Clear(_lanternAnchors, 0, _lanternAnchors.Length);
            Array.Clear(_petalRipples, 0, _petalRipples.Length);
            _relicTransform = null;
            _pondMat = null;
            _relicMat = null;
            _breezeBoost = 0f;

            var slotMaterials = BuildSlotMaterials(out _relicMat);

            if (_sourceModel != null)
            {
                GameObject modelRoot = Object.Instantiate(_sourceModel, Root, false);
                modelRoot.name = "AutumnTorii_BlenderKit";
                ConfigureKitHierarchy(modelRoot.transform, slotMaterials);
            }

            _pondMat = MotifLabMeshUtil.LoadShaderMaterial(PondShader, "Autumn_PondMat", CreatedAssets);
            if (_pondMat != null)
            {
                _pondMat.SetFloat(MaterialProps.NoOutline, 1f);
                PushLanternAnchors();
                Shader.SetGlobalVectorArray(PetalRipplesId, _petalRipples);
            }

            Mesh pondMesh = MotifLabMeshUtil.BuildHorizontalPlaneMesh("AutumnPond_Mesh", 84f, 84f);
            MotifLabMeshUtil.SpawnMeshObject(Root, "TwilightPond", pondMesh, _pondMat,
                new Vector3(0f, WaterLevelY, 0f), Quaternion.identity, CreatedAssets,
                castShadows: false, receiveShadows: false);

            // Falling sakura & autumn blossom petals rendered AFTER water (Transparent+2, no DepthNormals)
            _petalMesh = MotifLabMeshUtil.CreateParticleMesh(Root, "AutumnFallingPetals", CreatedAssets);
            var rng = new System.Random(20261211);
            for (int i = 0; i < 54; i++)
            {
                double pick = rng.NextDouble();
                Color32 col = pick < 0.45
                    ? new Color32(255, 168, 198, 255)   // soft sakura pink
                    : (pick < 0.78
                        ? new Color32(248, 118, 152, 255) // warm rose blossom
                        : new Color32(252, 196, 134, 255)); // dusk golden petal

                float startY = 3.1f + (float)rng.NextDouble() * 1.9f;
                float fallSpeed = 0.72f + (float)rng.NextDouble() * 0.36f;
                float timeToWater = (startY - WaterLevelY) / fallSpeed;
                float period = timeToWater + RippleDuration;

                _petals.Add(new MotifLabMeshUtil.BillboardParticle
                {
                    Origin = new Vector3(
                        -0.8f + (float)(rng.NextDouble() - 0.5) * 14.0f,
                        startY,
                        (float)(rng.NextDouble() - 0.5) * 11.5f),
                    Velocity = new Vector3(0.45f, -fallSpeed, -0.26f),
                    Period = period,
                    Phase = (float)rng.NextDouble() * period,
                    DriftAmp = 0.34f + (float)rng.NextDouble() * 0.28f,
                    WidthPixels = 3f,
                    HeightPixels = 2f,
                    Color = col,
                });
            }
        }

        Dictionary<string, Material> BuildSlotMaterials(out Material relicMat)
        {
            var map = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);

            map["Autumn_Slate"] = MakeToonMat("Mat_Autumn_Slate", "#3B3746", 4f,
                PixelartMaterialFactory.CreaseModeAuto, PixelartMaterialFactory.OutlinePriorityGround);
            map["Autumn_Moss"] = MakeToonMat("Mat_Autumn_Moss", "#536D45", 4f,
                PixelartMaterialFactory.CreaseModeAuto, PixelartMaterialFactory.OutlinePriorityGround);
            map["Autumn_Paving"] = MakeToonMat("Mat_Autumn_Paving", "#92887F", 4f,
                PixelartMaterialFactory.CreaseModeAuto, PixelartMaterialFactory.OutlinePriorityGround);
            map["Autumn_RiverStone"] = MakeToonMat("Mat_Autumn_RiverStone", "#595462", 4f,
                PixelartMaterialFactory.CreaseModeAuto, PixelartMaterialFactory.OutlinePriorityGround);
            map["Autumn_PondBed"] = MakeToonMat("Mat_Autumn_PondBed", "#1D2130", 3f,
                PixelartMaterialFactory.CreaseModeOff, PixelartMaterialFactory.OutlinePriorityGround, noOutline: true);

            map["Autumn_Vermilion"] = MakeToonMat("Mat_Autumn_Vermilion", "#D83929", 4f,
                PixelartMaterialFactory.CreaseModeAuto, PixelartMaterialFactory.OutlinePriorityDefault);
            map["Autumn_TimberDark"] = MakeToonMat("Mat_Autumn_TimberDark", "#241B22", 3f,
                PixelartMaterialFactory.CreaseModeAuto, PixelartMaterialFactory.OutlinePriorityDefault);
            map["Autumn_StoneLantern"] = MakeToonMat("Mat_Autumn_StoneLantern", "#837D7B", 4f,
                PixelartMaterialFactory.CreaseModeAuto, PixelartMaterialFactory.OutlinePriorityDefault);
            map["Autumn_LanternPaper"] = MakeToonMat("Mat_Autumn_LanternPaper", "#FFD670", 2f,
                PixelartMaterialFactory.CreaseModeOff, PixelartMaterialFactory.OutlinePriorityDefault);

            map["Autumn_MapleBark"] = MakeToonMat("Mat_Autumn_MapleBark", "#3D2B27", 3f,
                PixelartMaterialFactory.CreaseModeAuto, PixelartMaterialFactory.OutlinePriorityDefault);
            // Warm sakura-autumn crown tones harmonizing with falling blossom petals
            map["Autumn_LeafRed"] = MakeToonMat("Mat_Autumn_LeafRed", "#E05A78", 4f,
                PixelartMaterialFactory.CreaseModeAuto, PixelartMaterialFactory.OutlinePriorityDefault);
            map["Autumn_LeafOrange"] = MakeToonMat("Mat_Autumn_LeafOrange", "#EE8298", 4f,
                PixelartMaterialFactory.CreaseModeAuto, PixelartMaterialFactory.OutlinePriorityDefault);
            map["Autumn_LeafGold"] = MakeToonMat("Mat_Autumn_LeafGold", "#F5AEC0", 4f,
                PixelartMaterialFactory.CreaseModeAuto, PixelartMaterialFactory.OutlinePriorityDefault);

            Material bronzeMat = MakeMetalMat("Mat_Autumn_BronzeGold", "#DFAC49", noOutline: false);
            if (bronzeMat != null)
                bronzeMat.SetColor(MaterialProps.RimLightColor, new Color(1.0f, 0.88f, 0.56f, 0.72f));
            map["Autumn_BronzeGold"] = bronzeMat;

            relicMat = MakeToonMat("Mat_Autumn_RelicCharm", "#46D4CF", 4f,
                PixelartMaterialFactory.CreaseModeBrighten, PixelartMaterialFactory.OutlinePrioritySmall,
                smoothness: 0.35f);
            if (relicMat != null)
                relicMat.SetColor(MaterialProps.RimLightColor, new Color(0.55f, 1.0f, 0.94f, 0.90f));
            map["Autumn_RelicCharm"] = relicMat;

            return map;
        }

        void ConfigureKitHierarchy(Transform kitRoot, Dictionary<string, Material> slotMaterials)
        {
            Transform floatTemplate = null;
            int lanternAnchorCursor = 0;

            for (int c = 0; c < kitRoot.childCount; c++)
            {
                Transform child = kitRoot.GetChild(c);
                string childName = child.name;

                if (childName == "Autumn_RelicCharm")
                {
                    child.gameObject.AddComponent<OutlineSeparate>();
                    _relicTransform = child;
                    _relicHomePos = child.localPosition;
                }
                else
                {
                    child.gameObject.AddComponent<OutlineGroup>();
                }

                if (childName.StartsWith("Autumn_StoneLantern", StringComparison.Ordinal) && lanternAnchorCursor < 2)
                {
                    Vector3 p = child.position;
                    _lanternAnchors[lanternAnchorCursor++] = new Vector4(p.x, p.y, p.z, 1f);
                }
                else if (childName == "Autumn_FloatLanternTemplate")
                {
                    floatTemplate = child;
                }

                ApplyMaterialsAndShadows(child, slotMaterials, isPondBed: childName == "Autumn_PondBed");
            }

            if (floatTemplate != null)
            {
                Vector3 homeA = new Vector3(-4.5f, -0.33f, -2.8f);
                floatTemplate.position = homeA;
                _lanterns.Add((floatTemplate, homeA, 0.0f));
                _lanternAnchors[2] = new Vector4(homeA.x, homeA.y, homeA.z, 1f);

                Vector3 homeB = new Vector3(2.3f, -0.33f, 3.8f);
                GameObject lanternB = Object.Instantiate(floatTemplate.gameObject, kitRoot, false);
                lanternB.name = "Autumn_FloatLantern_East";
                lanternB.transform.position = homeB;
                _lanterns.Add((lanternB.transform, homeB, 2.1f));
                _lanternAnchors[3] = new Vector4(homeB.x, homeB.y, homeB.z, 1f);
            }
        }

        static void ApplyMaterialsAndShadows(Transform node, Dictionary<string, Material> map, bool isPondBed)
        {
            MeshRenderer[] renderers = node.GetComponentsInChildren<MeshRenderer>(true);
            for (int r = 0; r < renderers.Length; r++)
            {
                MeshRenderer mr = renderers[r];
                mr.shadowCastingMode = isPondBed
                    ? UnityEngine.Rendering.ShadowCastingMode.Off
                    : UnityEngine.Rendering.ShadowCastingMode.On;
                // Pond bed does not self-receive shadows so deep bottom never clips against shadow frustum
                mr.receiveShadows = !isPondBed;

                Material[] shared = mr.sharedMaterials;
                Material[] replaced = new Material[shared.Length];
                for (int i = 0; i < shared.Length; i++)
                {
                    Material src = shared[i];
                    string cleanName = src != null ? src.name.Replace(" (Instance)", "").Trim() : string.Empty;
                    replaced[i] = map.TryGetValue(cleanName, out Material mapped) ? mapped : map["Autumn_Slate"];
                }
                mr.sharedMaterials = replaced;
            }
        }

        void PushLanternAnchors()
        {
            if (_pondMat == null)
                return;
            _pondMat.SetVector(Lantern0Id, _lanternAnchors[0]);
            _pondMat.SetVector(Lantern1Id, _lanternAnchors[1]);
            _pondMat.SetVector(Lantern2Id, _lanternAnchors[2]);
            _pondMat.SetVector(Lantern3Id, _lanternAnchors[3]);
        }

        static bool IsOpenPondWaterXZ(float x, float z)
        {
            // Keep touchdown ripples strictly outside rocky island shelves & stepping stones
            float dxMain = (x + 1.6f) / 3.9f;
            float dzMain = (z - 1.1f) / 3.4f;
            if (dxMain * dxMain + dzMain * dzMain < 1.0f)
                return false;

            float dxSide = (x - 4.5f) / 2.6f;
            float dzSide = (z + 2.7f) / 2.4f;
            if (dxSide * dxSide + dzSide * dzSide < 1.0f)
                return false;

            if ((x - 1.55f) * (x - 1.55f) + (z + 0.85f) * (z + 0.85f) < 0.8f * 0.8f)
                return false;
            if ((x - 2.28f) * (x - 2.28f) + (z + 1.78f) * (z + 1.78f) < 0.85f * 0.85f)
                return false;

            return true;
        }

        void UpdatePetalsAndTouchdownRipples(float simTime)
        {
            if (_petalMesh == null)
                return;

            _verts.Clear();
            _colors.Clear();
            _tris.Clear();
            _uvs.Clear();
            Array.Clear(_petalRipples, 0, _petalRipples.Length);

            Vector3 right = CameraTransform != null ? CameraTransform.right : Vector3.right;
            Vector3 up = CameraTransform != null ? CameraTransform.up : Vector3.up;
            float rad = -14f * Mathf.Deg2Rad;
            Vector3 r2 = right * Mathf.Cos(rad) + up * Mathf.Sin(rad);
            Vector3 u2 = -right * Mathf.Sin(rad) + up * Mathf.Cos(rad);
            float px = PixelScaleContract.ArtPixelMeters;

            int rippleCursor = 0;

            for (int i = 0; i < _petals.Count; i++)
            {
                MotifLabMeshUtil.BillboardParticle p = _petals[i];
                float age = Mathf.Repeat(simTime + p.Phase, p.Period);
                float hitAge = (p.Origin.y - WaterLevelY) / Mathf.Max(-p.Velocity.y, 0.1f);

                if (age >= hitAge)
                {
                    // Exact petal touchdown spot drives a faint hairline ripple & lets the petal rest on water briefly
                    float timeSinceHit = age - hitAge;
                    float hx = p.Origin.x + p.Velocity.x * hitAge + Mathf.Sin(hitAge * 2.4f + p.Phase) * p.DriftAmp;
                    float hz = p.Origin.z + p.Velocity.z * hitAge + Mathf.Cos(hitAge * 2.0f + p.Phase) * p.DriftAmp;
                    bool onOpenWater = IsOpenPondWaterXZ(hx, hz);
                    if (timeSinceHit < RippleDuration)
                    {
                        if (onOpenWater && rippleCursor < MaxPetalRipples)
                            _petalRipples[rippleCursor++] = new Vector4(hx, hz, timeSinceHit / RippleDuration, 1f);

                        if (onOpenWater)
                        {
                            float driftX = hx + timeSinceHit * 0.14f;
                            float driftZ = hz - timeSinceHit * 0.08f;
                            Vector3 waterPos = new Vector3(driftX, WaterLevelY + 0.03f, driftZ);
                            float restFade = Mathf.Clamp01(1f - timeSinceHit / RippleDuration);
                            Color32 restCol = p.Color;
                            restCol.a = (byte)Mathf.Clamp(Mathf.RoundToInt(p.Color.a * restFade * 0.85f), 0, 255);
                            Vector3 rHr = r2 * (p.WidthPixels * px * 0.45f);
                            Vector3 rHu = u2 * (p.HeightPixels * px * 0.45f);
                            int rs = _verts.Count;
                            _verts.Add(waterPos - rHr - rHu);
                            _verts.Add(waterPos + rHr - rHu);
                            _verts.Add(waterPos + rHr + rHu);
                            _verts.Add(waterPos - rHr + rHu);
                            _uvs.Add(new Vector2(0f, 0f));
                            _uvs.Add(new Vector2(1f, 0f));
                            _uvs.Add(new Vector2(1f, 1f));
                            _uvs.Add(new Vector2(0f, 1f));
                            for (int c = 0; c < 4; c++)
                                _colors.Add(restCol);
                            _tris.Add(rs); _tris.Add(rs + 1); _tris.Add(rs + 2);
                            _tris.Add(rs); _tris.Add(rs + 2); _tris.Add(rs + 3);
                        }
                    }
                    continue;
                }

                float fallProgress = age / Mathf.Max(hitAge, 0.05f);
                Vector3 pos = p.Origin + p.Velocity * age;
                pos.x += Mathf.Sin(age * 2.4f + p.Phase) * p.DriftAmp;
                pos.z += Mathf.Cos(age * 2.0f + p.Phase) * p.DriftAmp;

                // Fade gently in at top of cycle and fade neatly as it touches the pond
                float alphaFade = Mathf.Clamp01(Mathf.Min(fallProgress * 5f, (1f - fallProgress) * 4f + 0.25f));
                Color32 col = p.Color;
                col.a = (byte)Mathf.Clamp(Mathf.RoundToInt(p.Color.a * alphaFade), 0, 255);

                Vector3 hr = r2 * (p.WidthPixels * px * 0.5f);
                Vector3 hu = u2 * (p.HeightPixels * px * 0.5f);
                int s = _verts.Count;
                _verts.Add(pos - hr - hu);
                _verts.Add(pos + hr - hu);
                _verts.Add(pos + hr + hu);
                _verts.Add(pos - hr + hu);
                _uvs.Add(new Vector2(0f, 0f));
                _uvs.Add(new Vector2(1f, 0f));
                _uvs.Add(new Vector2(1f, 1f));
                _uvs.Add(new Vector2(0f, 1f));
                for (int c = 0; c < 4; c++)
                    _colors.Add(col);
                _tris.Add(s); _tris.Add(s + 1); _tris.Add(s + 2);
                _tris.Add(s); _tris.Add(s + 2); _tris.Add(s + 3);
            }

            _petalMesh.Clear();
            _petalMesh.SetVertices(_verts);
            _petalMesh.SetColors(_colors);
            _petalMesh.SetUVs(0, _uvs);
            _petalMesh.SetTriangles(_tris, 0);
            _petalMesh.bounds = new Bounds(Vector3.zero, new Vector3(36f, 24f, 36f));

            Shader.SetGlobalVectorArray(PetalRipplesId, _petalRipples);
        }

        public override void Step(float simTime, float deltaTime)
        {
            _breezeBoost = Mathf.Max(0f, _breezeBoost - deltaTime * 1.1f);

            for (int i = 0; i < _lanterns.Count; i++)
            {
                var (tr, home, ph) = _lanterns[i];
                if (tr == null) continue;
                Vector3 pos = new Vector3(
                    home.x + Mathf.Sin(simTime * 0.85f + ph) * 0.16f,
                    home.y + Mathf.Sin(simTime * 1.75f + ph) * 0.03f,
                    home.z + Mathf.Cos(simTime * 0.70f + ph) * 0.12f);
                tr.position = pos;
                tr.rotation = Quaternion.Euler(0f, 18f + Mathf.Sin(simTime * 0.55f + ph) * 10f, 0f);
                if (2 + i < _lanternAnchors.Length)
                    _lanternAnchors[2 + i] = new Vector4(pos.x, pos.y, pos.z, 1f);
            }

            if (_pondMat != null)
                PushLanternAnchors();

            if (_relicTransform != null)
            {
                _relicTransform.localPosition = _relicHomePos + new Vector3(0f, Mathf.Sin(simTime * 2.2f) * 0.09f, 0f);
                _relicTransform.localRotation = Quaternion.Euler(0f, simTime * 42f, 0f);
            }

            if (_relicMat != null)
            {
                float pulse = 0.65f + 0.30f * Mathf.Sin(simTime * 3.0f);
                _relicMat.SetColor(MaterialProps.RimLightColor, new Color(0.55f, 1.0f, 0.94f, pulse));
            }

            UpdatePetalsAndTouchdownRipples(simTime * (1f + _breezeBoost * 0.75f));
        }

        public override void TriggerAction() => _breezeBoost = 1.0f;
        public override void ResetState() => _breezeBoost = 0f;
    }
}
