using CheckersBrawl.Rendering.Pixelart;
using CheckersBrawl.SceneArt;
using UnityEngine;
using MaterialProps = CheckersBrawl.Rendering.RenderGlobals.MaterialProps;

namespace CheckersBrawl.MotifLab.Demos
{
    /// <summary>
    /// 琉璃太阳神殿：
    /// 白玉双层阶台 + 暖金铜柱 + 3 面带实体框的几何彩色花窗屏风 + 方向光解析彩色地面投影
    /// + 像素体积光束 + 随太阳轻微扫描而滑动的地面彩色光斑 + 红蓝单位站位。
    /// </summary>
    public sealed class StainedAtriumDemo : MotifDemoBase
    {
        const string StainedGlassShader = "CheckersBrawl/PixelStainedGlass";
        const string ProjectionShader = "CheckersBrawl/PixelStainedProjection";
        const string GodRayShader = "CheckersBrawl/PixelGodRay";

        static readonly int PatternPhaseId = Shader.PropertyToID("_PatternPhase");

        Transform _floatingPrism;
        float _sunYawOffset;
        bool _sweepSun = true;

        readonly PanelSpec[] _panels =
        {
            new PanelSpec(new Vector3(-2.6f, 2.35f,  2.1f), 145f, 2.5f, 3.5f),
            new PanelSpec(new Vector3( 0.2f, 2.35f,  3.2f), 175f, 2.5f, 3.5f),
            new PanelSpec(new Vector3(-3.5f, 2.35f, -0.9f), 108f, 2.5f, 3.5f),
        };

        readonly struct PanelSpec
        {
            public readonly Vector3 Center;
            public readonly float YawDeg;
            public readonly float Width;
            public readonly float Height;

            public PanelSpec(Vector3 center, float yawDeg, float width, float height)
            {
                Center = center;
                YawDeg = yawDeg;
                Width = width;
                Height = height;
            }
        }

        public override string Id => "stained-atrium";

        public override MotifAtmosphere Atmosphere => new MotifAtmosphere
        {
            BackgroundColor = Hex("#87B9D4"),
            AmbientColor = Hex("#4B596D"),
            SunColor = Hex("#FFF8EB"),
            SunIntensity = 1.15f,
            SunEuler = new Vector3(50f, 138f, 0f),
            CastShadows = true,
            ShadowStrength = 0.72f,
            UseCloudShadow = false,
            DefaultFocus = new Vector3(-0.3f, 1.45f, 0.2f),
            DefaultYaw = 0f,
            OrbitSpanXZ = 14f,
        };

        protected override void OnBuild()
        {
            _sunYawOffset = 0f;

            Material marbleMat = MakeToonMat("Atrium_Marble", "#F2EEE5", 4f,
                PixelartMaterialFactory.CreaseModeDarken, PixelartMaterialFactory.OutlinePriorityGround);
            Material trimMarbleMat = MakeToonMat("Atrium_TrimMarble", "#D6CFC1", 4f,
                PixelartMaterialFactory.CreaseModeDarken, PixelartMaterialFactory.OutlinePriorityGround);
            Material bronzeMat = MakeMetalMat("Atrium_Bronze", "#D9A443", noOutline: false);
            Material glassMat0 = MotifLabMeshUtil.LoadShaderMaterial(StainedGlassShader, "Atrium_Glass0", CreatedAssets);
            Material glassMat1 = MotifLabMeshUtil.LoadShaderMaterial(StainedGlassShader, "Atrium_Glass1", CreatedAssets);
            Material glassMat2 = MotifLabMeshUtil.LoadShaderMaterial(StainedGlassShader, "Atrium_Glass2", CreatedAssets);
            Material[] glassMats = { glassMat0, glassMat1, glassMat2 };
            for (int i = 0; i < glassMats.Length; i++)
            {
                if (glassMats[i] != null)
                    glassMats[i].SetFloat(PatternPhaseId, i);
            }

            // 1. 双层白玉阶台（下台 y = 0.4，上坛 y = 1.0）
            AddChamferPlatform("Atrium_LowerDeck", Vector3.zero, 0.4f, 10.6f, 9.4f, 1.2f, 0.30f, marbleMat);
            AddChamferPlatform("Atrium_SubBase", Vector3.zero, -0.82f, 8.2f, 7.2f, 0.7f, 0.24f, trimMarbleMat);
            AddChamferPlatform("Atrium_UpperDais", new Vector3(-1.4f, 0f, 1.1f), 1.0f, 5.2f, 4.6f, 0.62f, 0.20f, marbleMat);

            // 2. 四角暖金铜柱（实体边框与建筑骨架）
            Vector3[] pillarXZ =
            {
                new Vector3( 4.1f, 0.4f,  3.5f),
                new Vector3( 4.1f, 0.4f, -3.5f),
                new Vector3(-4.1f, 0.4f, -3.5f),
                new Vector3(-4.1f, 0.4f,  3.5f),
            };
            var pillarBuf = new MeshBuffers();
            for (int i = 0; i < pillarXZ.Length; i++)
            {
                MotifLabMath.AddPrism(pillarBuf, pillarXZ[i], 0.4f, 0.65f, 0.52f, 8, 22.5f, 0.85f);
                MotifLabMath.AddPrism(pillarBuf, pillarXZ[i], 0.65f, 3.65f, 0.34f, 8, 22.5f, 0.92f);
                MotifLabMath.AddPrism(pillarBuf, pillarXZ[i], 3.65f, 3.95f, 0.48f, 8, 22.5f, 1.05f);
            }
            MotifLabMeshUtil.SpawnMeshObject(Root, "BronzePillars",
                MotifLabMeshUtil.BuildMesh("BronzePillars_Mesh", pillarBuf), bronzeMat,
                Vector3.zero, Quaternion.identity, CreatedAssets);

            // 3. 三面彩色琉璃花窗屏风（铜外框投影 + 透明彩色琉璃面片不挡光）
            Material rayMat = MotifLabMeshUtil.LoadShaderMaterial(GodRayShader, "Atrium_GodRayMat", CreatedAssets);
            if (rayMat != null)
            {
                rayMat.SetColor(MaterialProps.BaseColor, Hex("#FFEFA8"));
                rayMat.SetFloat("_Opacity", 0.24f);
            }

            for (int i = 0; i < _panels.Length; i++)
            {
                PanelSpec spec = _panels[i];
                var frameBuf = new MeshBuffers();
                MotifLabMath.AddHollowFrame(frameBuf, spec.Center, spec.Width, spec.Height, 0.24f, 0.28f, spec.YawDeg);
                MotifLabMeshUtil.SpawnMeshObject(Root, "WindowFrame_" + i,
                    MotifLabMeshUtil.BuildMesh("WindowFrame_Mesh_" + i, frameBuf), bronzeMat,
                    Vector3.zero, Quaternion.identity, CreatedAssets);

                Quaternion rot = Quaternion.Euler(0f, spec.YawDeg, 0f);
                Mesh paneMesh = MotifLabMeshUtil.BuildQuadMesh("WindowPane_Mesh_" + i,
                    spec.Width - 0.36f, spec.Height - 0.36f);
                MotifLabMeshUtil.SpawnMeshObject(Root, "WindowPane_" + i, paneMesh, glassMats[i],
                    spec.Center, rot, CreatedAssets, castShadows: false, receiveShadows: false);

                // 斜向像素体积光束（从窗面沿太阳行进方向斜穿落向地面投影区，交叉双片保证 360° 读数）
                if (rayMat != null)
                {
                    Vector3 lightTravel = Quaternion.Euler(Atmosphere.SunEuler) * Vector3.forward;
                    Mesh beamMesh = MotifLabMeshUtil.BuildQuadMesh("WindowBeam_" + i, spec.Width * 0.82f, 2.8f);
                    Vector3 beamPos = spec.Center + lightTravel * 1.15f;
                    Quaternion rayRotA = Quaternion.LookRotation(Vector3.Cross(lightTravel, Vector3.up).normalized, -lightTravel);
                    Quaternion rayRotB = Quaternion.AngleAxis(90f, lightTravel) * rayRotA;
                    MotifLabMeshUtil.SpawnMeshObject(Root, "GodRayA_" + i, beamMesh, rayMat,
                        beamPos, rayRotA, CreatedAssets, castShadows: false, receiveShadows: false);
                    MotifLabMeshUtil.SpawnMeshObject(Root, "GodRayB_" + i, beamMesh, rayMat,
                        beamPos, rayRotB, CreatedAssets, castShadows: false, receiveShadows: false);
                }
            }

            // 4. 地面彩色投影层（下台 y = 0.415 与上坛 y = 1.015，共享三面花窗的世界解析参数）
            Material projMat = MotifLabMeshUtil.LoadShaderMaterial(ProjectionShader, "Atrium_ProjMat", CreatedAssets);
            if (projMat != null)
            {
                WritePanelUniforms(projMat, 0, _panels[0]);
                WritePanelUniforms(projMat, 1, _panels[1]);
                WritePanelUniforms(projMat, 2, _panels[2]);

                Mesh lowerProj = MotifLabMeshUtil.BuildHorizontalPlaneMesh("LowerProj_Mesh", 10.0f, 8.8f);
                MotifLabMeshUtil.SpawnMeshObject(Root, "LowerProjection", lowerProj, projMat,
                    new Vector3(0f, 0.415f, 0f), Quaternion.identity, CreatedAssets,
                    castShadows: false, receiveShadows: false);

                Mesh upperProj = MotifLabMeshUtil.BuildHorizontalPlaneMesh("UpperProj_Mesh", 4.6f, 4.0f);
                MotifLabMeshUtil.SpawnMeshObject(Root, "UpperProjection", upperProj, projMat,
                    new Vector3(-1.4f, 1.015f, 1.1f), Quaternion.identity, CreatedAssets,
                    castShadows: false, receiveShadows: false);
            }

            // 5. 悬浮金铜旋转棱镜核心（神殿视觉锚点：上下对称 0.55m 尖锥八面体，法线朝外）
            var prismBuf = new MeshBuffers();
            MotifLabMath.AddPrism(prismBuf, Vector3.zero, 0f, 0.9f, 0.55f, 4, 0f, 0.05f);
            AddInvertedPyramid(prismBuf, Vector3.zero, 0f, -0.9f, 0.55f, 4, 0f, 0.05f);
            MeshRenderer prismR = MotifLabMeshUtil.SpawnMeshObject(Root, "SunPrism",
                MotifLabMeshUtil.BuildMesh("SunPrism_Mesh", prismBuf), bronzeMat,
                new Vector3(-1.4f, 2.55f, 1.1f), Quaternion.identity, CreatedAssets);
            _floatingPrism = prismR.transform;

            // 6. 标准红蓝单位站位
            MotifLabMeshUtil.SpawnCrewProxy(Root, "Atrium_CrewRed", isRedTeam: true,
                new Vector3(1.9f, 0.4f, -1.6f), 140f, CreatedAssets);
            MotifLabMeshUtil.SpawnCrewProxy(Root, "Atrium_CrewBlue", isRedTeam: false,
                new Vector3(-1.2f, 1.0f, 0.2f), -35f, CreatedAssets);
        }

        static void WritePanelUniforms(Material mat, int idx, PanelSpec spec)
        {
            Quaternion rot = Quaternion.Euler(0f, spec.YawDeg, 0f);
            Vector3 right = rot * Vector3.right;
            Vector3 up = rot * Vector3.up;
            string prefix = "_Panel" + idx;
            mat.SetVector(prefix + "Center", new Vector4(spec.Center.x, spec.Center.y, spec.Center.z, 0f));
            mat.SetVector(prefix + "Right", new Vector4(right.x, right.y, right.z, 0f));
            mat.SetVector(prefix + "Up", new Vector4(up.x, up.y, up.z, 0f));
            mat.SetVector(prefix + "Half", new Vector4((spec.Width - 0.36f) * 0.5f, (spec.Height - 0.36f) * 0.5f, 0f, 0f));
        }

        public override void Step(float simTime, float deltaTime)
        {
            if (_floatingPrism != null)
            {
                _floatingPrism.localPosition = new Vector3(-1.4f, 2.55f + Mathf.Sin(simTime * 2f) * 0.16f, 1.1f);
                _floatingPrism.localRotation = Quaternion.Euler(12f, simTime * 48f, 0f);
            }

            // 轻幅摆动主光方位 ±15°，使地面彩色琉璃光斑实时滑动
            if (Sun != null && _sweepSun)
            {
                float yaw = Atmosphere.SunEuler.y + Mathf.Sin(simTime * 1.4f + _sunYawOffset) * 15f;
                Sun.transform.rotation = Quaternion.Euler(Atmosphere.SunEuler.x, yaw, 0f);
            }
        }

        public override void TriggerAction()
        {
            _sunYawOffset += 1.2f;
            _sweepSun = true;
        }

        static void AddInvertedPyramid(
            MeshBuffers buf,
            Vector3 centerXZ,
            float topY,
            float tipY,
            float topRadius,
            int sides,
            float yawDeg,
            float tipTaper)
        {
            float rTip = Mathf.Max(0.03f, topRadius * tipTaper);
            float yaw = yawDeg * Mathf.Deg2Rad;
            var topPts = new Vector3[sides];
            var botPts = new Vector3[sides];
            for (int i = 0; i < sides; i++)
            {
                float ang = yaw + i * (Mathf.PI * 2f / sides);
                float cos = Mathf.Cos(ang);
                float sin = Mathf.Sin(ang);
                topPts[i] = new Vector3(centerXZ.x + cos * topRadius, topY, centerXZ.z + sin * topRadius);
                botPts[i] = new Vector3(centerXZ.x + cos * rTip, tipY, centerXZ.z + sin * rTip);
            }
            var topC = new Vector3(centerXZ.x, topY, centerXZ.z);
            var botC = new Vector3(centerXZ.x, tipY, centerXZ.z);
            for (int i = 0; i < sides; i++)
            {
                int next = (i + 1) % sides;
                buf.AddTriangle(topC, topPts[next], topPts[i]);
                buf.AddTriangle(botC, botPts[i], botPts[next]);
                Vector3 mid = ((topPts[i] + topPts[next]) * 0.5f) - topC;
                Vector3 outDir = (new Vector3(mid.x, 0f, mid.z).normalized + Vector3.down * 0.6f).normalized;
                buf.AddQuad(topPts[i], topPts[next], botPts[next], botPts[i], outDir);
            }
        }
    }
}
