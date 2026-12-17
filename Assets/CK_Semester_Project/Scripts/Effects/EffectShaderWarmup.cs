using System.Collections;
using CK.SemesterProject.Tutorial;
using UnityEngine;
#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
#endif

namespace CK.SemesterProject.Effects
{
    // 처음 쓰는 셰이더는 에디터에서 컴파일이 끝날 때까지 청록색으로, 빌드에서는 그 프레임이 멈칫하며 그려진다.
    // 화면이 검게 가려진 씬 시작 직후 이펙트 사본을 카메라 앞에 몇 프레임 그려 미리 컴파일시키고 지운다.
    // 전투는 BattleFog가 안개를 켜서 같은 셰이더도 배리언트가 달라지므로 안개를 켠 상태로도 한 번 더 그린다.
    // 사본은 깨어나기 전에 렌더러·파티클·메시만 남기고 스크립트·카메라·타임라인·소리·충돌체를 지운다.
    [DisallowMultipleComponent]
    [AddComponentMenu("CK/이펙트 셰이더 워밍업")]
    public sealed class EffectShaderWarmup : MonoBehaviour
    {
#if UNITY_EDITOR
        private const int MaxReferenceDepth = 4;
#endif

        [SerializeField, Tooltip("미리 그릴 이펙트 프리팹 또는 씬에 꺼진 채 놓인 이펙트. 컴포넌트 메뉴 '씬 이펙트 모으기'로 채웁니다.")]
        private GameObject[] _effects = System.Array.Empty<GameObject>();
        [SerializeField, Min(0.1f), Tooltip("카메라 앞에 사본을 놓는 거리입니다. 단위: m")]
        private float _distance = 2f;
        [SerializeField, Min(1), Tooltip("사본을 그려 두는 프레임 수입니다.")]
        private int _renderFrames = 2;
        [SerializeField, Min(0f), Tooltip("파티클을 미리 진행시키는 시간입니다. 막 생긴 파티클은 크기가 0인 경우가 많습니다. 단위: 초")]
        private float _simulateSeconds = 0.2f;

        /// <summary>씬 시작 워밍업이 끝나지 않았으면 true. 메인 씬 로딩 화면이 이 값이 풀릴 때까지 남는다.</summary>
        public static bool IsRunning { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetState() => IsRunning = false;

        // 씬이 켜지는 순간 표시해야 로딩 화면이 Start보다 먼저 확인해도 기다린다. 꺼 둔 컴포넌트는 Start가 안 불리므로 제외.
        private void Awake() => IsRunning = enabled;

        // 필드(안개 꺼짐)와 전투(BattleFog 안개) 배리언트를 로딩 화면이 가리는 동안 함께 컴파일시킨다.
        // 캐시가 비어 있으면 수십 초 걸리므로, 전투 진입 전에 끝나도록 씬 시작에서 미리 요청한다.
        private IEnumerator Start()
        {
            Camera view = Camera.main;
            if (view == null || _effects.Length == 0)
            {
                IsRunning = false;
                yield break;
            }

            GameObject root = CreateCopies(view.transform);
            yield return RenderFrames();
            bool savedFog = RenderSettings.fog;
            FogMode savedFogMode = RenderSettings.fogMode;
            RenderSettings.fog = true;
            RenderSettings.fogMode = BattleFog.BattleFogMode;
            yield return RenderFrames();
            RenderSettings.fog = savedFog;
            RenderSettings.fogMode = savedFogMode;
            Destroy(root);
#if UNITY_EDITOR
            // 에디터는 셰이더를 비동기로 컴파일한다(사본을 지워도 요청은 계속 진행). 끝날 때까지 로딩 화면을 붙잡는다.
            while (ShaderUtil.anythingCompiling)
            {
                yield return null;
            }
#endif
            IsRunning = false;
        }

        private void OnDestroy() => IsRunning = false;

        private IEnumerator RenderFrames()
        {
            for (int i = 0; i < _renderFrames; i++)
            {
                yield return new WaitForEndOfFrame();
            }
        }

        private GameObject CreateCopies(Transform view)
        {
            // 꺼 둔 부모 아래에 만들어야 사본의 Awake·OnEnable이 불리기 전에 정리할 수 있다.
            var root = new GameObject(nameof(EffectShaderWarmup));
            root.SetActive(false);
            root.transform.SetPositionAndRotation(view.position + view.forward * _distance, view.rotation);
            foreach (GameObject effect in _effects)
            {
                if (effect == null)
                {
                    continue;
                }
                GameObject copy = Instantiate(effect, root.transform, false);
                copy.transform.localPosition = Vector3.zero;
                StripToRenderers(copy);
            }
            root.SetActive(true);

            foreach (ParticleSystem particle in root.GetComponentsInChildren<ParticleSystem>())
            {
                particle.Simulate(_simulateSeconds, false, true);
                if (particle.particleCount == 0)
                {
                    particle.Emit(1);
                }
            }
            return root;
        }

        private static void StripToRenderers(GameObject copy)
        {
            Transform[] nodes = copy.GetComponentsInChildren<Transform>(true);
            // 스크립트가 RequireComponent로 다른 컴포넌트를 붙잡고 있으므로 스크립트를 먼저 지운다.
            foreach (Transform node in nodes)
            {
                node.gameObject.SetActive(true);
                DestroyComponents(node.GetComponents<MonoBehaviour>());
            }
            foreach (Transform node in nodes)
            {
                DestroyComponents(node.GetComponents<Component>());
            }
            foreach (Renderer renderer in copy.GetComponentsInChildren<Renderer>(true))
            {
                renderer.enabled = true;
                // 가림막 뒤에서도 그리기 호출이 나가야 셰이더가 컴파일된다.
                renderer.allowOcclusionWhenDynamic = false;
            }
        }

        private static void DestroyComponents(Component[] components)
        {
            // 뒤에 붙은 컴포넌트가 앞의 것을 요구하는 경우가 많아 뒤에서부터 지운다.
            for (int i = components.Length - 1; i >= 0; i--)
            {
                Component component = components[i];
                bool isRenderPart = component is Transform || component is Renderer || component is MeshFilter || component is ParticleSystem;
                if (component != null && !isRenderPart)
                {
                    DestroyImmediate(component);
                }
            }
        }

#if UNITY_EDITOR
        // 씬 컴포넌트가 가리키는 프리팹·스킬 에셋을 따라가며 파티클이 든 프리팹과 씬에 꺼진 채 놓인 이펙트를 모은다.
        // 스킬이나 이펙트를 추가하면 다시 실행한다.
        [ContextMenu("씬 이펙트 모으기")]
        private void CollectSceneEffects()
        {
            var effects = new List<GameObject>();
            var visited = new HashSet<Object>();
            foreach (Component component in FindObjectsByType<Component>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (component != null && component != this && component.gameObject.scene == gameObject.scene)
                {
                    CollectReferencedEffects(component, effects, visited, 0);
                }
            }
            foreach (ParticleSystem particle in FindObjectsByType<ParticleSystem>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                GameObject hiddenRoot = FindTopInactive(particle.transform);
                if (hiddenRoot != null && hiddenRoot.scene == gameObject.scene && !effects.Contains(hiddenRoot))
                {
                    effects.Add(hiddenRoot);
                }
            }
            Undo.RecordObject(this, "씬 이펙트 모으기");
            _effects = effects.ToArray();
            EditorUtility.SetDirty(this);
            Debug.Log($"{nameof(EffectShaderWarmup)}: 이펙트 {_effects.Length}개를 모았습니다.", this);
        }

        private static void CollectReferencedEffects(Object owner, List<GameObject> effects, HashSet<Object> visited, int depth)
        {
            SerializedProperty property = new SerializedObject(owner).GetIterator();
            while (property.NextVisible(true))
            {
                if (property.propertyType != SerializedPropertyType.ObjectReference)
                {
                    continue;
                }
                Object value = property.objectReferenceValue;
                if (value == null || !EditorUtility.IsPersistent(value) || depth >= MaxReferenceDepth)
                {
                    continue;
                }
                GameObject referenced = value as GameObject ?? (value as Component)?.gameObject;
                if (referenced == null)
                {
                    // 스킬 시퀀스·타임라인 같은 에셋 안에 이펙트 프리팹이 들어 있다.
                    if (value is ScriptableObject && visited.Add(value))
                    {
                        CollectReferencedEffects(value, effects, visited, depth + 1);
                    }
                    continue;
                }
                GameObject prefab = referenced.transform.root.gameObject;
                if (!visited.Add(prefab))
                {
                    continue;
                }
                if (prefab.GetComponentInChildren<ParticleSystem>(true) != null)
                {
                    effects.Add(prefab);
                }
                // 스크립트뿐 아니라 PlayableDirector의 타임라인이 생성하는 프리팹도 따라간다.
                foreach (Behaviour behaviour in prefab.GetComponentsInChildren<Behaviour>(true))
                {
                    if (behaviour != null)
                    {
                        CollectReferencedEffects(behaviour, effects, visited, depth + 1);
                    }
                }
            }
        }

        private static GameObject FindTopInactive(Transform node)
        {
            GameObject top = null;
            for (; node != null; node = node.parent)
            {
                if (!node.gameObject.activeSelf)
                {
                    top = node.gameObject;
                }
            }
            return top;
        }
#endif
    }
}
