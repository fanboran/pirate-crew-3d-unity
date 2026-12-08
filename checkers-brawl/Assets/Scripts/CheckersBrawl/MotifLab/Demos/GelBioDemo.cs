using CheckersBrawl.Rendering.Pixelart;
using CheckersBrawl.SceneArt;
using CheckersBrawl.Visual;
using UnityEngine;
using MaterialProps = CheckersBrawl.Rendering.RenderGlobals.MaterialProps;

namespace CheckersBrawl.MotifLab.Demos
{
    /// <summary>
    /// 半透明凝胶软体实验室：
    /// 纯净工业级阶梯装甲地板与充足净空的凹陷标定蓄液槽（零六棱岩石、零穿模）
    /// + 中心大型半透明高细分圆角凝胶体（内部包裹悬浮核，透视折射下方格栅）+ 镀铬重球下砸颤动。
    /// </summary>
    public sealed class GelBioDemo : MotifDemoBase
    {
        const string GelShader = "CheckersBrawl/PixelGelSoftbody";
        const float GelWidth = 4.2f;
        const float GelHeight = 2.2f;
        const float GelDepth = 4.2f;
        const float GelBottomY = 0.02f;
        const float BouncePeriod = 2.6f;

        static readonly int BodyColorId = Shader.PropertyToID("_BodyColor");
        static readonly int CoreColorId = Shader.PropertyToID("_CoreColor");
        static readonly int EdgeColorId = Shader.PropertyToID("_EdgeColor");
        static readonly int OpacityId = Shader.PropertyToID("_Opacity");
        static readonly int RefractPixelsId = Shader.PropertyToID("_RefractPixels");

        Mesh _mainGelMesh;
        Vector3[] _mainBaseVerts;
        Vector3[] _mainDeformedVerts;
        Vector3[] _mainNormals;
        int[] _mainTris;

        Transform _dropBall;
        Transform _innerCore;
        float _lastSimTime;
        float _pulseStartTime = -10f;

        public override string Id => "gel-bio";

        public override MotifAtmosphere Atmosphere => new MotifAtmosphere
        {
            BackgroundColor = Hex("#8BA7B3"),
            AmbientColor = Hex("#42535E"),
            SunColor = Hex("#FFFFFF"),
            SunIntensity = 1.15f,
            SunEuler = new Vector3(56f, 140f, 0f),
            CastShadows = true,
            ShadowStrength = 0.72f,
            UseCloudShadow = false,
            DefaultFocus = new Vector3(0f, 1.15f, 0f),
            DefaultYaw = 0f,
            OrbitSpanXZ = 13.5f,
        };

        protected override void OnBuild()
        {
            _pulseStartTime = -10f;

            // 1. 洁净工业级阶梯蓄液座（纯机械几何，无六棱柱、零底座/液槽/凝胶穿模）
            Material deckPlateMat = MakeToonMat("GelLab_DeckPlate", "#CBD8DE", 3f,
                PixelartMaterialFactory.CreaseModeDarken, PixelartMaterialFactory.OutlinePriorityGround);
            Material subDeckMat = MakeToonMat("GelLab_SubDeck", "#495B66", 3f,
                PixelartMaterialFactory.CreaseModeDarken, PixelartMaterialFactory.OutlinePriorityGround);
            Material darkHullMat = MakeToonMat("GelLab_DarkHull", "#232E36", 3f,
                PixelartMaterialFactory.CreaseModeBrighten, PixelartMaterialFactory.OutlinePriorityDefault);
            Material gridBarMat = MakeToonMat("GelLab_GridCyan", "#28B8A0", 2f,
                PixelartMaterialFactory.CreaseModeBrighten, PixelartMaterialFactory.OutlinePriorityDefault);
            Material innerOrbMat = MakeToonMat("GelLab_InnerCore", "#FF4A2E", 3f,
                PixelartMaterialFactory.CreaseModeBrighten, PixelartMaterialFactory.OutlinePriorityDefault);
            Material gyroMat = MakeToonMat("GelLab_GyroGold", "#FFD84A", 3f,
                PixelartMaterialFactory.CreaseModeBrighten, PixelartMaterialFactory.OutlinePriorityDefault);
            Material metalMat = MakeMetalMat("GelLab_Chrome", "#DCE4F0", noOutline: false);

            // 严密叠层底座：SubFrame topY=-0.22；MidDeckBed topY=-0.02（botY=-0.22 严密坐实）
            AddChamferPlatform("GelLab_BottomKeel", Vector3.zero, -0.22f, 9.2f, 9.2f, 0.85f, 0.34f, darkHullMat);
            AddChamferPlatform("GelLab_MidSubDeck", Vector3.zero, -0.02f, 10.6f, 10.6f, 0.20f, 0.32f, subDeckMat);

            // 外环独立装甲地板块（严格落在 |x|或|z| ∈ [3.16, 4.80]，与内框外沿 ±2.96 留出清晰排水槽）
            BuildPerimeterArmorTiles(deckPlateMat);

            // 中心蓄液井底与标定格栅（位于 GelBottomY=0.02 之下，透射不 Z-fighting）
            AddChamferPlatform("GelVat_WellFloor", Vector3.zero, -0.01f, 5.16f, 5.16f, 0.03f, 0.02f, darkHullMat);
            var gridBuf = new MeshBuffers();
            for (int g = -1; g <= 1; g++)
            {
                float offset = g * 1.25f;
                MotifLabMath.AddChamferedSlab(gridBuf, new Vector3(offset, 0f, 0f), 0.01f, 0.20f, 4.70f, 0.02f, 0.01f);
                MotifLabMath.AddChamferedSlab(gridBuf, new Vector3(0f, 0f, offset), 0.01f, 4.70f, 0.20f, 0.02f, 0.01f);
            }
            MotifLabMeshUtil.SpawnMeshObject(Root, "GelVat_CalibrationGrid",
                MotifLabMeshUtil.BuildMesh("GelVat_GridMesh", gridBuf), gridBarMat,
                Vector3.zero, Quaternion.identity, CreatedAssets);

            // 蓄液框：内口 5.20m（±2.60m），高于峰值下压体积膨胀半宽（2.41m），凝胶全程零穿边框！
            var collarBuf = new MeshBuffers();
            MotifLabMath.AddHollowFrame(collarBuf, Vector3.zero, 5.92f, 5.92f, 0.36f, 0.32f, 0f);
            MotifLabMeshUtil.SpawnMeshObject(Root, "GelVat_Collar",
                MotifLabMeshUtil.BuildMesh("GelVat_CollarMesh", collarBuf), darkHullMat,
                new Vector3(0f, 0.14f, 0f), Quaternion.Euler(90f, 0f, 0f), CreatedAssets);

            // 四角压边限位块（严格坐在围框顶面 y = 0.30 上方，构成蓄液槽工装结构）
            var clampBuf = new MeshBuffers();
            float cOff = 2.78f;
            Vector2[] clampPos =
            {
                new Vector2( cOff,  cOff),
                new Vector2(-cOff,  cOff),
                new Vector2( cOff, -cOff),
                new Vector2(-cOff, -cOff),
            };
            for (int i = 0; i < clampPos.Length; i++)
            {
                MotifLabMath.AddChamferedSlab(clampBuf, new Vector3(clampPos[i].x, 0f, clampPos[i].y),
                    0.42f, 0.56f, 0.56f, 0.12f, 0.04f);
            }
            MotifLabMeshUtil.SpawnMeshObject(Root, "GelVat_Clamps",
                MotifLabMeshUtil.BuildMesh("GelVat_ClampsMesh", clampBuf), deckPlateMat,
                Vector3.zero, Quaternion.identity, CreatedAssets);

            // 2. 内部悬浮包裹核（位于凝胶中心）
            var coreGo = new GameObject("GelInnerCore");
            coreGo.transform.SetParent(Root, false);
            coreGo.transform.localPosition = new Vector3(0f, 1.00f, 0f);
            _innerCore = coreGo.transform;

            var coreBuf = new MeshBuffers();
            MotifLabMath.AddPrism(coreBuf, Vector3.zero, -0.44f, 0.44f, 0.54f, 8, 22.5f, 0.85f);
            MotifLabMeshUtil.SpawnMeshObject(_innerCore, "CoreOcta",
                MotifLabMeshUtil.BuildMesh("CoreOcta_Mesh", coreBuf), innerOrbMat,
                Vector3.zero, Quaternion.identity, CreatedAssets);
            var ringCoreBuf = new MeshBuffers();
            MotifLabMath.AddHollowFrame(ringCoreBuf, Vector3.zero, 1.50f, 1.50f, 0.14f, 0.14f, 45f);
            MotifLabMeshUtil.SpawnMeshObject(_innerCore, "CoreGyro",
                MotifLabMeshUtil.BuildMesh("CoreGyro_Mesh", ringCoreBuf), gyroMat,
                Vector3.zero, Quaternion.Euler(35f, 0f, 0f), CreatedAssets);

            // 3. 主大型可形变半透明凝胶台（底面置于 GelBottomY = 0.02）
            MotifLabMath.BuildSubdividedRoundedBox(
                new Vector3(GelWidth, GelHeight, GelDepth), 14, 10, 14, 0.42f,
                out _mainBaseVerts, out _mainNormals, out _mainTris);
            _mainDeformedVerts = new Vector3[_mainBaseVerts.Length];
            System.Array.Copy(_mainBaseVerts, _mainDeformedVerts, _mainBaseVerts.Length);

            _mainGelMesh = new Mesh { name = "MainGel_Mesh" };
            _mainGelMesh.MarkDynamic();
            _mainGelMesh.vertices = _mainDeformedVerts;
            _mainGelMesh.normals = _mainNormals;
            _mainGelMesh.triangles = _mainTris;
            _mainGelMesh.RecalculateBounds();
            CreatedAssets.Add(_mainGelMesh);

            Material gelMat = MotifLabMeshUtil.LoadShaderMaterial(GelShader, "MainGel_Mat", CreatedAssets);
            if (gelMat != null)
            {
                gelMat.SetColor(BodyColorId, Hex("#19D68C"));
                gelMat.SetColor(CoreColorId, Hex("#6DFFBE"));
                gelMat.SetColor(EdgeColorId, Hex("#C8FFF0"));
                gelMat.SetFloat(OpacityId, 0.44f);
                gelMat.SetFloat(RefractPixelsId, 3.4f);
            }
            MotifLabMeshUtil.SpawnMeshObject(Root, "MainGelBody", _mainGelMesh, gelMat,
                new Vector3(0f, GelBottomY, 0f), Quaternion.identity, CreatedAssets,
                castShadows: false, receiveShadows: false);

            // 4. 上方下砸重铬金属球
            Mesh ballMesh = MotifLabMeshUtil.ToUnityMesh("DropWeight_Mesh",
                CrewMeshFactory.LowPolySphere(0.74f, 16, 10));
            CreatedAssets.Add(ballMesh);
            MeshRenderer ballR = MotifLabMeshUtil.SpawnMeshObject(Root, "DropWeight", ballMesh, metalMat,
                new Vector3(0f, 4.2f, 0f), Quaternion.identity, CreatedAssets);
            _dropBall = ballR.transform;
        }

        void BuildPerimeterArmorTiles(Material deckPlateMat)
        {
            var buf = new MeshBuffers();
            // 严密分布在槽框外沿 (±2.96) 与平台平顶边 (±4.98) 之间，零悬空、零穿框
            float outerCoord = 3.98f;
            float[] midCoords = { -1.96f, 0.0f, 1.96f };

            // 4 个正交侧条带各 3 块方砖 + 4 个角砖 = 16 块完整环带拼砖
            for (int i = 0; i < midCoords.Length; i++)
            {
                MotifLabMath.AddChamferedSlab(buf, new Vector3(midCoords[i], 0f,  outerCoord), 0.10f, 1.82f, 1.64f, 0.12f, 0.03f);
                MotifLabMath.AddChamferedSlab(buf, new Vector3(midCoords[i], 0f, -outerCoord), 0.10f, 1.82f, 1.64f, 0.12f, 0.03f);
                MotifLabMath.AddChamferedSlab(buf, new Vector3( outerCoord, 0f, midCoords[i]), 0.10f, 1.64f, 1.82f, 0.12f, 0.03f);
                MotifLabMath.AddChamferedSlab(buf, new Vector3(-outerCoord, 0f, midCoords[i]), 0.10f, 1.64f, 1.82f, 0.12f, 0.03f);
            }

            Vector2[] corners =
            {
                new Vector2( outerCoord,  outerCoord),
                new Vector2(-outerCoord,  outerCoord),
                new Vector2( outerCoord, -outerCoord),
                new Vector2(-outerCoord, -outerCoord),
            };
            for (int i = 0; i < corners.Length; i++)
            {
                MotifLabMath.AddChamferedSlab(buf, new Vector3(corners[i].x, 0f, corners[i].y),
                    0.10f, 1.64f, 1.64f, 0.12f, 0.03f);
            }

            MotifLabMeshUtil.SpawnMeshObject(Root, "Gel_PerimeterTiles",
                MotifLabMeshUtil.BuildMesh("Gel_PerimeterTiles_Mesh", buf), deckPlateMat,
                Vector3.zero, Quaternion.identity, CreatedAssets);
        }

        public override void Step(float simTime, float deltaTime)
        {
            _lastSimTime = simTime;
            float t = Mathf.Repeat(simTime, BouncePeriod) / BouncePeriod;

            float ballRadius = 0.74f;
            float apexHeight = 4.65f;
            float gelTopY = GelBottomY + GelHeight;
            float ballCenterY;
            float squash;
            float dentDepth;
            float jiggleAmp;
            float jigglePhase;

            if (t < 0.26f)
            {
                float u = t / 0.26f;
                float drop = u * u;
                ballCenterY = Mathf.Lerp(apexHeight, gelTopY + ballRadius * 0.92f, drop);
                squash = 0f;
                dentDepth = 0f;
                jiggleAmp = 0.02f * Mathf.Sin(t * 20f);
                jigglePhase = simTime * 18f;
            }
            else if (t < 0.50f)
            {
                float u = (t - 0.26f) / 0.24f;
                float press = Mathf.Sin(u * Mathf.PI);
                squash = 0.24f * press;
                dentDepth = 0.68f * press;
                ballCenterY = GelBottomY + GelHeight * (1f - squash) - dentDepth * 0.85f + ballRadius;
                jiggleAmp = 0.06f * press;
                jigglePhase = u * 12f;
            }
            else
            {
                float u = (t - 0.50f) / 0.50f;
                float rise = 1f - (1f - u) * (1f - u);
                float parabola = Mathf.Sin(u * Mathf.PI * 0.5f);
                ballCenterY = Mathf.Lerp(gelTopY + ballRadius * 0.92f, apexHeight, parabola * 0.65f + rise * 0.35f);
                float decay = Mathf.Exp(-u * 4.5f);
                float ring = Mathf.Cos(u * Mathf.PI * 6.5f);
                squash = -0.10f * decay * ring;
                dentDepth = -0.14f * decay * ring;
                jiggleAmp = 0.16f * decay;
                jigglePhase = u * 26f;
            }

            if (_dropBall != null)
            {
                _dropBall.localPosition = new Vector3(0f, ballCenterY, 0f);
                _dropBall.localRotation = Quaternion.Euler(simTime * 45f, simTime * 75f, 0f);
            }

            if (_innerCore != null)
            {
                _innerCore.localPosition = new Vector3(0f, 1.00f - squash * 0.45f, 0f);
                _innerCore.localRotation = Quaternion.Euler(
                    Mathf.Sin(simTime * 2f) * 16f,
                    simTime * 60f,
                    Mathf.Cos(simTime * 1.7f) * 12f);
            }

            if (_mainGelMesh != null)
            {
                float extraAge = simTime - _pulseStartTime;
                if (extraAge >= 0f && extraAge < 1.4f)
                {
                    float pulseDecay = Mathf.Exp(-extraAge * 3.5f);
                    squash += 0.14f * pulseDecay * Mathf.Sin(extraAge * 18f);
                    jiggleAmp += 0.12f * pulseDecay;
                }
                MotifLabMath.DeformGelVertices(
                    _mainBaseVerts, _mainTris, _mainDeformedVerts, _mainNormals,
                    GelHeight, squash, dentDepth, 1.35f, Vector2.zero, jigglePhase, jiggleAmp);
                _mainGelMesh.vertices = _mainDeformedVerts;
                _mainGelMesh.normals = _mainNormals;
                _mainGelMesh.RecalculateBounds();
            }
        }

        public override void TriggerAction()
        {
            _pulseStartTime = _lastSimTime;
        }

        public override void ResetState()
        {
            _lastSimTime = 0f;
            _pulseStartTime = -10f;
        }
    }
}
