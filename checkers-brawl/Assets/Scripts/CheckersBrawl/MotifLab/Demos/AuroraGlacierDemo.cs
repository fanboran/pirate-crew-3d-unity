using System.Collections.Generic;
using CheckersBrawl.Rendering.Pixelart;
using CheckersBrawl.SceneArt;
using UnityEngine;
using MaterialProps = CheckersBrawl.Rendering.RenderGlobals.MaterialProps;

namespace CheckersBrawl.MotifLab.Demos
{
    /// <summary>
    /// 极光冰川秘境：
    /// 正对镜头的极夜星幕与阶跃双色极光幕帘 + 不规则锐利切面冰川浮冰岛与棱晶冰尖
    /// + 霜雪覆盖与飘落像素雪花粒子。
    /// </summary>
    public sealed class AuroraGlacierDemo : MotifDemoBase
    {
        const string BackdropShader = "CheckersBrawl/PixelAuroraBackdrop";
        const string GlacierShader = "CheckersBrawl/PixelGlacierIce";

        static readonly int FlowSpeedId = Shader.PropertyToID("_FlowSpeed");
        static readonly int SnowBlendId = Shader.PropertyToID("_SnowBlend");

        readonly List<MotifLabMeshUtil.BillboardParticle> _flakes = new List<MotifLabMeshUtil.BillboardParticle>(48);
        readonly List<Vector3> _verts = new List<Vector3>(192);
        readonly List<Color32> _colors = new List<Color32>(192);
        readonly List<int> _tris = new List<int>(288);

        Mesh _snowMesh;
        Material _backdropMat;
        float _gustBoost;

        public override string Id => "aurora-glacier";

        public override MotifAtmosphere Atmosphere => new MotifAtmosphere
        {
            BackgroundColor = Hex("#081426"),
            AmbientColor = Hex("#385878"),
            SunColor = Hex("#D8F4FF"),
            SunIntensity = 1.05f,
            SunEuler = new Vector3(48f, 148f, 0f),
            CastShadows = true,
            ShadowStrength = 0.68f,
            UseCloudShadow = false,
            DefaultFocus = new Vector3(0f, 1.35f, 0f),
            DefaultYaw = 0f,
            OrbitSpanXZ = 16.5f,
        };

        protected override void OnBuild()
        {
            _flakes.Clear();
            _gustBoost = 0f;

            // 1. 正对镜头极光星空虚空
            _backdropMat = MotifLabMeshUtil.LoadShaderMaterial(BackdropShader, "Aurora_BackdropMat", CreatedAssets);
            Mesh skyQuad = MotifLabMeshUtil.BuildQuadMesh("Aurora_BackdropQuad", 160f, 160f);
            CreatedAssets.Add(skyQuad);
            MotifLabMeshUtil.SpawnMeshObject(Root, "AuroraBackdrop", skyQuad, _backdropMat,
                Vector3.zero, Quaternion.identity, CreatedAssets, castShadows: false, receiveShadows: false);

            // 2. 冰川材质（积雪顶面冰台 / 透光内裂纯冰晶尖）
            Material snowyFloeMat = MotifLabMeshUtil.LoadShaderMaterial(GlacierShader, "Glacier_SnowFloeMat", CreatedAssets);
            if (snowyFloeMat != null)
            {
                snowyFloeMat.SetFloat(SnowBlendId, 0.55f);
                snowyFloeMat.SetFloat(MaterialProps.OutlinePriority, PixelartMaterialFactory.OutlinePriorityGround);
            }
            Material pureIceMat = MotifLabMeshUtil.LoadShaderMaterial(GlacierShader, "Glacier_PureIceMat", CreatedAssets);
            if (pureIceMat != null)
            {
                pureIceMat.SetFloat(SnowBlendId, 0.0f);
                pureIceMat.SetColor(MaterialProps.BaseColor, Hex("#7CEBFF"));
                pureIceMat.SetColor(Shader.PropertyToID("_ShadeColor"), Hex("#1E5FA8"));
                pureIceMat.SetFloat(MaterialProps.OutlinePriority, PixelartMaterialFactory.OutlinePriorityDefault);
            }

            // 3. 三层错高且清晰隔开的切面浮冰群（保留明显跳跃冰隙）
            BuildFacetedIceFloe("IceFloe_LowFront", new Vector3(3.7f, 0f, -3.1f), 0.25f, 3.0f, 2.2f, 5, 18f, snowyFloeMat, pureIceMat);
            BuildFacetedIceFloe("IceFloe_MidCenter", new Vector3(-0.4f, 0f, 0.3f), 1.35f, 3.2f, 2.4f, 5, 52f, snowyFloeMat, pureIceMat);
            BuildFacetedIceFloe("IceFloe_HighRear", new Vector3(-4.2f, 0f, 3.7f), 2.55f, 3.0f, 2.6f, 5, 92f, snowyFloeMat, pureIceMat);

            // 锐利切面四棱晶冰尖
            SpawnIceSpire("IceSpire_A", new Vector3(-4.8f, 2.55f, 4.4f), 2.35f, 0.62f, 25f, pureIceMat);
            SpawnIceSpire("IceSpire_B", new Vector3(-3.1f, 2.55f, 4.7f), 1.55f, 0.45f, 65f, pureIceMat);
            SpawnIceSpire("IceSpire_C", new Vector3( 4.6f, 0.25f, -3.9f), 1.65f, 0.52f, 15f, pureIceMat);
            SpawnIceSpire("IceSpire_D", new Vector3(-1.7f, 1.35f, -0.5f), 1.25f, 0.40f, 42f, pureIceMat);

            // 4. 飘落像素雪花粒子
            _snowMesh = MotifLabMeshUtil.CreateParticleMesh(Root, "AuroraSnowflakes", CreatedAssets);
            var rng = new System.Random(20261210);
            for (int i = 0; i < 42; i++)
            {
                bool bright = rng.NextDouble() < 0.55;
                _flakes.Add(new MotifLabMeshUtil.BillboardParticle
                {
                    Origin = new Vector3((float)(rng.NextDouble() - 0.5) * 16f, 7.5f, (float)(rng.NextDouble() - 0.5) * 14f),
                    Velocity = new Vector3(-0.35f, -(0.9f + (float)rng.NextDouble() * 0.7f), 0.15f),
                    Period = 4.5f + (float)rng.NextDouble() * 2.5f,
                    Phase = (float)rng.NextDouble() * 6f,
                    DriftAmp = 0.25f + (float)rng.NextDouble() * 0.35f,
                    WidthPixels = bright ? 2f : 1.5f,
                    HeightPixels = bright ? 2f : 1.5f,
                    Color = bright ? new Color32(230, 252, 255, 240) : new Color32(140, 240, 220, 185),
                });
            }
        }

        void BuildFacetedIceFloe(
            string name,
            Vector3 center,
            float topY,
            float radius,
            float depth,
            int sides,
            float yawDeg,
            Material topMat,
            Material iceMat)
        {
            var topBuf = new MeshBuffers();
            MotifLabMath.AddPrism(topBuf, center, topY - 0.55f, topY, radius, sides, yawDeg, 0.94f);
            MotifLabMeshUtil.SpawnMeshObject(Root, name + "_Top",
                MotifLabMeshUtil.BuildMesh(name + "_TopMesh", topBuf), topMat,
                Vector3.zero, Quaternion.identity, CreatedAssets);

            // 下挂倒锥冰底（topY - 0.55f 下延至 topY - depth，严密衔接零缝零穿模）
            var keelBuf = new MeshBuffers();
            MotifLabMath.AddPrism(keelBuf, center, topY - depth, topY - 0.55f, radius * 0.38f, sides, yawDeg, 2.35f);
            MotifLabMeshUtil.SpawnMeshObject(Root, name + "_Keel",
                MotifLabMeshUtil.BuildMesh(name + "_KeelMesh", keelBuf), iceMat,
                Vector3.zero, Quaternion.identity, CreatedAssets);
        }

        void SpawnIceSpire(string name, Vector3 footPos, float height, float radius, float yawDeg, Material mat)
        {
            var buf = new MeshBuffers();
            MotifLabMath.AddPrism(buf, Vector3.zero, 0f, height, radius, 4, yawDeg, 0.14f);
            MotifLabMeshUtil.SpawnMeshObject(Root, name,
                MotifLabMeshUtil.BuildMesh(name + "_Mesh", buf), mat,
                footPos, Quaternion.identity, CreatedAssets);
        }

        public override void Step(float simTime, float deltaTime)
        {
            _gustBoost = Mathf.Max(0f, _gustBoost - deltaTime * 1.2f);
            if (_backdropMat != null)
                _backdropMat.SetFloat(FlowSpeedId, 0.75f + _gustBoost * 1.2f);

            MotifLabMeshUtil.UpdateBillboardParticles(
                _snowMesh, _flakes, _verts, _colors, _tris,
                CameraTransform, simTime * (1f + _gustBoost * 0.6f));
        }

        public override void TriggerAction() => _gustBoost = 1.0f;
        public override void ResetState() => _gustBoost = 0f;
    }
}
