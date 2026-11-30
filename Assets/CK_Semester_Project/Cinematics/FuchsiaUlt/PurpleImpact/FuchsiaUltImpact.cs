using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;
using UnityEngine.Timeline;

namespace CK.SemesterProject.Tutorial
{
    [ExecuteAlways, DisallowMultipleComponent]
    public sealed class FuchsiaUltImpact : MonoBehaviour, ITimeControl, IPropertyPreview
    {
        [SerializeField] private Camera _camera;
        [SerializeField] private Volume _volume;
        [SerializeField] private Light _impactLight;
        [SerializeField] private Material _impactFrame;
        [SerializeField] private AnimationCurve _grade = AnimationCurve.EaseInOut(0f, 1f, 1.3f, 0f);
        [SerializeField] private AnimationCurve _shake = AnimationCurve.EaseInOut(0f, 1f, .48f, 0f);
        [SerializeField] private AnimationCurve _flash = AnimationCurve.Linear(0f, 1f, .13f, 0f);
        [SerializeField, Min(0f)] private float _peakLight = 7f;
        [SerializeField, Min(0f)] private float _shakeDistance = .075f;
        [SerializeField, Min(0f)] private float _shakeDegrees = 2.1f;

        private ImpactFramePass _pass;
        private float _time = -1f;

        private void OnEnable()
        {
            _pass ??= new ImpactFramePass();
            RenderPipelineManager.beginCameraRendering += RenderImpactFrame;
        }

        private void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= RenderImpactFrame;
            OnControlTimeStop();
        }

        public void OnControlTimeStart() => OnControlTimeStop();

        public void OnControlTimeStop()
        {
            _time = -1f;
            if (_volume) _volume.weight = 0f;
            if (_impactLight) _impactLight.intensity = 0f;
        }

        public void SetTime(double time)
        {
            _time = (float)time;
            if (_volume) _volume.weight = Mathf.Clamp01(_grade.Evaluate(_time));
            if (_impactLight) _impactLight.intensity = _peakLight * Mathf.Exp(-8f * _time);
        }

        public void GatherProperties(PlayableDirector director, IPropertyCollector driver)
        {
            if (_volume) driver.AddFromName<Volume>(_volume.gameObject, "weight");
            if (_impactLight) driver.AddFromName<Light>(_impactLight.gameObject, "m_Intensity");
        }

        internal void GetShake(out Vector3 position, out Quaternion rotation)
        {
            position = Vector3.zero;
            rotation = Quaternion.identity;
            if (!isActiveAndEnabled || _time < 0f)
                return;

            float strength = Mathf.Max(0f, _shake.Evaluate(_time));
            float phase = _time * Mathf.PI * 2f;
            var offset = new Vector3(
                Mathf.Sin(phase * 13f + .7f),
                Mathf.Cos(phase * 17f) * .68f,
                -Mathf.Cos(phase * 8f) * .46f);
            position = offset * (_shakeDistance * strength);
            rotation = Quaternion.Euler(new Vector3(-offset.y, offset.x * .65f, -offset.x) * (_shakeDegrees * strength));
        }

        private void RenderImpactFrame(ScriptableRenderContext context, Camera camera)
        {
            if (camera != _camera || _time < 0f || !_impactFrame ||
                !camera.TryGetComponent(out UniversalAdditionalCameraData data))
                return;

            float flash = Mathf.Clamp01(_flash.Evaluate(_time));
            if (flash <= 0f)
                return;

            _pass.Setup(_impactFrame, flash);
            data.scriptableRenderer.EnqueuePass(_pass);
        }

        private sealed class ImpactFramePass : ScriptableRenderPass
        {
            private static readonly int FlashAmount = Shader.PropertyToID("_FlashAmount");
            private readonly MaterialPropertyBlock _properties = new();
            private Material _material;

            public ImpactFramePass()
            {
                renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;
                requiresIntermediateTexture = true;
            }

            public void Setup(Material material, float flash)
            {
                _material = material;
                _properties.SetFloat(FlashAmount, flash);
            }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
            {
                var resources = frame.Get<UniversalResourceData>();
                if (resources.isActiveTargetBackBuffer)
                    return;

                TextureHandle source = resources.activeColorTexture;
                var descriptor = graph.GetTextureDesc(source);
                descriptor.name = "Fuchsia Impact Frame";
                descriptor.clearBuffer = false;
                TextureHandle destination = graph.CreateTexture(descriptor);
                var parameters = new RenderGraphUtils.BlitMaterialParameters(source, destination, _material, 0)
                {
                    propertyBlock = _properties
                };
                graph.AddBlitPass(parameters, "Fuchsia Impact Frame");
                resources.cameraColor = destination;
            }
        }
    }
}
