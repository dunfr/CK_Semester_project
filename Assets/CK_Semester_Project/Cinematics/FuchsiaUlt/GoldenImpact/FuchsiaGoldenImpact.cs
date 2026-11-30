using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.Timeline;

namespace CK.SemesterProject.Tutorial
{
    [ExecuteAlways, DisallowMultipleComponent]
    public sealed class FuchsiaGoldenImpact : MonoBehaviour, ITimeControl
    {
        [SerializeField] private Camera _camera;
        [SerializeField] private Transform _screenFlash;
        [SerializeField] private GameObject _character;
        [SerializeField] private AnimationCurve _characterBrightness;
        [SerializeField] private AnimationCurve _shakeEnvelope;
        [SerializeField, Min(0f)] private float _shakeDistance = .12f;
        [SerializeField, Min(0f)] private float _shakeDegrees = 2.7f;

        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");
        private readonly List<CharacterMaterial> _dimmedMaterials = new();
        private float _time = -1f;

        private void OnEnable() => CinemachineCore.CameraUpdatedEvent.AddListener(AlignFlash);

        private void OnDisable()
        {
            CinemachineCore.CameraUpdatedEvent.RemoveListener(AlignFlash);
            OnControlTimeStop();
        }

        public void OnControlTimeStart() => OnControlTimeStop();

        public void OnControlTimeStop()
        {
            _time = -1f;
            RestoreCharacter();
        }

        public void SetTime(double time)
        {
            _time = (float)time;
            float brightness = _characterBrightness?.Evaluate(_time) ?? 1f;
            if (brightness >= .999f)
            {
                RestoreCharacter();
                return;
            }

            if (_dimmedMaterials.Count == 0 && _character)
            {
                foreach (Renderer renderer in _character.GetComponentsInChildren<Renderer>(true))
                {
                    if (renderer is ParticleSystemRenderer)
                        continue;
                    Material[] materials = renderer.sharedMaterials;
                    for (int index = 0; index < materials.Length; index++)
                    {
                        if (materials[index] && materials[index].HasProperty(BaseColor))
                            _dimmedMaterials.Add(new CharacterMaterial(renderer, index, materials[index]));
                    }
                }
            }

            foreach (CharacterMaterial material in _dimmedMaterials)
                material.Apply(brightness);
        }

        private void RestoreCharacter()
        {
            foreach (CharacterMaterial material in _dimmedMaterials)
                material.Restore();
            _dimmedMaterials.Clear();
        }

        private void AlignFlash(CinemachineBrain brain)
        {
            if (!_screenFlash || !_camera || brain.OutputCamera != _camera)
                return;

            float distance = Mathf.Max(.25f, _camera.nearClipPlane + .05f);
            float height = 2.08f * distance * Mathf.Tan(_camera.fieldOfView * .5f * Mathf.Deg2Rad);
            Transform view = _camera.transform;
            _screenFlash.SetPositionAndRotation(view.position + view.forward * distance, view.rotation);
            _screenFlash.localScale = new Vector3(height * _camera.aspect, height, 1f);
        }

        internal void GetShake(out Vector3 offset, out Quaternion rotation)
        {
            offset = Vector3.zero;
            rotation = Quaternion.identity;
            if (!isActiveAndEnabled || _time < 0f || _shakeEnvelope == null)
                return;

            float strength = Mathf.Max(0f, _shakeEnvelope.Evaluate(_time));
            float phase = (_time - 1f) * 2f * Mathf.PI;
            var impulse = new Vector3(Mathf.Sin(phase * 10f + 1f), .68f * Mathf.Cos(phase * 13f),
                .31f * Mathf.Cos(phase * 7f + .3f));
            offset = impulse * (_shakeDistance * strength);
            rotation = Quaternion.Euler(-impulse.y * _shakeDegrees * strength,
                impulse.x * _shakeDegrees * strength * .48f, impulse.x * _shakeDegrees * strength);
        }

        private sealed class CharacterMaterial
        {
            private readonly Renderer _renderer;
            private readonly int _index;
            private readonly MaterialPropertyBlock _previous = new();
            private readonly MaterialPropertyBlock _override = new();
            private readonly Color _originalBase;
            private readonly Color _originalEmission;
            private readonly bool _hasEmission;

            public CharacterMaterial(Renderer renderer, int index, Material material)
            {
                _renderer = renderer;
                _index = index;
                renderer.GetPropertyBlock(_previous, index);
                if (_previous.isEmpty)
                    renderer.GetPropertyBlock(_override);
                else
                    renderer.GetPropertyBlock(_override, index);
                _originalBase = _override.HasColor(BaseColor) ? _override.GetColor(BaseColor) : material.GetColor(BaseColor);
                _hasEmission = material.HasProperty(EmissionColor);
                if (_hasEmission)
                    _originalEmission = _override.HasColor(EmissionColor)
                        ? _override.GetColor(EmissionColor)
                        : material.GetColor(EmissionColor);
            }

            public void Apply(float brightness)
            {
                if (!_renderer)
                    return;
                _override.SetColor(BaseColor, Dim(_originalBase, brightness));
                if (_hasEmission)
                    _override.SetColor(EmissionColor, Dim(_originalEmission, brightness));
                _renderer.SetPropertyBlock(_override, _index);
            }

            public void Restore()
            {
                if (_renderer)
                    _renderer.SetPropertyBlock(_previous.isEmpty ? null : _previous, _index);
            }

            private static Color Dim(Color color, float brightness) =>
                new Color(color.r * brightness, color.g * brightness, color.b * brightness, color.a);
        }
    }
}
