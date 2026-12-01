using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace CK.SemesterProject.Tutorial
{
    /// <summary>
    /// 스킬 버튼에 마우스가 올라온 순간을 HUD에 알린다. HUD는 키보드로 고른 것과 같게 처리해 설명 패널을 띄운다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BattleSkillHoverRelay : MonoBehaviour, IPointerEnterHandler
    {
        private Action _hovered;

        public static void Attach(GameObject target, Action hovered)
        {
            if (target == null)
            {
                return;
            }
            BattleSkillHoverRelay relay = target.GetComponent<BattleSkillHoverRelay>();
            if (relay == null)
            {
                relay = target.AddComponent<BattleSkillHoverRelay>();
            }
            relay._hovered = hovered;
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            _hovered?.Invoke();
        }
    }
}
