Shader "CheckersBrawl/SunfallCinder"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+2" "RenderType"="Transparent" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            ZWrite Off
            Cull Off
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vertex
            #pragma fragment Fragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            struct App { float3 p:POSITION; float2 rg:TEXCOORD0; float2 bm:TEXCOORD1; float2 seed:TEXCOORD2; };
            struct Result { float4 pos:SV_POSITION; half4 c:TEXCOORD0; };
            Result Vertex(App i)
            {
                float t=floor(_Time.y*12)*.08333333;
                float rise=frac(i.seed.x+t*(.21+.32*i.seed.y));
                float3 p=i.p;
                p.y+=(rise-.28)*4;
                p.xz+=float2(.37*sin(rise*4+i.seed.x*34),.76*rise);
                Result o;
                o.pos=TransformObjectToHClip(p);
                o.c=half4(i.rg,i.bm.x,min(1,min(rise,1-rise)*5));
                #if !defined(UNITY_COLORSPACE_GAMMA)
                o.c.rgb=SRGBToLinear(o.c.rgb);
                #endif
                return o;
            }
            half4 Fragment(Result i):SV_Target { return i.c; }
            ENDHLSL
        }
    }
}
