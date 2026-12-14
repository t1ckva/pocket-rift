Shader "Pocket Rift/Glossy Enamel"
{
    Properties { _BaseColor ("Tint", Color) = (1, 1, 1, 1) }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
            CBUFFER_END

            struct Attributes
            {
                float3 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS);
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 uv = input.uv;
                half slope = smoothstep(0.06, 0.95, uv.y);
                half band = smoothstep(0.62, 0.67, uv.y + 0.065 * sin(uv.x * 3.14));
                half sheen = smoothstep(0.77, 0.99, uv.y) * (1.0 - 0.43 * uv.x);
                half3 enamel = _BaseColor.rgb * lerp(0.39, 1.0, slope);
                return half4(lerp(enamel, half3(0.85, 0.93, 1.0), band * 0.15 + sheen * 0.25), 1.0);
            }
            ENDHLSL
        }
    }
}
