Shader "CK/VFX/Fuchsia Petal Wipe"
{
    Properties
    {
        _PetalTex ("Petal Texture", 2D) = "black" {}
        _Tint ("Petal Color", Color) = (1, 1, 1, 1)
        [HDR] _EmissionColor ("Emission Color", Color) = (1, .11, .48, 1)
        _EmissionIntensity ("Emission Intensity", Range(0, 8)) = .98
        [HideInInspector] _ImpactFrame ("Impact Frame", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Cull Off ZTest Always ZWrite Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            TEXTURE2D(_PetalTex);
            SAMPLER(sampler_PetalTex);
            float4 _Tint;
            float4 _EmissionColor;
            float _EmissionIntensity;
            float _ImpactFrame;

            half PetalMask(float2 uv)
            {
                half3 color = SAMPLE_TEXTURE2D(_PetalTex, sampler_PetalTex, saturate(uv)).rgb;
                return (all(uv >= 0) && all(uv <= 1)) * smoothstep(.09h, .30h, max(color.r, max(color.g, color.b)));
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 screen = input.texcoord;
                half4 scene = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, screen);
                float approach = saturate(_ImpactFrame / 4.5);
                float exit = smoothstep(9, 14, _ImpactFrame);
                float2 center = lerp(float2(.035, .53), float2(.5, .5), approach);
                center.y += .06 * sin(approach * PI);
                center += exit * float2(2.65, -.16);
                float angle = lerp(-.52, .27, approach) + .37 * sin(approach * PI) + .48 * exit;
                float2 offset = (screen - center) * float2(_ScaledScreenParams.x / _ScaledScreenParams.y, 1);
                float c = cos(angle);
                float s = sin(angle);
                float2 turned = float2(c * offset.x - s * offset.y, s * offset.x + c * offset.y);
                float scale = lerp(.33, 8, pow(approach, 3)) * lerp(1, .055, exit);
                float2 uv = turned / scale * float2(1, 1.32) + float2(.531, .555);
                half3 petal = SAMPLE_TEXTURE2D(_PetalTex, sampler_PetalTex, saturate(uv)).rgb;
                half mask = PetalMask(uv);
                float2 radius = float2(1, 1.32) * (.048 / scale);
                half blurred = 0;
                UNITY_UNROLL
                for (int i = 0; i < 12; ++i)
                {
                    float angle = i * (PI / 6);
                    float2 direction = float2(cos(angle), sin(angle)) * radius;
                    float stagger = fmod(i, 2) * .09;
                    blurred += .032h * PetalMask(uv + direction * (.23 + stagger));
                    blurred += .025h * PetalMask(uv + direction * (.44 + stagger));
                    blurred += .017h * PetalMask(uv + direction * (.67 + stagger));
                    blurred += .009h * PetalMask(uv + direction * (.9 + stagger));
                }
                half3 glow = _EmissionColor.rgb * _EmissionIntensity;
                half3 background = scene.rgb + glow * blurred * .55h * _Tint.a;
                half3 surface = petal * _Tint.rgb + petal.r * glow * .24h;
                return half4(lerp(background, surface, mask * _Tint.a), scene.a);
            }
            ENDHLSL
        }
    }
}
