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
            private static readonly int VerticalDissolveId = Shader.PropertyToID("_VerticalDissolve");
            private readonly MaterialPropertyBlock _surfaceProperties = new();
            private readonly MonochromePass _pass = new();
            private Camera _camera;
            private GameObject _sakura;
            private Mesh _petalMesh;
            private const int PetalsPerBurstLayer = 32;
            private readonly ParticleSystem[] _petalBurst = new ParticleSystem[3];
            private readonly MeshRenderer[] _petals = new MeshRenderer[5];
            private readonly MaterialPropertyBlock _petalProperties = new();
            private static readonly int FadeId = Shader.PropertyToID("_Fade");
            private static readonly int PetalAtlasId = Shader.PropertyToID("_PetalAtlas");
            private static readonly Vector2[] PetalCenters =
            {
                new Vector2(-.000004f, .221987f), new Vector2(.238273f, .050524f),
                new Vector2(.151062f, -.217164f), new Vector2(-.151224f, -.216666f),
                new Vector2(-.238442f, .050168f)
            };
            private Transform _dome;
            private Vector3 _domeScale;
            private Vector3 _domePosition;
            private Transform _highlights;
            private Transform _pinkSurface;
            private Vector3 _highlightsScale;
            private Vector3 _pinkSurfaceScale;

            public override void ProcessFrame(Playable playable, FrameData info, object playerData)
            {
                RestoreDomeTransform();
                if (_sakura) _sakura.SetActive(false);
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
                    var frame = input.GetBehaviour();
                    var clip = frame.Clip;
                    if (clip.SakuraBurst)
                    {
                        if (frame.ExpandingDome && clip.Material)
                            UpdateSakura(camera, frame.ExpandingDome.transform, clip.Material, (float)(input.GetTime() * 30d));
                        continue;
                    }
                    if (frame.ExpandingDome)
                    {
                        _dome = frame.ExpandingDome.transform;
                        _domeScale = _dome.localScale;
                        _domePosition = _dome.localPosition;
                        float time = (float)input.GetTime();
                        float progress = Mathf.Clamp01(time / (6f / 30f));
                        _dome.localScale = _domeScale * Mathf.SmoothStep(.055f, 1f, progress);

                        _highlights = _dome.parent.Find("Hemispherical Magenta Highlights Placement");
                        _pinkSurface = _dome.parent.Find("Living Pink Surface Placement");
                        float surfaceGrowth = Mathf.SmoothStep(.5f, 1f, progress);
                        _highlightsScale = ApplySurfaceGrowth(_highlights, surfaceGrowth, time);
                        _pinkSurfaceScale = ApplySurfaceGrowth(_pinkSurface, surfaceGrowth, time);

                        float dissolve = Mathf.InverseLerp(14f / 30f, 19f / 30f, time);
                        ApplyDissolve(_highlights, dissolve);
                        ApplyDissolve(_pinkSurface, dissolve);

                        float shake = Mathf.Sin(progress * Mathf.PI);
                        Vector3 offset = camera.transform.right * (.32f * Mathf.Sin(time * 84f))
                            + Vector3.up * (.21f * Mathf.Sin(time * 113f + .6f));
                        _dome.position += offset * shake;

                        // Timeline's particle controller resets when its source moves.
                        // Sample at the shaken pose so the burst also renders while scrubbing.
                        foreach (var particles in _dome.GetComponentsInChildren<ParticleSystem>())
                            particles.Simulate(time + 1f / 30f, false, true, false);
                    }
                    if (!clip.TrySample(input.GetTime(), out Texture2D mask, out bool inverted))
                        continue;
                    Vector3 domePosition = _dome ? camera.WorldToViewportPoint(_dome.position) : Vector3.zero;
                    _pass.Setup(clip.Material, mask, inverted, (float)(input.GetTime() * 30d), domePosition);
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

            public override void OnGraphStop(Playable playable) => CleanUp();
            public override void OnPlayableDestroy(Playable playable)
            {
                CleanUp();
                if (_sakura) DestroySakuraObject(_sakura);
                if (_petalMesh) DestroySakuraObject(_petalMesh);
            }

            private void UpdateSakura(Camera camera, Transform motion, Material material, float frame)
            {
                var center = motion.parent.Find("Living Pink Surface Placement");
                if (!center) return;
                if (!_sakura) CreateSakura(center.gameObject.scene);

                Vector3 towardCamera = (camera.transform.position - center.position).normalized;
                float stress = Mathf.Clamp01(frame / 10f);
                bool split = frame >= 10f;
                float separation = Mathf.InverseLerp(10f, 20f, frame);
                float growth = Mathf.SmoothStep(.23f, 1f, stress);
                float travel = 1f - (1f - separation) * (1f - separation);
                float shake = split ? 0f : Mathf.Lerp(.015f, .09f, stress);
                Vector3 tremor = camera.transform.right * Mathf.Sin(frame * 2.35f)
                    + camera.transform.up * Mathf.Cos(frame * 2.71f);
                _sakura.transform.SetPositionAndRotation(center.position + towardCamera * .65f + tremor * shake,
                    Quaternion.LookRotation(-towardCamera, camera.transform.up));
                _sakura.SetActive(frame < 20f);
                UpdatePetalBurst(motion, frame);

                float fade = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(11f, 20f, frame));
                _petalProperties.SetFloat(FadeId, fade);
                for (int i = 0; i < _petals.Length; i++)
                {
                    // Each tile keeps its original silhouette and position in the assembled crest.
                    float crestSize = 1.78f * growth;
                    Vector3 pivot = (Vector3)PetalCenters[i] * crestSize;
                    float spread = split ? .046f + travel * (1.28f + .12f * i) : 0f;
                    float scale = Mathf.Lerp(1f, 1.65f, separation);
                    Quaternion spin = Quaternion.Euler(0f, 0f, separation * (i - 2) * 11f);
                    Transform petal = _petals[i].transform;
                    petal.localPosition = pivot + pivot.normalized * spread - spin * (pivot * scale);
                    petal.localRotation = spin;
                    petal.localScale = Vector3.one * (crestSize * scale);
                    _petals[i].enabled = split || i == 0;
                    int tile = split ? i : 5;
                    _petalProperties.SetVector(PetalAtlasId, new Vector4(1f / 3f, .5f, tile % 3 / 3f, (1 - tile / 3) * .5f));
                    _petals[i].sharedMaterial = material;
                    _petals[i].SetPropertyBlock(_petalProperties);
                }
            }

            private void UpdatePetalBurst(Transform motion, float frame)
            {
                if (frame < 10f || frame >= 20f)
                {
                    foreach (var burst in _petalBurst)
                        if (burst) burst.gameObject.SetActive(false);
                    return;
                }

                if (!_petalBurst[0])
                {
                    var director = motion.GetComponentInParent<PlayableDirector>();
                    if (!director) return;
                    string[] names = { "PS_CherryBlossom_OrbSpiral", "PS_CherryBlossom_02_OrbSpiral", "PS_CherryBlossom_03_OrbSpiral" };
                    foreach (var source in director.GetComponentsInChildren<ParticleSystem>(true))
                    {
                        int index = System.Array.IndexOf(names, source.name);
                        if (index < 0 || _petalBurst[index]) continue;
                        var burst = Object.Instantiate(source, _sakura.transform, false);
                        burst.name = names[index] + " Burst";
                        burst.gameObject.hideFlags = HideFlags.HideAndDontSave;
                        burst.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                        burst.transform.localScale = Vector3.one;
                        burst.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                        burst.useAutoRandomSeed = false;
                        burst.randomSeed = (uint)(4171 + index);
                        var main = burst.main;
                        main.playOnAwake = false;
                        main.loop = false;
                        main.simulationSpace = ParticleSystemSimulationSpace.Local;
                        main.simulationSpeed = 1;
                        main.maxParticles = Mathf.Max(main.maxParticles, PetalsPerBurstLayer);
                        main.gravityModifier = .16f;
                        var emission = burst.emission; emission.enabled = false;
                        var shape = burst.shape; shape.enabled = false;
                        var velocity = burst.velocityOverLifetime; velocity.enabled = false;
                        var limit = burst.limitVelocityOverLifetime; limit.enabled = false;
                        var force = burst.forceOverLifetime; force.enabled = false;
                        var noise = burst.noise; noise.enabled = false;
                        _petalBurst[index] = burst;
                    }
                }

                float elapsed = (frame - 10f) / 30f;
                for (int layer = 0; layer < _petalBurst.Length; layer++)
                {
                    var burst = _petalBurst[layer];
                    if (!burst) continue;
                    burst.gameObject.SetActive(true);
                    burst.Simulate(0f, false, true, false);
                    for (int petal = 0; petal < PetalsPerBurstLayer; petal++)
                    {
                        float angle = petal * 2.399963f + layer * .83f;
                        float speed = 6.2f + (petal % 6) * .9f + layer * .7f;
                        var direction = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), (petal % 5 - 2) * .24f).normalized;
                        burst.Emit(new ParticleSystem.EmitParams
                        {
                            position = direction * .08f,
                            velocity = direction * speed,
                            startLifetime = .22f + (petal % 5) * .023f,
                            startSize = .065f + (petal % 4) * .026f,
                            rotation = angle * Mathf.Rad2Deg
                        }, 1);
                    }
                    if (elapsed > 0f) burst.Simulate(elapsed, false, false, false);
                }
            }

            private void CreateSakura(UnityEngine.SceneManagement.Scene scene)
            {
                _sakura = new GameObject("Fuchsia Sakura Burst") { hideFlags = HideFlags.HideAndDontSave };
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(_sakura, scene);
                _petalMesh = new Mesh { name = "Sakura Burst Petal", hideFlags = HideFlags.HideAndDontSave };
                _petalMesh.vertices = new[] { new Vector3(-.5f,-.5f,0), new Vector3(.5f,-.5f,0),
                    new Vector3(.5f,.5f,0), new Vector3(-.5f,.5f,0) };
                _petalMesh.uv = new[] { Vector2.zero, Vector2.right, Vector2.one, Vector2.up };
                _petalMesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
                _petalMesh.RecalculateBounds();
                for (int i = 0; i < _petals.Length; i++)
                {
                    var petal = new GameObject($"Sakura Petal {i + 1}") { hideFlags = HideFlags.HideAndDontSave };
                    petal.transform.SetParent(_sakura.transform, false);
                    petal.AddComponent<MeshFilter>().sharedMesh = _petalMesh;
                    _petals[i] = petal.AddComponent<MeshRenderer>();
                    _petals[i].shadowCastingMode = ShadowCastingMode.Off;
                }
            }

            private void CleanUp()
            {
                RestoreDomeTransform();
                if (_sakura) _sakura.SetActive(false);
                Unsubscribe();
            }

            private static Vector3 ApplySurfaceGrowth(Transform surface, float growth, float time)
            {
                if (!surface) return Vector3.one;
                Vector3 authoredScale = surface.localScale;
                surface.localScale = authoredScale * growth;
                var particles = surface.GetComponentInChildren<ParticleSystem>();
                if (particles) particles.Simulate(time + 1f / 30f, false, true, false);
                return authoredScale;
            }

            private static void DestroySakuraObject(Object instance)
            {
                if (Application.isPlaying) Object.Destroy(instance);
                else Object.DestroyImmediate(instance);
            }

            private void ApplyDissolve(Transform surface, float progress)
            {
                if (!surface || surface.GetComponentInChildren<ParticleSystemRenderer>(true) is not { } renderer) return;
                Bounds bounds = renderer.bounds;
                float feather = Mathf.Max(.001f, bounds.size.y * .08f);
                float cutoff = Mathf.Lerp(bounds.max.y, bounds.min.y - feather, progress);
                renderer.GetPropertyBlock(_surfaceProperties);
                _surfaceProperties.SetVector(VerticalDissolveId, progress > 0 ? new Vector4(cutoff, feather, 1, 0) : Vector4.zero);
                renderer.SetPropertyBlock(_surfaceProperties);
            }

            private void RestoreDomeTransform()
            {
                if (_dome)
                {
                    _dome.localPosition = _domePosition;
                    _dome.localScale = _domeScale;
                }
                if (_highlights) _highlights.localScale = _highlightsScale;
                if (_pinkSurface) _pinkSurface.localScale = _pinkSurfaceScale;
                ApplyDissolve(_highlights, 0);
                ApplyDissolve(_pinkSurface, 0);
                _highlights = null;
                _pinkSurface = null;
                _dome = null;
            }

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
            private static readonly int ImpactFrameId = Shader.PropertyToID("_ImpactFrame");
            private static readonly int DomeViewportId = Shader.PropertyToID("_DomeViewport");
            private readonly MaterialPropertyBlock _properties = new();
            private Material _material;

            public MonochromePass()
            {
                renderPassEvent = RenderPassEvent.AfterRenderingPostProcessing;
                requiresIntermediateTexture = true;
            }

            public void Setup(Material material, Texture2D mask, bool inverted, float impactFrame, Vector3 domeViewport)
            {
                _material = material;
                _properties.SetTexture(MaskId, mask);
                _properties.SetFloat(InvertId, inverted ? 1f : 0f);
                _properties.SetFloat(ImpactFrameId, impactFrame);
                _properties.SetVector(DomeViewportId, new Vector4(domeViewport.x, domeViewport.y, domeViewport.z, 0f));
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
