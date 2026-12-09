using CheckersBrawl.Rendering.Pixelart;
using CheckersBrawl.SceneArt;
using UnityEngine;
using MaterialProps = CheckersBrawl.Rendering.RenderGlobals.MaterialProps;

namespace CheckersBrawl.MotifLab.Demos
{
    /// <summary>
    /// 绿色数字矩阵电路立体浮岛战场：
    /// 正对镜头垂直下落的绿色 0/1 数字雨虚空 + 五座无坡道错层浮空 PCB 主板岛（高差 0.05m ~ 2.65m，强化跳跃与投掷立体纵深）
    /// + 算法生成一致布线语法 + 红左蓝右单位对峙 + 全场及单位共享略慢流动的绿色 PostLine 描边。
    /// </summary>
    public sealed class CyberGridDemo : MotifDemoBase
    {
        const string CyberShader = "CheckersBrawl/PixelCyberspace";
        const string VoidShader = "CheckersBrawl/PixelCyberVoid";

        static readonly int CyberOutlineTintId = Shader.PropertyToID("_CyberOutlineTint");
        static readonly int SurfaceModeId = Shader.PropertyToID("_SurfaceMode");
        static readonly int PcbTexId = Shader.PropertyToID("_PcbTex");
        static readonly int BoardSizeId = Shader.PropertyToID("_BoardSize");
        static readonly int ShadeColorId = Shader.PropertyToID("_ShadeColor");
        static readonly int FrameColorId = Shader.PropertyToID("_FrameColor");
        static readonly int FrameShadowColorId = Shader.PropertyToID("_FrameShadowColor");
        static readonly int HighlightColorId = Shader.PropertyToID("_HighlightColor");
        static readonly int PadColorId = Shader.PropertyToID("_PadColor");
        static readonly int PulseSpeedId = Shader.PropertyToID("_PulseSpeed");
        static readonly int ScrollSpeedId = Shader.PropertyToID("_ScrollSpeed");

        Transform _coreGem;
        Material _pcbMat;
        Material _conduitMat;
        Material _voidMat;
        float _pulseBoost;

        public override string Id => "cyber-grid";

        public override MotifAtmosphere Atmosphere => new MotifAtmosphere
        {
            BackgroundColor = Hex("#03140A"),
            AmbientColor = Hex("#305240"),
            SunColor = Hex("#ECFFF4"),
            SunIntensity = 1.15f,
            SunEuler = new Vector3(52f, 142f, 0f),
            CastShadows = true,
            ShadowStrength = 0.72f,
            UseCloudShadow = false,
            DefaultFocus = new Vector3(0f, 1.35f, 0f),
            DefaultYaw = 0f,
            OrbitSpanXZ = 24.0f,
        };

        protected override void OnBuild()
        {
            _pulseBoost = 0f;
            Shader.SetGlobalVector(CyberOutlineTintId, new Vector4(0.18f, 1.0f, 0.52f, 1.0f));

            // 1. 正对镜头、自上而下垂直落下的绿色 0/1 数字雨虚空背景
            _voidMat = MotifLabMeshUtil.LoadShaderMaterial(VoidShader, "Cyber_GreenVoidMat", CreatedAssets);
            Mesh voidQuad = MotifLabMeshUtil.BuildQuadMesh("Cyber_GreenVoidQuad", 160f, 160f);
            CreatedAssets.Add(voidQuad);
            MotifLabMeshUtil.SpawnMeshObject(Root, "CyberDigitalVoid", voidQuad, _voidMat,
                Vector3.zero, Quaternion.identity, CreatedAssets, castShadows: false, receiveShadows: false);

            // 2. 算法化 PCB 电路板贴图（384×320 精准对应 24.0×20.0m 大场景投影，维持 16 texel/m 清晰布线密度）
            Texture2D pcbTex = MotifLabPcbGenerator.CreatePcbTexture(384, 320);
            CreatedAssets.Add(pcbTex);

            _pcbMat = MakeCyberMat("Cyber_PcbMat", 0f,
                "#0D2218", "#06110B", "#163527", "#030805", "#24FF7C", "#C8FFE2", 2.0f);
            if (_pcbMat != null)
            {
                _pcbMat.SetTexture(PcbTexId, pcbTex);
                _pcbMat.SetVector(BoardSizeId, new Vector4(MotifLabPcbGenerator.ArenaWorldWidth, MotifLabPcbGenerator.ArenaWorldDepth, 0f, 0f));
            }

            Material chassisMat = MakeCyberMat("Cyber_ChassisMat", 2f,
                "#243830", "#131F1A", "#375449", "#08100C", "#24FF7C", "#C8FFE2", 1.8f);
            _conduitMat = MakeCyberMat("Cyber_ConduitMat", 1f,
                "#0F4728", "#072414", "#1B6B3F", "#04140B", "#26FF7A", "#D0FFE6", 2.4f);
            Material ledMat = MakeToonMat("Cyber_LedCap", "#28FF7E", 2f,
                PixelartMaterialFactory.CreaseModeBrighten, PixelartMaterialFactory.OutlinePriorityDefault);
            Material siliconCoreMat = MakeMetalMat("Cyber_SiliconDie", "#182220", noOutline: false);

            // 3. 五座宽敞且以 2.0~2.3m 明显虚空鸿沟隔开的错层 PCB 浮岛（0.00m / 0.85m / 1.95m / 2.25m / 2.80m）
            // ① 中央低谷核心岛 (topY = 0.00m)：5.6×4.8m，低于东西两高台 1.95~2.80m
            BuildFloatingPcbIsland("CenterCore", new Vector3(0f, 0f, 0f), 0.00f, 5.6f, 4.8f, 1.10f, _pcbMat, chassisMat, siliconCoreMat);
            AddBlock("Center_CpuSocket", Vector3.zero, 0.22f, 1.85f, 1.65f, 0.22f, 0.05f, siliconCoreMat);
            AddBlock("Center_CpuRim", Vector3.zero, 0.34f, 1.25f, 1.10f, 0.12f, 0.03f, _conduitMat);
            var gemBuf = new MeshBuffers();
            MotifLabMath.AddChamferedSlab(gemBuf, Vector3.zero, 0.26f, 0.52f, 0.52f, 0.52f, 0.10f);
            MeshRenderer gemR = MotifLabMeshUtil.SpawnMeshObject(Root, "CPU_FloatingCore",
                MotifLabMeshUtil.BuildMesh("CPU_FloatingCore_Mesh", gemBuf), ledMat,
                new Vector3(0f, 1.02f, 0f), Quaternion.Euler(22f, 45f, 16f), CreatedAssets);
            _coreGem = gemR.transform;

            // ② 西侧高位狙击PCB岛 (topY = 2.80m)：6.2×5.8m，距中央低岛 2.0m 跃迁深渊，蓝方高点据守台
            BuildFloatingPcbIsland("WestHigh", new Vector3(-7.9f, 0f, 1.1f), 2.80f, 6.2f, 5.8f, 1.30f, _pcbMat, chassisMat, siliconCoreMat);
            AddBlock("TeamPad_Blue", new Vector3(-7.3f, 0f, 0.5f), 2.88f, 1.65f, 1.65f, 0.08f, 0.03f, chassisMat);
            BuildStackedHeatsink(new Vector3(-9.2f, 0f, 2.5f), 2.80f, chassisMat, siliconCoreMat, _conduitMat, ledMat);
            MotifLabMeshUtil.SpawnCrewProxy(Root, "Cyber_CrewBlue", isRedTeam: false,
                new Vector3(-7.3f, 2.88f, 0.5f), 90f, CreatedAssets);

            // ③ 东侧中高位反攻PCB岛 (topY = 1.95m)：6.4×5.8m，距中央低岛 1.9m 鸿沟，红方据点
            BuildFloatingPcbIsland("EastMid", new Vector3(7.9f, 0f, -1.0f), 1.95f, 6.4f, 5.8f, 1.20f, _pcbMat, chassisMat, siliconCoreMat);
            AddBlock("TeamPad_Red", new Vector3(7.3f, 0f, -0.4f), 2.03f, 1.65f, 1.65f, 0.08f, 0.03f, chassisMat);
            BuildSquareCapacitorBank(new Vector3(9.3f, 0f, -2.4f), 1.95f, chassisMat, siliconCoreMat, ledMat);
            MotifLabMeshUtil.SpawnCrewProxy(Root, "Cyber_CrewRed", isRedTeam: true,
                new Vector3(7.3f, 2.03f, -0.4f), -90f, CreatedAssets);

            // ④ 北侧次高机柜掩体岛 (topY = 2.25m)：6.2×4.4m，距中央岛 2.3m 清晰悬空侧翼
            BuildFloatingPcbIsland("NorthRelay", new Vector3(0.2f, 0f, 6.9f), 2.25f, 6.2f, 4.4f, 1.15f, _pcbMat, chassisMat, siliconCoreMat);
            BuildBladePair("NorthRack", new Vector3(0.2f, 0f, 7.7f), 2.25f, chassisMat, _conduitMat, ledMat);

            // ⑤ 南侧低位潜行芯片岛 (topY = 0.85m)：6.2×4.4m，距中央岛 2.1m 清晰侧翼落脚台
            BuildFloatingPcbIsland("SouthLow", new Vector3(0.4f, 0f, -6.7f), 0.85f, 6.2f, 4.4f, 1.00f, _pcbMat, chassisMat, siliconCoreMat);
            BuildLowChipModule("SouthChip", new Vector3(0.4f, 0f, -7.5f), 0.85f, chassisMat, siliconCoreMat, _conduitMat, ledMat);
        }

        void BuildFloatingPcbIsland(
            string name,
            Vector3 xz,
            float topY,
            float sizeX,
            float sizeZ,
            float chassisDepth,
            Material pcbMat,
            Material chassisMat,
            Material keelMat)
        {
            float deckThick = 0.42f;
            float chassisTopY = topY - deckThick;
            float chassisThick = Mathf.Max(0.30f, chassisDepth - deckThick);
            float keelTopY = chassisTopY - chassisThick;

            AddChamferPlatform(name + "_Keel", xz, keelTopY, sizeX * 0.72f, sizeZ * 0.70f, 0.42f, 0.20f, keelMat);
            AddChamferPlatform(name + "_Chassis", xz, chassisTopY, sizeX + 0.45f, sizeZ + 0.45f, chassisThick, 0.24f, chassisMat);
            AddChamferPlatform(name + "_PcbTop", xz, topY, sizeX, sizeZ, deckThick, 0.18f, pcbMat);
        }

        void AddBlock(string name, Vector3 xz, float topY, float sizeX, float sizeZ, float height, float bevel, Material mat)
        {
            var buf = new MeshBuffers();
            MotifLabMath.AddChamferedSlab(buf, xz, topY, sizeX, sizeZ, height, bevel);
            MotifLabMeshUtil.SpawnMeshObject(Root, name, MotifLabMeshUtil.BuildMesh(name + "_Mesh", buf), mat,
                Vector3.zero, Quaternion.identity, CreatedAssets);
        }

        void BuildStackedHeatsink(Vector3 xz, float baseTopY, Material armorMat, Material coreMat, Material conduitMat, Material ledMat)
        {
            AddBlock("Heatsink_Socket", xz, baseTopY + 0.16f, 1.55f, 1.35f, 0.16f, 0.04f, coreMat);
            float y = baseTopY + 0.16f;
            for (int f = 0; f < 3; f++)
            {
                AddBlock("Heatsink_Fin_" + f, xz, y + 0.12f, 1.40f - f * 0.10f, 1.22f - f * 0.08f, 0.12f, 0.03f, armorMat);
                y += 0.12f;
                if (f < 2)
                {
                    AddBlock("Heatsink_Neck_" + f, xz, y + 0.12f, 0.88f, 0.74f, 0.12f, 0.02f, coreMat);
                    y += 0.12f;
                }
            }
            AddBlock("Heatsink_Cap", xz, y + 0.16f, 0.68f, 0.58f, 0.16f, 0.03f, conduitMat);
            AddBlock("Heatsink_Led", xz, y + 0.24f, 0.36f, 0.30f, 0.08f, 0.02f, ledMat);
        }

        void BuildSquareCapacitorBank(Vector3 xz, float baseTopY, Material armorMat, Material coreMat, Material ledMat)
        {
            AddBlock("CapBank_Base", xz, baseTopY + 0.14f, 1.65f, 1.35f, 0.14f, 0.04f, coreMat);
            float plinthTop = baseTopY + 0.14f;
            Vector2[] offsets =
            {
                new Vector2(-0.42f, -0.32f),
                new Vector2( 0.42f, -0.32f),
                new Vector2(-0.42f,  0.32f),
                new Vector2( 0.42f,  0.32f),
            };
            var bodyBuf = new MeshBuffers();
            var capBuf = new MeshBuffers();
            for (int i = 0; i < offsets.Length; i++)
            {
                Vector3 p = new Vector3(xz.x + offsets[i].x, 0f, xz.z + offsets[i].y);
                float h = (i % 2 == 0) ? 0.68f : 0.50f;
                MotifLabMath.AddChamferedSlab(bodyBuf, p, plinthTop + h, 0.42f, 0.42f, h, 0.04f);
                MotifLabMath.AddChamferedSlab(capBuf, p, plinthTop + h + 0.10f, 0.28f, 0.28f, 0.10f, 0.02f);
            }
            MotifLabMeshUtil.SpawnMeshObject(Root, "CapBank_Bodies",
                MotifLabMeshUtil.BuildMesh("CapBank_Bodies_Mesh", bodyBuf), armorMat,
                Vector3.zero, Quaternion.identity, CreatedAssets);
            MotifLabMeshUtil.SpawnMeshObject(Root, "CapBank_Caps",
                MotifLabMeshUtil.BuildMesh("CapBank_Caps_Mesh", capBuf), ledMat,
                Vector3.zero, Quaternion.identity, CreatedAssets);
        }

        void BuildLowChipModule(string prefix, Vector3 xz, float baseTopY, Material armorMat, Material coreMat, Material conduitMat, Material ledMat)
        {
            AddBlock(prefix + "_Base", xz, baseTopY + 0.14f, 1.75f, 1.25f, 0.14f, 0.04f, armorMat);
            AddBlock(prefix + "_Die", xz, baseTopY + 0.34f, 1.15f, 0.80f, 0.20f, 0.04f, coreMat);
            AddBlock(prefix + "_Strip", xz, baseTopY + 0.42f, 0.62f, 0.42f, 0.08f, 0.02f, conduitMat);
            AddBlock(prefix + "_Node", xz, baseTopY + 0.48f, 0.30f, 0.22f, 0.06f, 0.02f, ledMat);
        }

        void BuildBladePair(string prefix, Vector3 xz, float baseTopY, Material armorMat, Material conduitMat, Material ledMat)
        {
            AddBlock(prefix + "_Plinth", xz, baseTopY + 0.14f, 1.85f, 1.35f, 0.14f, 0.04f, armorMat);
            float t = baseTopY + 0.14f;
            float[] dx = { -0.46f, 0.46f };
            for (int i = 0; i < dx.Length; i++)
            {
                Vector3 p = new Vector3(xz.x + dx[i], 0f, xz.z);
                AddBlock(prefix + "_Low_" + i, p, t + 0.42f, 0.56f, 0.96f, 0.42f, 0.04f, armorMat);
                AddBlock(prefix + "_Mid_" + i, p, t + 0.56f, 0.48f, 0.88f, 0.14f, 0.03f, conduitMat);
                AddBlock(prefix + "_Top_" + i, p, t + 0.92f, 0.56f, 0.96f, 0.36f, 0.04f, armorMat);
                AddBlock(prefix + "_Led_" + i, p, t + 1.00f, 0.30f, 0.66f, 0.08f, 0.02f, ledMat);
            }
        }

        Material MakeCyberMat(
            string name,
            float mode,
            string baseHex,
            string shadeHex,
            string frameHex,
            string frameShadowHex,
            string highlightHex,
            string padHex,
            float pulseSpeed)
        {
            Material mat = MotifLabMeshUtil.LoadShaderMaterial(CyberShader, name, CreatedAssets);
            if (mat != null)
            {
                mat.SetFloat(SurfaceModeId, mode);
                mat.SetColor(MaterialProps.BaseColor, Hex(baseHex));
                mat.SetColor(ShadeColorId, Hex(shadeHex));
                mat.SetColor(FrameColorId, Hex(frameHex));
                mat.SetColor(FrameShadowColorId, Hex(frameShadowHex));
                mat.SetColor(HighlightColorId, Hex(highlightHex));
                mat.SetColor(PadColorId, Hex(padHex));
                mat.SetFloat(PulseSpeedId, pulseSpeed);
                mat.SetFloat(MaterialProps.OutlinePriority, PixelartMaterialFactory.OutlinePriorityDefault);
                mat.SetFloat(MaterialProps.CreaseMode, PixelartMaterialFactory.CreaseModeDarken);
            }
            return mat;
        }

        public override void Step(float simTime, float deltaTime)
        {
            _pulseBoost = Mathf.Max(0f, _pulseBoost - deltaTime * 1.4f);

            Shader.SetGlobalVector(CyberOutlineTintId, new Vector4(0.18f, 1.0f, 0.52f, 1.0f));

            if (_conduitMat != null)
                _conduitMat.SetFloat(PulseSpeedId, 2.4f + _pulseBoost * 2.5f);
            if (_pcbMat != null)
                _pcbMat.SetFloat(PulseSpeedId, 2.0f + _pulseBoost * 2.2f);
            if (_voidMat != null)
                _voidMat.SetFloat(ScrollSpeedId, 1.35f + _pulseBoost * 1.4f);

            if (_coreGem != null)
            {
                _coreGem.localPosition = new Vector3(0f, 0.98f + Mathf.Sin(simTime * 2.4f) * 0.12f, 0f);
                _coreGem.localRotation = Quaternion.Euler(22f, simTime * 60f, 16f);
            }
        }

        public override void TriggerAction()
        {
            _pulseBoost = 1.0f;
        }

        public override void ResetState()
        {
            _pulseBoost = 0f;
        }

        public override void Cleanup()
        {
            Shader.SetGlobalVector(CyberOutlineTintId, Vector4.zero);
            base.Cleanup();
        }
    }
}
