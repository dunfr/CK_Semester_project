using UnityEngine;

namespace CK.SemesterProject.SkillSequence
{
    /// <summary>
    /// 컷신 프리팹의 이펙트를 시전자 칼 소켓(BladeSocket)에 붙은 것처럼 따라가게 한다.
    /// 자식으로 옮기지 않고 위치만 맞추므로 컷신이 끝나 프리팹이 지워지면 이펙트도 함께 지워진다.
    /// SkillCutscenePlayer가 재생 직전에 Bind를 호출한다.
    /// </summary>
    public sealed class SkillCutsceneCasterSocket : MonoBehaviour
    {
        [SerializeField, Tooltip("소켓 기준 위치")]
        private Vector3 _localPosition;
        [SerializeField, Tooltip("소켓 기준 회전")]
        private Quaternion _localRotation = Quaternion.identity;

        private Transform _socket;

        public void SetOffset(Vector3 localPosition, Quaternion localRotation)
        {
            _localPosition = localPosition;
            _localRotation = localRotation;
        }

        public void Bind(Transform caster)
        {
            _socket = WeaponEffectSocket.Find(caster);
            if (_socket == null && caster != null)
            {
                Debug.LogWarning($"SkillCutsceneCasterSocket: {caster.name}에서 {WeaponEffectSocket.SocketName}을 찾지 못했습니다.", this);
            }
            Follow();
        }

        // 애니메이션이 칼을 옮긴 뒤에 따라간다.
        private void LateUpdate()
        {
            Follow();
        }

        private void Follow()
        {
            if (_socket != null)
            {
                transform.SetPositionAndRotation(_socket.TransformPoint(_localPosition), _socket.rotation * _localRotation);
            }
        }
    }
}
