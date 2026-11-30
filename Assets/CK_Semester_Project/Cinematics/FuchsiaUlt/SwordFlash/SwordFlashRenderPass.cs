using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace CK.SemesterProject.Tutorial
{
    internal sealed class SwordFlashRenderPass : ScriptableRenderPass
    {
        private static readonly int CharacterId = Shader.PropertyToID("_SwordFlashCharacter");
        private static readonly int PartId = Shader.PropertyToID("_SwordFlashPart");
        private static readonly int SampleId = Shader.PropertyToID("_SwordFlashSample");
        private static readonly Vector4 FullScreen = new(1f, 1f, 0f, 0f);

        private Material _material;
        private SkinnedMeshRenderer[] _meshes;
        private Vector2 _center;
        private float _frame;

        internal SwordFlashRenderPass()
        {
            renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;
            requiresIntermediateTexture = true;
        }

        internal void Setup(Material material, SkinnedMeshRenderer[] meshes, Vector2 center, float frame)
        {
            _material = material;
            _meshes = meshes;
            _center = center;
            _frame = frame;
        }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
        {
            var resources = frame.Get<UniversalResourceData>();
            if (resources.isActiveTargetBackBuffer)
                return;

            TextureHandle source = resources.activeColorTexture;
            var descriptor = graph.GetTextureDesc(source);
            descriptor.name = "Sword Flash Composite";
            descriptor.clearBuffer = false;
            TextureHandle destination = graph.CreateTexture(descriptor);

            TextureHandle black = graph.defaultResources.blackTexture;
            bool showInk = (_frame >= 2f && _frame < 4f) || (_frame >= 5f && _frame < 7f) || _frame >= 8f;
            TextureHandle character = showInk && _meshes != null
                ? DrawCharacter(graph, descriptor)
                : black;

            using (var builder = graph.AddRasterRenderPass<CompositeData>("Sword Flash Composite", out var pass))
            {
                pass.Scene = source;
                pass.Character = character;
                pass.Black = black;
                pass.Material = _material;
                pass.Sample = new Vector4(_center.x, _center.y, _frame, 0f);
                builder.UseTexture(source);
                builder.UseTexture(character);
                if (character != black)
                    builder.UseTexture(black);
                builder.SetRenderAttachment(destination, 0, AccessFlags.WriteAll);
                builder.AllowGlobalStateModification(true);
                builder.SetRenderFunc(static (CompositeData data, RasterGraphContext context) =>
                {
                    context.cmd.SetGlobalTexture(CharacterId, data.Character);
                    context.cmd.SetGlobalVector(SampleId, data.Sample);
                    Blitter.BlitTexture(context.cmd, data.Scene, FullScreen, data.Material, 1);
                    context.cmd.SetGlobalVector(SampleId, Vector4.zero);
                    context.cmd.SetGlobalTexture(CharacterId, data.Black);
                });
            }

            resources.cameraColor = destination;
        }

        private TextureHandle DrawCharacter(RenderGraph graph, TextureDesc descriptor)
        {
            descriptor.name = "Sword Flash Character Geometry";
            descriptor.format = GraphicsFormat.R8G8B8A8_UNorm;
            descriptor.msaaSamples = MSAASamples.None;
            descriptor.clearBuffer = true;
            descriptor.clearColor = Color.clear;
            TextureHandle character = graph.CreateTexture(descriptor);

            descriptor.name = "Sword Flash Character Depth";
            descriptor.format = GraphicsFormat.D32_SFloat;
            TextureHandle depth = graph.CreateTexture(descriptor);

            using var builder = graph.AddRasterRenderPass<CharacterData>("Sword Flash Character Geometry", out var pass);
            pass.Material = _material;
            pass.Meshes = _meshes;
            builder.SetRenderAttachment(character, 0);
            builder.SetRenderAttachmentDepth(depth);
            builder.AllowGlobalStateModification(true);
            builder.SetRenderFunc(static (CharacterData data, RasterGraphContext context) =>
            {
                int part = 0;
                foreach (SkinnedMeshRenderer mesh in data.Meshes)
                {
                    if (!mesh || !mesh.enabled || !mesh.gameObject.activeInHierarchy || !mesh.sharedMesh)
                        continue;

                    for (int submesh = 0; submesh < mesh.sharedMesh.subMeshCount; submesh++)
                    {
                        // Adjacent submeshes also contribute ink edges where their material regions meet.
                        context.cmd.SetGlobalFloat(PartId, .25f + (part++ % 16) * .046875f);
                        context.cmd.DrawRenderer(mesh, data.Material, submesh, 0);
                    }
                }
                context.cmd.SetGlobalFloat(PartId, 0f);
            });
            return character;
        }

        private sealed class CharacterData
        {
            public Material Material;
            public SkinnedMeshRenderer[] Meshes;
        }

        private sealed class CompositeData
        {
            public Material Material;
            public TextureHandle Scene, Character, Black;
            public Vector4 Sample;
        }
    }
}
