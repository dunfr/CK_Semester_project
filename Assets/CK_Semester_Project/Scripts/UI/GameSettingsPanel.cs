using System.Collections.Generic;
using CK.SemesterProject.Audio;
using CK.SemesterProject.Rendering;
using TMPro;
using UnityEngine;

namespace CK.SemesterProject.UI
{
    [DisallowMultipleComponent]
    public sealed class GameSettingsPanel : MonoBehaviour
    {
        [SerializeField] private UnityEngine.UI.Slider _masterVolume;
        [SerializeField] private UnityEngine.UI.Slider _bgmVolume;
        [SerializeField] private UnityEngine.UI.Slider _sfxVolume;
        [SerializeField] private TMP_Dropdown _resolution;
        [Header("안티앨리어싱 (라디오 버튼, 셋 다 비워 두면 쓰지 않는다)")]
        [SerializeField] private UnityEngine.UI.Toggle _antiAliasingFsr2;
        [Tooltip("FSR 2보다 품질이 높은 방식(슈퍼샘플링). FSR 2 버튼의 오른쪽에 둔다.")]
        [UnityEngine.Serialization.FormerlySerializedAs("_antiAliasingSmaa")]
        [SerializeField] private UnityEngine.UI.Toggle _antiAliasingSuperSampling;
        [SerializeField] private UnityEngine.UI.Toggle _antiAliasingOff;
        [SerializeField] private Color _antiAliasingSelectedText = Color.black;
        [SerializeField] private Color _antiAliasingNormalText = new Color(1f, 1f, 1f, 0.8f);
        [SerializeField] private Color _antiAliasingDisabledText = new Color(1f, 1f, 1f, 0.3f);

        [Tooltip("비워 두면 이 패널에서는 마우스 감도 항목을 쓰지 않는다.")]
        [SerializeField] private UnityEngine.UI.Slider _mouseSensitivity;
        [Tooltip("마우스 감도 단계(1~100)를 숫자로 보여 줄 글자. 비워 두면 숫자는 보여 주지 않는다.")]
        [SerializeField] private TMP_Text _mouseSensitivityValue;

        private bool HasAntiAliasing => _antiAliasingSuperSampling != null && _antiAliasingFsr2 != null && _antiAliasingOff != null;

        private void OnEnable()
        {
            if (_masterVolume == null || _bgmVolume == null || _sfxVolume == null || _resolution == null)
            {
                Debug.LogError("GameSettingsPanel needs its three volume sliders and resolution dropdown.", this);
                return;
            }

            GameAudioSettings.Initialize();
            GameResolutionSettings.Initialize();
            _masterVolume.SetValueWithoutNotify(GameAudioSettings.MasterVolume);
            _bgmVolume.SetValueWithoutNotify(GameAudioSettings.BgmVolume);
            _sfxVolume.SetValueWithoutNotify(GameAudioSettings.SfxVolume);

            var options = new List<string>();
            foreach (Vector2Int size in GameResolutionSettings.Options)
                options.Add($"{size.x} x {size.y}");
            _resolution.ClearOptions();
            _resolution.AddOptions(options);
            _resolution.SetValueWithoutNotify(GameResolutionSettings.SelectedIndex);
            _resolution.RefreshShownValue();

            _masterVolume.onValueChanged.AddListener(GameAudioSettings.SetMasterVolume);
            _bgmVolume.onValueChanged.AddListener(GameAudioSettings.SetBgmVolume);
            _sfxVolume.onValueChanged.AddListener(GameAudioSettings.SetSfxVolume);
            _resolution.onValueChanged.AddListener(GameResolutionSettings.SetResolutionIndex);

            if (HasAntiAliasing)
            {
                RefreshAntiAliasing();
                _antiAliasingFsr2.onValueChanged.AddListener(OnFsr2Toggled);
                _antiAliasingSuperSampling.onValueChanged.AddListener(OnSuperSamplingToggled);
                _antiAliasingOff.onValueChanged.AddListener(OnOffToggled);
            }

            if (_mouseSensitivity != null)
            {
                // 1~100 단계를 정수로만 고른다. 기본은 50이다.
                _mouseSensitivity.wholeNumbers = true;
                _mouseSensitivity.minValue = GameMouseSettings.MinLevel;
                _mouseSensitivity.maxValue = GameMouseSettings.MaxLevel;
                _mouseSensitivity.SetValueWithoutNotify(GameMouseSettings.Level);
                _mouseSensitivity.onValueChanged.AddListener(OnMouseSensitivityChanged);
                RefreshMouseSensitivityValue();
            }
        }

        private void OnMouseSensitivityChanged(float value)
        {
            GameMouseSettings.SetLevel(value);
            RefreshMouseSensitivityValue();
        }

        private void RefreshMouseSensitivityValue()
        {
            if (_mouseSensitivityValue != null)
                _mouseSensitivityValue.text = GameMouseSettings.Level.ToString();
        }

        // 지금 적용 중인 방식에 맞춰 세 버튼의 선택 상태와 글자색을 맞춘다.
        private void RefreshAntiAliasing()
        {
            // FSR 2를 못 쓰는 기기에서도 FSR 2 항목은 고를 수 있다(URP TAA가 대신 돈다).
            AntiAliasingMode mode = AntiAliasingSettings.AppliedMode;
            _antiAliasingFsr2.SetIsOnWithoutNotify(mode == AntiAliasingMode.Fsr2);
            _antiAliasingSuperSampling.SetIsOnWithoutNotify(mode == AntiAliasingMode.SuperSampling);
            _antiAliasingOff.SetIsOnWithoutNotify(mode == AntiAliasingMode.Off);
            RefreshAntiAliasingText(_antiAliasingFsr2);
            RefreshAntiAliasingText(_antiAliasingSuperSampling);
            RefreshAntiAliasingText(_antiAliasingOff);
        }

        private void RefreshAntiAliasingText(UnityEngine.UI.Toggle toggle)
        {
            TMP_Text label = toggle.GetComponentInChildren<TMP_Text>(true);
            if (label == null) return;
            label.color = !toggle.interactable ? _antiAliasingDisabledText
                : toggle.isOn ? _antiAliasingSelectedText
                : _antiAliasingNormalText;
        }

        private void OnFsr2Toggled(bool isOn) => OnAntiAliasingToggled(AntiAliasingMode.Fsr2, isOn);
        private void OnSuperSamplingToggled(bool isOn) => OnAntiAliasingToggled(AntiAliasingMode.SuperSampling, isOn);
        private void OnOffToggled(bool isOn) => OnAntiAliasingToggled(AntiAliasingMode.Off, isOn);

        private void OnAntiAliasingToggled(AntiAliasingMode mode, bool isOn)
        {
            // 라디오 버튼이라 켜진 쪽만 처리한다. 꺼지는 쪽 알림에서 화면을 다시 맞추면
            // 새로 누른 버튼이 켜지기 전에 예전 선택으로 되돌아가 버린다.
            if (!isOn) return;
            AntiAliasingSettings.SetMode(mode, true);
            RefreshAntiAliasing();
        }

        private void OnDisable()
        {
            if (_masterVolume != null) _masterVolume.onValueChanged.RemoveListener(GameAudioSettings.SetMasterVolume);
            if (_bgmVolume != null) _bgmVolume.onValueChanged.RemoveListener(GameAudioSettings.SetBgmVolume);
            if (_sfxVolume != null) _sfxVolume.onValueChanged.RemoveListener(GameAudioSettings.SetSfxVolume);
            if (_resolution != null) _resolution.onValueChanged.RemoveListener(GameResolutionSettings.SetResolutionIndex);
            if (_antiAliasingFsr2 != null) _antiAliasingFsr2.onValueChanged.RemoveListener(OnFsr2Toggled);
            if (_antiAliasingSuperSampling != null) _antiAliasingSuperSampling.onValueChanged.RemoveListener(OnSuperSamplingToggled);
            if (_antiAliasingOff != null) _antiAliasingOff.onValueChanged.RemoveListener(OnOffToggled);
            if (_mouseSensitivity != null) _mouseSensitivity.onValueChanged.RemoveListener(OnMouseSensitivityChanged);
            if (Application.isPlaying) PlayerPrefs.Save();
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused) PlayerPrefs.Save();
        }

        private void OnApplicationQuit() => PlayerPrefs.Save();
    }
}
