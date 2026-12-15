// 동적객체 반사용: 캐릭터·몬스터의 카메라 거리(m)만 기록한다. FloorReflectionDrawFeature 가 덮어씌우는 재질로 쓴다.
Shader "Hidden/Semester/DynReflDepth"
{
    SubShader
    {
        Pass
        {
            ZTest LEqual ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct A { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 positionCS : SV_POSITION; float eyeDepth : TEXCOORD0; };
            V vert(A i)
            {
                V o;
                UNITY_SETUP_INSTANCE_ID(i);
                o.positionCS = TransformObjectToHClip(i.positionOS.xyz);
                o.eyeDepth = o.positionCS.w;
                return o;
            }
            float4 frag(V i) : SV_Target { return float4(i.eyeDepth, 0, 0, 1); }
            ENDHLSL
        }
    }
}
