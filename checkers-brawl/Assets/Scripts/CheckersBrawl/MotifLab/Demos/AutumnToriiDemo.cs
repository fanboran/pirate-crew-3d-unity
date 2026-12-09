using System.Collections.Generic;
using CheckersBrawl.Rendering.Pixelart;
using CheckersBrawl.SceneArt;
using UnityEngine;
using MaterialProps = CheckersBrawl.Rendering.RenderGlobals.MaterialProps;

namespace CheckersBrawl.MotifLab.Demos
{
    /// <summary>
    /// 暮秋红叶幽庭：
    /// 黄昏斜阳暖照 + 暗墨微澜倒影静水池（扩波水纹与暖灯倒影）
    /// + 错落石阶禅庭与朱漆双柱鸟居 + 轻晃浮灯与随风飘落红枫叶。
    /// </summary>
    public sealed class AutumnToriiDemo : MotifDemoBase
    {
        const string PondShader = "CheckersBrawl/PixelMirrorPond";

        readonly List<MotifLabMeshUtil.BillboardParticle> _leaves = new List<MotifLabMeshUtil.BillboardParticle>(44);
        readonly List<Vector3> _verts = new List<Vector3>(176);
        readonly List<Color32> _colors = new List<Color32>(176);
        readonly List<int> _tris = new List<int>(264);
        readonly List<(Transform T, Vector3 Home, float Phase)> _lanterns = new List<(Transform, Vector3, float)>(4);

        Mesh _leafMesh;
        float _breezeBoost;

        public override string Id => "autumn-torii";

        public override MotifAtmosphere Atmosphere => new MotifAtmosphere
        {
            BackgroundColor = Hex("#221220"),
            AmbientColor = Hex("#4B2A3A"),
            SunColor = Hex("#FFAE62"),
            SunIntensity = 1.22f,
            SunEuler = new Vector3(34f, 128f, 0f),
            CastShadows = true,
            ShadowStrength = 0.78f,
            UseCloudShadow = false,
            DefaultFocus = new Vector3(-0.2f, 1.35f, 0.2f),
            DefaultYaw = 0f,
            OrbitSpanXZ = 16.5f,
        };

        protected override void OnBuild()
        {
            _leaves.Clear();
            _lanterns.Clear();
            _breezeBoost = 0f;

            // 1. 暮色暗墨微澜倒影池（全 360° 地面平铺，y = -0.35m）
            Material pondMat = MotifLabMeshUtil.LoadShaderMaterial(PondShader, "Autumn_PondMat", CreatedAssets);
            if (pondMat != null)
                pondMat.SetFloat(MaterialProps.NoOutline, 1f);
            Mesh pondMesh = MotifLabMeshUtil.BuildHorizontalPlaneMesh("AutumnPond_Mesh", 80f, 80f);
            MotifLabMeshUtil.SpawnMeshObject(Root, "TwilightPond", pondMesh, pondMat,
                new Vector3(0f, -0.35f, 0f), Quaternion.identity, CreatedAssets,
                castShadows: false, receiveShadows: false);

            // 2. 材质：暮色玄石庭台、浅米石板、朱漆木柱、深檐瓦、暖黄纸灯芯
            Material slateMat = MakeToonMat("Autumn_Slate", "#3C3846", 4f,
                PixelartMaterialFactory.CreaseModeDarken, PixelartMaterialFactory.OutlinePriorityGround);
            Material pavingMat = MakeToonMat("Autumn_Paving", "#827874", 4f,
                PixelartMaterialFactory.CreaseModeDarken, PixelartMaterialFactory.OutlinePriorityGround);
            Material vermilionMat = MakeToonMat("Autumn_Vermilion", "#D63626", 4f,
                PixelartMaterialFactory.CreaseModeDarken, PixelartMaterialFactory.OutlinePriorityDefault);
            Material darkTimberMat = MakeToonMat("Autumn_Timber", "#231B20", 3f,
                PixelartMaterialFactory.CreaseModeBrighten, PixelartMaterialFactory.OutlinePriorityDefault);
            Material lanternGlowMat = MakeToonMat("Autumn_LanternCore", "#FFC64A", 2f,
                PixelartMaterialFactory.CreaseModeBrighten, PixelartMaterialFactory.OutlinePriorityDefault);

            // 3. 高低错落庭院石岛（无坡道，隔水相望）
            // 主庭院高台 (-1.8, 1.2), topY = 0.65m
            AddChamferPlatform("Garden_MainSlate", new Vector3(-1.8f, 0f, 1.2f), 0.55f, 6.8f, 5.8f, 1.10f, 0.24f, slateMat);
            AddChamferPlatform("Garden_MainTop", new Vector3(-1.8f, 0f, 1.2f), 0.65f, 6.0f, 5.0f, 0.10f, 0.04f, pavingMat);

            // 隔水低石台 (4.4, -3.0), topY = 0.25m（与主台留出充裕水距，零穿模）
            AddChamferPlatform("Garden_FrontSlate", new Vector3(4.4f, 0f, -3.0f), 0.17f, 4.2f, 3.8f, 0.72f, 0.20f, slateMat);
            AddChamferPlatform("Garden_FrontTop", new Vector3(4.4f, 0f, -3.0f), 0.25f, 3.6f, 3.2f, 0.08f, 0.04f, pavingMat);

            // 4. 朱漆鸟居门廊（严密坐在主庭院 y=0.65 石柱础之上，圆柱穿插处分件拼合无重叠）
            BuildToriiGate(new Vector3(-1.8f, 0.65f, 1.6f), 42f, slateMat, vermilionMat, darkTimberMat);

            // 5. 古典石灯笼座 + 两盏停在开阔水面上的轻晃浮灯（远离石台边沿，零贴靠穿模）
            SpawnStoneLantern("StoneLantern_West", new Vector3(-4.1f, 0.65f, -0.4f), slateMat, lanternGlowMat);
            SpawnStoneLantern("StoneLantern_East", new Vector3( 5.0f, 0.25f, -3.6f), slateMat, lanternGlowMat);
            SpawnFloatingLantern("FloatLantern_A", new Vector3(-4.6f, -0.25f, -3.5f), 0.0f, darkTimberMat, lanternGlowMat);
            SpawnFloatingLantern("FloatLantern_B", new Vector3( 2.4f, -0.25f,  4.4f), 1.9f, darkTimberMat, lanternGlowMat);

            // 6. 飘落红金枫叶粒子
            _leafMesh = MotifLabMeshUtil.CreateParticleMesh(Root, "AutumnMapleLeaves", CreatedAssets);
            var rng = new System.Random(20261211);
            for (int i = 0; i < 40; i++)
            {
                bool red = rng.NextDouble() < 0.62;
                _leaves.Add(new MotifLabMeshUtil.BillboardParticle
                {
                    Origin = new Vector3((float)(rng.NextDouble() - 0.5) * 14f, 6.2f, (float)(rng.NextDouble() - 0.5) * 12f),
                    Velocity = new Vector3(0.75f, -(0.85f + (float)rng.NextDouble() * 0.5f), -0.45f),
                    Period = 4.0f + (float)rng.NextDouble() * 2.4f,
                    Phase = (float)rng.NextDouble() * 5.0f,
                    DriftAmp = 0.45f + (float)rng.NextDouble() * 0.40f,
                    WidthPixels = 3f,
                    HeightPixels = 2f,
                    Color = red ? new Color32(228, 62, 36, 245) : new Color32(248, 168, 44, 245),
                });
            }
        }

        void BuildToriiGate(Vector3 basePos, float yawDeg, Material stoneMat, Material redMat, Material roofMat)
        {
            var holder = new GameObject("VermilionTorii");
            holder.transform.SetParent(Root, false);
            holder.transform.localPosition = basePos;
            holder.transform.localRotation = Quaternion.Euler(0f, yawDeg, 0f);

            // 石质柱础（0.0 .. 0.36m）
            var plinthBuf = new MeshBuffers();
            MotifLabMath.AddChamferedSlab(plinthBuf, new Vector3(-1.35f, 0f, 0f), 0.36f, 0.72f, 0.72f, 0.36f, 0.06f);
            MotifLabMath.AddChamferedSlab(plinthBuf, new Vector3( 1.35f, 0f, 0f), 0.36f, 0.72f, 0.72f, 0.36f, 0.06f);
            MotifLabMeshUtil.SpawnMeshObject(holder.transform, "Torii_Plinths",
                MotifLabMeshUtil.BuildMesh("Torii_Plinths_Mesh", plinthBuf), stoneMat,
                Vector3.zero, Quaternion.identity, CreatedAssets);

            // 朱红双立柱（从 0.36 升至下横梁 3.45m）+ 下贯木横梁
            var redBuf = new MeshBuffers();
            MotifLabMath.AddPrism(redBuf, new Vector3(-1.35f, 0f, 0f), 0.36f, 3.45f, 0.24f, 8, 0f, 0.92f);
            MotifLabMath.AddPrism(redBuf, new Vector3( 1.35f, 0f, 0f), 0.36f, 3.45f, 0.24f, 8, 0f, 0.92f);
            MotifLabMath.AddChamferedSlab(redBuf, Vector3.zero, 2.90f, 3.85f, 0.28f, 0.26f, 0.04f);
            MotifLabMath.AddChamferedSlab(redBuf, Vector3.zero, 3.70f, 4.45f, 0.44f, 0.25f, 0.05f);
            MotifLabMeshUtil.SpawnMeshObject(holder.transform, "Torii_Timber",
                MotifLabMeshUtil.BuildMesh("Torii_Timber_Mesh", redBuf), redMat,
                Vector3.zero, Quaternion.identity, CreatedAssets);

            // 深黛顶檐帽梁（3.70 .. 4.02m 压顶，两边略带翼翘造型）
            var capBuf = new MeshBuffers();
            MotifLabMath.AddChamferedSlab(capBuf, Vector3.zero, 3.98f, 4.90f, 0.56f, 0.28f, 0.08f);
            MotifLabMeshUtil.SpawnMeshObject(holder.transform, "Torii_Cap",
                MotifLabMeshUtil.BuildMesh("Torii_Cap_Mesh", capBuf), roofMat,
                Vector3.zero, Quaternion.identity, CreatedAssets);
        }

        void SpawnStoneLantern(string name, Vector3 footPos, Material stoneMat, Material glowMat)
        {
            var holder = new GameObject(name);
            holder.transform.SetParent(Root, false);
            holder.transform.localPosition = footPos;

            var bodyBuf = new MeshBuffers();
            MotifLabMath.AddChamferedSlab(bodyBuf, Vector3.zero, 0.22f, 0.70f, 0.70f, 0.22f, 0.04f);
            MotifLabMath.AddChamferedSlab(bodyBuf, Vector3.zero, 0.96f, 0.32f, 0.32f, 0.74f, 0.04f);
            MotifLabMath.AddChamferedSlab(bodyBuf, Vector3.zero, 1.56f, 0.76f, 0.76f, 0.22f, 0.08f);
            MotifLabMeshUtil.SpawnMeshObject(holder.transform, "Stone",
                MotifLabMeshUtil.BuildMesh(name + "_Stone", bodyBuf), stoneMat,
                Vector3.zero, Quaternion.identity, CreatedAssets);

            var fireBuf = new MeshBuffers();
            MotifLabMath.AddChamferedSlab(fireBuf, Vector3.zero, 1.34f, 0.42f, 0.42f, 0.38f, 0.04f);
            MotifLabMeshUtil.SpawnMeshObject(holder.transform, "FireBox",
                MotifLabMeshUtil.BuildMesh(name + "_Glow", fireBuf), glowMat,
                Vector3.zero, Quaternion.identity, CreatedAssets);
        }

        void SpawnFloatingLantern(string name, Vector3 homePos, float phase, Material rimMat, Material glowMat)
        {
            var holder = new GameObject(name);
            holder.transform.SetParent(Root, false);
            holder.transform.localPosition = homePos;

            var baseBuf = new MeshBuffers();
            MotifLabMath.AddChamferedSlab(baseBuf, Vector3.zero, 0.12f, 0.78f, 0.78f, 0.12f, 0.04f);
            MotifLabMeshUtil.SpawnMeshObject(holder.transform, "WoodTray",
                MotifLabMeshUtil.BuildMesh(name + "_Tray", baseBuf), rimMat,
                Vector3.zero, Quaternion.identity, CreatedAssets);

            var paperBuf = new MeshBuffers();
            MotifLabMath.AddChamferedSlab(paperBuf, Vector3.zero, 0.64f, 0.50f, 0.50f, 0.52f, 0.04f);
            MotifLabMeshUtil.SpawnMeshObject(holder.transform, "PaperShade",
                MotifLabMeshUtil.BuildMesh(name + "_Shade", paperBuf), glowMat,
                Vector3.zero, Quaternion.identity, CreatedAssets);

            _lanterns.Add((holder.transform, homePos, phase));
        }

        public override void Step(float simTime, float deltaTime)
        {
            _breezeBoost = Mathf.Max(0f, _breezeBoost - deltaTime * 1.2f);
            for (int i = 0; i < _lanterns.Count; i++)
            {
                var (tr, home, ph) = _lanterns[i];
                if (tr == null) continue;
                tr.localPosition = new Vector3(
                    home.x + Mathf.Sin(simTime * 0.9f + ph) * 0.18f,
                    home.y + Mathf.Sin(simTime * 1.8f + ph) * 0.04f,
                    home.z + Mathf.Cos(simTime * 0.75f + ph) * 0.14f);
                tr.localRotation = Quaternion.Euler(0f, 20f + Mathf.Sin(simTime * 0.6f + ph) * 12f, 0f);
            }

            MotifLabMeshUtil.UpdateBillboardParticles(
                _leafMesh, _leaves, _verts, _colors, _tris,
                CameraTransform, simTime * (1f + _breezeBoost * 0.8f), tiltStretchDeg: -18f);
        }

        public override void TriggerAction() => _breezeBoost = 1.0f;
        public override void ResetState() => _breezeBoost = 0f;
    }
}
