using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace CK.SemesterProject.Rendering
{
    /// <summary>
    /// 다른 물체에 가려서 어차피 안 보일 픽셀의 색 계산을 건너뛴다. 화면은 바뀌지 않는다.
    /// SSAO 와 데칼 때문에 URP 는 불투명 물체의 깊이를 먼저 한 번 그려 둔다. 그런데 색을 칠할 때는 빈 깊이에서 다시 시작해서,
    /// 나중에 덮일 벽과 바닥까지 조명 계산을 다 한다. 먼저 그려 둔 깊이를 넣어 주면 GPU 가 가려진 픽셀을 스스로 건너뛴다.
    /// URP 의 Depth Priming 은 깊이가 정확히 같은 픽셀만 그려서 캐릭터 외곽선이 사라진다. 여기서는 앞에 있는 것도 그리므로 남는다.
    /// 씬에 놓지 않아도 게임이 시작될 때 스스로 붙는다. 끄려면 Enabled 를 false 로 바꾼다.
    /// </summary>
    public static class HiddenPixelSkip
    {
        public static bool Enabled = true;

        private static Material _material;
        private static FillPass _pass;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install()
        {
            RenderPipelineManager.beginCameraRendering -= Enqueue;
            var shader = Resources.Load<Shader>("HiddenPixelSkip");
            if (shader == null || !shader.isSupported)
            {
                return;
            }
            if (_material == null)
            {
                _material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            }
            _pass = new FillPass { renderPassEvent = RenderPassEvent.BeforeRenderingOpaques };
            RenderPipelineManager.beginCameraRendering += Enqueue;
        }

        private static void Enqueue(ScriptableRenderContext context, Camera camera)
        {
            // 게임 화면을 그리는 카메라에만 붙인다(에디터 씬 뷰, 텍스처에 그리는 카메라, 겹쳐 그리는 카메라 제외).
            if (!Enabled || _material == null || !Application.isPlaying || camera.cameraType != CameraType.Game || camera.targetTexture != null
                || !camera.TryGetComponent(out UniversalAdditionalCameraData data) || data.renderType != CameraRenderType.Base)
            {
                return;
            }
            data.scriptableRenderer?.EnqueuePass(_pass);
        }

        private sealed class FillPass : ScriptableRenderPass
        {
            private static readonly int DepthId = Shader.PropertyToID("_HiddenPixelSkipDepth");

            private sealed class PassData
            {
                public TextureHandle depth;
            }

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                UniversalResourceData resources = frameData.Get<UniversalResourceData>();
                TextureHandle drawn = resources.cameraDepthTexture;
                TextureHandle target = resources.activeDepthTexture;
                if (resources.isActiveTargetBackBuffer || !drawn.IsValid() || !target.IsValid())
                {
                    return;
                }
                // 깊이를 먼저 그려 두는 설정일 때만 깊이 텍스처가 깊이 형식이다. 아니면 이 시점에 내용이 비어 있다.
                RenderTargetInfo from = renderGraph.GetRenderTargetInfo(drawn);
                RenderTargetInfo to = renderGraph.GetRenderTargetInfo(target);
                if (!GraphicsFormatUtility.IsDepthFormat(from.format) || from.msaaSamples != 1 || to.msaaSamples != 1
                    || from.width != to.width || from.height != to.height)
                {
                    return;
                }
                using (IRasterRenderGraphBuilder builder = renderGraph.AddRasterRenderPass("Hidden Pixel Skip", out PassData data))
                {
                    data.depth = drawn;
                    builder.UseTexture(drawn, AccessFlags.Read);
                    builder.SetRenderAttachmentDepth(target, AccessFlags.Write);
                    builder.AllowPassCulling(false);
                    builder.SetRenderFunc(static (PassData data, RasterGraphContext context) =>
                    {
                        _material.SetTexture(DepthId, data.depth);
                        context.cmd.DrawProcedural(Matrix4x4.identity, _material, 0, MeshTopology.Triangles, 3);
                    });
                }
            }
        }
    }
}
