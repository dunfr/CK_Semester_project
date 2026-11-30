using UnityEngine;

namespace CK.SemesterProject.LevelDesign
{
    /// <summary>캡슐 탈출 연출의 고정 카메라 한 컷. 좌표는 캡슐 누운 기준점 기준(m).</summary>
    [System.Serializable]
    public sealed class PodCameraShot
    {
        [SerializeField, Tooltip("카메라 위치(+X 출구 쪽, +Y 위, +Z 발 쪽, m)")]
        private Vector3 _position;
        [SerializeField, Tooltip("카메라가 바라볼 지점(같은 기준, m)")]
        private Vector3 _lookAt;
        [SerializeField, Range(10f, 90f), Tooltip("세로 시야각(도)")]
        private float _fieldOfView = 45f;

        public PodCameraShot(Vector3 position, Vector3 lookAt, float fieldOfView)
        {
            _position = position;
            _lookAt = lookAt;
            _fieldOfView = fieldOfView;
        }

        public Vector3 Position => _position;
        public Vector3 LookAt => _lookAt;
        public float FieldOfView => _fieldOfView;
    }
}
