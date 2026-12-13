using UnityEngine;

namespace CK.SemesterProject.Prototype
{
    // Sample the same path for Timeline seeks, reverse scrubbing and pooled playback.
    [ExecuteAlways, RequireComponent(typeof(ParticleSystem))]
    public sealed class SonaSweep : MonoBehaviour
    {
        [SerializeField, HideInInspector] private Matrix4x4[] poses;
        [SerializeField, Min(1)] private float samplesPerSecond = 120;
        [SerializeField] private Transform bloodImpact;
        private ParticleSystem[] bloodLayers;
        private ParticleSystem.Particle[] drops;
        private Vector2 bloodFade;
        [SerializeField, Range(0.025f, .25f)] private float trailSeconds = .145f;
        [SerializeField, Range(.1f, 1.5f)] private float headWidth = 1;
        [SerializeField, Range(0, .7f)] private float fanDepth = .39f;
        [SerializeField, Range(.3f, 3)] private float taper = 1.15f;
        [SerializeField, Min(.1f)] private float maxLength = 4.4f;
        [SerializeField] private Vector3 heel = new(.065f,.392f,.006f);
        [SerializeField] private Vector3 belly = new(.312f,.36f,-.014f);
        [SerializeField] private Vector3 tip = new(.56f,.212f,-.031f);
        private const int Rows = 48, Columns = 8;
        private readonly Vector3[] positions = new Vector3[(Rows+1)*(Columns+1)];
        private ParticleSystem particles;
        private ParticleSystemRenderer target;
        private Mesh ribbon;
        private float lastTime = -1;

        private void OnEnable()
        {
            particles = GetComponent<ParticleSystem>();
            target = GetComponent<ParticleSystemRenderer>();
            if (bloodImpact && bloodLayers == null)
                bloodLayers = bloodImpact.GetComponentsInChildren<ParticleSystem>(true);
            // The arc's first descending alpha segment is the shared 24–28F fade.
            var keys = particles.colorOverLifetime.color.gradient?.alphaKeys;
            if (keys != null && keys.Length >= 4)
                bloodFade = new Vector2(keys[2].time, keys[3].time) * particles.main.startLifetime.constant;
            if (!ribbon)
            {
                ribbon = new Mesh { name = "Sona swept edge", hideFlags = HideFlags.HideAndDontSave };
                ribbon.MarkDynamic();
                var uv = new Vector2[positions.Length];
                var indices = new int[Rows*Columns*6];
                int k = 0;
                for (int i=0; i<=Rows; i++)
                for (int j=0; j<=Columns; j++)
                {
                    int a = i*(Columns+1)+j;
                    uv[a] = new Vector2((float)i/Rows, (float)j/Columns);
                    if (i==Rows || j==Columns) continue;
                    int b = a+Columns+1;
                    indices[k++]=a; indices[k++]=b; indices[k++]=a+1;
                    indices[k++]=b; indices[k++]=b+1; indices[k++]=a+1;
                }
                ribbon.vertices = positions;
                ribbon.uv = uv;
                ribbon.triangles = indices;
            }
            target.mesh = ribbon;
            lastTime = -1;
            Refresh();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.update += RefreshEditor;
#endif
        }

#if UNITY_EDITOR
        private void RefreshEditor()
        {
            if (!Application.isPlaying && this && isActiveAndEnabled) Refresh();
        }
#endif
        private void LateUpdate() => Refresh();
        private void OnValidate() => lastTime = -1;

        private void Refresh()
        {
            if (!particles || poses == null || poses.Length < 2 || !ribbon) return;
            float time = particles.time;
            if (time == lastTime) return;
            lastTime = time;
            FadeFirstBurst(time);
            float now = Mathf.Clamp(time*samplesPerSecond, 0, poses.Length-1);
            var inverse = Pose(now).inverse;
            float length = 0;
            Vector3 previous = Pose(now).MultiplyPoint3x4(belly);
            float span = Mathf.Min(now,trailSeconds*samplesPerSecond);
            for (int i=1; i<=Mathf.CeilToInt(span); i++)
            {
                float offset = Mathf.Min(i,span);
                Vector3 center = Pose(now-offset).MultiplyPoint3x4(belly);
                float step = Vector3.Distance(previous,center);
                if (length+step > maxLength)
                {
                    span = Mathf.Lerp(i-1,offset,(maxLength-length)/step);
                    break;
                }
                length += step;
                previous = center;
            }
            for (int i=0; i<=Rows; i++)
            {
                float u = (float)i/Rows;
                float sample = now-u*span;
                var relative = inverse * Pose(sample);
                float width = headWidth * Mathf.Pow(1-u,taper);
                for (int j=0; j<=Columns; j++)
                {
                    float across = (float)j/Columns;
                    float fan = Mathf.SmoothStep(0,1, u*8);
                    float v = .5f + (across-.5f)*width*(1-.63f*fan) + .22f*u;
                    Vector3 edge = Vector3.LerpUnclamped(heel,tip,v)
                        + (belly-(heel+tip)*.5f)*(4*v*(1-v));
                    // The blade can travel edge-on. Open the stroke toward the haft behind the socket.
                    edge.y += (across-.86f)*fanDepth*width*fan;
                    positions[i*(Columns+1)+j] = relative.MultiplyPoint3x4(edge)-heel;
                }
            }
            ribbon.vertices = positions;
            ribbon.RecalculateNormals();
            ribbon.RecalculateBounds();
        }

        private void FadeFirstBurst(float time)
        {
            if (bloodLayers == null || bloodFade.y <= bloodFade.x) return;
            float opacity = 1f - Mathf.InverseLerp(bloodFade.x, bloodFade.y, time);
            foreach (var layer in bloodLayers)
            {
                if (!layer || layer.particleCount == 0) continue;
                if (drops == null || drops.Length < layer.particleCount)
                    drops = new ParticleSystem.Particle[layer.main.maxParticles];
                int count = layer.GetParticles(drops);
                byte alpha = (byte)Mathf.RoundToInt(255f * layer.main.startColor.color.a * opacity);
                bool changed = false;
                for (int i = 0; i < count; i++)
                {
                    // A Timeline seek can leave both swings alive in the same renderer.
                    float age = drops[i].startLifetime - drops[i].remainingLifetime;
                    if (time - age >= bloodFade.y) continue;
                    Color32 color = drops[i].startColor;
                    if (color.a == alpha) continue;
                    color.a = alpha;
                    drops[i].startColor = color;
                    changed = true;
                }
                if (changed) layer.SetParticles(drops, count);
            }
        }

        private Matrix4x4 Pose(float index)
        {
            int i = Mathf.Min((int)index, poses.Length-2);
            Matrix4x4 value = default;
            for (int c=0;c<4;c++)
                value.SetColumn(c, Vector4.Lerp(poses[i].GetColumn(c), poses[i+1].GetColumn(c), index-i));
            return value;
        }

        private void OnDisable()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.update -= RefreshEditor;
#endif
            if (target && target.mesh == ribbon) target.mesh = null;
        }

        private void OnDestroy()
        {
            if (Application.isPlaying) Destroy(ribbon);
            else DestroyImmediate(ribbon);
        }
    }
}

