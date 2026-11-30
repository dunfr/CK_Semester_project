Shader "CK/VFX/Enemy Return Body"
{
    Properties
    {
        [HDR] _BodyColor ("Body Color", Color) = (1, 0.33, 0.055, 1)
        _BodyEmission ("Body Emission", Range(0, 12)) = 2.1
        _BodyOpacity ("Body Opacity", Range(0, 1)) = 0.8
        [HDR] _RimColor ("Rim Color", Color) = (1, 0.69, 0.24, 1)
        _RimEmission ("Rim Emission", Range(0, 16)) = 4.2
        _RimPower ("Rim Sharpness", Range(0.5, 8)) = 2.6
        [HDR] _BandColor ("Band Color", Color) = (1, 0.82, 0.46, 1)
        _BandEmission ("Band Emission", Range(0, 12)) = 2
        _BandFrequency ("Band Frequency", Range(0, 100)) = 38
        [HideInInspector] _Amount ("Amount", Float) = 1
        [HideInInspector] _Phase ("Phase", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent+25" "RenderType" = "Transparent" }
        Pass
        {
            Name "EnemyReturnBody"
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Back
            Offset -1, -1

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BodyColor;
                half4 _RimColor;
                half4 _BandColor;
                half _BodyEmission;
                half _RimEmission;
                half _BandEmission;
                half _BodyOpacity;
                half _RimPower;
                float _BandFrequency;
                half _Amount;
                float _Phase;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; half3 normalWS : TEXCOORD1; };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half facing = saturate(dot(normalize(input.normalWS), GetWorldSpaceNormalizeViewDir(input.positionWS)));
                half rim = pow(1 - facing, _RimPower);
                float scan = input.positionWS.y * _BandFrequency + input.positionWS.x * 4 - _Phase * 37;
                half band = pow(saturate(sin(scan)), 9) * (0.25h + 0.75h * rim);
                half fill = _BodyOpacity * (0.53h + 0.47h * facing) * _BodyColor.a;
                half alpha = saturate(fill + rim * 0.7h * _RimColor.a) * _Amount;
                half3 emission = _BodyColor.rgb * _BodyEmission * fill
                               + _RimColor.rgb * _RimEmission * rim * _RimColor.a
                               + _BandColor.rgb * _BandEmission * band * _BandColor.a;
                return half4(emission * _Amount, alpha);
            }
            ENDHLSL
        }
    }
}
