// 屏后描边线（PostLine）Pass2：低分辨率画布上的屏幕空间描边遮罩。
// 规格与逐行公式：docs/技术/渲染/调研/PostLine规格.md §2.2；
// 源级参照 external/ref/unity-isometric-pixel-pipeline 的 OutlineShader.shader
//（MIT License, Copyright (c) 2026 bababuyyy——移植按其许可保留声明）。
//
// 【产物】RGBA 遮罩，四类线，优先级 剪影 > 接触 > 边缘光 > 棱线（同一像素只出一种）：
//   · 剪影（深度断开）= 最近邻像素色 × _LineDarken（A = _LineAlpha）；
//   · 接触（两物体贴着：编号不同、深度差没到剪影阈值）= 对侧物体色 × _LineDarken
//     （A = _LineAlpha；只画一侧：优先级低的一侧，并列画在更近的一侧）——物体感知开才有；
//   · 边缘光（轮廓线内侧、灯从那一侧照来）= 中心色 + 灯色 × 材质边缘光色（A = 1，加法）
//     ——物体感知开才有；
//   · 棱线（同一物体内部的面转折）= 中心色 × (1 + _CreaseBrighten) 提亮或
//     × (1 − _CreaseDarken) 压暗（A = 权重 × _CreaseAlpha；关/压暗/提亮由
//     _OutlineProps[编号].y 逐材质定，材质默认提亮）。其余 0。
//     合成趟（PostLineComposite）用 A 当混合因子——A 载线强度是硬要求。
//
// 【物体感知开关 _PostLineObjectAware】（渲染器资产 objectAware，默认关）关 = 只有剪影线
//   与棱线，棱线不按物体判（任意两邻都参与对比度）；开 = 按物体编号加接触线，棱线只在同一物体
//   内部找。边缘光另有自己的开关 _PostLineRimLight（渲染器资产 rimLight，默认开），不依赖物体感知。
//   「不描边」标记（_OutlineProps[编号].z）两种口径下都生效。
// 【线色取色口径】线色 / 棱线色 / 边缘光底色按**画布像素中心**取（PostLineCanvasUv）；深度、法线、
//   编号按与 Pass1 选中的同一枚**全分辨率纹素**中心取（PostLineTexelUv）。两者不能混用：颜色图是
//   低分辨率画布，拿全分辨率纹素中心去采样会偏离画布纹素中心，双线性把邻格颜色混进线色。
//
// 【物体编号】DepthNormals 通道把编号写进法线纹理 alpha（(编号 − 127)/127）：127 = 背景、
//   126 留空、其余 = 物体。编号表 _OutlineProps（x = 像素块归属优先级，y = 棱线模式，
//   z = 不描边标记）由 OutlineIdRegistry 逐材质读出后统一下发；一个"物体"默认是一个渲染器，
//   父节点挂了 OutlineGroup 的部件共用编号（部件之间不出接触线）。
//
// 【与参照库的三处移植差异】
//  · 死参数不搬：参照的 _DepthDiffLow/_DepthDiffHigh（算出后未被使用）与 tint/overlay/feather 族
//    （声明了但不参与计算）一律删去——参数面收敛到实际生效的 10 个（9 个沿参照的调优口径
//    + _CreaseDarken 本仓为棱线压暗模式新增）。
//  · kernel 步长固定为 1 **画布**像素：邻域按整数像素下标步进，深度/法线/编号都在
//    「与 Pass1 降采样选中的同一枚全分辨率纹素」上读——判据在 PostLineOutlineCommon.hlsl
//    （两趟共用一份），按画布 uv 采样全分辨率缓冲会在非整除尺寸下跟 Pass1 错位。
//  · 深度/法线按 URP14 标准口径采样（法线纹理存的是归一化世界法线），**不复刻**参照
//    ToonLit DepthNormals 的 n*0.5+0.5 偏置写法——那是参照自身"剪影阈值随相机方位角漂移"
//    的根因（规格 §9 坑 7 / §8.3）。
Shader "Hidden/CheckersBrawl/PostLineOutline"
{
    Properties
    {
        // 默认值 = 参照库资产实测（规格 §5.4 的调优值，非参照代码默认）。
        _LineDarken ("剪影线压暗", Range(0, 1)) = 0.5
        _LineAlpha ("剪影线不透明度", Range(0, 1)) = 1
        _ZDeltaCutoff ("剪影深度阈值(视图米)", Range(0, 1)) = 0.21
        _AngleZCutoff ("掠射阈值起点", Range(0, 1)) = 0.3
        _AngleZScale ("掠射阈值放大倍数", Range(0, 4)) = 4
        _CreaseBrighten ("棱线提亮", Range(0, 1)) = 0.5
        _CreaseAlpha ("棱线不透明度", Range(0, 1)) = 1
        _NormalSmoothLow ("棱线对比度平滑下限", Range(0, 2)) = 0.05
        _NormalSmoothHigh ("棱线对比度平滑上限", Range(0, 2)) = 0.3
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Cull Off ZWrite Off ZTest Always

        Pass
        {
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            // 全屏三角形与 uv 口径由官方 Blit.hlsl 提供（Vert / Varyings / _BlitTexture）。
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            // 深度读**全分辨率引擎缓冲**（规格 §9 坑 10 的邻域口径）；法线纹理由共用头声明。
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            // 代表纹素判据与 Pass1 降采样共用（_OutlineProps 运行时下标 → 至少 target 3.5）。
            #include "PostLineOutlineCommon.hlsl"

            // ---- 参数族（feature 每帧 SetFloat；名字契约见 RenderGlobals）----
            float _LineDarken;
            float _LineAlpha;
            float _ZDeltaCutoff;
            float _AngleZCutoff;
            float _AngleZScale;
            float _CreaseBrighten;
            float _CreaseAlpha;
            float _NormalSmoothLow;
            float _NormalSmoothHigh;
            // 棱线压暗（棱线模式 1 的线色 = 中心色 × (1 − 本值)）；本仓新增参数，不进 RenderGlobals 契约。
            float _CreaseDarken;
            // 物体感知开关（feature 每帧下发；见文件头）：接触线与棱线的同物体判据。
            float _PostLineObjectAware;
            // 边缘光开关（feature 每帧下发）：独立于物体感知——它只读编号判「这一侧是不是断开处」。
            float _PostLineRimLight;
            // 可选场景级描边染色覆盖（xyz = 描边目标色, w = 混合强度 0..1；默认 0 保持常规线色），
            // 由特定实验场景在切换时开关，不进 RenderGlobals 契约。
            float4 _CyberOutlineTint;

            // NDC(x,y) + 设备深度 → 视图空间位置。
            // 【矩阵口径】UNITY_MATRIX_I_P = unity_MatrixInvP，URP 每相机按 **GPU 投影**取逆下发
            //（ScriptableRenderer.SetCameraMatrices）——与 SampleSceneDepth 读到的设备深度同一口径；
            // 本链正交投影下逆映射是线性的，除 w 恒等（w=1）。
            float3 ReconstructViewPos(float2 uv, float rawDepth)
            {
                float4 clipPos = float4(uv * 2.0 - 1.0, rawDepth, 1.0);
                #if UNITY_UV_STARTS_AT_TOP
                    clipPos.y = -clipPos.y;
                #endif
                float4 viewPos = mul(UNITY_MATRIX_I_P, clipPos);
                return viewPos.xyz / viewPos.w;
            }

            // 同一物体内部才算棱线：编号相同且都是物体（127 号是背景）。
            bool SameRealObject(int idA, int idB)
            {
                return PostLineIsObject(idA) && idA == idB;
            }

            // 边缘光的「这一侧对外开放」：正邻 idx 与中心不是同一物体（或深度断开），
            // 且中心不比它远——断开 + 近侧 = 轮廓线内侧的像素。参照库同款两个条件
            //（!connected && closer），只是"连通"在这里用物体编号 + 深度连续近似。
            float PostLineRimOpenSide(int idx, float3 vp[9], int ids[9], float zThresh)
            {
                bool continuous = SameRealObject(ids[4], ids[idx]) && abs(vp[idx].z - vp[4].z) <= zThresh;
                return (!continuous && vp[4].z >= vp[idx].z) ? 1.0 : 0.0;
            }

            float3 PostLineLinearToSrgb(float3 c)
            {
                return pow(max(c, 0.0), 1.0 / 2.2);
            }

            float3 PostLineSrgbToLinear(float3 c)
            {
                return pow(max(c, 0.0), 2.2);
            }

            float3 PostLineRgbToHsv(float3 c)
            {
                float4 K = float4(0.0, -1.0 / 3.0, 2.0 / 3.0, -1.0);
                float4 p = lerp(float4(c.bg, K.wz), float4(c.gb, K.xy), step(c.b, c.g));
                float4 q = lerp(float4(p.xyw, c.r), float4(c.r, p.yzx), step(p.x, c.r));
                float d = q.x - min(q.w, q.y);
                float e = 1.0e-5;
                return float3(abs(q.z + (q.w - q.y) / (6.0 * d + e)), d / (q.x + e), q.x);
            }

            float3 PostLineHsvToRgb(float3 hsv)
            {
                float4 K = float4(1.0, 2.0 / 3.0, 1.0 / 3.0, 3.0);
                float3 p = abs(frac(hsv.xxx + K.xyz) * 6.0 - K.www);
                return hsv.z * lerp(K.xxx, saturate(p - K.xxx), hsv.y);
            }

            // 水下生物轮廓线调色：保留自身明度与固有色特征，按最短弧向深海青蓝（210°）
            // 偏移 20°~28°，并将饱和度与明度夹逼到与水底背景协调的柔和区间，既不喧宾夺主也绝不发黑。
            float3 PostLineUnderwaterOutlineColor(float3 objLinear, float3 bgLinear, float depthDelta)
            {
                float3 objSrgb = PostLineLinearToSrgb(objLinear);
                float3 bgSrgb = PostLineLinearToSrgb(bgLinear);

                float3 hsv = PostLineRgbToHsv(objSrgb);
                float targetHue = 210.0 / 360.0;
                float hueDiff = frac(targetHue - hsv.x + 0.5) - 0.5;
                float shiftAmount = lerp(20.0 / 360.0, 28.0 / 360.0, saturate(depthDelta * 0.25));
                hsv.x = frac(hsv.x + clamp(hueDiff, -shiftAmount, shiftAmount));
                hsv.y = clamp(hsv.y, 0.28, 0.72);

                float bgLum = max(dot(bgSrgb, float3(0.2126, 0.7152, 0.0722)), 0.08);
                float capByObj = max(0.06, hsv.z * 0.80);
                float minV = min(capByObj, max(0.06, 0.42 * bgLum));
                float maxV = max(minV + 0.01, min(capByObj, 0.78 * bgLum));
                hsv.z = clamp(hsv.z * 0.68, minV, maxV);

                return PostLineSrgbToLinear(PostLineHsvToRgb(hsv));
            }

            half4 Frag(Varyings input) : SV_Target
            {
                // 画布像素下标：SV_Position 进片元即目标像素坐标（中心 = 下标 + 0.5）。
                int2 centerPixel = (int2)input.positionCS.xy;

                // ① 3×3 网格：9 点的视图空间位置 + 视图空间法线 + 物体编号，全部按
                //    「与 Pass1 降采样同一枚代表纹素」读（规格 §2.2①；判据共用头）。
                float3 vp[9];
                float3 vn[9];
                int ids[9];
                float2 texelUv[9];
                float2 colorUv[9];
                [unroll]
                for (int k = 0; k < 9; k++)
                {
                    int2 pixel = centerPixel + int2(k % 3 - 1, k / 3 - 1);
                    int2 texel = PostLineSelectedTexel(pixel);
                    texelUv[k] = PostLineTexelUv(texel);
                    colorUv[k] = PostLineCanvasUv(pixel);

                    vp[k] = ReconstructViewPos(texelUv[k], SampleSceneDepth(texelUv[k]));

                    // 世界法线 → 视图空间。视图空间 +z 朝远离相机方向，故 vn.z 越大**越近**。
                    vn[k] = mul((float3x3)UNITY_MATRIX_V, SampleSceneNormals(texelUv[k]));
                    ids[k] = PostLineObjectId(texel);
                }

                // ② 剪影角度自适应阈值（§2.2②）：facing 越大越掠射，掠射面的深度差天然偏大，
                //    阈值跟着放大 _AngleZScale 倍，防止斜坡沿全长出剪影线。
                float facing = 1.0 - vn[4].z;
                float t01 = saturate((facing - _AngleZCutoff) / (1.0 - _AngleZCutoff));
                float zThresh = _ZDeltaCutoff * (t01 * _AngleZScale + 1.0);

                // ③ 棱线：4 正邻方向对比度（§2.2③）。参照同位的 depthDifference 累计量算出后
                //    未被使用（规格 §9 坑 4），不搬；只保留"中心比正邻近多少"这一路。
                bool objectAware = _PostLineObjectAware > 0.5;
                int cardinals[4] = { 1, 3, 5, 7 };
                float invDepthDifference = 0.0;
                [unroll]
                for (int i = 0; i < 4; i++)
                {
                    int idx = cardinals[i];
                    invDepthDifference += clamp(vp[4].z - vp[idx].z, 0.0, 1.0);
                }
                invDepthDifference = clamp(invDepthDifference, 0.0, 1.0);
                // 参照写 clamp(smoothstep(0.9, 0.9, x) * 10, 0, 1)——同边沿 smoothstep 即阶跃
                //（规格 §2.2 行 119 注），照抄会引入除零未定义行为；语义等价的 step：
                // 中心显著更近（累计 ≥ 0.9 视图米）→ 1，即近剪影带内抑制棱线。
                invDepthDifference = step(0.9, invDepthDifference);

                float d0 = 1.0 - dot(vn[4], vn[cardinals[0]]);
                float d1 = 1.0 - dot(vn[4], vn[cardinals[1]]);
                float d2 = 1.0 - dot(vn[4], vn[cardinals[2]]);
                float d3 = 1.0 - dot(vn[4], vn[cardinals[3]]);
                // 轴上一侧是「不描边」的嵌入细节（鸟的眼睛）就把整轴作废——小点周围不该再描一圈棱线。
                // 物体感知开时，轴上一侧不是同物体也作废：曲面一侧贴着别物时，另一侧的曲率变化
                // 会失去对面那半的抵消，照算会凭空多棱线（物体交界处是接触线的地盘）。
                float contrast = 0.0;
                if (!PostLineNoOutline(ids[cardinals[0]]) && !PostLineNoOutline(ids[cardinals[3]])
                    && (!objectAware || (SameRealObject(ids[4], ids[cardinals[0]]) && SameRealObject(ids[4], ids[cardinals[3]]))))
                    contrast = max(contrast, abs(d0 - d3));
                if (!PostLineNoOutline(ids[cardinals[1]]) && !PostLineNoOutline(ids[cardinals[2]])
                    && (!objectAware || (SameRealObject(ids[4], ids[cardinals[1]]) && SameRealObject(ids[4], ids[cardinals[2]]))))
                    contrast = max(contrast, abs(d1 - d2));
                float normalDifference = smoothstep(_NormalSmoothLow, _NormalSmoothHigh, contrast);
                float creaseWeight = saturate(normalDifference - invDepthDifference);
                // 棱线模式逐物体（查编号表）：0 = 关（权重清零），1 = 压暗，2 = 提亮。
                // 材质的"自动"档由登记表发号时按底色明暗落成 1 / 2，这里不会再见到别的值；
                // 不描边的物体表里恒 0。
                float creaseMode = 0.0;
                if (PostLineIsObject(ids[4]))
                    creaseMode = _OutlineProps[ids[4]].y;
                if (creaseMode < 0.5)
                    creaseWeight = 0.0;

                // ④ 剪影：8 邻域深度不连续（§2.2④）。比较发生在**视图空间米**，与分辨率无关
                //    （规格 §8.1：阈值族原样搬运）。含"不描边物体"的邻对不出线。
                bool hasLine = false;
                int closestIdx = 4;
                float maxZ = vp[4].z;                       // 视图 z 越大越近（见①注）
                int neighbors[8] = { 0, 1, 2, 3, 5, 6, 7, 8 };
                [unroll]
                for (int s = 0; s < 8; s++)
                {
                    int idx = neighbors[s];
                    if (!PostLineNoOutline(ids[4]) && !PostLineNoOutline(ids[idx])
                        && vp[idx].z - vp[4].z > zThresh)
                        hasLine = true;                     // 邻居比中心近超过阈值 → 中心在剪影远侧
                    if (vp[idx].z > maxZ)
                    {
                        maxZ = vp[idx].z;
                        closestIdx = idx;                   // 记录最近邻（线色的来源）
                    }
                }

                // ④b 接触（物体断开）：两普通物体（编号都 ≥ 2、不同）贴在一起——深度差没到
                //    剪影阈值。线只画一侧：优先级低的一侧（_OutlineProps.x 查表），优先级并列
                //    画在更近的一侧（视图 z 大者）。已因④出线的邻对以剪影为准，不再走这里。
                //    多邻同时贴着时取扫描序第一枚（与④的 hasLine 累计同一风格，确定性）。
                bool hasContact = false;
                bool contactUnderwater = false;
                float3 contactColor = float3(0.0, 0.0, 0.0);
                float3 contactBgColor = float3(0.0, 0.0, 0.0);
                if (objectAware && !hasLine && PostLineIsObject(ids[4]) && !PostLineNoOutline(ids[4]))
                {
                    float centerPriority = _OutlineProps[ids[4]].x;
                    bool centerUw = _OutlineProps[ids[4]].w > 0.5;
                    [unroll]
                    for (int t = 0; t < 8; t++)
                    {
                        int idx = neighbors[t];
                        int neighborId = ids[idx];
                        if (!PostLineIsObject(neighborId) || neighborId == ids[4] || PostLineNoOutline(neighborId))
                            continue;
                        bool neighborUw = _OutlineProps[neighborId].w > 0.5;
                        // 水下生物彼此重叠或贴近不出内部接触线，避免群游与触手互相切碎
                        if (centerUw && neighborUw)
                            continue;
                        float zNear = vp[idx].z - vp[4].z;
                        if (zNear > zThresh)
                            continue;                       // 这一对已按剪影出线（④），跳过
                        if (abs(zNear) > zThresh)
                            continue;                       // 单向深度断开：线归远侧当中心时再判
                        float neighborPriority = _OutlineProps[neighborId].x;
                        if (centerPriority < neighborPriority || (centerPriority == neighborPriority && vp[4].z >= vp[idx].z))
                        {
                            hasContact = true;              // 中心是"低优先级/更近"一侧 → 画线
                            contactUnderwater = centerUw || neighborUw;
                            float3 cCenter = SAMPLE_TEXTURE2D(_BlitTexture, sampler_LinearClamp, colorUv[4]).rgb;
                            float3 cNeighbor = SAMPLE_TEXTURE2D(_BlitTexture, sampler_LinearClamp, colorUv[idx]).rgb;
                            if (centerUw && !neighborUw)
                            {
                                contactColor = cCenter;
                                contactBgColor = cNeighbor;
                            }
                            else
                            {
                                contactColor = cNeighbor;
                                contactBgColor = cCenter;
                            }
                            break;
                        }
                    }
                }

                // ④c 边缘光（参照 RimLight.hlsl）：只画在**轮廓线内侧**。本像素某一侧紧邻是断开处
                //    （别的物体 / 背景 / 同物体的深度断开）且本像素更近，灯又恰好从那一侧照过来
                //    （灯方向在屏幕上的分量指向那一侧）→ 这一侧记一笔；累计值 × 表面朝灯的程度
                //    两级量化成 0 / 1。逐盏算、颜色累加，最后乘材质的边缘光色与强度。
                //    「不描边」物体与背景不出。判据里没有视线掠射角——朝上的地面不会被整片染色。
                //    开关 _PostLineRimLight 独立于物体感知（默认开）。
                float3 rimColor = float3(0.0, 0.0, 0.0);
                float4 rimProp = PostLineIsObject(ids[4]) ? _OutlineRim[ids[4]] : float4(0.0, 0.0, 0.0, 0.0);
                if (_PostLineRimLight > 0.5 && rimProp.a > 0.0)
                {
                    // 四个正邻（下标见①的 3×3 排布）：右 = 5、左 = 3、上 = 7、下 = 1。
                    // 画布上 y 向上、视图空间 y 向上，同一口径。
                    float openRight = PostLineRimOpenSide(5, vp, ids, zThresh);
                    float openLeft = PostLineRimOpenSide(3, vp, ids, zThresh);
                    float openUp = PostLineRimOpenSide(7, vp, ids, zThresh);
                    float openDown = PostLineRimOpenSide(1, vp, ids, zThresh);

                    float3 normalWS = mul((float3x3)UNITY_MATRIX_I_V, vn[4]);
                    [unroll]
                    for (int i = 0; i < POSTLINE_RIM_CAPACITY; i++)
                    {
                        if (i >= _RimLightCount)
                            break;
                        float2 screenDir = mul((float3x3)UNITY_MATRIX_V, _RimLightDirs[i].xyz).xy;
                        screenDir /= max(length(screenDir), 1e-5);        // 正对相机的灯没有屏幕方向 → 不照任何一侧
                        float modifier = openRight * saturate(screenDir.x)
                                       + openLeft * saturate(-screenDir.x)
                                       + openUp * saturate(screenDir.y)
                                       + openDown * saturate(-screenDir.y);
                        float facing = saturate(dot(normalWS, _RimLightDirs[i].xyz));
                        rimColor += _RimLightColors[i].rgb * step(0.5, modifier * facing);
                    }
                    rimColor *= rimProp.rgb * rimProp.a;
                }

                // ⑤ 输出遮罩（§2.2⑤）：剪影 > 接触 > 边缘光 > 棱线——同一像素只出一种。
                float3 result = float3(0.0, 0.0, 0.0);
                float alpha = 0.0;
                if (hasLine)
                {
                    // 线色 = 最近邻像素色 × _LineDarken（水下生物改为色相偏移 + 相对背景亮度限幅）：
                    // 颜色一律按画布像素中心取（colorUv）——按全分辨率纹素中心取会被双线性混进邻格颜色。
                    float3 closestColor = SAMPLE_TEXTURE2D(_BlitTexture, sampler_LinearClamp, colorUv[closestIdx]).rgb;
                    bool lineUnderwater = PostLineIsObject(ids[closestIdx]) && _OutlineProps[ids[closestIdx]].w > 0.5;
                    if (lineUnderwater)
                    {
                        float3 bgColor = SAMPLE_TEXTURE2D(_BlitTexture, sampler_LinearClamp, colorUv[4]).rgb;
                        result = PostLineUnderwaterOutlineColor(closestColor, bgColor, abs(vp[closestIdx].z - vp[4].z));
                        alpha = _LineAlpha * 0.82;
                    }
                    else
                    {
                        result = closestColor * _LineDarken;
                        alpha = _LineAlpha;
                    }
                }
                else if (hasContact)
                {
                    if (contactUnderwater)
                    {
                        result = PostLineUnderwaterOutlineColor(contactColor, contactBgColor, 0.5);
                        alpha = _LineAlpha * 0.78;
                    }
                    else
                    {
                        // 接触线色 = 对侧物体色 × _LineDarken：贴着谁，线就带谁的颜色。
                        result = contactColor * _LineDarken;
                        alpha = _LineAlpha;
                    }
                }
                else if (rimColor.x > 0.0 || rimColor.y > 0.0 || rimColor.z > 0.0)
                {
                    // 边缘光是**加**在中心色上的（参照：outputColor += …）；遮罩的格式是
                    // "目标色 + 强度"，合成趟按强度插值，所以存加完的色、强度记 1。
                    float3 centerColor = SAMPLE_TEXTURE2D(_BlitTexture, sampler_LinearClamp, colorUv[4]).rgb;
                    result = centerColor + rimColor;
                    alpha = 1.0;
                }
                else if (creaseWeight > 0.0)
                {
                    float3 centerColor = SAMPLE_TEXTURE2D(_BlitTexture, sampler_LinearClamp, colorUv[4]).rgb;
                    // 模式 2（默认）提亮，完全照参照写法；模式 1 压暗，量随 _CreaseDarken。
                    if (creaseMode < 1.5)
                        result = centerColor * (1.0 - _CreaseDarken);
                    else
                        result = centerColor * (1.0 + _CreaseBrighten);
                    alpha = creaseWeight * _CreaseAlpha;
                }

                // 场景级流动绿色赛博描边（仅当 _CyberOutlineTint.a > 0.01 时覆盖剪影/接触/棱线色）
                if (_CyberOutlineTint.a > 0.01 && (hasLine || hasContact || creaseWeight > 0.0))
                {
                    float flowWave = sin((centerPixel.x * 0.11 - centerPixel.y * 0.15) - _Time.y * 1.75);
                    float pulseBand = step(0.10, flowWave);
                    float peakBand = step(0.84, flowWave);
                    half3 cyberCol = lerp(_CyberOutlineTint.rgb * 0.50, _CyberOutlineTint.rgb, pulseBand);
                    cyberCol = lerp(cyberCol, _CyberOutlineTint.rgb * 1.35 + half3(0.28, 0.35, 0.28), peakBand);
                    if (hasLine || hasContact)
                    {
                        result = lerp(result, cyberCol, _CyberOutlineTint.a);
                        alpha = max(alpha, 0.96 * _CyberOutlineTint.a);
                    }
                    else
                    {
                        result = lerp(result, cyberCol * 0.78, _CyberOutlineTint.a * 0.80);
                        alpha = max(alpha, creaseWeight * _CreaseAlpha * _CyberOutlineTint.a);
                    }
                }

                return half4(result, alpha);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
