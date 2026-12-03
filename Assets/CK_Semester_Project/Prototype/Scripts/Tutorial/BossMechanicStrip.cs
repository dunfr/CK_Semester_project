using CK.SemesterProject.Battle;
using UnityEngine;
using UnityEngine.UI;

namespace CK.SemesterProject.Tutorial
{
    /// <summary>
    /// 보스 체력바에 속성이 바뀌는 HP 지점을 눈금으로 그린다. 플레이 중에만 만들어 붙이므로 프리팹과 씬 구조는 그대로다.
    /// 남은 눈금은 그 지점에서 바뀔 속성 색, 이미 지난 눈금은 흐리게 보인다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BossMechanicStrip : MonoBehaviour
    {
        private static readonly Color PassedTick = new Color(1f, 1f, 1f, 0.25f);

        private RectTransform _tickParent;
        private Image[] _ticks;

        /// <summary>보스 체력바 채움 이미지에 눈금을 붙인다(이미 있으면 그대로 쓴다).</summary>
        public static BossMechanicStrip Attach(Image hpFill)
        {
            if (hpFill == null)
            {
                return null;
            }
            BossMechanicStrip strip = hpFill.GetComponent<BossMechanicStrip>();
            if (strip == null)
            {
                strip = hpFill.gameObject.AddComponent<BossMechanicStrip>();
                strip._tickParent = hpFill.rectTransform;
            }
            return strip;
        }

        public void Apply(CombatantState boss, BattleExperimentRules rules)
        {
            if (boss == null)
            {
                return;
            }
            int count = rules == null ? 0 : rules.BossPhaseHpRatios.Count;
            if (_ticks == null || _ticks.Length != count)
            {
                CreateTicks(rules, count);
            }
            for (int index = 0; index < count; index++)
            {
                bool isPassed = (double)boss.Hp <= boss.Data.MaxHp * rules.BossPhaseHpRatios[index];
                _ticks[index].color = isPassed ? PassedTick
                    : TutorialBattleTargetHighlight.GetElementHighlightColor(rules.BossPhaseElements[index + 1]);
            }
        }

        private void CreateTicks(BattleExperimentRules rules, int count)
        {
            if (_ticks != null)
            {
                foreach (Image old in _ticks)
                {
                    Destroy(old.gameObject);
                }
            }
            _ticks = new Image[count];
            for (int index = 0; index < count; index++)
            {
                float ratio = (float)rules.BossPhaseHpRatios[index];
                var go = new GameObject("Phase Tick " + index, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                go.layer = _tickParent.gameObject.layer;
                RectTransform rect = (RectTransform)go.transform;
                rect.SetParent(_tickParent, false);
                rect.anchorMin = new Vector2(ratio, 0f);
                rect.anchorMax = new Vector2(ratio, 1f);
                rect.pivot = new Vector2(0.5f, 0.5f);
                rect.anchoredPosition = Vector2.zero;
                rect.sizeDelta = new Vector2(2f, 4f);
                _ticks[index] = go.GetComponent<Image>();
                _ticks[index].raycastTarget = false;
            }
        }
    }
}
