using CheckersBrawl.Rendering.Pixelart;
using CheckersBrawl.SceneArt;
using CheckersBrawl.Visual;
using UnityEngine;

namespace CheckersBrawl.MotifLab.Demos
{
    /// <summary>
    /// 凝胶软体特性展示台：
    /// 纯白扁平白模展示基座（零多余装饰）+ 同台对比的四组不同物理特性透明软体：
    ///   1. 重球下砸高弹压缩凹陷垫（Emerald Cushion + DropWeight）
    ///   2. 高柱横向剪切摆动果冻柱（Cyan Sway Pillar）
    ///   3. 体积守恒弹跳拉压软体球（Amber Bounce Sphere）
    ///   4. 同心表面行波涟漪果冻盘（Rose Ripple Dome）
    /// </summary>
    public sealed class GelBioDemo : MotifDemoBase
    {
        const string GelShader = "CheckersBrawl/PixelGelSoftbody";
        const float CushionWidth = 3.1f;
        const float CushionHeight = 1.75f;
        const float CushionDepth = 3.1f;
        const float SwayHeight = 3.1f;
        const float SphereRadius = 0.96f;
        const float DomeHeight = 1.25f;
        const float BouncePeriod = 2.6f;

        static readonly int BodyColorId = Shader.PropertyToID("_BodyColor");
        static readonly int CoreColorId = Shader.PropertyToID("_CoreColor");
        static readonly int EdgeColorId = Shader.PropertyToID("_EdgeColor");
        static readonly int OpacityId = Shader.PropertyToID("_Opacity");
        static readonly int RefractPixelsId = Shader.PropertyToID("_RefractPixels");

        struct SoftSpecimen
        {
            public Mesh Mesh;
            public Vector3[] BaseVerts;
            public Vector3[] DeformedVerts;
            public Vector3[] Normals;
            public int[] Tris;
            public Transform Root;
        }

        SoftSpecimen _cushion;
        SoftSpecimen _pillar;
        SoftSpecimen _sphere;
        SoftSpecimen _dome;

        Transform _dropBall;
        float _lastSimTime;
        float _pulseStartTime = -10f;

        static readonly Vector3 CushionPos = new Vector3(-2.05f, 0f, 1.45f);
        static readonly Vector3 PillarPos = new Vector3(2.05f, 0f, 1.55f);
        static readonly Vector3 SpherePos = new Vector3(-2.00f, 0f, -1.55f);
        static readonly Vector3 DomePos = new Vector3(2.05f, 0f, -1.55f);

        public override string Id => "gel-bio";

        public override MotifAtmosphere Atmosphere => new MotifAtmosphere
        {
            BackgroundColor = Hex("#C6D3DC"),
            AmbientColor = Hex("#525E66"),
            SunColor = Hex("#FFFFFF"),
            SunIntensity = 1.15f,
            SunEuler = new Vector3(56f, 140f, 0f),
            CastShadows = true,
            ShadowStrength = 0.62f,
            UseCloudShadow = false,
            DefaultFocus = new Vector3(0f, 1.05f, 0f),
            DefaultYaw = 0f,
            OrbitSpanXZ = 16.5f,
        };

        protected override void OnBuild()
        {
            _pulseStartTime = -10f;

            // 1. 纯白标准扁平立方体展示基座（足够宽阔，确保半透明软体与腾空重球不骑在后沿黑描边线上）
            Material whitePlinthMat = MakeToonMat("Studio_WhitePlinth", "#F4F6F8", 3f,
                PixelartMaterialFactory.CreaseModeDarken, PixelartMaterialFactory.OutlinePriorityGround);
            Material chromeMat = MakeMetalMat("Gel_ChromeBall", "#DCE4F0", noOutline: false);

            var plinthBuf = new MeshBuffers();
            MotifLabMath.AddChamferedSlab(plinthBuf, Vector3.zero, 0f, 15.8f, 14.2f, 0.72f, 0.08f);
            MotifLabMeshUtil.SpawnMeshObject(Root, "StudioWhitePlinth",
                MotifLabMeshUtil.BuildMesh("StudioWhitePlinth_Mesh", plinthBuf), whitePlinthMat,
                Vector3.zero, Quaternion.identity, CreatedAssets);

            // 2. 四组不同形态与运动物理特性的软体样本
            _cushion = SpawnBoxSpecimen("Soft_CushionEmerald", CushionPos,
                new Vector3(CushionWidth, CushionHeight, CushionDepth), 14, 10, 14, 0.36f,
                "#18D88A", "#70FFC4", "#D0FFF2", 0.50f, 3.4f);

            _pillar = SpawnBoxSpecimen("Soft_PillarCyan", PillarPos,
                new Vector3(1.38f, SwayHeight, 1.38f), 8, 16, 8, 0.28f,
                "#1BC4FF", "#76E6FF", "#D8FAFF", 0.52f, 3.0f);

            _sphere = SpawnSphereSpecimen("Soft_SphereAmber", SpherePos, SphereRadius, 12,
                "#FF8424", "#FFC458", "#FFF0C2", 0.54f, 3.2f);

            _dome = SpawnBoxSpecimen("Soft_DomeRose", DomePos,
                new Vector3(2.90f, DomeHeight, 2.90f), 16, 8, 16, 0.42f,
                "#FF468C", "#FF90BC", "#FFD8E8", 0.50f, 3.6f);

            // 3. 压砸重球（仅用于激发 1 号缓冲软体垫的高斯凹陷形变）
            Mesh ballMesh = MotifLabMeshUtil.ToUnityMesh("DropWeight_Mesh",
                CrewMeshFactory.LowPolySphere(0.68f, 16, 10));
            CreatedAssets.Add(ballMesh);
            MeshRenderer ballR = MotifLabMeshUtil.SpawnMeshObject(Root, "DropWeight", ballMesh, chromeMat,
                CushionPos + new Vector3(0f, 4.0f, 0f), Quaternion.identity, CreatedAssets);
            _dropBall = ballR.transform;
        }

        SoftSpecimen SpawnBoxSpecimen(
            string name,
            Vector3 pos,
            Vector3 size,
            int sx,
            int sy,
            int sz,
            float roundR,
            string bodyHex,
            string coreHex,
            string edgeHex,
            float opacity,
            float refractPx)
        {
            MotifLabMath.BuildSubdividedRoundedBox(size, sx, sy, sz, roundR,
                out Vector3[] baseVerts, out Vector3[] normals, out int[] tris);
            return FinalizeSpecimen(name, pos, baseVerts, normals, tris,
                bodyHex, coreHex, edgeHex, opacity, refractPx);
        }

        SoftSpecimen SpawnSphereSpecimen(
            string name,
            Vector3 pos,
            float radius,
            int segs,
            string bodyHex,
            string coreHex,
            string edgeHex,
            float opacity,
            float refractPx)
        {
            MotifLabMath.BuildSubdividedSphere(radius, segs,
                out Vector3[] baseVerts, out Vector3[] normals, out int[] tris);
            return FinalizeSpecimen(name, pos, baseVerts, normals, tris,
                bodyHex, coreHex, edgeHex, opacity, refractPx);
        }

        SoftSpecimen FinalizeSpecimen(
            string name,
            Vector3 pos,
            Vector3[] baseVerts,
            Vector3[] normals,
            int[] tris,
            string bodyHex,
            string coreHex,
            string edgeHex,
            float opacity,
            float refractPx)
        {
            var deformed = new Vector3[baseVerts.Length];
            System.Array.Copy(baseVerts, deformed, baseVerts.Length);

            var mesh = new Mesh { name = name + "_Mesh" };
            mesh.MarkDynamic();
            mesh.vertices = deformed;
            mesh.normals = normals;
            mesh.triangles = tris;
            mesh.RecalculateBounds();
            CreatedAssets.Add(mesh);

            Material mat = MotifLabMeshUtil.LoadShaderMaterial(GelShader, name + "_Mat", CreatedAssets);
            if (mat != null)
            {
                mat.SetColor(BodyColorId, Hex(bodyHex));
                mat.SetColor(CoreColorId, Hex(coreHex));
                mat.SetColor(EdgeColorId, Hex(edgeHex));
                mat.SetFloat(OpacityId, opacity);
                mat.SetFloat(RefractPixelsId, refractPx);
            }

            MeshRenderer r = MotifLabMeshUtil.SpawnMeshObject(Root, name, mesh, mat,
                pos, Quaternion.identity, CreatedAssets, castShadows: false, receiveShadows: false);

            return new SoftSpecimen
            {
                Mesh = mesh,
                BaseVerts = baseVerts,
                DeformedVerts = deformed,
                Normals = normals,
                Tris = tris,
                Root = r.transform,
            };
        }

        public override void Step(float simTime, float deltaTime)
        {
            _lastSimTime = simTime;
            float t = Mathf.Repeat(simTime, BouncePeriod) / BouncePeriod;

            // 1. 翡翠缓冲垫：重球压缩凹陷 + 体积守恒阻尼回弹
            float ballRadius = 0.68f;
            float apexHeight = 3.55f;
            float ballCenterY;
            float squash;
            float dentDepth;
            float jiggleAmp;
            float jigglePhase;

            if (t < 0.26f)
            {
                float u = t / 0.26f;
                ballCenterY = Mathf.Lerp(apexHeight, CushionHeight + ballRadius * 0.92f, u * u);
                squash = 0f;
                dentDepth = 0f;
                jiggleAmp = 0.02f * Mathf.Sin(t * 20f);
                jigglePhase = simTime * 18f;
            }
            else if (t < 0.50f)
            {
                float u = (t - 0.26f) / 0.24f;
                float press = Mathf.Sin(u * Mathf.PI);
                squash = 0.26f * press;
                dentDepth = 0.64f * press;
                ballCenterY = CushionHeight * (1f - squash) - dentDepth * 0.85f + ballRadius;
                jiggleAmp = 0.06f * press;
                jigglePhase = u * 12f;
            }
            else
            {
                float u = (t - 0.50f) / 0.50f;
                float rise = 1f - (1f - u) * (1f - u);
                float parabola = Mathf.Sin(u * Mathf.PI * 0.5f);
                ballCenterY = Mathf.Lerp(CushionHeight + ballRadius * 0.92f, apexHeight, parabola * 0.65f + rise * 0.35f);
                float decay = Mathf.Exp(-u * 4.5f);
                float ring = Mathf.Cos(u * Mathf.PI * 6.5f);
                squash = -0.10f * decay * ring;
                dentDepth = -0.14f * decay * ring;
                jiggleAmp = 0.16f * decay;
                jigglePhase = u * 26f;
            }

            if (_dropBall != null)
            {
                _dropBall.localPosition = new Vector3(CushionPos.x, ballCenterY, CushionPos.z);
                _dropBall.localRotation = Quaternion.Euler(simTime * 45f, simTime * 75f, 0f);
            }

            float extraAge = simTime - _pulseStartTime;
            float boost = (extraAge >= 0f && extraAge < 1.4f) ? Mathf.Exp(-extraAge * 3.5f) : 0f;

            if (_cushion.Mesh != null)
            {
                MotifLabMath.DeformGelVertices(
                    _cushion.BaseVerts, _cushion.Tris, _cushion.DeformedVerts, _cushion.Normals,
                    CushionHeight, squash + boost * 0.14f * Mathf.Sin(extraAge * 18f),
                    dentDepth, 1.15f, Vector2.zero, jigglePhase, jiggleAmp + boost * 0.12f);
                CommitMesh(_cushion);
            }

            // 2. 青色高柱：弹性剪切摇摆
            if (_pillar.Mesh != null)
            {
                MotifLabMath.DeformGelShearSway(
                    _pillar.BaseVerts, _pillar.Tris, _pillar.DeformedVerts, _pillar.Normals,
                    SwayHeight, 0.42f + boost * 0.25f, simTime * 4.6f);
                CommitMesh(_pillar);
            }

            // 3. 琥珀软体球：落地压扁 + 跃起竖向拉伸（体积守恒）
            if (_sphere.Mesh != null && _sphere.Root != null)
            {
                float hopPhase = Mathf.Repeat(simTime + 0.65f, 1.8f) / 1.8f;
                float jumpHeight = 0f;
                float spSquash;
                if (hopPhase < 0.24f)
                {
                    float u = hopPhase / 0.24f;
                    spSquash = Mathf.Sin(u * Mathf.PI) * 0.34f;
                }
                else
                {
                    float u = (hopPhase - 0.24f) / 0.76f;
                    jumpHeight = Mathf.Sin(u * Mathf.PI) * 1.10f;
                    spSquash = -Mathf.Sin(u * Mathf.PI) * 0.22f;
                }
                _sphere.Root.localPosition = new Vector3(SpherePos.x, jumpHeight, SpherePos.z);
                MotifLabMath.DeformGelVertices(
                    _sphere.BaseVerts, _sphere.Tris, _sphere.DeformedVerts, _sphere.Normals,
                    SphereRadius * 2f, spSquash + boost * 0.12f, 0f, 1.0f, Vector2.zero, simTime * 11f, 0.05f);
                CommitMesh(_sphere);
            }

            // 4. 玫红果冻盘：表面同心行波涟漪与呼吸膨胀
            if (_dome.Mesh != null)
            {
                MotifLabMath.DeformGelWaveDome(
                    _dome.BaseVerts, _dome.Tris, _dome.DeformedVerts, _dome.Normals,
                    DomeHeight, 0.20f + boost * 0.12f, simTime * 4.2f);
                CommitMesh(_dome);
            }
        }

        static void CommitMesh(in SoftSpecimen s)
        {
            s.Mesh.vertices = s.DeformedVerts;
            s.Mesh.normals = s.Normals;
            s.Mesh.RecalculateBounds();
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
