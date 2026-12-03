using System.Collections.Generic;
using System.Linq;
using CK.SemesterProject.Tutorial;
using Unity.Cinemachine;
using UnityEditor;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace CK.SemesterProject.Editor
{
    /// <summary>
    /// 편집 프리뷰(프리팹 인스턴스)에서 사용자가 바꾼 내용만 골라 원본 프리팹에 반영한다.
    /// 카메라 추적과 타임라인 재생이 덮어쓰는 값, 프리뷰 보조 오브젝트는 저장하지 않는다.
    /// </summary>
    internal static class TutorialSlashPreviewChanges
    {
        private static readonly string[] DrivenPose =
            { "m_LocalPosition", "m_LocalRotation", "m_LocalEulerAnglesHint" };

        internal static List<string> Describe(GameObject rig, string prefabPath,
            System.Func<Object, string, bool> isPreviewValue = null)
        {
            var changes = new List<string>();
            if (rig == null)
            {
                return changes;
            }

            foreach (var removed in PrefabUtility.GetRemovedGameObjects(rig))
            {
                changes.Add("오브젝트 삭제: " + removed.assetGameObject.name);
            }
            foreach (var removed in PrefabUtility.GetRemovedComponents(rig))
            {
                changes.Add($"컴포넌트 삭제: {removed.assetComponent.GetType().Name} ({removed.assetComponent.name})");
            }
            foreach (var added in FindAddedGameObjects(rig))
            {
                changes.Add("오브젝트 추가: " + GetPath(rig, added.instanceGameObject.transform));
            }
            foreach (var added in PrefabUtility.GetAddedComponents(rig))
            {
                Component component = added.instanceComponent;
                if (component != null && !IsPreviewOnly(rig, component.gameObject))
                {
                    changes.Add($"컴포넌트 추가: {component.GetType().Name} ({GetPath(rig, component.transform)})");
                }
            }

            var driven = FindDrivenProperties(rig);
            foreach (var (target, properties) in FindEditedProperties(rig, driven, isPreviewValue))
            {
                Transform transform = target is Component component ? component.transform : ((GameObject)target).transform;
                changes.Add($"값 수정: {target.GetType().Name} ({GetPath(rig, transform)}) {properties.Count}개");
            }

            var director = rig.GetComponent<PlayableDirector>();
            if (director == null)
            {
                return changes;
            }
            if (FindExposedReferences(director).prefabOverride)
            {
                changes.Add("타임라인 클립 대상 연결 변경");
            }
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath).GetComponent<PlayableDirector>();
            foreach (var (track, binding) in FindEditedBindings(rig, source, prefabPath))
            {
                changes.Add("타임라인 트랙 바인딩 변경: " + track.name);
            }
            return changes;
        }

        internal static void Apply(GameObject rig, string prefabPath,
            System.Func<Object, string, bool> isPreviewValue = null)
        {
            // 프리팹을 저장하면 인스턴스 루트의 이름과 플래그가 에셋 값으로 돌아갈 수 있다.
            // 플래그가 풀리면 프리뷰가 씬에 저장되고, 이름이 바뀌면 재컴파일 뒤에 프리뷰를 찾지 못한다.
            HideFlags flags = rig.hideFlags;
            string name = rig.name;
            try
            {
                ApplyChanges(rig, prefabPath, isPreviewValue);
            }
            finally
            {
                rig.hideFlags = flags;
                rig.name = name;
            }
        }

        private static void ApplyChanges(GameObject rig, string prefabPath,
            System.Func<Object, string, bool> isPreviewValue)
        {
            foreach (var removed in PrefabUtility.GetRemovedGameObjects(rig))
            {
                removed.Apply(prefabPath, InteractionMode.AutomatedAction);
            }
            foreach (var removed in PrefabUtility.GetRemovedComponents(rig))
            {
                removed.Apply(prefabPath, InteractionMode.AutomatedAction);
            }
            foreach (var added in FindAddedGameObjects(rig))
            {
                added.Apply(prefabPath, InteractionMode.AutomatedAction);
            }
            foreach (var added in PrefabUtility.GetAddedComponents(rig))
            {
                if (added.instanceComponent != null && !IsPreviewOnly(rig, added.instanceComponent.gameObject))
                {
                    added.Apply(prefabPath, InteractionMode.AutomatedAction);
                }
            }

            var driven = FindDrivenProperties(rig);
            foreach (var (target, properties) in FindEditedProperties(rig, driven, isPreviewValue))
            {
                // 프리뷰가 덮어쓴 값이 섞일 수 있으므로 사용자가 바꾼 속성만 하나씩 반영한다.
                foreach (string path in properties)
                {
                    using var serialized = new SerializedObject(target);
                    SerializedProperty property = serialized.FindProperty(path);
                    if (property != null && property.prefabOverride)
                    {
                        PrefabUtility.ApplyPropertyOverride(property, prefabPath, InteractionMode.AutomatedAction);
                    }
                }
            }

            // 추가한 오브젝트가 프리팹에 먼저 들어가야 그 오브젝트를 가리키는 연결을 저장할 수 있다.
            var director = rig.GetComponent<PlayableDirector>();
            if (director == null)
            {
                return;
            }
            SerializedProperty references = FindExposedReferences(director);
            if (references.prefabOverride)
            {
                PrefabUtility.ApplyPropertyOverride(references, prefabPath, InteractionMode.AutomatedAction);
            }

            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            var source = asset.GetComponent<PlayableDirector>();
            var bindings = FindEditedBindings(rig, source, prefabPath).Where(item => item.binding != null).ToList();
            if (bindings.Count > 0)
            {
                foreach (var (track, binding) in bindings)
                {
                    source.SetGenericBinding(track, binding);
                }
                EditorUtility.SetDirty(source);
                PrefabUtility.SavePrefabAsset(asset);
            }

            if (director.playableAsset != null)
            {
                AssetDatabase.SaveAssetIfDirty(director.playableAsset);
            }
        }

        private static List<UnityEditor.SceneManagement.AddedGameObject> FindAddedGameObjects(GameObject rig)
        {
            // 루트에 DontSave 플래그가 있으면 Unity가 추가된 오브젝트를 알려주지 않아 조회하는 동안만 해제한다.
            HideFlags flags = rig.hideFlags;
            rig.hideFlags = HideFlags.None;
            try
            {
                return PrefabUtility.GetAddedGameObjects(rig)
                    .Where(added => !IsPreviewOnly(rig, added.instanceGameObject))
                    .ToList();
            }
            finally
            {
                rig.hideFlags = flags;
            }
        }

        private static SerializedProperty FindExposedReferences(PlayableDirector director)
        {
            return new SerializedObject(director).FindProperty("m_ExposedReferences");
        }

        private static bool IsPreviewOnly(GameObject rig, GameObject target)
        {
            for (Transform item = target.transform; item != null && item.gameObject != rig; item = item.parent)
            {
                if ((item.gameObject.hideFlags & HideFlags.DontSaveInEditor) != 0)
                {
                    return true;
                }
            }
            return false;
        }

        private static string GetPath(GameObject rig, Transform target)
        {
            return target == rig.transform ? rig.name : AnimationUtility.CalculateTransformPath(target, rig.transform);
        }

        private static List<(Object target, List<string> properties)> FindEditedProperties(
            GameObject rig, Dictionary<Object, HashSet<string>> driven, System.Func<Object, string, bool> isPreviewValue)
        {
            var result = new List<(Object, List<string>)>();
            foreach (var objectOverride in PrefabUtility.GetObjectOverrides(rig, false))
            {
                Object target = objectOverride.instanceObject;
                // 루트의 이름·위치·회전과 Director 설정은 프리뷰용 값이다. Director 연결은 따로 저장한다.
                if (target == null || target == rig || target is PlayableDirector)
                {
                    continue;
                }
                GameObject owner = target is Component component ? component.gameObject : target as GameObject;
                if (owner == null || IsPreviewOnly(rig, owner))
                {
                    continue;
                }

                driven.TryGetValue(target, out HashSet<string> excluded);
                var properties = new List<string>();
                using var serialized = new SerializedObject(target);
                SerializedProperty property = serialized.GetIterator();
                bool enterChildren = true;
                while (property.Next(enterChildren))
                {
                    enterChildren = property.propertyType == SerializedPropertyType.Generic;
                    // 루트 Transform에서는 크기만 프리팹에 저장할 수 있는 값이다.
                    if (!enterChildren && property.prefabOverride && !IsDriven(excluded, property.propertyPath)
                        && (target != rig.transform || property.propertyPath == "m_LocalScale")
                        && (isPreviewValue == null || !isPreviewValue(target, property.propertyPath)))
                    {
                        properties.Add(property.propertyPath);
                    }
                }
                if (properties.Count > 0)
                {
                    result.Add((target, properties));
                }
            }
            return result;
        }

        private static bool IsDriven(HashSet<string> excluded, string path)
        {
            return excluded != null
                && excluded.Any(item => path == item || path.StartsWith(item + ".", System.StringComparison.Ordinal));
        }

        private static Dictionary<Object, HashSet<string>> FindDrivenProperties(GameObject rig)
        {
            var driven = new Dictionary<Object, HashSet<string>>();
            void Add(Object target, params string[] paths)
            {
                if (target == null)
                {
                    return;
                }
                if (!driven.TryGetValue(target, out HashSet<string> set))
                {
                    driven[target] = set = new HashSet<string>();
                }
                set.UnionWith(paths);
            }

            // 프리뷰가 매 프레임 쓰는 추적 카메라 값.
            var shot = rig.GetComponentInChildren<CinemachineCamera>(true);
            if (shot != null)
            {
                Add(shot, "Lens");
                Add(shot.transform, DrivenPose);
            }

            var director = rig.GetComponent<PlayableDirector>();
            if (director == null || director.playableAsset is not TimelineAsset timeline)
            {
                return driven;
            }
            if (director.GetReferenceValue(new PropertyName(SwordSparksBinding.ReferenceName), out _) is GameObject swordSparks)
            {
                Add(swordSparks.transform, DrivenPose);
                Add(swordSparks.transform, "m_LocalScale");
            }
            foreach (TrackAsset track in timeline.GetOutputTracks())
            {
                if (track is ControlTrack)
                {
                    foreach (TimelineClip clip in track.GetClips())
                    {
                        var control = (ControlPlayableAsset)clip.asset;
                        GameObject effect = control.sourceGameObject.Resolve(director);
                        if (effect == null)
                        {
                            continue;
                        }
                        // Control Track은 대상의 활성 상태와 파티클 시드를 재생 중에 덮어쓴다.
                        if (control.active)
                        {
                            Add(effect, "m_IsActive");
                        }
                        if (control.updateParticle)
                        {
                            foreach (var particle in effect.GetComponentsInChildren<ParticleSystem>(true))
                            {
                                Add(particle, "randomSeed", "autoRandomSeed");
                            }
                        }
                    }
                }
                else if (track is AnimationTrack animationTrack)
                {
                    Object binding = director.GetGenericBinding(track);
                    GameObject root = binding is Animator animator ? animator.gameObject : binding as GameObject;
                    if (root == null)
                    {
                        continue;
                    }
                    // 트랙 오프셋 때문에 바인딩 루트의 위치와 회전은 키가 없어도 덮어쓴다.
                    Add(root.transform, DrivenPose);
                    var clips = animationTrack.GetClips()
                        .Select(clip => ((AnimationPlayableAsset)clip.asset).clip)
                        .Append(animationTrack.infiniteClip);
                    foreach (AnimationClip clip in clips.Where(clip => clip != null))
                    {
                        foreach (EditorCurveBinding curve in AnimationUtility.GetCurveBindings(clip))
                        {
                            Transform animated = string.IsNullOrEmpty(curve.path) ? root.transform : root.transform.Find(curve.path);
                            if (animated == null || curve.type != typeof(Transform))
                            {
                                continue;
                            }
                            if (curve.propertyName.StartsWith("m_LocalScale", System.StringComparison.Ordinal))
                            {
                                Add(animated, "m_LocalScale");
                            }
                            else
                            {
                                Add(animated, DrivenPose);
                            }
                        }
                    }
                }
            }
            return driven;
        }

        private static IEnumerable<(TrackAsset track, Object binding)> FindEditedBindings(
            GameObject rig, PlayableDirector source, string prefabPath)
        {
            var director = rig.GetComponent<PlayableDirector>();
            if (director.playableAsset is not TimelineAsset timeline)
            {
                yield break;
            }
            foreach (TrackAsset track in timeline.GetOutputTracks())
            {
                Object binding = director.GetGenericBinding(track);
                GameObject owner = binding is Component component ? component.gameObject : binding as GameObject;
                if (owner == null || !owner.transform.IsChildOf(rig.transform) || IsPreviewOnly(rig, owner))
                {
                    continue;
                }
                Object original = PrefabUtility.GetCorrespondingObjectFromSourceAtPath(binding, prefabPath);
                if (original == null || source.GetGenericBinding(track) != original)
                {
                    yield return (track, original);
                }
            }
        }
    }
}
