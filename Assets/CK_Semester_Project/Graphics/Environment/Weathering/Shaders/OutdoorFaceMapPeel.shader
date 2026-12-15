// '외벽 구운 빛 차단'의 실내 지도를 구울 때만 쓰는 셰이더 (에디터 전용, 게임 화면에는 쓰이지 않는다).
// 위에서 내려다보며 건물을 한 겹씩 벗겨 그린다: 앞 겹보다 아래에 있는 면만 그려서 다음 겹을 얻는다.
// 출력 = (면 높이 y, 면이 위를 보는 정도, 렌더러 번호, 1)
Shader "Hidden/Semester/Background/OutdoorFaceMapPeel"
{
    SubShader
    {
        Pass
        {
            Cull Off ZTest LEqual ZWrite On
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_PeelPrev);
            float _PeelId;
            float _PeelUse;
            struct v2f { float4 pos : SV_POSITION; float y : TEXCOORD0; float3 n : TEXCOORD1; };
            v2f vert(float4 vertex : POSITION, float3 normal : NORMAL)
            {
                v2f o;
                float3 w = TransformObjectToWorld(vertex.xyz);
                o.pos = TransformWorldToHClip(w);
                o.y = w.y;
                o.n = TransformObjectToWorldNormal(normal);
                return o;
            }
            float4 frag(v2f i) : SV_Target
            {
                if (_PeelUse > 0.5)
                {
                    float prev = LOAD_TEXTURE2D(_PeelPrev, int2(i.pos.xy)).r;
                    clip(prev - 0.03 - i.y);
                }
                return float4(i.y, i.n.y, _PeelId, 1);
            }
            ENDHLSL
        }
    }
}
