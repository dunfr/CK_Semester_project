using System;
using System.Collections.Generic;
using UnityEngine;

namespace CK.SemesterProject.Rendering
{
    public enum LightGroupKind
    {
        Field,
        Battle,
    }

    /// <summary>
    /// 조명 여러 개의 밝기(Intensity), 범위(Range), 반사광 세기(Indirect Multiplier)를 같은 비율로 한꺼번에 바꾸는 편집 도구의 데이터.
    /// 실제 조작은 인스펙터(LightGroupScalerEditor)에서 한다. 게임 실행 중에는 아무 일도 하지 않고, 빌드에서는 빠진다(EditorOnly 태그).
    ///
    /// 필드용: 전투 구역(x > battleMinX) 밖의 포인트·스폿 조명.
    /// 전투용: 전투 구역 안의 포인트·스폿 조명 + 전투 안개(BattleFog 가 씬에 있을 때).
    ///
    /// 조명마다 "기준값"(배율 1일 때 값)을 기억하고, 적용하면 기준값 × 배율을 넣는다.
    /// 그래서 배율을 몇 번 바꿔도 값이 누적되어 틀어지지 않고, 1로 돌리면 원래 값으로 돌아온다.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("CK/Rendering/조명 일괄 조정")]
    public sealed class LightGroupScaler : MonoBehaviour
    {
        [Serializable]
        public sealed class Entry
        {
            public Light light;
            public float baseIntensity;
            public float baseRange;
            public float baseIndirect;
            [Tooltip("baseIndirect 가 채워졌는지. 반사광 배율이 생기기 전에 저장된 항목은 false 라 지금 값으로 채운다.")]
            public bool hasBaseIndirect;
        }

        public LightGroupKind kind = LightGroupKind.Field;

        [Tooltip("배율 1일 때 각 조명의 값. 인스펙터가 관리한다.")]
        public List<Entry> lights = new List<Entry>();

        public float intensityScale = 1f;
        public float rangeScale = 1f;
        [Tooltip("각 조명의 Indirect Multiplier(반사광 세기)에 곱하는 배율.")]
        public float indirectScale = 1f;

        [Tooltip("방향광(Directional)도 대상에 넣는다. 캐릭터 주광은 RoomKeyLightDirector 가 플레이 중에 바꾸므로 기본은 뺀다.")]
        public bool includeDirectional;
        [Tooltip("꺼져 있는 조명도 대상에 넣는다.")]
        public bool includeInactive;
        [Tooltip("이 x 보다 오른쪽(큰 값)을 전투 구역으로 본다.")]
        public float battleMinX = -150f;

        [Header("전투 안개 (전투용만)")]
        [Tooltip("씬의 BattleFog 컴포넌트. 비어 있으면 인스펙터가 찾아서 넣는다.")]
        public Component fog;
        public float baseFogStart;
        public float baseFogEnd;
        public float fogDistanceScale = 1f;

        public bool InGroup(Light light)
        {
            bool battle = light.transform.position.x > battleMinX;
            return kind == LightGroupKind.Battle ? battle : !battle;
        }

        private void Reset()
        {
            gameObject.tag = "EditorOnly";
        }
    }
}
