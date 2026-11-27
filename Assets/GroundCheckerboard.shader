Shader "Custom/GroundCheckerboard"
{
    Properties
    {
        _SquareSize ("Square Size", Float) = 1
        _ColorA ("Color A", Color) = (0.32, 0.36, 0.38, 1)
        _ColorB ("Color B", Color) = (0.38, 0.42, 0.44, 1)
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Opaque"
            "Queue" = "Geometry"
        }

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float fogFactor : TEXCOORD2;
            };

            CBUFFER_START(UnityPerMaterial)
                float _SquareSize;
                float4 _ColorA;
                float4 _ColorB;
            CBUFFER_END

            Varyings vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs positionInputs = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs normalInputs = GetVertexNormalInputs(input.normalOS);
                output.positionCS = positionInputs.positionCS;
                output.positionWS = positionInputs.positionWS;
                output.normalWS = normalInputs.normalWS;
                output.fogFactor = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float2 position = floor(input.positionWS.xz / max(_SquareSize, 0.01));
                float parity = fmod(abs(position.x) + abs(position.y), 2.0);
                half4 checker = parity < 1.0 ? _ColorA : _ColorB;

                half3 normal = normalize(input.normalWS);
                half3 lightDirection = normalize(float3(-0.45, 0.75, -0.35));
                half diffuse = saturate(dot(normal, lightDirection));
                half3 color = checker.rgb * (0.62 + diffuse * 0.38);
                color = MixFog(color, input.fogFactor);
                return half4(color, checker.a);
            }
            ENDHLSL
        }
    }
}
