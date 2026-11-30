using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace CK.SemesterProject.Tutorial
{
    [DisallowMultipleComponent]
    public sealed class FuchsiaOrbFlightMotion : MonoBehaviour, ITimeControl, IPropertyPreview
    {
        [SerializeField] private AnimationClip _motion;
        [SerializeField, Min(.05f), Tooltip("구체 이동 애니메이션의 재생 배율입니다.")]
        private float _flightSpeed = 2f;

        public void OnControlTimeStart() { }

        public void OnControlTimeStop() { }

        public void SetTime(double time)
        {
            if (_motion == null)
                return;

            float sourceTime = (float)System.Math.Clamp(time * _flightSpeed, 0d, _motion.length);
            _motion.SampleAnimation(gameObject, sourceTime);
        }

        public void GatherProperties(PlayableDirector director, IPropertyCollector driver)
        {
            if (_motion != null)
                driver.AddFromClip(gameObject, _motion);
        }
    }
}
