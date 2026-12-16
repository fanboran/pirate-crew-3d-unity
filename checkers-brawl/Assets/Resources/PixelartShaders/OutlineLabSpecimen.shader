Shader "CheckersBrawl/OutlineLabSpecimen"
{
    Properties
    {
        _BaseColor("Substrate", Color) = (.29,.33,.37,1)
        _TintColor("Surface accent", Color) = (.66,.79,.93,1)
        _Finish("Finish mode", Float) = 0
        _LowChroma("Low chroma", Float) = 0
        _Stamped("Profile seams", Float) = 1
        _CreaseMode("Creases", Float) = 2
        _OutlinePriority("Outline priority", Float) = 128
        _RimLightColor("Physical edge light", Color) = (0,0,0,0)
        _OutlineStyle("Edge state", Vector) = (0,0,0,1)
        _OutlineStyleA("Primary line / inboard strength", Color) = (.94,.95,1,.22)
        _OutlineStyleB("Secondary line / chromatic flag", Color) = (.06,.08,.11,1)
        _OutlineOverlay("Warning coverage blend and pitch", Vector) = (0,3.25,0,0)
        _OutlineHatchColor("Warning coverage color / cross strength", Color) = (1,.32,.43,.62)
        [HideInInspector] _SrcBlend("Source blending", Float) = 1
        [HideInInspector] _DstBlend("Destination blending", Float) = 0
        [HideInInspector] _OutlineId("Renderer id", Float) = 0
    }

    SubShader
    {
        Tags { "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Blend [_SrcBlend] [_DstBlend]
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            float _PostLineStyleTime;
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor, _TintColor, _RimLightColor, _OutlineStyleA, _OutlineStyleB;
                float4 _OutlineStyle, _OutlineOverlay, _OutlineHatchColor;
                float _Finish, _LowChroma, _Stamped, _CreaseMode, _OutlinePriority, _SrcBlend, _DstBlend;
            CBUFFER_END

            struct Attributes { float3 positionOS:POSITION; float3 normalOS:NORMAL; float2 uv:TEXCOORD0; };
            struct Varyings
            {
                float4 positionCS:SV_POSITION;
                float3 world:TEXCOORD0;
                float3 normal:TEXCOORD1;
                float3 item:TEXCOORD2;
                float2 uv:TEXCOORD3;
            };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.world = TransformObjectToWorld(v.positionOS);
                o.positionCS = TransformWorldToHClip(o.world);
                o.normal = TransformObjectToWorldNormal(v.normalOS);
                o.item = v.positionOS;
                o.uv = v.uv;
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float3 n = normalize(i.normal);
                float3 view = GetWorldSpaceNormalizeViewDir(i.world);
                Light light = GetMainLight(TransformWorldToShadowCoord(i.world));
                float diffuse = saturate(dot(n, light.direction) * .66 + .34);
                diffuse = floor(diffuse * 3.999) / 3.0;
                float darken = lerp(.74, 1.0, light.shadowAttenuation);
                float grazing = 1.0 - saturate(dot(n, view));
                float3 substrate = _BaseColor.rgb;
                float seam = ((i.uv.y > .27 && i.uv.y < .34) || (i.uv.y > .58 && i.uv.y < .64)) ? .77 : 1.0;
                substrate *= lerp(1.0, seam, _Stamped);
                float3 color = substrate * (.42 + .58 * diffuse);
                float alpha = 1.0;
                if (_Finish > .5 && _Finish < 1.5)
                {
                    // Narrow reflected stripes on polished metal, broad darker planes underneath.
                    float3 refl = reflect(-view, n);
                    float glint = saturate(dot(refl, normalize(float3(-.47,.70,.48))));
                    float bands = step(.71, glint)*.18 + step(.91, glint)*.34 + step(.976, glint)*.26;
                    color = substrate * (.20 + .65 * diffuse) + _TintColor.rgb * bands;
                }
                else if (_Finish > 1.5 && _Finish < 2.5)
                {
                    // Lab transmission swatch. Opaque-stage content renders first, then filtered glass.
                    // The shape and white inner edge still write the same unambiguous depth / normals.
                    float3 glint = float3(.77,.91,1.0);
                    float rim = step(.55, grazing)*.23 + step(.78,grazing)*.28;
                    float surfaceCatch = step(.91, dot(reflect(-view,n), light.direction))*.41;
                    color = lerp(_TintColor.rgb * (.68+.20*diffuse), glint, rim + surfaceCatch);
                    alpha = .25 + rim + surfaceCatch;
                }
                else if (_Finish > 2.5 && _Finish < 3.5)
                {
                    // Interference bands evolve over the material, not over the stencil or the figure's ID.
                    float phase = frac(dot(i.item,float3(.20,.36,-.13)) + grazing*.72 - _PostLineStyleTime*.19);
                    float h = floor(phase * 16.0) / 16.0;
                    float3 hue = saturate(abs(frac(h + float3(1,.666667,.333333))*6.0-3.0)-1.0);
                    float iridescent = .38 + .36 * step(.28,grazing);
                    color = lerp(color, hue*.77 + .12, iridescent) * (.72+.28*diffuse);
                    color += .12 * step(.90, dot(reflect(-view,n),light.direction));
                }

                else if (_Finish > 3.5)
                {
                    // The optic is the main value accent even with all state outlines turned off.
                    float core = step(.75, dot(reflect(-view,n),light.direction));
                    color = substrate*(.68+.32*diffuse)+_TintColor.rgb*(.08+.12*core);
                }

                float gray = dot(color, float3(.2126,.7152,.0722));
                return half4(lerp(color,gray.xxx,_LowChroma)*darken,saturate(alpha));
            }
            ENDHLSL
        }

        UsePass "CheckersBrawl/PostLineToonLit/ShadowCaster"
        UsePass "CheckersBrawl/PostLineToonLit/DepthOnly"
        UsePass "CheckersBrawl/PostLineToonLit/DepthNormals"
    }
    Fallback Off
}
