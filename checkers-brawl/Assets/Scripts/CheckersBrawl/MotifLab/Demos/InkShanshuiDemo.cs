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
    /// 水墨丹青意境（Blender 斧劈皴奇峰群岛 + 反宇飞檐观云亭 + 悬崖迎客松 + 云海同源三层立体体积流云）：
    /// 宣纸留白背景 + 青绿水墨皴崖与三层观云山台 + 朱砂亭柱与独立描边篆印灵石焦点
    /// + 三层舒卷游走的立体体积云带 + 无描边墨瓣松针微风飘絮。
    /// </summary>
    public sealed class InkShanshuiDemo : MotifDemoBase
    {
        const string InkShader = "CheckersBrawl/PixelInkWash";

        static readonly int PaperColorId = Shader.PropertyToID("_PaperColor");
        static readonly int MidInkColorId = Shader.PropertyToID("_MidInkColor");
        static readonly int DarkInkColorId = Shader.PropertyToID("_DarkInkColor");
        static readonly int QingLvColorId = Shader.PropertyToID("_QingLvColor");
        static readonly int QingLvBlendId = Shader.PropertyToID("_QingLvBlend");
        static readonly int ToneBiasId = Shader.PropertyToID("_ToneBias");
        static readonly int MistFadeBottomId = Shader.PropertyToID("_MistFadeBottom");
        static readonly int MistFadeRangeId = Shader.PropertyToID("_MistFadeRange");
        static readonly int SealFactorId = Shader.PropertyToID("_SealFactor");
        static readonly int SealAccentColorId = Shader.PropertyToID("_SealAccentColor");

        readonly List<MotifLabMeshUtil.BillboardParticle> _motes = new List<MotifLabMeshUtil.BillboardParticle>(36);
        readonly List<Vector3> _verts = new List<Vector3>(144);
        readonly List<Color32> _colors = new List<Color32>(144);
        readonly List<int> _tris = new List<int>(216);

        readonly List<(Transform T, Vector3 Home, float Amp, float Freq, float Phase)> _floatPeaks =
            new List<(Transform, Vector3, float, float, float)>(8);
        readonly List<(Transform T, Vector3 Home, float DriftX, float DriftZ, float Speed, float Phase)> _cloudLayers =
            new List<(Transform, Vector3, float, float, float, float)>(4);

        GameObject _sourceModel;
        Transform _sealTransform;
        Vector3 _sealHomePos;
        Material _sealMat;
        Mesh _moteMesh;
        float _windBoost;
        float _cloudPhase;

        public override string Id => "ink-shanshui";

        public override void SetSourceModel(GameObject model)
        {
            _sourceModel = model;
        }

        public override MotifAtmosphere Atmosphere => new MotifAtmosphere
        {
            BackgroundColor = Hex("#EDE5D4"),
            AmbientColor = Hex("#8C928E"),
            SunColor = Hex("#FFFBF0"),
            SunIntensity = 1.06f,
            SunEuler = new Vector3(44f, 132f, 0f),
            CastShadows = true,
            ShadowStrength = 0.62f,
            UseCloudShadow = false,
            DefaultFocus = new Vector3(0.0f, 1.48f, 0.25f),
            DefaultYaw = 0f,
            OrbitSpanXZ = 17.5f,
        };

        protected override void OnBuild()
        {
            _motes.Clear();
            _floatPeaks.Clear();
            _cloudLayers.Clear();
            _sealTransform = null;
            _sealMat = null;
            _windBoost = 0f;
            _cloudPhase = 0f;

            Dictionary<string, Material> slotMaterials = BuildSlotMaterials(out _sealMat);
            if (_sourceModel != null)
            {
                GameObject modelRoot = Object.Instantiate(_sourceModel, Root, false);
                modelRoot.name = "InkShanshui_BlenderKit";
                ConfigureKitHierarchy(modelRoot.transform, slotMaterials);
            }

            // 轻盈飘落的淡墨松针与朱砂花絮（renderQueue Transparent+2，无 DepthNormals 防碎黑边）
            _moteMesh = MotifLabMeshUtil.CreateParticleMesh(Root, "InkDriftingMotes", CreatedAssets);
            var rng = new System.Random(20261212);
            for (int i = 0; i < 34; i++)
            {
                double pick = rng.NextDouble();
                Color32 col = pick < 0.55
                    ? new Color32(48, 72, 66, 195)      // 淡墨松针青
                    : (pick < 0.86
                        ? new Color32(92, 134, 114, 185) // 石绿浮絮
                        : new Color32(204, 62, 44, 210)); // 极少量朱砂点瓣

                _motes.Add(new MotifLabMeshUtil.BillboardParticle
                {
                    Origin = new Vector3(
                        (float)(rng.NextDouble() - 0.5) * 15.5f,
                        5.2f + (float)rng.NextDouble() * 1.6f,
                        (float)(rng.NextDouble() - 0.5) * 12.0f),
                    Velocity = new Vector3(0.36f, -(0.48f + (float)rng.NextDouble() * 0.32f), -0.18f),
                    Period = 5.4f + (float)rng.NextDouble() * 2.6f,
                    Phase = (float)rng.NextDouble() * 6.5f,
                    DriftAmp = 0.28f + (float)rng.NextDouble() * 0.30f,
                    WidthPixels = pick >= 0.86 ? 2.5f : 2.0f,
                    HeightPixels = 1.5f,
                    Color = col,
                });
            }
        }

        Dictionary<string, Material> BuildSlotMaterials(out Material sealMat)
        {
            var map = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);

            // 1. 宣纸台顶与青绿水墨皴壁四档（同源 PixelInkWash，靠 ToneBias 与 QingLvBlend 拉开墨分五色）
            map["Ink_PaperTop"] = MakeInkMat("Mat_Ink_PaperTop", toneBias: -0.18f, qingLvBlend: 0.0f);
            map["Ink_QingLv"] = MakeInkMat("Mat_Ink_QingLv", toneBias: -0.06f, qingLvBlend: 0.78f);
            map["Ink_CliffLight"] = MakeInkMat("Mat_Ink_CliffLight", toneBias: -0.12f, qingLvBlend: 0.26f);
            map["Ink_CliffMid"] = MakeInkMat("Mat_Ink_CliffMid", toneBias: 0.06f, qingLvBlend: 0.10f);
            map["Ink_CliffDark"] = MakeInkMat("Mat_Ink_CliffDark", toneBias: 0.26f, qingLvBlend: 0.0f);

            // 2. 观云亭、青石步阶与迎客松（走标准 PixelartToon 保持清晰结构棱线）
            map["Ink_StonePath"] = MakeToonMat("Mat_Ink_StonePath", "#B8B2A2", 3f,
                PixelartMaterialFactory.CreaseModeAuto, PixelartMaterialFactory.OutlinePriorityGround);

            sealMat = MakeInkMat("Mat_Ink_Vermilion", toneBias: 0f, qingLvBlend: 0f, isSealRed: true);
            if (sealMat != null)
                sealMat.SetColor(MaterialProps.RimLightColor, new Color(1.0f, 0.72f, 0.58f, 0.65f));
            map["Ink_Vermilion"] = sealMat;

            map["Ink_TimberDark"] = MakeToonMat("Mat_Ink_TimberDark", "#252427", 3f,
                PixelartMaterialFactory.CreaseModeAuto, PixelartMaterialFactory.OutlinePriorityDefault);

            map["Ink_PineBark"] = MakeToonMat("Mat_Ink_PineBark", "#342C2A", 3f,
                PixelartMaterialFactory.CreaseModeAuto, PixelartMaterialFactory.OutlinePriorityDefault);
            map["Ink_PineNeedles"] = MakeToonMat("Mat_Ink_PineNeedles", "#2C5145", 3f,
                PixelartMaterialFactory.CreaseModeAuto, PixelartMaterialFactory.OutlinePriorityDefault);
            map["Ink_PineTip"] = MakeToonMat("Mat_Ink_PineTip", "#4F7D69", 3f,
                PixelartMaterialFactory.CreaseModeAuto, PixelartMaterialFactory.OutlinePriorityDefault);

            // 3. 云海同源立体体积流云絮（柔和宣白顶 + 淡墨青灰腹，关内部棱线防碎线）
            Material cloudLight = MakeToonMat("Mat_Ink_CloudLight", "#F5EFE2", 3f,
                PixelartMaterialFactory.CreaseModeOff, PixelartMaterialFactory.OutlinePriorityGround);
            if (cloudLight != null)
            {
                cloudLight.SetFloat("_UseToneColors", 1f);
                cloudLight.SetColor(MaterialProps.HighlightColor, Hex("#F7F2E7"));
                cloudLight.SetColor(MaterialProps.ShadowColor, Hex("#D2D4CE"));
            }
            map["Ink_CloudLight"] = cloudLight;

            Material cloudShade = MakeToonMat("Mat_Ink_CloudShade", "#CFD2CC", 3f,
                PixelartMaterialFactory.CreaseModeOff, PixelartMaterialFactory.OutlinePriorityGround);
            if (cloudShade != null)
            {
                cloudShade.SetFloat("_UseToneColors", 1f);
                cloudShade.SetColor(MaterialProps.HighlightColor, Hex("#DADCD6"));
                cloudShade.SetColor(MaterialProps.ShadowColor, Hex("#A8B2B0"));
            }
            map["Ink_CloudShade"] = cloudShade;

            return map;
        }

        Material MakeInkMat(string name, float toneBias, float qingLvBlend, bool isSealRed = false)
        {
            Material mat = MotifLabMeshUtil.LoadShaderMaterial(InkShader, name, CreatedAssets);
            if (mat == null)
                return null;

            mat.SetColor(PaperColorId, Hex("#EDE5D4"));
            mat.SetColor(MidInkColorId, Hex("#52686C"));
            mat.SetColor(DarkInkColorId, Hex("#222C32"));
            mat.SetColor(QingLvColorId, Hex("#5C8B74"));
            mat.SetColor(SealAccentColorId, Hex("#C93A28"));
            mat.SetFloat(QingLvBlendId, qingLvBlend);
            mat.SetFloat(ToneBiasId, toneBias);
            mat.SetFloat(MistFadeBottomId, -1.75f);
            mat.SetFloat(MistFadeRangeId, 2.75f);
            mat.SetFloat(SealFactorId, isSealRed ? 1f : 0f);
            mat.SetFloat(MaterialProps.OutlinePriority,
                isSealRed ? PixelartMaterialFactory.OutlinePrioritySmall : PixelartMaterialFactory.OutlinePriorityGround);
            return mat;
        }

        void ConfigureKitHierarchy(Transform kitRoot, Dictionary<string, Material> slotMaterials)
        {
            int floatSeed = 0;
            for (int c = 0; c < kitRoot.childCount; c++)
            {
                Transform child = kitRoot.GetChild(c);
                string childName = child.name;
                bool isCloud = childName.StartsWith("Ink_CloudLayer_", StringComparison.Ordinal);

                if (childName == "Ink_SealFocal")
                {
                    child.gameObject.AddComponent<OutlineSeparate>();
                    _sealTransform = child;
                    _sealHomePos = child.localPosition;
                }
                else
                {
                    child.gameObject.AddComponent<OutlineGroup>();
                }

                if (childName == "Ink_CloudLayer_Low")
                {
                    _cloudLayers.Add((child, child.localPosition, 0.42f, 0.14f, 0.34f, 0.0f));
                }
                else if (childName == "Ink_CloudLayer_Mid")
                {
                    _cloudLayers.Add((child, child.localPosition, 0.56f, 0.18f, 0.48f, 2.1f));
                }
                else if (childName == "Ink_CloudLayer_Far")
                {
                    _cloudLayers.Add((child, child.localPosition, 0.36f, 0.10f, 0.26f, 4.2f));
                }
                else if (childName.StartsWith("Ink_StepPeak_", StringComparison.Ordinal) ||
                         childName.StartsWith("Ink_FarPeak_", StringComparison.Ordinal))
                {
                    float amp = childName.StartsWith("Ink_FarPeak_", StringComparison.Ordinal) ? 0.09f : 0.045f;
                    _floatPeaks.Add((child, child.localPosition, amp, 0.92f + floatSeed * 0.18f, floatSeed * 1.4f));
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
                    replaced[i] = map.TryGetValue(cleanName, out Material mapped) ? mapped : map["Ink_CliffMid"];
                }
                mr.sharedMaterials = replaced;
            }
        }

        public override void Step(float simTime, float deltaTime)
        {
            _windBoost = Mathf.Max(0f, _windBoost - deltaTime * 1.05f);
            _cloudPhase += deltaTime * (1.0f + _windBoost * 1.85f);

            // 三层立体体积云柔和游走、微微升沉
            for (int i = 0; i < _cloudLayers.Count; i++)
            {
                var (tr, home, dx, dz, spd, ph) = _cloudLayers[i];
                if (tr == null)
                    continue;
                float ang = _cloudPhase * spd + ph;
                tr.localPosition = home + new Vector3(
                    Mathf.Sin(ang) * dx,
                    Mathf.Cos(ang * 1.35f) * 0.06f,
                    Mathf.Cos(ang * 0.72f) * dz);
            }

            // 悬空踏石与远山浮峰缓慢呼吸沉浮
            for (int i = 0; i < _floatPeaks.Count; i++)
            {
                var (tr, home, amp, freq, ph) = _floatPeaks[i];
                if (tr != null)
                    tr.localPosition = home + new Vector3(0f, Mathf.Sin(simTime * freq + ph) * amp, 0f);
            }

            // 观云亭心朱砂篆印灵石微旋悬浮
            if (_sealTransform != null)
            {
                _sealTransform.localPosition = _sealHomePos + new Vector3(0f, Mathf.Sin(simTime * 1.8f) * 0.06f, 0f);
                _sealTransform.localRotation = Quaternion.Euler(0f, simTime * (26f + _windBoost * 55f), 0f);
            }

            if (_sealMat != null)
            {
                float rim = 0.55f + 0.25f * Mathf.Sin(simTime * 2.4f) + _windBoost * 0.20f;
                _sealMat.SetColor(MaterialProps.RimLightColor, new Color(1.0f, 0.76f, 0.62f, Mathf.Clamp01(rim)));
            }

            MotifLabMeshUtil.UpdateBillboardParticles(
                _moteMesh, _motes, _verts, _colors, _tris,
                CameraTransform, simTime * (1f + _windBoost * 0.75f));
        }

        public override void TriggerAction() => _windBoost = 1.0f;

        public override void ResetState()
        {
            _windBoost = 0f;
            _cloudPhase = 0f;
        }
    }
}
