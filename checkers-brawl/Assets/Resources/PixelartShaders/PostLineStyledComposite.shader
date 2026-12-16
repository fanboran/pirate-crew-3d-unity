Shader "Hidden/CheckersBrawl/PostLineStyledComposite"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Cull Off ZWrite Off ZTest Always

        Pass
        {
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "PostLineOutlineCommon.hlsl"
            #include "PostLineStatusPatterns.hlsl"

            TEXTURE2D(_PostLineOutlineTexture);
            SAMPLER(sampler_PostLineOutlineTexture);
            float _ZDeltaCutoff, _AngleZCutoff, _AngleZScale;

            float3 ViewAt(float2 uv)
            {
                float4 clip = float4(uv*2.0-1.0, SampleSceneDepth(uv), 1.0);
                #if UNITY_UV_STARTS_AT_TOP
                    clip.y = -clip.y;
                #endif
                float4 p = mul(UNITY_MATRIX_I_P,clip);
                return p.xyz/p.w;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 uv=input.texcoord;
                float3 color=SAMPLE_TEXTURE2D(_BlitTexture,sampler_LinearClamp,uv).rgb;
                float4 rim=SAMPLE_TEXTURE2D(_PostLineOutlineTexture,sampler_PostLineOutlineTexture,uv);
                int2 canvas=(int2)input.positionCS.xy;
                int2 anchor=PostLineSelectedTexel(canvas);
                int id=PostLineObjectId(anchor);
                float ownStyle=LOAD_TEXTURE2D(_PostLineStyles,int2(id,0)).x;
                float4 zone=LOAD_TEXTURE2D(_PostLineStyles,int2(id,3));
                // Most pixels neither carry the original lines nor belong to a styled object.
                [branch] if (rim.a>0.01 || ownStyle>0.5 || zone.z>0.0)
                {
                    float2 anchorUV=PostLineTexelUv(anchor);
                    float3 centerView=ViewAt(anchorUV);
                    float3 nearView=centerView;
                    float centerZ=centerView.z;
                    float3 centerWorld=mul(UNITY_MATRIX_I_V,float4(centerView,1)).xyz;
                    float worldFacing=1.0-mul((float3x3)UNITY_MATRIX_V,SampleSceneNormals(anchorUV)).z;
                    float cut=_ZDeltaCutoff*(1.0+_AngleZScale*saturate(
                        (worldFacing-_AngleZCutoff)/max(1e-5,1.0-_AngleZCutoff)));
                    int nearest=id;
                    bool exposed=false;
                    bool outside=false;
                    [loop]
                    for(int n=0;n<9;++n)
                    {
                        if(n==4) continue;
                        int2 nei=PostLineSelectedTexel(canvas+int2(n%3-1,n/3-1));
                        int other=PostLineObjectId(nei);
                        if(PostLineNoOutline(other) || PostLineIsUnderwater(other)) continue;
                        float3 p=ViewAt(PostLineTexelUv(nei));
                        if(p.z>nearView.z) {nearest=other;nearView=p;}
                        outside = outside || p.z-centerZ>cut;
                        // Inboard color only on open edges: never use touching similarly deep objects.
                        exposed = exposed || ((n&1)==1 && (other!=id || centerZ-p.z>cut)
                            && (other==POSTLINE_BACKGROUND_ID || centerZ-p.z>cut));
                    }
                    if(!PostLineNoOutline(id) && !PostLineIsUnderwater(id) && rim.a>0.01 && outside)
                    {
                        float3 w=mul(UNITY_MATRIX_I_V,float4(nearView,1)).xyz;
                        PostLineApplyStatus(rim.rgb,rim.a,nearest,w,0.0,canvas);
                    }
                    else if(!outside && exposed && ownStyle>0.5)
                    {
                        PostLineApplyStatus(rim.rgb,rim.a,id,centerWorld,1.0,canvas);
                    }
                }
                float3 composed=lerp(color,rim.rgb,rim.a);
                // The screen stencil sits over visible face detail; internal crease lines cannot
                // cut gaps through a band. Actual foreground pixels still win via the center ID.
                if (zone.z>0.0) composed=PostLineApplyLockBands(composed,id,canvas,zone);
                return half4(composed,1);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
