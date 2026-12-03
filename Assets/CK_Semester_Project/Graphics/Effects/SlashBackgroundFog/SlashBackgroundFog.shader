Shader "CK/Cutscenes/Slash Background Fog"
{
    Properties
    {
        _PanelOpacity ("Black Panel Opacity", Range(0, 1)) = 0.32
        _FogOpacity ("Black Fog Opacity", Range(0, 1)) = 0.26
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-100" "RenderType" = "Transparent" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _PanelOpacity;
                float _FogOpacity;
            CBUFFER_END

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings Vert(float4 positionOS : POSITION, float2 uv : TEXCOORD0)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(positionOS.xyz);
                output.uv = uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 uv = input.uv;
                float shape = 0.60 + 0.20 * sin(uv.x * 15 + uv.y * 8)
                    + 0.13 * sin(uv.x * 29 - uv.y * 13);
                float fog = _FogOpacity * (1 - smoothstep(0.04, 0.73, uv.y + 0.15 * (1 - shape))) * shape;
                return half4(0, 0, 0, 1 - (1 - _PanelOpacity) * (1 - fog));
            }
            ENDHLSL
        }
    }
}