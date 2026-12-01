Shader "CK/VFX/Fuchsia Dome Suction"
{
    Properties
    {
        [HDR] _FlashColor ("Flash Pink", Color) = (1, .08, .45, 1)
        [HDR] _ShadowColor ("Suction Shadow", Color) = (.06, .002, .12, 1)
        [HDR] _RimColor ("Suction Rim", Color) = (.94, .28, 1, 1)
        _Center ("Dome Base (Viewport)", Vector) = (.49, .25, 0, 0)
        [HideInInspector] _ImpactFrame ("Impact Frame", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            ZWrite Off ZTest Always Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            float4 _FlashColor, _ShadowColor, _RimColor, _Center;
            float _ImpactFrame;

            float Hash(float x)
            {
                return frac(sin(x * 127.1) * 43758.5453);
            }

            float4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                float3 scene = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv).rgb;
                float2 p = uv - _Center.xy;
                p.x *= _ScaledScreenParams.x / _ScaledScreenParams.y;

                // The first frame overexposes the half dome and washes the foreground in pink.
                float flash = 1.0 - smoothstep(.55, 1.0, _ImpactFrame);
                float dome = length(float2(p.x, max(p.y, 0.0)));
                float groundBreak = (Hash(floor(p.x * 46.0)) - .5) * .026;
                float core = (1.0 - smoothstep(.58, .72, dome))
                    * smoothstep(-.012, .008, p.y - groundBreak);
                float halo = exp(-2.1 * length(float2(p.x, p.y * 1.1)));
                float3 flashColor = lerp(scene, _FlashColor.rgb, saturate(.34 + halo * .76));
                flashColor = lerp(flashColor, float3(1, .96, .99), core * .99);

                float rise = smoothstep(1.0, 7.5, _ImpactFrame);
                float width = lerp(.29, .155, rise);
                float baseY = .105 * rise;
                float topY = lerp(.28, .63, rise);
                float noise = Hash(floor(p.x * 240.0));
                float fine = Hash(floor(p.x * 590.0) + 13.0);
                float stretch = (noise - .45) * lerp(.045, .17, rise);
                float y = p.y - stretch * (.35 + .65 * saturate(p.y * 2.0));
                float domeShape = max(length(float2(p.x / width, y / .28)) - 1.0, -y * 4.0);
                // Elliptical caps give the stretched silhouette the profile of a cylinder.
                float cap = .043 * sqrt(saturate(1.0 - (p.x / width) * (p.x / width)));
                float cylinder = max(abs(p.x) / width - 1.0, max((baseY - cap - y) * 4.0, (y - topY - cap) * 4.0));
                float shape = lerp(domeShape, cylinder, rise);
                float inside = 1.0 - smoothstep(-.015, .025, shape);
                float rim = exp(-abs(shape) * 20.0);
                float streak = pow(noise, 8.0) * smoothstep(-.15, baseY + .02, y)
                    * (1.0 - smoothstep(topY, topY + noise * .35, y));
                float curtain = pow(Hash(floor(p.x * 52.0)), 5.0)
                    * smoothstep(.19, .8, abs(p.y - .34) + stretch);
                float polarity = step(2.5, _ImpactFrame) * (1.0 - step(4.5, _ImpactFrame));
                float3 field = lerp(_ShadowColor.rgb, _RimColor.rgb * .35, polarity);
                float curvedFace = sqrt(saturate(1.0 - (p.x / width) * (p.x / width)));
                float faceShade = lerp(1.0, .48 + .52 * curvedFace, rise);
                float capArc = exp(-abs(y - topY + cap) * 112.0) * rise * curvedFace;
                float3 fill = lerp(_RimColor.rgb * (.36 + .4 * fine) * faceShade, _ShadowColor.rgb, polarity);
                float3 suctionColor = lerp(field, fill, inside);
                suctionColor = lerp(suctionColor, float3(1, .94, 1),
                    saturate(rim * (.7 + fine * .35) + streak * .68 + curtain * .45 + capArc * inside * .6));
                float presence = 1.0 - smoothstep(7.8, 10.0, _ImpactFrame);
                float3 suction = lerp(scene, suctionColor, presence * (.78 + .22 * inside));
                return float4(lerp(suction, flashColor, flash), 1);
            }
            ENDHLSL
        }
    }
}
