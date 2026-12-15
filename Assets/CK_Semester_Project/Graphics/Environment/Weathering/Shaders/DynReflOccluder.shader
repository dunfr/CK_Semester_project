// 동적객체 반사용 가림막: 배경을 색 없이 깊이만 그려, 배경 뒤에 있는 캐릭터·몬스터가 반사에 비치지 않게 한다.
Shader "Hidden/Semester/DynReflOccluder"
{
    SubShader
    {
        Pass
        {
            ZTest LEqual ZWrite On Cull Back ColorMask 0
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct A { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 positionCS : SV_POSITION; };
            V vert(A i)
            {
                V o;
                UNITY_SETUP_INSTANCE_ID(i);
                o.positionCS = TransformObjectToHClip(i.positionOS.xyz);
                return o;
            }
            half4 frag(V i) : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
