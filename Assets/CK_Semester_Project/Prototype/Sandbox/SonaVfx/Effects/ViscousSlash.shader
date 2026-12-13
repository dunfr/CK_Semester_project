Shader "CK/Sona/Viscous Slash"
{
    Properties
    {
        _Blood ("Deep blood", Color) = (0.32,0.007,0.024,1)
        [HDR] _Edge ("Thin edge", Color) = (1,0.035,0.05,1)
        [HDR] _Glint ("Wet reflection", Color) = (1,0.52,0.48,1)
        _Ambient ("Ambient", Range(0,2)) = 0.65
        _Diffuse ("Main light", Range(0,3)) = 0.8
        _Gloss ("Gloss", Range(2,128)) = 42
        _Specular ("Reflection strength", Range(0,5)) = 1.8
        _Emission ("Edge emission", Range(0,5)) = 0.75
        _Stretch ("Filament length", Range(0,1)) = 0.88
        _Flow ("Flow cycles", Range(0,5)) = 1.2
        [Toggle] _Sweep ("Swept ribbon", Float) = 0
        [Toggle] _Droplet ("Droplet", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _Blood, _Edge, _Glint;
                float _Ambient, _Diffuse, _Gloss, _Specular, _Emission, _Stretch, _Flow, _Droplet, _Sweep;
            CBUFFER_END
            struct Input { float3 position : POSITION; float3 normal : NORMAL; float4 color : COLOR; float3 uv : TEXCOORD0; };
            struct Output {
                float4 position : SV_POSITION;
                float3 world : TEXCOORD0;
                float3 normal : TEXCOORD1;
                float3 uv : TEXCOORD2;
                float4 color : COLOR;
            };
            Output vert(Input i)
            {
                Output o;
                o.world = TransformObjectToWorld(i.position);
                o.position = TransformWorldToHClip(o.world);
                o.normal = TransformObjectToWorldNormal(i.normal);
                o.uv = i.uv;
                o.color = i.color;
                return o;
            }
            half4 frag(Output i) : SV_Target
            {
                float u = i.uv.x, v = i.uv.y;
                float t = i.uv.z * _Flow * 6.283185;
                float3 view = GetWorldSpaceNormalizeViewDir(i.world);
                float3 n = normalize(i.normal);
                n *= dot(n,view) < 0 ? -1 : 1;
                float coverage, rim;
                if (_Sweep > 0.5)
                {
                    // Long red outer lip, torn inner brush marks and a darker wet core.
                    float wave = sin(11*u-t) + .38*sin(24*u+t);
                    float y = v + .042*wave + .012*sin(42*u+7*v-t);
                    float cut = .10 + .07*sin(14*u+t) + .026*sin(49*u-t);
                    float body = smoothstep(cut,cut+.035,y)*(1-smoothstep(.94,1,y));
                    float slit = abs(y-.69-.12*u-.025*sin(16*u+t));
                    body *= smoothstep(.024,.044,slit+.06*saturate(1-4*u));
                    float tear = abs(y-.27+.18*u+.033*sin(21*u-t));
                    body *= smoothstep(.018,.045,tear+.08*saturate(1-3*u));
                    coverage = body*(1-smoothstep(.76,1,u));
                    rim = .85*smoothstep(.69,.86,y)+.28*exp(-85*abs(y-cut-.052));
                    rim += .08*pow(saturate(sin(27*y+2*wave)),4);
                    n = normalize(n+.23*sin(14*y+wave)*UNITY_MATRIX_V[1].xyz);
                }
                else if (_Droplet > 0.5)
                {
                    float2 p = i.uv.xy * 2 - 1;
                    float r = dot(p,p);
                    coverage = 1 - smoothstep(0.72,1.0,r);
                    rim = r;
                    n = normalize(view * sqrt(saturate(1-r)) + mul(p, (float2x3)UNITY_MATRIX_V));
                }
                else
                {
                    // A continuous meniscus feeds narrow, uneven, rounded threads.
                    float x = u + 0.042*v*v + 0.004*sin(t+u*19)*v;
                    float wave = sin(31*x-t) + 0.48*sin(72*x+t);
                    float phase = 65*x + 1.6*sin(27*x+t*0.25);
                    float dx = abs(frac(phase/6.283185+0.5)-0.5);
                    float lip = 0.26 + 0.038*wave;
                    float depth = _Stretch * (0.38+0.20*sin(22*x+t)+0.075*cos(40*x-t));
                    float h = v-lip;
                    float radius = 0.047+0.024*sin(phase*0.05+t+u*23);
                    float neck = 0.026+0.19*exp(-max(0,h)*19)+0.018*sin(u*28+t);
                    float thread = max(dx-neck,h-depth);
                    float bead = length(float2(dx,(h-depth)*1.65))-radius;
                    float sdf = min(h,min(thread,bead));
                    float aa = max(fwidth(sdf),0.008);
                    coverage = smoothstep(0,0.09,v)*(1-smoothstep(-aa,aa,sdf));
                    coverage *= smoothstep(0,0.05,min(u,1-u));
                    float lineDistance = abs(v-0.135-0.019*wave);
                    rim = saturate(0.66*exp(-58*lineDistance)+0.28*smoothstep(-0.04,0,sdf));
                    rim += 0.5*exp(-95*abs(bead+0.013));
                    n = normalize(n + 0.35*sin(v*19+wave)*UNITY_MATRIX_V[1].xyz);
                }
                Light key = GetMainLight();
                float3 lighting = _Ambient + _Diffuse * key.color * saturate(dot(n,key.direction));
                float spec = pow(saturate(dot(n,SafeNormalize(view+key.direction))),_Gloss);
                float3 color = lerp(_Blood.rgb,_Edge.rgb,rim)*lighting + _Edge.rgb*rim*_Emission;
                color += _Glint.rgb * key.color * spec * _Specular;
                return half4(color,coverage*_Blood.a)*i.color;
            }
            ENDHLSL
        }
    }
}

