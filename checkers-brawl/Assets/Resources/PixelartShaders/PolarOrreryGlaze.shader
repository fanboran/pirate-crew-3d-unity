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

        [NoScaleOffset] _PressureMask ("Compacted Snow", 2D) = "black" {}
        [Header(Outline)]
        _RimLightColor ("Rim Light Color", Color) = (0.48, 0.96, 0.92, 0.72)
        _OutlinePriority ("Outline Priority", Range(0, 255)) = 128
        _CreaseMode ("Crease Mode", Range(0, 3)) = 2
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
            half4 _RimLightColor;
            float _OutlinePriority;
            float _CreaseMode;
            float _NoOutline;
        CBUFFER_END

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

            // 不是透明物体。将斜切的纹理投到第二个有视差的“内冰层”，带出折光，
            // 同时保住游戏中可用的深度、实体轮廓、遮挡、地形碰撞与防穿透。
            half3 IceFace(float3 ws, float3 pivot, float3 n, float3 view, float lit, float bayer)
            {
                float depth = max(0.0, pivot.y - ws.y);
                float edge = 1.0 - saturate(dot(n,view));
                float vertical = 1.0 - abs(n.y);
                float seam = dot(ws.xz, float2(.792,.593)) + .20 * ws.y;
                float2 uv = float2(seam,ws.y);
                float warp = CloudSeaNoise(uv * float2(.65,.48));
                float2 inner = uv + view.xy * .26 + n.xz * .27;
                float prism = CloudSeaNoise(float2(inner.x * 2.32 + inner.y * .22, inner.y * .33));
                float strata = CloudSeaNoise(float2(uv.x * .43, uv.y * 1.95) + warp * .87);
                float band = lit + (bayer - .5) * .036;
                float sunlight = step(.29,band)*.38 + step(.48,band)*.37 + step(.70,band)*.25;
                float sparkle = (step(.57,prism)*.13 + step(.74,prism)*.21) * vertical;
                float pressure = step(.34,strata) - step(.69,strata);
                float column = sparkle + (1.0 - pressure) * .065;
                float blueCore = saturate(1.0 - depth * .19);
                float backlit = edge * edge + vertical * (.19 + blueCore * .29);
                float transmission = saturate(.52 * backlit + column);
                float under = 1.0 - step(.1,_SnowBlend);
                float cut = step(.24,_SnowBlend) * step(_SnowBlend,.52);
                half3 ice = lerp(_ShadeColor.rgb,_BaseColor.rgb, sunlight + .045);
                ice = lerp(ice, _SubsurfaceColor.rgb, transmission * (.74 - .47 * under));
                // 岸顶的透光蓝水线，根部暗至钴蓝。挑出极少数斜切反光，斜面才显示。
                float shelf = step(.02,depth) * (1.0 - smoothstep(.23,1.32,depth)) * vertical;
                ice = lerp(ice, _CrackColor.rgb, (.31 + .11 * prism) * shelf);
                float kink = abs(frac(seam * .82 - .58 * ws.y + warp * .69) - .5);
                float fissure = step(kink,.032) * step(.52,strata) * step(.32,vertical);
                float mica = step(.82,prism) * step(.49,strata);
                float reflection = fissure * .40 + mica * .29 + step(.81,edge) * .19;
                ice = lerp(ice,_CrackColor.rgb, saturate(reflection * (1.0 - under * .57)));
                float shine = step(.68,warp + dot(view,n) * .16) * cut;
                ice = lerp(ice,_SparkColor.rgb, shine * .38);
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
                float2 off = float2(.95/768, .84/528);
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
                if (_SnowBlend > .39 && _SnowBlend < .52 && n.y > .9)
                    result = FrozenPlate(ws,view,lit,bayer);
                else if (crust > .5)
                {
                    result = SnowCap(ws,lit,bayer);
                    if (_SnowBlend > .98) result = Tread(result,input.uv,bayer);
                }
                else
                    result = IceFace(ws,input.pivotWS,n,view,lit,bayer);
                float2 glintPos = lerp(float2(ws.x*.79 + ws.z*.60, ws.y), ws.xz, crust);
                float spark = Diamond(glintPos*1.08,_Time.y) * (.30 + .70*exposure) * step(.12,_SnowBlend);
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
