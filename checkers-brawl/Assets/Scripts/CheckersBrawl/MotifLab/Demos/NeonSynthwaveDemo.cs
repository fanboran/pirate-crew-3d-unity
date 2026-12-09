using System.Collections.Generic;
using CheckersBrawl.Rendering.Pixelart;
using CheckersBrawl.SceneArt;
using UnityEngine;
using MaterialProps = CheckersBrawl.Rendering.RenderGlobals.MaterialProps;

namespace CheckersBrawl.MotifLab.Demos
{
    /// <summary>
    /// 霓虹雨夜都会：
    /// 午夜深靛天台高楼群 + 湿滑沥青雨洼与品红/青蓝霓虹倒影及扩波雨点涟漪
    /// + 天台水塔、暖通机组与发光霓虹灯箱 + 斜飞像素雨丝与错层红蓝天台对战。
    /// </summary>
    public sealed class NeonSynthwaveDemo : MotifDemoBase
    {
        const string WetAsphaltShader = "CheckersBrawl/PixelWetAsphalt";

        readonly List<MotifLabMeshUtil.BillboardParticle> _rain = new List<MotifLabMeshUtil.BillboardParticle>(64);
        readonly List<Vector3> _verts = new List<Vector3>(256);
        readonly List<Color32> _colors = new List<Color32>(256);
        readonly List<int> _tris = new List<int>(384);

        Mesh _rainMesh;
        float _stormBoost;

        public override string Id => "neon-synthwave";

        public override MotifAtmosphere Atmosphere => new MotifAtmosphere
        {
            BackgroundColor = Hex("#080B18"),
            AmbientColor = Hex("#2A2648"),
            SunColor = Hex("#9BB8FF"),
            SunIntensity = 0.95f,
            SunEuler = new Vector3(48f, 138f, 0f),
            CastShadows = true,
            ShadowStrength = 0.72f,
            UseCloudShadow = false,
            DefaultFocus = new Vector3(-0.2f, 1.55f, 0f),
            DefaultYaw = 0f,
            OrbitSpanXZ = 17.5f,
        };

        protected override void OnBuild()
        {
            _rain.Clear();
            _stormBoost = 0f;

            Material wetRoofMat = MotifLabMeshUtil.LoadShaderMaterial(WetAsphaltShader, "Neon_WetRoofMat", CreatedAssets);
            if (wetRoofMat != null)
                wetRoofMat.SetFloat(MaterialProps.OutlinePriority, PixelartMaterialFactory.OutlinePriorityGround);

            Material metalDarkMat = MakeMetalMat("Neon_DarkSteel", "#282E42", noOutline: false);
            Material neonPinkMat = MakeToonMat("Neon_SignMagenta", "#FF2EC4", 2f,
                PixelartMaterialFactory.CreaseModeBrighten, PixelartMaterialFactory.OutlinePriorityDefault);
            Material neonCyanMat = MakeToonMat("Neon_SignCyan", "#1EEAFF", 2f,
                PixelartMaterialFactory.CreaseModeBrighten, PixelartMaterialFactory.OutlinePriorityDefault);
            Material woodTankMat = MakeToonMat("Neon_WaterTankWood", "#5A3D34", 3f,
                PixelartMaterialFactory.CreaseModeDarken, PixelartMaterialFactory.OutlinePriorityDefault);

            // 1. 三座高低错落的摩天楼天台（垂直从 -5.0m 升起，无坡道，隔街对望）
            // 蓝方高厦天台 (topY = 2.65m)
            BuildSkyscraperRoof("Roof_HighWest", new Vector3(-4.0f, 0f, 1.7f), 2.65f, 5.2f, 4.8f, wetRoofMat, metalDarkMat);
            BuildWaterTower(new Vector3(-5.1f, 2.65f, 2.8f), metalDarkMat, woodTankMat);
            BuildNeonBillboard("Sign_Magenta", new Vector3(-2.6f, 2.65f, 3.6f), 20f, metalDarkMat, neonPinkMat);
            MotifLabMeshUtil.SpawnCrewProxy(Root, "Neon_CrewBlue", isRedTeam: false,
                new Vector3(-3.6f, 2.65f, 0.7f), 110f, CreatedAssets);

            // 红方中厦天台 (topY = 1.45m)
            BuildSkyscraperRoof("Roof_MidEast", new Vector3(3.4f, 0f, -1.6f), 1.45f, 5.4f, 4.8f, wetRoofMat, metalDarkMat);
            BuildHvacUnit(new Vector3(4.5f, 1.45f, -2.5f), metalDarkMat, neonCyanMat);
            BuildNeonBillboard("Sign_Cyan", new Vector3(4.8f, 1.45f, -0.3f), -70f, metalDarkMat, neonCyanMat);
            MotifLabMeshUtil.SpawnCrewProxy(Root, "Neon_CrewRed", isRedTeam: true,
                new Vector3(2.8f, 1.45f, -1.4f), -70f, CreatedAssets);

            // 矮跨巷天台 (topY = 0.25m)
            BuildSkyscraperRoof("Roof_LowAlley", new Vector3(-1.4f, 0f, -3.5f), 0.25f, 4.0f, 3.6f, wetRoofMat, metalDarkMat);

            // 2. 斜落像素夜雨条纹粒子
            _rainMesh = MotifLabMeshUtil.CreateParticleMesh(Root, "MidnightRainStreaks", CreatedAssets);
            var rng = new System.Random(20261212);
            for (int i = 0; i < 60; i++)
            {
                bool bright = rng.NextDouble() < 0.45;
                _rain.Add(new MotifLabMeshUtil.BillboardParticle
                {
                    Origin = new Vector3((float)(rng.NextDouble() - 0.5) * 16f, 8.2f, (float)(rng.NextDouble() - 0.5) * 14f),
                    Velocity = new Vector3(1.2f, -11.5f, -0.6f),
                    Period = 0.78f + (float)rng.NextDouble() * 0.40f,
                    Phase = (float)rng.NextDouble() * 2.0f,
                    DriftAmp = 0f,
                    WidthPixels = 1f,
                    HeightPixels = bright ? 9f : 6f,
                    Color = bright ? new Color32(150, 232, 255, 195) : new Color32(110, 155, 240, 125),
                });
            }
        }

        void BuildSkyscraperRoof(string name, Vector3 xz, float topY, float w, float d, Material roofMat, Material parapetMat)
        {
            // 大厦主体（-5.5m 直升到 topY）与顶面女儿墙围沿分块拼合
            var bodyBuf = new MeshBuffers();
            float height = topY - (-5.5f);
            MotifLabMath.AddChamferedSlab(bodyBuf, xz, topY - 0.14f, w, d, height, 0.10f);
            MotifLabMeshUtil.SpawnMeshObject(Root, name + "_Tower",
                MotifLabMeshUtil.BuildMesh(name + "_TowerMesh", bodyBuf), roofMat,
                Vector3.zero, Quaternion.identity, CreatedAssets);

            // 平坦天台湿滑顶面（botY = topY - 0.14 -> topY）
            AddChamferPlatform(name + "_AsphaltTop", xz, topY, w - 0.36f, d - 0.36f, 0.14f, 0.04f, roofMat);

            // 屋顶边缘四角金属压角护墩（坐在屋面四周外沿，不挡视线）
            var cornerBuf = new MeshBuffers();
            float hx = w * 0.5f - 0.18f;
            float hz = d * 0.5f - 0.18f;
            Vector2[] c = { new Vector2(-hx, -hz), new Vector2(hx, -hz), new Vector2(-hx, hz), new Vector2(hx, hz) };
            for (int i = 0; i < c.Length; i++)
                MotifLabMath.AddChamferedSlab(cornerBuf, new Vector3(xz.x + c[i].x, 0f, xz.z + c[i].y), topY + 0.18f, 0.32f, 0.32f, 0.18f, 0.03f);
            MotifLabMeshUtil.SpawnMeshObject(Root, name + "_Parapet",
                MotifLabMeshUtil.BuildMesh(name + "_ParapetMesh", cornerBuf), parapetMat,
                Vector3.zero, Quaternion.identity, CreatedAssets);
        }

        void BuildWaterTower(Vector3 basePos, Material steelMat, Material tankMat)
        {
            var holder = new GameObject("RooftopWaterTower");
            holder.transform.SetParent(Root, false);
            holder.transform.localPosition = basePos;

            // 四根垂直承重角钢（0.0 .. 1.05m，无重叠）
            var legsBuf = new MeshBuffers();
            float o = 0.50f;
            MotifLabMath.AddChamferedSlab(legsBuf, new Vector3(-o, 0f, -o), 1.05f, 0.16f, 0.16f, 1.05f, 0.02f);
            MotifLabMath.AddChamferedSlab(legsBuf, new Vector3( o, 0f, -o), 1.05f, 0.16f, 0.16f, 1.05f, 0.02f);
            MotifLabMath.AddChamferedSlab(legsBuf, new Vector3(-o, 0f,  o), 1.05f, 0.16f, 0.16f, 1.05f, 0.02f);
            MotifLabMath.AddChamferedSlab(legsBuf, new Vector3( o, 0f,  o), 1.05f, 0.16f, 0.16f, 1.05f, 0.02f);
            MotifLabMath.AddChamferedSlab(legsBuf, Vector3.zero, 1.18f, 1.45f, 1.45f, 0.13f, 0.03f);
            MotifLabMeshUtil.SpawnMeshObject(holder.transform, "SteelStand",
                MotifLabMeshUtil.BuildMesh("WaterTowerStand_Mesh", legsBuf), steelMat,
                Vector3.zero, Quaternion.identity, CreatedAssets);

            // 圆柱木水箱与尖顶（1.18 .. 2.70m）
            var tankBuf = new MeshBuffers();
            MotifLabMath.AddPrism(tankBuf, Vector3.zero, 1.18f, 2.25f, 0.65f, 10, 0f, 1.0f);
            MotifLabMath.AddPrism(tankBuf, Vector3.zero, 2.25f, 2.68f, 0.70f, 10, 0f, 0.10f);
            MotifLabMeshUtil.SpawnMeshObject(holder.transform, "TankDrum",
                MotifLabMeshUtil.BuildMesh("WaterTowerTank_Mesh", tankBuf), tankMat,
                Vector3.zero, Quaternion.identity, CreatedAssets);
        }

        void BuildHvacUnit(Vector3 basePos, Material steelMat, Material accentMat)
        {
            var boxBuf = new MeshBuffers();
            MotifLabMath.AddChamferedSlab(boxBuf, Vector3.zero, 0.82f, 1.35f, 1.05f, 0.82f, 0.06f);
            MotifLabMeshUtil.SpawnMeshObject(Root, "HvacBox",
                MotifLabMeshUtil.BuildMesh("HvacBox_Mesh", boxBuf), steelMat,
                basePos, Quaternion.identity, CreatedAssets);

            var fanBuf = new MeshBuffers();
            MotifLabMath.AddChamferedSlab(fanBuf, Vector3.zero, 0.90f, 0.85f, 0.65f, 0.08f, 0.02f);
            MotifLabMeshUtil.SpawnMeshObject(Root, "HvacTrim",
                MotifLabMeshUtil.BuildMesh("HvacTrim_Mesh", fanBuf), accentMat,
                basePos, Quaternion.identity, CreatedAssets);
        }

        void BuildNeonBillboard(string name, Vector3 footPos, float yawDeg, Material frameMat, Material neonMat)
        {
            var holder = new GameObject(name);
            holder.transform.SetParent(Root, false);
            holder.transform.localPosition = footPos;
            holder.transform.localRotation = Quaternion.Euler(0f, yawDeg, 0f);

            var postsBuf = new MeshBuffers();
            MotifLabMath.AddChamferedSlab(postsBuf, new Vector3(-0.75f, 0f, 0f), 0.72f, 0.16f, 0.16f, 0.72f, 0.02f);
            MotifLabMath.AddChamferedSlab(postsBuf, new Vector3( 0.75f, 0f, 0f), 0.72f, 0.16f, 0.16f, 0.72f, 0.02f);
            MotifLabMeshUtil.SpawnMeshObject(holder.transform, "Legs",
                MotifLabMeshUtil.BuildMesh(name + "_Legs", postsBuf), frameMat,
                Vector3.zero, Quaternion.identity, CreatedAssets);

            var boxBuf = new MeshBuffers();
            MotifLabMath.AddChamferedSlab(boxBuf, Vector3.zero, 1.65f, 2.05f, 0.22f, 0.93f, 0.04f);
            MotifLabMeshUtil.SpawnMeshObject(holder.transform, "NeonPanel",
                MotifLabMeshUtil.BuildMesh(name + "_Panel", boxBuf), neonMat,
                Vector3.zero, Quaternion.identity, CreatedAssets);
        }

        public override void Step(float simTime, float deltaTime)
        {
            _stormBoost = Mathf.Max(0f, _stormBoost - deltaTime * 1.3f);
            MotifLabMeshUtil.UpdateBillboardParticles(
                _rainMesh, _rain, _verts, _colors, _tris,
                CameraTransform, simTime * (1f + _stormBoost * 0.7f), tiltStretchDeg: -9f);
        }

        public override void TriggerAction() => _stormBoost = 1.0f;
        public override void ResetState() => _stormBoost = 0f;
    }
}
