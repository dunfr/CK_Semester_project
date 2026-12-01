Shader "CK/VFX/Fuchsia Sakura Burst"
{
    Properties
    {
        _MainTex ("Petal Artwork", 2D) = "white" {}
        _Tint ("Color", Color) = (1, 1, 1, 1)
        [HDR] _EmissionColor ("Emission Color", Color) = (1, .07, .32, 1)
        _EmissionIntensity ("Emission Intensity", Range(0, 12)) = .25
        [HideInInspector] _PetalAtlas ("Petal Atlas", Vector) = (1, 1, 0, 0)
        [HideInInspector] _Fade ("Fade", Float) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent+30" "RenderType" = "Transparent" }
        Pass
        {
            Cull Off
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                half4 _Tint;
                half4 _EmissionColor;
                half _EmissionIntensity;
                half _Fade;
                float4 _PetalAtlas;
            CBUFFER_END
            struct Attributes { float3 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS);
                output.uv = input.uv * _PetalAtlas.xy + _PetalAtlas.zw;
                return output;
            }
            half4 Frag(Varyings input) : SV_Target
            {
                half4 artwork = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
                half alpha = artwork.a * _Tint.a * _Fade;
                clip(alpha - .002h);
                return half4(artwork.rgb * (_Tint.rgb + _EmissionColor.rgb * _EmissionIntensity), alpha);
            }
            ENDHLSL
        }
    }
}
