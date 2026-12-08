using System.Collections.Generic;
using CheckersBrawl.Rendering.Pixelart;
using CheckersBrawl.SceneArt;
using UnityEngine;
using MaterialProps = CheckersBrawl.Rendering.RenderGlobals.MaterialProps;

namespace CheckersBrawl.MotifLab.Demos
{
    /// <summary>
    /// 《洛克人 EXE》网络空间（Cyberspace / Net Arena）：
    /// 深群青紫滚动 Navi 徽记虚空 + 厚银白 Y2K 金属倒角台基 + 红左蓝右 EXE 对战发光方格阵
    /// + 中央起伏/破损/箭头特化格 + 发光箭头斜坡相连的 Warp 接入高台 + 旋转绿色 Mystery Data 块。
    /// </summary>
    public sealed class CyberGridDemo : MotifDemoBase
    {
        const string CyberShader = "CheckersBrawl/PixelCyberspace";
        const string VoidShader = "CheckersBrawl/PixelCyberVoid";
        const string GodRayShader = "CheckersBrawl/PixelGodRay";

        static readonly int SurfaceModeId = Shader.PropertyToID("_SurfaceMode");
        static readonly int ShadeColorId = Shader.PropertyToID("_ShadeColor");
        static readonly int FrameColorId = Shader.PropertyToID("_FrameColor");
        static readonly int FrameShadowColorId = Shader.PropertyToID("_FrameShadowColor");
        static readonly int HighlightColorId = Shader.PropertyToID("_HighlightColor");
        static readonly int TileScaleId = Shader.PropertyToID("_TileScale");
        static readonly int SheenStrengthId = Shader.PropertyToID("_SheenStrength");
        static readonly int BorderPulseId = Shader.PropertyToID("_BorderPulse");
        static readonly int MaterializeId = Shader.PropertyToID("_Materialize");
        static readonly int OpacityId = Shader.PropertyToID("_Opacity");

        Transform _mysteryCube;
        Transform _mysteryRing;
        Transform _warpFloatRing;
        Transform _crackedPanel;
        Vector3 _crackedHome;
        Transform _holePanel;
        Vector3 _holeHome;
        Material _crackedMat;
        Material _holeMat;
        Material _arrowMat;
        float _pulseBoost;

        public override string Id => "cyber-grid";

        public override MotifAtmosphere Atmosphere => new MotifAtmosphere
        {
            BackgroundColor = Hex("#1A0D70"),
            AmbientColor = Hex("#525CA8"),
            SunColor = Hex("#FFF8EE"),
            SunIntensity = 1.15f,
            SunEuler = new Vector3(54f, 140f, 0f),
            CastShadows = true,
            ShadowStrength = 0.65f,
            UseCloudShadow = false,
            DefaultFocus = new Vector3(-0.1f, 1.0f, 0.3f),
            DefaultYaw = 0f,
            OrbitSpanXZ = 16f,
        };

        protected override void OnBuild()
        {
            _pulseBoost = 0f;

            // 1. 深层《洛克人 EXE》滚动网络徽记虚空背景面 (y = -7.0m, 150x150m 全 360° 覆盖)
            Material voidMat = MotifLabMeshUtil.LoadShaderMaterial(VoidShader, "EXE_VoidMat", CreatedAssets);
            Mesh voidMesh = MotifLabMeshUtil.BuildHorizontalPlaneMesh("EXE_Void_Mesh", 150f, 150f);
            MotifLabMeshUtil.SpawnMeshObject(Root, "EXE_NetVoid", voidMesh, voidMat,
                new Vector3(0f, -7.0f, 0f), Quaternion.identity, CreatedAssets,
                castShadows: false, receiveShadows: false);

            // 2. 材质：Y2K 冷银白底座、深蓝紫底托、EXE 红蓝方格阵、高光特化格与绿/金配件
            Material alloyMat = MakeAlloyMat("EXE_SilverAlloy", "#F4F8FF", "#DCE5F5", "#6B78A8", "#35E4FF");
            Material underFrameMat = MakeToonMat("EXE_UnderChassis", "#303D78", 3f,
                PixelartMaterialFactory.CreaseModeBrighten, PixelartMaterialFactory.OutlinePriorityDefault);
            Material redPanelMat = MakePanelMat("EXE_RedPanel", "#FF4A6E", "#B6183A", "#FFD84A", 1f, 0.78f, 0f, 1f);
            Material bluePanelMat = MakePanelMat("EXE_BluePanel", "#2CA6FF", "#1252BC", "#66F8FF", 1f, 0.78f, 0f, 1f);

            _crackedMat = MakePanelMat("EXE_CrackedPanel", "#FFBC32", "#B85214", "#FFE84D", 1f, 0.65f, 1f, 0.25f);
            _arrowMat = MakePanelMat("EXE_ArrowPanel", "#2BE698", "#0E7E62", "#B8FFE4", 2f, 0.55f, 0.5f, 1f);
            _holeMat = MakePanelMat("EXE_StealPanel", "#D64CFF", "#5D1B9C", "#FF86FF", 1f, 0.72f, 0.9f, 1f);

            Material cyanGlowMat = MakeToonMat("EXE_CyanBeacon", "#3AF4FF", 2f,
                PixelartMaterialFactory.CreaseModeBrighten, PixelartMaterialFactory.OutlinePriorityDefault);
            Material emeraldDataMat = MakeToonMat("EXE_MysteryEmerald", "#30F28A", 3f,
                PixelartMaterialFactory.CreaseModeBrighten, PixelartMaterialFactory.OutlinePriorityDefault);
            Material goldTrimMat = MakeMetalMat("EXE_MysteryGold", "#FFD43B", noOutline: false);

            // 3. 主平台 Y2K 厚实银白合金底座 + 底部深蓝紫桁架与能量支柱（确保 360° 立体底盘厚度）
            AddChamferPlatform("EXE_MainDeckRim", Vector3.zero, 0.44f, 11.4f, 6.4f, 1.10f, 0.28f, alloyMat);
            AddChamferPlatform("EXE_MainSubChassis", Vector3.zero, -0.68f, 9.2f, 4.6f, 0.65f, 0.22f, underFrameMat);

            // 下挂能量支撑柱
            var strutBuf = new MeshBuffers();
            Vector3[] strutXZ =
            {
                new Vector3( 4.1f, 0f,  1.9f),
                new Vector3( 4.1f, 0f, -1.9f),
                new Vector3(-4.1f, 0f,  1.9f),
                new Vector3(-4.1f, 0f, -1.9f),
            };
            for (int i = 0; i < strutXZ.Length; i++)
                MotifLabMath.AddPrism(strutBuf, strutXZ[i], -2.1f, -0.65f, 0.42f, 6, 30f, 0.85f);
            MotifLabMeshUtil.SpawnMeshObject(Root, "EXE_UnderStruts",
                MotifLabMeshUtil.BuildMesh("EXE_UnderStruts_Mesh", strutBuf), alloyMat,
                Vector3.zero, Quaternion.identity, CreatedAssets);

            // 4. 红左（+X）与蓝右（-X）EXE 战棋方格组（每格 1.8m × 1.8m，凸出主台面形成 3D 棋盘厚度）
            // Red side: X in [+0.9 .. +4.5] (center +2.7, 2 cols x 3 rows = 3.6m x 5.4m)
            var redTileBuf = new MeshBuffers();
            MotifLabMath.AddChamferedSlab(redTileBuf, new Vector3(2.7f, 0f, 0f), 0.56f, 3.6f, 5.4f, 0.16f, 0.04f);
            MotifLabMeshUtil.SpawnMeshObject(Root, "EXE_RedGridArea",
                MotifLabMeshUtil.BuildMesh("EXE_RedGridArea_Mesh", redTileBuf), redPanelMat,
                Vector3.zero, Quaternion.identity, CreatedAssets);

            // Blue side: X in [-4.5 .. -0.9] (center -2.7, 2 cols x 3 rows = 3.6m x 5.4m)
            var blueTileBuf = new MeshBuffers();
            MotifLabMath.AddChamferedSlab(blueTileBuf, new Vector3(-2.7f, 0f, 0f), 0.56f, 3.6f, 5.4f, 0.16f, 0.04f);
            MotifLabMeshUtil.SpawnMeshObject(Root, "EXE_BlueGridArea",
                MotifLabMeshUtil.BuildMesh("EXE_BlueGridArea_Mesh", blueTileBuf), bluePanelMat,
                Vector3.zero, Quaternion.identity, CreatedAssets);

            // 中列 X = 0 三块可独立起落/闪烁的 EXE 特化地块
            _crackedHome = new Vector3(0f, 0.56f, -1.8f);
            _crackedPanel = SpawnSingleTile("EXE_CrackedTile", _crackedHome, _crackedMat);

            SpawnSingleTile("EXE_ArrowTile", new Vector3(0f, 0.56f, 0f), _arrowMat);

            _holeHome = new Vector3(0f, 0.56f, 1.8f);
            _holePanel = SpawnSingleTile("EXE_StealTile", _holeHome, _holeMat);

            // 5. 后侧升阶网络漫游高台（Warp / Jack-in Pad）+ 发光箭头斜坡连接主台
            AddChamferPlatform("EXE_WarpPlatform", new Vector3(-2.7f, 0f, 5.3f), 1.45f, 4.4f, 3.6f, 1.10f, 0.24f, alloyMat);
            AddChamferPlatform("EXE_WarpSub", new Vector3(-2.7f, 0f, 5.3f), 0.32f, 3.2f, 2.5f, 0.60f, 0.16f, underFrameMat);

            var rampBuf = new MeshBuffers();
            MotifLabMath.AddChamferedSlab(rampBuf, Vector3.zero, 0.14f, 1.8f, 2.3f, 0.28f, 0.06f);
            MotifLabMeshUtil.SpawnMeshObject(Root, "EXE_ArrowRamp",
                MotifLabMeshUtil.BuildMesh("EXE_ArrowRamp_Mesh", rampBuf), _arrowMat,
                new Vector3(-2.7f, 0.96f, 3.45f), Quaternion.Euler(-22f, 0f, 0f), CreatedAssets);

            // Warp 接入底座（八角同心发光格 + 悬浮全息接入光环）
            var warpBaseBuf = new MeshBuffers();
            MotifLabMath.AddPrism(warpBaseBuf, Vector3.zero, 0f, 0.18f, 1.15f, 8, 22.5f, 0.92f);
            MotifLabMeshUtil.SpawnMeshObject(Root, "EXE_WarpPadBase",
                MotifLabMeshUtil.BuildMesh("EXE_WarpPadBase_Mesh", warpBaseBuf), underFrameMat,
                new Vector3(-2.7f, 1.45f, 5.3f), Quaternion.identity, CreatedAssets);
            var warpCoreBuf = new MeshBuffers();
            MotifLabMath.AddPrism(warpCoreBuf, Vector3.zero, 0f, 0.22f, 0.78f, 8, 22.5f, 0.95f);
            MotifLabMeshUtil.SpawnMeshObject(Root, "EXE_WarpPadGlow",
                MotifLabMeshUtil.BuildMesh("EXE_WarpPadGlow_Mesh", warpCoreBuf), cyanGlowMat,
                new Vector3(-2.7f, 1.47f, 5.3f), Quaternion.identity, CreatedAssets);

            var warpRingBuf = new MeshBuffers();
            MotifLabMath.AddHollowFrame(warpRingBuf, Vector3.zero, 1.65f, 1.65f, 0.16f, 0.18f, 45f);
            MeshRenderer ringR = MotifLabMeshUtil.SpawnMeshObject(Root, "EXE_WarpFloatRing",
                MotifLabMeshUtil.BuildMesh("EXE_WarpFloatRing_Mesh", warpRingBuf), cyanGlowMat,
                new Vector3(-2.7f, 2.05f, 5.3f), Quaternion.Euler(90f, 0f, 0f), CreatedAssets);
            _warpFloatRing = ringR.transform;

            Material warpBeamMat = MotifLabMeshUtil.LoadShaderMaterial(GodRayShader, "EXE_WarpBeamMat", CreatedAssets);
            if (warpBeamMat != null)
            {
                warpBeamMat.SetColor(MaterialProps.BaseColor, Hex("#48F4FF"));
                warpBeamMat.SetFloat(OpacityId, 0.34f);
                Mesh beamMesh = MotifLabMeshUtil.BuildQuadMesh("EXE_WarpBeam_Mesh", 1.35f, 2.8f);
                CreatedAssets.Add(beamMesh);
                MotifLabMeshUtil.SpawnMeshObject(Root, "EXE_WarpBeamA", beamMesh, warpBeamMat,
                    new Vector3(-2.7f, 2.95f, 5.3f), Quaternion.Euler(0f, 45f, 0f), CreatedAssets, castShadows: false, receiveShadows: false);
                MotifLabMeshUtil.SpawnMeshObject(Root, "EXE_WarpBeamB", beamMesh, warpBeamMat,
                    new Vector3(-2.7f, 2.95f, 5.3f), Quaternion.Euler(0f, 135f, 0f), CreatedAssets, castShadows: false, receiveShadows: false);
            }

            // 6. 前侧 Mystery Data（绿色神秘数据结晶盒 + 金色旋转外框，典型 EXE 地标）
            AddChamferPlatform("EXE_MysteryPedestal", new Vector3(1.8f, 0f, -4.6f), 0.72f, 2.4f, 2.4f, 1.3f, 0.20f, alloyMat);
            var mdCubeBuf = new MeshBuffers();
            MotifLabMath.AddChamferedSlab(mdCubeBuf, Vector3.zero, 0.42f, 0.84f, 0.84f, 0.84f, 0.16f);
            MeshRenderer mdCubeR = MotifLabMeshUtil.SpawnMeshObject(Root, "EXE_MysteryDataCube",
                MotifLabMeshUtil.BuildMesh("EXE_MysteryData_Mesh", mdCubeBuf), emeraldDataMat,
                new Vector3(1.8f, 1.85f, -4.6f), Quaternion.Euler(28f, 45f, 18f), CreatedAssets);
            _mysteryCube = mdCubeR.transform;

            var mdRingBuf = new MeshBuffers();
            MotifLabMath.AddHollowFrame(mdRingBuf, Vector3.zero, 1.55f, 1.55f, 0.14f, 0.14f, 0f);
            MeshRenderer mdRingR = MotifLabMeshUtil.SpawnMeshObject(Root, "EXE_MysteryDataRing",
                MotifLabMeshUtil.BuildMesh("EXE_MysteryRing_Mesh", mdRingBuf), goldTrimMat,
                new Vector3(1.8f, 1.85f, -4.6f), Quaternion.Euler(20f, 0f, 0f), CreatedAssets);
            _mysteryRing = mdRingR.transform;

            // 7. 两座银白服务器终端边界柱（退到左右远端外角，不遮挡中央 6×3 棋盘方格）
            SpawnTerminalPylon("EXE_PylonRedSide", new Vector3(5.15f, 0.44f, -2.55f), alloyMat, underFrameMat, cyanGlowMat);
            SpawnTerminalPylon("EXE_PylonBlueSide", new Vector3(-5.15f, 0.44f, 2.55f), alloyMat, underFrameMat, goldTrimMat);

            // 8. 红左蓝右标准 2.0321m 对峙单位（精准站在各自 EXE 方格正中央）
            MotifLabMeshUtil.SpawnCrewProxy(Root, "EXE_CrewRed", isRedTeam: true,
                new Vector3(3.6f, 0.56f, 0f), -90f, CreatedAssets);
            MotifLabMeshUtil.SpawnCrewProxy(Root, "EXE_CrewBlue", isRedTeam: false,
                new Vector3(-3.6f, 0.56f, 0f), 90f, CreatedAssets);
        }

        Transform SpawnSingleTile(string name, Vector3 pos, Material mat)
        {
            var buf = new MeshBuffers();
            MotifLabMath.AddChamferedSlab(buf, Vector3.zero, 0f, 1.72f, 1.72f, 0.18f, 0.04f);
            MeshRenderer r = MotifLabMeshUtil.SpawnMeshObject(Root, name,
                MotifLabMeshUtil.BuildMesh(name + "_Mesh", buf), mat,
                pos, Quaternion.identity, CreatedAssets);
            return r.transform;
        }

        void SpawnTerminalPylon(string name, Vector3 footPos, Material alloyMat, Material darkMat, Material coreMat)
        {
            var holder = new GameObject(name);
            holder.transform.SetParent(Root, false);
            holder.transform.localPosition = footPos;

            var baseBuf = new MeshBuffers();
            MotifLabMath.AddChamferedSlab(baseBuf, Vector3.zero, 0.35f, 1.05f, 1.05f, 0.35f, 0.10f);
            MotifLabMeshUtil.SpawnMeshObject(holder.transform, "Base",
                MotifLabMeshUtil.BuildMesh(name + "_Base", baseBuf), darkMat,
                Vector3.zero, Quaternion.identity, CreatedAssets);

            var colBuf = new MeshBuffers();
            MotifLabMath.AddChamferedSlab(colBuf, Vector3.zero, 1.95f, 0.72f, 0.72f, 1.60f, 0.12f);
            MotifLabMeshUtil.SpawnMeshObject(holder.transform, "Shaft",
                MotifLabMeshUtil.BuildMesh(name + "_Shaft", colBuf), alloyMat,
                Vector3.zero, Quaternion.identity, CreatedAssets);

            var capBuf = new MeshBuffers();
            MotifLabMath.AddChamferedSlab(capBuf, Vector3.zero, 2.35f, 0.92f, 0.92f, 0.32f, 0.08f);
            MotifLabMeshUtil.SpawnMeshObject(holder.transform, "Cap",
                MotifLabMeshUtil.BuildMesh(name + "_Cap", capBuf), coreMat,
                Vector3.zero, Quaternion.identity, CreatedAssets);
        }

        Material MakeAlloyMat(string name, string litHex, string midHex, string shadeHex, string stripeHex)
        {
            Material mat = MotifLabMeshUtil.LoadShaderMaterial(CyberShader, name, CreatedAssets);
            if (mat != null)
            {
                mat.SetFloat(SurfaceModeId, 0f);
                mat.SetColor(MaterialProps.BaseColor, Hex(litHex));
                mat.SetColor(FrameColorId, Hex(midHex));
                mat.SetColor(ShadeColorId, Hex(shadeHex));
                mat.SetColor(FrameShadowColorId, Hex("#5B6B9B"));
                mat.SetColor(HighlightColorId, Hex(stripeHex));
                mat.SetFloat(MaterialProps.OutlinePriority, PixelartMaterialFactory.OutlinePriorityDefault);
                mat.SetFloat(MaterialProps.CreaseMode, PixelartMaterialFactory.CreaseModeDarken);
            }
            return mat;
        }

        Material MakePanelMat(
            string name,
            string bottomHex,
            string topHex,
            string hiHex,
            float mode,
            float sheen,
            float borderPulse,
            float materialize)
        {
            Material mat = MotifLabMeshUtil.LoadShaderMaterial(CyberShader, name, CreatedAssets);
            if (mat != null)
            {
                mat.SetFloat(SurfaceModeId, mode);
                mat.SetColor(MaterialProps.BaseColor, Hex(bottomHex));
                mat.SetColor(ShadeColorId, Hex(topHex));
                mat.SetColor(FrameColorId, Hex("#E2EAFA"));
                mat.SetColor(FrameShadowColorId, Hex("#5D6D9B"));
                mat.SetColor(HighlightColorId, Hex(hiHex));
                mat.SetFloat(TileScaleId, 1f / 1.8f);
                mat.SetFloat(SheenStrengthId, sheen);
                mat.SetFloat(BorderPulseId, borderPulse);
                mat.SetFloat(MaterializeId, materialize);
                mat.SetFloat(MaterialProps.OutlinePriority, PixelartMaterialFactory.OutlinePriorityDefault);
                mat.SetFloat(MaterialProps.CreaseMode, PixelartMaterialFactory.CreaseModeDarken);
            }
            return mat;
        }

        public override void Step(float simTime, float deltaTime)
        {
            float t = simTime + _pulseBoost;

            if (_mysteryCube != null)
            {
                _mysteryCube.localPosition = new Vector3(1.8f, 1.88f + Mathf.Sin(t * 2.6f) * 0.22f, -4.6f);
                _mysteryCube.localRotation = Quaternion.Euler(28f, t * 75f, 18f);
            }

            if (_mysteryRing != null)
            {
                _mysteryRing.localPosition = new Vector3(1.8f, 1.88f + Mathf.Sin(t * 2.6f) * 0.22f, -4.6f);
                _mysteryRing.localRotation = Quaternion.Euler(22f + Mathf.Sin(t * 2f) * 14f, -t * 55f, 0f);
            }

            if (_warpFloatRing != null)
            {
                float h = Mathf.Repeat(t * 0.85f, 1f);
                _warpFloatRing.localPosition = new Vector3(-2.7f, 1.65f + h * 1.15f, 5.3f);
                _warpFloatRing.localRotation = Quaternion.Euler(90f, t * 50f, 0f);
            }

            // 中列 EXE 特化格动作：警示格呼吸 + 裂纹格脉冲 + 夺取格沉降回弹
            if (_crackedPanel != null)
            {
                float cWave = 0.5f + 0.5f * Mathf.Sin(t * 3.8f);
                _crackedPanel.localPosition = new Vector3(_crackedHome.x, _crackedHome.y + (cWave - 0.5f) * 0.08f, _crackedHome.z);
                if (_crackedMat != null)
                    _crackedMat.SetFloat(BorderPulseId, 0.45f + 0.55f * cWave);
            }

            if (_holePanel != null)
            {
                float phase = Mathf.Repeat(t * 0.65f, 1f);
                float sink = phase > 0.35f && phase < 0.72f
                    ? Mathf.Sin((phase - 0.35f) / 0.37f * Mathf.PI) * 0.38f
                    : 0f;
                _holePanel.localPosition = new Vector3(_holeHome.x, _holeHome.y - sink, _holeHome.z);
                if (_holeMat != null)
                    _holeMat.SetFloat(BorderPulseId, sink > 0.05f ? 1f : 0.3f);
            }
        }

        public override void TriggerAction()
        {
            _pulseBoost += 0.9f;
        }

        public override void ResetState()
        {
            _pulseBoost = 0f;
        }
    }
}
