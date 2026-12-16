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
            struct Varyings
            {
                float4 positionHCS:SV_POSITION;
                float3 ws:TEXCOORD0;
                float2 flow:TEXCOORD1;
            };
            Varyings vert(float4 vertex:POSITION,float2 flow:TEXCOORD0)
            {
                Varyings output;
                output.ws=TransformObjectToWorld(vertex.xyz);
                output.positionHCS=TransformWorldToHClip(output.ws);
                output.flow=flow;
                return output;
            }
            float RiverWash(float2 st,float t)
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
                return wash*(1-.62*step(.71,CloudSeaNoise(float2(st.x*.3+.17*t,st.y*12+t*1.8))));
            }

            half4 frag(Varyings i):SV_Target
            {
                float3 w=CloudSeaArtPixelWorld(i.ws, i.positionHCS.xy);
                float2 st=float2(w.z-w.x, 80-w.x-w.z)*.70710678;
                float t=_Time.y;
                half3 color=_Paper.rgb;
                if (_Kind < .5)
                {
                    float wash=RiverWash(st,t);
                    // 岸上渗泉仍以浅宣为主，区别于真正出界的河面。
                    if (w.y>1)
                    {
                        float pearls=step(.61,CloudSeaNoise(st*float2(4.1,.84)+float2(0,t*1.6)));
                        wash=.42+.13*CloudSeaNoise(st*float2(.31,.55))-.29*pearls;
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
                else if (_Kind < 4.5)
                {
                    float fog=CloudSeaNoise(float2(.5*st.x+.08*t,st.y));
                    color=lerp(_Paper.rgb,_Wash.rgb,.17+.33*step(.59,fog));
                }
                else
                {
                    // 同一笔水纹沿弯道向下游。高处清而匀、离槽聚成白练、激水过轮才散。
                    float speed=_Kind<5.5 ? .77 : _Kind<6.5 ? 2.62 : _Kind<7.5 ? 1.26 : 3.19;
                    float section=abs(i.flow.x-.5)*2;
                    float s=i.flow.y - t*speed;
                    float clear=CloudSeaNoise(float2(i.flow.x*5.9+w.y*.04,s*2.89));
                    float flick=CloudSeaNoise(float2(i.flow.x*10.2,s*1.21))*.64+clear*.36;
                    float foam=smoothstep(.55,.66,flick-saturate(section-.6)*.15);
                    if (_Kind < 5.5)
                    {
                        color=lerp(_Paper.rgb,_Wash.rgb, .42+.27*smoothstep(.04,.83,section)-.4*foam);
                    }
                    else if (_Kind < 6.5)
                    {
                        float ink=.04+.27*smoothstep(.68,1,section)+.29*smoothstep(.49,.79,clear);
                        color=lerp(_Paper.rgb,_Wash.rgb,saturate(ink-.55*foam));
                    }
                    else if (_Kind < 7.5)
                    {
                        // 尾水进入原河色，不把它画成粘在河面上的第二条白边。
                        float flow=(1-smoothstep(.53,1,section))*(1-smoothstep(9,12.5,i.flow.y));
                        float wash=RiverWash(st,t);
                        color=lerp(_Paper.rgb,_Wash.rgb,lerp(wash,.38-.37*foam,flow*.74));
                    }
                    else
                    {
                        float ink=.32+.22*clear+.14*section-.32*foam;
                        color=lerp(_Paper.rgb,_Wash.rgb,saturate(ink));
                    }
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
