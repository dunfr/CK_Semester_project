#if UNITY_EDITOR
using System;
using NUnit.Framework;
using UnityEngine;

namespace CK.SemesterProject.Battle.Tests
{
    public sealed class SkillSequenceContextBodyTests
    {
        // 조우 동료 몬스터처럼 몸 캡슐이 트리거여도 캡슐 기준 몸 중심을 써야 슬래시가 바닥에 깔리지 않는다.
        // 테스트 어셈블리는 Assembly-CSharp를 참조할 수 없어 이름으로 찾는다.
        [Test]
        public void TriggerBodyCapsuleGivesBodyCenter()
        {
            Type contextType = Type.GetType("CK.SemesterProject.SkillSequence.SkillSequenceContext, Assembly-CSharp");
            Assert.That(contextType, Is.Not.Null);
            var caster = new GameObject("Caster");
            var target = new GameObject("Target");
            try
            {
                target.transform.position = new Vector3(0f, 0f, 3f);
                var visual = new GameObject("Visual");
                visual.transform.SetParent(target.transform, false);
                // 렌더러 대체 계산의 기본 중심(발밑 + 1m)과 구분되는 높이에 둔다.
                visual.transform.localPosition = new Vector3(0f, 1.5f, 0f);
                visual.AddComponent<CapsuleCollider>().isTrigger = true;
                object context = Activator.CreateInstance(contextType, caster.transform, new[] { target.transform }, null, 0);
                var center = (Vector3)contextType.GetMethod("GetTargetCenter").Invoke(context, new object[] { target.transform });
                Assert.That(center.y, Is.EqualTo(1.5f).Within(0.01f));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(caster);
                UnityEngine.Object.DestroyImmediate(target);
            }
        }
    }
}
#endif
