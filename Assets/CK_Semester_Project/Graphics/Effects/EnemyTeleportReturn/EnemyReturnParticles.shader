Shader "CK/VFX/Enemy Return Particles"
{
    Properties
    {
        [HDR] _ShardColor ("Rectangle Color", Color) = (1, 0.29, 0.035, 1)
        _ShardEmission ("Rectangle Emission", Range(0, 16)) = 3.8
        [HDR] _ShardHaloColor ("Rectangle Halo Color", Color) = (1, 0.18, 0.025, 1)
        _ShardHaloEmission ("Rectangle Halo Emission", Range(0, 8)) = 0.65
        [HDR] _SparkColor ("Spark Color", Color) = (1, 0.76, 0.34, 1)
        _SparkEmission ("Spark Emission", Range(0, 16)) = 5
        [HDR] _WakeColor ("Wake Color", Color) = (1, 0.38, 0.11, 1)
        _WakeEmission ("Wake Emission", Range(0, 16)) = 2.8
        [NoScaleOffset] _MarkerTex ("Foot Ring Texture (Alpha)", 2D) = "black" {}
        [HDR] _MarkerColor ("Foot Ring Color", Color) = (0.53, 0.17, 1, 1)
        _MarkerEmission ("Foot Ring Emission", Range(0, 8)) = 1.2
        [HDR] _ArcColor ("Attack Arc Color", Color) = (0.88, 0.045, 0.55, 1)
        _ArcEmission ("Attack Arc Emission", Range(0, 12)) = 2
        [HideInInspector] _Amount ("Amount", Float) = 1
        [HideInInspector] _Shape ("Shape", Float) = 0
        [HideInInspector] _Sweep ("Sweep", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent+50" "RenderType" = "Transparent" }
        Pass
        {
            Name "EnemyReturnParticles"
            Tags { "LightMode" = "UniversalForward" }
            Blend One One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MarkerTex);
            SAMPLER(sampler_MarkerTex);

            CBUFFER_START(UnityPerMaterial)
                half4 _ShardColor;
                half4 _ShardHaloColor;
                half4 _SparkColor;
                half4 _WakeColor;
                half4 _MarkerColor;
                half4 _ArcColor;
                half _ShardEmission;
                half _ShardHaloEmission;
                half _SparkEmission;
                half _WakeEmission;
                half _MarkerEmission;
                half _ArcEmission;
                half _Amount;
                half _Shape;
                half _Sweep;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv * 2 - 1;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 uv = input.uv;
                float2 p = abs(uv);
                half3 color;
                if (_Shape < 0.5h)
                {
                    float coverage = (1 - smoothstep(0.68, 0.81, p.x)) * (1 - smoothstep(0.26, 0.40, p.y));
                    float core = (1 - p.y * 0.38) * (1 - p.x * 0.24);
                    float halo = (1 - smoothstep(0.61, 1, p.x)) * (1 - smoothstep(0.21, 0.97, p.y));
                    color = _ShardColor.rgb * (_ShardEmission * _ShardColor.a * coverage * core);
                    color += _ShardHaloColor.rgb * (_ShardHaloEmission * _ShardHaloColor.a * halo);
                }
                else if (_Shape < 1.5h)
                {
                    float core = saturate(1 - length(uv));
                    color = _SparkColor.rgb * (_SparkEmission * _SparkColor.a * core * core);
                }
                else if (_Shape < 2.5h)
                {
                    float core = pow(saturate(1 - p.y), 5);
                    float tail = smoothstep(-1, 0.4, uv.x) * (1 - smoothstep(0.45, 1, uv.x));
                    color = _WakeColor.rgb * (_WakeEmission * _WakeColor.a * core * tail);
                }
                else if (_Shape < 3.5h)
                {
                    const float ringScale = 0.95;
                    float2 ringUV = uv / ringScale * 0.5 + 0.5;
                    half ring = SAMPLE_TEXTURE2D(_MarkerTex, sampler_MarkerTex, ringUV).a;
                    ring *= step(max(p.x, p.y), ringScale);
                    color = _MarkerColor.rgb * (_MarkerEmission * _MarkerColor.a * ring);
                }
                else
                {
                    float span = saturate(1 - p.x * p.x);
                    float front = 0.52 - 0.75 * uv.x * uv.x;
                    float belowEdge = front - uv.y;
                    float cap = smoothstep(-0.97, -0.63, uv.x - 0.31 * _Sweep) *
                                (1 - smoothstep(0.64, 0.96, uv.x));
                    float thickness = span * 0.62 * (1 - 0.63 * _Sweep);
                    float blade = smoothstep(-0.025, 0.032, belowEdge) *
                                  (1 - smoothstep(thickness * 0.27, max(thickness, 0.02), belowEdge));
                    float edge = 1 - smoothstep(0.015, 0.085, abs(belowEdge));
                    float halo = pow(saturate(1 - abs(belowEdge) * 1.25), 3);
                    color = _ArcColor.rgb * (_ArcEmission * _ArcColor.a * cap * (blade * 0.52 + edge + halo * 0.24));
                }
                return half4(color * _Amount, 0);
            }
            ENDHLSL
        }
    }
}
