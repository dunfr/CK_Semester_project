using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Pool;

namespace CK.SemesterProject.Prototype
{
    // Keep this on the pool owner. Timeline drives its own instance of the same prefab.
    public sealed class SonaSlashPool : MonoBehaviour
    {
        [SerializeField] private ParticleSystem prefab;
        [SerializeField, Min(1)] private int capacity = 4;
        private readonly List<ParticleSystem> playing = new();
        private ObjectPool<ParticleSystem> pool;
        private readonly List<ParticleSystemRenderer> renderers = new();
        private MaterialPropertyBlock properties;
        private static readonly int Tint = Shader.PropertyToID("_ImpactTint");

        private void Awake()
        {
            pool = new ObjectPool<ParticleSystem>(
                () => Instantiate(prefab, transform, false),
                actionOnRelease: ReturnToPool,
                actionOnDestroy: effect => { if (effect) Destroy(effect.gameObject); },
                defaultCapacity: capacity, maxSize: capacity);
        }

        public void Play(Transform socket)
        {
            if (!isActiveAndEnabled || !socket || !prefab) return;
            var effect = pool.Get();
            effect.transform.SetParent(socket, false);
            effect.transform.SetLocalPositionAndRotation(prefab.transform.localPosition, prefab.transform.localRotation);
            effect.transform.localScale = prefab.transform.localScale;
            StartEffect(effect);
        }

        // Local +Z is the emission axis. Rotation supplies the roll and fallback direction.
        public ParticleSystem PlayAt(Vector3 position, Quaternion rotation, Vector3 direction,
            float scale = 1f, Color? tint = null)
        {
            if (!isActiveAndEnabled || !prefab || scale <= 0) return null;
            var effect = pool.Get();
            effect.transform.SetParent(null, false);
            if (direction.sqrMagnitude > .000001f)
                rotation = Quaternion.FromToRotation(rotation * Vector3.forward, direction.normalized) * rotation;
            effect.transform.SetPositionAndRotation(position, rotation);
            effect.transform.localScale = prefab.transform.localScale * scale;
            if (tint.HasValue)
            {
                properties ??= new MaterialPropertyBlock();
                properties.SetColor(Tint, tint.Value);
                SetProperties(effect, properties);
            }
            StartEffect(effect);
            return effect;
        }

        private void SetProperties(ParticleSystem effect, MaterialPropertyBlock block)
        {
            effect.GetComponentsInChildren(true, renderers);
            foreach (var renderer in renderers) renderer.SetPropertyBlock(block);
            renderers.Clear();
        }

        public void Recall(ParticleSystem effect)
        {
            if (effect && playing.Remove(effect)) pool.Release(effect);
        }

        private void StartEffect(ParticleSystem effect)
        {
            effect.gameObject.SetActive(true);
            effect.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            effect.Play(true);
            playing.Add(effect);
        }

        private void ReturnToPool(ParticleSystem effect)
        {
            effect.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            effect.gameObject.SetActive(false);
            SetProperties(effect, null);
            effect.transform.SetParent(transform, false);
            effect.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            effect.transform.localScale = Vector3.one;
        }

        private void LateUpdate()
        {
            for (int i = playing.Count - 1; i >= 0; --i)
            {
                var effect = playing[i];
                if (effect && effect.gameObject.activeInHierarchy && effect.IsAlive(true)) continue;
                if (effect) pool.Release(effect);
                playing.RemoveAt(i);
            }
        }

        private void OnDisable()
        {
            foreach (var effect in playing)
                if (effect) pool.Release(effect);
            playing.Clear();
        }

        private void OnDestroy() => pool?.Dispose();
    }
}
