using System.Collections.Generic;
using UnityEngine;

namespace CK.SemesterProject.Prototype
{
    // The stain system belongs to the same pooled hierarchy. No per-hit objects.
    [RequireComponent(typeof(ParticleSystem))]
    public sealed class BloodSurface : MonoBehaviour
    {
        [SerializeField] private ParticleSystem stains;
        [SerializeField, Range(0,1)] private float minUp = .6f;
        [SerializeField, Min(0)] private float lift = .004f;
        private readonly List<ParticleCollisionEvent> hits = new(32);
        private ParticleSystem source;

        private bool defaultCollision;

        private void Awake()
        {
            source = GetComponent<ParticleSystem>();
            defaultCollision = source.collision.enabled;
        }

        private void OnDisable()
        {
            if (!source) return;
            var collision = source.collision;
            if (collision.enabled != defaultCollision) collision.enabled = defaultCollision;
            hits.Clear();
        }

        private void OnParticleCollision(GameObject other)
        {
            if (!stains || !stains.gameObject.activeInHierarchy) return;
            int count = source.GetCollisionEvents(other, hits);
            for (int i = 0; i < count; i++)
            {
                var hit = hits[i];
                if (hit.normal.y < minUp) continue;
                var forward = Quaternion.FromToRotation(Vector3.forward, hit.normal);
                var spin = Quaternion.AngleAxis(Mathf.Repeat(hit.intersection.sqrMagnitude * 173,360),Vector3.forward);
                stains.Emit(new ParticleSystem.EmitParams {
                    position = hit.intersection + hit.normal * lift,
                    rotation3D = (forward * spin).eulerAngles
                }, 1);
            }
        }
    }
}
