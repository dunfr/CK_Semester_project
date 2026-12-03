using System.Collections.Generic;
using System.Linq;
using CK.SemesterProject.SkillSequence;
using CK.SemesterProject.Tutorial;
using Unity.Cinemachine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;
using UnityEngine.Timeline;
using Object = UnityEngine.Object;

namespace CK.SemesterProject.Editor
{
    /// <summary>
    /// 궁극기 Cinemachine 프리뷰 씬(FuchsiaUltCinemachinePreview)의 타임라인을 전투 씬에서 재생할 컷신 프리팹과 SkillCutsceneAsset으로 묶는다.
    /// - 편집용 타임라인(TL_FuchsiaUlt_ReferenceEditable)은 건드리지 않고 게임용 사본을 만든다.
    /// - 캐릭터 트랙은 이름을 Fuchsia로 바꿔 시전자에, Cinemachine·Camera 트랙은 게임 메인 카메라에 재생 시 연결한다.
    /// - 타임라인이 참조하는 연출 오브젝트(카메라·이펙트)를 한 루트 아래로 모으고, 프리뷰용 캐릭터·더미 몬스터·메인 카메라는 뺀다.
    /// - 빠지는 캐릭터와 더미 몬스터가 서 있던 자리·크기는 컷신 에셋에 적어, 게임에서도 같은 카메라 구도가 나오게 한다.
    /// - 프리뷰 씬은 저장하지 않고 닫는다.
    /// </summary>
    public static class FuchsiaUltGamePrefabBuilder
    {
        private const string SourceTimelinePath = FuchsiaUltCinemachineBuilder.Folder + "/ReferenceEditable/TL_FuchsiaUlt_ReferenceEditable.playable";
        private const string GameFolder = FuchsiaUltCinemachineBuilder.Folder + "/Game";
        private const string TimelinePath = GameFolder + "/TL_FuchsiaUlt_Game.playable";
        private const string PrefabPath = GameFolder + "/PF_FuchsiaUlt_CutsceneRoot_Game.prefab";
        private const string CutscenePath = GameFolder + "/SkillCutscene_FuchsiaUlt_Game.asset";
        private const string HitSignalPath = "Assets/CK_Semester_Project/Graphics/Effects/Cutscenes/SpecialSkill_ZZZ/Timeline/SIG_SpecialSkill_Hit.signal";
        private const string GameScenePath = "Assets/CK_Semester_Project/Prototype/Scenes/TutorialDummyModelingDemo.unity";
        private const string DirectorName = "Fuchsia Ult Cinemachine Timeline";
        private const string CasterTrackName = "Fuchsia";
        // 구체가 대상에 꽂히며 화면이 하얗게 번쩍이는 순간(Full Screen White Flash 클립 시작). 이때 피해 숫자를 띄운다.
        private const double HitTime = 8.133333;

        [MenuItem("CK/Ultimate Cutscene/Build Fuchsia Ult Cinemachine Prefab (SK10)")]
        public static string Build()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                return Fail("플레이 모드를 종료한 뒤 실행하세요.");
            }
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                if (SceneManager.GetSceneAt(i).isDirty)
                {
                    return Fail("저장하지 않은 씬이 있습니다. 저장한 뒤 다시 실행하세요: " + SceneManager.GetSceneAt(i).path);
                }
            }

            EditorSceneManager.OpenScene(FuchsiaUltCinemachineBuilder.ScenePath, OpenSceneMode.Single);
            PlayableDirector director = GameObject.Find(DirectorName)?.GetComponent<PlayableDirector>();
            var source = AssetDatabase.LoadAssetAtPath<TimelineAsset>(SourceTimelinePath);
            var preview = Object.FindAnyObjectByType<FuchsiaUltCinemachinePreview>();
            Animator character = preview != null ? new SerializedObject(preview).FindProperty("_character").objectReferenceValue as Animator : null;
            if (director == null || source == null || character == null)
            {
                return Fail(DirectorName + ", 편집용 타임라인 또는 프리뷰 캐릭터를 찾지 못했습니다.");
            }
            director.playableAsset = source;

            TimelineAsset timeline = CopyTimeline(director, source);
            if (timeline == null)
            {
                return Fail("게임용 타임라인 사본을 만들지 못했습니다: " + TimelinePath);
            }
            Camera mainCamera = Camera.main;
            CinemachineBrain brain = mainCamera != null ? mainCamera.GetComponent<CinemachineBrain>() : null;
            // 프리뷰 캐릭터(와 그 흔들림 피벗)는 넣지 않는다. 게임에서는 플레이어 모델이 Fuchsia 트랙에 연결된다.
            var excludedRoots = new HashSet<Transform> { character.transform.root };
            if (mainCamera != null)
            {
                excludedRoots.Add(mainCamera.transform.root);
            }
            // 더미 몬스터 바인딩은 PrepareTracks가 비우므로 그 전에 찾아 둔다.
            Transform previewTarget = FindPreviewTarget(director, timeline);
            if (previewTarget == null)
            {
                return Fail("프리뷰 타깃(character_Monster 활성화 트랙)을 찾지 못했습니다.");
            }
            PrepareTracks(director, timeline, character, mainCamera, brain, excludedRoots);
            AddHitSignal(timeline);
            AssetDatabase.SaveAssets();

            // 컷신 루트는 시전자 위치·방향에 생성되므로, 프리뷰 캐릭터의 부모 자리를 루트 원점으로 삼는다.
            Transform pivot = character.transform.parent != null ? character.transform.parent : character.transform;
            var root = new GameObject("PF_FuchsiaUlt_CutsceneRoot_Game");
            root.transform.SetPositionAndRotation(pivot.position, Quaternion.Euler(0f, pivot.eulerAngles.y, 0f));
            DetachSocketEffects(director, character);
            List<Transform> roots = CollectReferencedRoots(director, excludedRoots);
            foreach (Transform sceneRoot in roots)
            {
                sceneRoot.SetParent(root.transform, true);
            }
            // SkillCutscenePlayer는 첫 번째 PlayableDirector를 재생하므로 메인 디렉터를 맨 앞에 둔다.
            director.transform.SetSiblingIndex(0);
            director.playOnAwake = false;
            foreach (FuchsiaUltCinemachinePreview previewComponent in root.GetComponentsInChildren<FuchsiaUltCinemachinePreview>(true))
            {
                Object.DestroyImmediate(previewComponent);
            }

            EnsureFolder();
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath, out bool saved);
            if (!saved)
            {
                return Fail("프리팹 저장 실패 " + PrefabPath);
            }
            SaveCutsceneAsset(prefab, root.transform, character.transform, previewTarget);
            AssetDatabase.SaveAssets();

            string rootNames = string.Join(", ", roots.Select(t => t.name));
            // 프리뷰 씬에서 옮긴 오브젝트는 저장하지 않고 게임 씬으로 돌아간다.
            EditorSceneManager.OpenScene(GameScenePath, OpenSceneMode.Single);
            string message = "궁극기 Cinemachine 게임 프리팹 생성 완료: " + PrefabPath + " / " + CutscenePath
                + " (모은 루트 " + roots.Count + "개: " + rootNames + ")";
            Debug.Log(message);
            return message;
        }

        private static string Fail(string message)
        {
            Debug.LogError("FuchsiaUltGamePrefabBuilder: " + message);
            return message;
        }

        // 편집용 타임라인을 복사하고, 디렉터 바인딩을 사본 트랙으로 옮긴다(트랙 순서는 사본과 같다).
        private static TimelineAsset CopyTimeline(PlayableDirector director, TimelineAsset source)
        {
            EnsureFolder();
            AssetDatabase.DeleteAsset(TimelinePath);
            if (!AssetDatabase.CopyAsset(SourceTimelinePath, TimelinePath))
            {
                return null;
            }
            var copy = AssetDatabase.LoadAssetAtPath<TimelineAsset>(TimelinePath);
            TrackAsset[] sourceTracks = source.GetOutputTracks().ToArray();
            TrackAsset[] copyTracks = copy.GetOutputTracks().ToArray();
            if (sourceTracks.Length != copyTracks.Length)
            {
                return null;
            }
            Object[] bindings = sourceTracks.Select(director.GetGenericBinding).ToArray();
            // 다른 타임라인용으로 남아 있던 바인딩까지 비우고 사본 것만 다시 넣는다.
            var serialized = new SerializedObject(director);
            serialized.FindProperty("m_SceneBindings").ClearArray();
            serialized.ApplyModifiedPropertiesWithoutUndo();
            director.playableAsset = copy;
            for (int i = 0; i < copyTracks.Length; i++)
            {
                if (bindings[i] != null)
                {
                    director.SetGenericBinding(copyTracks[i], bindings[i]);
                }
            }
            return copy;
        }

        // 캐릭터 트랙은 시전자 트랙 이름으로 바꾸고, 프리팹 밖(캐릭터·메인 카메라·더미 몬스터)을 가리키는 바인딩은 비운다.
        private static void PrepareTracks(PlayableDirector director, TimelineAsset timeline, Animator character,
            Camera mainCamera, CinemachineBrain brain, HashSet<Transform> excludedRoots)
        {
            foreach (TrackAsset track in timeline.GetOutputTracks())
            {
                Object bound = director.GetGenericBinding(track);
                if (bound == null)
                {
                    continue;
                }
                if (bound == character || bound == character.gameObject)
                {
                    track.name = CasterTrackName;
                    director.SetGenericBinding(track, null);
                }
                else if (bound == brain || bound == mainCamera || track is CinemachineTrack)
                {
                    director.SetGenericBinding(track, null);
                }
                else if (GetTransform(bound) is Transform boundTransform && IsPreviewOnly(boundTransform, excludedRoots))
                {
                    // 프리뷰용 더미 몬스터(Preview Target 활성화 트랙). 게임에서는 실제 대상이 있으므로 연결하지 않는다.
                    excludedRoots.Add(boundTransform.root);
                    director.SetGenericBinding(track, null);
                }
                EditorUtility.SetDirty(track);
            }
            EditorUtility.SetDirty(timeline);
        }

        // 프리뷰 씬에서만 쓰는 대상: 활성화 트랙이 켜는 몬스터 모델(이름이 character_Monster로 시작).
        private static bool IsPreviewOnly(Transform bound, HashSet<Transform> excludedRoots)
        {
            return excludedRoots.Contains(bound.root) || bound.root.name.StartsWith("character_Monster");
        }

        private static Transform FindPreviewTarget(PlayableDirector director, TimelineAsset timeline)
        {
            return timeline.GetOutputTracks().Select(track => GetTransform(director.GetGenericBinding(track)))
                .FirstOrDefault(bound => bound != null && bound.root.name.StartsWith("character_Monster"))?.root;
        }

        private static Transform GetTransform(Object value)
        {
            return value is Component component ? component.transform : value is GameObject gameObject ? gameObject.transform : null;
        }

        // 디렉터 바인딩과 노출 참조(Control·샷 클립이 가리키는 씬 오브젝트)가 속한 씬 루트를 모은다.
        private static List<Transform> CollectReferencedRoots(PlayableDirector director, HashSet<Transform> excludedRoots)
        {
            var roots = new List<Transform>();
            foreach (Transform transform in GetReferencedTransforms(director))
            {
                if (!excludedRoots.Contains(transform.root) && !roots.Contains(transform.root))
                {
                    roots.Add(transform.root);
                }
            }
            return roots;
        }

        private static List<Transform> GetReferencedTransforms(PlayableDirector director)
        {
            var referenced = new List<Object> { director };
            var serialized = new SerializedObject(director);
            SerializedProperty bindings = serialized.FindProperty("m_SceneBindings");
            for (int i = 0; i < bindings.arraySize; i++)
            {
                referenced.Add(bindings.GetArrayElementAtIndex(i).FindPropertyRelative("value").objectReferenceValue);
            }
            SerializedProperty exposed = serialized.FindProperty("m_ExposedReferences.m_References");
            for (int i = 0; i < exposed.arraySize; i++)
            {
                referenced.Add(exposed.GetArrayElementAtIndex(i).FindPropertyRelative("second").objectReferenceValue);
            }
            return referenced.Select(GetTransform).Where(transform => transform != null).Distinct().ToList();
        }

        // 프리뷰 캐릭터의 칼 소켓(BladeSocket)에 붙은 이펙트(칼 스파크)는 씬 루트로 꺼내 프리팹에 넣고, 게임에서는 시전자 소켓을 따라가게 한다.
        private static void DetachSocketEffects(PlayableDirector director, Animator character)
        {
            GameObject instanceRoot = PrefabUtility.GetOutermostPrefabInstanceRoot(character.gameObject);
            if (instanceRoot != null)
            {
                PrefabUtility.UnpackPrefabInstance(instanceRoot, PrefabUnpackMode.OutermostRoot, InteractionMode.AutomatedAction);
            }
            foreach (Transform effect in GetReferencedTransforms(director))
            {
                if (!effect.IsChildOf(character.transform))
                {
                    continue;
                }
                Transform attached = effect;
                while (attached.parent != null && attached.parent.name != WeaponEffectSocket.SocketName)
                {
                    attached = attached.parent;
                }
                if (attached.parent == null)
                {
                    Debug.LogWarning("FuchsiaUltGamePrefabBuilder: 캐릭터 안의 참조가 칼 소켓 아래가 아니라 프리팹에서 빠집니다: " + effect.name);
                    continue;
                }
                Vector3 localPosition = attached.localPosition;
                Quaternion localRotation = attached.localRotation;
                attached.SetParent(null, true);
                attached.gameObject.AddComponent<SkillCutsceneCasterSocket>().SetOffset(localPosition, localRotation);
            }
        }

        // 타격 시점에 Hit 신호를 하나 넣는다(TutorialSkillCutscene이 신호 이름의 Hit로 타격 시점을 찾는다).
        private static void AddHitSignal(TimelineAsset timeline)
        {
            var signal = AssetDatabase.LoadAssetAtPath<SignalAsset>(HitSignalPath);
            if (signal == null)
            {
                Debug.LogWarning("FuchsiaUltGamePrefabBuilder: Hit 신호 에셋이 없습니다. " + HitSignalPath);
                return;
            }
            if (timeline.markerTrack == null)
            {
                timeline.CreateMarkerTrack();
            }
            foreach (SignalEmitter old in timeline.markerTrack.GetMarkers().OfType<SignalEmitter>().Where(e => e.asset == signal).ToList())
            {
                timeline.markerTrack.DeleteMarker(old);
            }
            var emitter = timeline.markerTrack.CreateMarker<SignalEmitter>(HitTime);
            emitter.asset = signal;
            emitter.retroactive = false;
            emitter.emitOnce = true;
            EditorUtility.SetDirty(timeline);
        }

        private static void SaveCutsceneAsset(GameObject prefab, Transform stage, Transform character, Transform previewTarget)
        {
            var asset = AssetDatabase.LoadAssetAtPath<SkillCutsceneAsset>(CutscenePath);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<SkillCutsceneAsset>();
                AssetDatabase.CreateAsset(asset, CutscenePath);
            }
            var serialized = new SerializedObject(asset);
            serialized.FindProperty("_prefab").objectReferenceValue = prefab;
            serialized.FindProperty("_alignToCaster").boolValue = true;
            serialized.FindProperty("_casterTrackName").stringValue = CasterTrackName;
            serialized.FindProperty("_targetTrackName").stringValue = "Target";
            serialized.FindProperty("_destroyOnFinish").boolValue = true;
            Quaternion toStage = Quaternion.Inverse(stage.rotation);
            serialized.FindProperty("_matchCasterModel").boolValue = true;
            serialized.FindProperty("_casterModelPosition").vector3Value = stage.InverseTransformPoint(character.position);
            serialized.FindProperty("_casterModelEuler").vector3Value = (toStage * character.rotation).eulerAngles;
            serialized.FindProperty("_casterModelScale").vector3Value = character.lossyScale;
            serialized.FindProperty("_stageTarget").boolValue = true;
            serialized.FindProperty("_targetPosition").vector3Value = stage.InverseTransformPoint(previewTarget.position);
            serialized.FindProperty("_targetYaw").floatValue = (toStage * previewTarget.rotation).eulerAngles.y;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(asset);
        }

        private static void EnsureFolder()
        {
            if (!AssetDatabase.IsValidFolder(GameFolder))
            {
                AssetDatabase.CreateFolder(FuchsiaUltCinemachineBuilder.Folder, "Game");
            }
        }
    }
}
