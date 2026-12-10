Shader "Hidden/CheckersBrawl/PixelSandDeformStamp"
{
    Properties
    {
        _MainTex ("Prev Sand Deform", 2D) = "black" {}
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Cull Off
        ZWrite Off
        ZTest Always

        Pass
        {
            Name "SandDeformStamp"

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            float4 _DeformBounds;   // (originX, originZ, sizeX, sizeZ)
            float _WindDecay;
            float _FreshDecay;
            int _StampCount;
            float4 _Stamps[10];     // (worldX, worldZ, radius, targetDepth)
            float4 _StampVel[10];   // (dirX, dirZ, rimAmount, shapeMode: 0=rolling/skid furrow, 1=hop landing crater ring)

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv          : TEXCOORD0;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionHCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float4 prev = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
                float decay = saturate(1.0 - _WindDecay);
                float freshDecay = saturate(1.0 - _FreshDecay);

                float depth = prev.r * decay;
                float berm = prev.g * decay;
                float fresh = prev.b * freshDecay;

                float2 wsXZ = _DeformBounds.xy + input.uv * _DeformBounds.zw;

                float bestIndent = 0.0;
                float bestBerm = 0.0;

                [loop]
                for (int i = 0; i < _StampCount; i++)
                {
                    float4 st = _Stamps[i];
                    float4 vel = _StampVel[i];
                    float r = max(st.z, 0.01);
                    float targetDepth = st.w;
                    float rimAmount = vel.z;
                    float shapeMode = vel.w;

                    float2 delta = wsXZ - st.xy;
                    if (dot(delta, delta) > r * r * 4.0)
                        continue;

                    float d = length(delta);
                    float u = d / r;

                    // Inside footprint: compress & hollow sand downward
                    if (u < 1.0)
                    {
                        float inside = saturate(1.0 - u * u);
                        float indent = pow(inside, 1.30) * targetDepth;
                        bestIndent = max(bestIndent, indent);
                    }

                    // Outside footprint: push displaced sand berm
                    if (u >= 0.96 && u <= 1.62)
                    {
                        float b = exp(-pow((u - 1.24) / 0.24, 2.0)) * rimAmount;
                        if (shapeMode < 0.5)
                        {
                            // Moving furrow: push sand laterally along side flanks & leading bow, NOT behind
                            float dirLen = length(vel.xy);
                            float2 dir = dirLen > 1e-4 ? (vel.xy / dirLen) : float2(1.0, 0.0);
                            float2 perp = float2(-dir.y, dir.x);
                            float2 rDir = d > 1e-4 ? (delta / d) : float2(0.0, 0.0);
                            float lateral = pow(abs(dot(rDir, perp)), 1.35);
                            float forward = saturate(dot(rDir, dir));
                            b *= saturate(lateral * 0.95 + forward * 0.60);
                        }
                        // shapeMode >= 0.5 (hop landing crater): full 360-deg radial pushed sand ring
                        bestBerm = max(bestBerm, b);
                    }
                }

                // New downward contact flattens any older pushed berm directly beneath it
                berm *= saturate(1.0 - bestIndent * 2.4);
                depth = max(depth, bestIndent);
                // Keep displaced berm crisp outside already-hollowed deep troughs
                berm = max(berm, bestBerm * saturate(1.0 - depth * 1.1));
                fresh = max(fresh, saturate(bestIndent * 1.5 + bestBerm * 1.6));

                return half4(saturate(depth), saturate(berm), saturate(fresh), 1.0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
