using UnityEngine;
using UnityEngine.Rendering;

namespace CK.SemesterProject.Tutorial
{
    /// <summary>
    /// 전투 중에만 켜지는 거리 안개. 전투 장소 뒤쪽 배경이 안개 색으로 묻히게 한다.
    /// 전투가 끝나면 씬의 원래 안개 설정으로 되돌린다.
    /// 색·거리는 인스펙터에서 바꾸면 플레이 중에도 바로 반영되고, 코드에서는 FogColor로 바꾼다.
    /// 항상 켜져 있는 오브젝트(Tutorial Battle)에 붙인다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BattleFog : MonoBehaviour
    {
        /// <summary>전투 중 안개 방식. EffectShaderWarmup도 이 방식으로 셰이더를 미리 컴파일한다.</summary>
        public const FogMode BattleFogMode = FogMode.Linear;

        [SerializeField] private TutorialBattleController _battle;
        [SerializeField, Tooltip("안개 색. 플레이 중에 바꿔도 바로 반영된다.")]
        private Color _fogColor = new Color(0.07f, 0.10f, 0.22f, 1f);
        [SerializeField, Min(0f), Tooltip("카메라에서 이 거리(m)까지는 안개가 없다.")]
        private float _startDistance = 6f;
        [SerializeField, Min(0.01f), Tooltip("카메라에서 이 거리(m)부터는 안개 색으로 완전히 덮인다.")]
        private float _endDistance = 38f;
        [SerializeField, Tooltip("벽이 없어 하늘이 보이는 곳도 안개 색으로 채운다(전투 카메라 배경색).")]
        private bool _fillsSkyWithFog = true;
        [SerializeField, Range(0f, 1f), Tooltip("전투 중 APV Sampling Noise 값. 전투가 끝나면 씬 Volume의 원래 값으로 돌아간다.")]
        private float _battleSamplingNoise = 0f;

        private bool _isApplied;
        private bool _savedFog;
        private Color _savedFogColor;
        private FogMode _savedFogMode;
        private float _savedFogStart;
        private float _savedFogEnd;
        private Camera _camera;
        private CameraClearFlags _savedClearFlags;
        private Color _savedBackground;
        private Volume _noiseVolume;
        private VolumeProfile _noiseProfile;
        private ProbeVolumesOptions _noiseOptions;

        /// <summary>안개 색. 전투 중에 바꾸면 다음 프레임에 반영된다.</summary>
        public Color FogColor
        {
            get => _fogColor;
            set => _fogColor = value;
        }

        // 전투 시작·종료 처리(카메라 전환)가 끝난 뒤에 맞추기 위해 LateUpdate에서 본다.
        private void LateUpdate()
        {
            bool isInBattle = _battle != null && _battle.isActiveAndEnabled && _battle.IsInBattle;
            if (isInBattle && !_isApplied)
            {
                Save();
            }
            else if (!isInBattle && _isApplied)
            {
                Restore();
            }
            if (_isApplied)
            {
                Apply();
            }
        }

        private void OnDisable()
        {
            if (_isApplied)
            {
                Restore();
            }
        }

        private void OnDestroy()
        {
            if (_noiseVolume != null)
            {
                Destroy(_noiseVolume.gameObject);
            }
            if (_noiseProfile != null)
            {
                Destroy(_noiseProfile);
            }
        }

        // 씬 Volume 프로필 에셋은 건드리지 않고, 전투 중에만 켜지는 우선순위 높은 전역 Volume으로 덮어쓴다.
        // 끄면 씬 Volume의 원래 Sampling Noise 값이 그대로 다시 쓰인다.
        private void SetBattleSamplingNoise(bool isOn)
        {
            if (!isOn)
            {
                if (_noiseVolume != null)
                {
                    _noiseVolume.enabled = false;
                }
                return;
            }
            if (_noiseVolume == null)
            {
                var go = new GameObject("Battle Sampling Noise (runtime)");
                go.hideFlags = HideFlags.DontSave;
                go.transform.SetParent(transform, false);
                _noiseProfile = ScriptableObject.CreateInstance<VolumeProfile>();
                _noiseProfile.hideFlags = HideFlags.DontSave;
                _noiseOptions = _noiseProfile.Add<ProbeVolumesOptions>();
                _noiseVolume = go.AddComponent<Volume>();
                _noiseVolume.isGlobal = true;
                _noiseVolume.priority = 1000f;
                _noiseVolume.weight = 1f;
                _noiseVolume.sharedProfile = _noiseProfile;
            }
            _noiseOptions.samplingNoise.Override(_battleSamplingNoise);
            _noiseVolume.enabled = true;
        }

        private void Save()
        {
            _isApplied = true;
            _savedFog = RenderSettings.fog;
            _savedFogColor = RenderSettings.fogColor;
            _savedFogMode = RenderSettings.fogMode;
            _savedFogStart = RenderSettings.fogStartDistance;
            _savedFogEnd = RenderSettings.fogEndDistance;
            _camera = _fillsSkyWithFog ? _battle.BattleCamera : null;
            if (_camera != null)
            {
                _savedClearFlags = _camera.clearFlags;
                _savedBackground = _camera.backgroundColor;
            }
            SetBattleSamplingNoise(true);
        }

        // 매 프레임 다시 넣어서, 플레이 중에 바꾼 색·거리가 바로 보이게 한다.
        private void Apply()
        {
            RenderSettings.fog = true;
            RenderSettings.fogMode = BattleFogMode;
            RenderSettings.fogColor = _fogColor;
            RenderSettings.fogStartDistance = _startDistance;
            RenderSettings.fogEndDistance = Mathf.Max(_endDistance, _startDistance + 0.01f);
            if (_camera != null)
            {
                _camera.clearFlags = CameraClearFlags.SolidColor;
                _camera.backgroundColor = _fogColor;
            }
        }

        private void Restore()
        {
            _isApplied = false;
            RenderSettings.fog = _savedFog;
            RenderSettings.fogColor = _savedFogColor;
            RenderSettings.fogMode = _savedFogMode;
            RenderSettings.fogStartDistance = _savedFogStart;
            RenderSettings.fogEndDistance = _savedFogEnd;
            if (_camera != null)
            {
                _camera.clearFlags = _savedClearFlags;
                _camera.backgroundColor = _savedBackground;
            }
            _camera = null;
            SetBattleSamplingNoise(false);
        }
    }
}
