Shader "Custom/WaypointEffect"
{
    Properties
    {
        _Color ("Color", Color) = (0.1, 0.8, 1, 0.5)
        _SoftParticle ("Soft Particle", Float) = 0
        _BeamFade ("Beam Fade", Float) = 0
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" "RenderType" = "Transparent" }
        Pass
        {
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull Off
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _SoftParticle;
                float _BeamFade;
            CBUFFER_END

            struct Attributes
            {
                float3 positionOS : POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                float height : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS);
                output.color = input.color;
                output.uv = input.uv;
                output.height = saturate(input.positionOS.y * 0.5 + 0.5);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half4 color = _Color * input.color;
                float glow = 1.0 - smoothstep(0.05, 0.5, length(input.uv - 0.5));
                color.a *= lerp(1.0, glow, _SoftParticle);
                color.a *= lerp(1.0, 1.0 - smoothstep(0.7, 1.0, input.height), _BeamFade);
                return color;
            }
            ENDHLSL
        }
    }
}
