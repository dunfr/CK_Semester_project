using System;
using System.Collections.Generic;
using CK.SemesterProject.LevelDesign;
using UnityEngine;
using UnityEngine.Rendering;

namespace CK.SemesterProject.Tutorial
{
    /// <summary>
    /// 전투에서 쓰러진 적의 퇴장 연출: 피격 모션 → 글리치(몸 깜빡임·띠 어긋남·블록 소멸)와 네모 파편 → 비활성화.
    /// 적 오브젝트에 잠시 붙었다가, 끝나면 적을 끄고 스스로 지운다. 도중에 적이 꺼지면 그 자리에서 원래대로 되돌린다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class EnemyDeathEffect : MonoBehaviour
    {
        [Serializable]
        public sealed class Settings
        {
            [Min(0f), Tooltip("피격 모션을 보여 주는 시간(초). 이 뒤에 글리치가 시작됩니다")]
            public float HitSeconds = 0.45f;
            [Min(0.05f), Tooltip("글리치로 사라지는 데 걸리는 시간(초)")]
            public float GlitchSeconds = 0.8f;
            [Tooltip("몸을 덮는 글리치 머티리얼(CK/VFX/Enemy Death Glitch). 비우면 연출 없이 바로 사라집니다")]
            public Material Glitch;
            [Tooltip("흩어지는 네모 파편 파티클 머티리얼. 비우면 파편을 만들지 않습니다")]
            public Material Shard;
            [Min(0), Tooltip("파편 개수")]
            public int ShardCount = 40;

            public bool IsAssigned => Glitch != null;
        }

        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int ProgressId = Shader.PropertyToID("_Progress");
        private static readonly int SeedId = Shader.PropertyToID("_Seed");
        // 글리치 모양(밀리는 띠·깜빡임)을 바꾸는 간격(초).
        private const float GlitchStepSeconds = 0.05f;

        private readonly List<Renderer> _shells = new List<Renderer>();
        private Renderer[] _bodyRenderers = Array.Empty<Renderer>();
        private bool[] _wasForcedOff = Array.Empty<bool>();
        private MaterialPropertyBlock _properties;
        private Settings _settings;
        private Color _color;
        private float _time;
        private int _step = -1;
        private bool _isGlitching;
        private bool _isPlaying;

        /// <summary>퇴장 연출이 진행 중인 적 수. 전투 종료는 이 값이 0이 될 때까지 기다린다.</summary>
        public static int PlayingCount { get; private set; }

        // 도메인 리로드 없이 플레이 모드에 다시 들어와도 지난 판의 수가 남지 않게 한다.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetCount()
        {
            PlayingCount = 0;
        }

        /// <summary>연출을 시작한다(이미 진행 중이면 그대로 둔다). 설정이 비었거나 적이 꺼져 있으면 false이며, 호출한 쪽이 바로 끈다.</summary>
        public static bool Play(GameObject enemy, Settings settings, Color color)
        {
            if (enemy == null || settings == null || !settings.IsAssigned || !enemy.activeInHierarchy)
            {
                return false;
            }
            if (enemy.TryGetComponent(out EnemyDeathEffect _))
            {
                return true;
            }
            var effect = enemy.AddComponent<EnemyDeathEffect>();
            effect._settings = settings;
            effect._color = color;
            effect._isPlaying = true;
            PlayingCount++;
            MonsterAnimationDriver driver = enemy.GetComponentInChildren<MonsterAnimationDriver>();
            if (driver == null || !driver.PlayHit())
            {
                effect._time = settings.HitSeconds;
            }
            return true;
        }

        /// <summary>진행 중인 연출을 끊고 적의 모습을 원래대로 되돌린다(전투를 빠져나갈 때).</summary>
        public static void Cancel(GameObject enemy)
        {
            if (enemy != null && enemy.TryGetComponent(out EnemyDeathEffect effect))
            {
                effect.Stop();
                Destroy(effect);
            }
        }

        private void Update()
        {
            if (!_isPlaying)
            {
                return;
            }
            _time += Time.deltaTime;
            float glitch = (_time - _settings.HitSeconds) / _settings.GlitchSeconds;
            if (glitch < 0f)
            {
                return;
            }
            if (!_isGlitching)
            {
                BeginGlitch();
            }
            if (glitch >= 1f)
            {
                Stop();
                gameObject.SetActive(false);
                Destroy(this);
                return;
            }
            int step = Mathf.FloorToInt(_time / GlitchStepSeconds);
            if (step != _step)
            {
                _step = step;
                // 원래 몸은 점점 자주 꺼지다가 절반이 지나면 껍질만 남는다.
                bool isBodyHidden = glitch > 0.5f || UnityEngine.Random.value < glitch * 1.6f;
                for (int i = 0; i < _bodyRenderers.Length; i++)
                {
                    if (_bodyRenderers[i] != null)
                    {
                        _bodyRenderers[i].forceRenderingOff = isBodyHidden || _wasForcedOff[i];
                    }
                }
            }
            _properties.SetColor(ColorId, _color);
            _properties.SetFloat(ProgressId, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.2f, 1f, glitch)));
            _properties.SetFloat(SeedId, _step);
            foreach (Renderer shell in _shells)
            {
                if (shell != null)
                {
                    shell.SetPropertyBlock(_properties);
                }
            }
        }

        private void OnDisable()
        {
            Stop();
        }

        private void BeginGlitch()
        {
            _isGlitching = true;
            _properties = new MaterialPropertyBlock();
            _bodyRenderers = GetComponentsInChildren<Renderer>();
            _wasForcedOff = new bool[_bodyRenderers.Length];
            var bounds = new Bounds(transform.position, Vector3.zero);
            for (int i = 0; i < _bodyRenderers.Length; i++)
            {
                Renderer body = _bodyRenderers[i];
                _wasForcedOff[i] = body.forceRenderingOff;
                if (body.enabled && !body.forceRenderingOff && (body is SkinnedMeshRenderer || body is MeshRenderer))
                {
                    bounds.Encapsulate(body.bounds);
                    AddShell(body);
                }
            }
            SpawnShards(bounds);
        }

        // 원래 몸과 같은 메시를 글리치 머티리얼로 한 겹 더 그린다(스킨 메시는 같은 뼈를 따라간다).
        private void AddShell(Renderer source)
        {
            var child = new GameObject("Death Glitch") { hideFlags = HideFlags.DontSave, layer = source.gameObject.layer };
            child.transform.SetParent(source.transform, false);
            Renderer shell;
            if (source is SkinnedMeshRenderer skin && skin.sharedMesh != null)
            {
                var copy = child.AddComponent<SkinnedMeshRenderer>();
                copy.sharedMesh = skin.sharedMesh;
                copy.rootBone = skin.rootBone;
                copy.bones = skin.bones;
                copy.localBounds = skin.localBounds;
                copy.updateWhenOffscreen = true;
                shell = copy;
            }
            else if (source.TryGetComponent(out MeshFilter filter) && filter.sharedMesh != null)
            {
                child.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
                shell = child.AddComponent<MeshRenderer>();
            }
            else
            {
                Destroy(child);
                return;
            }
            var materials = new Material[source.sharedMaterials.Length];
            for (int i = 0; i < materials.Length; i++)
            {
                materials[i] = _settings.Glitch;
            }
            shell.sharedMaterials = materials;
            shell.shadowCastingMode = ShadowCastingMode.Off;
            shell.receiveShadows = false;
            shell.lightProbeUsage = LightProbeUsage.Off;
            shell.reflectionProbeUsage = ReflectionProbeUsage.Off;
            _shells.Add(shell);
        }

        // 몸 범위에서 속성 색 네모 파편을 두 번 터뜨린다. 적과 따로 두어 적이 꺼진 뒤에도 흩어지다 사라진다.
        private void SpawnShards(Bounds bounds)
        {
            if (_settings.Shard == null || _settings.ShardCount <= 0)
            {
                return;
            }
            var go = new GameObject("Enemy Death Shards");
            go.transform.position = bounds.center;
            var particles = go.AddComponent<ParticleSystem>();
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = particles.main;
            main.duration = 0.5f;
            main.loop = false;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.9f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 2.6f);
            main.startSize3D = true;
            main.startSizeX = new ParticleSystem.MinMaxCurve(0.04f, 0.2f);
            main.startSizeY = new ParticleSystem.MinMaxCurve(0.02f, 0.06f);
            main.startSizeZ = 1f;
            main.startColor = new ParticleSystem.MinMaxGradient(_color, Color.white);
            main.gravityModifier = -0.12f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = _settings.ShardCount * 2;
            main.stopAction = ParticleSystemStopAction.Destroy;
            ParticleSystem.EmissionModule emission = particles.emission;
            emission.rateOverTime = 0f;
            short count = (short)Mathf.Min(_settings.ShardCount, short.MaxValue);
            emission.SetBursts(new[]
            {
                new ParticleSystem.Burst(0f, count),
                new ParticleSystem.Burst(_settings.GlitchSeconds * 0.5f, (short)(count / 2))
            });
            ParticleSystem.ShapeModule shape = particles.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = Vector3.Max(bounds.size, Vector3.one * 0.2f) * 0.8f;
            shape.randomDirectionAmount = 1f;
            ParticleSystem.SizeOverLifetimeModule size = particles.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0f));
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = _settings.Shard;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            particles.Play();
        }

        // 껍질을 지우고 원래 몸을 되돌린다. 여러 번 불려도 한 번만 처리한다.
        private void Stop()
        {
            if (!_isPlaying)
            {
                return;
            }
            _isPlaying = false;
            PlayingCount = Mathf.Max(0, PlayingCount - 1);
            for (int i = 0; i < _bodyRenderers.Length; i++)
            {
                if (_bodyRenderers[i] != null)
                {
                    _bodyRenderers[i].forceRenderingOff = _wasForcedOff[i];
                }
            }
            foreach (Renderer shell in _shells)
            {
                if (shell != null)
                {
                    Destroy(shell.gameObject);
                }
            }
            _shells.Clear();
        }
    }
}
