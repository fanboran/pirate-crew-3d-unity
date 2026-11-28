// WaterLabSetup 的 水面网格与水体材质 分片。
// 入口与契约见 WaterLabSetup.cs。
// 本文件只含搬运成员，逻辑未改。

using UnityEngine;
using PirateCrew.WaterLab;

namespace PirateCrew.EditorTools
{
    public static partial class WaterLabSetup
    {
        /// <summary>水面渲染网格每轴段数：30 m/512 = 5.86 cm/顶点，与水模拟格距一致
        ///（顶点距 = 1 格，η 高度场的每个格都有顶点承接）。</summary>
        const int SurfaceSegments = 512;

        /// <summary>
        /// 散射显示域强度：原作散射色 (0.568,0.357,0) 是 HDR 管线里的文件值，经 tonemap
        /// 压缩后才是参考图里的暖调；本仓 LDR 直出若按 1.0 用，深水 R 通道会比参考高
        /// 4–5 倍（r54 深带 R=67 vs 参考 16）。0.12 按参考深带反定——保留近岸暖散射，
        /// 深水不再泛紫。
        /// </summary>
        const float ScatterStrength = 0.04f;

        /// <summary>
        /// 天空反射标定（原作 PS 步骤 8 是「按菲涅尔混环境色」，环境色依赖原作的
        /// HDR 后处理/GI——本仓没有那一层，用线性/HDR 域的环境色近似）。
        /// 【为什么是 Vector4 而不是 Color】Linear 工程会把 Color 属性按 sRGB→线性再压一次：
        /// 旧 (0,0.2,0.8) 进 shader 实际只有 (0,0.033,0.603)，绿通道被压掉 6 倍，深水只剩蓝、
        /// 没有参考那种带青的宝蓝。环境色必须按线性值原样下发。
        /// 【定标】参考深带线性化 (0.0024,0.053,0.216)；顶部（viewDir.y≈0.53 → fresnel≈0.023）
        /// 强度 9.5 得权重≈0.19，(0.01,0.30,1.15)×0.19≈(0.002,0.057,0.219)，命中参考深带。
        /// 近岸俯视（viewDir.y≈0.85 → fresnel≈7.6e-5）几乎不受影响。
        /// 菲涅尔用宏观视角而非逐像素法线（r52 实证后者会把整片水刷亮）。
        /// </summary>
        static readonly Vector4 SkyReflectionColor = new Vector4(0.01f, 0.30f, 1.15f, 1f);
        const float SkyReflectionStrength = 9.5f;

        /// <summary>
        /// 深水 GI 兜底（原作体素 Gi 的显示域近似，C 级自造项）：本仓无 GI/HDR tonemap，
        /// 深水 G 通道塌成墨蓝（shelf14-r1 实测 y3=(10,41,97) vs 参考最深带 (16,70,119)）。
        /// 【加法项 col += 色 × saturate(光程×0.4)】（r2-gi 用 lerp 权重饱和到 1，深水被
        /// 平涂成纯色、深度渐变/天空反射全被盖掉——GI 是加法 irradiance，lrep 会抹层次）。
        /// 色值 = y3 出射差 (0.0026,0.0385,0.0692) ÷ giW(y3)≈0.88 → (0.003,0.044,0.079)
        /// （线性域，Vector 下发不走色彩空间）。
        /// 【依据】逆向源码实锤原作链 = HDR RT + PPv2 tonemap + 体素 Gi（128³ giVoxels），
        /// profile 数值 typetree 剥离（D 级）→ 按参考画面反定，与 σ 同法。
        /// </summary>
        static readonly Vector4 GIFillColor = new Vector4(0.002f, 0.038f, 0.068f, 1f);
        const float GIFillStrength = 1.0f;

        static void CreateWaterSurface()
        {
            var mesh = new Mesh { name = "WaterLabSurface" };
            mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            int verts = SurfaceSegments + 1;
            float step = WaterLabRules.DomainSize / SurfaceSegments;

            var vertices = new Vector3[verts * verts];
            for (int z = 0; z < verts; z++)
                for (int x = 0; x < verts; x++)
                    vertices[x + z * verts] = new Vector3(
                        -WaterLabRules.DomainSize * 0.5f + x * step, 0f,
                        -WaterLabRules.DomainSize * 0.5f + z * step);

            var triangles = new int[SurfaceSegments * SurfaceSegments * 6];
            int t = 0;
            for (int z = 0; z < SurfaceSegments; z++)
            {
                for (int x = 0; x < SurfaceSegments; x++)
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
            mesh.RecalculateBounds();

            var go = new GameObject("WaterSurface");
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = LoadOrCreateMaterial("WaterLab_Ocean", ShaderPathOcean);
            // 吸收 σ 显式下发（同 LightScale 的理由：已存在的 .mat 不会跟着 shader 默认值走）。
            // 值 = 对参考头图**三锚点同时命中**解出：本仓 dist=0.2/0.5/≥2 m 分别落在参考的
            // 浅滩 (157,200,171) / 中带 (74,153,161) / 最深带 (16,70,119) 上
            // → 有效 (5.6,1.94,0.35)/m ÷ 8.65617（tint 域）。通道比值取自参考自身的
            // T=(0.0036,0.142,0.703)：σ_R:σ_G:σ_B = 15.9:5.52:1。
            // 【SetVector，不是 SetColor】Linear 工程会把 Color 属性按 sRGB→线性再压一次，
            // σ 被压成 (0.365,0.039,0.0033)，绿色消光只剩 1/5.7 → 深水发青绿。
            renderer.sharedMaterial.SetVector("_Absorption",
                new Vector4(0.6468f, 0.2241f, 0.0404f, 1f));
            // 天空反射（原作 PS 步骤 8 缺件）：线性/HDR 域环境色，见上面对应常量注释。
            renderer.sharedMaterial.SetVector("_SkyReflectionColor", SkyReflectionColor);
            renderer.sharedMaterial.SetFloat("_SkyReflectionStrength", SkyReflectionStrength);
            // 散射显示域强度：原作 HDR+tonemap 的文件值在 LDR 直出链里过强，见 ScatterStrength 注释。
            renderer.sharedMaterial.SetFloat("_ScatterStrength", ScatterStrength);
            // 深水 GI 兜底（体素 Gi 的显示域近似）：见 GIFillColor 常量注释。
            renderer.sharedMaterial.SetVector("_GIFillColor", GIFillColor);
            renderer.sharedMaterial.SetFloat("_GIFillStrength", GIFillStrength);
            // 原作 Lit_Water PS 的 discard 阈值是 1e-5（逐顶点可见水深），没有 6 mm 档；
            // 残留水膜应由 VS 的逐顶点可见水深解决，不能靠抬高裁剪阈值掩盖。
            renderer.sharedMaterial.SetFloat("_DryClip", 0.00001f);
            // 【一次性探针】PC3D_WATERLAB_MAT_PROBE=1：把水色乘子强制纯红、σ 提到 5/m 均匀。
            // 若水面在画 → 整幅被 ×T 染红（dist≥0.3 即近黑红）；若不在画（被裁/未绘）→ 看到的是
            // 沙面本色。用于分辨「水没渲染」与「水渲染了但颜色不对」这两类完全不同的成因。
            if (System.Environment.GetEnvironmentVariable("PC3D_WATERLAB_MAT_PROBE") == "1")
            {
                renderer.sharedMaterial.SetColor("_WaterTint", new Color(1f, 0f, 0f));
                renderer.sharedMaterial.SetVector("_Absorption", new Vector4(0.5776f, 0.5776f, 0.5776f, 1f));
                Debug.Log("[WaterLabSetup] 探针：水色乘子=纯红，σ=5/m 均匀（看水面是否在画）");
            }
            // 原作水面不投影（Lit_Water blob 实证无 ShadowCaster pass）；水底波影
            // 由沙侧「阴影 × exp(-0.721×水深)」承担——开投影反而整网格盖灰影（实拍实证）
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.sharedMaterial.SetTexture("_WaterLabDetailNormal", LoadOrCreateDetailNormal());
        }
    }
}
