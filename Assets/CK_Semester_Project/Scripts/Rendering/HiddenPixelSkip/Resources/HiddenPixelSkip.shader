// 먼저 그려 둔 깊이를 화면 깊이에 옮겨 넣는다. HiddenPixelSkip.cs 가 쓴다.
Shader "Hidden/CK/Hidden Pixel Skip"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Name "Fill Depth"
            ZTest Always
            ZWrite On
            Cull Off
            ColorMask 0

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            Texture2D<float> _HiddenPixelSkipDepth;

            float4 Vert(uint id : SV_VertexID) : SV_Position
            {
                return GetFullScreenTriangleVertexPosition(id);
            }

            // 같은 물체를 다시 그려도 깊이의 끝자리가 다를 수 있어서 아주 조금(6만분의 1) 뒤로 넣는다.
            // 보이는 픽셀은 곧 진짜 깊이로 덮이므로 최종 깊이와 색은 그대로다.
            float Frag(float4 position : SV_Position) : SV_Depth
            {
                float depth = _HiddenPixelSkipDepth.Load(int3(position.xy, 0));
                #if UNITY_REVERSED_Z
                    return depth * (1.0 - 1.0 / 65536.0);
                #else
                    return 1.0 - (1.0 - depth) * (1.0 - 1.0 / 65536.0);
                #endif
            }
            ENDHLSL
        }
    }
}
