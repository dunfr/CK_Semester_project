using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using CK.SemesterProject.SkillSequence;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.Timeline;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.Timeline;
using UnityEngine.UIElements;

namespace CK.SemesterProject.EditorTools
{
    /// <summary>
    /// 소나 이펙트 에디터(CK > 소나 이펙트 에디터). 소나 모델·애니메이션 복사본이 놓인 전용 작업 씬에서
    /// 공격 애니메이션을 프레임 단위로 넘겨 보며 이펙트를 붙이고 고친다.
    /// 재생·미리보기는 Unity Timeline 창이 맡고, 이 창은 작업 환경 준비와 이펙트 추가·시점 조절·저장을 맡는다.
    /// 이펙트는 씬에 실제 오브젝트로 생기므로 위치·회전·파티클 값은 씬 뷰와 Inspector에서 바로 고친다.
    /// 원본(BossSona 프리팹, 공격 FBX, 머티리얼)은 읽기만 하고 고치지 않는다.
    /// </summary>
    public sealed partial class SonaVfxEditorWindow : EditorWindow
    {
        private const string Title = "소나 이펙트 에디터";
        private const string UndoAdd = "소나 이펙트 추가";
        private const string UndoDelete = "소나 이펙트 삭제";
        private const string UndoTiming = "소나 이펙트 시점 수정";
        private const float NumberWidth = 52f;
        private const float SmallButtonWidth = 44f;

        private enum AnchorKind
        {
            World,
            Root,
            Bone,
            Selection
        }

        private readonly struct AnchorOption
        {
            public AnchorOption(string label, AnchorKind kind, string boneName = null)
            {
                Label = label;
                Kind = kind;
                BoneName = boneName;
            }

            public string Label { get; }
            public AnchorKind Kind { get; }
            public string BoneName { get; }
        }

        private sealed class EffectEntry
        {
            public ControlTrack Track;
            public TimelineClip Clip;
            public ControlPlayableAsset Asset;
            public GameObject Target;
        }

        // 본 이름은 소나 FBX(3ds Max Biped) 기준. 낫은 왼손 아래 boss_prop 메시다.
        private static readonly AnchorOption[] Anchors =
        {
            new AnchorOption("낫 (따라 움직임)", AnchorKind.Bone, "boss_prop"),
            new AnchorOption("왼손 · 낫 쥔 손 (따라 움직임)", AnchorKind.Bone, "Bip001 L Hand"),
            new AnchorOption("오른손 (따라 움직임)", AnchorKind.Bone, "Bip001 R Hand"),
            new AnchorOption("머리 (따라 움직임)", AnchorKind.Bone, "Bip001 Head"),
            new AnchorOption("가슴 (따라 움직임)", AnchorKind.Bone, "Bip001 Spine2"),
            new AnchorOption("소나 발밑 (소나 기준 고정)", AnchorKind.Root),
            new AnchorOption("월드 (바닥 기준 고정)", AnchorKind.World),
            new AnchorOption("씬에서 선택한 오브젝트", AnchorKind.Selection)
        };

        [SerializeField] private GameObject _effectPrefab;
        [SerializeField] private int _anchorIndex;
        [SerializeField] private bool _lockedTimeline;
        [SerializeField] private bool _timelineWasLocked;

        private readonly List<EffectEntry> _effects = new List<EffectEntry>();
        private PlayableDirector _director;
        private bool _searchDirector = true;
        private string _effectSignature;
        private HelpBox _status;
        private Button _createButton;
        private Button _openButton;
        private Button _timelineButton;
        private Button _playButton;
        private VisualElement _workArea;
        private SliderInt _frameSlider;
        private Label _frameLabel;
        private VisualElement _effectList;

        [MenuItem("CK/소나 이펙트 에디터")]
        private static void Open()
        {
            SonaVfxEditorWindow window = GetWindow<SonaVfxEditorWindow>(Title);
            window.Show();
            window.Focus();
            // 창만 뜨면 들어간 것처럼 보이지 않으므로, 메뉴를 누르면 소나가 있는 작업 씬까지 바로 들어간다.
            window.EnterWorkbench();
        }

        /// <summary>복사본이 없으면 만들고, 작업 씬이 열려 있지 않으면 연다(바뀐 씬이 있으면 저장할지 먼저 묻는다).</summary>
        private void EnterWorkbench()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                ShowNotification(new GUIContent("플레이 모드를 끄면\n작업 씬으로 들어갈 수 있습니다"));
                return;
            }
            if (!SonaVfxWorkbench.IsCreated && !SonaVfxWorkbench.EnsureCreated(out string error))
            {
                EditorUtility.DisplayDialog(Title, error, "확인");
                return;
            }
            _director = null;
            _searchDirector = true;
            if (GetDirector() == null)
            {
                OpenWorkbench();
            }
            else
            {
                ConnectTimeline();
                Refresh();
            }
        }

        #region Unity 이벤트

        private void OnEnable()
        {
            titleContent = new GUIContent(Title);
            minSize = new Vector2(360f, 420f);
            EditorApplication.hierarchyChanged += MarkSearchDirector;
            EditorSceneManager.sceneOpened += OnSceneOpened;
            EditorSceneManager.sceneClosed += OnSceneClosed;
            Undo.undoRedoPerformed += OnUndoRedo;
            EnableBattleTuning();
        }

        private void OnDisable()
        {
            DisableBattleTuning();
            if (_bloodMaterialEditor) DestroyImmediate(_bloodMaterialEditor);
            EditorApplication.hierarchyChanged -= MarkSearchDirector;
            EditorSceneManager.sceneOpened -= OnSceneOpened;
            EditorSceneManager.sceneClosed -= OnSceneClosed;
            Undo.undoRedoPerformed -= OnUndoRedo;
        }

        // 창을 닫을 때만 호출된다(스크립트 재컴파일 때는 호출되지 않는다). 잠갔던 Timeline 창을 원래대로 돌린다.
        private void OnDestroy()
        {
            ReleaseTimeline();
        }

        /// <summary>잠갔던 Timeline 창을 원래 상태로 돌려, 다른 타임라인을 다시 볼 수 있게 한다.</summary>
        private void ReleaseTimeline()
        {
            if (!_lockedTimeline)
            {
                return;
            }
            _lockedTimeline = false;
            TimelineEditorWindow timelineWindow = TimelineEditor.GetWindow();
            if (timelineWindow != null)
            {
                timelineWindow.locked = _timelineWasLocked;
            }
        }

        private void CreateGUI()
        {
            var scroll = new ScrollView();
            scroll.style.paddingLeft = 6f;
            scroll.style.paddingRight = 6f;
            scroll.style.paddingTop = 6f;
            scroll.style.paddingBottom = 6f;
            rootVisualElement.Add(scroll);

            _status = new HelpBox(string.Empty, HelpBoxMessageType.Info);
            scroll.Add(_status);

            VisualElement setup = Row();
            _createButton = Grow(new Button(CreateWorkbench) { text = "복사본·작업 씬 만들기" });
            _openButton = Grow(new Button(OpenWorkbench) { text = "작업 씬 열기" });
            _timelineButton = Grow(new Button(() => ConnectTimeline()) { text = "Timeline 창 연결" });
            setup.Add(_createButton);
            setup.Add(_openButton);
            setup.Add(_timelineButton);
            scroll.Add(setup);

            scroll.Add(BuildLocations());
            // 작업 영역은 플레이 중에 꺼지므로, 플레이 중에 쓰는 '전투에서 조정'은 그 밖에 둔다.
            scroll.Add(BuildBattleTuning());

            _workArea = new VisualElement();
            scroll.Add(_workArea);
            BuildTransport(_workArea);
            BuildAddEffect(_workArea);
            BuildEffectList(_workArea);
            var verticalSlash = new Foldout { text = "세로 슬래쉬 · 기본색 (HDR)", value = false };
            verticalSlash.Add(new IMGUIContainer(DrawVerticalSlashColor));
            _workArea.Add(verticalSlash);
            var circularGlow = new Foldout { text = "원형 글로우 · 머티리얼", value = false };
            circularGlow.Add(new IMGUIContainer(DrawCircularGlowOpacity));
            _workArea.Add(circularGlow);
            var blood = new Foldout { text = "혈액 파티클 · 레이어 및 재질", value = false };
            blood.Add(new IMGUIContainer(DrawBloodControls));
            _workArea.Add(blood);

            // Timeline 창에서 바꾼 시간·클립도 따라가도록 주기적으로 맞춘다.
            rootVisualElement.schedule.Execute(Refresh).Every(150);
            Refresh();
        }

        private static void DrawCircularGlowOpacity()
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(
                SonaVfxWorkbench.EffectsFolder + "/M_CircularGlow.mat");
            if (!material || !material.HasProperty("_BaseColor"))
                return;

            Color color = material.GetColor("_BaseColor");
            EditorGUI.BeginChangeCheck();
            float opacity = EditorGUILayout.Slider(
                new GUIContent("불투명도 (%)", "M_CircularGlow의 Base Map 색상 알파를 조절합니다."),
                color.a * 100f, 0f, 100f);
            if (!EditorGUI.EndChangeCheck())
                return;

            Undo.RecordObject(material, "원형 글로우 불투명도");
            color.a = opacity / 100f;
            material.SetColor("_BaseColor", color);
            EditorUtility.SetDirty(material);
            SceneView.RepaintAll();
        }

        private void DrawVerticalSlashColor()
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(
                SonaVfxWorkbench.EffectsFolder + "/M_VerticalSlash.mat");
            if (!material || !material.HasProperty("_BaseColor"))
                return;

            EditorGUI.BeginChangeCheck();
            Color color = EditorGUILayout.ColorField(
                new GUIContent("기본색 (HDR)", "Intensity로 메시의 명암을 유지하면서 밝기를 조절합니다."),
                material.GetColor("_BaseColor"), true, false, true);
            if (!EditorGUI.EndChangeCheck())
                return;

            Undo.RecordObject(material, "세로 슬래쉬 기본색");
            material.SetColor("_BaseColor", color);
            material.SetColor("_EmissionColor", Color.black);
            material.DisableKeyword("_EMISSION");
            material.globalIlluminationFlags |= MaterialGlobalIlluminationFlags.EmissiveIsBlack;
            EditorUtility.SetDirty(material);
            SceneView.RepaintAll();
        }

        private void MarkSearchDirector()
        {
            _searchDirector = true;
        }

        private void OnSceneOpened(Scene scene, OpenSceneMode mode)
        {
            _searchDirector = true;
        }

        private void OnSceneClosed(Scene scene)
        {
            _searchDirector = true;
        }

        private void OnUndoRedo()
        {
            _searchDirector = true;
            _effectSignature = null;
        }

        #endregion

        #region 화면 구성

        private VisualElement BuildLocations()
        {
            var foldout = new Foldout { text = "파일 위치", value = false };
            foldout.style.marginTop = 6f;

            foldout.Add(Note("복사본 — 여기 있는 것만 고칩니다. 게임에는 영향이 없습니다."));
            foldout.Add(LocationRow("모델 프리팹", SonaVfxWorkbench.ModelPrefabPath));
            foldout.Add(LocationRow("머티리얼", SonaVfxWorkbench.MaterialFolder));
            foldout.Add(LocationRow("애니메이션 클립", SonaVfxWorkbench.ClipPath));
            foldout.Add(LocationRow("타임라인", SonaVfxWorkbench.TimelinePath));
            foldout.Add(LocationRow("작업 씬", SonaVfxWorkbench.ScenePath));
            foldout.Add(LocationRow("저장한 이펙트", SonaVfxWorkbench.EffectsFolder));

            AnimationClip sourceClip = SonaVfxWorkbench.FindSourceClip();
            GameObject boss = AssetDatabase.LoadAssetAtPath<GameObject>(SonaVfxWorkbench.SourceBossPrefabPath);
            Animator bossAnimator = boss != null ? boss.GetComponentInChildren<Animator>(true) : null;
            Label sourceNote = Note("원본 — 참고용입니다. 이 에디터는 원본을 고치지 않습니다.");
            sourceNote.style.marginTop = 6f;
            foldout.Add(sourceNote);
            foldout.Add(LocationRow("보스 프리팹", SonaVfxWorkbench.SourceBossPrefabPath));
            foldout.Add(LocationRow("모델+애니메이션 FBX", sourceClip != null ? AssetDatabase.GetAssetPath(sourceClip) : null));
            foldout.Add(LocationRow("애니메이터", bossAnimator != null && bossAnimator.runtimeAnimatorController != null
                ? AssetDatabase.GetAssetPath(bossAnimator.runtimeAnimatorController) : null));
            foldout.Add(LocationRow("메시·머티리얼·텍스처", SonaVfxWorkbench.SourceModelFolder));
            return foldout;
        }

        private static VisualElement LocationRow(string title, string assetPath)
        {
            VisualElement row = Row();
            var titleLabel = new Label(title);
            titleLabel.style.width = 130f;
            titleLabel.style.flexShrink = 0f;
            row.Add(titleLabel);

            bool hasPath = !string.IsNullOrEmpty(assetPath);
            var pathLabel = new Label(hasPath ? Path.GetFileName(assetPath) : "(찾지 못함)") { tooltip = assetPath };
            pathLabel.style.flexGrow = 1f;
            pathLabel.style.flexShrink = 1f;
            pathLabel.style.overflow = Overflow.Hidden;
            row.Add(pathLabel);

            var find = new Button(() =>
            {
                Object asset = AssetDatabase.LoadMainAssetAtPath(assetPath);
                if (asset != null)
                {
                    EditorGUIUtility.PingObject(asset);
                }
                else
                {
                    EditorUtility.DisplayDialog(Title, "아직 없는 파일입니다.\n" + assetPath, "확인");
                }
            })
            { text = "찾기", tooltip = "Project 창에서 위치를 보여 줍니다." };
            find.style.width = SmallButtonWidth;
            find.SetEnabled(hasPath);
            row.Add(find);
            return row;
        }

        private void BuildTransport(VisualElement parent)
        {
            parent.Add(Header("재생"));
            VisualElement buttons = Row();
            buttons.Add(Grow(new Button(() => MovePlayhead(controls => controls.GoToFirstFrame())) { text = "처음" }));
            buttons.Add(Grow(new Button(() => MovePlayhead(controls => controls.PreviousFrame())) { text = "< 이전" }));
            _playButton = Grow(new Button(TogglePlay) { text = "재생" });
            buttons.Add(_playButton);
            buttons.Add(Grow(new Button(() => MovePlayhead(controls => controls.NextFrame())) { text = "다음 >" }));
            buttons.Add(Grow(new Button(() => MovePlayhead(controls => controls.GoToLastFrame())) { text = "끝" }));
            parent.Add(buttons);

            _frameSlider = new SliderInt(0, 1);
            _frameSlider.RegisterValueChangedCallback(change => MovePlayhead(controls => controls.SetCurrentFrame(change.newValue)));
            parent.Add(_frameSlider);
            _frameLabel = new Label();
            _frameLabel.style.unityTextAlign = TextAnchor.MiddleCenter;
            parent.Add(_frameLabel);
        }

        private void BuildAddEffect(VisualElement parent)
        {
            parent.Add(Header("이펙트 추가"));
            var prefabField = new ObjectField("이펙트 프리팹")
            {
                objectType = typeof(GameObject),
                allowSceneObjects = false,
                value = _effectPrefab
            };
            prefabField.RegisterValueChangedCallback(change => _effectPrefab = change.newValue as GameObject);
            parent.Add(prefabField);

            _anchorIndex = Mathf.Clamp(_anchorIndex, 0, Anchors.Length - 1);
            var anchorField = new DropdownField("붙일 곳", Anchors.Select(anchor => anchor.Label).ToList(), _anchorIndex);
            anchorField.RegisterValueChangedCallback(change => _anchorIndex = Mathf.Max(0, anchorField.index));
            parent.Add(anchorField);

            VisualElement buttons = Row();
            buttons.Add(Grow(new Button(() => AddEffect(false))
            {
                text = "현재 프레임에 추가",
                tooltip = "위 프리팹을 '붙일 곳'에 놓고, 지금 프레임부터 나오게 합니다."
            }));
            buttons.Add(Grow(new Button(() => AddEffect(true))
            {
                text = "빈 파티클 새로 만들기",
                tooltip = "프리팹 없이 빈 파티클을 '붙일 곳'에 만들어 처음부터 제작합니다."
            }));
            parent.Add(buttons);
            parent.Add(Note("추가한 이펙트는 씬에 실제 오브젝트로 생깁니다. 위치·회전·파티클 값은 씬 뷰와 Inspector에서 고치고, "
                + "나오는 시점은 아래 목록이나 Timeline 창에서 고칩니다."));
        }

        private void BuildEffectList(VisualElement parent)
        {
            parent.Add(Header("이펙트 목록"));
            VisualElement columns = Row();
            Label nameColumn = Note("이름");
            nameColumn.style.flexGrow = 1f;
            columns.Add(nameColumn);
            columns.Add(ColumnTitle("시작", NumberWidth));
            columns.Add(ColumnTitle("길이", NumberWidth));
            columns.Add(ColumnTitle("(프레임)", SmallButtonWidth * 2f + 8f));
            parent.Add(columns);

            _effectList = new VisualElement();
            parent.Add(_effectList);

            var savePrefab = new Button(SaveSelectedAsPrefab)
            {
                text = "선택한 이펙트를 프리팹으로 저장",
                tooltip = "씬에서 선택한 이펙트를 Effects 폴더에 프리팹으로 저장합니다. 원본 프리팹은 그대로 두고 새 파일로 저장합니다."
            };
            savePrefab.style.marginTop = 8f;
            parent.Add(savePrefab);
            parent.Add(new Button(SaveAll)
            {
                text = "작업 저장 (씬 + 타임라인)",
                tooltip = "작업 씬과 타임라인, 복사본(프리팹·머티리얼·클립) 수정 내용만 저장합니다."
            });
        }

        private static VisualElement Row()
        {
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            return row;
        }

        private static T Grow<T>(T element) where T : VisualElement
        {
            element.style.flexGrow = 1f;
            element.style.flexBasis = 0f;
            return element;
        }

        private static Label Header(string text)
        {
            var label = new Label(text);
            label.style.unityFontStyleAndWeight = FontStyle.Bold;
            label.style.marginTop = 12f;
            label.style.marginBottom = 2f;
            return label;
        }

        private static Label Note(string text)
        {
            var label = new Label(text);
            label.style.whiteSpace = WhiteSpace.Normal;
            label.style.fontSize = 11f;
            label.style.opacity = 0.75f;
            return label;
        }

        private static Label ColumnTitle(string text, float width)
        {
            Label label = Note(text);
            label.style.width = width;
            label.style.flexShrink = 0f;
            label.style.unityTextAlign = TextAnchor.MiddleCenter;
            return label;
        }

        #endregion

        #region 상태 갱신

        private PlayableDirector GetDirector()
        {
            if (_director == null && _searchDirector)
            {
                _director = SonaVfxWorkbench.FindDirector();
                _searchDirector = false;
            }
            return _director;
        }

        private static bool IsTimelineConnected(PlayableDirector director)
        {
            return TimelineEditor.GetWindow() != null && TimelineEditor.inspectedDirector == director;
        }

        private void Refresh()
        {
            if (_status == null)
            {
                return;
            }
            bool playing = EditorApplication.isPlayingOrWillChangePlaymode;
            bool created = SonaVfxWorkbench.IsCreated;
            PlayableDirector director = created && !playing ? GetDirector() : null;
            var timeline = director != null ? director.playableAsset as TimelineAsset : null;
            bool ready = timeline != null;
            bool connected = ready && IsTimelineConnected(director);
            if (!ready && !playing)
            {
                // 작업 씬을 떠났으면 Timeline 창 잠금을 풀어 준다.
                ReleaseTimeline();
            }

            if (playing)
            {
                SetStatus("플레이 모드에서는 작업 씬을 편집할 수 없습니다. 실제 전투 화면을 보면서 이펙트 위치를 고치려면 아래 '전투에서 조정'을 쓰세요.",
                    HelpBoxMessageType.Warning);
            }
            else if (!created)
            {
                SetStatus("소나 복사본과 작업 씬이 아직 없습니다. '복사본·작업 씬 만들기'를 누르면 원본은 그대로 두고 복사본을 만듭니다.",
                    HelpBoxMessageType.Info);
            }
            else if (!ready)
            {
                SetStatus("작업 씬이 열려 있지 않습니다. '작업 씬 열기'를 누르세요.", HelpBoxMessageType.Info);
            }
            else if (!connected)
            {
                SetStatus("작업 씬이 열려 있습니다. 'Timeline 창 연결'이나 재생 버튼을 누르면 애니메이션 미리보기가 켜집니다.",
                    HelpBoxMessageType.Info);
            }
            else
            {
                SetStatus("준비 완료. 프레임을 옮겨 가며 이펙트를 추가하고, 씬 뷰와 Inspector에서 고치세요.", HelpBoxMessageType.None);
            }

            _createButton.style.display = created ? DisplayStyle.None : DisplayStyle.Flex;
            _createButton.SetEnabled(!playing);
            _openButton.SetEnabled(created && !playing && !ready);
            _timelineButton.SetEnabled(ready && !connected);
            _workArea.SetEnabled(ready);
            if (!ready)
            {
                if (_effectSignature != string.Empty)
                {
                    _effectSignature = string.Empty;
                    _effectList.Clear();
                }
                return;
            }

            double frameRate = timeline.editorSettings.frameRate;
            int totalFrames = Mathf.Max(1, Mathf.RoundToInt((float)(timeline.duration * frameRate)));
            double time = connected ? director.time : 0d;
            int frame = Mathf.Clamp(Mathf.RoundToInt((float)(time * frameRate)), 0, totalFrames);
            _frameSlider.highValue = totalFrames;
            _frameSlider.SetValueWithoutNotify(frame);
            _frameLabel.text = $"{frame} / {totalFrames} 프레임   ({time:0.00}초 · {frameRate:0.##}fps)";
            _playButton.text = connected && director.state == PlayState.Playing ? "일시정지" : "재생";
            RefreshEffectList(director, timeline, frameRate);
        }

        private void SetStatus(string text, HelpBoxMessageType type)
        {
            if (_status.text != text)
            {
                _status.text = text;
            }
            if (_status.messageType != type)
            {
                _status.messageType = type;
            }
        }

        private void CollectEffects(PlayableDirector director, TimelineAsset timeline)
        {
            _effects.Clear();
            foreach (TrackAsset track in timeline.GetOutputTracks())
            {
                if (!(track is ControlTrack controlTrack))
                {
                    continue;
                }
                foreach (TimelineClip clip in controlTrack.GetClips())
                {
                    if (!(clip.asset is ControlPlayableAsset asset))
                    {
                        continue;
                    }
                    Object target = director.GetReferenceValue(asset.sourceGameObject.exposedName, out bool isValid);
                    _effects.Add(new EffectEntry
                    {
                        Track = controlTrack,
                        Clip = clip,
                        Asset = asset,
                        Target = isValid ? target as GameObject : null
                    });
                }
            }
        }

        private void RefreshEffectList(PlayableDirector director, TimelineAsset timeline, double frameRate)
        {
            CollectEffects(director, timeline);
            var signature = new StringBuilder();
            foreach (EffectEntry entry in _effects)
            {
                signature.Append(entry.Track.GetInstanceID()).Append('|')
                    .Append(entry.Clip.start.ToString("F4")).Append('|')
                    .Append(entry.Clip.duration.ToString("F4")).Append('|')
                    .Append(entry.Target != null ? entry.Target.GetInstanceID() + entry.Target.name : entry.Clip.displayName)
                    .Append('\n');
            }
            string current = signature.Length > 0 ? signature.ToString() : "(empty)";
            if (current == _effectSignature)
            {
                return;
            }
            _effectSignature = current;
            _effectList.Clear();
            if (_effects.Count == 0)
            {
                _effectList.Add(Note("아직 추가한 이펙트가 없습니다."));
                return;
            }
            for (int i = 0; i < _effects.Count; i++)
            {
                _effectList.Add(BuildEffectRow(i, _effects[i], frameRate));
            }
        }

        // 행의 버튼·입력은 번호만 기억하고, 누를 때 최신 목록에서 다시 찾는다(실행 취소 뒤에는 Timeline이 클립 객체를 새로 만들기 때문).
        private VisualElement BuildEffectRow(int index, EffectEntry entry, double frameRate)
        {
            VisualElement row = Row();
            row.style.marginTop = 2f;
            bool hasTarget = entry.Target != null;
            var nameLabel = new Label(hasTarget ? entry.Target.name : entry.Clip.displayName + " (오브젝트 없음)")
            {
                tooltip = hasTarget ? GetScenePath(entry.Target.transform) : "씬에서 이 이펙트 오브젝트가 지워졌습니다. '삭제'로 정리하세요."
            };
            nameLabel.style.flexGrow = 1f;
            nameLabel.style.flexShrink = 1f;
            nameLabel.style.overflow = Overflow.Hidden;
            row.Add(nameLabel);

            var startField = new IntegerField
            {
                value = Mathf.RoundToInt((float)(entry.Clip.start * frameRate)),
                isDelayed = true,
                tooltip = "나오기 시작하는 프레임"
            };
            startField.style.width = NumberWidth;
            startField.RegisterValueChangedCallback(change => SetTiming(index, change.newValue, null));
            row.Add(startField);

            var lengthField = new IntegerField
            {
                value = Mathf.Max(1, Mathf.RoundToInt((float)(entry.Clip.duration * frameRate))),
                isDelayed = true,
                tooltip = "켜져 있는 길이(프레임). 이 구간이 끝나면 이펙트가 꺼집니다."
            };
            lengthField.style.width = NumberWidth;
            lengthField.RegisterValueChangedCallback(change => SetTiming(index, null, change.newValue));
            row.Add(lengthField);

            var select = new Button(() => SelectEffect(index)) { text = "선택", tooltip = "씬에서 선택하고, 이펙트가 보이는 프레임으로 옮깁니다." };
            select.style.width = SmallButtonWidth;
            row.Add(select);
            var delete = new Button(() => DeleteEffect(index)) { text = "삭제" };
            delete.style.width = SmallButtonWidth;
            row.Add(delete);
            return row;
        }

        private static string GetScenePath(Transform transform)
        {
            string path = transform.name;
            while (transform.parent != null)
            {
                transform = transform.parent;
                path = transform.name + "/" + path;
            }
            return path;
        }

        #endregion

        #region 작업 환경

        private void CreateWorkbench()
        {
            if (!SonaVfxWorkbench.EnsureCreated(out string error))
            {
                EditorUtility.DisplayDialog(Title, error, "확인");
                return;
            }
            _searchDirector = true;
            Refresh();
            if (EditorUtility.DisplayDialog(Title, "소나 복사본과 작업 씬을 만들었습니다.\n지금 작업 씬을 열까요?", "열기", "나중에"))
            {
                OpenWorkbench();
            }
        }

        private void OpenWorkbench()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return;
            }
            EditorSceneManager.OpenScene(SonaVfxWorkbench.ScenePath, OpenSceneMode.Single);
            _director = null;
            _searchDirector = true;
            ConnectTimeline();
            Animator sona = SonaVfxWorkbench.FindSonaAnimator(GetDirector());
            if (sona != null && SceneView.lastActiveSceneView != null)
            {
                SceneView.lastActiveSceneView.Frame(new Bounds(sona.transform.position + Vector3.up * 1.1f, Vector3.one * 3f), false);
            }
            Refresh();
        }

        /// <summary>Timeline 창이 작업 타임라인을 보여 주도록 연결한다. 다른 오브젝트를 선택해도 바뀌지 않게 잠근다.</summary>
        private TimelineEditorWindow ConnectTimeline()
        {
            PlayableDirector director = EditorApplication.isPlayingOrWillChangePlaymode ? null : GetDirector();
            if (director == null)
            {
                return null;
            }
            TimelineEditorWindow timelineWindow = TimelineEditor.GetWindow();
            if (timelineWindow != null && TimelineEditor.inspectedDirector == director)
            {
                return timelineWindow;
            }
            bool existed = timelineWindow != null;
            timelineWindow = TimelineEditor.GetOrCreateWindow();
            if (!_lockedTimeline)
            {
                _timelineWasLocked = existed && timelineWindow.locked;
                _lockedTimeline = true;
            }
            timelineWindow.locked = false;
            timelineWindow.SetTimeline(director);
            timelineWindow.locked = true;
            return timelineWindow;
        }

        private void TogglePlay()
        {
            TimelineEditorWindow timelineWindow = ConnectTimeline();
            if (timelineWindow == null)
            {
                return;
            }
            if (_director.state == PlayState.Playing)
            {
                timelineWindow.playbackControls.Pause();
            }
            else
            {
                timelineWindow.playbackControls.Play();
            }
        }

        // 미리보기를 끄는 공개 API가 없어 TutorialSlashTimelineEditor와 같은 방식으로 끈다.
        // 미리보기 중에는 타임라인이 이펙트를 꺼 둔 상태가 프리팹에 그대로 저장될 수 있어, 프리팹 저장 전에 끈다.
        private static bool LeaveTimelinePreview()
        {
            if (!AnimationMode.InAnimationMode())
            {
                return false;
            }
            object state = GetTimelineState();
            state?.GetType().GetProperty("previewMode")?.SetValue(state, false);
            return true;
        }

        // Timeline 창의 내부 상태. 공개 API에는 미리보기 여부와 즉시 평가가 없어 리플렉션으로 쓴다.
        private static object GetTimelineState()
        {
            return typeof(TimelineEditor).GetProperty("state", BindingFlags.Static | BindingFlags.NonPublic)?.GetValue(null);
        }

        /// <summary>재생 헤드를 옮기고, 그 자리의 포즈를 바로 보여 준다.</summary>
        private void MovePlayhead(System.Action<TimelinePlaybackControls> move)
        {
            TimelineEditorWindow timelineWindow = ConnectTimeline();
            if (timelineWindow == null)
            {
                return;
            }
            move(timelineWindow.playbackControls);
            ShowPoseNow();
        }

        /// <summary>
        /// 지금 재생 헤드 위치의 포즈·이펙트를 바로 씬에 반영한다.
        /// Timeline 창은 시간을 바꾼 뒤 갱신을 다음 에디터 프레임으로 미루는데, 그 프레임이 오지 않으면 숫자만 바뀌고 포즈는 그대로다.
        /// </summary>
        private void ShowPoseNow()
        {
            PlayableDirector director = GetDirector();
            object state = GetTimelineState();
            if (director == null || state == null || director.state == PlayState.Playing || !IsTimelineConnected(director))
            {
                return;
            }
            MethodInfo evaluate = state.GetType().GetMethod("EvaluateImmediate", System.Type.EmptyTypes);
            if (evaluate != null)
            {
                // 미리보기가 꺼져 있으면 Timeline이 원래 값을 기억해 둔 뒤(미리보기 진입) 평가한다.
                evaluate.Invoke(state, null);
            }
            else if (state.GetType().GetProperty("previewMode")?.GetValue(state) is bool previewing && previewing
                && director.playableGraph.IsValid())
            {
                // 미리보기 밖에서 직접 평가하면 포즈가 씬에 그대로 남으므로, 미리보기 중일 때만 한다.
                director.Evaluate();
            }
            SceneView.RepaintAll();
        }

        #endregion

        #region 이펙트 편집

        private bool TryGetStage(out PlayableDirector director, out TimelineAsset timeline)
        {
            director = EditorApplication.isPlayingOrWillChangePlaymode ? null : GetDirector();
            timeline = director != null ? director.playableAsset as TimelineAsset : null;
            return timeline != null;
        }

        private bool TryGetEffect(int index, out EffectEntry entry, out PlayableDirector director, out TimelineAsset timeline)
        {
            entry = null;
            if (!TryGetStage(out director, out timeline))
            {
                return false;
            }
            CollectEffects(director, timeline);
            if (index < 0 || index >= _effects.Count)
            {
                return false;
            }
            entry = _effects[index];
            return true;
        }

        private void AddEffect(bool createParticle)
        {
            if (!TryGetStage(out PlayableDirector director, out TimelineAsset timeline))
            {
                return;
            }
            if (!createParticle && _effectPrefab == null)
            {
                EditorUtility.DisplayDialog(Title, "'이펙트 프리팹' 칸에 넣을 프리팹을 먼저 지정하세요.\n처음부터 만들려면 '빈 파티클 새로 만들기'를 누르세요.", "확인");
                return;
            }
            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName(UndoAdd);
            int undoGroup = Undo.GetCurrentGroup();
            if (!TryResolveAnchor(director, out Transform parent, out string error))
            {
                EditorUtility.DisplayDialog(Title, error, "확인");
                return;
            }
            ConnectTimeline();
            double frameRate = timeline.editorSettings.frameRate;
            double time = IsTimelineConnected(director) ? System.Math.Round(director.time * frameRate) / frameRate : 0d;

            GameObject instance = createParticle
                ? CreateParticle(parent)
                : PrefabUtility.InstantiatePrefab(_effectPrefab, parent) as GameObject;
            if (instance == null)
            {
                EditorUtility.DisplayDialog(Title, "이 에셋은 씬에 놓을 수 없습니다. 프리팹 파일 자체를 '이펙트 프리팹' 칸에 넣으세요.", "확인");
                return;
            }
            Undo.RegisterCreatedObjectUndo(instance, UndoAdd);
            // 본마다 축 방향이 달라서, 처음에는 소나가 바라보는 방향 기준으로 세워 놓는다.
            instance.transform.SetPositionAndRotation(parent.position, director.transform.rotation * instance.transform.localRotation);
            string[] siblingNames = parent.Cast<Transform>().Where(child => child != instance.transform)
                .Select(child => child.name).ToArray();
            instance.name = ObjectNames.GetUniqueName(siblingNames, instance.name);

            UndoExtensions.RegisterTimeline(timeline, UndoAdd);
            ControlTrack track = timeline.CreateTrack<ControlTrack>(null, instance.name);
            TimelineClip clip = track.CreateClip<ControlPlayableAsset>();
            clip.displayName = instance.name;
            clip.start = time;
            clip.duration = System.Math.Max(1d / frameRate, SkillSequenceUtility.EstimateLifetime(instance));
            var asset = (ControlPlayableAsset)clip.asset;
            string referenceName = GUID.Generate().ToString();
            asset.sourceGameObject = new ExposedReference<GameObject> { exposedName = referenceName };
            asset.prefabGameObject = null;
            asset.updateParticle = true;
            asset.updateDirector = true;
            asset.updateITimeControl = true;
            asset.searchHierarchy = true;
            asset.active = true;
            asset.particleRandomSeed = (uint)Random.Range(1, 100000);
            Undo.RecordObject(director, UndoAdd);
            director.SetReferenceValue(referenceName, instance);

            EditorUtility.SetDirty(asset);
            EditorUtility.SetDirty(track);
            EditorUtility.SetDirty(timeline);
            EditorUtility.SetDirty(director);
            EditorSceneManager.MarkSceneDirty(director.gameObject.scene);
            Undo.CollapseUndoOperations(undoGroup);
            TimelineEditor.Refresh(RefreshReason.ContentsAddedOrRemoved | RefreshReason.SceneNeedsUpdate);
            Selection.activeGameObject = instance;
            _effectSignature = null;
        }

        private bool TryResolveAnchor(PlayableDirector director, out Transform parent, out string error)
        {
            parent = null;
            error = null;
            AnchorOption anchor = Anchors[Mathf.Clamp(_anchorIndex, 0, Anchors.Length - 1)];
            Animator sona = SonaVfxWorkbench.FindSonaAnimator(director);
            switch (anchor.Kind)
            {
                case AnchorKind.World:
                    parent = director.transform.Find(SonaVfxWorkbench.WorldEffectsName);
                    if (parent == null)
                    {
                        var holder = new GameObject(SonaVfxWorkbench.WorldEffectsName);
                        Undo.RegisterCreatedObjectUndo(holder, UndoAdd);
                        holder.transform.SetParent(director.transform, false);
                        parent = holder.transform;
                    }
                    return true;
                case AnchorKind.Selection:
                    parent = Selection.activeTransform;
                    if (parent == null || parent.gameObject.scene != director.gameObject.scene)
                    {
                        parent = null;
                        error = "이펙트를 붙일 오브젝트(본)를 작업 씬의 Hierarchy에서 먼저 선택하세요.";
                        return false;
                    }
                    return true;
            }
            if (sona == null)
            {
                error = "작업 씬에서 소나 복사본을 찾지 못했습니다. 타임라인의 애니메이션 트랙에 소나가 연결되어 있는지 확인하세요.";
                return false;
            }
            if (anchor.Kind == AnchorKind.Root)
            {
                GameObject root = PrefabUtility.GetOutermostPrefabInstanceRoot(sona.gameObject);
                parent = root != null ? root.transform : sona.transform;
                return true;
            }
            parent = sona.GetComponentsInChildren<Transform>(true).FirstOrDefault(child => child.name == anchor.BoneName);
            if (parent == null)
            {
                error = $"소나 복사본에서 '{anchor.BoneName}'을(를) 찾지 못했습니다.\n'씬에서 선택한 오브젝트'로 직접 골라 붙이세요.";
                return false;
            }
            return true;
        }

        private static GameObject CreateParticle(Transform parent)
        {
            var effect = new GameObject("FX_Sona");
            effect.transform.SetParent(parent, false);
            ParticleSystem particle = effect.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = particle.main;
            main.duration = 1f;
            main.loop = false;
            main.startLifetime = 0.5f;
            // 스크립트로 만든 파티클은 머티리얼이 비어 분홍색으로 보이므로 파이프라인 기본 파티클 머티리얼을 넣는다.
            RenderPipelineAsset pipeline = GraphicsSettings.currentRenderPipeline;
            effect.GetComponent<ParticleSystemRenderer>().sharedMaterial = pipeline != null
                ? pipeline.defaultParticleMaterial
                : AssetDatabase.GetBuiltinExtraResource<Material>("Default-ParticleSystem.mat");
            return effect;
        }

        private void SetTiming(int index, int? startFrame, int? lengthFrames)
        {
            if (!TryGetEffect(index, out EffectEntry entry, out _, out TimelineAsset timeline))
            {
                return;
            }
            double frameRate = timeline.editorSettings.frameRate;
            UndoExtensions.RegisterClip(entry.Clip, UndoTiming);
            if (startFrame.HasValue)
            {
                entry.Clip.start = Mathf.Max(0, startFrame.Value) / frameRate;
            }
            if (lengthFrames.HasValue)
            {
                entry.Clip.duration = Mathf.Max(1, lengthFrames.Value) / frameRate;
            }
            EditorUtility.SetDirty(entry.Track);
            EditorUtility.SetDirty(timeline);
            TimelineEditor.Refresh(RefreshReason.ContentsModified | RefreshReason.SceneNeedsUpdate);
            _effectSignature = null;
        }

        private void SelectEffect(int index)
        {
            if (!TryGetEffect(index, out EffectEntry entry, out PlayableDirector director, out _))
            {
                return;
            }
            if (entry.Target == null)
            {
                Selection.activeObject = entry.Track;
                return;
            }
            Selection.activeGameObject = entry.Target;
            EditorGUIUtility.PingObject(entry.Target);
            // 구간 밖에서는 타임라인이 이펙트를 꺼 두므로, 보이도록 구간 시작으로 옮긴다.
            if (director.time < entry.Clip.start || director.time >= entry.Clip.end)
            {
                double start = entry.Clip.start;
                MovePlayhead(controls => controls.SetCurrentTime(start));
            }
        }

        private void DeleteEffect(int index)
        {
            if (!TryGetEffect(index, out EffectEntry entry, out PlayableDirector director, out TimelineAsset timeline))
            {
                return;
            }
            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName(UndoDelete);
            int undoGroup = Undo.GetCurrentGroup();
            GameObject target = entry.Target;
            bool usedElsewhere = target != null && _effects.Any(other => other != entry && other.Target == target);
            PropertyName referenceName = entry.Asset.sourceGameObject.exposedName;
            if (entry.Track.GetClips().Count() <= 1)
            {
                timeline.DeleteTrack(entry.Track);
            }
            else
            {
                timeline.DeleteClip(entry.Clip);
            }
            Undo.RecordObject(director, UndoDelete);
            director.ClearReferenceValue(referenceName);
            // 프리팹 안에 원래 들어 있던 오브젝트는 지울 수 없으므로, 이 창에서 추가한 오브젝트만 지운다.
            if (target != null && !usedElsewhere
                && (!PrefabUtility.IsPartOfPrefabInstance(target) || PrefabUtility.IsOutermostPrefabInstanceRoot(target)
                    || PrefabUtility.IsAddedGameObjectOverride(target)))
            {
                Undo.DestroyObjectImmediate(target);
            }
            EditorUtility.SetDirty(timeline);
            EditorUtility.SetDirty(director);
            EditorSceneManager.MarkSceneDirty(director.gameObject.scene);
            Undo.CollapseUndoOperations(undoGroup);
            TimelineEditor.Refresh(RefreshReason.ContentsAddedOrRemoved | RefreshReason.SceneNeedsUpdate);
            _effectSignature = null;
        }

        private void SaveSelectedAsPrefab()
        {
            if (!TrySaveSelectedAsPrefab(out string savedPath, out string error))
            {
                if (!string.IsNullOrEmpty(error))
                {
                    EditorUtility.DisplayDialog(Title, error, "확인");
                }
                return;
            }
            EditorGUIUtility.PingObject(AssetDatabase.LoadMainAssetAtPath(savedPath));
            ShowNotification(new GUIContent("프리팹으로 저장했습니다\n" + Path.GetFileName(savedPath)));
        }

        private bool TrySaveSelectedAsPrefab(out string savedPath, out string error)
        {
            savedPath = null;
            error = null;
            if (!TryGetStage(out PlayableDirector director, out TimelineAsset timeline))
            {
                return false;
            }
            CollectEffects(director, timeline);
            GameObject selected = Selection.activeGameObject;
            EffectEntry entry = selected == null ? null : _effects.FirstOrDefault(effect => effect.Target != null
                && (selected == effect.Target || selected.transform.IsChildOf(effect.Target.transform)));
            if (entry == null)
            {
                error = "이펙트 목록에서 '선택'을 누르거나 씬에서 이펙트를 선택한 뒤 다시 누르세요.";
                return false;
            }
            GameObject target = entry.Target;
            double time = director.time;
            bool leftPreview = LeaveTimelinePreview();
            try
            {
                string sourcePath = PrefabUtility.IsAnyPrefabInstanceRoot(target)
                    ? PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(target) : null;
                if (!string.IsNullOrEmpty(sourcePath) && sourcePath.StartsWith(SonaVfxWorkbench.EffectsFolder + "/"))
                {
                    // 이미 Effects 폴더에 저장한 이펙트면 그 파일을 갱신한다.
                    PrefabUtility.ApplyPrefabInstance(target, InteractionMode.UserAction);
                    savedPath = sourcePath;
                }
                else
                {
                    if (!AssetDatabase.IsValidFolder(SonaVfxWorkbench.EffectsFolder))
                    {
                        AssetDatabase.CreateFolder(SonaVfxWorkbench.Root, Path.GetFileName(SonaVfxWorkbench.EffectsFolder));
                    }
                    string fileName = string.Concat(target.name.Select(letter => Path.GetInvalidFileNameChars().Contains(letter) ? '_' : letter));
                    string path = AssetDatabase.GenerateUniqueAssetPath(SonaVfxWorkbench.EffectsFolder + "/" + fileName + ".prefab");
                    PrefabUtility.SaveAsPrefabAssetAndConnect(target, path, InteractionMode.UserAction, out bool saved);
                    if (!saved)
                    {
                        error = "프리팹을 저장하지 못했습니다. Console 창의 오류를 확인하세요.";
                        return false;
                    }
                    savedPath = path;
                }
            }
            finally
            {
                if (leftPreview)
                {
                    // 저장하려고 껐던 미리보기를 같은 시간으로 다시 켠다.
                    MovePlayhead(controls => controls.SetCurrentTime(time));
                }
            }
            EditorSceneManager.MarkSceneDirty(director.gameObject.scene);
            _effectSignature = null;
            return true;
        }

        private void SaveAll()
        {
            if (!TryGetStage(out PlayableDirector director, out _))
            {
                return;
            }
            SaveBloodMaterials();
            SonaVfxWorkbench.SaveOwnAssets();
            bool saved = SonaVfxWorkbench.SaveSceneOnly(director.gameObject.scene);
            if (!saved)
            {
                ShowNotification(new GUIContent("씬을 저장하지 못했습니다"));
                return;
            }
            try
            {
                SonaVfxBattleExport.ExportSavedWorkbench();
                ShowNotification(new GUIContent("작업 씬과 전투 이펙트를 저장했습니다"));
            }
            catch (System.Exception exception)
            {
                Debug.LogException(exception);
                ShowNotification(new GUIContent("작업 씬을 저장했습니다. 전투 이펙트 갱신에 실패했습니다."));
            }
        }

        #endregion
    }
}
