using UnityEngine;
using UnityEngine.Playables;

namespace CK.SemesterProject.SkillSequence
{
    /// <summary>
    /// 카메라 무빙이 필요한 스킬 컷신(필살기 등). 이펙터가 만든 Unity Timeline을 그대로 재생한다.
    /// 프리팹 안에 PlayableDirector(타임라인)와 시네머신 가상 카메라·컷신용 이펙트를 함께 넣는다.
    /// 스킬 연출 스튜디오는 이 컷신을 미리보지 않으며, 편집은 Timeline 창에서 한다.
    /// 제작 씬과 같은 카메라 구도가 필요하면 시전자 모델·타깃 배치 재현을 켠다.
    /// </summary>
    [CreateAssetMenu(menuName = "CK/Skill Cutscene", fileName = "SkillCutscene")]
    public sealed class SkillCutsceneAsset : ScriptableObject
    {
        [SerializeField, Tooltip("PlayableDirector(타임라인)가 들어 있는 컷신 프리팹")]
        private GameObject _prefab;
        [SerializeField, Tooltip("켜면 시전자 위치·방향을 기준으로 프리팹을 놓습니다. 끄면 프리팹에 저장된 월드 위치 그대로 둡니다.")]
        private bool _alignToCaster = true;
        [SerializeField, Tooltip("이 이름의 타임라인 트랙은 재생할 때 시전자에 자동 연결됩니다(Animation 트랙이면 시전자의 Animator).")]
        private string _casterTrackName = "Caster";
        [SerializeField, Tooltip("이 이름의 타임라인 트랙은 재생할 때 대상(맞는 쪽)에 자동 연결됩니다.")]
        private string _targetTrackName = "Target";
        [SerializeField, Tooltip("컷신이 끝나면 생성한 프리팹을 지웁니다.")]
        private bool _destroyOnFinish = true;
        [Header("제작 씬의 배치 재현 (아래 좌표는 컷신 루트 기준)")]
        [SerializeField, Tooltip("켜면 컷신 동안 시전자 모델(Animator)을 제작 씬에서 서 있던 자리·방향·크기로 맞추고 끝나면 되돌립니다. 얼굴·몸을 가까이 잡는 카메라가 있는 컷신에 필요합니다")]
        private bool _matchCasterModel;
        [SerializeField]
        private Vector3 _casterModelPosition;
        [SerializeField]
        private Vector3 _casterModelEuler;
        [SerializeField]
        private Vector3 _casterModelScale = Vector3.one;
        [SerializeField, Tooltip("켜면 전투에서 컷신 동안 대상을 제작 씬의 타깃 자리에 세우고 다른 적은 숨깁니다. 타깃을 바라보는 카메라·이펙트가 있는 컷신에 필요합니다")]
        private bool _stageTarget;
        [SerializeField, Tooltip("타깃 자리. 높이(y)는 쓰지 않고 대상이 서 있는 높이를 유지합니다")]
        private Vector3 _targetPosition;
        [SerializeField]
        private float _targetYaw;

        public bool MatchCasterModel => _matchCasterModel;
        public Vector3 CasterModelPosition => _casterModelPosition;
        public Quaternion CasterModelRotation => Quaternion.Euler(_casterModelEuler);
        public Vector3 CasterModelScale => _casterModelScale;
        public bool StageTarget => _stageTarget;
        public Vector3 TargetPosition => _targetPosition;
        public float TargetYaw => _targetYaw;

        public GameObject Prefab => _prefab;
        public bool AlignToCaster => _alignToCaster;
        public string CasterTrackName => _casterTrackName;
        public string TargetTrackName => _targetTrackName;
        public bool DestroyOnFinish => _destroyOnFinish;

        /// <summary>타임라인 길이(초). 프리팹이나 타임라인이 없으면 0.</summary>
        public float Duration
        {
            get
            {
                PlayableDirector director = _prefab != null ? _prefab.GetComponentInChildren<PlayableDirector>(true) : null;
                return director != null && director.playableAsset != null ? (float)director.playableAsset.duration : 0f;
            }
        }
    }
}
