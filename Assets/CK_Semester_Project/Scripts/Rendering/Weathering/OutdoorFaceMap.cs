using System.Collections.Generic;
using UnityEngine;

namespace CK.SemesterProject.Rendering
{
    /// <summary>
    /// 외벽 구운 빛 차단.
    /// 얇은 벽은 안쪽 방의 구운 간접광(APV)이 바깥면까지 번져서 외벽이 얼룩덜룩해진다.
    /// 이 컴포넌트는 위에서 내려다본 '실내 지도'(건물 범위)를 배경 셰이더(Semester/Background/Lit Weathered)에 넘긴다.
    /// 셰이더는 건물 바깥 껍질에 있으면서 앞이 건물 밖인 면만 구운 빛 대신 실외 환경광을 받게 한다.
    /// 방 안을 향한 면, 건물 범위 안의 바닥·천장은 값이 0이라 전혀 바뀌지 않는다. 조명·프로브는 건드리지 않는다.
    /// 또 카메라가 건물 범위 안에 있는 동안은 아무것도 바꾸지 않으므로, 실내에서 보는 화면은 켜기 전과 완전히 같다.
    /// 건물 모양이 바뀌면 인스펙터의 [실내 지도 굽기]를 다시 누른다.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [AddComponentMenu("CK/Rendering/외벽 구운 빛 차단")]
    public sealed class OutdoorFaceMap : MonoBehaviour
    {
        /// <summary>지도 값 0~1 이 뜻하는 거리 범위(m).</summary>
        public const float MapRange = 4f;
        /// <summary>그중 건물 안쪽 몫(m). 지도 값 × MapRange − MapInside = 경계까지의 거리(밖 +, 안 −).</summary>
        public const float MapInside = 1f;

        [Header("적용 범위")]
        [Tooltip("이 상자 안에서만 적용한다(월드). 지도도 이 상자 안의 건물만 보고 굽는다. 위층처럼 겹치는 층은 높이로 빼 둔다.")]
        public Bounds area = new Bounds(new Vector3(0f, 30f, 0f), new Vector3(200f, 60f, 200f));

        [Header("실내 지도 굽기")]
        [Tooltip("건물(벽·바닥·천장)이 들어 있는 부모 오브젝트들. 움직이는 물체, 캐릭터, 햇빛 가림판은 넣지 않는다.")]
        public Transform[] buildingRoots = new Transform[0];
        [Tooltip("벽·천장 모델이 없는데도 실내로 쳐야 하는 자리(월드 상자). 예: 엘리베이터 칸이 다른 층에 가 있어 비어 보이는 도착 자리.")]
        public List<Bounds> extraIndoorBoxes = new List<Bounds>();
        [Tooltip("[실내 지도 굽기]가 만든 지도. 직접 바꾸지 않는다.")]
        public Texture2D map;
        [HideInInspector] public Vector2 mapOrigin;
        [HideInInspector] public Vector2 mapSize;

        [Header("실외 환경광 (외벽이 구운 빛 대신 받는 빛)")]
        [Tooltip("실외 하늘빛 보조광. 비워 두면 아래 색을 쓴다.")]
        public Light skyLight;
        [Tooltip("실외 반사광 보조광. 비워 두면 아래 색과 방향을 쓴다.")]
        public Light bounceLight;
        [Tooltip("하늘빛 보조광이 비어 있을 때 쓰는 색(색 × 세기).")]
        [ColorUsage(false, true)] public Color skyColor = new Color(0.167f, 0.223f, 0.350f);
        [Tooltip("반사광 보조광이 비어 있을 때 쓰는 색(색 × 세기).")]
        [ColorUsage(false, true)] public Color bounceColor = new Color(0.181f, 0.213f, 0.300f);
        [Tooltip("반사광 보조광이 비어 있을 때 빛이 오는 쪽(표면 → 빛).")]
        public Vector3 bounceDirection = new Vector3(0.729f, -0.243f, -0.640f);
        [Tooltip("벽처럼 서 있는 면이 하늘빛을 받는 비율. 0이면 그늘진 외벽이 새까맣고, 올릴수록 그늘이 밝아진다.")]
        [Range(0f, 1f)] public float sideRatio = 0.4f;

        [Header("확인")]
        [Tooltip("켜면 지금 화면에서 바뀌는 면(실외로 판정된 면)이 자홍색으로 보인다(에디터 전용). 카메라가 건물 안에 있으면 아무것도 바뀌지 않으므로 자홍색도 보이지 않는다. 건물 밖에서 외벽이 자홍색이면 정상이다.")]
        public bool showJudgement;

        // 판정 값. 지도 칸 크기(0.125 m)에 맞춘 값이라 인스펙터에 내놓지 않는다.
        private const float FaceOffset = 0.5f;      // 면에서 이만큼 띄운 자리(면 앞 공기)를 본다
        private const float OutsideStart = 0.125f;  // 경계 밖으로 이만큼 나가야 실외
        private const float OutsideBlend = 0.2f;    // 그 뒤로 섞이는 폭
        private const float ShellDepth = 0.35f;     // 면이 경계 안쪽으로 이보다 깊으면 실내 면으로 본다
        private const float EdgeFade = 2f;          // 적용 범위 가장자리에서 서서히 꺼지는 폭
        private const float CameraGateStart = 0f;   // 카메라가 건물 범위 경계에서 이만큼 밖으로 나가면 켜지기 시작
        private const float CameraGateBlend = 1f;   // 그 뒤로 다 켜질 때까지의 폭(벽을 지나 나갈 때 서서히 바뀐다)

        private static readonly int MapId = Shader.PropertyToID("_BgOutdoorMap");
        private static readonly int RectId = Shader.PropertyToID("_BgOutdoorMapRect");
        private static readonly int EdgeId = Shader.PropertyToID("_BgOutdoorMapEdge");
        private static readonly int GateId = Shader.PropertyToID("_BgOutdoorGate");
        private static readonly int StateId = Shader.PropertyToID("_BgOutdoorState");
        private static readonly int ParamsId = Shader.PropertyToID("_BgOutdoorParams");
        private static readonly int SkyColorId = Shader.PropertyToID("_BgOutdoorSkyColor");
        private static readonly int BounceColorId = Shader.PropertyToID("_BgOutdoorBounceColor");
        private static readonly int BounceDirId = Shader.PropertyToID("_BgOutdoorBounceDir");

        private void OnEnable()
        {
            Apply();
        }

        private void OnDisable()
        {
            Shader.SetGlobalVector(StateId, Vector4.zero);
        }

        private void OnValidate()
        {
            if (isActiveAndEnabled)
            {
                Apply();
            }
        }

        private void LateUpdate()
        {
            Apply();
        }

        /// <summary>셰이더에 지금 값을 넘긴다. 지도가 없으면 꺼 둔다.</summary>
        public void Apply()
        {
            if (map == null || mapSize.x <= 0f || mapSize.y <= 0f)
            {
                Shader.SetGlobalVector(StateId, Vector4.zero);
                return;
            }
            float mode = showJudgement && Application.isEditor ? 2f : 1f;
            Shader.SetGlobalTexture(MapId, map);
            Shader.SetGlobalVector(RectId, new Vector4(mapOrigin.x, mapOrigin.y, 1f / mapSize.x, 1f / mapSize.y));
            Shader.SetGlobalVector(EdgeId, new Vector4(mapSize.x / EdgeFade, mapSize.y / EdgeFade, 0f, 0f));
            Shader.SetGlobalVector(StateId, new Vector4(mode, MapRange, MapInside, area.max.y));
            Shader.SetGlobalVector(ParamsId, new Vector4(FaceOffset, OutsideStart, OutsideBlend, ShellDepth));
            Shader.SetGlobalVector(GateId, new Vector4(CameraGateStart, CameraGateBlend, 0f, 0f));

            Color sky = FillColor(skyLight, skyColor);
            Color bounce = FillColor(bounceLight, bounceColor);
            Vector3 dir = bounceLight != null ? -bounceLight.transform.forward : bounceDirection;
            dir = dir.sqrMagnitude > 1e-6f ? dir.normalized : Vector3.up;
            Shader.SetGlobalVector(SkyColorId, new Vector4(sky.r, sky.g, sky.b, sideRatio));
            Shader.SetGlobalVector(BounceColorId, new Vector4(bounce.r, bounce.g, bounce.b, 0f));
            Shader.SetGlobalVector(BounceDirId, new Vector4(dir.x, dir.y, dir.z, 0f));
        }

        // 보조광이 연결돼 있으면 그 빛의 색 × 세기(꺼져 있으면 0), 없으면 직접 넣은 색.
        private static Color FillColor(Light light, Color fallback)
        {
            if (light == null)
            {
                return fallback;
            }
            if (!light.isActiveAndEnabled)
            {
                return Color.black;
            }
            Color c = light.color.linear * light.intensity;
            if (light.useColorTemperature)
            {
                c *= Mathf.CorrelatedColorTemperatureToRGB(light.colorTemperature);
            }
            return c;
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0f, 1f, 0.9f);
            Gizmos.DrawWireCube(area.center, area.size);
            Gizmos.color = new Color(0.2f, 1f, 0.4f, 0.9f);
            for (int i = 0; i < extraIndoorBoxes.Count; i++)
            {
                Gizmos.DrawWireCube(extraIndoorBoxes[i].center, extraIndoorBoxes[i].size);
            }
        }
    }
}
