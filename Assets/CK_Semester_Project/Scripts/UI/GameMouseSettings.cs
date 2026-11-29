using System;
using UnityEngine;

namespace CK.SemesterProject.UI
{
    /// <summary>플레이어가 고른 마우스 감도 배율. 카메라마다 정해 둔 기본 감도에 곱해서 쓴다.</summary>
    public static class GameMouseSettings
    {
        public const string SensitivityKey = "CK.Settings.Mouse.Sensitivity";
        public const float MinSensitivity = 0.2f;
        public const float MaxSensitivity = 1.8f;
        // 슬라이더 한가운데가 기본값(1배)이 되도록 최소·최대를 잡았다.
        public const float DefaultSensitivity = 1f;

        /// <summary>감도가 바뀌면 알린다(인자는 새 배율).</summary>
        public static event Action<float> SensitivityChanged;

        private static bool s_initialized;
        private static float s_sensitivity = DefaultSensitivity;

        public static float Sensitivity
        {
            get
            {
                Initialize();
                return s_sensitivity;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetState()
        {
            s_initialized = false;
            s_sensitivity = DefaultSensitivity;
            SensitivityChanged = null;
        }

        public static void Initialize()
        {
            if (s_initialized)
                return;

            s_initialized = true;
            s_sensitivity = Clamp(PlayerPrefs.GetFloat(SensitivityKey, DefaultSensitivity));
        }

        public static void SetSensitivity(float value)
        {
            Initialize();
            value = Clamp(value);
            if (Mathf.Approximately(value, s_sensitivity))
                return;

            s_sensitivity = value;
            PlayerPrefs.SetFloat(SensitivityKey, s_sensitivity);
            SensitivityChanged?.Invoke(s_sensitivity);
        }

        private static float Clamp(float value) =>
            float.IsNaN(value) ? DefaultSensitivity : Mathf.Clamp(value, MinSensitivity, MaxSensitivity);
    }
}
