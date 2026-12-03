using System;
using UnityEngine;

namespace CK.SemesterProject.UI
{
    /// <summary>
    /// 플레이어가 고른 마우스 감도. 옵션에는 1~100 단계로 보이고(기본 50),
    /// 카메라는 단계를 배율로 바꾼 값(50단계 = 1배)을 자기 기본 감도에 곱해서 쓴다.
    /// </summary>
    public static class GameMouseSettings
    {
        // 예전에는 배율(0.2~1.8)을 그대로 저장했다. 단계로 바꾸면서 키도 새로 잡아 옛 값과 섞이지 않게 한다.
        public const string LevelKey = "CK.Settings.Mouse.SensitivityLevel";
        public const int MinLevel = 1;
        public const int MaxLevel = 100;
        public const int DefaultLevel = 50;

        /// <summary>감도가 바뀌면 알린다(인자는 새 배율).</summary>
        public static event Action<float> SensitivityChanged;

        private static bool s_initialized;
        private static int s_level = DefaultLevel;

        /// <summary>옵션에 보이는 단계(1~100).</summary>
        public static int Level
        {
            get
            {
                Initialize();
                return s_level;
            }
        }

        /// <summary>카메라 기본 감도에 곱하는 배율. 50단계가 1배, 100단계가 2배다.</summary>
        public static float Sensitivity => Level / (float)DefaultLevel;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetState()
        {
            s_initialized = false;
            s_level = DefaultLevel;
            SensitivityChanged = null;
        }

        public static void Initialize()
        {
            if (s_initialized)
                return;

            s_initialized = true;
            s_level = Mathf.Clamp(PlayerPrefs.GetInt(LevelKey, DefaultLevel), MinLevel, MaxLevel);
        }

        /// <summary>슬라이더 값(1~100)을 받아 저장한다.</summary>
        public static void SetLevel(float value)
        {
            Initialize();
            int level = float.IsNaN(value) ? DefaultLevel : Mathf.Clamp(Mathf.RoundToInt(value), MinLevel, MaxLevel);
            if (level == s_level)
                return;

            s_level = level;
            PlayerPrefs.SetInt(LevelKey, s_level);
            SensitivityChanged?.Invoke(Sensitivity);
        }
    }
}
