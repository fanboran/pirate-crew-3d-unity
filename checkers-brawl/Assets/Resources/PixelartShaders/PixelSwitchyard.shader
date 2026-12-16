Shader "CheckersBrawl/PixelSwitchyard"
{
    Properties
    {
        _OutlinePriority ("Outline priority", Range(0,255)) = 96
        _CreaseMode ("Crease mode", Float) = 1
        _NoOutline ("No outline", Float) = 0
        _Housing ("Background instrument", Float) = 0
        _SignalSpeed ("Signal metres/second", Float) = 2.65
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
        float _OutlinePriority, _CreaseMode, _NoOutline, _Housing, _SignalSpeed;
        CBUFFER_END
        float4 _SwitchyardEcho;
        float _OutlineId;

        struct InData
        {
            float4 vertex : POSITION;
            float3 normal : NORMAL;
            float2 signalUV : TEXCOORD0;
        };
        struct OutData
        {
            float4 clipPos : SV_POSITION;
            float3 ws : TEXCOORD0;
            half3 normal : TEXCOORD1;
            float2 signalUV : TEXCOORD2;
        };
        OutData SignalVertex(InData i)
        {
            OutData o;
            o.ws = TransformObjectToWorld(i.vertex.xyz);
            o.clipPos = TransformWorldToHClip(o.ws);
            o.normal = TransformObjectToWorldNormal(i.normal);
            o.signalUV = i.signalUV;
            return o;
        }
        void KeepView()
        {
            // 从背后观察时隐藏大钟与机柜，不能遮挡可落脚区域。
            if (_Housing > .5)
            {
                float2 eye = UNITY_MATRIX_V[2].xz;
                clip(dot(eye, float2(.7071068,.7071068)) + .08);
            }
        }
        ENDHLSL

        Pass
        {
            Name "SwitchyardForward"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite On
            Cull Back
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex SignalVertex
            #pragma fragment ReadSignal
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #include "CloudSeaCommon.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

            // 与 machining.py 同序。盘面保留大块绿黑空白，明度最顶两档只给焊点和信号头。
            static const float3 Inks[26] = {
                float3(5,15,21), float3(15,39,46), float3(42,87,82), float3(23,74,58),
                float3(20,56,47), float3(217,255,226), float3(109,189,162), float3(230,169,79),
                float3(145,77,47), float3(107,104,175), float3(39,156,94), float3(52,248,147),
                float3(184,241,84), float3(234,255,222), float3(255,200,74), float3(57,222,205),
                float3(246,107,46), float3(36,235,126), float3(165,244,99), float3(9,37,38),
                float3(10,27,31), float3(11,41,35), float3(102,252,165), float3(106,180,137),
                float3(16,70,59), float3(255,250,164)
            };
            half4 ReadSignal(OutData i) : SV_Target
            {
                KeepView();
                float3 ws = CloudSeaArtPixelWorld(i.ws, i.clipPos.xy);
                uint slot = (uint)clamp(round(i.signalUV.x), 0, 25);
                float3 rgb = Inks[slot] * (1.0/255);
                float3 n = normalize(i.normal);
                float dotL = dot(n,CloudSeaLightDir(normalize(float3(.35,.81,-.45))));
                float shadow = GetMainLight(TransformWorldToShadowCoord(ws)).shadowAttenuation;
                float t = floor(_Time.y*15.)/15.;
                if (slot < 10u)
                {
                    float light = (dotL > .52) ? 1.0 : ((dotL > .02) ? .82 : .59);
                    if (shadow < .55) light *= .56;
                    rgb *= light;
                    if (slot == 6u || slot == 7u)
                    {
                        float edge = step(.82,dotL);
                        rgb = lerp(rgb,Inks[5]/255.,edge*.22);
                    }
                    if ((slot == 3u || slot == 4u) && n.y>.90)
                    {
                        float2 grid = frac(float2(ws.x+ws.z,ws.x-ws.z)*.353553);
                        if (min(grid.x,grid.y)<.013) rgb *= .82;
                    }
                }
                else if (slot==17u || slot==18u)
                {
                    float p = frac((i.signalUV.y-t*_SignalSpeed)*.27);
                    rgb = p < .10 ? Inks[13]/255. : rgb*(p<.33 ? 1.0 : .67);
                }
                else if (slot==19u)
                {
                    float bands = floor(dot(ws,float3(-.276,.92,-.276))*9.-t*2.);
                    if (frac(bands*.25)<.25) rgb*=1.32;
                }
                // 交换机收到换手／落地信号，环波传过近邻导线，保留人物与准星的明度优势。
                if (_SwitchyardEcho.w>.5 && slot<=18u)
                {
                    float elapsed = _Time.y-_SwitchyardEcho.z;
                    float delta = length(ws.xz-_SwitchyardEcho.xy) - 9.*elapsed;
                    if (elapsed>=0. && elapsed<1.32 && abs(delta)<.26)
                        rgb = lerp(rgb,Inks[13]/255.,slot>=10u ? .75 : .16);
                }
                #ifndef UNITY_COLORSPACE_GAMMA
                    rgb = SRGBToLinear(saturate(rgb));
                #endif
                return half4(rgb, 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormals" }
            HLSLPROGRAM
            #pragma vertex SignalVertex
            #pragma fragment depthNormals
            half4 depthNormals(OutData i) : SV_Target
            {
                KeepView();
                return half4(normalize(i.normal), _OutlineId / 127.0);
            }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma vertex SignalVertex
            #pragma fragment depth
            half4 depth(OutData i) : SV_Target
            {
                KeepView();
                return 0;
            }
            ENDHLSL
        }
        UsePass "CheckersBrawl/PixelCyberspace/ShadowCaster"
    }
}
