using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace CK.SemesterProject.Rendering
{
    /// <summary>
    /// 구역별 조명 그림자 거리. APV 박스(Probe Volume)에 붙여 쓰고, 구역 범위는 그 APV 박스의 크기·위치·회전을 그대로 쓴다.
    /// 카메라가 이 APV 박스 안에 있으면 LampShadowLimiter 가 여기 값을 쓴다. APV 박스를 고치면 그림자 구역도 같이 따라간다.
    /// 박스가 겹치면 priority 가 높은 쪽, 같으면 작은 박스가 이긴다. 어느 박스에도 없으면 LampShadowLimiter 의 기본값.
    ///
    /// 거리는 카메라에서 조명까지(m). 0 이면 제한 없음.
    ///   그림자 최대 거리 : 이보다 먼 조명은 그림자를 끈다(빛은 그대로).
    ///   High / Medium 최대 거리 : 이보다 먼 조명은 그 해상도 단계를 주지 않는다.
    /// 좁은 방·복도는 짧게, 넓은 홀·긴 복도는 길게 주면 된다.
    /// </summary>
    [RequireComponent(typeof(ProbeVolume))]
    public sealed class LampShadowZone : MonoBehaviour
    {
        private static readonly List<LampShadowZone> Active = new List<LampShadowZone>();

        [Tooltip("겹칠 때 높은 쪽이 이긴다.")]
        public int priority;

        [Header("그림자 거리 (m, 0 = 제한 없음)")]
        public float shadowMaxDistance = 30f;
        public float highMaxDistance = 8f;
        public float mediumMaxDistance = 18f;

        private ProbeVolume _volume;

        private void OnEnable()
        {
            _volume = GetComponent<ProbeVolume>();
            Active.Add(this);
        }

        private void OnDisable()
        {
            Active.Remove(this);
        }

        private Vector3 Size => _volume != null ? _volume.size : Vector3.zero;

        public bool Contains(Vector3 worldPoint)
        {
            Vector3 local = Quaternion.Inverse(transform.rotation) * (worldPoint - transform.position);
            Vector3 half = Size * 0.5f;
            return Mathf.Abs(local.x) <= half.x && Mathf.Abs(local.y) <= half.y && Mathf.Abs(local.z) <= half.z;
        }

        public static LampShadowZone Find(Vector3 worldPoint)
        {
            LampShadowZone best = null;
            float bestVolume = float.MaxValue;
            foreach (LampShadowZone zone in Active)
            {
                if (zone == null || !zone.Contains(worldPoint))
                {
                    continue;
                }
                Vector3 s = zone.Size;
                float volume = s.x * s.y * s.z;
                if (best == null || zone.priority > best.priority || (zone.priority == best.priority && volume < bestVolume))
                {
                    best = zone;
                    bestVolume = volume;
                }
            }
            return best;
        }
    }
}
