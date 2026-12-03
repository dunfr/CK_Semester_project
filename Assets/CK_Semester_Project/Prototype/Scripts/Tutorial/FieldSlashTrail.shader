// 필드 선제공격 칼 궤적(FieldSlashTrail). 가산 합성이라 블룸과 함께 빛나는 띠로 보인다.
// uv.x: 0 = 지금 칼 위치, 1 = 사라지기 직전. uv.y: 0 = 손잡이 쪽, 1 = 칼끝.
Shader "CK/FieldSlashTrail"
{
    Properties
    {
        [HDR] _Color ("Body Color", Color) = (1.3, 0.2, 0.8, 1)
        [HDR] _CoreColor ("Tip Core Color", Color) = (3, 2.6, 3, 1)
        _InnerFade ("Inner Fade (손잡이 쪽 투명 구간)", Range(0.05, 1)) = 0.9
        _CoreWidth ("Core Sharpness (칼끝 선 날카로움)", Range(1, 32)) = 10
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" "RenderPipeline" = "UniversalPipeline" }
        Blend One One
        ZWrite Off
        Cull Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half4 _CoreColor;
                half _InnerFade;
                half _CoreWidth;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half age = saturate(input.uv.x);
                half across = saturate(input.uv.y);
                half life = (1.0h - age) * (1.0h - age);
                // 몸통은 칼끝 선보다 빨리 사라져서 지나간 자리가 초승달 모양으로 가늘어진다.
                half body = smoothstep(0.0h, _InnerFade, across) * (1.0h - age);
                half core = pow(across, _CoreWidth) * (1.0h - age);
                half3 color = _Color.rgb * body + _CoreColor.rgb * core;
                return half4(color * life, 0.0h);
            }
            ENDHLSL
        }
    }
}
