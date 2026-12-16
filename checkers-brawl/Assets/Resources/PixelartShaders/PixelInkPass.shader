Shader "CheckersBrawl/PixelInkPass"
{
    Properties
    {
        _Paper ("宣纸", Color) = (.93,.90,.83,1)
        _Wash ("淡墨", Color) = (.64,.74,.70,1)
        _Kind ("晕染类别", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry+5" }
        // 只写背景深度，不领物体编号。这样水下的崖脚被遮住，远峰与有雾的水面仍然留白。
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Cull Off ZWrite On ZTest LEqual
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "CloudSeaCommon.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Paper;
                half4 _Wash;
                float _Kind;
            CBUFFER_END
            struct Varyings { float4 positionHCS:SV_POSITION; float3 ws:TEXCOORD0; };
            Varyings vert(float4 vertex:POSITION)
            {
                Varyings output;
                output.ws=TransformObjectToWorld(vertex.xyz);
                output.positionHCS=TransformWorldToHClip(output.ws);
                return output;
            }
            half4 frag(Varyings i):SV_Target
            {
                float3 w=CloudSeaArtPixelWorld(i.ws, i.positionHCS.xy);
                float2 st=float2(w.z-w.x, 80-w.x-w.z)*.70710678;
                float t=_Time.y;
                half3 color=_Paper.rgb;
                if (_Kind < .5)
                {
                    // 峡水循两道转折从崖下往画外流。水纹舍弃法线碎闪，用断笔分出三种水深。
                    float r=sin(st.y*.114+1.9)*3.4;
                    float course=-18+29*smoothstep(-10,13,-st.y)+r;
                    float grain=CloudSeaNoise(st*float2(.31,.55));
                    float channel=1-smoothstep(4,13,abs(st.x-course)+grain*2.5);
                    float bank=(1-smoothstep(14,24,st.y))*(1-.75*smoothstep(18,32,-st.y));
                    float pool=1-smoothstep(18,29,abs(st.y)+.28*abs(st.x));
                    float ripple=CloudSeaNoise(st*float2(.5,4.9)+float2(.18*t,.63*t));
                    float wash=(.08+.55*channel+.27*pool+.085*step(.63,grain))*bank;
                    wash+=.15*step(.69,ripple)*(.2+channel)*bank;
                    wash*=1-.62*step(.71,CloudSeaNoise(float2(st.x*.3+.17*t,st.y*12+t*1.8)));
                    // 岸上渗泉仍以浅宣为主，区别于真正出界的河面。
                    if (w.y>1)
                    {
                        float pearls=step(.61,CloudSeaNoise(st*float2(4.1,.84)+float2(0,t*1.6)));
                        wash=.42+.13*grain-.29*pearls+.085*step(.68,ripple);
                    }
                    color=lerp(_Paper.rgb,_Wash.rgb,wash);
                }
                else if (_Kind < 1.5)
                {
                    float streak=CloudSeaNoise(float2(st.x*2.6,w.y*.43+2.18*t));
                    float thread=CloudSeaNoise(float2(st.x*9.7,w.y*.72+5.6*t));
                    float mist=(.45+.32*step(.58,thread)+.2*step(.49,streak))*smoothstep(-.3,.55,w.y);
                    color=lerp(_Paper.rgb,_Wash.rgb,1-mist);
                }
                else if (_Kind < 2.5)
                {
                    // 远山下半入云，墨浓度随高度而不是镜头距离走，转镜保持层次。
                    float value=smoothstep(.2,9,w.y)+.15*CloudSeaNoise(st*.72);
                    color=lerp(_Paper.rgb,_Wash.rgb,saturate(floor(value*5)*.2));
                }
                else if (_Kind < 3.5)
                {
                    float breakInk=step(.65,CloudSeaNoise(float2(.24*st.x+t*.012,w.y*2.4)));
                    color=lerp(_Paper.rgb,_Wash.rgb,.92-breakInk*.13);
                }
                else
                {
                    float fog=CloudSeaNoise(float2(.5*st.x+.08*t,st.y));
                    color=lerp(_Paper.rgb,_Wash.rgb,.17+.33*step(.59,fog));
                }
                return half4(color,1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormals" }
            ZWrite On ZTest LEqual Cull Off
            HLSLPROGRAM
            #pragma vertex DepthVertex
            #pragma fragment DepthFrag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            float4 DepthVertex(float4 vertex : POSITION) : SV_POSITION
            {
                return TransformObjectToHClip(vertex.xyz);
            }
            half4 DepthFrag() : SV_Target { return half4(0,1,0,0); }
            ENDHLSL
        }
    }
    Fallback Off
}
