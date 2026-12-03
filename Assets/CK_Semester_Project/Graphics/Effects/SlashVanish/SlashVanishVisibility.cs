using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace CK.SemesterProject.Tutorial
{
    [DisallowMultipleComponent]
    public sealed class SlashVanishVisibility : MonoBehaviour, ITimeControl, IPropertyPreview
    {
        private Renderer[] _renderers;
        private readonly List<Renderer> _hiddenByClip = new();
        private readonly List<(Animator Animator, AnimatorCullingMode Mode)> _activeAnimators = new();
        private Animator[] _animators;
        private Transform _actor;
        private Transform _view;
        private bool _controlling;

        public void Bind(Transform actor, Camera camera)
        {
            OnControlTimeStop();
            _actor = actor;
            _view = camera ? camera.transform : null;
            _renderers = actor ? actor.GetComponentsInChildren<Renderer>(true) : null;
            _animators = actor ? actor.GetComponentsInChildren<Animator>(true) : null;
        }

        public void OnControlTimeStart() { }

        public void SetTime(double time)
        {
            if (_controlling || !_actor)
                return;

            _controlling = true;
            var facing = _view ? _view.right : _actor.forward;
            facing.y = 0f;
            if (facing.sqrMagnitude < .001f)
                facing = Vector3.right;
            facing.Normalize();
            transform.SetPositionAndRotation(_actor.position + facing * .32f,
                Quaternion.LookRotation(Vector3.Cross(facing, Vector3.up)));
            foreach (var animator in _animators)
            {
                if (!animator || animator.cullingMode == AnimatorCullingMode.AlwaysAnimate)
                    continue;
                _activeAnimators.Add((animator, animator.cullingMode));
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            }
            foreach (var renderer in _renderers)
            {
                if (renderer && !renderer.forceRenderingOff)
                {
                    renderer.forceRenderingOff = true;
                    _hiddenByClip.Add(renderer);
                }
            }
        }

        public void OnControlTimeStop()
        {
            foreach (var renderer in _hiddenByClip)
                if (renderer)
                    renderer.forceRenderingOff = false;
            _hiddenByClip.Clear();
            foreach (var (animator, mode) in _activeAnimators)
                if (animator)
                    animator.cullingMode = mode;
            _activeAnimators.Clear();
            _controlling = false;
        }

        private void OnDisable() => OnControlTimeStop();

        public void GatherProperties(PlayableDirector director, IPropertyCollector collector) { }
    }
}
