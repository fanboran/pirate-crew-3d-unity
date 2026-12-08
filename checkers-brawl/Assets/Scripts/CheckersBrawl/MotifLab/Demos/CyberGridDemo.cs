using System.Collections.Generic;
using CheckersBrawl.Rendering.Pixelart;
using CheckersBrawl.SceneArt;
using UnityEngine;
using MaterialProps = CheckersBrawl.Rendering.RenderGlobals.MaterialProps;

namespace CheckersBrawl.MotifLab.Demos
{
    /// <summary>
    /// 虚拟训练场（《洛克人 EXE》式全息赛博平台）：
    /// 双层带 45° 倒角的深靛赛博浮空台 + 脉冲实体化动态桥 + 旋转全息信标塔 + 悬浮呼吸数据方柱 + 红蓝对峙单位。
    /// </summary>
    public sealed class CyberGridDemo : MotifDemoBase
    {
        const string CyberShader = "CheckersBrawl/PixelCyberspace";
        const string GodRayShader = "CheckersBrawl/PixelGodRay";

        static readonly int GridColorId = Shader.PropertyToID("_GridColor");
        static readonly int ShadeColorId = Shader.PropertyToID("_ShadeColor");
        static readonly int PulseColorId = Shader.PropertyToID("_PulseColor");
        static readonly int GridScaleId = Shader.PropertyToID("_GridScale");
        static readonly int LineWidthId = Shader.PropertyToID("_LineWidth");
        static readonly int MaterializeId = Shader.PropertyToID("_Materialize");
        static readonly int OpacityId = Shader.PropertyToID("_Opacity");

        readonly List<Transform> _floatingPillars = new List<Transform>();
        readonly List<Vector3> _pillarHome = new List<Vector3>();
        readonly List<Transform> _beaconCores = new List<Transform>();
        readonly List<Material> _bridgeMaterials = new List<Material>();
        readonly List<Transform> _bridgeBlocks = new List<Transform>();
        readonly List<Vector3> _bridgeHome = new List<Vector3>();

        float _pulseBias;

        public override string Id => "cyber-grid";

        public override MotifAtmosphere Atmosphere => new MotifAtmosphere
        {
            BackgroundColor = Hex("#110E28"),
            AmbientColor = Hex("#282352"),
            SunColor = Hex("#EBF6FF"),
            SunIntensity = 1.05f,
            SunEuler = new Vector3(56f, 138f, 0f),
            CastShadows = true,
            ShadowStrength = 0.65f,
            UseCloudShadow = false,
            DefaultFocus = new Vector3(-0.6f, 1.3f, 0.4f),
            DefaultYaw = 0f,
            OrbitSpanXZ = 18f,
        };

        protected override void OnBuild()
        {
            _floatingPillars.Clear();
            _pillarHome.Clear();
            _beaconCores.Clear();
            _bridgeMaterials.Clear();
            _bridgeBlocks.Clear();
            _bridgeHome.Clear();
            _pulseBias = 0f;

            Material mainPlatformMat = MakeCyberMat("Cyber_MainMat", "#1C214A", "#0C0F26", "#22ECFF", "#FF3CA6", 1.0f, 1f);
            Material trimMat = MakeToonMat("Cyber_FrameDark", "#141630", 3f,
                PixelartMaterialFactory.CreaseModeBrighten, PixelartMaterialFactory.OutlinePriorityDefault);
            Material cyanNodeMat = MakeToonMat("Cyber_CyanCore", "#30F2FF", 2f,
                PixelartMaterialFactory.CreaseModeBrighten, PixelartMaterialFactory.OutlinePriorityDefault);
            Material magentaNodeMat = MakeToonMat("Cyber_MagentaCore", "#FF42A8", 2f,
                PixelartMaterialFactory.CreaseModeBrighten, PixelartMaterialFactory.OutlinePriorityDefault);

            // 1. 主低平台（可站面 y = 0.5m）
            var mainBuf = new MeshBuffers();
            MotifLabMath.AddChamferedSlab(mainBuf, new Vector3(2.8f, 0f, -2.8f), 0.5f, 7.2f, 5.6f, 1.3f, 0.34f);
            MotifLabMeshUtil.SpawnMeshObject(Root, "CyberMainDeck",
                MotifLabMeshUtil.BuildMesh("CyberMainDeck_Mesh", mainBuf), mainPlatformMat,
                Vector3.zero, Quaternion.identity, CreatedAssets);

            // 主平台下沉能量底托
            var subBuf = new MeshBuffers();
            MotifLabMath.AddChamferedSlab(subBuf, new Vector3(2.8f, 0f, -2.8f), -0.82f, 5.0f, 3.8f, 0.7f, 0.22f);
            MotifLabMeshUtil.SpawnMeshObject(Root, "CyberSubFrame",
                MotifLabMeshUtil.BuildMesh("CyberSubFrame_Mesh", subBuf), trimMat,
                Vector3.zero, Quaternion.identity, CreatedAssets);

            // 2. 高平台（可站面 y = 1.8m，与低台拉开完整动态桥跨度）
            var highBuf = new MeshBuffers();
            MotifLabMath.AddChamferedSlab(highBuf, new Vector3(-3.9f, 0f, 3.7f), 1.8f, 5.8f, 4.8f, 1.4f, 0.32f);
            MotifLabMeshUtil.SpawnMeshObject(Root, "CyberHighDeck",
                MotifLabMeshUtil.BuildMesh("CyberHighDeck_Mesh", highBuf), mainPlatformMat,
                Vector3.zero, Quaternion.identity, CreatedAssets);

            // 3. 三块线框↔实体脉冲切换踏板桥（悬空连接主台与高台断口）
            Vector3[] bridgeCenters =
            {
                new Vector3( 0.4f, 0.86f, -0.45f),
                new Vector3(-0.55f, 1.18f,  0.50f),
                new Vector3(-1.5f, 1.50f,  1.45f),
            };
            for (int i = 0; i < bridgeCenters.Length; i++)
            {
                Material bMat = MakeCyberMat("Cyber_BridgeMat_" + i, "#1E3060", "#090D22", "#34F8FF", "#FF46B0", 1.25f, 1f);
                bMat.SetFloat(LineWidthId, 0.11f);
                _bridgeMaterials.Add(bMat);

                var bBuf = new MeshBuffers();
                MotifLabMath.AddChamferedSlab(bBuf, Vector3.zero, 0f, 1.35f, 1.35f, 0.42f, 0.12f);
                Mesh bMesh = MotifLabMeshUtil.BuildMesh("CyberBridge_" + i, bBuf);
                MeshRenderer br = MotifLabMeshUtil.SpawnMeshObject(Root, "CyberBridge_" + i, bMesh, bMat,
                    bridgeCenters[i], Quaternion.Euler(0f, 45f, 0f), CreatedAssets);
                _bridgeBlocks.Add(br.transform);
                _bridgeHome.Add(bridgeCenters[i]);
            }

            // 4. 两座全息信标塔（底座 + 悬空旋转八面体核心 + 垂直光柱）
            Material beamMat = MotifLabMeshUtil.LoadShaderMaterial(GodRayShader, "Cyber_BeamMat", CreatedAssets);
            if (beamMat != null)
            {
                beamMat.SetColor(MaterialProps.BaseColor, Hex("#32F4FF"));
                beamMat.SetFloat(OpacityId, 0.44f);
            }
            SpawnBeaconTower("Beacon_Main", new Vector3(4.9f, 0.5f, -4.3f), cyanNodeMat, trimMat, beamMat);
            SpawnBeaconTower("Beacon_High", new Vector3(-5.6f, 1.8f, 4.9f), magentaNodeMat, trimMat, beamMat);

            // 5. 四周虚空悬浮数据方柱（360° 立体错落纵深）
            Material pillarMat = MakeCyberMat("Cyber_PillarMat", "#181C42", "#090A1E", "#2CD8FF", "#FF3CA6", 1.0f, 1f);
            pillarMat.SetFloat(MaterialProps.NoOutline, 0f);
            Vector4[] pillarSpecs =
            {
                new Vector4( 6.8f, -1.6f,  2.4f, 3.6f),
                new Vector4( 6.2f, -2.1f, -4.8f, 2.8f),
                new Vector4(-5.8f, -1.5f, -3.9f, 3.2f),
                new Vector4(-7.5f, -1.2f,  1.2f, 4.1f),
                new Vector4( 1.2f, -1.7f,  5.6f, 3.4f),
                new Vector4(-1.8f, -2.0f, -6.2f, 2.6f),
                new Vector4( 4.2f, -1.3f,  5.8f, 3.8f),
                new Vector4(-7.2f, -0.8f,  6.4f, 4.4f),
            };
            for (int i = 0; i < pillarSpecs.Length; i++)
            {
                Vector4 spec = pillarSpecs[i];
                var pBuf = new MeshBuffers();
                MotifLabMath.AddChamferedSlab(pBuf, Vector3.zero, spec.w * 0.5f, 0.95f, 0.95f, spec.w, 0.12f);
                MeshRenderer pr = MotifLabMeshUtil.SpawnMeshObject(
                    Root, "DataPillar_" + i,
                    MotifLabMeshUtil.BuildMesh("DataPillar_Mesh_" + i, pBuf),
                    pillarMat, new Vector3(spec.x, spec.y, spec.z), Quaternion.identity, CreatedAssets);
                _floatingPillars.Add(pr.transform);
                _pillarHome.Add(new Vector3(spec.x, spec.y, spec.z));
            }

            // 6. 标准红蓝对峙单位
            MotifLabMeshUtil.SpawnCrewProxy(Root, "Cyber_CrewRed", isRedTeam: true,
                new Vector3(2.4f, 0.5f, -2.2f), 145f, CreatedAssets);
            MotifLabMeshUtil.SpawnCrewProxy(Root, "Cyber_CrewBlue", isRedTeam: false,
                new Vector3(-3.6f, 1.8f, 3.3f), -35f, CreatedAssets);
        }

        void SpawnBeaconTower(string name, Vector3 footPos, Material coreMat, Material frameMat, Material beamMat)
        {
            var holder = new GameObject(name);
            holder.transform.SetParent(Root, false);
            holder.transform.localPosition = footPos;

            var baseBuf = new MeshBuffers();
            MotifLabMath.AddPrism(baseBuf, Vector3.zero, 0f, 0.45f, 0.72f, 6, 30f, 0.8f);
            MotifLabMeshUtil.SpawnMeshObject(holder.transform, "Pedestal",
                MotifLabMeshUtil.BuildMesh(name + "_Base", baseBuf), frameMat,
                Vector3.zero, Quaternion.identity, CreatedAssets);

            var coreBuf = new MeshBuffers();
            MotifLabMath.AddChamferedSlab(coreBuf, Vector3.zero, 0.42f, 0.68f, 0.68f, 0.84f, 0.16f);
            MeshRenderer core = MotifLabMeshUtil.SpawnMeshObject(holder.transform, "HoloCore",
                MotifLabMeshUtil.BuildMesh(name + "_Core", coreBuf), coreMat,
                new Vector3(0f, 1.45f, 0f), Quaternion.identity, CreatedAssets);
            _beaconCores.Add(core.transform);

            if (beamMat != null)
            {
                Mesh rayMesh = MotifLabMeshUtil.BuildQuadMesh(name + "_Beam", 0.9f, 3.4f);
                MotifLabMeshUtil.SpawnMeshObject(holder.transform, "BeamA", rayMesh, beamMat,
                    new Vector3(0f, 2.2f, 0f), Quaternion.Euler(0f, 45f, 0f), CreatedAssets, castShadows: false, receiveShadows: false);
                MotifLabMeshUtil.SpawnMeshObject(holder.transform, "BeamB", rayMesh, beamMat,
                    new Vector3(0f, 2.2f, 0f), Quaternion.Euler(0f, 135f, 0f), CreatedAssets, castShadows: false, receiveShadows: false);
            }
        }

        Material MakeCyberMat(
            string name, string baseHex, string shadeHex, string gridHex, string pulseHex,
            float gridScale, float materialize)
        {
            Material mat = MotifLabMeshUtil.LoadShaderMaterial(CyberShader, name, CreatedAssets);
            if (mat != null)
            {
                mat.SetColor(MaterialProps.BaseColor, Hex(baseHex));
                mat.SetColor(ShadeColorId, Hex(shadeHex));
                mat.SetColor(GridColorId, Hex(gridHex));
                mat.SetColor(PulseColorId, Hex(pulseHex));
                mat.SetFloat(GridScaleId, gridScale);
                mat.SetFloat(MaterializeId, materialize);
                mat.SetFloat(MaterialProps.OutlinePriority, PixelartMaterialFactory.OutlinePriorityDefault);
                mat.SetFloat(MaterialProps.CreaseMode, PixelartMaterialFactory.CreaseModeBrighten);
            }
            return mat;
        }

        public override void Step(float simTime, float deltaTime)
        {
            for (int i = 0; i < _floatingPillars.Count; i++)
            {
                Vector3 h = _pillarHome[i];
                float bob = Mathf.Sin(simTime * 1.6f + i * 0.85f) * 0.28f;
                _floatingPillars[i].localPosition = new Vector3(h.x, h.y + bob, h.z);
            }

            for (int i = 0; i < _beaconCores.Count; i++)
            {
                float dir = i % 2 == 0 ? 1f : -1f;
                _beaconCores[i].localRotation = Quaternion.Euler(
                    Mathf.Sin(simTime * 1.5f + i) * 14f,
                    simTime * 70f * dir,
                    0f);
            }

            // 脉冲桥从线框态逐格实体化再退回线框（loop 3.6s）
            float cycle = simTime * 1.75f + _pulseBias;
            for (int i = 0; i < _bridgeMaterials.Count; i++)
            {
                float wave = 0.5f + 0.5f * Mathf.Sin(cycle - i * 1.1f);
                _bridgeMaterials[i].SetFloat(MaterializeId, Mathf.Clamp01(wave * 1.15f - 0.05f));
                Vector3 home = _bridgeHome[i];
                _bridgeBlocks[i].localPosition = new Vector3(home.x, home.y + (wave - 0.5f) * 0.14f, home.z);
            }
        }

        public override void TriggerAction()
        {
            _pulseBias += 1.4f;
        }
    }
}
