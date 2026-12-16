Shader "CheckersBrawl/PolarOrreryIcefall"
{
    Properties
    {
        _BaseColor ("Distant Blue", Color) = (.13,.31,.52,1)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry+30" }
        Pass
        {
            Name "PolarIcefallForward"
            Tags { "LightMode"="UniversalForward" }
            ZWrite On
            ZTest LEqual
            Cull Back
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "CloudSeaCommon.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
            CBUFFER_END
            struct WallIn
            {
                float3 p : POSITION;
                float3 n : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct WallOut
            {
                float4 h : SV_POSITION;
                float3 p : TEXCOORD0;
                float3 n : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };
            WallOut vert(WallIn i)
            {
                WallOut o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_TRANSFER_INSTANCE_ID(i,o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.p = TransformObjectToWorld(i.p);
                o.n = TransformObjectToWorldNormal(i.n);
                o.h = TransformWorldToHClip(o.p);
                return o;
            }
            half4 frag(WallOut i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 p = CloudSeaArtPixelWorld(i.p, i.h.xy);
                float3 n = normalize(i.n);
                float3 v = normalize(GetWorldSpaceViewDir(p));
                float glint = CloudSeaNoise(float2(.72*p.x + .71*p.z + .12*p.y, .18*p.y));
                float bright = saturate(dot(n, float3(.49,.66,-.57)));
                float d = saturate((p.y + 19.5) / 20.0);
                float falloff = floor(d * 9.0) / 9.0;
                float reflectance = .32 + .19*step(.27,bright) + .38*step(.58,bright);
                half3 hue = _BaseColor.rgb * reflectance;
                half3 mint = half3(.036,.27,.39);
                float rim = step(.28,1.0-dot(n,v)) * step(.57,glint) * .27;
                hue = lerp(hue, mint, .45 * rim + .08*step(.74,glint));
                hue += half3(.003,.013,.058) * (.7+.3*step(.48,glint));
                return half4(lerp(half3(.0017,.0045,.015),hue,falloff*.87),1);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
