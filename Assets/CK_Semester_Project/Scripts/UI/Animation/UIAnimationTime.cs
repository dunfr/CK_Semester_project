using UnityEngine;

namespace CK.SemesterProject.UIAnimation
{
    /// <summary>
    /// UI 애니메이션이 쓰는 시간. UI는 게임 시간(Time.timeScale)을 따르지 않고 실제 시간으로 움직이는데,
    /// 전투 배속(X2, X4)을 걸었을 때는 UI도 같은 배율로 빨라져야 하므로 여기서 배율을 한 번 더 곱한다.
    /// 배율은 전투 배속 버튼(BattleWaveControls)이 정하고, 평소에는 1이다.
    /// </summary>
    public static class UIAnimationTime
    {
        private static float s_scale = 1f;
        private static float s_now;
        private static float s_lastRealTime = -1f;
        private static bool s_isFrozen;

        /// <summary>UI 애니메이션 배율. 1이 평소 속도.</summary>
        public static float Scale
        {
            get => s_scale;
            set
            {
                // 배율을 바꾸기 전에 지금까지 흐른 시간을 이전 배율로 먼저 반영한다.
                Advance();
                s_scale = Mathf.Max(0f, value);
            }
        }

        /// <summary>
        /// true인 동안 아래 시계(DeltaTime, Now)가 멈춘다. 전투 일시정지 버튼이 켠다.
        /// 조준 표시·타겟 강조·HP 잔상처럼 전투 화면에 붙은 연출을 멈추는 데 쓰고,
        /// 버튼 호버 같은 UI 애니메이션(Scale)은 멈추지 않는다(일시정지를 풀 버튼은 계속 반응해야 한다).
        /// </summary>
        public static bool IsFrozen
        {
            get => s_isFrozen;
            set
            {
                Advance();
                s_isFrozen = value;
            }
        }

        /// <summary>배율이 곱해진 이번 프레임 시간. Time.unscaledDeltaTime 대신 쓴다.</summary>
        public static float DeltaTime => s_isFrozen ? 0f : Time.unscaledDeltaTime * s_scale;

        /// <summary>배율이 곱해져 흐르는 시계. Time.unscaledTime 대신 쓴다(같은 시계끼리만 비교한다).</summary>
        public static float Now
        {
            get
            {
                Advance();
                return s_now;
            }
        }

        private static void Advance()
        {
            float realTime = Time.unscaledTime;
            if (s_lastRealTime < 0f)
            {
                s_now = realTime;
            }
            else
            {
                s_now += s_isFrozen ? 0f : (realTime - s_lastRealTime) * s_scale;
            }
            s_lastRealTime = realTime;
        }

        // 도메인 리로드를 끈 채 플레이를 다시 시작해도 이전 배율이 남지 않게 한다.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnLoad()
        {
            s_scale = 1f;
            s_isFrozen = false;
            s_now = 0f;
            s_lastRealTime = -1f;
        }
    }
}
