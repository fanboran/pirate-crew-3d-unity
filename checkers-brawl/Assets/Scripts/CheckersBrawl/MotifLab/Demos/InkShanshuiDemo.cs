using CheckersBrawl.Rendering.Pixelart;
using CheckersBrawl.SceneArt;
using UnityEngine;
using MaterialProps = CheckersBrawl.Rendering.RenderGlobals.MaterialProps;

namespace CheckersBrawl.MotifLab.Demos
{
    /// <summary>
    /// 水墨丹青意境：
    /// 宣纸留白背景 + 斧劈皴水墨喀斯特孤峰与三层文人观台 + 唯一朱砂印章亭阁点缀
    /// + 穿梭于山腰之间的双层流动水墨云雾带。
    /// </summary>
    public sealed class InkShanshuiDemo : MotifDemoBase
    {
        const string InkShader = "CheckersBrawl/PixelInkWash";
        const string MistShader = "CheckersBrawl/PixelInkMist";

        static readonly int SealFactorId = Shader.PropertyToID("_SealFactor");
        static readonly int ScrollSpeedId = Shader.PropertyToID("_ScrollSpeed");
        static readonly int OpacityId = Shader.PropertyToID("_Opacity");

        Material _mistMatLow;
        Material _mistMatHigh;
        float _windBoost;

        public override string Id => "ink-shanshui";

        public override MotifAtmosphere Atmosphere => new MotifAtmosphere
        {
            BackgroundColor = Hex("#EDE6D6"),
            AmbientColor = Hex("#8A8882"),
            SunColor = Hex("#FFFDF6"),
            SunIntensity = 1.05f,
            SunEuler = new Vector3(46f, 134f, 0f),
            CastShadows = true,
            ShadowStrength = 0.58f,
            UseCloudShadow = false,
            DefaultFocus = new Vector3(0f, 1.45f, 0f),
            DefaultYaw = 0f,
            OrbitSpanXZ = 17f,
        };

        protected override void OnBuild()
        {
            _windBoost = 0f;

            Material inkCliffMat = MotifLabMeshUtil.LoadShaderMaterial(InkShader, "Ink_CliffMat", CreatedAssets);
            if (inkCliffMat != null)
            {
                inkCliffMat.SetFloat(SealFactorId, 0f);
                inkCliffMat.SetFloat(MaterialProps.OutlinePriority, PixelartMaterialFactory.OutlinePriorityGround);
            }
            Material sealRedMat = MotifLabMeshUtil.LoadShaderMaterial(InkShader, "Ink_SealRedMat", CreatedAssets);
            if (sealRedMat != null)
            {
                sealRedMat.SetFloat(SealFactorId, 1f);
                sealRedMat.SetFloat(MaterialProps.OutlinePriority, PixelartMaterialFactory.OutlinePriorityDefault);
            }

            // 1. 三座错落高差的水墨山台与喀斯特孤峰群（非六棱柱：5 棱斜削峭峰 + 平阔石观台）
            // 主高峰（后左，y = 2.60m + 尖峰 4.45m）
            BuildKarstMountain("Mountain_HighWest", new Vector3(-3.3f, 0f, 2.3f), -1.6f, 2.60f, 2.65f, 32f, inkCliffMat);
            SpawnTaperedPeak("Peak_NorthCrag", new Vector3(-4.1f, 2.60f, 3.0f), 2.15f, 1.05f, 18f, inkCliffMat);

            // 中层观亭峰（中右，y = 1.55m，立朱砂点缀观云方亭）
            BuildKarstMountain("Mountain_MidEast", new Vector3(2.9f, 0f, 0.4f), -1.6f, 1.55f, 2.35f, 75f, inkCliffMat);
            BuildScholarPavilion(new Vector3(3.1f, 1.55f, 0.6f), inkCliffMat, sealRedMat);

            // 前低孤崖石台（前中，y = 0.30m）
            BuildKarstMountain("Mountain_LowFront", new Vector3(-0.3f, 0f, -2.9f), -1.6f, 0.30f, 2.10f, 14f, inkCliffMat);
            SpawnTaperedPeak("Peak_SouthCrag", new Vector3(-1.3f, 0.30f, -3.3f), 1.45f, 0.62f, 44f, inkCliffMat);

            // 2. 双层穿梭山腰的流动水墨云雾带（低层 y = -0.25m、中层 y = 0.95m）
            _mistMatLow = MotifLabMeshUtil.LoadShaderMaterial(MistShader, "Ink_MistLowMat", CreatedAssets);
            if (_mistMatLow != null)
            {
                _mistMatLow.SetFloat(ScrollSpeedId, 0.55f);
                _mistMatLow.SetFloat(OpacityId, 0.82f);
            }
            Mesh mistPlaneLow = MotifLabMeshUtil.BuildHorizontalPlaneMesh("InkMistLow_Mesh", 46f, 46f);
            CreatedAssets.Add(mistPlaneLow);
            MotifLabMeshUtil.SpawnMeshObject(Root, "InkMistLower", mistPlaneLow, _mistMatLow,
                new Vector3(0f, -0.25f, 0f), Quaternion.identity, CreatedAssets, castShadows: false, receiveShadows: false);

            _mistMatHigh = MotifLabMeshUtil.LoadShaderMaterial(MistShader, "Ink_MistHighMat", CreatedAssets);
            if (_mistMatHigh != null)
            {
                _mistMatHigh.SetFloat(ScrollSpeedId, 0.85f);
                _mistMatHigh.SetFloat(OpacityId, 0.48f);
            }
            Mesh mistPlaneHigh = MotifLabMeshUtil.BuildHorizontalPlaneMesh("InkMistHigh_Mesh", 42f, 42f);
            CreatedAssets.Add(mistPlaneHigh);
            MotifLabMeshUtil.SpawnMeshObject(Root, "InkMistMid", mistPlaneHigh, _mistMatHigh,
                new Vector3(0f, 0.95f, 0f), Quaternion.identity, CreatedAssets, castShadows: false, receiveShadows: false);
        }

        void BuildKarstMountain(string name, Vector3 xz, float baseY, float topY, float radius, float yawDeg, Material mat)
        {
            var buf = new MeshBuffers();
            // 崖身微收分（底部略宽于台顶，体现山崖扎根）
            MotifLabMath.AddPrism(buf, xz, baseY, topY - 0.25f, radius * 1.15f, 5, yawDeg, 0.86f);
            MotifLabMath.AddChamferedSlab(buf, xz, topY, radius * 1.45f, radius * 1.35f, 0.28f, 0.08f);
            MotifLabMeshUtil.SpawnMeshObject(Root, name,
                MotifLabMeshUtil.BuildMesh(name + "_Mesh", buf), mat,
                Vector3.zero, Quaternion.identity, CreatedAssets);
        }

        void SpawnTaperedPeak(string name, Vector3 footPos, float height, float radius, float yawDeg, Material mat)
        {
            var buf = new MeshBuffers();
            MotifLabMath.AddPrism(buf, Vector3.zero, 0f, height, radius, 5, yawDeg, 0.16f);
            MotifLabMeshUtil.SpawnMeshObject(Root, name,
                MotifLabMeshUtil.BuildMesh(name + "_Mesh", buf), mat,
                footPos, Quaternion.identity, CreatedAssets);
        }

        void BuildScholarPavilion(Vector3 basePos, Material inkMat, Material sealRedMat)
        {
            var holder = new GameObject("ScholarPavilion");
            holder.transform.SetParent(Root, false);
            holder.transform.localPosition = basePos;

            // 四柱墨石小亭柱（严格垂直落在 1.55m 台面，不穿屋檐）
            var postBuf = new MeshBuffers();
            float r = 0.62f;
            MotifLabMath.AddChamferedSlab(postBuf, new Vector3(-r, 0f, -r), 1.10f, 0.16f, 0.16f, 1.10f, 0.02f);
            MotifLabMath.AddChamferedSlab(postBuf, new Vector3( r, 0f, -r), 1.10f, 0.16f, 0.16f, 1.10f, 0.02f);
            MotifLabMath.AddChamferedSlab(postBuf, new Vector3(-r, 0f,  r), 1.10f, 0.16f, 0.16f, 1.10f, 0.02f);
            MotifLabMath.AddChamferedSlab(postBuf, new Vector3( r, 0f,  r), 1.10f, 0.16f, 0.16f, 1.10f, 0.02f);
            MotifLabMeshUtil.SpawnMeshObject(holder.transform, "Posts",
                MotifLabMeshUtil.BuildMesh("ScholarPosts_Mesh", postBuf), sealRedMat,
                Vector3.zero, Quaternion.identity, CreatedAssets);

            // 双层飞檐亭顶（botY = 1.10 严密坐于四柱顶端）
            var roofBuf = new MeshBuffers();
            MotifLabMath.AddPrism(roofBuf, Vector3.zero, 1.10f, 1.48f, 1.25f, 4, 45f, 0.55f);
            MotifLabMath.AddPrism(roofBuf, Vector3.zero, 1.48f, 1.92f, 0.72f, 4, 45f, 0.08f);
            MotifLabMeshUtil.SpawnMeshObject(holder.transform, "Roof",
                MotifLabMeshUtil.BuildMesh("ScholarRoof_Mesh", roofBuf), inkMat,
                Vector3.zero, Quaternion.identity, CreatedAssets);
        }

        public override void Step(float simTime, float deltaTime)
        {
            _windBoost = Mathf.Max(0f, _windBoost - deltaTime * 1.1f);
            if (_mistMatLow != null)
                _mistMatLow.SetFloat(ScrollSpeedId, 0.55f + _windBoost * 0.9f);
            if (_mistMatHigh != null)
                _mistMatHigh.SetFloat(ScrollSpeedId, 0.85f + _windBoost * 1.1f);
        }

        public override void TriggerAction() => _windBoost = 1.0f;
        public override void ResetState() => _windBoost = 0f;
    }
}
