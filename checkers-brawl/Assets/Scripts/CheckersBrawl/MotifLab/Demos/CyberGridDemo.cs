using System.Collections.Generic;
using CheckersBrawl.Rendering.Pixelart;
using CheckersBrawl.SceneArt;
using UnityEngine;
using MaterialProps = CheckersBrawl.Rendering.RenderGlobals.MaterialProps;

namespace CheckersBrawl.MotifLab.Demos
{
    /// <summary>
    /// 绿色数字矩阵网络空间：
    /// 正对镜头滚动的绿色 0/1 数字雨虚空 + 单体多层正交电路主板要塞（暗碳焊盘基板、四象限独立甲板、
    /// 无穿模叠层散热鳍片塔、方正电容阵列与双机柜塔 + 十字发光总线与脉冲数据块）。
    /// </summary>
    public sealed class CyberGridDemo : MotifDemoBase
    {
        const string CyberShader = "CheckersBrawl/PixelCyberspace";
        const string VoidShader = "CheckersBrawl/PixelCyberVoid";

        static readonly int SurfaceModeId = Shader.PropertyToID("_SurfaceMode");
        static readonly int ShadeColorId = Shader.PropertyToID("_ShadeColor");
        static readonly int FrameColorId = Shader.PropertyToID("_FrameColor");
        static readonly int FrameShadowColorId = Shader.PropertyToID("_FrameShadowColor");
        static readonly int HighlightColorId = Shader.PropertyToID("_HighlightColor");
        static readonly int PadColorId = Shader.PropertyToID("_PadColor");
        static readonly int TileScaleId = Shader.PropertyToID("_TileScale");
        static readonly int PulseSpeedId = Shader.PropertyToID("_PulseSpeed");
        static readonly int ScrollSpeedId = Shader.PropertyToID("_ScrollSpeed");

        struct DataPacket
        {
            public Transform Transform;
            public int AxisSign;
            public bool AlongX;
            public float PhaseOffset;
        }

        readonly List<DataPacket> _packets = new List<DataPacket>(8);
        Transform _coreGem;
        Material _conduitMat;
        Material _pcbMat;
        Material _voidMat;
        float _pulseBoost;

        public override string Id => "cyber-grid";

        public override MotifAtmosphere Atmosphere => new MotifAtmosphere
        {
            BackgroundColor = Hex("#03140A"),
            AmbientColor = Hex("#2B503B"),
            SunColor = Hex("#EAFFF2"),
            SunIntensity = 1.15f,
            SunEuler = new Vector3(52f, 142f, 0f),
            CastShadows = true,
            ShadowStrength = 0.72f,
            UseCloudShadow = false,
            DefaultFocus = new Vector3(0f, 1.0f, 0f),
            DefaultYaw = 0f,
            OrbitSpanXZ = 15.5f,
        };

        protected override void OnBuild()
        {
            _packets.Clear();
            _pulseBoost = 0f;

            // 1. 正对镜头、全视角恒定对齐的绿色 0/1 流动数字虚空背景
            _voidMat = MotifLabMeshUtil.LoadShaderMaterial(VoidShader, "Cyber_GreenVoidMat", CreatedAssets);
            Mesh voidQuad = MotifLabMeshUtil.BuildQuadMesh("Cyber_GreenVoidQuad", 140f, 140f);
            CreatedAssets.Add(voidQuad);
            MotifLabMeshUtil.SpawnMeshObject(Root, "CyberDigitalVoid", voidQuad, _voidMat,
                Vector3.zero, Quaternion.identity, CreatedAssets, castShadows: false, receiveShadows: false);

            // 2. 材质族：暗碳电路板、冷灰钛散热甲板、发光翡翠总线、芯片封装硅核与状态灯冠
            _pcbMat = MakeCyberMat("Cyber_PcbMat", 0f,
                "#142B20", "#0A1711", "#224435", "#040A07", "#1DF26E", "#8EFFB8", 0.95f, 2.2f);
            Material armorMat = MakeCyberMat("Cyber_ArmorMat", 2f,
                "#2D423A", "#17231E", "#446257", "#0B1310", "#1FE86A", "#92FFBA", 1.1f, 1.8f);
            _conduitMat = MakeCyberMat("Cyber_ConduitMat", 1f,
                "#114D2C", "#082917", "#1E7847", "#05190E", "#26FF7A", "#C4FFE0", 1.0f, 2.8f);
            Material ledMat = MakeToonMat("Cyber_LedCap", "#28FF7E", 2f,
                PixelartMaterialFactory.CreaseModeBrighten, PixelartMaterialFactory.OutlinePriorityDefault);
            Material siliconCoreMat = MakeMetalMat("Cyber_SiliconDie", "#1A2422", noOutline: false);

            // 3. 单体正交多层电路主板浮岛（零斜桥、零玄武岩六棱柱、层层严丝合缝贴合无穿模）
            AddChamferPlatform("Cyber_SubChassis", Vector3.zero, -0.05f, 11.2f, 9.6f, 1.15f, 0.36f, armorMat);
            AddChamferPlatform("Cyber_MainPcbDeck", Vector3.zero, 0.50f, 10.0f, 8.4f, 0.55f, 0.24f, _pcbMat);

            // 中央核心总线汇流座（botY = 0.50 == MainPcbDeck 顶面）+ 悬浮旋转绿色数据棱核（留足净空）
            AddBlock("Cyber_CenterHub", Vector3.zero, 0.58f, 1.40f, 1.40f, 0.08f, 0.03f, armorMat);
            AddBlock("Cyber_HubRing", Vector3.zero, 0.72f, 0.86f, 0.86f, 0.14f, 0.04f, _conduitMat);
            var gemBuf = new MeshBuffers();
            MotifLabMath.AddChamferedSlab(gemBuf, Vector3.zero, 0.28f, 0.56f, 0.56f, 0.56f, 0.12f);
            MeshRenderer gemR = MotifLabMeshUtil.SpawnMeshObject(Root, "Cyber_CenterCoreGem",
                MotifLabMeshUtil.BuildMesh("Cyber_CenterCoreGem_Mesh", gemBuf), ledMat,
                new Vector3(0f, 1.45f, 0f), Quaternion.Euler(20f, 45f, 15f), CreatedAssets);
            _coreGem = gemR.transform;

            // 四向正交独立发光数据总线臂（起点 |coord|=0.72 至 4.18，与中心汇流座及四角甲板均留净空，零重叠）
            AddBlock("Cyber_BusPosX", new Vector3( 2.45f, 0f, 0f), 0.54f, 3.44f, 0.68f, 0.04f, 0.02f, _conduitMat);
            AddBlock("Cyber_BusNegX", new Vector3(-2.45f, 0f, 0f), 0.54f, 3.44f, 0.68f, 0.04f, 0.02f, _conduitMat);
            AddBlock("Cyber_BusPosZ", new Vector3(0f, 0f,  2.15f), 0.54f, 0.68f, 2.84f, 0.04f, 0.02f, _conduitMat);
            AddBlock("Cyber_BusNegZ", new Vector3(0f, 0f, -2.15f), 0.54f, 0.68f, 2.84f, 0.04f, 0.02f, _conduitMat);

            // 4 个抬升象限甲板区（botY = 0.50 -> topY = 0.64，四周紧留主板电路走线沟槽）
            Vector2[] quadCenters =
            {
                new Vector2(-2.45f,  2.00f), // 后左：散热鳍片核心塔
                new Vector2( 2.45f,  2.00f), // 后右：方正电容阵列
                new Vector2( 2.45f, -2.00f), // 前右：双路刀片机柜塔
                new Vector2(-2.45f, -2.00f), // 前左：芯片缓冲与接口甲板
            };
            for (int i = 0; i < quadCenters.Length; i++)
            {
                AddBlock("Cyber_QuadrantDeck_" + i, new Vector3(quadCenters[i].x, 0f, quadCenters[i].y),
                    0.64f, 3.30f, 2.50f, 0.14f, 0.04f, armorMat);
            }

            // 4. 后左象限：无穿模交错堆叠 CPU 散热鳍片塔（y 从 0.64 逐层往上叠接）
            BuildStackedHeatsink(new Vector3(-2.45f, 0f, 2.00f), 0.64f, armorMat, siliconCoreMat, _conduitMat, ledMat);

            // 5. 后右象限：方正电容柱阵列（2×2 方形铝壳电容塔，严密落在底座上）
            BuildSquareCapacitorBank(new Vector3(2.45f, 0f, 2.00f), 0.64f, armorMat, siliconCoreMat, ledMat);

            // 6. 前右象限：双路刀片机柜（两座独立立柜留出中间风道，顶端发光灯条）
            BuildBladeServerRack(new Vector3(1.90f, 0f, -2.00f), 0.64f, armorMat, _conduitMat, ledMat);
            BuildBladeServerRack(new Vector3(3.00f, 0f, -2.00f), 0.64f, armorMat, _conduitMat, ledMat);

            // 7. 前左象限：处理器插槽阵列（低矮双芯片台，与前景视觉重心错落平衡）
            BuildChipSocketPad(new Vector3(-2.45f, 0f, -2.00f), 0.64f, siliconCoreMat, _conduitMat, ledMat);

            // 8. 沿四条正交数据总线往返传输的翡翠数据块（严格在总线顶面 y = 0.54 上方滑动）
            var packetBuf = new MeshBuffers();
            MotifLabMath.AddChamferedSlab(packetBuf, Vector3.zero, 0.24f, 0.30f, 0.30f, 0.24f, 0.05f);
            Mesh packetMesh = MotifLabMeshUtil.BuildMesh("CyberPacket_Mesh", packetBuf);
            CreatedAssets.Add(packetMesh);

            (bool alongX, int sign, float phase)[] routes =
            {
                (true,   1, 0.00f),
                (true,  -1, 0.50f),
                (false,  1, 0.25f),
                (false, -1, 0.75f),
            };
            for (int i = 0; i < routes.Length; i++)
            {
                MeshRenderer r = MotifLabMeshUtil.SpawnMeshObject(Root, "CyberDataPacket_" + i, packetMesh, ledMat,
                    Vector3.zero, Quaternion.identity, CreatedAssets);
                _packets.Add(new DataPacket
                {
                    Transform = r.transform,
                    AlongX = routes[i].alongX,
                    AxisSign = routes[i].sign,
                    PhaseOffset = routes[i].phase,
                });
            }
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
            // 逐层严密堆叠，每层 botY == 下层 topY，绝无穿插叠面
            AddBlock("Heatsink_Socket", xz, baseTopY + 0.24f, 2.30f, 1.90f, 0.24f, 0.06f, coreMat);
            float y = baseTopY + 0.24f;
            for (int f = 0; f < 4; f++)
            {
                float finW = 2.05f - f * 0.12f;
                float finD = 1.70f - f * 0.10f;
                AddBlock("Heatsink_Fin_" + f, xz, y + 0.14f, finW, finD, 0.14f, 0.04f, armorMat);
                y += 0.14f;
                if (f < 3)
                {
                    AddBlock("Heatsink_Neck_" + f, xz, y + 0.16f, 1.25f, 1.05f, 0.16f, 0.03f, coreMat);
                    y += 0.16f;
                }
            }
            AddBlock("Heatsink_ConduitCap", xz, y + 0.22f, 1.05f, 0.88f, 0.22f, 0.05f, conduitMat);
            AddBlock("Heatsink_LedTop", xz, y + 0.34f, 0.56f, 0.48f, 0.12f, 0.03f, ledMat);
        }

        void BuildSquareCapacitorBank(Vector3 xz, float baseTopY, Material armorMat, Material coreMat, Material ledMat)
        {
            AddBlock("CapBank_Base", xz, baseTopY + 0.16f, 2.30f, 1.80f, 0.16f, 0.05f, coreMat);
            float plinthTop = baseTopY + 0.16f;
            Vector2[] offsets =
            {
                new Vector2(-0.58f, -0.44f),
                new Vector2( 0.58f, -0.44f),
                new Vector2(-0.58f,  0.44f),
                new Vector2( 0.58f,  0.44f),
            };
            var bodyBuf = new MeshBuffers();
            var capBuf = new MeshBuffers();
            for (int i = 0; i < offsets.Length; i++)
            {
                Vector3 p = new Vector3(xz.x + offsets[i].x, 0f, xz.z + offsets[i].y);
                float h = (i % 2 == 0) ? 0.92f : 0.72f;
                MotifLabMath.AddChamferedSlab(bodyBuf, p, plinthTop + h, 0.54f, 0.54f, h, 0.06f);
                MotifLabMath.AddChamferedSlab(capBuf, p, plinthTop + h + 0.12f, 0.38f, 0.38f, 0.12f, 0.03f);
            }
            MotifLabMeshUtil.SpawnMeshObject(Root, "CapBank_Bodies",
                MotifLabMeshUtil.BuildMesh("CapBank_Bodies_Mesh", bodyBuf), armorMat,
                Vector3.zero, Quaternion.identity, CreatedAssets);
            MotifLabMeshUtil.SpawnMeshObject(Root, "CapBank_Caps",
                MotifLabMeshUtil.BuildMesh("CapBank_Caps_Mesh", capBuf), ledMat,
                Vector3.zero, Quaternion.identity, CreatedAssets);
        }

        void BuildBladeServerRack(Vector3 xz, float baseTopY, Material armorMat, Material conduitMat, Material ledMat)
        {
            AddBlock("Rack_Lower_" + xz.x, xz, baseTopY + 0.65f, 0.78f, 1.56f, 0.65f, 0.06f, armorMat);
            AddBlock("Rack_Band_" + xz.x, xz, baseTopY + 0.85f, 0.70f, 1.46f, 0.20f, 0.04f, conduitMat);
            AddBlock("Rack_Upper_" + xz.x, xz, baseTopY + 1.38f, 0.78f, 1.56f, 0.53f, 0.06f, armorMat);
            AddBlock("Rack_Beacon_" + xz.x, xz, baseTopY + 1.50f, 0.44f, 1.12f, 0.12f, 0.03f, ledMat);
        }

        void BuildChipSocketPad(Vector3 xz, float baseTopY, Material coreMat, Material conduitMat, Material ledMat)
        {
            AddBlock("ChipPad_Base", xz, baseTopY + 0.16f, 2.20f, 1.65f, 0.16f, 0.04f, coreMat);
            AddBlock("ChipPad_Die", xz, baseTopY + 0.38f, 1.35f, 1.00f, 0.22f, 0.05f, conduitMat);
            AddBlock("ChipPad_Node", xz, baseTopY + 0.48f, 0.64f, 0.48f, 0.10f, 0.03f, ledMat);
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
            float tileScale,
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
                mat.SetFloat(TileScaleId, tileScale);
                mat.SetFloat(PulseSpeedId, pulseSpeed);
                mat.SetFloat(MaterialProps.OutlinePriority, PixelartMaterialFactory.OutlinePriorityDefault);
                mat.SetFloat(MaterialProps.CreaseMode, PixelartMaterialFactory.CreaseModeDarken);
            }
            return mat;
        }

        public override void Step(float simTime, float deltaTime)
        {
            _pulseBoost = Mathf.Max(0f, _pulseBoost - deltaTime * 1.4f);

            if (_conduitMat != null)
                _conduitMat.SetFloat(PulseSpeedId, 2.8f + _pulseBoost * 3.0f);
            if (_pcbMat != null)
                _pcbMat.SetFloat(PulseSpeedId, 2.2f + _pulseBoost * 2.6f);
            if (_voidMat != null)
                _voidMat.SetFloat(ScrollSpeedId, 1.35f + _pulseBoost * 1.5f);

            if (_coreGem != null)
            {
                _coreGem.localPosition = new Vector3(0f, 1.45f + Mathf.Sin(simTime * 2.4f) * 0.14f, 0f);
                _coreGem.localRotation = Quaternion.Euler(20f, simTime * 65f, 15f);
            }

            for (int i = 0; i < _packets.Count; i++)
            {
                DataPacket pkt = _packets[i];
                if (pkt.Transform == null) continue;
                float u = Mathf.Repeat(simTime * (0.45f + _pulseBoost * 0.35f) + pkt.PhaseOffset, 1f);
                float maxDist = pkt.AlongX ? 3.95f : 3.35f;
                float dist = Mathf.Lerp(1.00f, maxDist, u) * pkt.AxisSign;
                Vector3 pos = pkt.AlongX
                    ? new Vector3(dist, 0.54f, 0f)
                    : new Vector3(0f, 0.54f, dist);
                pkt.Transform.localPosition = pos;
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
    }
}
