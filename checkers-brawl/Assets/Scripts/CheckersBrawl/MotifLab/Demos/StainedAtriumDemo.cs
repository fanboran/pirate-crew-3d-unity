using CheckersBrawl.Rendering.Pixelart;
using CheckersBrawl.SceneArt;
using UnityEngine;
using MaterialProps = CheckersBrawl.Rendering.RenderGlobals.MaterialProps;

namespace CheckersBrawl.MotifLab.Demos
{
    /// <summary>
    /// 琉璃太阳神殿：
    /// 古典神殿阶梯石基（逐级收分基座 + 白玉石板方砖地面 + 严谨对位踏步石阶，无玄武岩六棱柱、零穿模）
    /// + 独立方石壁柱与窗台石座承托的三面彩色琉璃花窗 + 实时解析彩色投影与像素体积光束。
    /// </summary>
    public sealed class StainedAtriumDemo : MotifDemoBase
    {
        const string StainedGlassShader = "CheckersBrawl/PixelStainedGlass";
        const string ProjectionShader = "CheckersBrawl/PixelStainedProjection";
        const string GodRayShader = "CheckersBrawl/PixelGodRay";

        static readonly int PatternPhaseId = Shader.PropertyToID("_PatternPhase");

        float _sunYawOffset;
        bool _sweepSun = true;

        // 三面独立花窗严格落在上坛 (-1.35, 1.35) 宽敞方砖面内，两两壁柱中心距 >= 0.61m（大于壁柱半径之和），零穿模
        readonly PanelSpec[] _panels =
        {
            new PanelSpec(new Vector3(-3.45f, 2.75f,  0.30f),  95f, 1.95f, 2.70f),
            new PanelSpec(new Vector3(-2.05f, 2.75f,  2.65f), 138f, 1.95f, 2.70f),
            new PanelSpec(new Vector3( 0.15f, 2.75f,  2.85f), 175f, 1.95f, 2.70f),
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
            BackgroundColor = Hex("#7CB0CF"),
            AmbientColor = Hex("#4B596D"),
            SunColor = Hex("#FFF8EB"),
            SunIntensity = 1.15f,
            SunEuler = new Vector3(50f, 138f, 0f),
            CastShadows = true,
            ShadowStrength = 0.72f,
            UseCloudShadow = false,
            DefaultFocus = new Vector3(-0.35f, 1.35f, 0.25f),
            DefaultYaw = 0f,
            OrbitSpanXZ = 14.5f,
        };

        protected override void OnBuild()
        {
            _sunYawOffset = 0f;

            Material ivoryStoneMat = MakeToonMat("Atrium_IvoryStone", "#F2EDE2", 4f,
                PixelartMaterialFactory.CreaseModeDarken, PixelartMaterialFactory.OutlinePriorityGround);
            Material mortarStoneMat = MakeToonMat("Atrium_MortarStone", "#C9BEAA", 4f,
                PixelartMaterialFactory.CreaseModeDarken, PixelartMaterialFactory.OutlinePriorityGround);
            Material darkRuinStoneMat = MakeToonMat("Atrium_DarkRock", "#8C8170", 4f,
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

            // 1. 古典神殿柱基式层叠台阶（Tier0 基岩 0.00 -> Tier1 灰浆垫 0.36 -> 方砖 0.48 -> 上坛灰浆 0.96 -> 上坛方砖 1.06）
            AddChamferPlatform("Atrium_StylobateTier0", Vector3.zero, 0.00f, 11.4f, 10.2f, 0.60f, 0.18f, darkRuinStoneMat);
            AddChamferPlatform("Atrium_StylobateTier1", Vector3.zero, 0.36f, 10.2f, 9.0f, 0.36f, 0.16f, mortarStoneMat);

            // 4×4 下坛石灰岩方砖（严格收在 Tier1 ±4.94×±4.34 内，露出外围石基台阶与拼缝）
            BuildFlagstoneGrid("Atrium_LowerFlagstones", Vector3.zero, 0.48f, 4, 4, 2.24f, 1.94f, 0.12f, ivoryStoneMat);

            // 上坛圣所基座（中心 (-1.35, 1.35)，严格落在下坛顶面 y=0.48 之上）
            Vector3 upperCenter = new Vector3(-1.35f, 0f, 1.35f);
            AddChamferPlatform("Atrium_UpperMortarBed", upperCenter, 0.96f, 6.6f, 5.6f, 0.48f, 0.16f, darkRuinStoneMat);
            BuildFlagstoneGrid("Atrium_UpperFlagstones", upperCenter, 1.06f, 3, 2, 1.92f, 2.36f, 0.10f, ivoryStoneMat);

            // 前缘三级接驳石阶（严密靠齐上坛 +X 边与 -Z 边，零插穿、落脚于 y=0.48 下坛砖面）
            BuildClassicalTempleStairs(ivoryStoneMat, mortarStoneMat);

            // 2. 三面独立方石壁柱与雕刻窗槛，严密承托铜框与玻璃（彼此及与上坛边界均零穿模）
            Material rayMat = MotifLabMeshUtil.LoadShaderMaterial(GodRayShader, "Atrium_GodRayMat", CreatedAssets);
            if (rayMat != null)
            {
                rayMat.SetColor(MaterialProps.BaseColor, Hex("#FFEFA8"));
                rayMat.SetFloat("_Opacity", 0.22f);
            }

            for (int i = 0; i < _panels.Length; i++)
            {
                PanelSpec spec = _panels[i];
                Quaternion rot = Quaternion.Euler(0f, spec.YawDeg, 0f);
                Vector3 right = rot * Vector3.right;
                float halfW = spec.Width * 0.5f;

                // 窗台石槛：botY = 1.06 (上坛砖面) -> topY = 1.40，宽度严格等于铜框净跨 spec.Width
                var sillBuf = new MeshBuffers();
                MotifLabMath.AddChamferedSlab(sillBuf, Vector3.zero, 0.34f, spec.Width, 0.44f, 0.34f, 0.04f);
                MotifLabMeshUtil.SpawnMeshObject(Root, "WindowSill_" + i,
                    MotifLabMeshUtil.BuildMesh("WindowSill_Mesh_" + i, sillBuf), mortarStoneMat,
                    new Vector3(spec.Center.x, 1.06f, spec.Center.z), rot, CreatedAssets);

                // 左右两座古典方石壁柱：落在窗框外侧 ±(halfW + 0.18f)，从 y=1.06 升至 y=4.10，顶石额 y=4.10..4.34 严密压顶
                var pierBuf = new MeshBuffers();
                MotifLabMath.AddChamferedSlab(pierBuf, new Vector3(-(halfW + 0.18f), 0f, 0f), 3.04f, 0.36f, 0.46f, 3.04f, 0.04f);
                MotifLabMath.AddChamferedSlab(pierBuf, new Vector3( (halfW + 0.18f), 0f, 0f), 3.04f, 0.36f, 0.46f, 3.04f, 0.04f);
                MotifLabMath.AddChamferedSlab(pierBuf, new Vector3(0f, 0f, 0f), 3.28f, spec.Width + 0.80f, 0.50f, 0.24f, 0.05f);
                MotifLabMeshUtil.SpawnMeshObject(Root, "WindowStonePier_" + i,
                    MotifLabMeshUtil.BuildMesh("WindowStonePier_Mesh_" + i, pierBuf), mortarStoneMat,
                    new Vector3(spec.Center.x, 1.06f, spec.Center.z), rot, CreatedAssets);

                // 铜框严密嵌套在窗槛 topY=1.40 与顶部石额底面 y=4.10 之间（高 2.70m，中心 y=2.75m）
                var frameBuf = new MeshBuffers();
                MotifLabMath.AddHollowFrame(frameBuf, spec.Center, spec.Width, spec.Height, 0.20f, 0.26f, spec.YawDeg);
                MotifLabMeshUtil.SpawnMeshObject(Root, "WindowFrame_" + i,
                    MotifLabMeshUtil.BuildMesh("WindowFrame_Mesh_" + i, frameBuf), bronzeMat,
                    Vector3.zero, Quaternion.identity, CreatedAssets);

                Mesh paneMesh = MotifLabMeshUtil.BuildQuadMesh("WindowPane_Mesh_" + i,
                    spec.Width - 0.34f, spec.Height - 0.34f);
                CreatedAssets.Add(paneMesh);
                MotifLabMeshUtil.SpawnMeshObject(Root, "WindowPane_" + i, paneMesh, glassMats[i],
                    spec.Center, rot, CreatedAssets, castShadows: false, receiveShadows: false);

                if (rayMat != null)
                {
                    Vector3 lightTravel = Quaternion.Euler(Atmosphere.SunEuler) * Vector3.forward;
                    Mesh beamMesh = MotifLabMeshUtil.BuildQuadMesh("WindowBeam_" + i, spec.Width * 0.78f, 2.55f);
                    CreatedAssets.Add(beamMesh);
                    Vector3 beamPos = spec.Center + lightTravel * 1.15f;
                    Quaternion rayRotA = Quaternion.LookRotation(Vector3.Cross(lightTravel, Vector3.up).normalized, -lightTravel);
                    Quaternion rayRotB = Quaternion.AngleAxis(90f, lightTravel) * rayRotA;
                    MotifLabMeshUtil.SpawnMeshObject(Root, "GodRayA_" + i, beamMesh, rayMat,
                        beamPos, rayRotA, CreatedAssets, castShadows: false, receiveShadows: false);
                    MotifLabMeshUtil.SpawnMeshObject(Root, "GodRayB_" + i, beamMesh, rayMat,
                        beamPos, rayRotB, CreatedAssets, castShadows: false, receiveShadows: false);
                }
            }

            // 3. 地面彩色投影层（紧贴上下层白玉方石砖顶面）
            Material projMat = MotifLabMeshUtil.LoadShaderMaterial(ProjectionShader, "Atrium_ProjMat", CreatedAssets);
            if (projMat != null)
            {
                WritePanelUniforms(projMat, 0, _panels[0]);
                WritePanelUniforms(projMat, 1, _panels[1]);
                WritePanelUniforms(projMat, 2, _panels[2]);

                Mesh lowerProj = MotifLabMeshUtil.BuildHorizontalPlaneMesh("LowerProj_Mesh", 9.3f, 8.1f);
                CreatedAssets.Add(lowerProj);
                MotifLabMeshUtil.SpawnMeshObject(Root, "LowerProjection", lowerProj, projMat,
                    new Vector3(0f, 0.495f, 0f), Quaternion.identity, CreatedAssets,
                    castShadows: false, receiveShadows: false);

                Mesh upperProj = MotifLabMeshUtil.BuildHorizontalPlaneMesh("UpperProj_Mesh", 5.9f, 4.9f);
                CreatedAssets.Add(upperProj);
                MotifLabMeshUtil.SpawnMeshObject(Root, "UpperProjection", upperProj, projMat,
                    new Vector3(-1.35f, 1.075f, 1.35f), Quaternion.identity, CreatedAssets,
                    castShadows: false, receiveShadows: false);
            }
        }

        void BuildFlagstoneGrid(
            string name,
            Vector3 center,
            float topY,
            int cols,
            int rows,
            float tileW,
            float tileD,
            float thickness,
            Material mat)
        {
            var buf = new MeshBuffers();
            const float gap = 0.14f;
            float spanX = cols * tileW + (cols - 1) * gap;
            float spanZ = rows * tileD + (rows - 1) * gap;
            float startX = center.x - spanX * 0.5f + tileW * 0.5f;
            float startZ = center.z - spanZ * 0.5f + tileD * 0.5f;

            for (int ix = 0; ix < cols; ix++)
            {
                for (int iz = 0; iz < rows; iz++)
                {
                    Vector3 pos = new Vector3(startX + ix * (tileW + gap), 0f, startZ + iz * (tileD + gap));
                    MotifLabMath.AddChamferedSlab(buf, pos, topY, tileW, tileD, thickness, 0.03f);
                }
            }

            MotifLabMeshUtil.SpawnMeshObject(Root, name,
                MotifLabMeshUtil.BuildMesh(name + "_Mesh", buf), mat,
                Vector3.zero, Quaternion.identity, CreatedAssets);
        }

        void BuildClassicalTempleStairs(Material ivoryMat, Material mortarMat)
        {
            // 上坛边界在 x = +1.95f（宽 6.6f，中心 -1.35f）与 z = -1.45f（深 5.6f，中心 +1.35f）
            // 两段石阶均严密从上坛外沿开始向外延展，绝不叠进上坛或彼此相撞
            var stepTopBuf = new MeshBuffers();
            // 东向（+X 侧）石阶：x ∈ [1.97 .. 2.57]（上阶 y=0.86）、[2.59 .. 3.19]（下阶 y=0.67）
            MotifLabMath.AddChamferedSlab(stepTopBuf, new Vector3(2.27f, 0f, 0.85f), 0.86f, 0.60f, 2.30f, 0.38f, 0.03f);
            MotifLabMath.AddChamferedSlab(stepTopBuf, new Vector3(2.89f, 0f, 0.85f), 0.67f, 0.60f, 2.50f, 0.19f, 0.03f);

            // 南向（-Z 侧）石阶：z ∈ [-1.47 .. -2.07]（上阶 y=0.86）、[-2.09 .. -2.69]（下阶 y=0.67）
            MotifLabMath.AddChamferedSlab(stepTopBuf, new Vector3(-1.35f, 0f, -1.77f), 0.86f, 2.50f, 0.60f, 0.38f, 0.03f);
            MotifLabMath.AddChamferedSlab(stepTopBuf, new Vector3(-1.35f, 0f, -2.39f), 0.67f, 2.70f, 0.60f, 0.19f, 0.03f);

            MotifLabMeshUtil.SpawnMeshObject(Root, "Atrium_Stairs",
                MotifLabMeshUtil.BuildMesh("Atrium_Stairs_Mesh", stepTopBuf), mortarMat,
                Vector3.zero, Quaternion.identity, CreatedAssets);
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
            mat.SetVector(prefix + "Half", new Vector4((spec.Width - 0.34f) * 0.5f, (spec.Height - 0.34f) * 0.5f, 0f, 0f));
        }

        public override void Step(float simTime, float deltaTime)
        {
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
    }
}
