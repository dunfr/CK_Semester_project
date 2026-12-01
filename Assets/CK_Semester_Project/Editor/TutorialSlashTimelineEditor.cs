using System.Collections.Generic;
using System.Linq;
using CK.SemesterProject.SkillSequence;
using CK.SemesterProject.Tutorial;
using Unity.Cinemachine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.Timeline;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Rendering.Universal;
using UnityEngine.Timeline;

namespace CK.SemesterProject.Editor
{
    internal static class TutorialSlashTimelineEditor
    {
        private const string PlayerAnimationTrackName = "Player Animation (Skill Sequence)";
        private const string PreviewName = "Slash Follow Edit Preview";
        private const double RefreshDelay = 0.2d;
        private const HideFlags PreviewFlags = HideFlags.DontSaveInEditor | HideFlags.DontSaveInBuild;
        internal const string PrefabPath =
            "Assets/CK_Semester_Project/Cinematics/Timelines/PF_Battle_SlashFollow.prefab";
        private static PlayableDirector _director;
        internal static PlayableDirector PreviewDirector => _director;
        /// <summary>스크립트 재컴파일 뒤에는 저장 대기 중인 오브젝트만 남고 카메라 추적은 멈춘다.</summary>
        internal static bool IsLive => _director != null && _movementSampler != null;
        private static List<string> _pending;
        private static double _refreshAt;
        private static double _lastTime;
        private static double? _restoreTime;
        internal static IReadOnlyList<string> PendingChanges => _pending ??= _director != null
            ? TutorialSlashPreviewChanges.Describe(_director.gameObject, PrefabPath)
            : new List<string>();
        private static TutorialSlashFramingReceiver _framing;
        private static Camera _camera;
        private static CinemachineCamera _shot;
        private static CinemachineBrain _brain;
        private static Transform _previewPlayer;
        private static SkillSequenceSampler _movementSampler;
        private static LensSettings _lens;
        private static SkillSequenceAsset _sequence;
        private static Vector3 _home;
        private static Vector3 _target;
        private static Vector3 _forward;
        private static Pose _openingPose;
        private static double _cameraEnd;
        private static TutorialSlashHitFeel _hitFeel = TutorialSlashHitFeel.None;
        private static TimelineEditorWindow _timelineWindow;
        private static bool _timelineWasLocked;

        [MenuItem("CK/Slash Follow Timeline")]
        private static void Open()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            var sourceDirector = prefab != null ? prefab.GetComponent<PlayableDirector>() : null;
            var timeline = sourceDirector != null ? sourceDirector.playableAsset as TimelineAsset : null;
            var battle = Object.FindFirstObjectByType<TutorialBattleController>();
            if (timeline == null || battle == null || battle.BattleCamera == null)
            {
                EditorUtility.DisplayDialog("Slash Follow Timeline", "전투 씬을 연 뒤 다시 실행하세요.", "확인");
                return;
            }

            // 두 프리뷰의 출력 카메라가 겹치지 않게 차징 프리뷰도 닫는다.
            if (!TryClose() || !TutorialChargePreviewWindow.TryStopAll())
            {
                return;
            }
            using var battleSettings = new SerializedObject(battle);
            var arena = battleSettings.FindProperty("_battleArena").objectReferenceValue as Transform;
            if (arena == null)
            {
                EditorUtility.DisplayDialog("Slash Follow Timeline", "전투 아레나가 연결된 씬이 필요합니다.", "확인");
                return;
            }
            var runner = battle.GetComponent<TutorialSkillSequenceRunner>();
            _sequence = runner != null ? runner.FindPlayerSequence("SK01") : null;
            Animator playerAnimator = battle.PlayerRoot != null ? battle.PlayerRoot.GetComponentInChildren<Animator>() : null;
            double cameraEnd = TutorialSkillSequenceRunner.GetSlashCameraEnd(timeline);
            if (_sequence == null || _sequence.CasterClip == null || playerAnimator == null
                || cameraEnd <= 0d || _sequence.ReturnEnd <= _sequence.ApproachStart)
            {
                EditorUtility.DisplayDialog("Slash Follow Timeline", "플레이어 Animator와 기본 베기 애니메이션 연결을 확인하세요.", "확인");
                return;
            }
            AnimationTrack playerTrack = SyncPlayerAnimationTrack(timeline, _sequence);
            _forward = Vector3.ProjectOnPlane(arena.forward, Vector3.up).normalized;
            float spacing = battleSettings.FindProperty("_battleSpacing").floatValue;
            _home = arena.position - _forward * (spacing * 0.5f);
            _target = arena.position + _forward * (spacing * 0.5f);
            Vector2 offset = battleSettings.FindProperty("_battleCameraOffsetXY").vector2Value;
            float distance = battleSettings.FindProperty("_battleCameraDistance").floatValue;
            _openingPose = TutorialBattleCamera.GetBasePose(_home, _target, new Vector3(offset.x, offset.y, -distance),
                battleSettings.FindProperty("_battleCameraAngles").vector3Value);
            _lens = LensSettings.FromCamera(battle.BattleCamera);
            _lens.FieldOfView = battleSettings.FindProperty("_battleFieldOfView").floatValue;

            var rig = (GameObject)PrefabUtility.InstantiatePrefab(prefab, battle.gameObject.scene);
            rig.name = PreviewName;
            rig.hideFlags = PreviewFlags;
            _director = rig.GetComponent<PlayableDirector>();
            _director.timeUpdateMode = DirectorUpdateMode.UnscaledGameTime;
            _director.extrapolationMode = DirectorWrapMode.None;
            _cameraEnd = cameraEnd;
            // 프리뷰는 타임라인 시간 그대로 재생되므로 히트스톱은 건너뛰고 카메라 흔들림만 미리 본다.
            _hitFeel = new TutorialSlashHitFeel(timeline);
            _framing = rig.GetComponent<TutorialSlashFramingReceiver>();

            var cameraObject = new GameObject("Preview Output") { hideFlags = HideFlags.HideAndDontSave };
            cameraObject.transform.SetParent(rig.transform);
            _camera = cameraObject.AddComponent<Camera>();
            _camera.CopyFrom(battle.BattleCamera);
            if (battle.BattleCamera.TryGetComponent(out UniversalAdditionalCameraData sourceCameraData))
            {
                var previewCameraData = _camera.GetUniversalAdditionalCameraData();
                previewCameraData.renderPostProcessing = sourceCameraData.renderPostProcessing;
                previewCameraData.volumeLayerMask = sourceCameraData.volumeLayerMask;
                previewCameraData.volumeTrigger = sourceCameraData.volumeTrigger;
            }
            _camera.enabled = true;
            _camera.depth = battle.BattleCamera.depth + 10f;
            _brain = cameraObject.AddComponent<CinemachineBrain>();
            _brain.UpdateMethod = CinemachineBrain.UpdateMethods.ManualUpdate;

            _shot = rig.GetComponentInChildren<CinemachineCamera>(true);
            _shot.Lens = _lens;
            foreach (TrackAsset track in timeline.GetOutputTracks())
            {
                if (track is CinemachineTrack)
                {
                    _director.SetGenericBinding(track, _brain);
                }
            }
            Animator previewAnimator = CreatePreviewPlayer(rig.transform, battle.PlayerRoot, playerAnimator);
            _director.SetGenericBinding(playerTrack, previewAnimator);
            Transform enemyMarker = CreateMarker(rig.transform, "Enemy stand-in", _target);
            var context = new SkillSequenceContext(_previewPlayer, new[] { enemyMarker }, null, 0);
            _movementSampler = new SkillSequenceSampler(_sequence, context, playCasterClip: false);
            Vector3 playerPosition = _previewPlayer.position;
            Vector3 enemyPosition = enemyMarker.position;
            rig.transform.SetPositionAndRotation(context.GetTargetCenter(enemyMarker), context.Facing);
            _previewPlayer.position = playerPosition;
            enemyMarker.position = enemyPosition;

            ConnectTimelineWindow();
            _director.Evaluate();
            UpdatePreview();
            EditorApplication.update += UpdatePreview;
            Subscribe();
            TutorialSlashVfxOverridesWindow.Open();
        }

        internal static void ConnectTimelineWindow()
        {
            if (_director == null)
            {
                return;
            }
            if (_timelineWindow == null)
            {
                _timelineWindow = TimelineEditor.GetOrCreateWindow();
                _timelineWasLocked = _timelineWindow.locked;
            }
            _timelineWindow.locked = false;
            _timelineWindow.SetTimeline(_director);
            _timelineWindow.locked = true;
        }

        [MenuItem("CK/Close Slash Follow Preview")]
        private static void CloseFromMenu()
        {
            TryClose();
        }

        /// <summary>저장하지 않은 변경이 있으면 먼저 묻는다. 사용자가 취소하면 false.</summary>
        internal static bool TryClose()
        {
            if (!ConfirmClose(true))
            {
                return false;
            }
            Close();
            return true;
        }

        internal static void SaveToPrefab()
        {
            if (_director == null)
            {
                return;
            }
            TutorialSlashPreviewChanges.Apply(_director.gameObject, PrefabPath);
            _pending = null;
            if (IsLive)
            {
                ScheduleRefresh();
            }
            else if (PendingChanges.Count == 0)
            {
                Close();
            }
        }

        /// <summary>프리뷰의 변경을 버리고 저장된 프리팹으로 다시 만든다.</summary>
        internal static void DiscardAndReopen()
        {
            double time = _director != null ? _director.time : 0d;
            Close();
            Open();
            Seek(time);
        }

        internal static void Seek(double time)
        {
            if (_director != null && _timelineWindow != null && TimelineEditor.inspectedDirector == _director)
            {
                _timelineWindow.playbackControls.SetCurrentTime(time);
            }
        }

        /// <summary>파티클과 Control Track은 그래프를 만들 때의 대상을 기억하므로 편집 뒤 다시 만든다.</summary>
        internal static void RefreshPreview()
        {
            _refreshAt = 0d;
            _pending = null;
            if (_director == null)
            {
                return;
            }
            foreach (var particle in _director.GetComponentsInChildren<ParticleSystem>(true))
            {
                particle.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
            TimelineEditor.Refresh(RefreshReason.ContentsAddedOrRemoved | RefreshReason.SceneNeedsUpdate);
            SceneView.RepaintAll();
        }

        private static void ScheduleRefresh()
        {
            _refreshAt = EditorApplication.timeSinceStartup + RefreshDelay;
            if (!IsLive)
            {
                _pending = null;
            }
        }

        private static bool ConfirmClose(bool cancelable)
        {
            _pending = null;
            if (_director == null || Application.isBatchMode || PendingChanges.Count == 0)
            {
                return true;
            }
            const string title = "Slash Follow Preview";
            int count = PendingChanges.Count;
            string message = $"프리뷰에 저장하지 않은 변경이 {count}개 있습니다.\n\n"
                + string.Join("\n", PendingChanges.Take(12)) + (count > 12 ? "\n…" : string.Empty);
            if (!cancelable)
            {
                if (EditorUtility.DisplayDialog(title, message, "프리팹에 저장", "버리기"))
                {
                    SaveToPrefab();
                }
                return true;
            }
            int choice = EditorUtility.DisplayDialogComplex(title, message, "프리팹에 저장", "취소", "버리기");
            if (choice == 0)
            {
                SaveToPrefab();
            }
            return choice != 1;
        }

        private static void Subscribe()
        {
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            EditorApplication.wantsToQuit += TryClose;
            EditorSceneManager.sceneClosing += OnSceneClosing;
            AssemblyReloadEvents.beforeAssemblyReload += OnBeforeReload;
            ObjectChangeEvents.changesPublished += OnObjectsChanged;
            Undo.postprocessModifications += OnPropertiesEdited;
            Undo.undoRedoPerformed += OnUndoRedo;
        }

        private static void OnUndoRedo()
        {
            // 되돌리기를 하면 Timeline 창의 시간이 처음으로 돌아가므로 보던 위치를 복원한다.
            _restoreTime = _lastTime;
            ScheduleRefresh();
        }

        /// <summary>프리뷰 오브젝트는 남긴 채 에디터 연결만 해제한다.</summary>
        private static void Detach()
        {
            EditorApplication.update -= UpdatePreview;
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            EditorApplication.wantsToQuit -= TryClose;
            EditorSceneManager.sceneClosing -= OnSceneClosing;
            AssemblyReloadEvents.beforeAssemblyReload -= OnBeforeReload;
            ObjectChangeEvents.changesPublished -= OnObjectsChanged;
            Undo.postprocessModifications -= OnPropertiesEdited;
            Undo.undoRedoPerformed -= OnUndoRedo;
            _movementSampler?.Dispose();
            _movementSampler = null;
            if (_timelineWindow != null)
            {
                _timelineWindow.locked = _timelineWasLocked;
                _timelineWindow = null;
            }
        }

        private static void Close()
        {
            Detach();
            _pending = null;
            _refreshAt = 0d;
            if (_director != null)
            {
                _director.Stop();
                Object.DestroyImmediate(_director.gameObject);
                _director = null;
                SceneView.RepaintAll();
            }
        }

        private static void OnBeforeReload()
        {
            _pending = null;
            if (PendingChanges.Count == 0)
            {
                Close();
                return;
            }
            // 컴파일 때문에 편집 내용이 사라지지 않도록 오브젝트를 남기고 카메라만 끈다.
            Detach();
            if (_camera != null)
            {
                _camera.enabled = false;
            }
        }

        [InitializeOnLoadMethod]
        private static void RestorePendingPreview()
        {
            // delayCall은 에디터가 비활성 상태면 미뤄지므로 첫 update에서 다시 연결한다.
            EditorApplication.update += ReattachPreview;
        }

        private static void ReattachPreview()
        {
            EditorApplication.update -= ReattachPreview;
            if (_director != null)
            {
                return;
            }
            _director = Resources.FindObjectsOfTypeAll<PlayableDirector>().FirstOrDefault(item =>
                item.name == PreviewName && !EditorUtility.IsPersistent(item)
                && (item.gameObject.hideFlags & HideFlags.DontSaveInEditor) != 0);
            if (_director != null)
            {
                Subscribe();
            }
        }

        private static void OnSceneClosing(UnityEngine.SceneManagement.Scene scene, bool removingScene)
        {
            if (_director != null && _director.gameObject.scene == scene)
            {
                ConfirmClose(false);
                Close();
            }
        }

        // 값 수정은 Undo 기록으로만 감지한다. 변경 알림에는 타임라인 재생이 쓴 값도 섞여
        // 다시 그리기가 자신을 계속 호출하게 된다.
        private static UndoPropertyModification[] OnPropertiesEdited(UndoPropertyModification[] modifications)
        {
            if (_director != null && modifications.Any(item => IsInPreview(item.currentValue?.target)))
            {
                ScheduleRefresh();
            }
            return modifications;
        }

        private static bool IsInPreview(Object target)
        {
            Transform transform = target is Component component ? component.transform
                : target is GameObject gameObject ? gameObject.transform : null;
            return transform != null && transform.IsChildOf(_director.transform);
        }

        private static void OnObjectsChanged(ref ObjectChangeEventStream stream)
        {
            if (_director == null)
            {
                return;
            }
            var scene = _director.gameObject.scene;
            for (int i = 0; i < stream.length; i++)
            {
                bool changed = false;
                switch (stream.GetEventType(i))
                {
                    case ObjectChangeKind.ChangeGameObjectStructure:
                        stream.GetChangeGameObjectStructureEvent(i, out var structure);
                        changed = structure.scene == scene;
                        break;
                    case ObjectChangeKind.ChangeGameObjectStructureHierarchy:
                        stream.GetChangeGameObjectStructureHierarchyEvent(i, out var hierarchy);
                        changed = hierarchy.scene == scene;
                        break;
                    case ObjectChangeKind.CreateGameObjectHierarchy:
                        stream.GetCreateGameObjectHierarchyEvent(i, out var created);
                        changed = created.scene == scene;
                        break;
                    case ObjectChangeKind.DestroyGameObjectHierarchy:
                        stream.GetDestroyGameObjectHierarchyEvent(i, out var destroyed);
                        changed = destroyed.scene == scene;
                        break;
                    case ObjectChangeKind.ChangeGameObjectParent:
                        stream.GetChangeGameObjectParentEvent(i, out var moved);
                        changed = moved.newScene == scene || moved.previousScene == scene;
                        break;
                    case ObjectChangeKind.UpdatePrefabInstances:
                        changed = true;
                        break;
                }
                if (changed)
                {
                    ScheduleRefresh();
                    return;
                }
            }
        }

        /// <summary>프리팹 모드나 원본 이펙트 프리팹에서 저장한 내용도 프리뷰에 다시 그린다.</summary>
        private sealed class PrefabImportWatcher : AssetPostprocessor
        {
            private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
            {
                if (_director != null && imported.Any(path => path.EndsWith(".prefab")))
                {
                    ScheduleRefresh();
                }
            }
        }

        [MenuItem("CK/Slash Follow Timeline", true)]
        private static bool CanOpen()
        {
            return !EditorApplication.isPlayingOrWillChangePlaymode;
        }

        private static void OnPlayModeChanged(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.ExitingEditMode)
            {
                ConfirmClose(false);
                Close();
            }
        }

        private static Transform CreateMarker(Transform rig, string name, Vector3 position)
        {
            var anchor = new GameObject(name) { hideFlags = HideFlags.HideAndDontSave };
            anchor.transform.SetParent(rig);
            anchor.transform.position = position;
            var marker = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            marker.hideFlags = HideFlags.HideAndDontSave;
            marker.transform.SetParent(anchor.transform, false);
            marker.transform.localScale = new Vector3(0.45f, 0.88f, 0.45f);
            marker.transform.localPosition = Vector3.up * 0.88f;
            Object.DestroyImmediate(marker.GetComponent<Collider>());
            return anchor.transform;
        }

        private static AnimationTrack SyncPlayerAnimationTrack(TimelineAsset timeline, SkillSequenceAsset sequence)
        {
            double start = System.Math.Max(0d, sequence.ClipStart - sequence.ApproachStart);
            double clipIn = System.Math.Max(0d, sequence.ApproachStart - sequence.ClipStart);
            double motionEnd = System.Math.Min(sequence.Duration, sequence.ClipStart + sequence.CasterClip.length);
            double duration = System.Math.Max(1d / 60d, motionEnd - sequence.ApproachStart - start);
            var track = timeline.GetOutputTracks().OfType<AnimationTrack>()
                .FirstOrDefault(item => item.name == PlayerAnimationTrackName);
            if (track == null)
            {
                track = timeline.CreateTrack<AnimationTrack>(null, PlayerAnimationTrackName);
            }
            TimelineClip clip = track.GetClips().FirstOrDefault() ?? track.CreateClip(sequence.CasterClip);
            var playable = (AnimationPlayableAsset)clip.asset;
            if (playable.clip == sequence.CasterClip && clip.displayName == sequence.CasterClip.name
                && System.Math.Abs(clip.start - start) < 0.0001d
                && System.Math.Abs(clip.clipIn - clipIn) < 0.0001d
                && System.Math.Abs(clip.duration - duration) < 0.0001d
                && System.Math.Abs(clip.timeScale - 1d) < 0.0001d && track.locked
                && !playable.removeStartOffset && !playable.applyFootIK)
            {
                return track;
            }

            playable.clip = sequence.CasterClip;
            playable.removeStartOffset = false;
            playable.applyFootIK = false;
            clip.displayName = sequence.CasterClip.name;
            clip.start = start;
            clip.clipIn = clipIn;
            clip.duration = duration;
            clip.timeScale = 1d;
            track.locked = true;
            EditorUtility.SetDirty(playable);
            EditorUtility.SetDirty(track);
            EditorUtility.SetDirty(timeline);
            return track;
        }

        private static Animator CreatePreviewPlayer(Transform rig, Transform playerRoot, Animator source)
        {
            var player = new GameObject("Fuchsia Animation Preview") { hideFlags = HideFlags.HideAndDontSave };
            player.SetActive(false);
            _previewPlayer = player.transform;
            _previewPlayer.SetParent(rig);
            _previewPlayer.SetPositionAndRotation(_home, Quaternion.LookRotation(_forward));

            GameObject model = Object.Instantiate(source.gameObject, _previewPlayer, false);
            model.transform.localPosition = Quaternion.Inverse(playerRoot.rotation) * (source.transform.position - playerRoot.position);
            model.transform.localRotation = Quaternion.Inverse(playerRoot.rotation) * source.transform.rotation;
            model.transform.localScale = source.transform.lossyScale;
            var animator = model.GetComponent<Animator>();
            foreach (Behaviour behaviour in model.GetComponentsInChildren<Behaviour>(true))
            {
                behaviour.enabled = behaviour == animator;
            }
            foreach (Collider collider in model.GetComponentsInChildren<Collider>(true))
            {
                collider.enabled = false;
            }
            animator.runtimeAnimatorController = null;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            player.SetActive(true);
            return animator;
        }

        private static void UpdatePreview()
        {
            if (_director == null)
            {
                Close();
                return;
            }
            // 프리팹 모드에서 저장하면 플래그가 풀리므로 계속 유지해 씬에 저장되지 않게 한다.
            _director.gameObject.hideFlags = PreviewFlags;
            if (TimelineEditor.inspectedDirector != _director)
            {
                // 저장하지 않은 변경이 있으면 지우지 않고 타임라인이 다시 연결되기를 기다린다.
                if (PendingChanges.Count == 0)
                {
                    _pending = null;
                    if (PendingChanges.Count == 0)
                    {
                        Close();
                    }
                }
                return;
            }
            if (_refreshAt > 0d && EditorApplication.timeSinceStartup >= _refreshAt)
            {
                RefreshPreview();
                if (_restoreTime.HasValue)
                {
                    Seek(_restoreTime.Value);
                    _restoreTime = null;
                }
            }
            if (!_restoreTime.HasValue)
            {
                _lastTime = _director.time;
            }
            var frame = _framing.Frame;
            float skillTime = _sequence.ApproachStart + (float)_director.time;
            _movementSampler.Sample(skillTime);
            bool inCameraShot = frame != null && _director.time < _cameraEnd;
            Pose pose = inCameraShot
                ? frame.GetPose(_movementSampler.EvaluateCasterPosition(Mathf.Min(skillTime, _sequence.ReturnStart)),
                    _target, _forward, _openingPose)
                : _openingPose;
            _shot.transform.SetPositionAndRotation(pose.position, pose.rotation);
            var lens = _lens;
            if (inCameraShot)
            {
                lens.FieldOfView = frame.GetFieldOfView(_lens.FieldOfView);
            }
            _shot.Lens = lens;
            if (inCameraShot && _hitFeel.EvaluateShake((float)_director.time, out Vector3 shakePosition, out Vector3 shakeRotation))
            {
                pose = new Pose(pose.position + pose.rotation * shakePosition, pose.rotation * Quaternion.Euler(shakeRotation));
                _shot.transform.SetPositionAndRotation(pose.position, pose.rotation);
            }
            _camera.transform.SetPositionAndRotation(pose.position, pose.rotation);
            _camera.fieldOfView = lens.FieldOfView;
            _brain.ManualUpdate();
            EditorApplication.QueuePlayerLoopUpdate();
        }
    }
}
