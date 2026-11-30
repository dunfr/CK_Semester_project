Shader "CK/Fuchsia/Sword Flash Climax"
{
    Properties
    {
        [HDR] _SparkTint("Spark and Halo Tint", Color) = (1, 0.035, 0.28, 1)
        _ColdFlash("Blue-white Flash", Color) = (0.72, 0.94, 1, 1)
        _WarmFlash("Overexposed Flash", Color) = (1, 0.91, 0.69, 1)
        _InkColor("Character Ink", Color) = (0.018, 0.028, 0.063, 1)
        _Intensity("Streak Intensity", Range(0, 4)) = 1
        _FlashExposure("Flash Exposure", Range(0, 2)) = 1
        _StreakWidth("Streak Width", Range(0.25, 3)) = 1
        _FragmentSize("Fragment Size", Range(0.25, 3)) = 1
        _FragmentCount("Fragment Count", Range(0, 24)) = 19
        _InkWidth("Ink Width (pixels)", Range(0.5, 4)) = 1.7
        _Fringing("Chromatic Fringing", Range(0, 3)) = 1
        _StreakAngle("Diagonal Angle (degrees)", Range(-70, 70)) = 22
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Name "Character Geometry"
            Cull Back ZWrite On ZTest LEqual

            HLSLPROGRAM
            #pragma vertex GeometryVertex
            #pragma fragment GeometryFragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            float _SwordFlashPart;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalVS : TEXCOORD0;
                float depth : TEXCOORD1;
            };

            Varyings GeometryVertex(Attributes input)
            {
                Varyings output;
                VertexPositionInputs position = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = position.positionCS;
                output.normalVS = TransformWorldToViewDir(TransformObjectToWorldNormal(input.normalOS));
                output.depth = -position.positionVS.z;
                return output;
            }

            float4 GeometryFragment(Varyings input) : SV_Target
            {
                return float4(normalize(input.normalVS).xy * .5 + .5,
                    saturate(log2(1 + input.depth) * .3), _SwordFlashPart);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Flash Composite"
            Cull Off ZWrite Off ZTest Always

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Composite
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            TEXTURE2D_X(_SwordFlashCharacter);
            float4 _SwordFlashSample;

            CBUFFER_START(UnityPerMaterial)
                float4 _SparkTint, _ColdFlash, _WarmFlash, _InkColor;
                float _Intensity, _FlashExposure, _StreakWidth, _FragmentSize, _FragmentCount;
                float _InkWidth, _Fringing, _StreakAngle;
            CBUFFER_END

            float RandomValue(float seed)
            {
                return frac(sin(seed * 127.1 + 31.7) * 43758.5453);
            }

            // x is distance along the strike in screen heights and y is the perpendicular offset.
            float Streak(float2 p, float left, float right, float width)
            {
                float taper = saturate(min(p.x - left, right - p.x) * 5);
                float edge = width * taper;
                return (1 - smoothstep(max(0, edge - .001), edge + .001, abs(p.y))) * taper;
            }

            float TaperedStroke(float2 p, float2 start, float2 end, float startWidth, float endWidth, float feather)
            {
                float2 segment = end - start;
                float t = saturate(dot(p - start, segment) / dot(segment, segment));
                float width = lerp(startWidth, endWidth, t);
                return 1 - smoothstep(max(0, width - .0015), width + feather, length(p - start - t * segment));
            }

            float Stroke(float2 p, float2 start, float2 end, float startWidth, float endWidth)
            {
                return TaperedStroke(p, start, end, startWidth, endWidth, .0015);
            }

            float Lightning(float2 p, float drift, float width, float feather)
            {
                float2 a = float2(-1.80, .19);
                float2 b = float2(-1.04, .10);
                float2 c = float2(-.53, -.15 + drift);
                float2 d = float2(-.32, -.09 + drift);
                float2 e = float2(0, 0);
                float2 f = float2(.24, .08 - drift);
                float2 g = float2(.47, .065 - drift);
                float2 h = float2(.95, -.10);
                float fork = max(TaperedStroke(p, e, float2(.079, -.079), .005, .012, feather),
                                 TaperedStroke(p, float2(.079, -.079), float2(.13, -.218), .012, 0, feather));
                float shape = max(TaperedStroke(p, a, b, .008 * width, .052 * width, feather),
                                  TaperedStroke(p, b, c, .052 * width, .034 * width, feather));
                shape = max(shape, TaperedStroke(p, c, d, .034 * width, .018 * width, feather));
                shape = max(shape, TaperedStroke(p, d, e, .018 * width, .002 * width, feather));
                shape = max(shape, TaperedStroke(p, e, f, .002 * width, .031 * width, feather));
                shape = max(shape, TaperedStroke(p, f, g, .031 * width, .048 * width, feather));
                return max(max(shape, TaperedStroke(p, g, h, .048 * width, .003 * width, feather)), fork);
            }

            float Starburst(float2 p)
            {
                float outer = max(Stroke(p, float2(-.38, -.012), float2(-.035, .009), 0, .024),
                                  Stroke(p, float2(.022, .005), float2(.46, -.075), .026, 0));
                float shortRays = max(Stroke(p, float2(-.16, -.139), float2(.02, .018), 0, .038),
                                      Stroke(p, float2(.018, .009), float2(.17, .105), .026, 0));
                return max(max(outer, shortRays),
                    Stroke(p, float2(-.24, .072), float2(.01, .01), 0, .022));
            }

            float2 Fragments(float2 p, float travel, bool afterglow)
            {
                float2 sparks = 0;
                [loop]
                for (int index = 0; index < min(24, (int)_FragmentCount); index++)
                {
                    float seed = index + 1.0;
                    float angle = seed * 2.399963 + (RandomValue(seed) - .5) * .4;
                    float2 direction = float2(cos(angle), sin(angle));
                    float radius = lerp(.035, .55, RandomValue(seed + 23)) * travel;
                    float2 position = direction * radius * float2(1.65, .7);
                    float2 delta = p - position;
                    float span = (.012 + RandomValue(seed + 47) * .055) * _FragmentSize;
                    float along = dot(delta, direction);
                    float across = abs(dot(delta, float2(-direction.y, direction.x)));
                    float taper = saturate(1 - abs(along) / span);
                    float brightness = lerp(.4, 1, RandomValue(seed + 79));
                    float width = .0043 * _FragmentSize * taper;
                    float shape = (1 - smoothstep(width * .4, width + .001, across)) * taper;
                    if (afterglow)
                        shape *= .55 + .45 * smoothstep(.13, .48, frac(along / span * 1.6 + seed));
                    sparks.x = max(sparks.x, shape * brightness);
                    sparks.y = max(sparks.y, exp(-across * 105 / _FragmentSize) * taper * brightness);
                }
                return sparks;
            }

            float4 ReadGeometry(float2 uv)
            {
                return SAMPLE_TEXTURE2D_X(_SwordFlashCharacter, sampler_PointClamp, uv);
            }

            float LuminanceAt(float2 uv)
            {
                return Luminance(saturate(SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv).rgb));
            }

            float Ink(float2 uv, float2 dx, float2 dy)
            {
                float4 left = ReadGeometry(uv - dx);
                float4 right = ReadGeometry(uv + dx);
                float4 up = ReadGeometry(uv - dy);
                float4 down = ReadGeometry(uv + dy);
                float face = step(.2, ReadGeometry(uv).a);
                float coverage = abs(step(.2, left.a) - step(.2, right.a))
                    + abs(step(.2, up.a) - step(.2, down.a));
                float part = smoothstep(.025, .05, max(abs(left.a - right.a), abs(up.a - down.a)));
                float3 geometry = abs(left.rgb - right.rgb) + abs(up.rgb - down.rgb);
                float crease = smoothstep(.10, .4, length(geometry.xy) + geometry.z * 3);
                float detail = abs(LuminanceAt(uv - dx) - LuminanceAt(uv + dx))
                    + abs(LuminanceAt(uv - dy) - LuminanceAt(uv + dy));
                return saturate(max(coverage, max(part * .73, crease * .65) * face)
                    + smoothstep(.05, .37, detail) * face * .61);
            }

            float3 FlashedScene(float2 uv, float2 p, float3 scene, float phase, float frame)
            {
                bool cold = phase < 4;
                float2 pixel = _BlitTexture_TexelSize.xy * _InkWidth;
                float2 spread = p * (_Fringing * .0045) + pixel * float2(.44, -.27) * _Fringing;
                float3 ink = float3(
                    Ink(uv + spread, float2(pixel.x, 0), float2(0, pixel.y)),
                    Ink(uv, float2(pixel.x, 0), float2(0, pixel.y)),
                    Ink(uv - spread, float2(pixel.x, 0), float2(0, pixel.y)));
                float face = step(.2, ReadGeometry(uv).a);
                float contrast = cold ? .94 : (phase < 7 ? .69 : .63);
                float textureTone = (1 - saturate(Luminance(scene))) * face * (cold ? .12 : .073);
                float falloff = saturate(length(p) * .31);
                float gain = cold ? 1.16 : (phase < 7 ? 1.46 - .14 * (frame - 5) : 1.42);
                float3 paper = (cold ? _ColdFlash.rgb : _WarmFlash.rgb)
                    * (gain * _FlashExposure - falloff - textureTone);
                paper += exp(-dot(p, p) * 9) * (cold ? .23 : .43) * _FlashExposure;
                return lerp(paper, _InkColor.rgb, ink * contrast);
            }

            float4 Composite(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                float3 scene = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv).rgb;
                float frame = _SwordFlashSample.z;
                float phase = floor(frame);
                bool cold = phase >= 2 && phase < 4;
                bool inverted = cold || (phase >= 5 && phase < 7) || phase >= 8;
                bool afterglow = phase >= 7;
                float2 p = uv - _SwordFlashSample.xy;
                // Express the artwork in screen heights, with positive y toward the bottom.
                p.y = -p.y;
                p.x *= _BlitTexture_TexelSize.z / _BlitTexture_TexelSize.w;
                float angle = radians(_StreakAngle) + (afterglow ? -.095 : .015);
                float2 axis = float2(cos(angle), sin(angle));
                float2 strokeUV = float2(dot(p, axis), dot(p, float2(-axis.y, axis.x)));
                float firstWidth = lerp(.012, .009, saturate(frame / 2));
                float width = (phase < 2 ? firstWidth : (afterglow ? .010 : .004)) * _StreakWidth;
                float leftEdge = phase < 2 ? -1.03 : -1.55;
                float streak = Streak(strokeUV, leftEdge, 1.23, width);
                float crest = 0;
                float crestHalo = 0;
                if (phase < 4)
                {
                    crest = Starburst(p / _StreakWidth);
                    crestHalo = Starburst(p / (_StreakWidth * 1.2)) * .25;
                }
                else if (phase < 7)
                {
                    float drift = (frame - 4) * .012;
                    crest = Lightning(strokeUV, drift, _StreakWidth, .0015);
                    if (!inverted)
                        crestHalo = Lightning(strokeUV, drift, _StreakWidth, .092) * .58;
                }
                else if (phase < 8)
                {
                    float whip = .053 * saturate(-strokeUV.x) * sin(strokeUV.x * 6);
                    float2 ribbon = float2(strokeUV.x, strokeUV.y + whip);
                    crest = Streak(ribbon, -1.52, .14, .037 * _StreakWidth);
                    crestHalo = exp(-abs(ribbon.y) * 24) * smoothstep(.14, .36, -ribbon.x) * .41;
                    float trail = .067 + sin(strokeUV.x * 18) * .008;
                    float breakup = smoothstep(.12, .55, frac(strokeUV.x * 11.3 + .7));
                    crest = max(crest, Streak(strokeUV - float2(0, trail), -.72, .69, .004) * breakup * .55);
                }

                float radius = length(p * float2(.77, 1.6));
                float core = exp(-radius * (afterglow ? 97 : 68));
                float2 sparks = Fragments(strokeUV, .87 + frame * .066, afterglow);
                float3 color;
                if (inverted)
                {
                    color = FlashedScene(uv, p, scene, phase, frame);
                    float strike = max(streak, crest * (cold ? .65 : 1));
                    float3 lineInk = cold ? _InkColor.rgb : float3(.29, .085, .066);
                    color = lerp(color, lineInk, strike * (cold ? .86 : .81));
                    color = lerp(color, lineInk, sparks.x * (cold ? .28 : .53));
                    color += core * .32;
                }
                else
                {
                    float halo = exp(-abs(strokeUV.y) * 37) * exp(-abs(strokeUV.x) * 1.1);
                    float bloom = .57 * halo + exp(-radius * 8.5) * .85 + sparks.y * .52 + crestHalo;
                    // Spectral edges flank the white core and the pink halo stays local to the strike.
                    float red = Streak(strokeUV + float2(0, width * .52 * _Fringing), leftEdge, 1.23, width);
                    float blue = Streak(strokeUV - float2(0, width * .65 * _Fringing), leftEdge, 1.23, width);
                    float energy = max(max(streak, crest), max(core, sparks.x * .87));
                    color = scene * .008 + float3(.014, .016, .019);
                    color += _Intensity * (_SparkTint.rgb * (bloom + crest * .19)
                        + float3(.54, .005, .10) * red + float3(.10, .074, .56) * blue
                        + energy * (phase == 4 ? 1.65 : 1.48));
                }

                float release = 1 - smoothstep(8.78, 9, frame);
                return float4(lerp(scene, max(0, color), release), 1);
            }
            ENDHLSL
        }
    }
}
