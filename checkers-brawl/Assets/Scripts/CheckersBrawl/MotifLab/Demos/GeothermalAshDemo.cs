using System.Collections.Generic;
using CheckersBrawl.Rendering.Pixelart;
using CheckersBrawl.SceneArt;
using UnityEngine;
using MaterialProps = CheckersBrawl.Rendering.RenderGlobals.MaterialProps;

namespace CheckersBrawl.MotifLab.Demos
{
    /// <summary>
    /// 地热火山锻炉：
    /// 阶梯流动熔岩海 + 双岛簇状六棱玄武岩柱 + 铁砧黑钢锻造桥 + 倾泻熔岩瀑布
    /// + 像素级空气热浪折射幕 + 实时像素量化火星余烬与热蒸汽粒子。
    /// </summary>
    public sealed class GeothermalAshDemo : MotifDemoBase
    {
        const string LavaShader = "CheckersBrawl/PixelLavaSurface";
        const string HeatHazeShader = "CheckersBrawl/PixelHeatHaze";
        const string TransparentShader = "CheckersBrawl/PostLineTransparent";

        struct EmberParticle
        {
            public Vector3 Origin;
            public float Period;
            public float Phase;
            public float SpeedY;
            public float DriftRadius;
            public float SizePixels;
            public Color32 Color;
        }

        readonly List<EmberParticle> _embers = new List<EmberParticle>(48);
        readonly List<Vector3> _verts = new List<Vector3>(192);
        readonly List<Color32> _colors = new List<Color32>(192);
        readonly List<int> _tris = new List<int>(288);

        Mesh _emberMesh;
        Material _waterfallMat;
        float _heatBoost;

        public override string Id => "geothermal-ash";

        public override MotifAtmosphere Atmosphere => new MotifAtmosphere
        {
            BackgroundColor = Hex("#1A1016"),
            AmbientColor = Hex("#3A242F"),
            SunColor = Hex("#FFE0BA"),
            SunIntensity = 1.15f,
            SunEuler = new Vector3(52f, 142f, 0f),
            CastShadows = true,
            ShadowStrength = 0.7f,
            UseCloudShadow = false,
            DefaultFocus = new Vector3(-0.3f, 1.35f, 0.2f),
            DefaultYaw = 0f,
            OrbitSpanXZ = 16f,
        };

        protected override void OnBuild()
        {
            _embers.Clear();
            _heatBoost = 0f;

            // 1. 熔岩死海平面 (y = -0.4m)
            Material lavaMat = MotifLabMeshUtil.LoadShaderMaterial(LavaShader, "Geothermal_LavaMat", CreatedAssets);
            if (lavaMat != null)
            {
                lavaMat.SetFloat(MaterialProps.NoOutline, 1f);
                lavaMat.SetFloat(MaterialProps.CreaseMode, PixelartMaterialFactory.CreaseModeOff);
                lavaMat.SetFloat(MaterialProps.OutlinePriority, PixelartMaterialFactory.OutlinePriorityGround);
            }
            Mesh lavaMesh = MotifLabMeshUtil.BuildHorizontalPlaneMesh("LavaSea_Mesh", 56f, 56f);
            MotifLabMeshUtil.SpawnMeshObject(Root, "LavaSea", lavaMesh, lavaMat,
                new Vector3(0f, -0.4f, 0f), Quaternion.identity, CreatedAssets, castShadows: false, receiveShadows: false);

            // 2. 玄武岩暗礁 & 熔热边缘材质
            Material basaltDark = MakeToonMat("Basalt_Dark", "#2A2530", 4f,
                PixelartMaterialFactory.CreaseModeBrighten, PixelartMaterialFactory.OutlinePriorityGround);
            Material basaltWarm = MakeToonMat("Basalt_Warm", "#4A2A2D", 4f,
                PixelartMaterialFactory.CreaseModeBrighten, PixelartMaterialFactory.OutlinePriorityGround);
            Material forgeSteel = MakeMetalMat("Forge_Steel", "#565E6E", noOutline: false);
            Material goldAccent = MakeToonMat("Forge_AmberPipe", "#FF6E1A", 3f,
                PixelartMaterialFactory.CreaseModeBrighten, PixelartMaterialFactory.OutlinePriorityDefault);

            // 高台主火山锻炉（顶面 y = 1.6m）与簇状六棱玄武岩柱裙
            AddChamferPlatform("ForgeHighDeck", new Vector3(-2.8f, 0f, 1.8f), 1.6f, 6.2f, 5.4f, 2.2f, 0.34f, basaltDark);
            BuildHexBasaltCluster("HighBasaltColumns", new Vector3(-2.8f, 0f, 1.8f), 1.6f, basaltDark, basaltWarm);

            // 低台岛（顶面 y = 0.6m）与玄武岩柱
            AddChamferPlatform("ForgeLowDeck", new Vector3(2.9f, 0f, -1.9f), 0.6f, 5.8f, 5.0f, 1.4f, 0.30f, basaltDark);
            BuildHexBasaltCluster("LowBasaltColumns", new Vector3(2.9f, 0f, -1.9f), 0.6f, basaltDark, basaltWarm);

            // 铁砧黑钢锻造斜桥（连接高台 y=1.6 与低台 y=0.6）
            var bridgeBuf = new MeshBuffers();
            MotifLabMath.AddChamferedSlab(bridgeBuf, Vector3.zero, 0.25f, 4.4f, 1.9f, 0.50f, 0.14f);
            MotifLabMeshUtil.SpawnMeshObject(Root, "AnvilBridge",
                MotifLabMeshUtil.BuildMesh("AnvilBridge_Mesh", bridgeBuf), forgeSteel,
                new Vector3(0.05f, 1.02f, -0.05f), Quaternion.Euler(0f, -34f, -10.5f), CreatedAssets);

            // 3. 高台前缘悬崖熔岩泄流槽与瀑布（与铁砧桥错位，正面直落熔岩海）
            var chuteBuf = new MeshBuffers();
            MotifLabMath.AddChamferedSlab(chuteBuf, Vector3.zero, 0.35f, 1.6f, 1.1f, 0.55f, 0.10f);
            MotifLabMeshUtil.SpawnMeshObject(Root, "LavaChute",
                MotifLabMeshUtil.BuildMesh("LavaChute_Mesh", chuteBuf), forgeSteel,
                new Vector3(-4.55f, 1.6f, -0.75f), Quaternion.identity, CreatedAssets);

            var rimBuf = new MeshBuffers();
            MotifLabMath.AddChamferedSlab(rimBuf, Vector3.zero, 0.18f, 0.9f, 0.9f, 0.36f, 0.08f);
            MotifLabMeshUtil.SpawnMeshObject(Root, "ForgeCrucible",
                MotifLabMeshUtil.BuildMesh("ForgeCrucible_Mesh", rimBuf), goldAccent,
                new Vector3(-4.55f, 1.6f, 0.55f), Quaternion.identity, CreatedAssets);

            _waterfallMat = MotifLabMeshUtil.LoadShaderMaterial(LavaShader, "Geothermal_WaterfallMat", CreatedAssets);
            if (_waterfallMat != null)
            {
                _waterfallMat.SetFloat(Shader.PropertyToID("_FlowScale"), 0.85f);
                _waterfallMat.SetFloat(Shader.PropertyToID("_FlowSpeed"), 1.65f);
                _waterfallMat.SetFloat(Shader.PropertyToID("_CrackThreshold"), 0.28f);
                _waterfallMat.SetFloat(Shader.PropertyToID("_HotThreshold"), 0.62f);
                _waterfallMat.SetFloat(MaterialProps.NoOutline, 0f);
            }
            var fallBuf = new MeshBuffers();
            MotifLabMath.AddChamferedSlab(fallBuf, Vector3.zero, 1.0f, 0.95f, 0.48f, 2.25f, 0.08f);
            MotifLabMeshUtil.SpawnMeshObject(Root, "LavaWaterfall",
                MotifLabMeshUtil.BuildMesh("LavaWaterfall_Mesh", fallBuf), _waterfallMat,
                new Vector3(-4.55f, 0.6f, -1.55f), Quaternion.Euler(14f, 0f, 0f), CreatedAssets);

            // 4. 像素级空气热浪折射幕（悬在瀑布口与岩浆落点上方，仅产生抖动折射波纹）
            Material hazeMat = MotifLabMeshUtil.LoadShaderMaterial(HeatHazeShader, "Geothermal_HazeMat", CreatedAssets);
            if (hazeMat != null)
            {
                hazeMat.SetColor(Shader.PropertyToID("_WarmTint"), new Color(1.0f, 0.55f, 0.22f, 0.06f));
                Mesh hazeQuad = MotifLabMeshUtil.BuildQuadMesh("HeatHaze_Quad", 2.8f, 2.8f);
                CreatedAssets.Add(hazeQuad);
                MotifLabMeshUtil.SpawnMeshObject(Root, "HeatHazeA", hazeQuad, hazeMat,
                    new Vector3(-4.55f, 1.15f, -1.75f), Quaternion.Euler(0f, 45f, 0f), CreatedAssets, castShadows: false, receiveShadows: false);
                MotifLabMeshUtil.SpawnMeshObject(Root, "HeatHazeB", hazeQuad, hazeMat,
                    new Vector3(-4.55f, 1.15f, -1.75f), Quaternion.Euler(0f, 135f, 0f), CreatedAssets, castShadows: false, receiveShadows: false);
            }

            // 5. 像素化火星余烬与热灰网格粒子
            _emberMesh = new Mesh { name = "GeothermalEmbers_Mesh" };
            _emberMesh.MarkDynamic();
            CreatedAssets.Add(_emberMesh);
            Material emberMat = MotifLabMeshUtil.LoadShaderMaterial(TransparentShader, "Geothermal_EmberMat", CreatedAssets);
            if (emberMat != null)
                emberMat.SetFloat("_ZTest", 4f);
            MotifLabMeshUtil.SpawnMeshObject(Root, "EmberParticles", _emberMesh, emberMat,
                Vector3.zero, Quaternion.identity, CreatedAssets, castShadows: false, receiveShadows: false);

            var rng = new System.Random(20261208);
            for (int i = 0; i < 36; i++)
            {
                bool nearFall = i < 20;
                Vector3 basePos = nearFall
                    ? new Vector3(-4.55f + (float)(rng.NextDouble() - 0.5) * 2.0f, -0.3f, -1.55f + (float)(rng.NextDouble() - 0.5) * 2.0f)
                    : new Vector3((float)(rng.NextDouble() - 0.5) * 10.0f, -0.3f, (float)(rng.NextDouble() - 0.5) * 10.0f);
                bool hot = rng.NextDouble() < 0.72;
                _embers.Add(new EmberParticle
                {
                    Origin = basePos,
                    Period = 1.6f + (float)rng.NextDouble() * 1.4f,
                    Phase = (float)rng.NextDouble() * 3.0f,
                    SpeedY = 1.3f + (float)rng.NextDouble() * 1.4f,
                    DriftRadius = 0.2f + (float)rng.NextDouble() * 0.4f,
                    SizePixels = hot ? (rng.NextDouble() < 0.5 ? 1f : 2f) : 3f,
                    Color = hot
                        ? (rng.NextDouble() < 0.45 ? new Color32(255, 240, 120, 255) : new Color32(255, 115, 28, 255))
                        : new Color32(60, 46, 52, 175),
                });
            }

            // 6. 标准红蓝单位站位
            MotifLabMeshUtil.SpawnCrewProxy(Root, "Lava_CrewRed", isRedTeam: true,
                new Vector3(3.1f, 0.6f, -1.7f), 140f, CreatedAssets);
            MotifLabMeshUtil.SpawnCrewProxy(Root, "Lava_CrewBlue", isRedTeam: false,
                new Vector3(-3.3f, 1.6f, 2.2f), -40f, CreatedAssets);
        }

        void BuildHexBasaltCluster(string name, Vector3 centerXZ, float deckTopY, Material darkMat, Material warmMat)
        {
            var darkBuf = new MeshBuffers();
            var warmBuf = new MeshBuffers();
            Vector3[] offsets =
            {
                new Vector3( 3.1f, 0f,  1.2f),
                new Vector3( 2.8f, 0f, -1.6f),
                new Vector3(-2.9f, 0f,  1.4f),
                new Vector3(-2.7f, 0f, -1.7f),
                new Vector3( 0.4f, 0f,  2.7f),
                new Vector3(-0.6f, 0f, -2.5f),
            };
            float[] heights = { 0.4f, -0.1f, 0.8f, 0.2f, 0.3f, -0.2f };
            for (int i = 0; i < offsets.Length; i++)
            {
                float top = deckTopY + heights[i];
                MotifLabMath.AddPrism(
                    i % 2 == 0 ? darkBuf : warmBuf,
                    centerXZ + offsets[i],
                    -1.2f, top,
                    0.62f + (i % 3) * 0.12f, 6, 15f * i, 0.96f);
            }
            MotifLabMeshUtil.SpawnMeshObject(Root, name + "_Dark",
                MotifLabMeshUtil.BuildMesh(name + "_DarkMesh", darkBuf), darkMat,
                Vector3.zero, Quaternion.identity, CreatedAssets);
            MotifLabMeshUtil.SpawnMeshObject(Root, name + "_Warm",
                MotifLabMeshUtil.BuildMesh(name + "_WarmMesh", warmBuf), warmMat,
                Vector3.zero, Quaternion.identity, CreatedAssets);
        }

        public override void Step(float simTime, float deltaTime)
        {
            if (_emberMesh == null)
                return;

            _verts.Clear();
            _colors.Clear();
            _tris.Clear();

            Vector3 right = CameraTransform != null ? CameraTransform.right : Vector3.right;
            Vector3 up = CameraTransform != null ? CameraTransform.up : Vector3.up;
            float px = PixelScaleContract.ArtPixelMeters;
            float speedMul = 1f + _heatBoost;

            for (int i = 0; i < _embers.Count; i++)
            {
                EmberParticle e = _embers[i];
                float age = Mathf.Repeat(simTime * speedMul + e.Phase, e.Period);
                float u = age / e.Period;
                float y = e.Origin.y + age * e.SpeedY;
                float x = e.Origin.x + Mathf.Sin(age * 3.1f + e.Phase) * e.DriftRadius;
                float z = e.Origin.z + Mathf.Cos(age * 2.5f + e.Phase) * e.DriftRadius;
                Vector3 pos = new Vector3(x, y, z);

                float fade = 1f - u * u;
                Color32 col = e.Color;
                col.a = (byte)Mathf.Clamp(Mathf.RoundToInt(e.Color.a * fade), 0, 255);

                float worldSize = e.SizePixels * px;
                Vector3 hr = right * (worldSize * 0.5f);
                Vector3 hu = up * (worldSize * 0.5f);
                int s = _verts.Count;
                _verts.Add(pos - hr - hu);
                _verts.Add(pos + hr - hu);
                _verts.Add(pos + hr + hu);
                _verts.Add(pos - hr + hu);
                for (int c = 0; c < 4; c++)
                    _colors.Add(col);
                _tris.Add(s); _tris.Add(s + 1); _tris.Add(s + 2);
                _tris.Add(s); _tris.Add(s + 2); _tris.Add(s + 3);
            }

            _emberMesh.Clear();
            _emberMesh.SetVertices(_verts);
            _emberMesh.SetColors(_colors);
            _emberMesh.SetTriangles(_tris, 0);
            _emberMesh.bounds = new Bounds(Vector3.zero, new Vector3(30f, 20f, 30f));
        }

        public override void TriggerAction()
        {
            _heatBoost = _heatBoost > 0.2f ? 0f : 0.7f;
        }
    }
}
