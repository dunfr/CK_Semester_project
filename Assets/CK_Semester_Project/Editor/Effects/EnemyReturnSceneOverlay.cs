using System;
using System.Collections.Generic;
using CK.SemesterProject.Effects;
using CK.SemesterProject.Rendering;
using UnityEditor;
using UnityEditor.Overlays;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace CK.SemesterProject.EditorTools
{
    [Overlay(typeof(SceneView), "ck-enemy-return-preview", "Enemy Return Preview", true,
        defaultDockZone = DockZone.RightColumn, defaultDockPosition = DockPosition.Bottom)]
    internal sealed class EnemyReturnSceneOverlay : IMGUIOverlay, ITransientOverlay
    {
        private static EnemyTeleportReturnPreview _target;
        private static EnemyReturnPreviewSession _session;
        private static bool _needsTargetSearch = true;
        private static bool _playing;
        private static bool _loop = true;
        private static float _speed = 1f;
        private static float _time;
        private static double _lastTick;

        public bool visible => GetTarget() != null;

        public override void OnCreated()
        {
            displayedChanged += OnDisplayChanged;
        }

        public override void OnWillBeDestroyed()
        {
            displayedChanged -= OnDisplayChanged;
            Stop();
        }

        private static void OnDisplayChanged(bool displayed)
        {
            if (!displayed)
                Stop();
        }

        [InitializeOnLoadMethod]
        private static void RegisterCleanup()
        {
            EditorApplication.hierarchyChanged += () => _needsTargetSearch = true;
            EditorApplication.update += Update;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            EditorApplication.quitting += Stop;
            AssemblyReloadEvents.beforeAssemblyReload += Stop;
            EditorSceneManager.activeSceneChangedInEditMode += (_, _) =>
            {
                _needsTargetSearch = true;
                Stop();
            };
            EditorSceneManager.sceneSaving += (scene, _) => StopForScene(scene);
            EditorSceneManager.sceneClosing += (scene, _) => StopForScene(scene);
        }

        public override void OnGUI()
        {
            EnemyTeleportReturnPreview target = GetTarget();
            if (!target)
                return;

            GUILayout.BeginVertical(GUILayout.MinWidth(250f));
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(_playing ? "Pause" : "Play"))
                {
                    if (_playing)
                        _playing = false;
                    else
                        Start(target, _time);
                }
                if (GUILayout.Button("Restart"))
                {
                    Stop();
                    Start(target, 0f);
                }
                using (new EditorGUI.DisabledScope(_session == null))
                    if (GUILayout.Button("Stop"))
                        Stop();
            }

            float oldLabelWidth = EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth = 102f;
            try
            {
                _speed = Mathf.Clamp(EditorGUILayout.DelayedFloatField("Playback Speed", _speed), 0.05f, 5f);
                EditorGUI.BeginChangeCheck();
                float time = EditorGUILayout.Slider("Playback Time", _time, 0f, _session?.Duration ?? target.Duration);
                if (EditorGUI.EndChangeCheck() && EnsureSession(target))
                {
                    _playing = false;
                    _time = time;
                    Sample();
                }
                _loop = EditorGUILayout.Toggle("Loop", _loop);
            }
            finally
            {
                EditorGUIUtility.labelWidth = oldLabelWidth;
            }

            if (GUILayout.Button("Match Game Camera") && containerWindow is SceneView view)
                AlignView(view, target);
            GUILayout.EndVertical();
        }

        private static void AlignView(SceneView view, EnemyTeleportReturnPreview target)
        {
            using var settings = new SerializedObject(target);
            var camera = (Camera)settings.FindProperty("_previewCamera").objectReferenceValue;
            if (!camera)
                return;

            float widthScale = Mathf.Max(1f, camera.aspect / Mathf.Max(0.01f, view.camera.aspect));
            float halfHeight = Mathf.Tan(camera.fieldOfView * Mathf.Deg2Rad * 0.5f) * widthScale;
            view.orthographic = false;
            view.cameraSettings.fieldOfView = 2f * Mathf.Atan(halfHeight) * Mathf.Rad2Deg;
            view.sceneLighting = true;
            view.sceneViewState.showFog = true;
            view.sceneViewState.showImageEffects = true;
            view.AlignViewToObject(camera.transform);
            view.Repaint();
        }

        private static EnemyTeleportReturnPreview GetTarget()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || PrefabStageUtility.GetCurrentPrefabStage() != null)
                return null;
            if (!_needsTargetSearch)
                return _target;

            _needsTargetSearch = false;
            _target = null;
            Scene scene = SceneManager.GetActiveScene();
            if (!scene.isLoaded)
                return null;

            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if ((root.hideFlags & HideFlags.DontSaveInEditor) != 0)
                    continue;
                _target = root.GetComponentInChildren<EnemyTeleportReturnPreview>();
                if (_target)
                    break;
            }
            return _target;
        }

        private static bool EnsureSession(EnemyTeleportReturnPreview target)
        {
            if (_session != null)
                return true;
            try
            {
                _session = new EnemyReturnPreviewSession(target);
                return true;
            }
            catch (Exception error)
            {
                Debug.LogException(error, target);
                return false;
            }
        }

        private static void Start(EnemyTeleportReturnPreview target, float time)
        {
            if (!EnsureSession(target))
                return;

            _lastTick = EditorApplication.timeSinceStartup;
            _time = time >= _session.Duration ? 0f : time;
            _playing = true;
            Sample();
        }

        private static void Update()
        {
            if (_session == null)
                return;
            if (GetTarget() != _session.Source || !SceneView.lastActiveSceneView)
            {
                Stop();
                return;
            }
            if (!_playing)
                return;

            double now = EditorApplication.timeSinceStartup;
            _time += (float)(now - _lastTick) * _speed;
            _lastTick = now;
            if (_time >= _session.Duration)
            {
                _time = _loop ? Mathf.Repeat(_time, _session.Duration) : _session.Duration;
                _playing = _loop;
            }
            Sample();
        }

        private static void Sample()
        {
            try
            {
                _session.Sample(_time);
                SceneView.RepaintAll();
                EditorApplication.QueuePlayerLoopUpdate();
            }
            catch (Exception error)
            {
                Debug.LogException(error, _session.Source);
                Stop();
            }
        }

        private static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.ExitingEditMode)
                Stop();
            _needsTargetSearch = true;
        }

        private static void StopForScene(Scene scene)
        {
            if (_session != null && _session.Source && _session.Source.gameObject.scene == scene)
                Stop();
        }

        private static void Stop()
        {
            _playing = false;
            _time = 0f;
            if (_session == null)
                return;
            _session.Dispose();
            _session = null;
            SceneView.RepaintAll();
            EditorApplication.QueuePlayerLoopUpdate();
        }
    }

    internal sealed class EnemyReturnPreviewSession : IDisposable
    {
        private readonly Dictionary<Renderer, bool> _visibility = new Dictionary<Renderer, bool>();
        private readonly GameObject _stage;
        private readonly EnemyTeleportReturnPreview _preview;

        public EnemyTeleportReturnPreview Source { get; }
        public float Duration => _preview.Duration;

        public EnemyReturnPreviewSession(EnemyTeleportReturnPreview source)
        {
            Source = source;
            using var settings = new SerializedObject(source);
            var actor = (Transform)settings.FindProperty("_actor").objectReferenceValue;
            var model = (GameObject)settings.FindProperty("_model").objectReferenceValue;
            var player = (GameObject)settings.FindProperty("_playerModel").objectReferenceValue;
            if (!actor || !model)
                throw new InvalidOperationException("Assign the enemy actor and model before previewing.");

            // Sample the same component as Play mode, with a private copy of each rig.
            _stage = new GameObject("Enemy Return Scene Preview") { hideFlags = HideFlags.HideAndDontSave };
            _stage.SetActive(false);
            try
            {
                var actorCopy = Object.Instantiate(actor, _stage.transform, true);
                string modelPath = AnimationUtility.CalculateTransformPath(model.transform, actor);
                var modelCopy = string.IsNullOrEmpty(modelPath) ? actorCopy : actorCopy.Find(modelPath);
                if (!modelCopy)
                    throw new InvalidOperationException("The enemy model must be inside the enemy actor.");

                GameObject playerCopy = player ? CopyPlayer(player) : null;
                DisableGameplay(actorCopy.gameObject);
                if (playerCopy)
                    DisableGameplay(playerCopy);

                _preview = _stage.AddComponent<EnemyTeleportReturnPreview>();
                EditorUtility.CopySerialized(source, _preview);
                using var previewSettings = new SerializedObject(_preview);
                previewSettings.FindProperty("_actor").objectReferenceValue = actorCopy;
                previewSettings.FindProperty("_model").objectReferenceValue = modelCopy.gameObject;
                previewSettings.FindProperty("_playerModel").objectReferenceValue = playerCopy;
                previewSettings.ApplyModifiedPropertiesWithoutUndo();

                HideOriginals(model);
                if (player)
                    HideOriginals(player);
                _stage.SetActive(true);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public void Sample(float time) => _preview.Evaluate(time);

        private GameObject CopyPlayer(GameObject player)
        {
            Transform originalParent = player.transform.parent;
            if (!originalParent)
                return Object.Instantiate(player, _stage.transform, true);

            var parent = new GameObject("Player Preview Position").transform;
            parent.SetParent(_stage.transform, false);
            parent.SetPositionAndRotation(originalParent.position, originalParent.rotation);
            parent.localScale = originalParent.lossyScale;
            return Object.Instantiate(player, parent, false);
        }

        private static void DisableGameplay(GameObject root)
        {
            foreach (Behaviour component in root.GetComponentsInChildren<Behaviour>(true))
                if (!(component is CharacterLighting))
                    component.enabled = false;
        }

        private void HideOriginals(GameObject model)
        {
            foreach (Renderer renderer in model.GetComponentsInChildren<Renderer>(true))
            {
                if (_visibility.TryAdd(renderer, renderer.forceRenderingOff))
                    renderer.forceRenderingOff = true;
            }
        }

        public void Dispose()
        {
            foreach (var pair in _visibility)
                if (pair.Key)
                    pair.Key.forceRenderingOff = pair.Value;
            _visibility.Clear();
            if (_stage)
            {
                _stage.SetActive(false);
                Object.DestroyImmediate(_stage);
            }
        }
    }
}
