Shader "CK/Particles/Procedural Blood"
{
    Properties
    {
        _BaseColor ("BaseColor",Color) = (.47843,.06275,.09412,1)
        _SecondaryColor ("SecondaryColor",Color) = (.64706,.07843,.12549,1)
        _ShadowColor ("ShadowColor",Color) = (.29020,.05882,.07843,1)
        _HighlightColor ("HighlightColor",Color) = (.78824,.13333,.16471,1)
        _WetHighlightColor ("WetHighlightColor",Color) = (.92941,.46667,.46667,1)
        _HighlightIntensity ("HighlightIntensity",Range(0,2)) = .85
        _HighlightSize ("HighlightSize",Range(.01,.6)) = .21
        _HighlightOffset ("HighlightOffset",Vector) = (-.31,.29,0,0)
        _EmissiveIntensity ("EmissiveIntensity",Range(0,2)) = 0
        _Opacity ("Opacity",Range(0,1)) = 1
        _DropletRoundness ("DropletRoundness",Range(0,1)) = .56
        _DropletAspectRatio ("DropletAspectRatio",Range(.55,1.5)) = 1
        _ShapeDistortion ("ShapeDistortion",Range(0,.4)) = .13
        _DistortionFrequency ("DistortionFrequency",Range(1,12)) = 4
        _EdgeSoftness ("EdgeSoftness",Range(.001,.3)) = .025
        _ColorVariation ("ColorVariation",Range(0,.5)) = .15
        _TailLength ("TailLength",Range(0,1)) = .36
        _TailThickness ("TailThickness",Range(.08,.6)) = .28
        _Stretch ("Stretch",Range(0,1)) = .6
        _SpeedScale ("Speed at full stretch",Range(.1,15)) = 4
        [Toggle] _SurfaceMark ("Surface mark",Float) = 0
        [PerRendererData] _ImpactTint ("Instance tint",Color) = (1,1,1,1)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Cull Off
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor, _SecondaryColor, _ShadowColor, _HighlightColor, _WetHighlightColor;
                float4 _HighlightOffset, _ImpactTint;
                float _HighlightIntensity, _HighlightSize, _EmissiveIntensity, _Opacity;
                float _DropletRoundness, _DropletAspectRatio, _ShapeDistortion, _DistortionFrequency;
                float _EdgeSoftness, _ColorVariation, _TailLength, _TailThickness, _Stretch, _SpeedScale, _SurfaceMark;
            CBUFFER_END
            struct Input
            {
                float3 pos : POSITION;
                half4 color : COLOR;
                float4 uvAgeSpeed : TEXCOORD0;
                float4 velocityCenterX : TEXCOORD2;
                float2 centerYZ : TEXCOORD3;
                float4 randomCurve : TEXCOORD1; // StableRandomXYZ, Custom1X
            };
            struct Varying
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float4 shape : TEXCOORD1;
                half4 color : COLOR;
            };
            Varying vert(Input i)
            {
                Varying o;
                // A mirrored rig can turn Unity billboards edge-on. Rebuild from the world
                // simulation centre and the scaled corner radius. Surface quads keep their normal.
                float3 center = float3(i.velocityCenterX.w, i.centerYZ);
                float3 position = TransformObjectToWorld(i.pos);
                if (_SurfaceMark < .5)
                {
                    float halfSize = distance(position,center)*.70710678;
                    float2 offset = (i.uvAgeSpeed.xy*2-1)*halfSize;
                    position = center + UNITY_MATRIX_V[0].xyz*offset.x + UNITY_MATRIX_V[1].xyz*offset.y;
                }
                o.pos = TransformWorldToHClip(position);
                o.color = i.color * _ImpactTint;
                // Rotate the mask in screen space. A velocity-facing quad can go edge-on.
                float2 v = mul((float3x3)UNITY_MATRIX_V,i.velocityCenterX.xyz).xy;
                float2 axis = dot(v,v) > 1e-6 ? normalize(v) : float2(0,1);
                float2 centered = i.uvAgeSpeed.xy*2-1;
                o.uv = float2(dot(centered,float2(axis.y,-axis.x)),dot(centered,axis));
                float speed = saturate(i.uvAgeSpeed.w/_SpeedScale);
                o.shape = float4(i.randomCurve.xyz, saturate(i.randomCurve.w * speed * _Stretch));
                return o;
            }
            half4 frag(Varying i) : SV_Target
            {
                float3 seed = i.shape.xyz;
                float pull = i.shape.w;
                float tail = _TailLength * pull;
                float phase = seed.x * 6.283185;
                float2 p = i.uv;
                p.y -= .28*tail;
                float aspect = _DropletAspectRatio * lerp(.89,1.11,seed.y);
                p /= float2(.71*(1-.31*pull)/max(1,aspect), .68*min(1,aspect)+.14*pull-.19*tail);
                p.x += (seed.z-.5)*p.y*p.y*(1-_DropletRoundness)*.6;
                float2 ripple = sin(p.yx*_DistortionFrequency + float2(phase,phase*2));
                p += ripple * _ShapeDistortion * (.28+.48*seed.x);
                p.x *= 1 - clamp(p.y,-1,1)*(1-_DropletRoundness)*(.12+.18*seed.y);
                float radius = length(p);
                // Smooth union of the core, an off-centre lobe and a short trailing capsule.
                float2 lobe = p-float2((seed.x-.5)*1.32,-.54);
                float d = min(radius-1, length(lobe)-(.24+.38*seed.z)*(1-.6*_DropletRoundness));
                float2 stem = p;
                stem.y += clamp(-p.y,.35,.35+1.28*tail);
                float delta = length(stem)-_TailThickness;
                float join = saturate(.5+.5*(delta-d)/.19);
                d = lerp(delta,d,join)-.19*join*(1-join);
                float aa = max(_EdgeSoftness,min(.48,.55*fwidth(d)));
                float coverage = 1-smoothstep(-aa,aa,d);
                float3 c = lerp(_ShadowColor.rgb,_BaseColor.rgb,.38+.62*smoothstep(0,.9,radius));
                c = lerp(c,_SecondaryColor.rgb,saturate(.28+.48*p.y+.18*seed.z-.16*p.x));
                float2 spot = (p-_HighlightOffset.xy-(seed.xy-.5)*.22)*float2(.88,1.32);
                float r = length(spot)/_HighlightSize;
                float wet = 1-smoothstep(.15,1,r);
                c = lerp(c,_HighlightColor.rgb,saturate((1-smoothstep(.55,2.3,r))*_HighlightIntensity));
                c = lerp(c,_WetHighlightColor.rgb,saturate(wet*_HighlightIntensity));
                c *= 1+(seed.y*2-1)*_ColorVariation;
                // Keep the broad glow blood-colored and put the HDR peak on the wet spot.
                float reflection = 1-smoothstep(.2,2.3,r);
                float3 emission = reflection * _SecondaryColor.rgb
                    + wet * 3.0 * _WetHighlightColor.rgb;
                c = c * (1.0 + 3.0 * _EmissiveIntensity) + _EmissiveIntensity * emission;
                return half4(c,coverage*_Opacity)*i.color;
            }
            ENDHLSL
        }
    }
}
