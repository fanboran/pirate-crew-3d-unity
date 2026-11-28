// WaterLabSetup 的 地形网格与沙面材质真值 分片。
// 入口与契约见 WaterLabSetup.cs。
// 本文件只含搬运成员，逻辑未改。

using UnityEditor;
using UnityEngine;
using PirateCrew.WaterLab;

namespace PirateCrew.EditorTools
{
    public static partial class WaterLabSetup
    {
        /// <summary>地形渲染网格每轴段数——**仅程序剖面回退用**；ReplicaMode 下网格
        /// 直接从快照 256² 出（见 CreateTerrain）。回退 512 段在 30 m 域上 = 5.86 cm/顶点，
        /// 恰为模拟地形格距（GroundCells=1024 的 2 倍距），不再有"取一半分辨率"的省略。</summary>
        const int TerrainSegments = 512;

        static void CreateTerrain()
        {
            // ReplicaMode：顶点直接从快照 256² 出（格角栅格 257² 覆盖全域，边缘半格
            // clamp 延伸），高度 = groundHeight 世界 Y 原值（TerrainHeight 已委托采样器）；
            // 回退：程序剖面 512 段。
            int segments = ReplicaMode ? WaterLabReplicaSnapshot.Resolution : TerrainSegments;
            var mesh = new Mesh { name = "WaterLabTerrain" };
            mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            int verts = segments + 1;
            float step = WaterLabRules.DomainSize / segments;

            var vertices = new Vector3[verts * verts];
            for (int z = 0; z < verts; z++)
            {
                for (int x = 0; x < verts; x++)
                {
                    float wx = -WaterLabRules.DomainSize * 0.5f + x * step;
                    float wz = -WaterLabRules.DomainSize * 0.5f + z * step;
                    vertices[x + z * verts] = new Vector3(wx, WaterLabRules.TerrainHeight(wx, wz), wz);
                }
            }

            var triangles = new int[segments * segments * 6];
            int t = 0;
            for (int z = 0; z < segments; z++)
            {
                for (int x = 0; x < segments; x++)
                {
                    int i0 = x + z * verts;
                    int i1 = i0 + 1;
                    int i2 = i0 + verts;
                    int i3 = i2 + 1;
                    triangles[t++] = i0; triangles[t++] = i2; triangles[t++] = i1;
                    triangles[t++] = i1; triangles[t++] = i2; triangles[t++] = i3;
                }
            }

            mesh.vertices = vertices;
            mesh.triangles = triangles;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            var go = new GameObject("Terrain");
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var sandMat = LoadOrCreateMaterial("WaterLab_Sand", ShaderPathSand);
            ApplySandReplicaValues(sandMat); // I2：焦散真身 + Carbonate 预设 + 沙噪声真图
            // 深水沙变体**关闭**（K 流闭案：原作主菜单帧 bg max=1.79、>2.5 占 0.00%，
            // 数学排除激活；r99c 凭帧色带开启系误判——浅青带实为 σ 吸收正身。将来启用
            // 须先补 VS 段第一手公式的 σ-bake 因子）。
            go.AddComponent<MeshRenderer>().sharedMaterial = sandMat;
            Debug.Log($"[WaterLabSetup] 地形网格：{(ReplicaMode ? "快照 256² 直出" : "程序剖面")}，"
                + $"{verts * verts} 顶点 / {segments} 段");
        }

        /// <summary>
        /// 沙/礁石统一的显示链曝光因子（与 shader 默认值同源；此处显式下发是因为
        /// <see cref="LoadOrCreateMaterial"/> 只在资产不存在时取 shader 默认值——
        /// 改了 shader 默认值而不回填，已存在的 .mat 会一直留着旧数）。
        /// 【1.08】环境项抬到 (0.18,0.20,0.22) 补原作 GI 的暗部亮度后，受光核略增；
        /// 同步把曝光从 1.20 压到 1.08，保持参考受光干沙 (253,229,169) 同亮度。
        /// </summary>
        const float LightScale = 1.00f;

        /// <summary>
        /// 沙面材质复刻值（I2，真值单源）：全部为 D 流第一手真值，逐条带出处；重建时全量
        /// 下发，.mat 旧值残留不生效（D 表§4.2：原作运行时同样用预设覆写材质）。
        /// 颜色一律 Vector 下发——Linear 工程的 Color 属性会被 sRGB→线性再压一次
        /// （交接§6 陷阱），预设的 linear 序列化值必须原样直达 shader。
        /// </summary>
        static void ApplySandReplicaValues(Material m)
        {
            // 【Carbonate 预设三色】D 表§4.2 从 Refs 裸字节恢复（主菜单 = SandType.Carbonate：
            // Sand 材质序列化 sandColor 与 type0.color 逐位相同）。旧 _DrySandColor=(1.0,0.92,0.69)
            // 头图反定与「湿/干只暗 2–13%」定标依据一并作废（湿/干比真值 ≈0.85/0.86/0.89）。
            m.SetVector("_SandColorDry", SandColorDry);     // cb0[127] = 预设 color
            m.SetVector("_SandColorWet", SandColorWet);     // cb0[129] = 预设 wetColor
            m.SetVector("_SandColorThird", SandColorThird); // cb0[130] = 预设 color2（水侧场×20 混入）
            // 太阳色（L3-sand 分解③：全仓此前零下发，.mat 残留 level0 待机态 (1,0.971,0.940)
            // 使 G/B 偏亮 +3.2%/+7.8%）。真值 cb0[125] = t=1/3 运行时（R2 实读，跨 Lit_* 同值）
            m.SetVector("_SunTint", new Vector4(1f, 0.940429f, 0.872353f, 1f));
            // 【水色】Water 材质序列化 waterColor（materials-dump.txt / 交接§3 台账）
            // ——深水沙变体 o3 的 4× 目标色（σ≡0，见 shader 深水段）。
            m.SetVector("_WaterColor", SandWaterColor);
            // 焦散真身（原作 Caustics Texture3D）与沙噪声 1024²（原作 Lit_Sand t3）。
            // 构建失败返回 null = 槽落空：焦散被淹没门控自然置 0、相位退化为常量，
            // 场景仍可装配（不阻断重建）。
            m.SetTexture("_CausticsTex", WaterLabCausticsImport.EnsureCausticsAsset());
            m.SetTexture("_WaterLabSandMap", EnsureSandMapAsset());
            m.SetFloat("_LightScale", LightScale);
            m.SetColor("_AmbientColor", AmbientColor);
            // 天光第二方向光（level0 A 级真值，见 CreateLighting）：Vector 下发不走色彩空间
            m.SetVector("_SkyLightDir", new Vector4(0.35f, 0.90f, 0.26f, 0f));
            // cb0[126] 抓帧实测 (0,0,0)：t=1/3 Morning 第二灯（天光/月）贡献为零
            //（cb0[124]=−cb0[123] 方向同轴、色为 0 无实效）——月色 (0.0627,…) 是灯序列化待机态勿用
            m.SetVector("_SkyLightColor", new Vector4(0f, 0f, 0f, 1f));
            // 【I2 删项】_SparkleStrength/_SparkleScale（自造哈希闪沙——原作无独立闪沙，
            // D 表§5-3）；_CausticScale/_CausticGain/_CausticSampleOffset（细节法线散度程序
            // 焦散的旋钮——焦散换真身后强度链全是原作字面量，D 表§2.3 段 C/E）；
            // _GrainStrength/_GrainScale（哈希粒噪——沙噪声真图接入后幅度 0.2、尺度 ×0.3
            // 均为原作字面量，D 表§5-4）；_UnderwaterSandColor（水下色由第三色/深水变体真值承担）。
        }

        // 【Carbonate 预设三色 + 水色】出处：预设三色 = D 表§4.2（Refs 裸字节恢复，
        // linear 序列化值）；水色 = Water 材质序列化 waterColor（materials-dump.txt）。
        // 【L2-sand 裁决改运行时真值（2026-10-27，R 抓帧 draw 2545 cb0[127/129/130]）】
        // 原 Carbonate 预设三色被 DayCycler 的 groundHueVariation=−0.255（menu-state.json）
        // 在运行时偏移成暖黄——预设是底色、不是显示值；我方直用预设曾致全局 B+41
        //（L2-sand 任务 3：预设 B 0.726 vs 运行时 0.485，光照后显示域 +31~43 同量级）。
        static readonly Vector4 SandColorDry   = new Vector4(0.8388f, 0.7605f, 0.4851f, 1f); // cb0[127] t=1/3
        static readonly Vector4 SandColorWet   = new Vector4(0.5854f, 0.5370f, 0.3769f, 1f); // cb0[129]
        static readonly Vector4 SandColorThird = new Vector4(0.6038f, 0.2747f, 0.1384f, 1f); // cb0[130]
        static readonly Vector4 SandWaterColor = new Vector4(0.7835f, 0.9486f, 1.0f, 1f); // cb0[131] t=1/3 运行时（同 WaterLabReplicaGlobals.WaterColor；序列化 0.9603… 是惰性残留）

        /// <summary>
        /// 天光环境项（沙/石共用）。原作 HDR+GI 下暗部由天空 + 沙面反弹补亮；本仓只有
        /// 这一个常数项，取 (0.18,0.20,0.22) 近似合成亮度——旧 (0.08,0.14,0.21) 只保留
        /// 天空色，阴影里的沙红通道过低、发青发死。曝光因子已同步压到 1.08。
        /// </summary>
        static readonly Color AmbientColor = new Color(0.10f, 0.11f, 0.12f);
    }
}
