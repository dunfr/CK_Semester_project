Shader "CK/VFX/Fuchsia Pink Impact"
{
    Properties
    {
        [HDR] _GlowColor ("Pink Glow", Color) = (1, .025, .35, 1)
        [HideInInspector] _DomeViewport ("Dome Viewport", Vector) = (0, 0, 0, 0)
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

            float4 _GlowColor;
            float4 _DomeViewport;
            float _ImpactFrame;

            float Spike(float2 p, float2 start, float2 tip, float width)
            {
                float2 axis = tip - start;
                float2 offset = p - start;
                float progress = dot(offset, axis) / dot(axis, axis);
                float side = abs(offset.x * axis.y - offset.y * axis.x) / length(axis);
                return max(side - width * (1.0 - saturate(progress)), max(-progress, progress - 1.0));
            }

            float4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                if (_DomeViewport.z > 0.0)
                {
                    float3 scene = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, input.texcoord).rgb;
                    float2 ray = input.texcoord - _DomeViewport.xy - float2(0, .035);
                    ray.x *= _ScaledScreenParams.x / _ScaledScreenParams.y;
                    float radius = length(ray);
                    float pulse = smoothstep(1.0, 6.0, _ImpactFrame);
                    float glow = exp(-radius * 4.7);
                    return float4(scene + _GlowColor.rgb * pulse * (.31 * glow), 1);
                }

                float2 p = input.texcoord - float2(.48, .20);
                p.x *= _ScaledScreenParams.x / _ScaledScreenParams.y;
                float dome = max(length(p / float2(.26, .29)) - 1.0, -p.y * 22.0) * .20;
                float shape = min(dome, Spike(p, float2(-.15, .09), float2(-.62, .68), .073));
                shape = min(shape, Spike(p, float2(-.16, .055), float2(-.47, .33), .052));
                shape = min(shape, Spike(p, float2(.15, .07), float2(.71, .51), .089));
                shape = min(shape, Spike(p, float2(.12, .10), float2(.49, .54), .066));
                shape = min(shape, Spike(p, float2(.10, .15), float2(.27, .46), .043));
                shape = min(shape, Spike(p, float2(.06, .17), float2(.16, .42), .033));
                float opening = max(length((p - float2(0, .036)) / float2(.096, .074)) - 1.0, -p.y * 18.0) * .08;
                shape = max(shape, -opening);
                float edge = exp(-max(0.0, shape) * 32.0);
                float bloom = exp(-length(p * float2(2.4, 2.0)) * 1.9);
                float floorGlow = exp(-abs(p.y + .02) * 43.0 - abs(p.x) * 4.0);
                float mask = smoothstep(-.002, .004, shape);
                return float4(_GlowColor.rgb * (.025 + .27 * edge + .41 * bloom + .25 * floorGlow) * mask, 1);
            }
            ENDHLSL
        }
    }
}
