Shader "CheckersBrawl/PolarOrreryFlurry"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent" }
        Pass
        {
            Name "PolarFlurryForward"
            Tags { "LightMode"="UniversalForward" }
            ZWrite Off
            ZTest LEqual
            Cull Off
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct In
            {
                float3 p : POSITION;
                half4 c : COLOR;
                float2 uv : TEXCOORD0;
            };
            struct Out
            {
                float4 h : SV_POSITION;
                half4 c : COLOR;
                float2 uv : TEXCOORD0;
            };
            Out vert(In i)
            {
                Out o;
                o.h = TransformObjectToHClip(i.p);
                o.c = i.c;
                o.uv = i.uv*2 - 1;
                return o;
            }
            half4 frag(Out i) : SV_Target
            {
                // 花瓣在远处收为一个斑点，近景不再露出粒子四方网格。
                float2 a = abs(i.uv);
                float q = dot(a,a);
                float arms = step(min(a.x,a.y),.24) * step(q,1.01);
                float opacity = .28 * step(q,.78) + .45 * step(q,.37) + arms*.26;
                return half4(i.c.rgb,i.c.a*opacity);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
