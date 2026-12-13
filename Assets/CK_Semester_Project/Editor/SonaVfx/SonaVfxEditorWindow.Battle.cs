using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace CK.SemesterProject.EditorTools
{
    // '전투에서 조정' 화면. 실제 동작은 SonaVfxBattleTuner가 하고, 이 창은 버튼과 상태 표시, 플레이 종료 뒤 반영을 맡는다.
    public sealed partial class SonaVfxEditorWindow
    {
        private const float BattleRepaintSeconds = 0.1f;

        [SerializeField] private bool _battleAutoFreeze;
        [SerializeField] private int _battleFreezeFrame = 34;
        [SerializeField] private bool _battleLoop;
        [SerializeField] private bool _battleJumpToSona;

        private Foldout _battleFoldout;
        private IMGUIContainer _battleGui;
        private double _battleRepaintAt;

        private VisualElement BuildBattleTuning()
        {
            _battleFoldout = new Foldout
            {
                text = "전투에서 조정 (플레이 중)",
                value = EditorApplication.isPlaying || SonaVfxBattleTuner.Adjustments.Count > 0
            };
            _battleFoldout.style.marginTop = 6f;
            _battleGui = new IMGUIContainer(DrawBattleTuning);
            _battleFoldout.Add(_battleGui);
            return _battleFoldout;
        }

        private void EnableBattleTuning()
        {
            EditorApplication.update += TickBattleTuning;
            EditorApplication.playModeStateChanged += OnBattlePlayModeChanged;
            // 플레이를 끄면서 스크립트가 다시 로드된 뒤에도 예약해 둔 반영을 이어서 한다.
            if (!EditorApplication.isPlayingOrWillChangePlaymode && SonaVfxBattleTuner.ApplyAfterPlayRequested)
            {
                EditorApplication.delayCall += ApplyBattleTuningAfterPlay;
            }
        }

        private void DisableBattleTuning()
        {
            EditorApplication.update -= TickBattleTuning;
            EditorApplication.playModeStateChanged -= OnBattlePlayModeChanged;
            // 창이 닫히면 멈춰 둔 게임을 풀 방법이 없으므로 여기서 푼다.
            SonaVfxBattleTuner.Shutdown();
        }

        private void TickBattleTuning()
        {
            SonaVfxBattleTuner.AutoFreeze = _battleAutoFreeze;
            SonaVfxBattleTuner.AutoFreezeFrame = _battleFreezeFrame;
            // 플레이 중이 아닐 때는 남은 상태만 지우고 바로 돌아온다.
            SonaVfxBattleTuner.Tick();
            SonaVfxBattleShortcut.Tick(_battleJumpToSona);
            if (!EditorApplication.isPlaying)
            {
                return;
            }
            if (_battleGui != null && EditorApplication.timeSinceStartup >= _battleRepaintAt)
            {
                _battleRepaintAt = EditorApplication.timeSinceStartup + BattleRepaintSeconds;
                _battleGui.MarkDirtyRepaint();
            }
        }

        private void OnBattlePlayModeChanged(PlayModeStateChange change)
        {
            switch (change)
            {
                case PlayModeStateChange.EnteredPlayMode:
                    if (_battleFoldout != null)
                    {
                        _battleFoldout.value = true;
                    }
                    break;
                case PlayModeStateChange.ExitingPlayMode:
                    SonaVfxBattleTuner.NotifyExitingPlayMode();
                    break;
                case PlayModeStateChange.EnteredEditMode:
                    if (SonaVfxBattleTuner.ApplyAfterPlayRequested)
                    {
                        EditorApplication.delayCall += ApplyBattleTuningAfterPlay;
                    }
                    break;
            }
            _battleGui?.MarkDirtyRepaint();
        }

        private void ApplyBattleTuningAfterPlay()
        {
            if (!SonaVfxBattleTuner.ApplyAfterPlayRequested || EditorApplication.isPlayingOrWillChangePlaymode)
            {
                return;
            }
            SonaVfxBattleTuner.ClearApplyAfterPlay();
            ApplyBattleTuning();
        }

        private void ApplyBattleTuning()
        {
            // 미리보기 중에 값을 쓰면 Timeline이 미리보기를 끝낼 때 되돌릴 수 있으므로, 먼저 미리보기를 끈다.
            LeaveTimelinePreview();
            bool applied = SonaVfxBattleTuner.ApplyToWorkbench(out string message);
            if (applied)
            {
                Debug.Log("[소나 이펙트 에디터] " + message);
            }
            else
            {
                Debug.LogWarning("[소나 이펙트 에디터] " + message);
            }
            ShowNotification(new GUIContent(message), 4d);
            _director = null;
            _searchDirector = true;
            _effectSignature = null;
            Refresh();
            _battleGui?.MarkDirtyRepaint();
        }

        private void DrawBattleTuning()
        {
            bool playing = EditorApplication.isPlaying;
            IReadOnlyList<SonaVfxBattleTuner.Adjustment> adjustments = SonaVfxBattleTuner.Adjustments;
            float labelWidth = EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth = 60f;

            EditorGUILayout.HelpBox(GetBattleStatus(playing), MessageType.None);

            _battleJumpToSona = EditorGUILayout.ToggleLeft(
                new GUIContent("플레이를 시작하면 바로 소나전으로 이동 (임시)",
                    "켜 두면 플레이를 시작할 때 시작 연출과 첫 전투(경비병)를 건너뛰고 보스룸에 들어가 소나전을 시작합니다. "
                    + "게임 코드와 씬은 바뀌지 않습니다. 이 창이 열려 있을 때만 동작하고, 플레이 도중에 켜면 다음 플레이부터 적용됩니다."),
                _battleJumpToSona);
            using (new EditorGUILayout.HorizontalScope())
            {
                _battleAutoFreeze = EditorGUILayout.ToggleLeft(
                    new GUIContent("소나 공격 때 자동으로 멈춤", "켜 두면 소나가 공격할 때마다 오른쪽 프레임에서 게임을 멈춥니다. 창을 닫으면 멈추지 않습니다."),
                    _battleAutoFreeze, GUILayout.MinWidth(150f));
                using (new EditorGUI.DisabledScope(!_battleAutoFreeze))
                {
                    _battleFreezeFrame = Mathf.Max(0, EditorGUILayout.IntField(
                        new GUIContent("프레임", "멈출 프레임(이펙트 목록의 프레임과 같은 기준)."), _battleFreezeFrame, GUILayout.Width(110f)));
                }
            }

            if (playing && _battleAutoFreeze && SonaVfxBattleTuner.LastFrame > 0 && _battleFreezeFrame > SonaVfxBattleTuner.LastFrame)
            {
                EditorGUILayout.HelpBox($"이펙트는 {SonaVfxBattleTuner.LastFrame}프레임에서 끝납니다. 그보다 뒤 프레임에서는 멈추지 않습니다.", MessageType.Warning);
            }

            if (playing)
            {
                DrawBattleTransport();
                DrawBattleEffects();
            }
            DrawBattleAdjustments(playing, adjustments);
            EditorGUIUtility.labelWidth = labelWidth;
        }

        private static string GetBattleStatus(bool playing)
        {
            if (!playing)
            {
                return "플레이 모드에서 소나 보스전에 들어가면 쓸 수 있습니다.\n"
                    + "소나 공격을 멈춰 놓고 씬 뷰에서 이펙트를 옮기면, 실제 전투 화면(게임 뷰)에서 바로 확인됩니다. "
                    + "다 고친 뒤 '작업 씬에 반영'을 누르면 작업 씬에 저장되고 전투 이펙트도 다시 만들어집니다.";
            }
            int last = SonaVfxBattleTuner.LastFrame;
            int frame = Mathf.RoundToInt(SonaVfxBattleTuner.CurrentFrame);
            if (SonaVfxBattleTuner.IsFrozen)
            {
                return SonaVfxBattleTuner.IsReplaying
                    ? $"다시 보는 중 · {frame} / {last} 프레임"
                    : $"멈춤 · {frame} / {last} 프레임\n아래에서 이펙트를 선택해 씬 뷰에서 옮기세요. 옮긴 값은 다음 공격에도 그대로 적용됩니다.";
            }
            return SonaVfxBattleTuner.IsAttackPlaying
                ? $"소나 공격 재생 중 · {frame} / {last} 프레임"
                : "소나의 공격을 기다리는 중입니다. 소나가 공격하면 '지금 멈춤'이나 자동 멈춤으로 멈출 수 있습니다.";
        }

        private void DrawBattleTransport()
        {
            bool frozen = SonaVfxBattleTuner.IsFrozen;
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(frozen || !SonaVfxBattleTuner.IsAttackPlaying))
                {
                    if (GUILayout.Button(new GUIContent("지금 멈춤", "소나 공격을 지금 프레임에서 멈춥니다.")))
                    {
                        if (!SonaVfxBattleTuner.Freeze())
                        {
                            ShowNotification(new GUIContent("지금은 멈출 수 없습니다\n(게임이 이미 멈춰 있거나 소나 공격 중이 아님)"));
                        }
                    }
                }
                using (new EditorGUI.DisabledScope(!frozen))
                {
                    if (GUILayout.Button(new GUIContent("이어서 재생", "멈춘 순간으로 돌아가 전투를 이어서 진행합니다.")))
                    {
                        SonaVfxBattleTuner.Resume();
                    }
                }
            }
            if (!frozen)
            {
                return;
            }

            int last = SonaVfxBattleTuner.LastFrame;
            int frame = Mathf.Clamp(Mathf.RoundToInt(SonaVfxBattleTuner.CurrentFrame), 0, last);
            using (new EditorGUI.DisabledScope(SonaVfxBattleTuner.IsReplaying))
            {
                EditorGUI.BeginChangeCheck();
                int moved = EditorGUILayout.IntSlider("프레임", frame, 0, last);
                if (EditorGUI.EndChangeCheck())
                {
                    SonaVfxBattleTuner.Seek(moved);
                }
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(SonaVfxBattleTuner.IsReplaying))
                {
                    if (GUILayout.Button("< 이전", GUILayout.Width(60f)))
                    {
                        SonaVfxBattleTuner.Seek(frame - 1);
                    }
                    if (GUILayout.Button("다음 >", GUILayout.Width(60f)))
                    {
                        SonaVfxBattleTuner.Seek(frame + 1);
                    }
                }
                if (SonaVfxBattleTuner.IsReplaying)
                {
                    if (GUILayout.Button(new GUIContent("다시 보기 중지", "보던 프레임으로 돌아갑니다.")))
                    {
                        SonaVfxBattleTuner.StopReplay();
                    }
                }
                else if (GUILayout.Button(new GUIContent("처음부터 다시 보기", "멈춘 채로 소나 공격과 이펙트를 처음부터 실제 속도로 다시 재생합니다. 전투는 진행되지 않습니다.")))
                {
                    SonaVfxBattleTuner.StartReplay(_battleLoop);
                }
                _battleLoop = GUILayout.Toggle(_battleLoop, new GUIContent("반복", "다시 보기를 멈출 때까지 되풀이합니다."), GUILayout.Width(48f));
            }
        }

        private void DrawBattleEffects()
        {
            IReadOnlyList<SonaVfxBattleTuner.EffectInfo> effects = SonaVfxBattleTuner.Effects;
            GUILayout.Space(6f);
            EditorGUILayout.LabelField("이펙트", EditorStyles.boldLabel);
            if (effects.Count == 0)
            {
                EditorGUILayout.LabelField("전투 이펙트 프리팹을 찾지 못했습니다. 작업 씬에서 '작업 저장'을 한 번 누르세요.", EditorStyles.wordWrappedMiniLabel);
                return;
            }
            float seconds = SonaVfxBattleTuner.CurrentFrame / SonaVfxBattleTuner.FrameRate;
            foreach (SonaVfxBattleTuner.EffectInfo effect in effects)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    string state = effect.IsMuted ? "트랙 꺼짐"
                        : effect.Live == null ? string.Empty
                        : SonaVfxBattleTuner.IsAttackPlaying && effect.IsVisibleAt(seconds) ? "지금 보임" : "안 보임";
                    EditorGUILayout.LabelField(effect.Name, GUILayout.MinWidth(90f));
                    GUILayout.Label(state, EditorStyles.miniLabel, GUILayout.Width(56f));
                    using (new EditorGUI.DisabledScope(effect.Live == null))
                    {
                        if (GUILayout.Button(new GUIContent("선택", "전투 중인 이 이펙트를 씬에서 선택합니다. 멈춰 있고 지금 안 보이면 보이는 프레임으로 옮깁니다."),
                            GUILayout.Width(SmallButtonWidth)))
                        {
                            SelectBattleEffect(effect);
                        }
                    }
                }
            }
            EditorGUILayout.LabelField("이펙트 안쪽 오브젝트는 Hierarchy에서 직접 골라 옮겨도 기억합니다. 위치·회전·크기만 반영됩니다.",
                EditorStyles.wordWrappedMiniLabel);
        }

        private static void SelectBattleEffect(SonaVfxBattleTuner.EffectInfo effect)
        {
            if (!SonaVfxBattleTuner.Select(effect.Key) || effect.Live == null)
            {
                return;
            }
            EditorGUIUtility.PingObject(effect.Live);
            SceneView sceneView = SceneView.lastActiveSceneView;
            if (sceneView != null)
            {
                sceneView.Frame(new Bounds(effect.Live.transform.position, Vector3.one * 3f), false);
            }
        }

        private void DrawBattleAdjustments(bool playing, IReadOnlyList<SonaVfxBattleTuner.Adjustment> adjustments)
        {
            GUILayout.Space(6f);
            EditorGUILayout.LabelField($"바꾼 트랜스폼 ({adjustments.Count})", EditorStyles.boldLabel);
            if (adjustments.Count == 0)
            {
                EditorGUILayout.LabelField("아직 바꾼 것이 없습니다.", EditorStyles.miniLabel);
                return;
            }
            SonaVfxBattleTuner.Adjustment reverted = null;
            foreach (SonaVfxBattleTuner.Adjustment adjustment in adjustments)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    using (new EditorGUILayout.VerticalScope())
                    {
                        EditorGUILayout.LabelField(adjustment.Label);
                        EditorGUILayout.LabelField(SonaVfxBattleTuner.Describe(adjustment), EditorStyles.wordWrappedMiniLabel);
                    }
                    if (GUILayout.Button(new GUIContent("되돌리기", "이 조정을 버리고 원래 값으로 돌립니다."), GUILayout.Width(64f)))
                    {
                        reverted = adjustment;
                    }
                }
            }
            if (reverted != null)
            {
                SonaVfxBattleTuner.Revert(reverted);
                GUIUtility.ExitGUI();
            }

            GUILayout.Space(4f);
            using (new EditorGUILayout.HorizontalScope())
            {
                string applyText = playing ? "작업 씬에 반영 (플레이 종료)" : "작업 씬에 반영";
                if (GUILayout.Button(new GUIContent(applyText, "바꾼 값을 작업 씬의 같은 이펙트에 쓰고, 작업 씬을 저장하고, 전투 이펙트 프리팹을 다시 만듭니다.")))
                {
                    string question = (playing ? "플레이를 끄고, " : string.Empty)
                        + $"바꾼 트랜스폼 {adjustments.Count}개를 작업 씬에 반영합니다.\n작업 씬을 저장하고 전투 이펙트 프리팹도 다시 만듭니다.";
                    if (EditorUtility.DisplayDialog(Title, question, "반영", "취소"))
                    {
                        if (playing)
                        {
                            SonaVfxBattleTuner.RequestApplyAfterPlay();
                        }
                        else
                        {
                            EditorApplication.delayCall += ApplyBattleTuning;
                        }
                    }
                    GUIUtility.ExitGUI();
                }
                if (GUILayout.Button(new GUIContent("모두 되돌리기", "바꾼 값을 전부 버립니다."), GUILayout.Width(96f)))
                {
                    if (EditorUtility.DisplayDialog(Title, $"바꾼 트랜스폼 {adjustments.Count}개를 모두 버릴까요?", "버리기", "취소"))
                    {
                        SonaVfxBattleTuner.RevertAll();
                    }
                    GUIUtility.ExitGUI();
                }
            }
        }
    }
}
