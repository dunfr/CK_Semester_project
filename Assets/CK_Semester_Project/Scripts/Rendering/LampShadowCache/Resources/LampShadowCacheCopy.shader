// 램프 그림자 캐시가 쓰는 깊이 복사/지우기 셰이더.
// 0번 패스: 배경 그림자 저장본(_LampShadowCacheSource)을 같은 픽셀 위치로 그대로 복사한다.
// 1번 패스: 그림자가 없는 값(가장 먼 깊이)으로 지운다.
Shader "Hidden/CK/LampShadowCacheCopy"
{
    SubShader
    {
        Cull Off
        ZTest Always
        ZWrite On
        ColorMask 0

        Pass
        {
            Name "Copy"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 4.5

            Texture2D<float> _LampShadowCacheSource;

            float4 Vert(uint id : SV_VertexID) : SV_Position
            {
                float2 uv = float2((id << 1) & 2, id & 2);
                return float4(uv * 2.0 - 1.0, 0.5, 1.0);
            }

            float Frag(float4 position : SV_Position) : SV_Depth
            {
                return _LampShadowCacheSource.Load(int3(position.xy, 0));
            }
            ENDHLSL
        }

        Pass
        {
            Name "Clear"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 4.5

            float _LampShadowCacheFar;

            float4 Vert(uint id : SV_VertexID) : SV_Position
            {
                float2 uv = float2((id << 1) & 2, id & 2);
                return float4(uv * 2.0 - 1.0, 0.5, 1.0);
            }

            float Frag() : SV_Depth
            {
                return _LampShadowCacheFar;
            }
            ENDHLSL
        }
    }
}
