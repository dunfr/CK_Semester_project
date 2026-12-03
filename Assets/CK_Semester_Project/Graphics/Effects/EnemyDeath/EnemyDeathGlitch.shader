Shader "CK/VFX/Enemy Death Glitch"
{
    // 쓰러지는 적의 몸을 덮는 글리치 껍질. 가로 띠가 옆으로 어긋나고, _Progress가 커질수록 블록 단위로 지워진다.
    // _Color·_Progress·_Seed는 EnemyDeathEffect가 MaterialPropertyBlock으로 넣는다.
    Properties
    {
        [HDR] _Color ("Glitch Color", Color) = (0.75, 0.42, 1, 1)
        _Emission ("Emission", Range(0, 12)) = 3
        _RimPower ("Rim Sharpness", Range(0.5, 8)) = 2.2
        _SliceDensity ("Slices per Meter", Range(1, 60)) = 14
        _Jitter ("Slice Jitter (m)", Range(0, 0.5)) = 0.12
        _BlockScale ("Dissolve Blocks per Meter", Range(2, 80)) = 22
        _ScanFrequency ("Scanlines per Meter", Range(0, 300)) = 90
        [HideInInspector] _Progress ("Progress", Range(0, 1)) = 0
        [HideInInspector] _Seed ("Seed", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent+25" "RenderType" = "Transparent" }
        Pass
        {
            Name "EnemyDeathGlitch"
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
                half4 _Color;
                half _Emission;
                half _RimPower;
                float _SliceDensity;
                float _Jitter;
                float _BlockScale;
                float _ScanFrequency;
                float _Progress;
                float _Seed;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                float slice : TEXCOORD2;
            };

            float Hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
            float Hash3(float3 p) { return frac(sin(dot(p, float3(127.1, 311.7, 74.7))) * 43758.5453); }

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float slice = floor(positionWS.y * _SliceDensity);
                // 띠 일부만 크게 밀어 화면이 찢어진 듯 보이게 한다. _Seed가 바뀔 때마다(몇 프레임마다) 다른 띠가 밀린다.
                float shift = (Hash(float2(slice, _Seed)) - 0.5) * step(0.55, Hash(float2(slice + 17.0, _Seed)));
                positionWS += UNITY_MATRIX_V[0].xyz * shift * _Jitter * (0.4 + _Progress);
                output.positionWS = positionWS;
                output.positionCS = TransformWorldToHClip(positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.slice = slice;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float remain = Hash3(floor(input.positionWS * _BlockScale)) - _Progress;
                clip(remain);
                half facing = saturate(dot(normalize(input.normalWS), GetWorldSpaceNormalizeViewDir(input.positionWS)));
                half rim = pow(1 - facing, _RimPower);
                half edge = saturate(1 - remain * 8);
                half scan = 0.55h + 0.45h * step(0.5, frac(input.positionWS.y * _ScanFrequency * 0.5 + _Seed * 0.37));
                // 띠마다 색을 가끔 뒤섞어 RGB가 어긋난 듯 보이게 한다.
                half3 color = lerp(_Color.rgb, _Color.brg, step(0.82, Hash(float2(input.slice, _Seed + 3.0))));
                half alpha = saturate(0.3h + rim * 0.6h + edge) * _Color.a;
                half3 emission = color * _Emission * (0.35h + rim + edge * 1.5h) * scan;
                return half4(emission * alpha, alpha);
            }
            ENDHLSL
        }
    }
}
