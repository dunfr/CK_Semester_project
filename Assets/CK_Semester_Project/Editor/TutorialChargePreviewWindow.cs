using System;
using System.Collections.Generic;
using System.Linq;
using CK.SemesterProject.Tutorial;
using Unity.Cinemachine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace CK.SemesterProject.Editor
{
    /// <summary>
    /// 전투 씬의 Game 뷰에 플레이어 차징 이펙트를 실제 재생 설정(카메라 쪽 보정, 속도, 표시 시간)으로 보여주고,
    /// 씬에서 바꾼 내용을 차징 프리팹에 저장한다. 상태를 창에 직렬화해 스크립트 재컴파일 뒤에도 유지한다.
    /// </summary>
    internal sealed class TutorialChargePreviewWindow : EditorWindow
    {
        private const string RootName = "Charge VFX Edit Preview";
        private const HideFlags PreviewFlags = HideFlags.DontSaveInEditor | HideFlags.DontSaveInBuild;
        private const string Title = "Charge VFX Preview";

        /// <summary>실행 중에 카메라 쪽으로 밀리는 중심 효과. 프리팹에 저장할 위치와 화면에 보이는 위치를 나눠 둔다.</summary>
        [Serializable]
        private sealed class Center
        {
            public Transform Transform;
            public Vector3 Authored;
            public Vector3 Shown;
        }

        [SerializeField] private GameObject _root;
        [SerializeField] private Transform _actor;
        [SerializeField] private GameObject _effect;
        [SerializeField] private Camera _camera;
        [SerializeField] private string _prefabPath;
        [SerializeField] private string _skillId;
        [SerializeField] private List<Center> _centers = new List<Center>();
        [SerializeField] private float _cameraSideOffset;
        [SerializeField] private float _time;
        [SerializeField] private float _duration = 1f;
        [SerializeField] private float _speed = 1f;
        [SerializeField] private bool _playing = true;
        [SerializeField] private bool _hasManualPlacement;

        private List<string> _changes = new List<string>();
        private readonly HashSet<Transform> _expanded = new HashSet<Transform>();
        private Vector2 _scroll;
        private double _lastTick;
        private bool _dirty = true;

        [MenuItem("CK/Charge VFX Preview")]
        private static void Open()
        {
            // 두 프리뷰의 출력 카메라가 겹치지 않게 베기 프리뷰를 먼저 닫는다.
            if (!TutorialSlashTimelineEditor.TryClose())
            {
                return;
            }
            var window = GetWindow<TutorialChargePreviewWindow>(Title);
            window.Show(string.IsNullOrEmpty(window._skillId) ? "SK00" : window._skillId);
        }

        [MenuItem("CK/Charge VFX Preview", true)]
        private static bool CanOpen()
        {
            return !EditorApplication.isPlayingOrWillChangePlaymode;
        }

        /// <summary>다른 프리뷰를 열기 전에 호출한다. 사용자가 취소하면 false.</summary>
        internal static bool TryStopAll()
        {
            foreach (var window in Resources.FindObjectsOfTypeAll<TutorialChargePreviewWindow>())
            {
                if (window._root == null)
                {
                    continue;
                }
                if (!window.ConfirmDiscard(true))
                {
                    return false;
                }
                window.Stop();
            }
            return true;
        }

        private void OnEnable()
        {
            saveChangesMessage = "차징 이펙트에 저장하지 않은 변경이 있습니다.";
            EditorApplication.update += Tick;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            EditorSceneManager.sceneClosing += OnSceneClosing;
            Undo.postprocessModifications += OnPropertiesEdited;
            Undo.undoRedoPerformed += MarkDirty;
            EditorApplication.hierarchyChanged += MarkDirty;
            _dirty = true;
        }

        private void OnDisable()
        {
            EditorApplication.update -= Tick;
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            EditorSceneManager.sceneClosing -= OnSceneClosing;
            Undo.postprocessModifications -= OnPropertiesEdited;
            Undo.undoRedoPerformed -= MarkDirty;
            EditorApplication.hierarchyChanged -= MarkDirty;
        }

        private void OnDestroy()
        {
            Stop();
        }

        private void Show(string skillId)
        {
            var battle = Object.FindFirstObjectByType<TutorialBattleController>();
            if (battle == null || battle.BattleCamera == null || battle.PlayerRoot == null)
            {
                EditorUtility.DisplayDialog(Title, "전투 씬을 연 뒤 다시 실행하세요.", "확인");
                return;
            }
            using var settings = new SerializedObject(battle);
            var asset = settings.FindProperty("_basicSkillEnhancement").objectReferenceValue as BasicSkillEnhancementAsset;
            GameObject prefab = asset != null ? asset.GetChargeEffect(skillId) : null;
            if (prefab == null)
            {
                EditorUtility.DisplayDialog(Title, skillId + "에 연결된 차징 이펙트가 없습니다.", "확인");
                return;
            }
            var arena = settings.FindProperty("_battleArena").objectReferenceValue as Transform;
            if (arena == null)
            {
                EditorUtility.DisplayDialog(Title, "전투 아레나가 연결된 씬이 필요합니다.", "확인");
                return;
            }
            if (_root == null)
            {
                BuildStage(battle, settings, arena);
            }

            // 게임과 같은 계산으로 플레이어 차징의 표시 시간과 파티클 속도를 구한다.
            int stage = asset.GetStage(skillId);
            float total = asset.GetPlayerPresentationSeconds(skillId, stage,
                settings.FindProperty("_actionSeconds").floatValue, settings.FindProperty("_attackTempo").floatValue);
            SkillVfxPlacement placement = asset.GetPlacement(skillId, stage, true);
            _duration = Mathf.Max(.05f, total * asset.GetPlayerChargeProgressFraction(skillId, stage, total)
                - Mathf.Max(0f, placement.StartDelay));
            _speed = asset.ChargeEffectSpeed * placement.EffectivePlaybackSpeed;
            _hasManualPlacement = placement.Enabled;
            _skillId = skillId;
            Load(AssetDatabase.GetAssetPath(prefab));
        }

        private void BuildStage(TutorialBattleController battle, SerializedObject settings, Transform arena)
        {
            Vector3 forward = Vector3.ProjectOnPlane(arena.forward, Vector3.up).normalized;
            float spacing = settings.FindProperty("_battleSpacing").floatValue;
            Vector3 home = arena.position - forward * (spacing * 0.5f);
            Vector3 target = arena.position + forward * (spacing * 0.5f);

            _root = new GameObject(RootName) { hideFlags = PreviewFlags };
            EditorSceneManager.MoveGameObjectToScene(_root, battle.gameObject.scene);
            _actor = new GameObject("Player stand-in") { hideFlags = PreviewFlags }.transform;
            _actor.SetParent(_root.transform);
            _actor.SetPositionAndRotation(home, Quaternion.LookRotation(forward));
            CreatePlayerModel(battle.PlayerRoot);

            var cameraObject = new GameObject("Charge Preview Camera") { hideFlags = PreviewFlags };
            cameraObject.transform.SetParent(_root.transform);
            _camera = cameraObject.AddComponent<Camera>();
            _camera.CopyFrom(battle.BattleCamera);
            if (battle.BattleCamera.TryGetComponent(out UniversalAdditionalCameraData source))
            {
                var data = _camera.GetUniversalAdditionalCameraData();
                data.renderPostProcessing = source.renderPostProcessing;
                data.volumeLayerMask = source.volumeLayerMask;
                data.volumeTrigger = source.volumeTrigger;
            }
            Vector2 offset = settings.FindProperty("_battleCameraOffsetXY").vector2Value;
            float distance = settings.FindProperty("_battleCameraDistance").floatValue;
            Pose pose = TutorialBattleCamera.GetBasePose(home, target, new Vector3(offset.x, offset.y, -distance),
                settings.FindProperty("_battleCameraAngles").vector3Value);
            _camera.transform.SetPositionAndRotation(pose.position, pose.rotation);
            _camera.fieldOfView = settings.FindProperty("_battleFieldOfView").floatValue;
            _camera.depth = battle.BattleCamera.depth + 20f;
            _camera.enabled = true;
        }

        private void CreatePlayerModel(Transform playerRoot)
        {
            var source = playerRoot.GetComponentInChildren<Animator>();
            if (source == null)
            {
                return;
            }
            GameObject model = Object.Instantiate(source.gameObject, _actor, false);
            model.hideFlags = PreviewFlags;
            model.transform.localPosition = Quaternion.Inverse(playerRoot.rotation) * (source.transform.position - playerRoot.position);
            model.transform.localRotation = Quaternion.Inverse(playerRoot.rotation) * source.transform.rotation;
            model.transform.localScale = source.transform.lossyScale;
            var animator = model.GetComponent<Animator>();
            AnimationClip idle = animator.runtimeAnimatorController != null
                ? animator.runtimeAnimatorController.animationClips.FirstOrDefault(clip => clip.name.IndexOf("idle", StringComparison.OrdinalIgnoreCase) >= 0)
                : null;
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
            if (idle == null)
            {
                return;
            }
            // 대기 자세 한 프레임만 적용한다.
            var graph = PlayableGraph.Create("Charge Preview Idle");
            AnimationPlayableOutput.Create(graph, "Pose", animator).SetSourcePlayable(AnimationClipPlayable.Create(graph, idle));
            graph.Evaluate(0f);
            graph.Destroy();
        }

        private void Load(string prefabPath)
        {
            if (_effect != null)
            {
                DestroyImmediate(_effect);
            }
            _prefabPath = prefabPath;
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            _effect = (GameObject)PrefabUtility.InstantiatePrefab(prefab, _actor);
            _effect.hideFlags = PreviewFlags;
            // 게임은 차징 이펙트를 플레이어의 자식으로 만들고 위치와 회전을 0으로 둔다.
            _effect.transform.localPosition = Vector3.zero;
            _effect.transform.localRotation = Quaternion.identity;

            _centers = new List<Center>();
            _cameraSideOffset = 0f;
            var placement = _effect.GetComponent<TutorialChargeVfxPlacement>();
            if (placement != null && !_hasManualPlacement)
            {
                using var serialized = new SerializedObject(placement);
                _cameraSideOffset = serialized.FindProperty("_cameraSideOffset").floatValue;
                SerializedProperty list = serialized.FindProperty("_centerEffects");
                for (int i = 0; i < list.arraySize; i++)
                {
                    if (list.GetArrayElementAtIndex(i).objectReferenceValue is Transform center)
                    {
                        var item = new Center { Transform = center, Authored = center.localPosition };
                        Show(item);
                        _centers.Add(item);
                    }
                }
            }
            _time = 0f;
            _lastTick = EditorApplication.timeSinceStartup;
            _dirty = true;
            Selection.activeGameObject = _effect;
        }

        /// <summary>TutorialChargeVfxPlacement와 같은 방식으로 중심 효과를 카메라 쪽 수평 방향으로 민다.</summary>
        private Vector3 GetCameraShift(Transform center, Vector3 authored)
        {
            Transform parent = center.parent;
            Vector3 world = parent.TransformPoint(authored);
            Vector3 toward = Vector3.ProjectOnPlane(_camera.transform.position - world, Vector3.up).normalized;
            return parent.InverseTransformVector(toward * _cameraSideOffset);
        }

        private void Show(Center center)
        {
            center.Transform.localPosition = center.Authored + GetCameraShift(center.Transform, center.Authored);
            center.Shown = center.Transform.localPosition;
        }

        /// <summary>씬에서 옮긴 중심 효과는 움직인 거리만큼 보정 전 위치도 옮긴다.</summary>
        private void SyncCenters()
        {
            foreach (Center center in _centers)
            {
                if (center.Transform == null)
                {
                    continue;
                }
                // 크기가 함께 바뀌면 보정 거리도 달라지므로, 보정값을 역산하지 않고 이동 거리를 쓴다.
                Vector3 moved = center.Transform.localPosition - center.Shown;
                if (moved.sqrMagnitude > 1e-10f)
                {
                    center.Authored += moved;
                    _dirty = true;
                }
                Show(center);
            }
        }

        private void Tick()
        {
            if (_root == null || _effect == null)
            {
                return;
            }
            // 프리팹을 저장하면 인스턴스의 플래그가 풀려 씬에 저장될 수 있다.
            _root.hideFlags = PreviewFlags;
            _effect.hideFlags = PreviewFlags;
            SyncCenters();

            double now = EditorApplication.timeSinceStartup;
            float delta = Mathf.Min(.1f, (float)(now - _lastTick));
            _lastTick = now;
            if (_playing)
            {
                _time = Mathf.Repeat(_time + delta, _duration);
            }
            if (_dirty)
            {
                RefreshChanges();
            }
            if (_playing || _dirty)
            {
                _dirty = false;
                Simulate();
                Repaint();
            }
        }

        private void Simulate()
        {
            foreach (var particle in _effect.GetComponentsInChildren<ParticleSystem>(false))
            {
                // 긴 간격을 한 번에 넘기면 모듈 계산이 달라지므로 프레임 간격으로 나눠 진행한다.
                float remaining = _time * _speed;
                particle.Simulate(0f, false, true, false);
                while (remaining > 0f)
                {
                    float step = Mathf.Min(remaining, 1f / 60f);
                    particle.Simulate(step, false, false, false);
                    remaining -= step;
                }
            }
            EditorApplication.QueuePlayerLoopUpdate();
            SceneView.RepaintAll();
        }

        private void MarkDirty()
        {
            _dirty = true;
        }

        private UndoPropertyModification[] OnPropertiesEdited(UndoPropertyModification[] modifications)
        {
            if (_effect != null && modifications.Any(item => item.currentValue?.target is Component component
                    ? component != null && component.transform.IsChildOf(_effect.transform)
                    : item.currentValue?.target is GameObject target && target.transform.IsChildOf(_effect.transform)))
            {
                _dirty = true;
            }
            return modifications;
        }

        /// <summary>저장하거나 비교하는 동안에는 카메라 보정을 뺀 위치를 인스턴스에 둔다.</summary>
        private T WithAuthoredPositions<T>(Func<T> action)
        {
            SyncCenters();
            foreach (Center center in _centers.Where(item => item.Transform != null))
            {
                center.Transform.localPosition = center.Authored;
                PrefabUtility.RecordPrefabInstancePropertyModifications(center.Transform);
            }
            try
            {
                return action();
            }
            finally
            {
                foreach (Center center in _centers.Where(item => item.Transform != null))
                {
                    Show(center);
                }
            }
        }

        private bool IsPreviewValue(Object target, string propertyPath)
        {
            // 보정만 적용돼 있던 중심 효과는 위치를 되돌려도 override 표시가 남으므로 값이 같으면 제외한다.
            if (propertyPath != "m_LocalPosition" || !(target is Transform transform)
                || !_centers.Any(center => center.Transform == transform))
            {
                return false;
            }
            var source = PrefabUtility.GetCorrespondingObjectFromSource(transform);
            return source != null && (source.localPosition - transform.localPosition).sqrMagnitude < 1e-8f;
        }

        private void RefreshChanges()
        {
            _changes = WithAuthoredPositions(() =>
                TutorialSlashPreviewChanges.Describe(_effect, _prefabPath, IsPreviewValue));
            hasUnsavedChanges = _changes.Count > 0;
        }

        private void Save()
        {
            if (_effect == null)
            {
                return;
            }
            WithAuthoredPositions(() =>
            {
                TutorialSlashPreviewChanges.Apply(_effect, _prefabPath, IsPreviewValue);
                return true;
            });
            float time = _time;
            Load(_prefabPath);
            _time = time;
            _changes.Clear();
            hasUnsavedChanges = false;
        }

        public override void SaveChanges()
        {
            Save();
            base.SaveChanges();
        }

        public override void DiscardChanges()
        {
            _changes.Clear();
            base.DiscardChanges();
        }

        private bool ConfirmDiscard(bool cancelable)
        {
            if (_effect == null)
            {
                return true;
            }
            RefreshChanges();
            if (_changes.Count == 0 || Application.isBatchMode)
            {
                return true;
            }
            string message = $"저장하지 않은 변경이 {_changes.Count}개 있습니다.\n\n" + string.Join("\n", _changes.Take(12));
            if (!cancelable)
            {
                if (EditorUtility.DisplayDialog(Title, message, "프리팹에 저장", "버리기"))
                {
                    Save();
                }
                return true;
            }
            int choice = EditorUtility.DisplayDialogComplex(Title, message, "프리팹에 저장", "취소", "버리기");
            if (choice == 0)
            {
                Save();
            }
            return choice != 1;
        }

        private void Stop()
        {
            if (_root != null)
            {
                DestroyImmediate(_root);
            }
            _root = null;
            _effect = null;
            _centers.Clear();
            _changes.Clear();
            hasUnsavedChanges = false;
            SceneView.RepaintAll();
            EditorApplication.QueuePlayerLoopUpdate();
        }

        private void OnPlayModeChanged(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.ExitingEditMode && _root != null)
            {
                ConfirmDiscard(false);
                Stop();
            }
        }

        private void OnSceneClosing(UnityEngine.SceneManagement.Scene scene, bool removingScene)
        {
            if (_root != null && _root.scene == scene)
            {
                ConfirmDiscard(false);
                Stop();
            }
        }

        private void OnGUI()
        {
            if (_effect == null)
            {
                EditorGUILayout.HelpBox("프리뷰가 꺼져 있습니다. 전투 씬에서 여세요.", MessageType.Info);
                if (GUILayout.Button("차징 프리뷰 열기"))
                {
                    EditorApplication.delayCall += Open;
                }
                return;
            }

            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            DrawSkillSelection();
            EditorGUILayout.HelpBox(
                "Game 뷰에 표시합니다. Hierarchy의 'Charge VFX Edit Preview' 아래에서 직접 고치거나 아래 목록에서 값을 바꾼 뒤 "
                + "'프리팹에 저장'을 누르세요. 카메라는 전투 기본 시점입니다.", MessageType.Info);
            if (_hasManualPlacement)
            {
                EditorGUILayout.HelpBox("이 스킬은 _chargePlacement가 켜져 있어 게임에서는 위치와 크기가 다릅니다.", MessageType.Warning);
            }
            DrawPlayback();
            EditorGUILayout.Space();
            DrawObjects();
            EditorGUILayout.Space();
            DrawChanges();
            EditorGUILayout.EndScrollView();
        }

        private void DrawSkillSelection()
        {
            var battle = Object.FindFirstObjectByType<TutorialBattleController>();
            if (battle == null)
            {
                return;
            }
            using var settings = new SerializedObject(battle);
            var asset = settings.FindProperty("_basicSkillEnhancement").objectReferenceValue as BasicSkillEnhancementAsset;
            if (asset == null)
            {
                return;
            }
            string[] ids = asset.BasicSkillIds.Where(id => asset.GetChargeEffect(id) != null).ToArray();
            string[] labels = ids.Select(id => $"{id} · {asset.GetChargeEffect(id).name}").ToArray();
            int current = Array.IndexOf(ids, _skillId);
            int next = GUILayout.Toolbar(current, labels);
            if (next != current && next >= 0)
            {
                string id = ids[next];
                EditorApplication.delayCall += () =>
                {
                    if (ConfirmDiscard(true))
                    {
                        Show(id);
                    }
                };
            }
        }

        private void DrawPlayback()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(_playing ? "일시정지" : "재생", GUILayout.Width(70f)))
                {
                    _playing = !_playing;
                    _lastTick = EditorApplication.timeSinceStartup;
                    _dirty = true;
                }
                EditorGUI.BeginChangeCheck();
                float time = EditorGUILayout.Slider(_time, 0f, _duration);
                if (EditorGUI.EndChangeCheck())
                {
                    _time = time;
                    _playing = false;
                    _dirty = true;
                }
            }
            EditorGUILayout.LabelField($"게임 표시 시간 {_duration:0.00}초 · 파티클 {_speed:0.##}배속", EditorStyles.miniLabel);
        }

        private void DrawObjects()
        {
            EditorGUILayout.LabelField("이펙트 구성 (위치는 카메라 보정 전의 프리팹 값)", EditorStyles.boldLabel);
            DrawObject(_effect.transform, true);
            foreach (Transform child in _effect.transform)
            {
                DrawObject(child, false);
            }
        }

        private void DrawObject(Transform item, bool isRoot)
        {
            bool expanded = _expanded.Contains(item);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (!isRoot)
                {
                    EditorGUI.BeginChangeCheck();
                    bool active = GUILayout.Toggle(item.gameObject.activeSelf, GUIContent.none, GUILayout.Width(18f));
                    if (EditorGUI.EndChangeCheck())
                    {
                        Undo.RecordObject(item.gameObject, "Toggle Charge Effect");
                        item.gameObject.SetActive(active);
                        PrefabUtility.RecordPrefabInstancePropertyModifications(item.gameObject);
                        _dirty = true;
                    }
                }
                bool next = EditorGUILayout.Foldout(expanded, isRoot ? "전체 크기 (" + item.name + ")" : item.name, true);
                if (next != expanded)
                {
                    if (next)
                    {
                        _expanded.Add(item);
                    }
                    else
                    {
                        _expanded.Remove(item);
                    }
                }
                if (GUILayout.Button("선택", GUILayout.ExpandWidth(false)))
                {
                    Selection.activeGameObject = item.gameObject;
                }
            }
            if (!_expanded.Contains(item))
            {
                return;
            }

            using (new EditorGUI.IndentLevelScope())
            {
                // 루트의 위치와 회전은 게임이 덮어쓰므로 크기만 편집한다.
                Center center = _centers.FirstOrDefault(value => value.Transform == item);
                EditorGUI.BeginChangeCheck();
                Vector3 position = Vector3.zero;
                Vector3 rotation = item.localEulerAngles;
                if (!isRoot)
                {
                    position = EditorGUILayout.Vector3Field("Position", center != null ? center.Authored : item.localPosition);
                    rotation = EditorGUILayout.Vector3Field("Rotation", item.localEulerAngles);
                }
                Vector3 scale = EditorGUILayout.Vector3Field("Scale", item.localScale);
                if (!EditorGUI.EndChangeCheck())
                {
                    return;
                }
                Undo.RecordObjects(new Object[] { item, this }, "Edit Charge Effect");
                if (!isRoot)
                {
                    if (rotation != item.localEulerAngles)
                    {
                        item.localEulerAngles = rotation;
                    }
                    if (center != null)
                    {
                        center.Authored = position;
                        Show(center);
                    }
                    else
                    {
                        item.localPosition = position;
                    }
                }
                item.localScale = scale;
                PrefabUtility.RecordPrefabInstancePropertyModifications(item);
                _dirty = true;
            }
        }

        private void DrawChanges()
        {
            EditorGUILayout.LabelField($"저장하지 않은 변경 ({_changes.Count})", EditorStyles.boldLabel);
            foreach (string change in _changes)
            {
                EditorGUILayout.LabelField(change, EditorStyles.wordWrappedMiniLabel);
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(_changes.Count == 0))
                {
                    if (GUILayout.Button("프리팹에 저장"))
                    {
                        EditorApplication.delayCall += Save;
                    }
                    if (GUILayout.Button("버리기"))
                    {
                        EditorApplication.delayCall += () =>
                        {
                            if (EditorUtility.DisplayDialog(Title, "저장하지 않은 변경을 버릴까요?", "버리기", "취소"))
                            {
                                Load(_prefabPath);
                                hasUnsavedChanges = false;
                            }
                        };
                    }
                }
            }
            using (new EditorGUI.DisabledScope(_changes.Count > 0))
            {
                if (GUILayout.Button("저장된 크기·위치·회전·활성 상태를 다른 색에도 적용"))
                {
                    EditorApplication.delayCall += ConfirmCopyToOtherColors;
                }
            }
        }

        private void ConfirmCopyToOtherColors()
        {
            var battle = Object.FindFirstObjectByType<TutorialBattleController>();
            if (battle == null)
            {
                return;
            }
            using var settings = new SerializedObject(battle);
            var asset = settings.FindProperty("_basicSkillEnhancement").objectReferenceValue as BasicSkillEnhancementAsset;
            if (asset == null)
            {
                return;
            }
            string[] targets = asset.BasicSkillIds.Select(asset.GetChargeEffect).Where(prefab => prefab != null)
                .Select(AssetDatabase.GetAssetPath).Where(path => path != _prefabPath).Distinct().ToArray();
            if (targets.Length == 0 || !EditorUtility.DisplayDialog(Title,
                    "다음 프리팹의 자식 배치와 활성 상태를 덮어쓸까요? 색과 파티클 설정은 바꾸지 않습니다.\n\n" + string.Join("\n", targets),
                    "적용", "취소"))
            {
                return;
            }
            foreach (string path in targets)
            {
                CopyLayout(_prefabPath, path);
            }
        }

        /// <summary>같은 이름의 자식에 배치와 활성 상태를 복사한다. 대상에 없는 자식은 건너뛴다.</summary>
        internal static void CopyLayout(string sourcePath, string targetPath)
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(sourcePath);
            GameObject contents = PrefabUtility.LoadPrefabContents(targetPath);
            try
            {
                contents.transform.localScale = source.transform.localScale;
                foreach (Transform from in source.GetComponentsInChildren<Transform>(true))
                {
                    if (from == source.transform)
                    {
                        continue;
                    }
                    Transform to = contents.transform.Find(AnimationUtility.CalculateTransformPath(from, source.transform));
                    if (to == null)
                    {
                        continue;
                    }
                    to.localPosition = from.localPosition;
                    to.localRotation = from.localRotation;
                    to.localScale = from.localScale;
                    to.gameObject.SetActive(from.gameObject.activeSelf);
                }
                PrefabUtility.SaveAsPrefabAsset(contents, targetPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(contents);
            }
        }
    }
}
