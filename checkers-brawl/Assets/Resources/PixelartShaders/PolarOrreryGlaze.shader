// 极夜星仪：共享冰川范式的深度、阴影与描边契约，替换面光与冰层。
Shader "CheckersBrawl/PolarOrreryGlaze"
{
    Properties
    {
        [Header(Glacier Ice And Frost)]
        _BaseColor ("Ice Sunlit Color", Color) = (0.48, 0.85, 0.98, 1)
        _ShadeColor ("Deep Ice Shadow Color", Color) = (0.11, 0.30, 0.58, 1)
        _SubsurfaceColor ("Subsurface Glacial Glow", Color) = (0.20, 0.88, 0.86, 1)
        _SnowColor ("Frost Cap Color", Color) = (0.93, 0.98, 1.0, 1)
        _SnowShadowColor ("Snow Shadow Color", Color) = (0.44, 0.60, 0.84, 1)
        _CrackColor ("Internal Fracture Color", Color) = (0.76, 0.96, 1.0, 1)
        _SparkColor ("Ice Specular Color", Color) = (1.0, 1.0, 1.0, 1)
        _SnowBlend ("Snow Top Blend (0=DeepIce 1=SnowCrust)", Range(0.0, 1.0)) = 0.35
        _DrySnow ("Dry Snow, no crystal glint", Range(0,1)) = 0

        [NoScaleOffset] _PressureMask ("Compacted Snow", 2D) = "black" {}
        [Header(Outline)]
        _RimLightColor ("Rim Light Color", Color) = (0.48, 0.96, 0.92, 0.72)
        _OutlinePriority ("Outline Priority", Range(0, 255)) = 128
        _CreaseMode ("Crease Mode", Range(0, 3)) = 0
        _NoOutline ("No Outline", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Geometry"
        }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            half4 _ShadeColor;
            half4 _SubsurfaceColor;
            half4 _SnowColor;
            half4 _SnowShadowColor;
            half4 _CrackColor;
            half4 _SparkColor;
            float _SnowBlend;
            float _DrySnow;
            half4 _RimLightColor;
            float _OutlinePriority;
            float _CreaseMode;
            float _NoOutline;
        CBUFFER_END

        float4 _PressureMask_TexelSize;
        TEXTURE2D(_PressureMask);
        SAMPLER(sampler_PressureMask);
        // 原雪面在碰撞面上方 8 mm；薄雪、压实和挤到两旁的雪脊由同一深度图驱动。
        float3 SnowSurface(float3 p, float2 uv)
        {
            float3 pos = TransformObjectToWorld(p);
            UNITY_BRANCH
            if (_SnowBlend > .98)
            {
                float d = SAMPLE_TEXTURE2D_LOD(_PressureMask,sampler_PressureMask,uv,0).r;
                float ridge = saturate(1 - abs(d - .28) * 4.2);
                pos.y += .062 * (1.0 - d) + .045 * ridge;
            }
            return pos;
        }
        ENDHLSL

        Pass
        {
            Name "PolarGlazeForward"
            Tags { "LightMode" = "UniversalForward" }

            Cull Back
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_instancing

            #include "CloudSeaCommon.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 positionWS  : TEXCOORD0;
                float3 normalWS    : TEXCOORD1;
                float3 pivotWS     : TEXCOORD2;
                float2 uv          : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionWS = SnowSurface(input.positionOS.xyz, input.uv);
                output.uv = input.uv;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.positionHCS = TransformWorldToHClip(output.positionWS);
                output.pivotWS = TransformObjectToWorld(float3(0, 0, 0));
                return output;
            }

            float GlacierBayer4(float2 artPx)
            {
                int2 idx = int2(fmod(abs(artPx), 4.0));
                int m[16] = {
                     0,  8,  2, 10,
                    12,  4, 14,  6,
                     3, 11,  1,  9,
                    15,  7, 13,  5
                };
                return (float(m[idx.y * 4 + idx.x]) + 0.5) / 16.0;
            }

            // 迎风面的雪有长、短两种起伏尺度。宽带是压实的雪壳，低洼处露出蓝冰；
            // 用同一条边界在亮侧压一条白线。轮廓在世界坐标采样，不随镜头漂。
            half3 SnowCap(float3 ws, float lit, float bayer)
            {
                float2 wind = float2(dot(ws.xz, float2(.928,.372)), dot(ws.xz, float2(-.372,.928)));
                float dune = CloudSeaNoise(wind * float2(.42,.72));
                float lee = CloudSeaNoise(wind * float2(.26,1.66) + dune * 1.42 + ws.y * .59);
                float ripple = CloudSeaNoise(wind * float2(.94,4.6) + dune * .82);
                float flow = dune * .44 + lee * .43 + ripple * .13 + (bayer - .5) * .024;
                // 三档白蓝面、两段冰层透光，中间保留大片安静的白。
                half3 fresh = _SnowColor.rgb;
                half3 frost = lerp(fresh, _BaseColor.rgb, .28);
                half3 color = lerp(fresh, frost, .48 * step(flow,.50) + .52 * step(flow,.402));
                color = lerp(color, _BaseColor.rgb, .40 * step(flow,.324));
                color = lerp(color, _CrackColor.rgb, .76 * step(flow,.237));
                float lip = step(.318,flow) * step(flow,.341);
                float tuft = step(.667,ripple) * step(.55,lee);
                color = lerp(color, _SparkColor.rgb, saturate(lip*.84 + tuft*.68));
                half3 shade = _SnowShadowColor.rgb;
                float exposure = .30 * step(.27,lit) + .33 * step(.47,lit) + .37 * step(.66,lit);
                return lerp(shade, color, exposure);
            }

            // 星点只有明暗在变；位置固定在冰晶上。每格稳态一个晶核，极少量亮成四角星。
            float Diamond(float2 location, float time)
            {
                float2 cell = floor(location);
                float2 polar = CloudSeaHash22(cell);
                float2 offset = abs(frac(location) - (.20 + .60 * polar));
                float pulse = saturate(sin(time * 2.3 + 47.0 * polar.y) * 5.0 - 4.0);
                float2 d = offset / max(.019, _PixelartUnitSize * .78);
                float core = step(max(d.x,d.y), .84);
                float star = step(min(d.x,d.y), .62) * step(max(d.x,d.y), 2.35);
                return step(.68, polar.x) * (core * .45 + star * pulse * .98);
            }

            // 从偏蓝的暗冰核往外是冷青透明层、下挠的稀疏压力纹和风吹积雪。层在冰体里连续，
            // 不把材质按面编号、不把光照一刀切成互不相干的硬色块。
            half3 IceFace(float3 ws, float3 pivot, float3 n, float3 view, float lit, float bayer)
            {
                float d = max(0.0, pivot.y - ws.y);
                float edge = 1.0 - saturate(dot(n,view));
                float vertical = 1.0 - abs(n.y);
                float seam = dot(ws.xz, float2(.793,.61)) + .16*ws.y;
                float crossWind = ws.z * .803 - ws.x * .596;
                float curl = CloudSeaNoise(float2(seam*.37, crossWind*.27 + ws.y*.41));
                float noise = CloudSeaNoise(float2(seam*.64+curl*.86, d*.81 + crossWind*.25));
                float drag = .82*curl + .43*noise + .26*sin(seam*.67);
                float flow = (d + drag) * .94 + .35 * CloudSeaNoise(float2(crossWind*.69,d*.22));
                float ribbon = frac(flow);
                float pressed = smoothstep(.07,.20,ribbon) * (1.0 - smoothstep(.33,.53,ribbon));
                float filament = (1.0 - smoothstep(.015,.072,abs(ribbon-.295))) * smoothstep(.36,.65,noise);
                float shear = smoothstep(.22,.72,curl);
                float split = frac(seam*.40-d*.18+crossWind*.18 + .55*curl);
                float inner = CloudSeaNoise(float2(seam * 1.46 + .26*view.x + drag, d*.25 + crossWind*.26 + .31*view.y));
                float prism = smoothstep(.35,.81, inner);
                float shade = saturate(.075 + lit*1.02 + (bayer-.5)*.016);
                float pigment = smoothstep(.05,.94,shade);
                half3 ice = lerp(_ShadeColor.rgb,_BaseColor.rgb,pigment);
                float depthGate = 1.0 - exp(-d*(.54+.24*curl));
                float tundra = smoothstep(.30,.93, .46*noise + .61*edge + .37*vertical);
                float transmission = saturate(.10 + .47 * prism + .31 * tundra + pressed*.12);
                ice = lerp(ice, _SubsurfaceColor.rgb, transmission * (1.0 - depthGate*.73));
                half3 abyss = lerp(_ShadeColor.rgb * half3(.30,.41,.77),
                                   _ShadeColor.rgb * half3(.63,.81,1.10), shear*.74+noise*.26);
                ice = lerp(ice, abyss, .93*depthGate * depthGate);
                float mote = (1-smoothstep(.021,.071,abs(split-.67)))*smoothstep(.54,.82,curl);
                // 背风的凹冰和向外的裂缝使用同一暗蓝，深处不泛白。
                ice = lerp(ice, abyss, (.32+.17*shear)*mote*vertical);
                float melt = .23 + .40*curl*noise;
                float frosted = (1-smoothstep(.018,.22,d-melt*.34))*vertical;
                frosted *= smoothstep(.16,.71,.52*noise + .65*prism);
                half3 snowLip = lerp(_BaseColor.rgb,_CrackColor.rgb,.42+.36*pigment);
                ice = lerp(ice, snowLip, frosted*.79);
                // 稀疏小压力裂透出蓝白，不随网格边、顶点或视角换位置；彩色内层仍带视差。
                ice = lerp(ice,_CrackColor.rgb, filament * vertical * (.30-.267*depthGate));
                float cut = step(.24,_SnowBlend) * step(_SnowBlend,.52);
                ice = lerp(ice,_SparkColor.rgb, smoothstep(.62,.96,prism) * cut * .26);
                return ice;
            }

            // 两种无雪表皮：漂移的冷色反光只在上层，交错压裂的接缝在下面。
            // 只算当前格与相邻 8 格，冰板上的裂痕始终固定在地面，不跟光跑。
            half3 FrozenPlate(float3 ws,float3 view,float lit,float bayer)
            {
                float2 xz = ws.xz;
                float2 drift = CloudSeaNoise2(xz * .64);
                float2 grid = xz * float2(.29,.43) + drift*.14 + .07*view.xz;
                float first = 10, second = 10, slab = 0;
                [unroll] for (int j=-1; j<=1; ++j)
                [unroll] for (int i=-1; i<=1; ++i)
                {
                    float2 neighbour = float2(i,j);
                    float2 h = CloudSeaHash22(floor(grid) + neighbour);
                    float2 r = neighbour + .11 + .78*h - frac(grid);
                    float d = dot(r,r);
                    second = min(second, max(first,d));
                    slab = d < first ? h.x : slab;
                    first = min(first,d);
                }
                float crack = sqrt(second) - sqrt(first);
                float seam = step(crack,.015 + drift.x * .010) * step(.23,drift.y);
                float inner = step(crack,.044) - seam;
                float t = _Time.y * .14;
                float shine = CloudSeaNoise(float2(xz.x*.23 - xz.y*.16 + t, xz.y*.48 + view.z*.46));
                float shade = saturate(.11 + .78 * lit + (slab-.55)*.25);
                half3 c = lerp(_ShadeColor.rgb,_BaseColor.rgb,shade);
                c = lerp(c, _SubsurfaceColor.rgb,.26*step(.51,shine) + .18*step(.66,shine));
                float crease = abs(frac(xz.x*.41 + xz.y*1.52 + drift.x*.24) - .5);
                float glitter = step(crease,.079) * step(.60,shine) * step(.19,drift.y);
                c = lerp(c, _ShadeColor.rgb, .14 * inner);
                return lerp(c, _CrackColor.rgb, .51*seam + .43*glitter);
            }

            half3 Tread(half3 c, float2 uv, float bayer)
            {
                float pressure = SAMPLE_TEXTURE2D_LOD(_PressureMask,sampler_PressureMask,uv,0).r;
                float2 off = _PressureMask_TexelSize.xy * float2(.95,.84);
                float grad = SAMPLE_TEXTURE2D_LOD(_PressureMask,sampler_PressureMask,uv + off,0).r
                    - SAMPLE_TEXTURE2D_LOD(_PressureMask,sampler_PressureMask,uv - off,0).r;
                float d = pressure + (bayer-.5)*.055;
                float darkEdge = .34*step(.27,d) + .29*step(.095,grad) + .10*step(.78,d);
                c = lerp(c,_SnowShadowColor.rgb * half3(.66,.72,.87), darkEdge * step(.05,pressure));
                float lip = step(.032,d)*step(d,.26) + step(grad,-.24)*.6;
                return lerp(c,_SparkColor.rgb, saturate(lip)*.89);
            }

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float3 ws = CloudSeaArtPixelWorld(input.positionWS, input.positionHCS.xy);
                float3 n = normalize(input.normalWS);
                float3 view = normalize(GetWorldSpaceViewDir(ws));
                float3 sun = CloudSeaLightDir(normalize(float3(.45,.85,-.3)));
                float bayer = GlacierBayer4(floor(input.positionHCS.xy / max(_PixelartSamplingScale,1.0)));
                Light key = GetMainLight(TransformWorldToShadowCoord(ws));
                float exposure = step(.45,key.distanceAttenuation * key.shadowAttenuation);
                float lit = saturate(dot(n,sun)*.66 + .34) * lerp(.32,1.0,exposure);
                float crust = step(.59,_SnowBlend) * step(.51,n.y);
                half3 result;
                UNITY_BRANCH
                if (_SnowBlend > .953 && _SnowBlend < .974)
                {
                    // UV.x 是沉降求解得到的雪深（米），不是装饰贴图透明度。
                    float depth = input.uv.x;
                    float grain = CloudSeaNoise(ws.xz * 21.2 + ws.y * float2(13.2,9.6));
                    half3 powder = lerp(_SnowShadowColor.rgb, _SnowColor.rgb,
                                            .43 + .57*smoothstep(.30,.69,lit));
                    powder *= 1.0 - (1.0-smoothstep(.16,.62,grain))*.068;
                    float dust = smoothstep(.014,.072,depth + .019*(grain-.5)+(bayer-.5)*.012);
                    half3 slush = lerp(_ShadeColor.rgb,_BaseColor.rgb, .52 + .48*lit);
                    result = lerp(slush,powder,dust);
                }
                else if (_DrySnow > .5)
                {
                    // 柔和漫反射只依赖阳向和雪粒，不因屋檐朝侧面突然切到冰晶反光。
                    float grain = CloudSeaNoise(ws.xz * 16.4 + ws.y * float2(10.2,7.3));
                    float diffuse = smoothstep(.10,.80,lit * .87 + .08*n.y);
                    result = lerp(_SnowShadowColor.rgb, _SnowColor.rgb, .22 + .78*diffuse)
                        * (.953 + smoothstep(.19,.78,grain)*.047);
                }
                else if (_SnowBlend > .39 && _SnowBlend < .52 && n.y > .9)
                    result = FrozenPlate(ws,view,lit,bayer);
                else if (crust > .5)
                {
                    result = SnowCap(ws,lit,bayer);
                    if (_SnowBlend > .98) result = Tread(result,input.uv,bayer);
                }
                else
                    result = IceFace(ws,input.pivotWS,n,view,lit,bayer);
                float2 glintPos = lerp(float2(ws.x*.79 + ws.z*.60, ws.y), ws.xz, crust);
                float spark = 0.0;
                UNITY_BRANCH
                if (_DrySnow < .5)
                    spark = Diamond(glintPos*1.08,_Time.y) * (.30 + .70*exposure) * step(.12,_SnowBlend);
                return half4(lerp(result, _SparkColor.rgb,saturate(spark)),1);
            }
            ENDHLSL
        }

        // 纯雪表皮不投影，实心的雪架沿用母格的投影 pass。深度和法线用实际挤压后的位置。
        UsePass "CheckersBrawl/PixelGlacierIce/ShadowCaster"
        HLSLINCLUDE
        struct SurfaceIn
        {
            float3 p : POSITION;
            float3 n : NORMAL;
            float2 uv : TEXCOORD0;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };
        struct SurfaceOut
        {
            float4 h : SV_POSITION;
            float3 n : TEXCOORD0;
            UNITY_VERTEX_INPUT_INSTANCE_ID
            UNITY_VERTEX_OUTPUT_STEREO
        };
        SurfaceOut DepthVert(SurfaceIn v)
        {
            SurfaceOut o;
            UNITY_SETUP_INSTANCE_ID(v);
            UNITY_TRANSFER_INSTANCE_ID(v,o);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
            o.h = TransformWorldToHClip(SnowSurface(v.p,v.uv));
            o.n = TransformObjectToWorldNormal(v.n);
            return o;
        }
        ENDHLSL
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On
            ColorMask 0
            Cull Back
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex DepthVert
            #pragma fragment DepthFrag
            #pragma multi_compile_instancing
            half4 DepthFrag(SurfaceOut input) : SV_Target { return 0; }
            ENDHLSL
        }
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormals" }
            ZWrite On
            ZTest LEqual
            Cull Back
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex DepthVert
            #pragma fragment NormalsFrag
            #pragma multi_compile_instancing
            float _OutlineId;
            half4 NormalsFrag(SurfaceOut input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                return half4(normalize(input.n),_OutlineId / 127.0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
