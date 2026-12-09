using CheckersBrawl.Rendering.Pixelart;
using CheckersBrawl.SceneArt;
using UnityEngine;
using MaterialProps = CheckersBrawl.Rendering.RenderGlobals.MaterialProps;

namespace CheckersBrawl.MotifLab.Demos
{
    /// <summary>
    /// 立体折纸绘本：
    /// 暖米手绘卡纸肌理 + 屏幕空间半调网点与排线漫画阴影
    /// + 错层折纸山峦岛台、折纸风车转动与手工作坊红蓝棋子。
    /// </summary>
    public sealed class OrigamiPopDemo : MotifDemoBase
    {
        const string PaperShader = "CheckersBrawl/PixelPaperCraft";

        static readonly int MidColorId = Shader.PropertyToID("_MidColor");
        static readonly int ShadeColorId = Shader.PropertyToID("_ShadeColor");
        static readonly int FiberColorId = Shader.PropertyToID("_FiberColor");

        Transform _pinwheelA;
        Transform _pinwheelB;
        float _spinBoost;

        public override string Id => "origami-pop";

        public override MotifAtmosphere Atmosphere => new MotifAtmosphere
        {
            BackgroundColor = Hex("#F5E7CE"),
            AmbientColor = Hex("#8A7A68"),
            SunColor = Hex("#FFFBF0"),
            SunIntensity = 1.15f,
            SunEuler = new Vector3(54f, 136f, 0f),
            CastShadows = true,
            ShadowStrength = 0.62f,
            UseCloudShadow = false,
            DefaultFocus = new Vector3(0f, 1.35f, 0f),
            DefaultYaw = 0f,
            OrbitSpanXZ = 16.5f,
        };

        protected override void OnBuild()
        {
            _spinBoost = 0f;

            Material kraftMat = MakePaperMat("Paper_Kraft", "#DFBE92", "#C49E6E", "#9C7850", "#EFE0C4");
            Material sageMat = MakePaperMat("Paper_Sage", "#9BD4AE", "#78B890", "#508C6A", "#CBEED6");
            Material coralMat = MakePaperMat("Paper_Coral", "#F58E7C", "#D66C5A", "#A84A3E", "#FFC4B8");
            Material butterMat = MakePaperMat("Paper_Butter", "#FAD972", "#DFB64C", "#AF872C", "#FFF0B8");
            Material skyBlueMat = MakePaperMat("Paper_SkyBlue", "#7EC5EC", "#58A0CE", "#3A74A0", "#CBEBFF");

            // 1. 牛皮卡纸硬盒底座（两级折纸台阶，互不穿插）
            AddChamferPlatform("Paper_BaseBoard", Vector3.zero, 0.00f, 11.8f, 9.6f, 0.65f, 0.12f, kraftMat);

            // 左低粉彩草原台与右高珊瑚台（各自留足间隙，不与前侧折纸拱门碰触）
            AddChamferPlatform("Paper_SageTerrace", new Vector3(-3.0f, 0f, 0.4f), 0.55f, 4.4f, 5.0f, 0.55f, 0.10f, sageMat);
            AddChamferPlatform("Paper_CoralPlateau", new Vector3(2.9f, 0f, 1.1f), 1.65f, 4.4f, 4.8f, 1.65f, 0.12f, coralMat);

            // 2. 折纸三角山峰群
            SpawnOrigamiPeak("OrigamiPeak_A", new Vector3(-3.5f, 0.55f, 2.0f), 2.25f, 1.05f, 25f, skyBlueMat);
            SpawnOrigamiPeak("OrigamiPeak_B", new Vector3(-1.9f, 0.55f, 2.1f), 1.55f, 0.78f, 55f, butterMat);
            SpawnOrigamiPeak("OrigamiPeak_C", new Vector3( 3.9f, 1.65f, 2.5f), 2.05f, 0.98f, 15f, skyBlueMat);

            // 3. 折叠手风琴拱门（独处开阔前区，距左右高台 >= 1.2m，零穿模）
            BuildAccordionArch(new Vector3(0.0f, 0.0f, -3.6f), coralMat, butterMat);

            // 4. 两座旋转彩色折纸风车
            _pinwheelA = SpawnPinwheel("Pinwheel_West", new Vector3(-4.5f, 0.55f, -1.3f), 1.95f, kraftMat, coralMat, butterMat);
            _pinwheelB = SpawnPinwheel("Pinwheel_East", new Vector3( 4.3f, 1.65f, -0.5f), 1.85f, kraftMat, skyBlueMat, butterMat);

            // 5. 红蓝对峙棋子
            MotifLabMeshUtil.SpawnCrewProxy(Root, "Paper_CrewBlue", isRedTeam: false,
                new Vector3(-2.6f, 0.55f, -0.5f), 90f, CreatedAssets);
            MotifLabMeshUtil.SpawnCrewProxy(Root, "Paper_CrewRed", isRedTeam: true,
                new Vector3( 2.3f, 1.65f,  0.6f), -90f, CreatedAssets);
        }

        void SpawnOrigamiPeak(string name, Vector3 footPos, float height, float radius, float yawDeg, Material mat)
        {
            var buf = new MeshBuffers();
            MotifLabMath.AddPrism(buf, Vector3.zero, 0f, height, radius, 4, yawDeg, 0.04f);
            MotifLabMeshUtil.SpawnMeshObject(Root, name,
                MotifLabMeshUtil.BuildMesh(name + "_Mesh", buf), mat,
                footPos, Quaternion.identity, CreatedAssets);
        }

        void BuildAccordionArch(Vector3 centerXZ, Material matA, Material matB)
        {
            var legBuf = new MeshBuffers();
            MotifLabMath.AddChamferedSlab(legBuf, new Vector3(-1.05f, 0f, 0f), 1.45f, 0.44f, 0.52f, 1.45f, 0.03f);
            MotifLabMath.AddChamferedSlab(legBuf, new Vector3( 1.05f, 0f, 0f), 1.45f, 0.44f, 0.52f, 1.45f, 0.03f);
            MotifLabMeshUtil.SpawnMeshObject(Root, "PaperArch_Piers",
                MotifLabMeshUtil.BuildMesh("PaperArch_Piers_Mesh", legBuf), matA,
                centerXZ, Quaternion.identity, CreatedAssets);

            var spanBuf = new MeshBuffers();
            MotifLabMath.AddChamferedSlab(spanBuf, Vector3.zero, 1.85f, 2.75f, 0.60f, 0.40f, 0.04f);
            MotifLabMeshUtil.SpawnMeshObject(Root, "PaperArch_Top",
                MotifLabMeshUtil.BuildMesh("PaperArch_Top_Mesh", spanBuf), matB,
                centerXZ, Quaternion.identity, CreatedAssets);
        }

        Transform SpawnPinwheel(string name, Vector3 footPos, float poleH, Material poleMat, Material bladeMatA, Material bladeMatB)
        {
            var poleBuf = new MeshBuffers();
            MotifLabMath.AddChamferedSlab(poleBuf, Vector3.zero, poleH, 0.16f, 0.16f, poleH, 0.02f);
            MotifLabMeshUtil.SpawnMeshObject(Root, name + "_Pole",
                MotifLabMeshUtil.BuildMesh(name + "_PoleMesh", poleBuf), poleMat,
                footPos, Quaternion.identity, CreatedAssets);

            var hub = new GameObject(name + "_Hub");
            hub.transform.SetParent(Root, false);
            hub.transform.localPosition = footPos + new Vector3(0.18f, poleH - 0.12f, -0.18f);
            hub.transform.localRotation = Quaternion.Euler(0f, -45f, 0f);

            var b1 = new MeshBuffers();
            MotifLabMath.AddChamferedSlab(b1, new Vector3( 0.42f, 0.08f, 0f), 0.16f, 0.72f, 0.08f, 0.30f, 0.02f);
            MotifLabMath.AddChamferedSlab(b1, new Vector3(-0.42f,-0.08f, 0f), 0.14f, 0.72f, 0.08f, 0.30f, 0.02f);
            MotifLabMeshUtil.SpawnMeshObject(hub.transform, "BladesA",
                MotifLabMeshUtil.BuildMesh(name + "_BladesAMesh", b1), bladeMatA,
                Vector3.zero, Quaternion.identity, CreatedAssets);

            var b2 = new MeshBuffers();
            MotifLabMath.AddChamferedSlab(b2, new Vector3(-0.08f, 0.42f, 0f), 0.36f, 0.30f, 0.08f, 0.72f, 0.02f);
            MotifLabMath.AddChamferedSlab(b2, new Vector3( 0.08f,-0.42f, 0f), 0.36f, 0.30f, 0.08f, 0.72f, 0.02f);
            MotifLabMeshUtil.SpawnMeshObject(hub.transform, "BladesB",
                MotifLabMeshUtil.BuildMesh(name + "_BladesBMesh", b2), bladeMatB,
                Vector3.zero, Quaternion.identity, CreatedAssets);

            return hub.transform;
        }

        Material MakePaperMat(string name, string litHex, string midHex, string shadeHex, string fiberHex)
        {
            Material mat = MotifLabMeshUtil.LoadShaderMaterial(PaperShader, name, CreatedAssets);
            if (mat != null)
            {
                mat.SetColor(MaterialProps.BaseColor, Hex(litHex));
                mat.SetColor(MidColorId, Hex(midHex));
                mat.SetColor(ShadeColorId, Hex(shadeHex));
                mat.SetColor(FiberColorId, Hex(fiberHex));
                mat.SetFloat(MaterialProps.OutlinePriority, PixelartMaterialFactory.OutlinePriorityDefault);
                mat.SetFloat(MaterialProps.CreaseMode, PixelartMaterialFactory.CreaseModeDarken);
            }
            return mat;
        }

        public override void Step(float simTime, float deltaTime)
        {
            _spinBoost = Mathf.Max(0f, _spinBoost - deltaTime * 1.4f);
            float ang = simTime * (95f + _spinBoost * 180f);
            if (_pinwheelA != null)
                _pinwheelA.localRotation = Quaternion.Euler(0f, -45f, ang);
            if (_pinwheelB != null)
                _pinwheelB.localRotation = Quaternion.Euler(0f, -45f, -ang * 1.15f);
        }

        public override void TriggerAction() => _spinBoost = 1.0f;
        public override void ResetState() => _spinBoost = 0f;
    }
}
