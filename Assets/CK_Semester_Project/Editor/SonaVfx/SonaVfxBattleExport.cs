using System;
using System.Collections.Generic;
using System.Linq;
using CK.SemesterProject.Tutorial;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;
using Object = UnityEngine.Object;

namespace CK.SemesterProject.EditorTools
{
    internal static class SonaVfxBattleExport
    {
        internal const string PrefabPath = SonaVfxWorkbench.Root + "/SonaAttackVfx.prefab";

        private static readonly HashSet<string> TargetEffects = new()
        {
            "Sona_BloodHit", "Sona_VerticalSlash", "Sona_SkullGas"
        };

        internal static void ExportSavedWorkbench()
        {
            var scene = EditorSceneManager.OpenPreviewScene(SonaVfxWorkbench.ScenePath);
            try
            {
                var director = scene.GetRootGameObjects().Select(root => root.GetComponent<PlayableDirector>())
                    .First(item => item != null);
                Export(director);
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        /// <summary>
        /// 작업 씬에서 전투 프리팹의 기준점 두 개를 구한다. 전투 프리팹의 이펙트 위치는 '작업 씬 위치 - 기준점'이다.
        /// worldOrigin은 소나 발밑, targetGround는 피격 위치(푸시아) 발밑. '전투에서 조정'이 값을 되돌려 쓸 때도 같은 식을 쓴다.
        /// </summary>
        internal static bool TryGetAnchors(PlayableDirector source, out Animator sona, out Vector3 worldOrigin, out Vector3 targetGround)
        {
            worldOrigin = targetGround = Vector3.zero;
            sona = SonaVfxWorkbench.FindSonaAnimator(source);
            Transform stage = source.transform;
            Transform target = stage.Find(SonaVfxWorkbench.TargetName);
            if (sona == null || target == null)
                return false;

            // The preview marker is centered on the character. The battle anchor is at ground level.
            targetGround = target.position - Vector3.Project(target.position - stage.position, stage.up);
            worldOrigin = sona.transform.position
                - Vector3.Project(sona.transform.position - stage.position, stage.up);
            return true;
        }

        /// <summary>피격 위치(푸시아) 기준으로 놓이는 이펙트인지.</summary>
        internal static bool UsesTargetAnchor(GameObject effect) => TargetEffects.Contains(effect.name);

        /// <summary>소나 본에 붙어 따라 움직이는 이펙트인지. 이런 이펙트는 본 기준 로컬 값이 전투에서도 그대로 쓰인다.</summary>
        internal static bool UsesSocket(GameObject effect, Animator sona)
            => !UsesTargetAnchor(effect) && effect.transform.IsChildOf(sona.transform);

        private static void Export(PlayableDirector source)
        {
            var timeline = (TimelineAsset)source.playableAsset;
            if (!TryGetAnchors(source, out Animator sona, out Vector3 worldOrigin, out Vector3 targetGround))
                throw new InvalidOperationException("소나 이펙트 작업 씬의 소나 또는 피격 위치를 찾을 수 없습니다.");

            var root = new GameObject("SonaAttackVfx");
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, source.gameObject.scene);
            try
            {
                var director = root.AddComponent<PlayableDirector>();
                director.playableAsset = timeline;
                director.playOnAwake = false;
                director.timeUpdateMode = DirectorUpdateMode.Manual;
                director.extrapolationMode = DirectorWrapMode.None;

                var worldEffects = new GameObject("World Effects").transform;
                worldEffects.SetParent(root.transform, false);
                var targetEffects = new GameObject("Fuchsia Effects").transform;
                targetEffects.SetParent(root.transform, false);
                var socketBindings = new List<SonaAttackVfx.SocketBinding>();
                var copies = new Dictionary<GameObject, GameObject>();

                foreach (ControlPlayableAsset clip in timeline.GetOutputTracks().OfType<ControlTrack>()
                    .SelectMany(track => track.GetClips()).Select(clip => clip.asset).OfType<ControlPlayableAsset>())
                {
                    GameObject effect = clip.sourceGameObject.Resolve(source);
                    if (effect == null)
                        throw new InvalidOperationException($"소나 이펙트 타임라인에 연결되지 않은 클립이 있습니다 ({clip.sourceGameObject.exposedName}).");
                    if (!copies.TryGetValue(effect, out GameObject copy))
                    {
                        Transform original = effect.transform;
                        bool useTarget = UsesTargetAnchor(effect);
                        bool useSocket = UsesSocket(effect, sona);
                        Transform parent = useSocket ? root.transform : useTarget ? targetEffects : worldEffects;
                        copy = Object.Instantiate(effect, parent, false);
                        copy.name = effect.name;
                        copy.SetActive(false);
                        if (useSocket)
                        {
                            socketBindings.Add(new SonaAttackVfx.SocketBinding
                            {
                                Effect = copy.transform,
                                Path = AnimationUtility.CalculateTransformPath(original.parent, sona.transform)
                            });
                        }
                        else
                        {
                            Vector3 origin = useTarget ? targetGround : worldOrigin;
                            copy.transform.SetLocalPositionAndRotation(original.position - origin, original.rotation);
                            copy.transform.localScale = original.lossyScale;
                        }
                        copies.Add(effect, copy);
                    }
                    director.SetReferenceValue(clip.sourceGameObject.exposedName, copy);
                }

                var settings = new SerializedObject(root.AddComponent<SonaAttackVfx>());
                settings.FindProperty("_worldEffects").objectReferenceValue = worldEffects;
                settings.FindProperty("_targetEffects").objectReferenceValue = targetEffects;
                settings.FindProperty("_previewDirection").vector3Value = (targetGround - worldOrigin).normalized;
                SerializedProperty sockets = settings.FindProperty("_socketBindings");
                sockets.arraySize = socketBindings.Count;
                for (int i = 0; i < socketBindings.Count; i++)
                {
                    SerializedProperty binding = sockets.GetArrayElementAtIndex(i);
                    binding.FindPropertyRelative(nameof(SonaAttackVfx.SocketBinding.Effect)).objectReferenceValue = socketBindings[i].Effect;
                    binding.FindPropertyRelative(nameof(SonaAttackVfx.SocketBinding.Path)).stringValue = socketBindings[i].Path;
                }
                settings.ApplyModifiedPropertiesWithoutUndo();
                if (PrefabUtility.SaveAsPrefabAsset(root, PrefabPath) == null)
                    throw new InvalidOperationException("소나 전투 이펙트 프리팹을 저장하지 못했습니다.");
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }
    }
}
