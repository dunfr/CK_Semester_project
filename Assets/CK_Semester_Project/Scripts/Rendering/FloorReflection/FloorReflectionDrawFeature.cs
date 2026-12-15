using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace CK.SemesterProject.Rendering
{
    /// <summary>
    /// 바닥 반사 전용 렌더러(FloorReflection_Renderer)에만 넣는 기능.
    /// 그 렌더러는 평소 그리기(Opaque/Transparent Layer Mask)가 '없음'이라 아무것도 안 그리고,
    /// 이 기능이 '렌더링 레이어'가 맞는 물체(캐릭터·몬스터·무기)만 골라 그린다.
    /// 캐릭터가 전부 Default 레이어라 카메라의 Culling Mask 로는 못 고르기 때문이다.
    /// </summary>
    public sealed class FloorReflectionDrawFeature : ScriptableRendererFeature
    {
        [Tooltip("이 렌더링 레이어를 가진 물체만 반사에 그린다. 4 = 세 번째 레이어(캐릭터·몬스터·무기).")]
        public uint renderingLayerMask = 4;

        [Tooltip("배경을 깊이만 그리는 셰이더(Hidden/Semester/DynReflOccluder). 배경 뒤의 물체가 반사에 비치지 않게 가린다. 비우면 가리지 않는다.")]
        public Shader occluderShader;
        [Tooltip("가림막으로 그릴 배경의 렌더링 레이어. 기본은 전부.")]
        public uint occluderLayerMask = 0xFFFFFFFF;

        [Tooltip("카메라 거리만 기록하는 셰이더(Hidden/Semester/DynReflDepth). 벽·천장 반사에 쓴다.")]
        public Shader depthShader;

        /// <summary>이번 렌더에서 카메라 거리를 기록할 곳. FloorDynamicReflection 이 화면 기준 렌더 때만 넣는다.</summary>
        public static RTHandle DepthTarget;

        /// <summary>
        /// 반사를 그리는 동안 '화면 깊이' 자리에 대신 넣을 텍스처(전부 '아주 가까움'). 캐릭터 셰이더의 깊이 림은 화면 깊이를 읽어
        /// 실루엣 가장자리를 밝히는데, 반사용 카메라에는 그 깊이가 없어 가장자리 전체가 하얗게 켜진다(아웃라인처럼 보임).
        /// 전부 가깝다고 알려 주면 림이 꺼진다.
        /// </summary>
        public static RTHandle NearDepth;

        private static readonly int CameraDepthId = Shader.PropertyToID("_CameraDepthTexture");

        private Material _depthMaterial;
        private Material _occluderMaterial;
        private DrawPass _pass;

        public override void Create()
        {
            _pass = new DrawPass { renderPassEvent = RenderPassEvent.AfterRenderingOpaques };
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            if (renderingData.cameraData.camera.cameraType != CameraType.Reflection)
            {
                return;
            }
            _pass.RenderingLayerMask = renderingLayerMask;
            if (_depthMaterial == null && depthShader != null)
            {
                _depthMaterial = CoreUtils.CreateEngineMaterial(depthShader);
            }
            _pass.DepthMaterial = _depthMaterial;
            if (_occluderMaterial == null && occluderShader != null)
            {
                _occluderMaterial = CoreUtils.CreateEngineMaterial(occluderShader);
            }
            _pass.OccluderMaterial = _occluderMaterial;
            _pass.OccluderLayerMask = occluderLayerMask;
            renderer.EnqueuePass(_pass);
        }

        protected override void Dispose(bool disposing)
        {
            CoreUtils.Destroy(_depthMaterial);
            CoreUtils.Destroy(_occluderMaterial);
            _occluderMaterial = null;
            _depthMaterial = null;
        }

        private sealed class DrawPass : ScriptableRenderPass
        {
            // 몸체만 그린다. 외곽선(SRPDefaultUnlit)은 흐린 반사에서 안 보이고 뒤집힌 카메라에서 면 방향이 꼬여서 뺀다.
            private static readonly System.Collections.Generic.List<ShaderTagId> Tags = new System.Collections.Generic.List<ShaderTagId>
            {
                new ShaderTagId("UniversalForwardOnly"),
                new ShaderTagId("UniversalForward"),
            };

            public uint RenderingLayerMask;
            public Material DepthMaterial;
            public Material OccluderMaterial;
            public uint OccluderLayerMask;

            private sealed class PassData
            {
                public RendererListHandle Opaque;
                public RendererListHandle Transparent;
            }

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                var resources = frameData.Get<UniversalResourceData>();
                var renderingData = frameData.Get<UniversalRenderingData>();
                var cameraData = frameData.Get<UniversalCameraData>();
                var lightData = frameData.Get<UniversalLightData>();

                RTHandle nearDepth = NearDepth;
                if (nearDepth != null)
                {
                    using (var builder = renderGraph.AddRasterRenderPass<PassData>("Dynamic Reflection Near Depth", out PassData data))
                    {
                        builder.SetRenderAttachment(resources.activeColorTexture, 0);
                        builder.SetGlobalTextureAfterPass(renderGraph.ImportTexture(nearDepth), CameraDepthId);
                        builder.AllowPassCulling(false);
                        builder.SetRenderFunc((PassData d, RasterGraphContext context) => { });
                    }
                }

                // 배경을 깊이만 먼저 그린다(색은 그대로 검정). 그 뒤에 있는 물체는 아래에서 깊이 검사로 걸러진다.
                if (OccluderMaterial != null)
                {
                    using (var builder = renderGraph.AddRasterRenderPass<PassData>("Dynamic Reflection Occluders", out PassData data))
                    {
                        DrawingSettings settings = RenderingUtils.CreateDrawingSettings(Tags, renderingData, cameraData, lightData, SortingCriteria.CommonOpaque);
                        settings.overrideMaterial = OccluderMaterial;
                        settings.overrideMaterialPassIndex = 0;
                        settings.perObjectData = PerObjectData.None;
                        var filter = new FilteringSettings(RenderQueueRange.opaque, -1, OccluderLayerMask);
                        data.Opaque = renderGraph.CreateRendererList(new RendererListParams(renderingData.cullResults, settings, filter));
                        builder.UseRendererList(data.Opaque);
                        builder.SetRenderAttachment(resources.activeColorTexture, 0);
                        builder.SetRenderAttachmentDepth(resources.activeDepthTexture, AccessFlags.Write);
                        builder.SetRenderFunc((PassData d, RasterGraphContext context) => context.cmd.DrawRendererList(d.Opaque));
                    }
                }

                using (var builder = renderGraph.AddRasterRenderPass<PassData>("Floor Reflection (dynamic objects)", out PassData data))
                {
                    DrawingSettings opaque = RenderingUtils.CreateDrawingSettings(Tags, renderingData, cameraData, lightData, cameraData.defaultOpaqueSortFlags);
                    DrawingSettings transparent = RenderingUtils.CreateDrawingSettings(Tags, renderingData, cameraData, lightData, SortingCriteria.CommonTransparent);
                    var opaqueFilter = new FilteringSettings(RenderQueueRange.opaque, -1, RenderingLayerMask);
                    var transparentFilter = new FilteringSettings(RenderQueueRange.transparent, -1, RenderingLayerMask);
                    data.Opaque = renderGraph.CreateRendererList(new RendererListParams(renderingData.cullResults, opaque, opaqueFilter));
                    data.Transparent = renderGraph.CreateRendererList(new RendererListParams(renderingData.cullResults, transparent, transparentFilter));
                    builder.UseRendererList(data.Opaque);
                    builder.UseRendererList(data.Transparent);
                    builder.UseAllGlobalTextures(true);
                    builder.SetRenderAttachment(resources.activeColorTexture, 0);
                    builder.SetRenderAttachmentDepth(resources.activeDepthTexture, AccessFlags.Write);
                    builder.SetRenderFunc((PassData d, RasterGraphContext context) =>
                    {
                        context.cmd.DrawRendererList(d.Opaque);
                        context.cmd.DrawRendererList(d.Transparent);
                    });
                }

                // 화면 기준 렌더일 때: 같은 물체를 한 번 더 그려 카메라 거리(m)를 따로 기록한다.
                RTHandle depthTarget = DepthTarget;
                if (depthTarget == null || DepthMaterial == null)
                {
                    return;
                }
                using (var builder = renderGraph.AddRasterRenderPass<PassData>("Dynamic Reflection Depth", out PassData data))
                {
                    DrawingSettings settings = RenderingUtils.CreateDrawingSettings(Tags, renderingData, cameraData, lightData, cameraData.defaultOpaqueSortFlags);
                    settings.overrideMaterial = DepthMaterial;
                    settings.overrideMaterialPassIndex = 0;
                    var filter = new FilteringSettings(RenderQueueRange.all, -1, RenderingLayerMask);
                    data.Opaque = renderGraph.CreateRendererList(new RendererListParams(renderingData.cullResults, settings, filter));
                    builder.UseRendererList(data.Opaque);
                    var import = new ImportResourceParams { clearOnFirstUse = true, clearColor = Color.clear, discardOnLastUse = false };
                    builder.SetRenderAttachment(renderGraph.ImportTexture(depthTarget, import), 0);
                    builder.SetRenderAttachmentDepth(resources.activeDepthTexture, AccessFlags.Read);
                    builder.AllowPassCulling(false);
                    builder.SetRenderFunc((PassData d, RasterGraphContext context) => context.cmd.DrawRendererList(d.Opaque));
                }
            }
        }
    }
}
