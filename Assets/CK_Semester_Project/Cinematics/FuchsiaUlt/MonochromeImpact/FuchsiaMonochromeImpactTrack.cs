using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;
using UnityEngine.Timeline;

namespace CK.SemesterProject.Tutorial
{
    [TrackColor(.49f, .49f, .49f)]
    [TrackClipType(typeof(FuchsiaMonochromeImpactClip))]
    [TrackBindingType(typeof(Camera), TrackBindingFlags.None)]
    public sealed class FuchsiaMonochromeImpactTrack : TrackAsset
    {
        public override Playable CreateTrackMixer(PlayableGraph graph, GameObject go, int inputCount) =>
            ScriptPlayable<Mixer>.Create(graph, inputCount);

        private sealed class Mixer : PlayableBehaviour
        {
            private readonly MonochromePass _pass = new();
            private Camera _camera;

            public override void ProcessFrame(Playable playable, FrameData info, object playerData)
            {
                if (playerData is not Camera camera || !camera)
                {
                    Unsubscribe();
                    return;
                }

                for (int i = 0; i < playable.GetInputCount(); i++)
                {
                    if (playable.GetInputWeight(i) <= 0f)
                        continue;
                    var input = (ScriptPlayable<FuchsiaMonochromeImpactClip.Frame>)playable.GetInput(i);
                    var clip = input.GetBehaviour().Clip;
                    if (!clip.TrySample(input.GetTime(), out Texture2D mask, out bool inverted))
                        continue;
                    _pass.Setup(clip.Material, mask, inverted);
                    if (_camera != camera)
                    {
                        Unsubscribe();
                        _camera = camera;
                        RenderPipelineManager.beginCameraRendering += Enqueue;
                    }
                    return;
                }
                Unsubscribe();
            }

            public override void OnGraphStop(Playable playable) => Unsubscribe();
            public override void OnPlayableDestroy(Playable playable) => Unsubscribe();

            private void Unsubscribe()
            {
                if (ReferenceEquals(_camera, null))
                    return;
                RenderPipelineManager.beginCameraRendering -= Enqueue;
                _camera = null;
            }

            private void Enqueue(ScriptableRenderContext context, Camera camera)
            {
                if (camera == _camera && camera.TryGetComponent(out UniversalAdditionalCameraData data))
                    data.scriptableRenderer.EnqueuePass(_pass);
            }
        }

        private sealed class MonochromePass : ScriptableRenderPass
        {
            private static readonly int MaskId = Shader.PropertyToID("_ImpactMask");
            private static readonly int InvertId = Shader.PropertyToID("_FlashAmount");
            private readonly MaterialPropertyBlock _properties = new();
            private Material _material;

            public MonochromePass()
            {
                renderPassEvent = RenderPassEvent.AfterRenderingPostProcessing;
                requiresIntermediateTexture = true;
            }

            public void Setup(Material material, Texture2D mask, bool inverted)
            {
                _material = material;
                _properties.SetTexture(MaskId, mask);
                _properties.SetFloat(InvertId, inverted ? 1f : 0f);
            }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
            {
                var resources = frame.Get<UniversalResourceData>();
                if (resources.isActiveTargetBackBuffer)
                    return;
                TextureHandle source = resources.activeColorTexture;
                var descriptor = graph.GetTextureDesc(source);
                descriptor.name = "Fuchsia Monochrome Impact";
                descriptor.clearBuffer = false;
                TextureHandle destination = graph.CreateTexture(descriptor);
                var parameters = new RenderGraphUtils.BlitMaterialParameters(source, destination, _material, 0)
                {
                    propertyBlock = _properties
                };
                graph.AddBlitPass(parameters, descriptor.name);
                resources.cameraColor = destination;
            }
        }
    }
}
