Shader "CheckersBrawl/OutlineLabMark"
{
    Properties { _BaseColor("Graphic color", Color) = (1,1,1,1) }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-20" "RenderType"="Transparent" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            CBUFFER_END
            struct A { float3 p:POSITION; };
            struct V { float4 p:SV_POSITION; };
            V Vert(A v) { V o; o.p=TransformObjectToHClip(v.p); return o; }
            half4 Frag(V i):SV_Target { return _BaseColor; }
            ENDHLSL
        }
    }
    Fallback Off
}
