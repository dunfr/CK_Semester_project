using CK.SemesterProject.Audio;
using CK.SemesterProject.Battle;
using CK.SemesterProject.LevelDesign;
using UnityEngine;

namespace CK.SemesterProject.Tutorial
{
    /// <summary>
    /// 필드·전투·보스전 BGM을 전투 상태에 맞춰 교차 페이드로 바꾸고, 시설 환경음을 계속 깔아 둔다.
    /// 전투에서 이기면 승리 징글을 들려준 뒤 필드 BGM으로 돌아간다.
    /// 시작 연출(시나리오 영상~캡슐 탈출)이 있으면 끝날 때까지 BGM을 틀지 않는다.
    /// 음악·징글은 설정 화면의 BGM 음량, 환경음은 효과음 음량을 따른다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TutorialMusicPlayer : MonoBehaviour
    {
        [Header("BGM")]
        [SerializeField, Tooltip("필드 탐색 BGM(반복 재생)")]
        private AudioClip _fieldMusic;
        [SerializeField, Tooltip("일반 전투 BGM(반복 재생)")]
        private AudioClip _battleMusic;
        [SerializeField, Tooltip("보스전 BGM(반복 재생). 비우면 일반 전투 BGM을 씁니다.")]
        private AudioClip _bossMusic;
        [SerializeField, Range(0f, 1f), Tooltip("BGM 기본 음량(설정의 BGM 음량이 곱해집니다)")]
        private float _musicVolume = 0.35f;
        [SerializeField, Min(0.01f), Tooltip("BGM이 바뀔 때 교차 페이드 시간(초)")]
        private float _crossfadeSeconds = 1.2f;

        [Header("환경음")]
        [SerializeField, Tooltip("계속 깔리는 시설 환경음(반복 재생)")]
        private AudioClip _ambience;
        [SerializeField, Range(0f, 1f), Tooltip("환경음 기본 음량(설정의 효과음 음량이 곱해집니다)")]
        private float _ambienceVolume = 0.2f;
        [SerializeField, Range(0f, 1f), Tooltip("전투 중 환경음 음량 배율. 음악이 잘 들리도록 줄입니다.")]
        private float _battleAmbienceScale = 0.3f;

        [Header("References")]
        [SerializeField]
        private TutorialBattleController _battle;
        [SerializeField, Tooltip("보스전 구분용(선택). 이 트리거의 보스와 싸우면 보스전 BGM을 씁니다.")]
        private BossBattleTrigger _bossTrigger;
        [SerializeField, Tooltip("시작 연출(선택). 연출이 끝나거나 스킵될 때까지 BGM을 틀지 않습니다.")]
        private TutorialStartSequence _opening;

        private readonly GameAudioSource[] _music = new GameAudioSource[2];
        private GameAudioSource _ambienceSource;
        private int _currentMusic;
        private bool _wasInBattle;
        private bool _isWaitingForOpening;

        private bool IsInBattle => _battle != null && _battle.IsInBattle;

        private void Awake()
        {
            _music[0] = CreateSource("Music A", AudioChannel.Bgm, true);
            _music[1] = CreateSource("Music B", AudioChannel.Bgm, true);
            _ambienceSource = CreateSource("Ambience", AudioChannel.Sfx, true);
        }

        private void OnEnable()
        {
            if (_opening != null)
            {
                _opening.OpeningFinished += OnOpeningFinished;
            }
        }

        private void Start()
        {
            if (_ambience != null)
            {
                _ambienceSource.Source.clip = _ambience;
                _ambienceSource.Source.Play();
            }
            // 연출 컴포넌트가 참조 누락으로 꺼져 있으면(Awake에서 비활성) 기다리지 않는다.
            _isWaitingForOpening = _opening != null && _opening.isActiveAndEnabled;
            if (!_isWaitingForOpening)
            {
                StartCurrentMusic();
            }
        }

        private void Update()
        {
            if (_isWaitingForOpening)
            {
                return;
            }
            bool isInBattle = IsInBattle;
            if (isInBattle != _wasInBattle)
            {
                _wasInBattle = isInBattle;
                PlayMusic(isInBattle ? GetBattleMusic() : _fieldMusic);
            }
            // 히트스톱·연출로 timeScale이 바뀌어도 페이드 속도는 같게 실제 시간을 쓴다.
            FadeSources(Time.unscaledDeltaTime, isInBattle);
        }

        private void OnDisable()
        {
            if (_opening != null)
            {
                _opening.OpeningFinished -= OnOpeningFinished;
            }
        }

        private void OnOpeningFinished()
        {
            if (!_isWaitingForOpening)
            {
                return;
            }
            _isWaitingForOpening = false;
            StartCurrentMusic();
        }

        private void StartCurrentMusic()
        {
            _wasInBattle = IsInBattle;
            PlayMusic(_wasInBattle ? GetBattleMusic() : _fieldMusic);
        }

        private GameAudioSource CreateSource(string sourceName, AudioChannel channel, bool isLooping)
        {
            var sourceObject = new GameObject(sourceName);
            sourceObject.transform.SetParent(transform, false);
            var source = sourceObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = isLooping;
            source.spatialBlend = 0f;
            source.volume = 0f;
            return GameAudioSettings.Register(source, channel);
        }

        private AudioClip GetBattleMusic()
        {
            bool isBossBattle = _bossTrigger != null && _bossTrigger.Boss != null && _battle != null
                && System.Linq.Enumerable.Contains(_battle.EncounterMembers, _bossTrigger.Boss);
            return isBossBattle && _bossMusic != null ? _bossMusic : _battleMusic;
        }

        // 지금 곡과 같으면 그대로 두고, 다르면 다른 쪽 소스에서 새 곡을 0부터 키운다. null이면 지금 곡만 줄인다.
        private void PlayMusic(AudioClip clip)
        {
            AudioSource current = _music[_currentMusic].Source;
            if (clip != null && current.clip == clip && current.isPlaying)
            {
                return;
            }
            _currentMusic = 1 - _currentMusic;
            GameAudioSource next = _music[_currentMusic];
            next.Source.Stop();
            next.Source.clip = clip;
            next.BaseVolume = 0f;
            if (clip != null)
            {
                next.Source.Play();
            }
        }

        private void FadeSources(float deltaTime, bool isInBattle)
        {
            float step = _musicVolume * deltaTime / _crossfadeSeconds;
            for (int i = 0; i < _music.Length; i++)
            {
                GameAudioSource music = _music[i];
                float target = i == _currentMusic && music.Source.clip != null ? _musicVolume : 0f;
                music.BaseVolume = Mathf.MoveTowards(music.BaseVolume, target, step);
                if (target == 0f && music.BaseVolume <= 0f && music.Source.isPlaying)
                {
                    music.Source.Stop();
                }
            }
            float ambienceTarget = _ambienceVolume * (isInBattle ? _battleAmbienceScale : 1f);
            _ambienceSource.BaseVolume = Mathf.MoveTowards(_ambienceSource.BaseVolume, ambienceTarget,
                _ambienceVolume * deltaTime / _crossfadeSeconds);
        }
    }
}
