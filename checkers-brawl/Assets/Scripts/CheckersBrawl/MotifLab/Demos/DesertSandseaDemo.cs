using System.Collections.Generic;
using CheckersBrawl.Rendering.Pixelart;
using CheckersBrawl.SceneArt;
using UnityEngine;
using MaterialProps = CheckersBrawl.Rendering.RenderGlobals.MaterialProps;

namespace CheckersBrawl.MotifLab.Demos
{
    /// <summary>
    /// 炽沙蜃楼古城：
    /// 正午炽金风波流沙海（沙丘纹理与石英日耀闪光）+ 层叠古砂岩金字塔阶台、方尖碑与石门
    /// + 吹拂沙丘的风沙尘粒粒子与高差沙台站位。
    /// </summary>
    public sealed class DesertSandseaDemo : MotifDemoBase
    {
        const string SandShader = "CheckersBrawl/PixelSandSea";
        static readonly int ModeId = Shader.PropertyToID("_Mode");

        readonly List<MotifLabMeshUtil.BillboardParticle> _dust = new List<MotifLabMeshUtil.BillboardParticle>(48);
        readonly List<Vector3> _verts = new List<Vector3>(192);
        readonly List<Color32> _colors = new List<Color32>(192);
        readonly List<int> _tris = new List<int>(288);

        Mesh _dustMesh;
        float _sandstormBoost;

        public override string Id => "desert-sandsea";

        public override MotifAtmosphere Atmosphere => new MotifAtmosphere
        {
            BackgroundColor = Hex("#E5BB74"),
            AmbientColor = Hex("#7E5B38"),
            SunColor = Hex("#FFF4D8"),
            SunIntensity = 1.25f,
            SunEuler = new Vector3(62f, 132f, 0f),
            CastShadows = true,
            ShadowStrength = 0.74f,
            UseCloudShadow = false,
            DefaultFocus = new Vector3(-0.2f, 1.35f, 0.2f),
            DefaultYaw = 0f,
            OrbitSpanXZ = 17f,
        };

        protected override void OnBuild()
        {
            _dust.Clear();
            _sandstormBoost = 0f;

            // 1. 炽热流动沙海平面（y = -0.35m）
            Material sandSeaMat = MotifLabMeshUtil.LoadShaderMaterial(SandShader, "Desert_SandSeaMat", CreatedAssets);
            if (sandSeaMat != null)
            {
                sandSeaMat.SetFloat(ModeId, 0f);
                sandSeaMat.SetFloat(MaterialProps.NoOutline, 1f);
                sandSeaMat.SetFloat(MaterialProps.CreaseMode, PixelartMaterialFactory.CreaseModeOff);
                sandSeaMat.SetFloat(MaterialProps.OutlinePriority, PixelartMaterialFactory.OutlinePriorityGround);
            }
            Mesh seaMesh = MotifLabMeshUtil.BuildHorizontalPlaneMesh("DesertSea_Mesh", 80f, 80f);
            MotifLabMeshUtil.SpawnMeshObject(Root, "DesertSandSea", seaMesh, sandSeaMat,
                new Vector3(0f, -0.35f, 0f), Quaternion.identity, CreatedAssets,
                castShadows: false, receiveShadows: false);

            // 2. 风化古砂岩砌块材质（_Mode = 1）
            Material sandstoneMat = MotifLabMeshUtil.LoadShaderMaterial(SandShader, "Desert_SandstoneMat", CreatedAssets);
            if (sandstoneMat != null)
            {
                sandstoneMat.SetFloat(ModeId, 1f);
                sandstoneMat.SetColor(MaterialProps.BaseColor, Hex("#DFAA68"));
                sandstoneMat.SetColor(Shader.PropertyToID("_MidColor"), Hex("#B87E45"));
                sandstoneMat.SetColor(Shader.PropertyToID("_ShadeColor"), Hex("#7D4A26"));
                sandstoneMat.SetColor(Shader.PropertyToID("_GlintColor"), Hex("#F7D89C"));
                sandstoneMat.SetFloat(MaterialProps.OutlinePriority, PixelartMaterialFactory.OutlinePriorityGround);
            }
            Material darkTrimMat = MakeToonMat("Desert_Terracotta", "#8E4B2B", 4f,
                PixelartMaterialFactory.CreaseModeDarken, PixelartMaterialFactory.OutlinePriorityDefault);
            Material goldCapstoneMat = MakeMetalMat("Desert_GoldCap", "#F2C448", noOutline: false);

            // 3. 阶梯金字塔主神庙台（严格自底向上逐级收分堆叠，零穿模）
            Vector3 zigCenter = new Vector3(-2.1f, 0f, 1.4f);
            AddChamferPlatform("Ziggurat_Tier0", zigCenter, 0.35f, 7.6f, 7.0f, 0.90f, 0.16f, sandstoneMat);
            AddChamferPlatform("Ziggurat_Tier1", zigCenter, 1.25f, 5.8f, 5.2f, 0.90f, 0.14f, darkTrimMat);
            AddChamferPlatform("Ziggurat_Tier2", zigCenter, 2.15f, 4.0f, 3.6f, 0.90f, 0.12f, sandstoneMat);

            // 顶层方尖碑双塔与残断太阳石门（坐于 2.15m 顶坛，彼此间距充裕）
            SpawnObelisk("Obelisk_North", zigCenter + new Vector3(-1.1f, 2.15f,  0.9f), 2.35f, sandstoneMat, goldCapstoneMat);
            SpawnObelisk("Obelisk_East",  zigCenter + new Vector3( 1.1f, 2.15f,  0.9f), 1.95f, sandstoneMat, goldCapstoneMat);

            // 东侧独立前哨沙丘遗迹低台（明显隔沙海相望，形成高低差与穿沙缝隙）
            Vector3 lowCenter = new Vector3(4.6f, 0f, -3.1f);
            AddChamferPlatform("Outpost_Base", lowCenter, 0.25f, 4.6f, 4.0f, 0.80f, 0.16f, sandstoneMat);
            AddChamferPlatform("Outpost_Dais", lowCenter, 0.75f, 3.2f, 2.8f, 0.50f, 0.12f, darkTrimMat);

            // 前哨残垣门框（坐于 0.75m 高台边缘）
            BuildBrokenArch(lowCenter + new Vector3(0.6f, 0.75f, -0.7f), sandstoneMat, goldCapstoneMat);

            // 红蓝双方沙海对峙单位
            MotifLabMeshUtil.SpawnCrewProxy(Root, "Desert_CrewBlue", isRedTeam: false,
                zigCenter + new Vector3(0.1f, 2.15f, -0.6f), 130f, CreatedAssets);
            MotifLabMeshUtil.SpawnCrewProxy(Root, "Desert_CrewRed", isRedTeam: true,
                lowCenter + new Vector3(-0.3f, 0.75f, 0.2f), -50f, CreatedAssets);

            // 4. 横向掠过沙海的尘埃沙雾粒
            _dustMesh = MotifLabMeshUtil.CreateParticleMesh(Root, "DesertWindDust", CreatedAssets);
            var rng = new System.Random(20261213);
            for (int i = 0; i < 42; i++)
            {
                bool pale = rng.NextDouble() < 0.6;
                _dust.Add(new MotifLabMeshUtil.BillboardParticle
                {
                    Origin = new Vector3(8.5f, 0.2f + (float)rng.NextDouble() * 3.6f, (float)(rng.NextDouble() - 0.5) * 12f),
                    Velocity = new Vector3(-(3.6f + (float)rng.NextDouble() * 2.2f), 0.15f, -(0.6f + (float)rng.NextDouble() * 0.5f)),
                    Period = 3.2f + (float)rng.NextDouble() * 1.8f,
                    Phase = (float)rng.NextDouble() * 4.5f,
                    DriftAmp = 0.22f,
                    WidthPixels = pale ? 5f : 3f,
                    HeightPixels = 1.5f,
                    Color = pale ? new Color32(252, 228, 165, 165) : new Color32(218, 154, 78, 130),
                });
            }
        }

        void SpawnObelisk(string name, Vector3 footPos, float shaftHeight, Material stoneMat, Material goldMat)
        {
            var shaftBuf = new MeshBuffers();
            MotifLabMath.AddPrism(shaftBuf, Vector3.zero, 0f, shaftHeight, 0.42f, 4, 45f, 0.62f);
            MotifLabMeshUtil.SpawnMeshObject(Root, name + "_Shaft",
                MotifLabMeshUtil.BuildMesh(name + "_ShaftMesh", shaftBuf), stoneMat,
                footPos, Quaternion.identity, CreatedAssets);

            var tipBuf = new MeshBuffers();
            MotifLabMath.AddPrism(tipBuf, Vector3.zero, shaftHeight, shaftHeight + 0.52f, 0.42f * 0.62f, 4, 45f, 0.08f);
            MotifLabMeshUtil.SpawnMeshObject(Root, name + "_Tip",
                MotifLabMeshUtil.BuildMesh(name + "_TipMesh", tipBuf), goldMat,
                footPos, Quaternion.identity, CreatedAssets);
        }

        void BuildBrokenArch(Vector3 footPos, Material stoneMat, Material trimMat)
        {
            var pierBuf = new MeshBuffers();
            MotifLabMath.AddChamferedSlab(pierBuf, new Vector3(-0.75f, 0f, 0f), 1.35f, 0.42f, 0.42f, 1.35f, 0.04f);
            MotifLabMath.AddChamferedSlab(pierBuf, new Vector3( 0.75f, 0f, 0f), 1.35f, 0.42f, 0.42f, 1.35f, 0.04f);
            MotifLabMeshUtil.SpawnMeshObject(Root, "ArchPiers",
                MotifLabMeshUtil.BuildMesh("ArchPiers_Mesh", pierBuf), stoneMat,
                footPos, Quaternion.identity, CreatedAssets);

            var lintelBuf = new MeshBuffers();
            MotifLabMath.AddChamferedSlab(lintelBuf, Vector3.zero, 1.70f, 2.05f, 0.50f, 0.35f, 0.05f);
            MotifLabMeshUtil.SpawnMeshObject(Root, "ArchLintel",
                MotifLabMeshUtil.BuildMesh("ArchLintel_Mesh", lintelBuf), trimMat,
                footPos, Quaternion.identity, CreatedAssets);
        }

        public override void Step(float simTime, float deltaTime)
        {
            _sandstormBoost = Mathf.Max(0f, _sandstormBoost - deltaTime * 1.2f);
            MotifLabMeshUtil.UpdateBillboardParticles(
                _dustMesh, _dust, _verts, _colors, _tris,
                CameraTransform, simTime * (1f + _sandstormBoost * 0.9f), tiltStretchDeg: 8f);
        }

        public override void TriggerAction() => _sandstormBoost = 1.0f;
        public override void ResetState() => _sandstormBoost = 0f;
    }
}
