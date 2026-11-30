using UnityEngine;

namespace CK.SemesterProject.Tutorial
{
    [ExecuteAlways, RequireComponent(typeof(Light))]
    public sealed class FuchsiaOrbParticleLight : MonoBehaviour
    {
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");

        [SerializeField] private Material _lightingMaterial;
        [SerializeField, Min(0f)] private float _strength;
        private Light _light;

        private void OnEnable() => Apply();
        private void LateUpdate() => Apply();
        private void OnDidApplyAnimationProperties() => Apply();

        private void Apply()
        {
            if (!_lightingMaterial) return;
            if (!_light) _light = GetComponent<Light>();
            Color tint = _lightingMaterial.GetColor(BaseColor);
            float intensity = _strength * _lightingMaterial.GetColor(EmissionColor).maxColorComponent;
            if (_light.color != tint) _light.color = tint;
            if (!Mathf.Approximately(_light.intensity, intensity)) _light.intensity = intensity;
        }
    }
}
