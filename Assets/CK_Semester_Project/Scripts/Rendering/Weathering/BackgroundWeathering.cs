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
        public List<MaterialPair> materials = new List<MaterialPair>();

        private static readonly int MaskId = Shader.PropertyToID("_BgWeatherMask");
        private static readonly int CavityId = Shader.PropertyToID("_BgWeatherCavity");
        private static readonly int GlobalId = Shader.PropertyToID("_BgWeatherGlobal");
        private static readonly int CavityMinId = Shader.PropertyToID("_BgWeatherCavityMin");
        private static readonly int CavityInvSizeId = Shader.PropertyToID("_BgWeatherCavityInvSize");
        private static readonly int CavityRemapId = Shader.PropertyToID("_BgWeatherCavityRemap");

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
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.8f, 0.6f, 0.3f, 1f);
            Gizmos.DrawWireCube(area.center, area.size);
        }
    }
}
