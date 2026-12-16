Shader "CheckersBrawl/PixelInkEscarpment"
{
    Properties
    {
        _PaperColor ("宣纸", Color) = (.93,.90,.83,1)
        _MidInkColor ("淡墨", Color) = (.32,.41,.42,1)
        _DarkInkColor ("焦墨", Color) = (.13,.17,.20,1)
        _QingLvColor ("石绿", Color) = (.36,.55,.45,1)
        _Summit ("峰体", Float) = 0
        _RimLightColor ("Rim", Color) = (.95,.92,.86,0)
        _OutlinePriority ("Outline Priority", Range(0,255)) = 64
        _CreaseMode ("Crease Mode", Range(0,3)) = 0
        _NoOutline ("No Outline", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        Pass
        {
            Name "InkEscarpment"
            Tags { "LightMode"="UniversalForward" }
            Cull Back
            ZWrite On
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "CloudSeaCommon.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _PaperColor, _MidInkColor, _DarkInkColor, _QingLvColor, _RimLightColor;
                float _Summit, _OutlinePriority, _CreaseMode, _NoOutline;
            CBUFFER_END
            struct InData
            {
                float4 p:POSITION;
                float3 n:NORMAL;
                float2 detail:TEXCOORD0;
            };
            struct Data
            {
                float4 clip:SV_POSITION;
                float3 world:TEXCOORD0;
                float3 normalWS:TEXCOORD1;
                float2 detail:TEXCOORD2;
            };
            Data vert(InData i)
            {
                Data o;
                o.world=TransformObjectToWorld(i.p.xyz);
                o.clip=TransformWorldToHClip(o.world);
                o.normalWS=TransformObjectToWorldNormal(i.n);
                o.detail=i.detail;
                return o;
            }
            half4 frag(Data i):SV_Target
            {
                float3 ws=CloudSeaArtPixelWorld(i.world,i.clip.xy);
                float3 n=normalize(i.normalWS);
                float3 ray=CloudSeaLightDir(normalize(float3(.45,.85,-.3)));
                float shadow=GetMainLight(TransformWorldToShadowCoord(ws)).shadowAttenuation;
                // 墨色只随岩面的真实凹凸及连续的笔触坐标变换，不读取三角形或材质分片编号。
                float2 p=float2(ws.z-ws.x,80-ws.x-ws.z)*.70710678;
                float h=ws.y;
                float pool=CloudSeaNoise(p*.41+float2(-h*.04,.053*h));
                float drift=CloudSeaNoise(float2(.7*p.x+.42*p.y,h*.38));
                float axis=p.x*.86 + p.y*.53 + .29*drift + .12*h;
                float dry=CloudSeaNoise(float2(axis*4.3,h*.95+pool*3.1));
                float scratch=CloudSeaNoise(float2(axis*11.6,h*1.7+drift));
                float edge=i.detail.y*(1-_Summit);
                float stroke=.48*pool+.32*drift+.2*dry;
                float plane=saturate(.43+.44*dot(n,ray)+.21*edge+.14*(n.y-.25)
                    +.46*(stroke-.5)-.17*(1-shadow));
                // 皴擦留出大块整墨，沿水汽和受光缓慢破边，避免整片糊成连续渐变。
                float tone=lerp(plane,floor(plane*6+.5)/6,.52);
                half3 base=lerp(_DarkInkColor.rgb,_MidInkColor.rgb,saturate(tone*1.44));
                float light=smoothstep(.66,.92,tone);
                base=lerp(base,_PaperColor.rgb,.42*light);
                float crest=1-smoothstep(.05,.84+pool*.83,i.detail.x-.17*dry);
                float moss=lerp(crest,smoothstep(.04,.84,n.y+.31*(pool-.5)),_Summit);
                float verdure=saturate(.56*moss + .3*smoothstep(.49,.68,stroke+.05*edge));
                half3 pigment=_QingLvColor.rgb*(.6+.51*tone);
                base=lerp(base,pigment,verdure);
                float sharp=smoothstep(.67,.76,dry+.1*drift)*smoothstep(.31,.57,scratch);
                base=lerp(base,_MidInkColor.rgb,sharp*.27);
                float lip=lerp(1-smoothstep(.018,.17+.076*dry,i.detail.x),
                    smoothstep(.58,.91,n.y+.11*pool),_Summit);
                base=lerp(base,_PaperColor.rgb,saturate(lip)*(.36+.31*stroke));
                float mist=1-smoothstep(-.65,1.05+h*.062+.73*pool,h);
                base=lerp(base,_PaperColor.rgb,mist*.68);
                return half4(base,1);
            }
            ENDHLSL
        }
        UsePass "CheckersBrawl/PixelInkWash/ShadowCaster"
        UsePass "CheckersBrawl/PixelInkWash/DepthOnly"
        UsePass "CheckersBrawl/PixelInkWash/DepthNormals"
    }
    Fallback Off
}
