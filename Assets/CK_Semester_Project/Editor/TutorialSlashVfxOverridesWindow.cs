using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Timeline;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace CK.SemesterProject.Editor
{
    internal sealed class TutorialSlashVfxOverridesWindow : EditorWindow
    {
        private readonly HashSet<GameObject> _expanded = new HashSet<GameObject>();
        private Vector2 _scroll;

        [MenuItem("CK/Slash Follow VFX Overrides")]
        internal static void Open()
        {
            GetWindow<TutorialSlashVfxOverridesWindow>(TutorialSlashTimelineEditor.Current.WindowTitle);
        }

        private void OnInspectorUpdate()
        {
            Repaint();
        }

        private void OnGUI()
        {
            PlayableDirector director = TutorialSlashTimelineEditor.PreviewDirector;
            if (director == null)
            {
                EditorGUILayout.HelpBox("프리뷰가 열려 있지 않습니다. 전투 씬에서 타임라인을 여세요.", MessageType.Info);
                DrawOpenButton("Slash Follow Timeline 열기", TutorialSlashTimelineEditor.First);
                DrawOpenButton("Slash Follow Timeline 2 열기", TutorialSlashTimelineEditor.Second);
                return;
            }
            if (titleContent.text != TutorialSlashTimelineEditor.Current.WindowTitle)
            {
                titleContent = new GUIContent(TutorialSlashTimelineEditor.Current.WindowTitle);
            }

            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            DrawConnection(director);
            DrawChanges();
            EditorGUILayout.Space();
            DrawEffects(director);
            EditorGUILayout.EndScrollView();
        }

        private static void DrawOpenButton(string label, TutorialSlashTimelineEditor.Variant variant)
        {
            if (GUILayout.Button(label))
            {
                EditorApplication.delayCall += () => EditorApplication.ExecuteMenuItem(variant.MenuPath);
            }
        }

        private static void DrawConnection(PlayableDirector director)
        {
            if (!TutorialSlashTimelineEditor.IsLive)
            {
                EditorGUILayout.HelpBox(
                    "스크립트 재컴파일로 프리뷰가 멈췄습니다. 아래 변경을 저장하거나 버리면 다시 열 수 있습니다.",
                    MessageType.Warning);
                return;
            }

            EditorGUILayout.HelpBox(
                $"씬의 '{TutorialSlashTimelineEditor.Current.PreviewName}' 아래에서 오브젝트·파티클을 수정, 추가, 삭제한 뒤 "
                + $"'프리팹에 저장'을 눌러야 {TutorialSlashTimelineEditor.Current.PrefabName}에 남습니다.",
                MessageType.Info);
            if (TimelineEditor.inspectedDirector != director)
            {
                EditorGUILayout.HelpBox("Timeline 창이 다른 대상을 보고 있어 프리뷰가 멈춰 있습니다.", MessageType.Warning);
                if (GUILayout.Button("Timeline 창에 다시 연결"))
                {
                    EditorApplication.delayCall += TutorialSlashTimelineEditor.ConnectTimelineWindow;
                }
            }
            else if (GUILayout.Button("이펙트 다시 그리기"))
            {
                TutorialSlashTimelineEditor.RefreshPreview();
            }
        }

        private static void DrawChanges()
        {
            IReadOnlyList<string> changes = TutorialSlashTimelineEditor.PendingChanges;
            EditorGUILayout.Space();
            EditorGUILayout.LabelField($"저장하지 않은 변경 ({changes.Count})", EditorStyles.boldLabel);
            foreach (string change in changes)
            {
                EditorGUILayout.LabelField(change, EditorStyles.wordWrappedMiniLabel);
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(changes.Count == 0))
                {
                    if (GUILayout.Button("프리팹에 저장"))
                    {
                        EditorApplication.delayCall += TutorialSlashTimelineEditor.SaveToPrefab;
                    }
                }
                if (GUILayout.Button("버리고 다시 불러오기"))
                {
                    EditorApplication.delayCall += ConfirmDiscard;
                }
            }
        }

        private static void ConfirmDiscard()
        {
            int count = TutorialSlashTimelineEditor.PendingChanges.Count;
            if (count == 0 || EditorUtility.DisplayDialog(TutorialSlashTimelineEditor.Current.WindowTitle,
                    $"저장하지 않은 변경 {count}개를 버릴까요?", "버리기", "취소"))
            {
                TutorialSlashTimelineEditor.DiscardAndReopen();
            }
        }

        private void DrawEffects(PlayableDirector director)
        {
            if (director.playableAsset is not TimelineAsset timeline)
            {
                return;
            }

            var clips = timeline.GetOutputTracks().OfType<ControlTrack>()
                .SelectMany(track => track.GetClips().Select(clip => (
                    track, clip,
                    effect: ((ControlPlayableAsset)clip.asset).sourceGameObject.Resolve(director))))
                .OrderBy(item => item.clip.start)
                .ToList();

            var effects = clips.Where(item => item.effect != null).GroupBy(item => item.effect).ToList();
            EditorGUILayout.LabelField($"타임라인 이펙트 ({effects.Count})", EditorStyles.boldLabel);
            foreach (var group in effects)
            {
                GameObject effect = group.Key;
                bool expanded = _expanded.Contains(effect);
                using (new EditorGUILayout.HorizontalScope())
                {
                    bool next = EditorGUILayout.Foldout(expanded, $"{effect.name}  ({group.First().clip.start:0.00}s)", true);
                    if (next != expanded)
                    {
                        if (next)
                        {
                            _expanded.Add(effect);
                        }
                        else
                        {
                            _expanded.Remove(effect);
                        }
                    }
                    if (GUILayout.Button("선택", GUILayout.ExpandWidth(false)))
                    {
                        Selection.activeGameObject = effect;
                        EditorGUIUtility.PingObject(effect);
                    }
                    if (GUILayout.Button("시간 이동", GUILayout.ExpandWidth(false)))
                    {
                        TutorialSlashTimelineEditor.Seek(group.First().clip.start);
                    }
                }

                if (!_expanded.Contains(effect))
                {
                    continue;
                }
                using (new EditorGUI.IndentLevelScope())
                {
                    foreach (var item in group)
                    {
                        EditorGUILayout.LabelField(
                            $"{item.track.name} · {item.clip.start:0.00}–{item.clip.end:0.00}s"
                            + (item.track.muted ? " (음소거)" : string.Empty), EditorStyles.miniLabel);
                    }
                    if (!effect.transform.IsChildOf(director.transform))
                    {
                        EditorGUILayout.HelpBox("프리뷰 바깥의 오브젝트라 프리팹에 저장되지 않습니다.", MessageType.Warning);
                    }
                    else
                    {
                        DrawTransform(effect.transform);
                    }
                }
            }

            var missing = clips.Where(item => item.effect == null)
                .Select(item => $"{item.track.name} · {item.clip.displayName} ({item.clip.start:0.00}s)")
                .ToList();
            if (missing.Count > 0)
            {
                EditorGUILayout.Space();
                EditorGUILayout.HelpBox(
                    $"대상 오브젝트가 없는 클립 {missing.Count}개 (재생되지 않음)\n" + string.Join("\n", missing),
                    MessageType.Warning);
            }
        }

        private static void DrawTransform(Transform effect)
        {
            EditorGUI.BeginChangeCheck();
            Vector3 position = EditorGUILayout.Vector3Field("Local Position", effect.localPosition);
            Vector3 rotation = EditorGUILayout.Vector3Field("Local Rotation", effect.localEulerAngles);
            Vector3 scale = EditorGUILayout.Vector3Field("Local Scale", effect.localScale);
            if (!EditorGUI.EndChangeCheck())
            {
                return;
            }

            Undo.RecordObject(effect, "Edit Slash Follow VFX");
            effect.SetLocalPositionAndRotation(position,
                rotation == effect.localEulerAngles ? effect.localRotation : Quaternion.Euler(rotation));
            effect.localScale = scale;
            PrefabUtility.RecordPrefabInstancePropertyModifications(effect);
        }
    }
}
