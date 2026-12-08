using CheckersBrawl.Rendering.Pixelart;
using CheckersBrawl.SceneArt;
using CheckersBrawl.Visual;
using UnityEngine;
using MaterialProps = CheckersBrawl.Rendering.RenderGlobals.MaterialProps;

namespace CheckersBrawl.MotifLab.Demos
{
    /// <summary>
    /// 半透明凝胶软体实验室：
    /// 白昼实验室底座 + 中心大型半透明高细分圆角凝胶台（内部包裹悬浮不透明核心，360° 透视可见）
    /// + 镀铬重球周期落下砸出高斯凹陷、体积守恒鼓胀与阻尼颤动 + 侧台小凝胶共震 + 红蓝单位站位。
    /// </summary>
    public sealed class GelBioDemo : MotifDemoBase
    {
        const string GelShader = "CheckersBrawl/PixelGelSoftbody";
        const float GelWidth = 4.2f;
        const float GelHeight = 2.2f;
        const float GelDepth = 4.2f;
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

        Mesh _sideGelMesh;
        Vector3[] _sideBaseVerts;
        Vector3[] _sideDeformedVerts;
        Vector3[] _sideNormals;
        int[] _sideTris;

        Transform _dropBall;
        Transform _innerCore;
        float _lastSimTime;
        float _pulseStartTime = -10f;

        public override string Id => "gel-bio";

        public override MotifAtmosphere Atmosphere => new MotifAtmosphere
        {
            BackgroundColor = Hex("#C6DCE2"),
            AmbientColor = Hex("#4B5B66"),
            SunColor = Hex("#FFFFFF"),
            SunIntensity = 1.15f,
            SunEuler = new Vector3(56f, 140f, 0f),
            CastShadows = true,
            ShadowStrength = 0.72f,
            UseCloudShadow = false,
            DefaultFocus = new Vector3(0f, 1.35f, 0f),
            DefaultYaw = 0f,
            OrbitSpanXZ = 13f,
        };

        protected override void OnBuild()
        {
            _pulseStartTime = -10f;

            // 1. 洁净实验室底座（y = 0 顶面，45° 宽倒角 + 暗青底座裙边）
            Material tileMat = MakeToonMat("GelLab_Tile", "#E4ECEE", 3f,
                PixelartMaterialFactory.CreaseModeDarken, PixelartMaterialFactory.OutlinePriorityGround);
            Material darkTrimMat = MakeToonMat("GelLab_Trim", "#263340", 3f,
                PixelartMaterialFactory.CreaseModeBrighten, PixelartMaterialFactory.OutlinePriorityDefault);
            Material hazardMat = MakeToonMat("GelLab_Hazard", "#F5B82E", 3f,
                PixelartMaterialFactory.CreaseModeDarken, PixelartMaterialFactory.OutlinePriorityDefault);
            Material innerOrbMat = MakeToonMat("GelLab_InnerCore", "#FF4A2E", 3f,
                PixelartMaterialFactory.CreaseModeBrighten, PixelartMaterialFactory.OutlinePriorityDefault);
            Material gyroMat = MakeToonMat("GelLab_GyroGold", "#FFD84A", 3f,
                PixelartMaterialFactory.CreaseModeBrighten, PixelartMaterialFactory.OutlinePriorityDefault);
            Material metalMat = MakeMetalMat("GelLab_Chrome", "#DCE4F0", noOutline: false);

            AddChamferPlatform("GelLab_Plinth", Vector3.zero, 0f, 10.6f, 8.6f, 1.4f, 0.35f, tileMat);
            AddChamferPlatform("GelLab_SubPlinth", Vector3.zero, -1.42f, 8.0f, 6.2f, 0.7f, 0.25f, darkTrimMat);

            // 凝胶盘框（深灰圆角围框 + 四角黄色缓冲块）
            var ringBuf = new MeshBuffers();
            MotifLabMath.AddHollowFrame(ringBuf, new Vector3(0f, 0.14f, 0f), 4.7f, 4.7f, 0.24f, 0.28f, 0f);
            // 将竖框横躺到 XZ 面
            Mesh ringMesh = MotifLabMeshUtil.BuildMesh("GelTray_Mesh", ringBuf);
            MotifLabMeshUtil.SpawnMeshObject(Root, "GelTray", ringMesh, darkTrimMat,
                new Vector3(0f, 0.14f, 0f), Quaternion.Euler(90f, 0f, 0f), CreatedAssets);

            Vector3[] cornerPads =
            {
                new Vector3( 3.9f, 0f,  3.1f),
                new Vector3(-3.9f, 0f,  3.1f),
                new Vector3( 3.9f, 0f, -3.1f),
                new Vector3(-3.9f, 0f, -3.1f),
            };
            for (int i = 0; i < cornerPads.Length; i++)
            {
                var pBuf = new MeshBuffers();
                MotifLabMath.AddChamferedSlab(pBuf, cornerPads[i], 0.55f, 1.1f, 1.1f, 0.55f, 0.14f);
                MotifLabMeshUtil.SpawnMeshObject(Root, "CornerPad_" + i,
                    MotifLabMeshUtil.BuildMesh("CornerPad_Mesh_" + i, pBuf), hazardMat,
                    Vector3.zero, Quaternion.identity, CreatedAssets);
            }

            // 2. 内部悬浮包裹核（不透明，置于半透明凝胶内部，验证 360° 透明透视与折射）
            var coreGo = new GameObject("GelInnerCore");
            coreGo.transform.SetParent(Root, false);
            coreGo.transform.localPosition = new Vector3(0f, 0.95f, 0f);
            _innerCore = coreGo.transform;

            var coreBuf = new MeshBuffers();
            MotifLabMath.AddPrism(coreBuf, Vector3.zero, -0.45f, 0.45f, 0.55f, 8, 22.5f, 0.85f);
            MotifLabMeshUtil.SpawnMeshObject(_innerCore, "CoreOcta",
                MotifLabMeshUtil.BuildMesh("CoreOcta_Mesh", coreBuf), innerOrbMat,
                Vector3.zero, Quaternion.identity, CreatedAssets);
            var ringCoreBuf = new MeshBuffers();
            MotifLabMath.AddHollowFrame(ringCoreBuf, Vector3.zero, 1.55f, 1.55f, 0.14f, 0.14f, 45f);
            MotifLabMeshUtil.SpawnMeshObject(_innerCore, "CoreGyro",
                MotifLabMeshUtil.BuildMesh("CoreGyro_Mesh", ringCoreBuf), gyroMat,
                Vector3.zero, Quaternion.Euler(35f, 0f, 0f), CreatedAssets);

            // 3. 主大型可形变半透明凝胶台（14×10×14 细分圆角体）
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

            Material gelMat = MotifLabMeshUtil.LoadShaderMaterial(GelShader, "MainGel_Mat", CreatedAssets);
            if (gelMat != null)
            {
                gelMat.SetColor(BodyColorId, Hex("#19D68C"));
                gelMat.SetColor(CoreColorId, Hex("#6DFFBE"));
                gelMat.SetColor(EdgeColorId, Hex("#C8FFF0"));
                gelMat.SetFloat(OpacityId, 0.44f);
                gelMat.SetFloat(RefractPixelsId, 3.2f);
            }
            MotifLabMeshUtil.SpawnMeshObject(Root, "MainGelBody", _mainGelMesh, gelMat,
                Vector3.zero, Quaternion.identity, CreatedAssets, castShadows: false, receiveShadows: false);

            // 4. 上方下砸重铬金属球
            Mesh ballMesh = MotifLabMeshUtil.ToUnityMesh("DropWeight_Mesh",
                CrewMeshFactory.LowPolySphere(0.72f, 16, 10));
            MeshRenderer ballR = MotifLabMeshUtil.SpawnMeshObject(Root, "DropWeight", ballMesh, metalMat,
                new Vector3(0f, 4.2f, 0f), Quaternion.identity, CreatedAssets);
            _dropBall = ballR.transform;

            // 5. 一侧次级橙色小凝胶垫（同步共震）
            MotifLabMath.BuildSubdividedRoundedBox(
                new Vector3(1.5f, 1.15f, 1.5f), 8, 6, 8, 0.22f,
                out _sideBaseVerts, out _sideNormals, out _sideTris);
            _sideDeformedVerts = new Vector3[_sideBaseVerts.Length];
            System.Array.Copy(_sideBaseVerts, _sideDeformedVerts, _sideBaseVerts.Length);

            _sideGelMesh = new Mesh { name = "SideGel_Mesh" };
            _sideGelMesh.MarkDynamic();
            _sideGelMesh.vertices = _sideDeformedVerts;
            _sideGelMesh.normals = _sideNormals;
            _sideGelMesh.triangles = _sideTris;
            _sideGelMesh.RecalculateBounds();

            Material sideGelMat = MotifLabMeshUtil.LoadShaderMaterial(GelShader, "SideGel_Mat", CreatedAssets);
            if (sideGelMat != null)
            {
                sideGelMat.SetColor(BodyColorId, Hex("#FF7B29"));
                sideGelMat.SetColor(CoreColorId, Hex("#FFC65C"));
                sideGelMat.SetColor(EdgeColorId, Hex("#FFF2B8"));
                sideGelMat.SetFloat(OpacityId, 0.48f);
                sideGelMat.SetFloat(RefractPixelsId, 2.5f);
            }
            MotifLabMeshUtil.SpawnMeshObject(Root, "SideGelBody", _sideGelMesh, sideGelMat,
                new Vector3(-3.4f, 0f, -2.0f), Quaternion.identity, CreatedAssets, castShadows: false, receiveShadows: false);

            // 6. 标准红蓝单位站立对比
            MotifLabMeshUtil.SpawnCrewProxy(Root, "Gel_CrewRed", isRedTeam: true,
                new Vector3(3.4f, 0f, -1.5f), 140f, CreatedAssets);
            MotifLabMeshUtil.SpawnCrewProxy(Root, "Gel_CrewBlue", isRedTeam: false,
                new Vector3(-2.6f, 0f, 2.7f), -40f, CreatedAssets);
        }

        public override void Step(float simTime, float deltaTime)
        {
            _lastSimTime = simTime;
            float t = Mathf.Repeat(simTime, BouncePeriod) / BouncePeriod;

            // 阶段：0~0.26 重球加速下落 -> 0.26~0.50 压入凝胶反弹 -> 0.50~1.0 重球上抛滞空、凝胶余震阻尼回弹
            float ballRadius = 0.72f;
            float apexHeight = 4.65f;
            float ballCenterY;
            float squash;
            float dentDepth;
            float jiggleAmp;
            float jigglePhase;

            if (t < 0.26f)
            {
                float u = t / 0.26f;
                float drop = u * u;
                ballCenterY = Mathf.Lerp(apexHeight, GelHeight + ballRadius * 0.92f, drop);
                squash = 0f;
                dentDepth = 0f;
                jiggleAmp = 0.02f * Mathf.Sin(t * 20f);
                jigglePhase = simTime * 18f;
            }
            else if (t < 0.50f)
            {
                float u = (t - 0.26f) / 0.24f;
                float press = Mathf.Sin(u * Mathf.PI); // 0 -> 1 -> 0
                squash = 0.24f * press;
                dentDepth = 0.68f * press;
                ballCenterY = GelHeight * (1f - squash) - dentDepth * 0.85f + ballRadius;
                jiggleAmp = 0.06f * press;
                jigglePhase = u * 12f;
            }
            else
            {
                float u = (t - 0.50f) / 0.50f;
                // 上抛抛物线回到 apexHeight
                float rise = 1f - (1f - u) * (1f - u);
                // 保持连续：u=0 起跳在 GelHeight + ballRadius*0.92，u=1 回到 apexHeight
                float parabola = Mathf.Sin(u * Mathf.PI * 0.5f);
                ballCenterY = Mathf.Lerp(GelHeight + ballRadius * 0.92f, apexHeight, parabola * 0.65f + rise * 0.35f);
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
                _innerCore.localPosition = new Vector3(0f, 0.95f - squash * 0.45f, 0f);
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

            if (_sideGelMesh != null)
            {
                MotifLabMath.DeformGelVertices(
                    _sideBaseVerts, _sideTris, _sideDeformedVerts, _sideNormals,
                    1.15f, squash * 0.45f, 0f, 0.8f, Vector2.zero, jigglePhase + 1.1f, jiggleAmp * 0.65f);
                _sideGelMesh.vertices = _sideDeformedVerts;
                _sideGelMesh.normals = _sideNormals;
                _sideGelMesh.RecalculateBounds();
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
