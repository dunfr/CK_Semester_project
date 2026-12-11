using System;
using System.Collections.Generic;
using UnityEngine;

namespace CK.SemesterProject.Rendering
{
    /// <summary>
    /// 배경 웨더링(먼지·때·긁힘) 씬 데이터. 셰이더 "Semester/Background/Lit Weathered" 를 쓰는 재질에 전역으로 들어간다.
    /// 세기·색 같은 '얼마나 더럽게'는 재질 인스펙터의 '웨더링' 칸에서 재질마다 조절한다.
    /// 이 오브젝트는 켜기/끄기, 마스크·구석 데이터, 바닥 높이만 맡는다.
    /// 재질 교체와 구석 굽기는 인스펙터 버튼(BackgroundWeatheringEditor)으로 한다.
    /// 캡슐방은 '구역' 박스 하나(고운 구석 데이터), 다른 실내 맵은 바닥·벽·천장 모듈 이름으로 골라
    /// 표면 근처 4 m 블록만 굵게 구운 구석 데이터를 쓴다(맵 전체를 곱게 구우면 너무 커서).
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [AddComponentMenu("CK/Rendering/배경 웨더링")]
    public sealed class BackgroundWeathering : MonoBehaviour
    {
        [Serializable]
        public sealed class Swap
        {
            public Renderer renderer;
            public Material[] original;
        }

        [Serializable]
        public sealed class MaterialPair
        {
            public Material original;
            public Material weathered;
            [Tooltip("구역 이름. 비어 있으면 캡슐방(1구역).")]
            public string zone;
        }

        [Serializable]
        public sealed class PartRoot
        {
            public Transform root;
            [Tooltip("비워 두면 모듈마다 가장 가까운 구역 지점(===구역=== 아래)의 구역으로 나눈다.")]
            public string zone;
            [Tooltip("켜면 이름과 상관없이 이 아래 전부(예: 엘리베이터 벽 큐브).")]
            public bool allModules;
            [Tooltip("이 루트에서만 더 바꿀 모듈 이름 앞부분(예: X구역 기둥 \"pillar\").")]
            public List<string> extraNames = new List<string>();
        }

        [Serializable]
        public sealed class ZoneArea
        {
            public string zone;
            [Tooltip("중심이 이 상자 안인 모듈은 이 구역. '부위 루트'의 구역보다 먼저.")]
            public Bounds area;
        }

        [Header("씬 공통")]
        [Tooltip("바닥 높이(y). 벽 아래 때의 기준.")]
        public float floorY = 105.2f;
        [Tooltip("이 값부터 구석으로 본다. 평평한 면은 약 0.35.")]
        [Range(0f, 1f)] public float cavityStart = 0.42f;
        [Range(0.05f, 1f)] public float cavityRange = 0.3f;

        [Header("데이터 (버튼으로 만들어진다)")]
        public Texture2D mask;
        public Texture3D cavity;
        public Vector3 cavityMin;
        public Vector3 cavitySize;
        [Tooltip("웨더링을 넣을 구역(월드 박스).")]
        public Bounds area = new Bounds(new Vector3(-329.02f, 107.97f, -60.57f), new Vector3(25.76f, 5.95f, 22.87f));
        public List<Swap> swaps = new List<Swap>();

        [Header("다른 실내 맵 (바닥·벽·천장 자동)")]
        [Tooltip("이 아래 모듈 중 이름이 '부위 이름'으로 시작하는 것만 바꾼다.")]
        public List<PartRoot> partRoots = new List<PartRoot>();
        [Tooltip("구역 지점들의 부모(씬의 ===구역===). 구역마다 재질 복사본을 따로 만든다.")]
        public Transform zoneMarkers;
        [Tooltip("상자로 정하는 구역(지점이 없는 위층 복도·엘리베이터 등).")]
        public List<ZoneArea> zoneAreas = new List<ZoneArea>();
        [Tooltip("움직이는 부품(문 등). 적용할 때 '웨더링 고정'을 붙여 때 무늬가 부품에 붙어 다니게 한다. LevelDoor 의 문짝은 자동으로 들어간다.")]
        public List<Transform> movingParts = new List<Transform>();
        [Tooltip("바꾸지 않을 구역(실외 등).")]
        public List<string> excludeZones = new List<string> { "9 외부 파이프" };
        [Tooltip("바꿀 모듈 이름 앞부분. 바닥·벽·천장만 (조명·파이프·문·기둥·소품 제외).")]
        public List<string> partNames = new List<string>
        {
            "floor", "cmbt_floor", "ceil", "wall_", "in_wall", "out_wall", "hall_wall", "door_wall",
        };

        [Header("다른 실내 맵 구석 데이터 (버튼으로 만들어진다)")]
        [Tooltip("넓은 맵용 구석 칸 크기(m). 캡슐방(0.12)보다 굵다.")]
        public float brickVoxel = 0.4f;
        public int brickInner = 10;
        public Texture3D brickAtlas;
        public Texture3D brickIndex;
        public Vector3 brickMin;
        public Vector3Int brickDims;
        public List<MaterialPair> materials = new List<MaterialPair>();

        private static readonly int MaskId = Shader.PropertyToID("_BgWeatherMask");
        private static readonly int CavityId = Shader.PropertyToID("_BgWeatherCavity");
        private static readonly int GlobalId = Shader.PropertyToID("_BgWeatherGlobal");
        private static readonly int CavityMinId = Shader.PropertyToID("_BgWeatherCavityMin");
        private static readonly int CavityInvSizeId = Shader.PropertyToID("_BgWeatherCavityInvSize");
        private static readonly int CavityRemapId = Shader.PropertyToID("_BgWeatherCavityRemap");
        private static readonly int BrickAtlasId = Shader.PropertyToID("_BgWeatherBrickAtlas");
        private static readonly int BrickIndexId = Shader.PropertyToID("_BgWeatherBrickIndex");
        private static readonly int BrickMinId = Shader.PropertyToID("_BgWeatherBrickMin");
        private static readonly int BrickParamsId = Shader.PropertyToID("_BgWeatherBrickParams");
        private static readonly int BrickDimsId = Shader.PropertyToID("_BgWeatherBrickDims");
        private static readonly int BrickAtlasInvId = Shader.PropertyToID("_BgWeatherBrickAtlasInv");

        private void OnEnable() => Push();
        private void OnValidate() => Push();
        private void Update() => Push();

        private void OnDisable()
        {
            Shader.SetGlobalVector(GlobalId, new Vector4(0f, floorY, 0f, 0f));
        }

        public void Push()
        {
            Shader.SetGlobalTexture(MaskId, mask != null ? (Texture)mask : Texture2D.blackTexture);
            bool hasCavity = cavity != null && cavitySize.x > 0f && cavitySize.y > 0f && cavitySize.z > 0f;
            if (hasCavity)
            {
                Shader.SetGlobalTexture(CavityId, cavity);
            }
            Shader.SetGlobalVector(GlobalId, new Vector4(isActiveAndEnabled ? 1f : 0f, floorY, 0f, 0f));
            Shader.SetGlobalVector(CavityMinId, new Vector4(cavityMin.x, cavityMin.y, cavityMin.z, hasCavity ? 1f : 0f));
            Shader.SetGlobalVector(CavityInvSizeId, hasCavity
                ? new Vector4(1f / cavitySize.x, 1f / cavitySize.y, 1f / cavitySize.z, 0f)
                : Vector4.zero);
            Shader.SetGlobalVector(CavityRemapId, new Vector4(cavityStart, cavityRange, 0f, 0f));

            bool hasBricks = brickAtlas != null && brickIndex != null && brickVoxel > 0f && brickInner > 0
                && brickDims.x > 0 && brickDims.y > 0 && brickDims.z > 0;
            if (hasBricks)
            {
                Shader.SetGlobalTexture(BrickAtlasId, brickAtlas);
                Shader.SetGlobalTexture(BrickIndexId, brickIndex);
                Shader.SetGlobalVector(BrickAtlasInvId, new Vector4(1f / brickAtlas.width, 1f / brickAtlas.height, 1f / brickAtlas.depth, 0f));
            }
            Shader.SetGlobalVector(BrickMinId, new Vector4(brickMin.x, brickMin.y, brickMin.z, hasBricks ? 1f : 0f));
            Shader.SetGlobalVector(BrickParamsId, new Vector4(brickVoxel * brickInner, brickInner, brickInner + 2, brickVoxel));
            Shader.SetGlobalVector(BrickDimsId, new Vector4(brickDims.x, brickDims.y, brickDims.z, 0f));
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.8f, 0.6f, 0.3f, 1f);
            Gizmos.DrawWireCube(area.center, area.size);
            Gizmos.color = new Color(0.4f, 0.8f, 0.6f, 1f);
            foreach (ZoneArea z in zoneAreas) if (z != null) Gizmos.DrawWireCube(z.area.center, z.area.size);
        }
    }
}
