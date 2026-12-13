using System;
using System.Linq;
using CK.SemesterProject.LevelDesign;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace CK.SemesterProject.Tutorial
{
    [RequireComponent(typeof(PlayableDirector))]
    public sealed class SonaAttackVfx : MonoBehaviour
    {
        [Serializable]
        public struct SocketBinding
        {
            public Transform Effect;
            public string Path;
        }

        [SerializeField] private Transform _worldEffects;
        [SerializeField] private Transform _targetEffects;
        [SerializeField] private SocketBinding[] _socketBindings = Array.Empty<SocketBinding>();
        [SerializeField] private Vector3 _previewDirection;

        private PlayableDirector _director;
        private MonsterAnimationDriver _driver;
        private Transform _caster;
        private Transform _target;
        private int _initialAttackCount;
        private double _end;
        private bool _started;

        public bool IsPlaying => _started && _director != null && _director.playableGraph.IsValid();
        /// <summary>이 이펙트가 시간을 읽어 오는 소나 애니메이션 구동기. 에디터의 '전투에서 조정'이 쓴다.</summary>
        public MonsterAnimationDriver Driver => _driver;
        /// <summary>마지막 이펙트 구간이 끝나는 시간(초). 공격 모션이 이 시간에 닿으면 이펙트를 끈다.</summary>
        public double EndTime => _end;

        public bool Bind(MonsterAnimationDriver driver, Transform caster, Transform target)
        {
            _director = GetComponent<PlayableDirector>();
            if (driver == null || target == null || !(_director.playableAsset is TimelineAsset timeline))
                return false;

            var sockets = new Transform[_socketBindings.Length];
            for (int i = 0; i < sockets.Length; i++)
            {
                string path = _socketBindings[i].Path;
                sockets[i] = string.IsNullOrEmpty(path) ? driver.transform : driver.transform.Find(path);
                if (sockets[i] == null)
                {
                    Debug.LogWarning($"Sona attack VFX socket '{path}' could not be found.", driver);
                    return false;
                }
            }
            for (int i = 0; i < sockets.Length; i++)
                _socketBindings[i].Effect.SetParent(sockets[i], false);

            _driver = driver;
            _caster = caster;
            _target = target;
            _initialAttackCount = driver.AttackCount;
            _end = timeline.GetOutputTracks().OfType<ControlTrack>()
                .SelectMany(track => track.GetClips()).Select(clip => clip.end).DefaultIfEmpty().Max();
            return true;
        }

        public void Sample()
        {
            if (!_driver || !_driver.isActiveAndEnabled || !_target)
            {
                Stop();
                return;
            }
            if (_driver.AttackCount == _initialAttackCount)
                return;
            if (!_driver.TryGetAttackTime(out float seconds, out _) || seconds >= _end)
            {
                if (_started)
                    Stop();
                return;
            }

            if (!_started)
            {
                Vector3 origin = _caster.position
                    + Vector3.ProjectOnPlane(_driver.transform.position - _caster.position, Vector3.up);
                Vector3 direction = Vector3.ProjectOnPlane(_target.position - origin, Vector3.up);
                if (direction.sqrMagnitude == 0f)
                    direction = _caster.forward;
                Quaternion heading = Quaternion.LookRotation(direction, Vector3.up)
                    * Quaternion.Inverse(Quaternion.LookRotation(_previewDirection, Vector3.up));
                _worldEffects.SetPositionAndRotation(origin, heading);
                _targetEffects.SetPositionAndRotation(_target.position, heading);
                _director.time = 0;
                _director.Play();
                _started = true;
            }

            if (!IsPlaying)
                return;
            _targetEffects.position = _target.position;
            _director.time = seconds;
            _director.Evaluate();
        }

        public void Stop()
        {
            if (_director)
                _director.Stop();
            foreach (SocketBinding binding in _socketBindings)
            {
                if (binding.Effect)
                    binding.Effect.gameObject.SetActive(false);
            }
            if (_worldEffects)
                _worldEffects.gameObject.SetActive(false);
            if (_targetEffects)
                _targetEffects.gameObject.SetActive(false);
        }

        private void OnDestroy()
        {
            // Socket effects live outside the director prefab after binding.
            foreach (SocketBinding binding in _socketBindings)
            {
                if (binding.Effect && !binding.Effect.IsChildOf(transform))
                    Destroy(binding.Effect.gameObject);
            }
        }
    }
}
