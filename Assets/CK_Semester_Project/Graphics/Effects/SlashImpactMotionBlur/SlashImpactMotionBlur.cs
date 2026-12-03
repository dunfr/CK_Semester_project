using Unity.Cinemachine;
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
    public sealed class SlashImpactMotionBlur : MonoBehaviour, ITimeControl, IPropertyPreview
    {
        [SerializeField] private Material _material;
        [SerializeField] private AnimationCurve _intensity = new(
            new Keyframe(0f, 0f), new Keyframe(1f / 15f, .6f), new Keyframe(.3f, 0f));
        [SerializeField, Min(0f)] private float _widthAtPeak = .014f;
        [SerializeField, Range(-45f, 45f)] private float _angle = -4f;

        private PlayableDirector _director;
        private CinemachineBrain _brain;
        private BlurPass _pass;
        private float _strength;

        private void OnEnable()
        {
            _director = GetComponentInParent<PlayableDirector>();
            _pass = new BlurPass();
            RenderPipelineManager.beginCameraRendering += EnqueueBlur;
        }

        private void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= EnqueueBlur;
            OnControlTimeStop();
        }

        public void OnControlTimeStart() => OnControlTimeStop();

        public void OnControlTimeStop()
        {
            _strength = 0f;
            _brain = null;
        }

        public void SetTime(double time)
        {
            _strength = Mathf.Clamp01(_intensity.Evaluate((float)time));
        }

        // Timeline samples a transient strength; there are no serialized scene properties to restore.
        public void GatherProperties(PlayableDirector director, IPropertyCollector collector) { }

        private void EnqueueBlur(ScriptableRenderContext context, Camera camera)
        {
            if (_strength <= 0f || !_material || !_director || !_director.playableGraph.IsValid() ||
                camera.cameraType != CameraType.Game || !camera.TryGetComponent(out UniversalAdditionalCameraData data))
                return;

            if (!_brain && _director.playableAsset is TimelineAsset timeline)
            {
                foreach (TrackAsset track in timeline.GetOutputTracks())
                {
                    if (track is CinemachineTrack && _director.GetGenericBinding(track) is CinemachineBrain brain)
                    {
                        _brain = brain;
                        break;
                    }
                }
            }

            if (!_brain || !_brain.isActiveAndEnabled || _brain.OutputCamera != camera)
                return;

            float angle = _angle * Mathf.Deg2Rad;
            float width = _strength * (_widthAtPeak / .6f);
            _pass.Setup(_material, new Vector4(width * Mathf.Cos(angle), width * Mathf.Sin(angle) * camera.aspect, 0f, 0f));
            data.scriptableRenderer.EnqueuePass(_pass);
        }

        private sealed class BlurPass : ScriptableRenderPass
        {
            private static readonly int OffsetId = Shader.PropertyToID("_BlurOffset");
            private readonly MaterialPropertyBlock _shutter = new();
            private readonly MaterialPropertyBlock _smoothing = new();
            private Material _material;

            public BlurPass()
            {
                renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;
                requiresIntermediateTexture = true;
            }

            public void Setup(Material material, Vector4 offset)
            {
                _material = material;
                _shutter.SetVector(OffsetId, offset);
                _smoothing.SetVector(OffsetId, offset * .34f);
            }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
            {
                var resources = frame.Get<UniversalResourceData>();
                if (resources.isActiveTargetBackBuffer)
                    return;

                TextureHandle source = resources.activeColorTexture;
                var desc = graph.GetTextureDesc(source);
                desc.name = "Slash Impact Motion Blur";
                desc.clearBuffer = false;
                desc.msaaSamples = MSAASamples.None;
                TextureHandle shutterColor = graph.CreateTexture(desc);
                graph.AddBlitPass(new RenderGraphUtils.BlitMaterialParameters(source, shutterColor, _material, 0, _shutter),
                    passName: desc.name);

                // A shorter second exposure fills the gaps between samples on sharp HDR streaks.
                desc.name = "Slash Impact Motion Blur Smoothing";
                TextureHandle destination = graph.CreateTexture(desc);
                graph.AddBlitPass(new RenderGraphUtils.BlitMaterialParameters(shutterColor, destination, _material, 0, _smoothing),
                    passName: desc.name);
                resources.cameraColor = destination;
            }
        }
    }
}
