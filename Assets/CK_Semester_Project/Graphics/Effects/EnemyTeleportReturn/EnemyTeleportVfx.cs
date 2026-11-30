using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace CK.SemesterProject.Effects
{
    public sealed class EnemyTeleportVfx : IDisposable
    {
        [Serializable]
        public sealed class Settings
        {
            public Material Body;
            public Material Particles;
            [Min(0.01f)] public float DepartureFlash = 0.133f;
            [Min(0f)] public float HiddenTime = 0.067f;
            [Min(0.01f)] public float ArrivalGlow = 0.43f;
            [Min(0.01f)] public float ParticleFade = 0.53f;
            [Min(0.1f)] public float BodyHeight = 1.65f;
            [Range(0f, 1f)] public float FootRingOpacity = 0.62f;

            public bool IsAssigned => Body && Particles;
        }

        public readonly struct Window
        {
            public Window(float earliestDeparture, float arrival, float flash, float hiddenTime)
            {
                float total = Mathf.Max(0.0001f, flash + hiddenTime);
                float scale = Mathf.Clamp01((arrival - earliestDeparture) / total);
                Arrival = arrival;
                Vanish = arrival - hiddenTime * scale;
                Departure = Vanish - flash * scale;
            }

            public float Arrival { get; }
            public float Vanish { get; }
            public float Departure { get; }
            public float HiddenTime => Arrival - Vanish;
            public bool IsHidden(float time) => time >= Vanish && time < Arrival;
        }

        private static readonly int AmountId = Shader.PropertyToID("_Amount");
        private static readonly int PhaseId = Shader.PropertyToID("_Phase");
        private static readonly int ShapeId = Shader.PropertyToID("_Shape");
        private static readonly int SweepId = Shader.PropertyToID("_Sweep");

        private const int RectangleCount = 14;
        private const int SparkCount = 14;
        private const int WakeCount = 4;
        private readonly List<Renderer> _shells = new List<Renderer>();
        private readonly Dictionary<SkinnedMeshRenderer, bool> _skinningSettings = new Dictionary<SkinnedMeshRenderer, bool>();
        private Renderer[] _modelRenderers;
        private bool[] _originalVisibility;
        private Particle[] _particles;
        private Renderer _footRing;
        private Renderer _attackArc;
        private Mesh _quad;
        private MaterialPropertyBlock _properties;
        private readonly Material _bodyMaterial;
        private readonly Material _particleMaterial;
        private readonly GameObject _root;

        private struct Particle
        {
            public Renderer Renderer;
            public int Shape;
            public float Lane;
            public float Height;
            public float Depth;
            public float Delay;
            public float Lifetime;
            public float Size;
            public float Width;
            public float Drift;
        }

        public EnemyTeleportVfx(Transform parent, GameObject model, Material body, Material particles, bool includeAttackArc = false)
        {
            _bodyMaterial = body;
            _particleMaterial = particles;
            _root = new GameObject("Enemy Teleport VFX") { hideFlags = HideFlags.DontSave };
            _root.transform.SetParent(parent, false);
            _properties = new MaterialPropertyBlock();
            _modelRenderers = model.GetComponentsInChildren<Renderer>();
            _originalVisibility = new bool[_modelRenderers.Length];
            for (int i = 0; i < _modelRenderers.Length; i++)
            {
                Renderer source = _modelRenderers[i];
                _originalVisibility[i] = source.forceRenderingOff;
                if (source.enabled && !source.forceRenderingOff)
                    AddShell(source);
            }

            _quad = new Mesh { name = "Return VFX Quad", hideFlags = HideFlags.DontSave };
            _quad.vertices = new[] { new Vector3(-0.5f, -0.5f), new Vector3(0.5f, -0.5f),
                new Vector3(0.5f, 0.5f), new Vector3(-0.5f, 0.5f) };
            _quad.uv = new[] { Vector2.zero, Vector2.right, Vector2.one, Vector2.up };
            _quad.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            _quad.RecalculateBounds();
            _footRing = MakeQuad("Foot Ring");
            _attackArc = includeAttackArc ? MakeQuad("Attack Arc") : null;

            var random = new System.Random(182);
            _particles = new Particle[RectangleCount + SparkCount + WakeCount];
            for (int i = 0; i < _particles.Length; i++)
            {
                int shape = i < RectangleCount ? 0 : i < RectangleCount + SparkCount ? 1 : 2;
                _particles[i] = new Particle
                {
                    Renderer = MakeQuad(shape == 0 ? "Rectangle" : shape == 1 ? "Spark" : "Wake"),
                    Shape = shape,
                    Lane = Range(random, -0.18f, 0.95f),
                    Height = Range(random, 0.1f, 1.04f),
                    Depth = Range(random, -0.30f, 0.30f),
                    Delay = i < 4 ? 0f : Range(random, 0f, shape == 1 ? 0.28f : 0.14f),
                    Lifetime = Range(random, 0.32f, 0.82f),
                    Size = Range(random, 0.65f, 1.45f),
                    Width = Range(random, 0.72f, 1.38f),
                    Drift = Range(random, -0.15f, 0.19f)
                };
            }
        }

        public void Sample(Transform lens, Vector3 origin, Vector3 destination, Vector3 actorPosition, float time,
            Window window, float arrivalGlow, float particleFade, float bodyHeight, float footRingOpacity)
        {
            bool hidden = window.IsHidden(time);
            for (int i = 0; i < _modelRenderers.Length; i++)
                if (_modelRenderers[i])
                    _modelRenderers[i].forceRenderingOff = hidden || _originalVisibility[i];

            float bodyFlash = 0f;
            if (time >= window.Arrival)
            {
                float arrived = Mathf.InverseLerp(window.Arrival, window.Arrival + arrivalGlow, time);
                bodyFlash = 0.86f * Mathf.Pow(1f - arrived, 1.05f);
            }
            else if (time >= window.Departure && !hidden)
            {
                float leaving = Mathf.InverseLerp(window.Departure, window.Vanish, time);
                bodyFlash = Mathf.Lerp(0.86f, 1f, Mathf.Sin(leaving * Mathf.PI));
            }
            foreach (Renderer shell in _shells)
                Draw(shell, bodyFlash, phase: time - window.Departure);

            _footRing.transform.SetPositionAndRotation(actorPosition + Vector3.up * 0.017f, Quaternion.Euler(90f, 0f, 0f));
            _footRing.transform.localScale = Vector3.one * bodyHeight * 0.97f;
            Draw(_footRing, hidden ? 0f : footRingOpacity * (1f - bodyFlash * 0.45f), 3);
            DrawParticles(lens, origin, destination, time, window, arrivalGlow, particleFade, bodyHeight);
        }

        public float EndTime(Window window, float arrivalGlow, float particleFade)
        {
            float end = window.Arrival + arrivalGlow;
            float span = window.HiddenTime + particleFade;
            foreach (Particle particle in _particles)
                if (particle.Shape != 2)
                    end = Mathf.Max(end, window.Vanish + span * (particle.Delay + particle.Lifetime));
            return end;
        }

        private void AddShell(Renderer source)
        {
            var child = new GameObject("Return Emission") { hideFlags = HideFlags.DontSave, layer = source.gameObject.layer };
            child.transform.SetParent(source.transform, false);
            Renderer shell;
            if (source is SkinnedMeshRenderer skin && skin.sharedMesh)
            {
                _skinningSettings.Add(skin, skin.forceMatrixRecalculationPerRender);
                skin.forceMatrixRecalculationPerRender = true;
                var copy = child.AddComponent<SkinnedMeshRenderer>();
                copy.sharedMesh = skin.sharedMesh;
                copy.rootBone = skin.rootBone;
                copy.bones = skin.bones;
                copy.quality = skin.quality;
                copy.localBounds = skin.localBounds;
                copy.updateWhenOffscreen = true;
                copy.forceMatrixRecalculationPerRender = true;
                shell = copy;
            }
            else if (source is MeshRenderer && source.TryGetComponent(out MeshFilter filter) && filter.sharedMesh)
            {
                child.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
                shell = child.AddComponent<MeshRenderer>();
            }
            else
            {
                Release(child);
                return;
            }

            var materials = new Material[source.sharedMaterials.Length];
            for (int i = 0; i < materials.Length; i++)
                materials[i] = _bodyMaterial;
            shell.sharedMaterials = materials;
            ConfigureRenderer(shell);
            _shells.Add(shell);
        }

        private Renderer MakeQuad(string label)
        {
            var child = new GameObject(label) { hideFlags = HideFlags.DontSave };
            child.transform.SetParent(_root.transform);
            child.AddComponent<MeshFilter>().sharedMesh = _quad;
            var renderer = child.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = _particleMaterial;
            ConfigureRenderer(renderer);
            return renderer;
        }

        private static void ConfigureRenderer(Renderer renderer)
        {
            renderer.enabled = false;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
        }

        public void SampleAttackArc(Transform lens, Vector3 attackPosition, float time, float swing, float departure, float bodyHeight)
        {
            if (!_attackArc)
                return;
            float progress = Mathf.InverseLerp(swing, departure, time);
            float strength = time >= swing && time < departure ? Mathf.Pow(1f - progress, 2.2f) : 0f;
            Transform arc = _attackArc.transform;
            arc.SetPositionAndRotation(attackPosition + bodyHeight *
                (Vector3.up * 0.57f - lens.forward * 0.21f - lens.right * 0.34f),
                lens.rotation * Quaternion.Euler(0f, 0f, 12f));
            arc.localScale = new Vector3(1.48f, 0.54f, 1f) * bodyHeight;
            Draw(_attackArc, strength, 4, progress);
        }

        private void DrawParticles(Transform lens, Vector3 origin, Vector3 destination, float time, Window window,
            float arrivalGlow, float particleFade, float bodyHeight)
        {
            Vector3 delta = destination - origin;
            Vector3 across = Vector3.ProjectOnPlane(delta, lens.forward);
            across = across.sqrMagnitude > 0.001f ? across.normalized : lens.right;
            Vector3 side = Vector3.Cross(Vector3.up, delta.normalized);
            Quaternion streakRotation = Quaternion.LookRotation(lens.forward, Vector3.Cross(lens.forward, across));
            float transitAndFade = window.HiddenTime + particleFade;
            bool showWake = time >= window.Arrival && time < window.Arrival + arrivalGlow;

            foreach (Particle particle in _particles)
            {
                float start = window.Vanish + transitAndFade * particle.Delay;
                float age = (time - start) / (transitAndFade * particle.Lifetime);
                bool isWake = particle.Shape == 2;
                if (age < 0f || age >= 1f || (isWake && !showWake))
                {
                    particle.Renderer.enabled = false;
                    continue;
                }

                float travel = 1f - (1f - age) * (1f - age);
                float along = particle.Lane + travel * (particle.Shape == 1 ? 0.23f : 0.51f);
                if (particle.Shape == 0 && particle.Lane > 0.50f)
                    along = Mathf.LerpUnclamped(0.38f, 1.08f, particle.Lane + travel * 0.35f);
                Vector3 position = origin + delta * along + bodyHeight *
                    (Vector3.up * (particle.Height + particle.Drift * travel) + side * particle.Depth);
                float length = particle.Shape == 0 ? 0.25f : particle.Shape == 1 ? 0.042f : 1.08f;
                float width = particle.Shape == 0 ? 0.061f : particle.Shape == 1 ? 0.042f : 0.036f;
                Transform sprite = particle.Renderer.transform;
                sprite.SetPositionAndRotation(position, streakRotation * Quaternion.Euler(0, 0, particle.Drift * 62f));
                sprite.localScale = new Vector3(length * particle.Size * (1f - 0.54f * age), width * particle.Width, 1f) * bodyHeight;
                float fade = Mathf.Pow(1f - age, 1.65f);
                Draw(particle.Renderer, fade * (isWake ? 0.48f : 1f), particle.Shape);
            }
        }

        private void Draw(Renderer renderer, float opacity, int shape = 0, float phase = 0f)
        {
            renderer.enabled = opacity > 0.001f;
            if (!renderer.enabled)
                return;
            _properties.Clear();
            _properties.SetFloat(AmountId, opacity);
            _properties.SetFloat(ShapeId, shape);
            _properties.SetFloat(PhaseId, phase);
            _properties.SetFloat(SweepId, phase);
            renderer.SetPropertyBlock(_properties);
        }

        private static float Range(System.Random random, float min, float max)
        {
            return Mathf.Lerp(min, max, (float)random.NextDouble());
        }

        public void Dispose()
        {
            if (_particles == null)
                return;
            for (int i = 0; i < _modelRenderers.Length; i++)
                if (_modelRenderers[i])
                    _modelRenderers[i].forceRenderingOff = _originalVisibility[i];
            foreach (var entry in _skinningSettings)
                if (entry.Key)
                    entry.Key.forceMatrixRecalculationPerRender = entry.Value;
            _skinningSettings.Clear();
            foreach (Renderer shell in _shells)
                if (shell)
                    Release(shell.gameObject);
            foreach (Particle particle in _particles)
                if (particle.Renderer)
                    Release(particle.Renderer.gameObject);
            if (_footRing)
                Release(_footRing.gameObject);
            if (_attackArc)
                Release(_attackArc.gameObject);
            Release(_quad);
            Release(_root);
            _shells.Clear();
            _particles = null;
        }

        private static void Release(UnityEngine.Object item)
        {
            if (item is GameObject gameObject)
                gameObject.SetActive(false);
            if (Application.isPlaying)
                UnityEngine.Object.Destroy(item);
            else
                UnityEngine.Object.DestroyImmediate(item);
        }
    }
}
