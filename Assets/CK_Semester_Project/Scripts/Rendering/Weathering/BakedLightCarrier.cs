using UnityEngine;

namespace CK.SemesterProject.Rendering
{
    /// <summary>
    /// 움직이는 칸(엘리베이터)이 출발 자리에서 구운 빛(APV 간접광)을 그대로 들고 가게 한다.
    /// 구운 빛은 '자리'에 저장돼 있어서, 칸이 내려가면 그 자리를 떠나 칸 안이 까매진다.
    /// 이 컴포넌트가 칸 상자의 지금 위치와 움직인 거리를 셰이더에 넘기면,
    /// 배경 셰이더(Semester/Background/Lit Weathered)가 상자 안에서는 출발 자리의 빛을 읽는다.
    /// 조명 자체(실시간 빛)는 건드리지 않는다. 상자는 씬 뷰에서 노란 선으로 보인다.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [AddComponentMenu("CK/Rendering/구운 빛 들고 가기 (엘리베이터)")]
    public sealed class BakedLightCarrier : MonoBehaviour
    {
        [Tooltip("칸과 함께 움직이는 물체 하나(칸 바닥 등). 이 물체가 움직인 만큼 상자도 따라간다.")]
        public Transform follow;
        [Tooltip("출발 자리에서의 칸 상자 중심(월드).")]
        public Vector3 boxCenter;
        [Tooltip("칸 상자 크기(m). 칸 벽·문까지 넉넉히 감싼다.")]
        public Vector3 boxSize = new Vector3(10f, 8f, 12f);
        [Tooltip("상자 가장자리에서 원래 자리의 빛과 섞이는 폭(m). 문이 열렸을 때 바깥과 부드럽게 이어진다.")]
        public float edgeFade = 0.6f;

        private static readonly int CenterId = Shader.PropertyToID("_BgCarryCenter");
        private static readonly int ExtentId = Shader.PropertyToID("_BgCarryExtent");
        private static readonly int OffsetId = Shader.PropertyToID("_BgCarryOffset");

        private Vector3 _startPosition;
        private bool _hasStart;

        private void OnEnable()
        {
            _hasStart = false;
        }

        private void OnDisable()
        {
            Shader.SetGlobalVector(CenterId, Vector4.zero);
        }

        private void LateUpdate()
        {
            if (follow == null || !Application.isPlaying)
            {
                // 편집 중에는 칸이 출발 자리에 있으므로 할 일이 없다.
                Shader.SetGlobalVector(CenterId, Vector4.zero);
                _hasStart = false;
                return;
            }
            if (!_hasStart)
            {
                _startPosition = follow.position;
                _hasStart = true;
            }
            Vector3 offset = follow.position - _startPosition;
            if (offset.sqrMagnitude < 1e-6f)
            {
                Shader.SetGlobalVector(CenterId, Vector4.zero);
                return;
            }
            Vector3 center = boxCenter + offset;
            Shader.SetGlobalVector(CenterId, new Vector4(center.x, center.y, center.z, 1f));
            Shader.SetGlobalVector(ExtentId, new Vector4(boxSize.x * 0.5f, boxSize.y * 0.5f, boxSize.z * 0.5f, Mathf.Max(edgeFade, 0.01f)));
            Shader.SetGlobalVector(OffsetId, offset);
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.yellow;
            Vector3 offset = _hasStart && follow != null ? follow.position - _startPosition : Vector3.zero;
            Gizmos.DrawWireCube(boxCenter + offset, boxSize);
        }
    }
}
