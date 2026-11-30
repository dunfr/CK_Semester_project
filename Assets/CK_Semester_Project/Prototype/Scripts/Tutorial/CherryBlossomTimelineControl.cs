using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace CK.SemesterProject.Tutorial
{
    // The imported effect uses coroutines. This adapter samples the same sequence
    // from clip time so Control Tracks can pause, replay and scrub backwards.
    public sealed class CherryBlossomTimelineControl : MonoBehaviour, ITimeControl, IPropertyPreview
    {
        [SerializeField] private Renderer outerRing, midRing, centerRing;
        [SerializeField] private Transform circleRoot;
        [SerializeField] private GameObject coreGlow, beamRoot;
        [SerializeField] private Renderer beamCoreRenderer, beamGlowRenderer;
        [SerializeField] private ParticleSystem risingStreaks, sparks, trail01, trail02, trail03, shockwave;
        [SerializeField] private ParticleSystem cherryPetals, cherryPetalAccent;
        [SerializeField] private ParticleSystem[] additionalCherryPetals = System.Array.Empty<ParticleSystem>();
        [SerializeField] private float circleStartScale = .1f, circleFinalScale = 1f;
        [SerializeField] private float circleScaleInTime = .24f, circleFadeInTime = .18f;
        [Tooltip("Source time for the circle reveal. A negative value uses the original appearance timing.")]
        [SerializeField] private float circleRevealStart = -1f;
        [SerializeField, Min(.01f)] private float circleRevealDuration = .15f;
        [SerializeField] private float startDelay = .5f, activeTime = 4f, circleFadeOutTime = .6f;
        [SerializeField] private float beamFadeInTime = .25f, beamFadeOutTime = .35f;
        [SerializeField] private float beamCoreAlpha = 1f, beamGlowAlpha = .2f;
        [SerializeField] private Transform outerPivot, midPivot, centerPivot;
        [SerializeField] private float outerSpeed = -7f, midSpeed = 11f, centerSpeed = 1.5f;
        [SerializeField, Min(0f)] private float clockwiseRevealRotationMultiplier = 1f;
        [SerializeField, Min(0f)] private float clockwiseRevealRotationDuration;
        [System.NonSerialized] private Quaternion _outerRotation, _midRotation, _centerRotation;
        [System.NonSerialized] private ParticleSystem[] _particles;
        [System.NonSerialized] private ParticleSystem.Particle[] _petalBuffer;
        [System.NonSerialized] private MaterialPropertyBlock _properties;
        private static readonly int Alpha = Shader.PropertyToID("_Alpha");

        private void Initialize()
        {
            if (_particles != null && _properties != null) return;
            _particles = GetComponentsInChildren<ParticleSystem>(true);
            _properties = new MaterialPropertyBlock();
            _outerRotation = InitialRotation(outerPivot);
            _midRotation = InitialRotation(midPivot);
            _centerRotation = InitialRotation(centerPivot);
        }

        private static Quaternion InitialRotation(Transform pivot)
        {
            if (pivot == null) return Quaternion.identity;
#if UNITY_EDITOR
            var original = UnityEditor.PrefabUtility.GetCorrespondingObjectFromSource(pivot);
            if (original != null) return original.localRotation;
#endif
            return pivot.localRotation;
        }

        public void OnControlTimeStart()
        {
            Initialize();
            for (int i = 0; i < _particles.Length; i++)
            {
                _particles[i].Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                _particles[i].useAutoRandomSeed = false;
                _particles[i].randomSeed = (uint)(1701 + i);
            }
        }

        public void GatherProperties(PlayableDirector director, IPropertyCollector driver)
        {
            foreach (var node in GetComponentsInChildren<Transform>(true))
            {
                driver.AddFromComponent(node.gameObject, node);
                driver.AddFromName(node.gameObject, "m_IsActive");
            }
            foreach (var ps in GetComponentsInChildren<ParticleSystem>(true))
            {
                driver.AddFromName<ParticleSystem>(ps.gameObject, "randomSeed");
                driver.AddFromName<ParticleSystem>(ps.gameObject, "autoRandomSeed");
            }
        }
        // Pausing also calls this callback; preserve the sampled frame.
        // ControlPlayableAsset handles visibility when the clip ends.
        public void OnControlTimeStop() { }

        public void SetTime(double time)
        {
            Initialize();
            float t = Mathf.Max(0f, (float)time);
            float appear = startDelay + .12f;
            float coreStart = appear + circleScaleInTime;
            float beamStart = coreStart + .1f;
            float streakStart = beamStart + beamFadeInTime;
            float sparksStart = streakStart + .05f;
            float trailsStart = sparksStart + .05f;
            float trailsEnd = trailsStart + activeTime;
            float beamEnd = trailsEnd + .3f;
            float circleEnd = beamEnd + beamFadeOutTime;
            bool useReveal = circleRevealStart >= 0f;
            float revealStart = useReveal ? circleRevealStart : appear;
            float scaleDuration = useReveal ? circleRevealDuration : circleScaleInTime;
            float fadeDuration = useReveal ? Mathf.Min(circleFadeInTime, scaleDuration) : circleFadeInTime;
            float fadeIn = Smooth((t - revealStart) / Mathf.Max(.001f, fadeDuration));
            if (useReveal && t >= revealStart) fadeIn = Mathf.Lerp(.35f, 1f, fadeIn);
            float alpha = fadeIn * (1f - Smooth((t - circleEnd) / Mathf.Max(.001f, circleFadeOutTime)));
            float scaleT = Mathf.Clamp01((t - revealStart) / Mathf.Max(.001f, scaleDuration));
            scaleT = scaleT * scaleT * scaleT * (scaleT * (scaleT * 6f - 15f) + 10f);
            if (circleRoot != null) circleRoot.localScale = Vector3.one * Mathf.Lerp(circleStartScale, circleFinalScale, scaleT);
            SetAlpha(outerRing, alpha); SetAlpha(midRing, alpha); SetAlpha(centerRing, alpha);
            if (coreGlow != null) coreGlow.SetActive(t >= coreStart && t < circleEnd + circleFadeOutTime);
            if (beamRoot != null) beamRoot.SetActive(t >= beamStart && t < circleEnd);
            float beam = Smooth((t - beamStart) / Mathf.Max(.001f, beamFadeInTime))
                * (1f - Smooth((t - beamEnd) / Mathf.Max(.001f, beamFadeOutTime)));
            SetAlpha(beamCoreRenderer, beam * beamCoreAlpha);
            SetAlpha(beamGlowRenderer, beam * beamGlowAlpha);
            // Integrate the reveal-only boost so the rings never jump when it ends or Timeline scrubs.
            float clockwiseTime = t + Mathf.Clamp(t - revealStart, 0f, clockwiseRevealRotationDuration)
                * (clockwiseRevealRotationMultiplier - 1f);
            Rotate(outerPivot, _outerRotation, outerSpeed, outerSpeed > 0f ? clockwiseTime : t);
            Rotate(midPivot, _midRotation, midSpeed, midSpeed > 0f ? clockwiseTime : t);
            Rotate(centerPivot, _centerRotation, centerSpeed, centerSpeed > 0f ? clockwiseTime : t);
            foreach (var ps in _particles)
            {
                float begin = 0f, end = float.PositiveInfinity;
                bool isPetalSystem = ps == cherryPetals || ps == cherryPetalAccent
                    || System.Array.IndexOf(additionalCherryPetals, ps) >= 0;
                if (isPetalSystem) begin = revealStart;
                else if (ps == shockwave) begin = startDelay;
                else if (ps == risingStreaks) { begin = streakStart; end = trailsEnd + .2f; }
                else if (ps == sparks) { begin = sparksStart; end = trailsEnd + .1f; }
                else if (ps == trail01 || ps == trail02 || ps == trail03) { begin = trailsStart; end = trailsEnd; }
                SampleParticle(ps, t, begin, end);
                if (isPetalSystem) KeepPetalsInsideCircle(ps);
            }
        }

        private void KeepPetalsInsideCircle(ParticleSystem system)
        {
            if (outerRing == null || system.particleCount == 0) return;

            // The outer ring is a horizontal quad. Its local XY axes span the
            // circle, and local Z is height above it.
            Bounds bounds = outerRing.localBounds;
            Transform ring = outerRing.transform;
            Matrix4x4 ringToWorld = ring.localToWorldMatrix;
            float radiusX = bounds.extents.x;
            float radiusY = bounds.extents.y;
            float worldRadius = Mathf.Min(
                ringToWorld.MultiplyVector(Vector3.right * radiusX).magnitude,
                ringToWorld.MultiplyVector(Vector3.up * radiusY).magnitude);
            if (worldRadius <= .0001f) return;

            var main = system.main;
            Transform simulationTransform = main.simulationSpace == ParticleSystemSimulationSpace.Custom
                ? main.customSimulationSpace
                : main.simulationSpace == ParticleSystemSimulationSpace.Local ? system.transform : null;
            Matrix4x4 particleToRing = ring.worldToLocalMatrix;
            if (simulationTransform != null) particleToRing *= simulationTransform.localToWorldMatrix;
            Matrix4x4 ringToParticle = particleToRing.inverse;

            Vector3 particleScale = main.scalingMode == ParticleSystemScalingMode.Hierarchy
                ? system.transform.lossyScale
                : main.scalingMode == ParticleSystemScalingMode.Local ? system.transform.localScale : Vector3.one;
            float sizeScale = Mathf.Max(Mathf.Abs(particleScale.x), Mathf.Abs(particleScale.y), Mathf.Abs(particleScale.z));
            if (_petalBuffer == null || _petalBuffer.Length < system.particleCount)
                _petalBuffer = new ParticleSystem.Particle[main.maxParticles];

            int count = system.GetParticles(_petalBuffer);
            bool changed = false;
            for (int i = 0; i < count; i++)
            {
                ref var petal = ref _petalBuffer[i];
                Vector3 local = particleToRing.MultiplyPoint3x4(petal.position) - bounds.center;
                float radialDistance = new Vector2(local.x / radiusX, local.y / radiusY).magnitude;
                // Leave room for the edge of the billboard, then retain its angle and height.
                float margin = petal.GetCurrentSize(system) * sizeScale * .7071068f / worldRadius;
                float limit = Mathf.Max(0f, .99f - margin);
                if (radialDistance <= limit) continue;

                float factor = limit / radialDistance;
                local.x *= factor;
                local.y *= factor;
                petal.position = ringToParticle.MultiplyPoint3x4(local + bounds.center);
                changed = true;
            }
            if (changed) system.SetParticles(_petalBuffer, count);
        }

        private static float Smooth(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }
        private void SetAlpha(Renderer target, float value)
        {
            if (target == null) return;
            target.GetPropertyBlock(_properties);
            _properties.SetFloat(Alpha, value);
            target.SetPropertyBlock(_properties);
        }
        private static void Rotate(Transform pivot, Quaternion initial, float speed, float time)
        {
            if (pivot != null) pivot.localRotation = initial * Quaternion.AngleAxis(speed * time, Vector3.up);
        }
        private static void SampleParticle(ParticleSystem ps, float time, float begin, float end)
        {
            ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (time < begin) return;
            ps.Simulate(Mathf.Min(time, end) - begin, false, true, true);
            if (time > end)
            {
                ps.Stop(false, ParticleSystemStopBehavior.StopEmitting);
                ps.Simulate(time - end, false, false, true);
            }
            ps.Pause(false);
        }
    }
}
