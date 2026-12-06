// ============================================================================
// PixelGemAtelier.shader —— 宝石小工匠原版 diamond.glsl 的 Unity 移植。
//
// 【原作（第一手）】external/宝石小工匠_files/shaders/diamond.glsl（从 B 站
//   玩具页 app.js 的 SOURCES 抽出，共 7 段 GLSL）。原作是**屏幕空间光线追踪**：
//   · 原石 = 椭球（axes / stockCenter），被最多 256 个切面平面逐刀裁剪；
//   · hit() 求进入/离开面，optical() 做 5 次内部反射 + 色散 + 环境光板；
//   · 台面/冠部按 shadeDark/cutColor/shadeLight 上色，少数面取 rawColor；
//   · 地面投影 + 三圈焦散 + 白色十字星；最后把颜色量化到 31 级。
//   本移植保留这套数学与 uniform 语义；切工进度固定为完成态（cuts=1）。
//
// 【和 3D 版的关系】这支 shader 画在全屏 quad 上，不依赖网格/法线/场景光。
//   预览用它出“原版长相”；关卡里是否用 billboard 承载另行决定。
// ============================================================================

Shader "CheckersBrawl/PixelGemAtelier"
{
    Properties
    {
        [Header(Geometry)]
        _PlanesTex ("切面平面表（256×1 RGBAFloat）", 2D) = "black" {}
        _PlaneCount ("平面数", Float) = 0
        _Axes ("原石椭球轴", Vector) = (1.2145, 0.7141, 1.2145, 0)
        _StockCenter ("原石中心", Vector) = (0, 0, 0, 0)
        _SourceScale ("原作取景缩放（designs.sourceScale）", Float) = 1
        _SourceCenter ("原作取景中心（designs.sourceCenter）", Vector) = (0, 0, 0, 0)
        _Angle ("宝石朝向（x,y）", Vector) = (0.35, 0, 0, 0)
        _Zoom ("取景缩放", Float) = 0.95
        _ViewPitch ("俯角（弧度，原作 29°）", Float) = 0.5061455
        _ViewYaw ("方位（弧度）", Float) = 0
        _ViewTarget ("视点中心", Vector) = (0, 0, 0, 0)

        [Header(Palette)]
        _Tint ("tint", Color) = (0.88, 0.94, 1.0, 1)
        _CutColor ("cutColor", Color) = (0.88, 0.94, 1.0, 1)
        _ShadeDark ("shadeDark", Color) = (0.2024, 0.2162, 0.23, 1)
        _ShadeLight ("shadeLight", Color) = (0.958, 0.979, 1.0, 1)
        _RawColor ("rawColor", Color) = (0.47, 0.51, 0.55, 1)
        _EdgeColor ("edgeColor", Color) = (0.8284, 0.8692, 0.91, 1)
        _Caustic0 ("焦散 0", Color) = (0.88, 0.94, 1.0, 1)
        _Caustic1 ("焦散 1", Color) = (0.53, 0.43, 0.94, 1)
        _Caustic2 ("焦散 2", Color) = (0.87, 0.885, 0.9, 1)

        [Header(Optics)]
        _Ior ("折射率（原作 2.417）", Float) = 2.417
        _Dispersion ("色散（原作 0.54）", Float) = 0.54
        _Kind ("宝石 kind（钻石=0）", Int) = 0
        _EdgeThreshold ("轮廓边阈值（原作 0.995）", Float) = 0.995
        _FaceMix ("face 混合（钻石 .28 / coloured .18 / 红宝 0）", Range(0.0, 0.5)) = 0.28
        _LineClarity ("线清晰度", Float) = 0
        _Awakening ("抛光唤醒（0–1，0.5 出星）", Float) = 0.5
        _StarGain ("星芒", Float) = 1
        _CompletedOutline ("完成态黑轮廓", Float) = 1
        _Transparent ("透明背景（0 = 画地面/焦散）", Float) = 0
        _Caustics ("焦散开关", Float) = 1
        _GroundY ("地面高度（原作 -1.78）", Float) = -1.78
        _ContactShadow ("贴地幕布投影（1 = 屏幕空间接触影）", Float) = 0
        _InjectPoint ("注入点（星芒位置）", Vector) = (0, 0.05, 0, 0)
        _InjectNormal ("注入法线", Vector) = (0, 1, 0, 0)
        _Resolution ("画布尺寸（w,h,0,0）", Vector) = (720, 1280, 0, 0)
        _PixelScale ("PostLine 画布档位（1 = 逐屏幕像素）", Float) = 1
        _Family ("材质家族（0 钻石 / 1 彩色）", Float) = 0
        _RimStrength ("完成态轮廓强度", Float) = 0.34
        _LinearOutput ("输出转线性（走 PostLine 时 = 1）", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        Cull Off ZWrite On ZTest Always

        Pass
        {
            Name "GemAtelier"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_PlanesTex);
            SAMPLER(sampler_PlanesTex);

            CBUFFER_START(UnityPerMaterial)
                float _PlaneCount;
                float4 _Axes;
                float4 _StockCenter;
                float4 _SourceCenter;
                float _SourceScale;
                float4 _Angle;
                float _Zoom;
                float _ViewPitch;
                float _ViewYaw;
                float4 _ViewTarget;
                half4 _Tint;
                half4 _CutColor;
                half4 _ShadeDark;
                half4 _ShadeLight;
                half4 _RawColor;
                half4 _EdgeColor;
                half4 _Caustic0;
                half4 _Caustic1;
                half4 _Caustic2;
                float _Ior;
                float _Dispersion;
                float _Kind;
                float _EdgeThreshold;
                float _FaceMix;
                float _LineClarity;
                float _Awakening;
                float _StarGain;
                float _CompletedOutline;
                float _Transparent;
                float _Caustics;
                float _GroundY;
                float _ContactShadow;
                float4 _InjectPoint;
                float4 _InjectNormal;
                float4 _Resolution;
                float _PixelScale;
                float _Family;
                float _RimStrength;
                float _LinearOutput;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionHCS = TransformObjectToHClip(input.positionOS.xyz);
                return output;
            }

            
            float3 MulRy(float3 v, float a)
            {
                float c = cos(a), s = sin(a);
                return float3(c * v.x + s * v.z, v.y, -s * v.x + c * v.z);
            }

            float3 MulRx(float3 v, float a)
            {
                float c = cos(a), s = sin(a);
                return float3(v.x, c * v.y - s * v.z, s * v.y + c * v.z);
            }

            // rotation = ry(angle.x) * rx(angle.y)；world = transpose(rotation)
            float3 RotateDir(float3 v)
            {
                return MulRy(MulRx(v, _Angle.y), _Angle.x);
            }

            float3 WorldDir(float3 v)
            {
                return MulRx(MulRy(v, -_Angle.x), -_Angle.y);
            }

            float Hash13(float3 p)
            {
                return frac(sin(dot(p, float3(127.1, 311.7, 74.7))) * 43758.5453);
            }

            // 原作 hit()：椭球 + 逐平面裁剪，输出进入/离开面。
            bool Hit(float3 ro, float3 rd, out float nearT, out float farT,
                out float3 normal, out float3 exitNormal)
            {
                float3 q = (ro - _StockCenter.xyz) / _Axes.xyz;
                float3 v = rd / _Axes.xyz;
                float A = dot(v, v), B = dot(q, v), D = B * B - A * (dot(q, q) - 1.0);
                if (D < 0.0)
                {
                    nearT = 0.0; farT = 0.0; normal = float3(0, 0, 1); exitNormal = normal;
                    return false;
                }
                nearT = (-B - sqrt(D)) / A;
                farT = (-B + sqrt(D)) / A;
                normal = normalize((ro + rd * nearT - _StockCenter.xyz) / (_Axes.xyz * _Axes.xyz));
                exitNormal = normalize((ro + rd * farT - _StockCenter.xyz) / (_Axes.xyz * _Axes.xyz));

                int count = (int)_PlaneCount;
                for (int i = 0; i < 256; i++)
                {
                    if (i >= count) break;
                    float4 plane = LOAD_TEXTURE2D(_PlanesTex, int2(i, 0));
                    float3 n = plane.xyz;
                    // 完成态：每刀都切到位。
                    float allowance = length(n * _Axes.xyz) + dot(n, _StockCenter.xyz);
                    float den = dot(n, rd);
                    float num = plane.w - dot(n, ro);
                    if (abs(den) < 0.000001)
                    {
                        if (num < 0.0) return false;
                        continue;
                    }
                    float t = num / den;
                    if (den < 0.0)
                    {
                        if (t > nearT) { nearT = t; normal = n; }
                    }
                    else if (t < farT)
                    {
                        farT = t;
                        exitNormal = n;
                    }
                    if (nearT > farT) return false;
                }
                return farT > max(nearT, 0.0);
            }

            // 原作环境：上方冷灰、三块柔光箱、一条细窄高光。
            half3 Environment(float3 d)
            {
                d = normalize(d);
                float phi = atan2(d.z, d.x), h = d.y;
                // 红宝（kind==9）的暗房环境：暗底 + 高亮光板 + 细窄条。
                if (_Kind > 8.5 && _Kind < 9.5)
                {
                    float key = step(0.72, sin(phi * 5.0 + h * 3.1))
                        * step(-0.68, h) * step(h, 0.91);
                    float strip = step(0.975, sin(phi * 11.0 - h * 5.0));
                    half3 room = lerp(half3(0.035, 0.006, 0.015), half3(7.2, 6.8, 6.2), key);
                    return room + strip * half3(10.5, 10.0, 9.5);
                }
                // 彩色宝石家族（coloured / ruby 非 kind9）的底色比钻石暗一档：
                // 原作 diamond.glsl 的 (0.035,0.045,0.07)→(0.15,0.20,0.29)，
                // coloured/ruby 的 (0.012,0.016,0.024)→(0.08,0.11,0.17)。
                half3 lo = _Family > 0.5 ? half3(0.012, 0.016, 0.024) : half3(0.035, 0.045, 0.070);
                half3 hi = _Family > 0.5 ? half3(0.08, 0.11, 0.17) : half3(0.15, 0.20, 0.29);
                half3 c = lerp(lo, hi, smoothstep(-0.4, 0.95, h));
                float box = step(0.56, sin(phi * 3.0 + 0.4)) * step(-0.1, h) * step(h, 0.92);
                float strip = step(0.965, sin(phi * 5.0 - 0.8)) * step(-0.3, h);
                c = lerp(c, half3(7.0, 6.8, 6.2), box);
                c += strip * 1.9;
                c += half3(0.07, 0.09, 0.12) * pow(max(0.0, dot(d, normalize(float3(-1, 1, 2)))), 7.0);
                return c;
            }

            // 原作 opal()：白欧泊的云状体色 + 金蓝变彩。
            half3 Opal(float3 p, float3 v, float3 n)
            {
                float light = 0.48 + 0.52 * max(0.0, dot(n, normalize(float3(-1, 2, 2))));
                float cloud = 0.5 + 0.5 * sin(p.x * 4.0 + v.x * 2.0 + sin(p.z * 5.0))
                    * sin(p.y * 6.0 - v.z * 2.0);
                float blue = (0.55 + 0.45 * max(0.0, dot(n, -v))) * (0.7 + 0.3 * cloud);
                blue *= 0.84 + 0.16 * Hash13(floor(p * float3(6.0, 9.0, 6.0)));
                float gold = smoothstep(0.35, 0.85, 0.5 + 0.5 * sin(p.x * 3.0 + p.z * 4.0 - v.x * 3.0));
                half3 pearl = lerp(half3(0.47, 0.67, 0.98), half3(1.0, 0.88, 0.53), gold);
                half3 base = half3(0.85, 0.87, 0.91) * light;
                return lerp(base, pearl, blue * 0.8) + half3(0.08, 0.08, 0.08) * blue;
            }

            // 原作 pearl.glsl 的 originalMain（欧泊/蛋面）：SDF 圆顶 + 3D voronoi 变彩。
            // 不再用按切面整块上色的 atelierOpalFacet —— 那会把欧泊画成低模多面体；
            // 参考帧的欧泊是圆顶 + 有机斑块，与另外五颗的切割宝石不是同一画风。
            void PearlVoronoi(float3 p, out float f1, out float f2, out float3 cell)
            {
                float3 ip = floor(p), fp = frac(p);
                f1 = 100.0; f2 = 100.0; cell = float3(0.0, 0.0, 0.0);
                for (int k = -1; k <= 1; k++)
                for (int j = -1; j <= 1; j++)
                for (int i = -1; i <= 1; i++)
                {
                    float3 id = ip + float3(i, k, j);
                    float3 o = float3(Hash13(id), Hash13(id + 31.0), Hash13(id + 17.0));
                    float3 q = float3(i, k, j) + o - fp;
                    float d = dot(q, q);
                    if (d < f1) { f2 = f1; f1 = d; cell = id; }
                    else f2 = min(f2, d);
                }
            }

            float PearlSdf(float3 p)
            {
                float3 a = float3(1.36, 0.69, 0.96);
                float d = (length(p / a) - 1.0) * min(a.x, min(a.y, a.z));
                return max(d, -p.y - 0.49);
            }

            float3 PearlNormal(float3 p)
            {
                float2 e = float2(0.0015, 0.0);
                return normalize(float3(
                    PearlSdf(p + e.xyy) - PearlSdf(p - e.xyy),
                    PearlSdf(p + e.yxy) - PearlSdf(p - e.yxy),
                    PearlSdf(p + e.yyx) - PearlSdf(p - e.yyx)));
            }

            bool PearlHit(float3 ro, float3 rd, out float t)
            {
                t = 0.0;
                for (int i = 0; i < 100; i++)
                {
                    float d = PearlSdf(ro + rd * t);
                    if (d < 0.0009) return true;
                    t += max(d, 0.001);
                    if (t > 16.0) break;
                }
                return false;
            }

            half3 PearlShade(float3 p, float3 n, float3 ray)
            {
                float3 nw = normalize(RotateDir(n));
                float3 view = normalize(-RotateDir(ray));
                float3 light = normalize(float3(-0.8, 1.6, 1.0));
                float diffuse = max(dot(nw, light), 0.0);
                float facing = max(dot(nw, view), 0.0);
                float spec = max(dot(nw, normalize(view + light)), 0.0);

                // 参考帧欧泊的斑块是“大块有机斑”，不是细碎 voronoi：频率降到 1.9。
                float3 field = p * 1.9;
                field.x += 0.30 * sin(field.z * 1.7);
                float f1, f2;
                float3 cell;
                PearlVoronoi(field, f1, f2, cell);
                float seed = Hash13(cell + 9.0);
                float3 orient = normalize(float3(cos(seed * 19.0), 0.65, sin(seed * 19.0)));
                float3 localView = WorldDir(view);
                float flash = 0.35 + 0.65 * abs(dot(orient, normalize(localView + float3(-0.3, 0.6, 0.4))));
                flash = (0.45 + 0.55 * smoothstep(0.30, 0.82, flash)) * smoothstep(0.19, 0.37, seed);
                float palette = frac(seed * 3.7 + dot(localView, orient) * 0.31);

                half3 hue;
                if (palette < 0.25)
                    hue = lerp(half3(0.035, 0.015, 1.0), half3(0.03, 0.38, 1.0), palette / 0.25);
                else if (palette < 0.50)
                    hue = lerp(half3(0.03, 1.0, 0.18), half3(0.72, 1.0, 0.015), (palette - 0.25) / 0.25);
                else if (palette < 0.79)
                    hue = lerp(half3(1.0, 0.66, 0.015), half3(1.0, 0.035, 0.005), (palette - 0.50) / 0.29);
                else
                    hue = lerp(half3(0.85, 0.015, 0.35), half3(0.38, 0.015, 1.0), (palette - 0.79) / 0.21);

                float interior = 1.0 - smoothstep(0.12, 0.38, sqrt(f1));
                // 参考帧的底色是材料灰（_Tint），不是纯黑；变彩是叠在灰底上的大块斑。
                // 参考帧：冷灰底，斑块是“整块替换”的高饱和色，不是往灰底上加半透明色。
                half3 base = half3(0.44, 0.49, 0.55) * (0.92 + 0.18 * diffuse);
                float mask = smoothstep(0.16, 0.40, flash) * (0.85 + 0.15 * interior);
                half3 patchColor = hue * (0.90 + 0.10 * flash);
                half3 coated = lerp(base, patchColor, mask);
                coated += half3(0.8, 0.88, 1.0) * pow(spec, 110.0) * 0.75;
                coated += half3(0.05, 0.07, 0.13) * pow(1.0 - facing, 4.0);
                return coated;
            }

            // 原作 pearl.glsl 的 atelierOpalFacet()：欧泊按“切面”整块变彩。
            // 几何仍走切割面（和其它五颗同一套 Hit / 轮廓 / 描边），
            // 只是着色换成灰底 + 高饱和整面斑；这样斑块边界是切面多边形，不是 voronoi 圆斑。
            half3 OpalFacetShade(float3 p, float3 n, float3 rd)
            {
                float3 nw = normalize(RotateDir(n));
                float3 view = normalize(-RotateDir(rd));
                float3 localView = WorldDir(view);
                float3 light = normalize(float3(-0.8, 1.6, 1.0));
                float diffuse = max(dot(nw, light), 0.0);
                float facing = max(dot(nw, view), 0.0);
                float spec = max(dot(nw, normalize(view + light)), 0.0);

                // 按“法线区域”而不是单个切面取色：相邻同类法线共用一块大斑，
                // 避免 97 个切面碎成一地小色块。
                float3 region = floor(n * 1.6);
                float seed = Hash13(region + 5.0);
                float3 orient = normalize(float3(cos(seed * 19.0), 0.65, sin(seed * 19.0)));
                float flash = 0.35 + 0.65 * abs(dot(orient, normalize(localView + float3(-0.3, 0.6, 0.4))));
                flash = 0.45 + 0.55 * smoothstep(0.30, 0.82, flash);
                // 用面法线方向铺色板：整颗石头绕一圈都会出现不同色相，不会随机聚成一色。
                float palette = frac(dot(n, normalize(float3(0.42, 0.58, 0.70))) * 1.7 + 0.15);

                // 参考帧 t47 的固定色板：红 / 绿 / 紫 / 蓝 / 橙 / 白，不要随机霓虹。
                half3 hue;
                if (palette < 0.18)      hue = half3(0.86, 0.24, 0.32);
                else if (palette < 0.36) hue = half3(0.38, 0.82, 0.48);
                else if (palette < 0.54) hue = half3(0.60, 0.40, 0.86);
                else if (palette < 0.68) hue = half3(0.30, 0.52, 0.88);
                else if (palette < 0.80) hue = half3(0.94, 0.60, 0.28);
                else                     hue = half3(0.90, 0.93, 0.95);

                float patch = 0.5 + 0.5 * sin(dot(p, orient) * 3.4 + seed * 17.0);
                float bright = smoothstep(0.22, 0.55, patch) * (0.45 + 0.55 * flash);

                // 参考帧主体是浅灰蓝（约 0.53 显示值），不是深灰。
                half3 base = half3(0.60, 0.63, 0.66) * (0.95 + 0.10 * diffuse);
                half3 colour = lerp(base, hue * (0.95 + 0.08 * flash), bright);
                // 台面是参考帧里那块大白面：法线朝上的切面直接提白，避免整颗中心发灰。
                float table = smoothstep(0.88, 0.99, nw.y);
                colour = lerp(colour, half3(0.90, 0.93, 0.96), table * 0.72);
                // 宽高光：整块面反出一片白光（参考帧欧泊上那道白带）
                float sheen = pow(max(dot(nw, normalize(float3(-0.6, 1.35, 0.5))), 0.0), 6.0);
                colour += half3(0.90, 0.95, 1.0) * sheen * 0.32;
                // 锐高光 + 白闪
                colour = lerp(colour, half3(1.0, 1.0, 1.0),
                    smoothstep(0.9955, 0.9999, spec) * 0.95);
                colour += half3(0.10, 0.11, 0.12) * pow(spec, 22.0);
                colour += half3(0.04, 0.06, 0.10) * pow(1.0 - facing, 4.0);
                return colour;
            }

            // 原作 optical()：5 次内部反射 + 色散 + 菲涅尔。
            half3 Optical(float3 p, float3 rd, float3 n)
            {
                half3 reflected = Environment(WorldDir(reflect(rd, n)));
                float f = 0.04 + 0.85 * pow(1.0 - max(0.0, -dot(n, rd)), 5.0);
                float3 ray = refract(rd, n, 1.0 / _Ior);
                float3 pos = p + ray * 0.001;
                // 原作 ruby.glsl：kind 9 的体内吸收 1.48，其余 0.52。红宝的“深红”主要来自这一项，
                // 用 0.52 会退化成彩色钻石（内部五彩噪点）。
                float absorb = (_Kind > 8.5 && _Kind < 9.5) ? 1.48 : 0.52;
                half3 total = 0.0, energy = 1.0;
                for (int b = 0; b < 5; b++)
                {
                    float a, z;
                    float3 nn, en;
                    if (!Hit(pos, ray, a, z, nn, en)) break;
                    energy *= exp(-(half3(1.0, 1.0, 1.0) - _Tint.rgb) * z * absorb);
                    pos += ray * z;
                    float3 outgoing = refract(ray, -en, _Ior);
                    float cosI = abs(dot(ray, en));
                    float fr = 0.055 + 0.8 * pow(1.0 - cosI, 5.0);
                    if (length(outgoing) > 0.01)
                    {
                        half3 env = Environment(WorldDir(outgoing));
                        float3 axis = normalize(cross(outgoing, float3(0.17, 1.0, 0.23)));
                        float spread = _Dispersion * 0.085 * (1.0 + (float)b);
                        env.r = Environment(WorldDir(normalize(outgoing + axis * spread))).r;
                        env.b = Environment(WorldDir(normalize(outgoing - axis * spread))).b;
                        total += energy * env * (1.0 - fr);
                        energy *= fr;
                    }
                    ray = reflect(ray, en);
                    pos += ray * 0.001;
                }
                total += energy * Environment(WorldDir(ray)) * 0.8;
                total = total * 2.7 * lerp(half3(1.0, 1.0, 1.0), _Tint.rgb, 0.25) + _Tint.rgb * 0.025;
                half3 shine = lerp(total, reflected, f);
                if (_Kind > 3.5 && _Kind < 4.5)
                {
                    half3 body = pow(shine / (shine + 0.34), half3(0.88, 0.88, 0.88));
                    return lerp(Opal(p, rd, n), body, 0.72);
                }
                return shine;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float2 resolution = _Resolution.x > 1.0
                    ? _Resolution.xy : float2(_ScreenParams.x, _ScreenParams.y);

                // 【画布像素对齐】PostLine 每 k×k 只取块中心那一枚纹素；若按逐屏幕像素求交，
                // 1 屏幕像素宽的轮廓线/棱线会被抽成虚线。这里把整条光线固定求在 k×k 块中心，
                // 块内所有像素得到同一结果；轮廓邻域也按 1 个**画布像素**（= k 屏幕像素）取。
                float pxScale = max(1.0, _PixelScale);
                float2 snapped = floor(input.positionHCS.xy / pxScale) * pxScale + pxScale * 0.5;
                float2 uv = (snapped * 2.0 - resolution) / resolution.y;

                // 原作默认相机：29° 俯角、8.485 距离、正交近似透视。
                float cp = cos(_ViewPitch), sp = sin(_ViewPitch);
                float3 cam = float3(sin(_ViewYaw) * cp, sp, cos(_ViewYaw) * cp) * 8.48528;
                float3 rd = normalize(-cam);
                float3 right = float3(cos(_ViewYaw), 0.0, -sin(_ViewYaw));
                float3 up = cross(right, rd);
                float3 ro = cam + _ViewTarget.xyz + right * uv.x * 2.8 / _Zoom
                    + up * uv.y * 2.8 / _Zoom;
                float3 center = float3(0.0, 0.0, 0.0);
                // 原作取景：o = local*(rw - offset)/sourceScale + sourceCenter。
                // sourceScale 让梨形/阶梯形等窄切工按原片比例缩回画幅中心。
                float3 o = RotateDir(ro - center) / max(_SourceScale, 0.0001) + _SourceCenter.xyz;
                float3 d = RotateDir(rd);

                half3 color = half3(0.863, 0.855, 0.843);
                float alpha = _Transparent > 0.5 ? 0.0 : 1.0;
                // 所有家族共用同一条收尾（量化 + sRGB→线性），分支里不许提前 return。
                bool opal = _Kind > 0.5 && _Kind < 1.5;
                bool found = false;

                if (_Transparent < 0.5)
                {
                    float ground = (_GroundY - ro.y) / rd.y;
                    float3 gp = ro + rd * ground;
                    // 展示台：参考帧的投影贴着宝石底缘；按屏幕空间椭圆画接触影。
                    // 关卡里仍用原作的地面投影（_ContactShadow = 0）。
                    float2 sh = _ContactShadow > 0.5
                        ? (uv - float2(0.0, -0.48)) / float2(0.42, 0.16)
                        : (gp.xz - float2(0.42, 0.14)) / float2(1.06, 0.83);
                    float shadow = 1.0 - step(1.0, length(sh));
                    color = lerp(color, half3(0.67, 0.69, 0.71), shadow);

                    float a = _Angle.x - 0.35;
                    // 2×2 旋转用显式形式写，避免 HLSL 构造歧义。
                    float2 rel = _ContactShadow > 0.5
                        ? (uv - float2(0.0, -0.47)) / float2(0.42, 0.16)
                        : (gp.xz - float2(0.38, 0.14)) / float2(1.06, 0.83);
                    float2 q = float2(cos(a) * rel.x + sin(a) * rel.y,
                        -sin(a) * rel.x + cos(a) * rel.y);
                    for (int k = 0; k < 3; k++)
                    {
                        float2 z = q - float2(k == 0 ? -0.22 : (k == 1 ? 0.22 : 0.0), 0.0);
                        z /= float2(k == 2 ? 0.54 : 0.57, 0.57);
                        float r = length(z) + 0.045 * sin(atan2(z.y, z.x) * 7.0 + (float)k);
                        half3 caustic = k == 0 ? _Caustic0.rgb : (k == 1 ? _Caustic1.rgb : _Caustic2.rgb);
                        color = lerp(color, caustic, (1.0 - step(1.0, r)) * step(0.0, _Awakening));
                    }

                    float c = cos(-0.42), s = sin(-0.42);
                    float2 white = float2(c * (q.x + 0.05) - s * q.y, s * (q.x + 0.05) + c * q.y);
                    float core = length(white / float2(0.20, 0.48))
                        + 0.06 * sin(atan2(white.y, white.x) * 5.0);
                    color = lerp(color, lerp(half3(0.96, 0.98, 1.0), _EdgeColor.rgb, 0.035),
                        (1.0 - step(1.0, core)) * step(0.0, _Awakening));
                }

                // 欧泊（pearl family，kind 1）：圆顶蛋面 + voronoi 变彩。
                // 这一路不用切工平面；相机按 pearl.glsl originalMain 的水平半宽 2.0 取景。
                if (false && opal)
                {
                    float2 uv2 = (snapped * 2.0 - resolution) / resolution;
                    float pc = cos(_ViewPitch), ps = sin(_ViewPitch);
                    float3 pView = float3(0.0, ps, pc);
                    float3 pUp = float3(0.0, pc, -ps);
                    float3 pRight = float3(1.0, 0.0, 0.0);
                    float hw = 2.0;
                    float aspect = resolution.y / resolution.x;
                    float3 pRd = -pView;
                    float3 pRo = float3(0.0, _ViewTarget.y, 0.0) + pView * 6.0
                        + pRight * uv2.x * hw + pUp * uv2.y * hw * aspect;
                    float3 pLr = WorldDir(pRo);
                    float3 pLd = WorldDir(pRd);
                    float pt;
                    if (PearlHit(pLr, pLd, pt))
                    {
                        float3 pp = pLr + pLd * pt;
                        float3 pn = PearlNormal(pp);
                        found = true;
                        alpha = 1.0;
                        color = PearlShade(pp, pn, pLd);
                        float pRim = pow(1.0 - max(dot(RotateDir(pn), pView), 0.0), 8.0);
                        color = lerp(color, half3(0.13, 0.20, 0.27), pRim * 0.45);

                        // 参考帧欧泊表面的白色十字星（4 枚，屏幕空间，1 画布像素宽）。
                        float2 starOffsets[4] = {
                            float2(-0.20, 0.02), float2(0.12, -0.12),
                            float2(0.25, 0.04), float2(-0.02, 0.14)
                        };
                        float star = 0.0;
                        for (int st = 0; st < 4; st++)
                        {
                            float2 qs = round((uv2 - (float2(0.0, -0.07) + starOffsets[st]))
                                * resolution.y * 0.5);
                            float arm = 32.0;
                            float plus = max(
                                (1.0 - step(2.0, abs(qs.x))) * (1.0 - step(arm, abs(qs.y))),
                                (1.0 - step(2.0, abs(qs.y))) * (1.0 - step(arm * 0.8, abs(qs.x))));
                            star = max(star, plus);
                        }
                        color = lerp(color, half3(1.0, 1.0, 1.0), star);

                        float rimPixel = 0.0;
                        float2 du = float2(pxScale * 2.0 / resolution.x, 0.0);
                        float2 dv = float2(0.0, pxScale * 2.0 / resolution.y);
                        for (int j = 0; j < 4; j++)
                        {
                            float2 q2 = uv2 + (j == 0 ? du : (j == 1 ? -du : (j == 2 ? dv : -dv)));
                            float3 ro2 = float3(0.0, _ViewTarget.y, 0.0) + pView * 6.0
                                + pRight * q2.x * hw + pUp * q2.y * hw * aspect;
                            float t2;
                            if (!PearlHit(WorldDir(ro2), pLd, t2))
                                rimPixel = 1.0;
                        }
                        if (_CompletedOutline > 0.5)
                            color = lerp(color, half3(0.015, 0.015, 0.015), rimPixel * _RimStrength);
                    }
                }
                else
                {
                    float t, z;
                    float3 n, en;
                    found = Hit(o, d, t, z, n, en) && t > 0.0;

                if (found)
                {
                    alpha = 1.0;
                    float3 p = o + d * t;

                    // 1 个画布像素 = k 个屏幕像素：轮廓/棱线在 PostLine 降采样后连续。
                    float3 dx = RotateDir(right * 5.6 / (_Zoom * resolution.y) * pxScale)
                        / max(_SourceScale, 0.0001);
                    float3 dy = RotateDir(up * 5.6 / (_Zoom * resolution.y) * pxScale)
                        / max(_SourceScale, 0.0001);

                    if (opal)
                    {
                        color = OpalFacetShade(p, n, d);
                        // 参考帧欧泊表面的白色十字星（4 枚，屏幕空间，1 画布像素宽）。
                        float2 starOffsets[5] = {
                            float2(-0.20, 0.02), float2(0.12, -0.12),
                            float2(0.25, 0.04), float2(-0.02, 0.14),
                            float2(0.02, -0.02)
                        };
                        float2 uv2 = (snapped * 2.0 - resolution) / resolution;
                        float star = 0.0;
                        for (int st = 0; st < 5; st++)
                        {
                            float2 qs = round((uv2 - (float2(0.0, -0.07) + starOffsets[st]))
                                * resolution.y * 0.5);
                            float arm = 40.0;
                            float plus = max(
                                (1.0 - step(3.0, abs(qs.x))) * (1.0 - step(arm, abs(qs.y))),
                                (1.0 - step(3.0, abs(qs.y))) * (1.0 - step(arm * 0.8, abs(qs.x))));
                            star = max(star, plus);
                        }
                        color = lerp(color, half3(1.0, 1.0, 1.0), star);

                        float opalRim = 0.0;
                        float opalBorder = 0.0;
                        float3 opalOffsets[4];
                        opalOffsets[0] = dx; opalOffsets[1] = -dx;
                        opalOffsets[2] = dy; opalOffsets[3] = -dy;
                        for (int oj = 0; oj < 4; oj++)
                        {
                            float a2, b2;
                            float3 nn, ee;
                            if (!Hit(o + opalOffsets[oj], d, a2, b2, nn, ee) || a2 < 0.0)
                                opalRim = 1.0;
                            else if (dot(nn, n) < 0.995)
                                opalBorder = 1.0;
                        }
                        // 切面棱上的白色反光：让整颗石头“碎闪”起来。
                        color = lerp(color, half3(1.0, 0.99, 0.95), opalBorder * 0.45);
                        if (_CompletedOutline > 0.5)
                            color = lerp(color, half3(0.015, 0.015, 0.015), opalRim * _RimStrength);
                    }
                    else
                    {
                    bool planed = false;
                    float3 px = dx - d * dot(n, dx) / dot(n, d);
                    float3 py = dy - d * dot(n, dy) / dot(n, d);

                    int count = (int)_PlaneCount;
                    for (int i = 0; i < 256; i++)
                    {
                        if (i >= count) break;
                        float4 plane = LOAD_TEXTURE2D(_PlanesTex, int2(i, 0));
                        float3 m = plane.xyz;
                        if (dot(m, n) > 0.9999 && abs(plane.w - dot(m, p)) < 0.002)
                            planed = true;
                    }

                    float3 soft = n;
                    float light = 0.36 + 0.64 * max(0.0, dot(WorldDir(soft), normalize(float3(-2, 4, 3))));
                    half3 opaque = half3(0.61, 0.65, 0.73) * light;
                    half3 glass = Optical(p, d, n);
                    float peak = max(glass.r, max(glass.g, glass.b));
                    if (_Kind < 3.5 || _Kind > 4.5)
                    {
                        glass = pow(glass / (glass + 0.34), half3(0.88, 0.88, 0.88));
                        glass = lerp(glass * lerp(_Tint.rgb, half3(1.0, 1.0, 1.0), 0.3) * 1.25,
                            glass, smoothstep(0.83, 0.98, peak));
                    }

                    float facing = max(0.0, dot(WorldDir(n), normalize(float3(-2, 4, 3))));
                    half3 face = lerp(_ShadeDark.rgb, _CutColor.rgb, smoothstep(0.05, 0.68, facing));
                    face = lerp(face, _ShadeLight.rgb, pow(facing, 3.0) * 0.20);
                    if (_Kind < 3.5 || _Kind > 4.5)
                        glass = lerp(glass, face, _FaceMix * (1.0 - smoothstep(0.88, 0.99, peak)));

                    float flash = pow(max(0.0, dot(WorldDir(n),
                        normalize(normalize(float3(-1, 2, 2)) - rd))), 100.0);
                    glass = lerp(glass, half3(1.0, 0.995, 0.97), flash * 0.9);

                    float band = floor(light * 3.0) / 3.0;
                    half3 raw = _RawColor.rgb * (0.68 + 0.38 * band)
                        * (1.0 - step(0.83, Hash13(floor(p * 7.0))) * 0.10);
                    opaque = planed ? face * (0.78 + 0.22 * light) : raw;

                    float target = planed ? step(0.999, dot(n, _InjectNormal.xyz)) : 0.0;
                    float radius = max(0.0, _Awakening - 0.13) * 4.8;
                    float distanceToInject = length(p - _InjectPoint.xyz);
                    float polish = _Awakening > 0.13 ? 1.0 - step(radius, distanceToInject) : 0.0;
                    color = lerp(opaque, glass, polish);

                    float dose = smoothstep(-0.015, 0.10, _Awakening)
                        * (1.0 - smoothstep(0.29, 0.46, _Awakening));
                    float reach = max(0.0, _Awakening + 0.033) * 5.0;
                    float fill = 1.0 - step(reach, length(p - _InjectPoint.xyz));
                    color = lerp(color, half3(1.0, 0.99, 0.92), target * dose * fill);

                    float wave = (1.0 - step(max(fwidth(distanceToInject), 0.006) * 0.5,
                        abs(distanceToInject - radius))) * step(0.13, _Awakening)
                        * (1.0 - step(0.75, _Awakening));
                    color = lerp(color, _EdgeColor.rgb, wave);

                    float border = 0.0, rim = 0.0;
                    float3 offsets[4];
                    offsets[0] = dx; offsets[1] = -dx; offsets[2] = dy; offsets[3] = -dy;
                    for (int j = 0; j < 4; j++)
                    {
                        float a2, b2;
                        float3 nn, ee;
                        if (!Hit(o + offsets[j], d, a2, b2, nn, ee) || a2 < 0.0)
                            rim = 1.0;
                        else if (dot(nn, n) < _EdgeThreshold)
                            border = 1.0;
                    }

                    half3 localEdge = _EdgeColor.rgb;
                    half3 edgeInk = lerp(localEdge * (0.72 + 0.28 * facing), half3(1.0, 1.0, 1.0),
                        polish * flash * 0.8);
                    edgeInk = lerp(edgeInk, lerp(localEdge, _ShadeDark.rgb,
                        step(0.72, dot(color, half3(0.299, 0.587, 0.114))) * 0.62), _LineClarity);
                    color = lerp(color, edgeInk, border * (planed ? 1.0 : 0.0)
                        * lerp(0.82, 1.0, _LineClarity) * polish);
                    if (_CompletedOutline > 0.5)
                        color = lerp(color, half3(0.015, 0.015, 0.015), rim * _RimStrength);
                    else
                        color = lerp(color, lerp(_RawColor.rgb, _ShadeDark.rgb, 0.6) * 0.24, rim);
                    }
                }

                // 原作星芒：中心十字，随唤醒时长变长。
                if (!opal && _StarGain > 0.0 && _Awakening > 0.10 && _Awakening < 0.65)
                {
                    float3 v = center + WorldDir(_InjectPoint.xyz);
                    float2 cc = float2(dot(v - _ViewTarget.xyz, right),
                        dot(v - _ViewTarget.xyz, up)) * _Zoom / 2.8;
                    float2 q = round((uv - cc) * resolution.y * 0.5);
                    float arm = 14.0 * pow(sin((_Awakening - 0.10) / 0.55 * PI), 0.7);
                    float star = max((1.0 - step(0.5, abs(q.x))) * (1.0 - step(arm, abs(q.y))),
                        (1.0 - step(0.5, abs(q.y))) * (1.0 - step(arm * 0.76, abs(q.x))));
                    color = lerp(color, half3(1.0, 1.0, 1.0), star);
                    alpha = max(alpha, star);
                }
                }

                // 所有材质家族共用同一条收尾：量化（欧泊 47 级 / 切割宝石 31 级）→ sRGB→线性。
                if (found)
                {
                    float levels = opal ? 47.0 : 31.0;
                    color = floor(clamp(color, 0.0, 1.0) * levels + 0.5) / levels;
                }
                if (_LinearOutput > 0.5)
                {
                    // 原版色值是显示空间；本工程 PostLine 末端做 sRGB 编码，
                    // 这里先转线性，编码后才恢复原对比度（否则整图发白）。
                    color = color <= 0.04045
                        ? color / 12.92
                        : pow((color + 0.055) / 1.055, 2.4);
                }
                return half4(color, alpha);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
