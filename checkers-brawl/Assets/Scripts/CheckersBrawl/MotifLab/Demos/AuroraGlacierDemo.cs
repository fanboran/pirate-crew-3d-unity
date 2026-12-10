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
    /// 极光冰川秘境（Blender 断裂冰川群岛 + 物理算法极光星幕）：
    /// 基于噪声多切片射线步进的真实极光帘幕与非规则抖动星野背景 +
    /// Blender 锯齿断层冰崖、斜切块状冰塔、悬空碎冰块与云海同源霜云絮 +
    /// 冰体次表面青蓝透光、内部裂纹与微风飘雪粒子。
    /// </summary>
    public sealed class AuroraGlacierDemo : MotifDemoBase
    {
        const string BackdropShader = "CheckersBrawl/PixelAuroraBackdrop";
        const string GlacierShader = "CheckersBrawl/PixelGlacierIce";

        static readonly int FlowSpeedId = Shader.PropertyToID("_FlowSpeed");
        static readonly int IntensityId = Shader.PropertyToID("_Intensity");
        static readonly int SnowBlendId = Shader.PropertyToID("_SnowBlend");
        static readonly int ShadeColorId = Shader.PropertyToID("_ShadeColor");
        static readonly int SubsurfaceColorId = Shader.PropertyToID("_SubsurfaceColor");
        static readonly int AuroraYawOffsetId = Shader.PropertyToID("_AuroraYawOffset");

        readonly List<MotifLabMeshUtil.BillboardParticle> _flakes = new List<MotifLabMeshUtil.BillboardParticle>(48);
        readonly List<Vector3> _verts = new List<Vector3>(192);
        readonly List<Color32> _colors = new List<Color32>(192);
        readonly List<int> _tris = new List<int>(288);
        readonly List<(Transform T, Vector3 Home, float Amp, float Freq, float Phase)> _floaters =
            new List<(Transform, Vector3, float, float, float)>(10);

        GameObject _sourceModel;
        Transform _crystalTransform;
        Vector3 _crystalHomePos;
        Transform _cloudsTransform;
        Vector3 _cloudsHomePos;
        Mesh _snowMesh;
        Material _backdropMat;
        Material _crystalMat;
        float _gustBoost;

        public override string Id => "aurora-glacier";

        public override void SetSourceModel(GameObject model)
        {
            _sourceModel = model;
        }

        public override MotifAtmosphere Atmosphere => new MotifAtmosphere
        {
            BackgroundColor = Hex("#061020"),
            AmbientColor = Hex("#3A5C88"),
            SunColor = Hex("#D6F2FF"),
            SunIntensity = 1.12f,
            SunEuler = new Vector3(44f, 138f, 0f),
            CastShadows = true,
            ShadowStrength = 0.72f,
            UseCloudShadow = false,
            DefaultFocus = new Vector3(-0.35f, 0.95f, 0.10f),
            DefaultYaw = 0f,
            OrbitSpanXZ = 17.5f,
        };

        protected override void OnBuild()
        {
            _flakes.Clear();
            _floaters.Clear();
            _crystalTransform = null;
            _cloudsTransform = null;
            _crystalMat = null;
            _gustBoost = 0f;
            Shader.SetGlobalFloat(AuroraYawOffsetId, 0f);

            // 1. Cylindrical polar sky dome & physical aurora curtain backdrop
            _backdropMat = MotifLabMeshUtil.LoadShaderMaterial(BackdropShader, "Aurora_BackdropMat", CreatedAssets);
            Mesh skyQuad = MotifLabMeshUtil.BuildQuadMesh("Aurora_BackdropQuad", 160f, 160f);
            CreatedAssets.Add(skyQuad);
            MotifLabMeshUtil.SpawnMeshObject(Root, "AuroraBackdrop", skyQuad, _backdropMat,
                Vector3.zero, Quaternion.identity, CreatedAssets, castShadows: false, receiveShadows: false);

            // 2. Blender-modeled fractured glacier archipelago
            Dictionary<string, Material> slotMaterials = BuildSlotMaterials(out _crystalMat);
            if (_sourceModel != null)
            {
                GameObject modelRoot = Object.Instantiate(_sourceModel, Root, false);
                modelRoot.name = "AuroraGlacier_BlenderKit";
                ConfigureKitHierarchy(modelRoot.transform, slotMaterials);
            }

            // 3. Crisp drifting polar snow flurries (renderQueue Transparent+2, zero DepthNormals)
            _snowMesh = MotifLabMeshUtil.CreateParticleMesh(Root, "AuroraSnowflakes", CreatedAssets);
            var rng = new System.Random(20261210);
            for (int i = 0; i < 44; i++)
            {
                bool bright = rng.NextDouble() < 0.52;
                _flakes.Add(new MotifLabMeshUtil.BillboardParticle
                {
                    Origin = new Vector3((float)(rng.NextDouble() - 0.5) * 16.5f, 6.2f, (float)(rng.NextDouble() - 0.5) * 12.5f),
                    Velocity = new Vector3(-0.32f, -(0.72f + (float)rng.NextDouble() * 0.55f), 0.14f),
                    Period = 4.6f + (float)rng.NextDouble() * 2.4f,
                    Phase = (float)rng.NextDouble() * 6f,
                    DriftAmp = 0.24f + (float)rng.NextDouble() * 0.30f,
                    WidthPixels = bright ? 2f : 1.5f,
                    HeightPixels = bright ? 2f : 1.5f,
                    Color = bright ? new Color32(236, 250, 255, 225) : new Color32(150, 240, 226, 175),
                });
            }
        }

        Dictionary<string, Material> BuildSlotMaterials(out Material crystalMat)
        {
            var map = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);

            Material snowMat = MotifLabMeshUtil.LoadShaderMaterial(GlacierShader, "Mat_Aurora_SnowCrust", CreatedAssets);
            if (snowMat != null)
            {
                snowMat.SetFloat(SnowBlendId, 0.92f);
                snowMat.SetFloat(MaterialProps.OutlinePriority, PixelartMaterialFactory.OutlinePriorityGround);
            }
            map["Aurora_SnowCrust"] = snowMat;

            Material wallMat = MotifLabMeshUtil.LoadShaderMaterial(GlacierShader, "Mat_Aurora_GlacierWall", CreatedAssets);
            if (wallMat != null)
            {
                wallMat.SetFloat(SnowBlendId, 0.14f);
                wallMat.SetColor(MaterialProps.BaseColor, Hex("#70CCF2"));
                wallMat.SetColor(ShadeColorId, Hex("#275E9E"));
                wallMat.SetColor(SubsurfaceColorId, Hex("#38EED4"));
                wallMat.SetFloat(MaterialProps.OutlinePriority, PixelartMaterialFactory.OutlinePriorityGround);
            }
            map["Aurora_GlacierWall"] = wallMat;

            Material deepMat = MotifLabMeshUtil.LoadShaderMaterial(GlacierShader, "Mat_Aurora_DeepIce", CreatedAssets);
            if (deepMat != null)
            {
                deepMat.SetFloat(SnowBlendId, 0.0f);
                deepMat.SetColor(MaterialProps.BaseColor, Hex("#3F99DF"));
                deepMat.SetColor(ShadeColorId, Hex("#163D76"));
                deepMat.SetColor(SubsurfaceColorId, Hex("#24D4C0"));
                deepMat.SetFloat(MaterialProps.OutlinePriority, PixelartMaterialFactory.OutlinePriorityDefault);
            }
            map["Aurora_DeepIce"] = deepMat;

            map["Aurora_PolarSlate"] = MakeToonMat("Mat_Aurora_PolarSlate", "#2B3B55", 4f,
                PixelartMaterialFactory.CreaseModeAuto, PixelartMaterialFactory.OutlinePriorityDefault);

            crystalMat = MakeToonMat("Mat_Aurora_CrystalCore", "#3CF5CA", 4f,
                PixelartMaterialFactory.CreaseModeBrighten, PixelartMaterialFactory.OutlinePrioritySmall,
                smoothness: 0.35f);
            if (crystalMat != null)
                crystalMat.SetColor(MaterialProps.RimLightColor, new Color(0.45f, 1.0f, 0.90f, 0.90f));
            map["Aurora_CrystalCore"] = crystalMat;

            // CloudSea-style polar frost wisps: bright crisp CloudWhite/CloudShade tone colors matching CloudSea
            Material frostCloud = MakeToonMat("Mat_Aurora_FrostCloud", "#F4FAFF", 3f,
                PixelartMaterialFactory.CreaseModeOff, PixelartMaterialFactory.OutlinePriorityGround);
            if (frostCloud != null)
            {
                frostCloud.SetFloat("_UseToneColors", 1f);
                frostCloud.SetColor(MaterialProps.HighlightColor, Hex("#F6FBFF"));
                frostCloud.SetColor(MaterialProps.ShadowColor, Hex("#A8C8EE"));
            }
            map["Aurora_FrostCloud"] = frostCloud;

            Material cloudShade = MakeToonMat("Mat_Aurora_CloudShade", "#B5D2F4", 3f,
                PixelartMaterialFactory.CreaseModeOff, PixelartMaterialFactory.OutlinePriorityGround);
            if (cloudShade != null)
            {
                cloudShade.SetFloat("_UseToneColors", 1f);
                cloudShade.SetColor(MaterialProps.HighlightColor, Hex("#CBE0FA"));
                cloudShade.SetColor(MaterialProps.ShadowColor, Hex("#7EA3D4"));
            }
            map["Aurora_CloudShade"] = cloudShade;

            return map;
        }

        void ConfigureKitHierarchy(Transform kitRoot, Dictionary<string, Material> slotMaterials)
        {
            int floatSeed = 0;
            for (int c = 0; c < kitRoot.childCount; c++)
            {
                Transform child = kitRoot.GetChild(c);
                string childName = child.name;
                bool isCloud = childName == "Aurora_FrostClouds";

                if (childName == "Aurora_CrystalCore")
                {
                    child.gameObject.AddComponent<OutlineSeparate>();
                    _crystalTransform = child;
                    _crystalHomePos = child.localPosition;
                }
                else
                {
                    child.gameObject.AddComponent<OutlineGroup>();
                }

                if (isCloud)
                {
                    _cloudsTransform = child;
                    _cloudsHomePos = child.localPosition;
                }
                else if (childName.StartsWith("Aurora_Shard_", StringComparison.Ordinal) ||
                         childName.StartsWith("Aurora_StepFloe_", StringComparison.Ordinal) ||
                         childName == "Aurora_CalvedEast")
                {
                    float amp = childName.StartsWith("Aurora_Shard_", StringComparison.Ordinal) ? 0.085f : 0.045f;
                    _floaters.Add((child, child.localPosition, amp, 1.05f + floatSeed * 0.17f, floatSeed * 1.3f));
                    floatSeed++;
                }

                ApplyMaterialsAndShadows(child, slotMaterials, isCloud);
            }
        }

        static void ApplyMaterialsAndShadows(Transform node, Dictionary<string, Material> map, bool isCloud)
        {
            MeshRenderer[] renderers = node.GetComponentsInChildren<MeshRenderer>(true);
            for (int r = 0; r < renderers.Length; r++)
            {
                MeshRenderer mr = renderers[r];
                mr.shadowCastingMode = isCloud
                    ? UnityEngine.Rendering.ShadowCastingMode.Off
                    : UnityEngine.Rendering.ShadowCastingMode.On;
                mr.receiveShadows = !isCloud;

                Material[] shared = mr.sharedMaterials;
                Material[] replaced = new Material[shared.Length];
                for (int i = 0; i < shared.Length; i++)
                {
                    Material src = shared[i];
                    string cleanName = src != null ? src.name.Replace(" (Instance)", "").Trim() : string.Empty;
                    replaced[i] = map.TryGetValue(cleanName, out Material mapped) ? mapped : map["Aurora_GlacierWall"];
                }
                mr.sharedMaterials = replaced;
            }
        }

        public override void Step(float simTime, float deltaTime)
        {
            _gustBoost = Mathf.Max(0f, _gustBoost - deltaTime * 1.15f);

            float yawTurn = CameraTransform != null ? Mathf.Repeat(CameraTransform.eulerAngles.y / 360f, 1f) : 0f;
            Shader.SetGlobalFloat(AuroraYawOffsetId, yawTurn);

            if (_backdropMat != null)
            {
                _backdropMat.SetFloat(FlowSpeedId, 0.65f + _gustBoost * 1.1f);
                _backdropMat.SetFloat(IntensityId, 1.25f + _gustBoost * 0.45f);
            }

            if (_crystalTransform != null)
            {
                _crystalTransform.localPosition = _crystalHomePos + new Vector3(0f, Mathf.Sin(simTime * 2.1f) * 0.08f, 0f);
                _crystalTransform.localRotation = Quaternion.Euler(0f, simTime * 38f, 0f);
            }

            if (_crystalMat != null)
            {
                float pulse = 0.68f + 0.28f * Mathf.Sin(simTime * 2.8f) + _gustBoost * 0.25f;
                _crystalMat.SetColor(MaterialProps.RimLightColor, new Color(0.45f, 1.0f, 0.90f, Mathf.Clamp01(pulse)));
            }

            if (_cloudsTransform != null)
            {
                _cloudsTransform.localPosition = _cloudsHomePos + new Vector3(
                    Mathf.Sin(simTime * 0.45f) * 0.22f,
                    Mathf.Cos(simTime * 0.70f) * 0.05f,
                    0f);
            }

            for (int i = 0; i < _floaters.Count; i++)
            {
                var (tr, home, amp, freq, ph) = _floaters[i];
                if (tr != null)
                    tr.localPosition = home + new Vector3(0f, Mathf.Sin(simTime * freq + ph) * amp, 0f);
            }

            MotifLabMeshUtil.UpdateBillboardParticles(
                _snowMesh, _flakes, _verts, _colors, _tris,
                CameraTransform, simTime * (1f + _gustBoost * 0.6f));
        }

        public override void TriggerAction() => _gustBoost = 1.0f;
        public override void ResetState() => _gustBoost = 0f;

        public override void Cleanup()
        {
            Shader.SetGlobalFloat(AuroraYawOffsetId, 0f);
            base.Cleanup();
        }
    }
}
