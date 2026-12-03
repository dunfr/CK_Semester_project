using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace CK.SemesterProject.Tutorial
{
    [DisallowMultipleComponent]
    public sealed class SlashVanishVisibility : MonoBehaviour, ITimeControl, IPropertyPreview
    {
        private enum ControlMode
        {
            AlignEffectAndHideActor,
            AlignEffect,
            HideActor
        }

        [SerializeField] private ControlMode _mode;

        private readonly SlashActorVisibility _visibility = new();
        private Transform _actor;
        private Transform _view;
        private bool _controlling;

        public void Bind(Transform actor, Camera camera)
        {
            OnControlTimeStop();
            _actor = actor;
            _view = camera ? camera.transform : null;
        }

        public void OnControlTimeStart() { }

        public void SetTime(double time)
        {
            if (_controlling || !_actor)
                return;

            _controlling = true;
            if (_mode != ControlMode.HideActor)
                AlignEffect();
            if (_mode != ControlMode.AlignEffect)
                _visibility.Hide(_actor);
        }

        private void AlignEffect()
        {
            var facing = _view ? _view.right : _actor.forward;
            facing.y = 0f;
            if (facing.sqrMagnitude < .001f)
                facing = Vector3.right;
            facing.Normalize();
            transform.SetPositionAndRotation(_actor.position + facing * .32f,
                Quaternion.LookRotation(Vector3.Cross(facing, Vector3.up)));
        }

        public void OnControlTimeStop()
        {
            _visibility.Restore();
            _controlling = false;
        }

        private void OnDisable() => OnControlTimeStop();

        public void GatherProperties(PlayableDirector director, IPropertyCollector collector) { }
    }

    internal sealed class SlashActorVisibility
    {
        private readonly List<Renderer> _hiddenRenderers = new();
        private readonly List<(Animator Animator, AnimatorCullingMode Mode)> _animatorModes = new();
        private bool _hidden;

        public void Hide(Transform actor)
        {
            if (_hidden)
                return;

            _hidden = true;
            foreach (var animator in actor.GetComponentsInChildren<Animator>(true))
            {
                if (animator.cullingMode == AnimatorCullingMode.AlwaysAnimate)
                    continue;
                _animatorModes.Add((animator, animator.cullingMode));
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            }
            foreach (var renderer in actor.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer.forceRenderingOff)
                    continue;
                _hiddenRenderers.Add(renderer);
                renderer.forceRenderingOff = true;
            }
        }

        public void Restore()
        {
            if (!_hidden)
                return;

            foreach (var renderer in _hiddenRenderers)
                if (renderer)
                    renderer.forceRenderingOff = false;
            _hiddenRenderers.Clear();
            foreach (var (animator, mode) in _animatorModes)
                if (animator)
                    animator.cullingMode = mode;
            _animatorModes.Clear();
            _hidden = false;
        }
    }
}
