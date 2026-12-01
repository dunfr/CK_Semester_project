using System.Linq;
using CK.SemesterProject.Battle;
using Semester.Enemies;
using TMPro;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Events;
using UnityEngine.UI;

namespace CK.SemesterProject.Tutorial
{
    // TODO 테스트 버전: BattleExperiment_Test 씬 전용 시연 패널.
    // 버튼 하나가 실험 규칙 하나(약점 처치 추가 행동, 각인 도트, 망각 사출, 잔상 반격)를 자동 전투로 보여 준다.
    public sealed class BattleExperimentTestPanel : MonoBehaviour
    {
        private enum Showcase
        {
            None,
            ExtraAction,
            Dot,
            Projectile,
            Counter
        }

        [SerializeField, Tooltip("전투 컨트롤러")]
        private TutorialBattleController _controller;
        [SerializeField, Tooltip("시연에 쓰는 몬스터(각인·잔상·망각 순서)")]
        private EnemyStateMachine[] _trio;
        [SerializeField, Tooltip("필드 카메라. 버튼을 마우스로 누를 수 있게 끕니다")]
        private CameraController _fieldCamera;
        [SerializeField, Tooltip("버튼·설명 글꼴(한글 포함)")]
        private TMP_FontAsset _font;
        [SerializeField, Min(0f), Tooltip("플레이어 차례가 온 뒤 자동 행동까지 기다리는 시간(초). 상태를 읽을 틈을 줍니다")]
        private float _thinkSeconds = 0.8f;

        // 사출·반격 시연에서 같은 행동을 반복하는 횟수.
        private const int Repeats = 2;

        private Pose[] _homes;
        private GameObject _menu;
        private GameObject _battleBar;
        private TMP_Text _caption;
        private Showcase _showcase;
        private string _title;
        private bool _isFinished;
        private bool _hasAppliedDot;
        private int _casts;
        private int _extraActions;
        private int _dotTicks;
        private int _projectiles;
        private int _counters;
        private long _lastActionId = -1;
        private float _actAt = -1f;

        private void Start()
        {
            if (_controller == null || _trio == null || _trio.Length != 3 || _trio.Any(monster => monster == null))
            {
                Debug.LogError("BattleExperimentTestPanel: 컨트롤러 또는 시연 몬스터 3기 참조가 누락되었습니다.", this);
                enabled = false;
                return;
            }
            _homes = _trio.Select(monster => new Pose(monster.transform.position, monster.transform.rotation)).ToArray();
            if (_fieldCamera != null)
            {
                _fieldCamera.enabled = false;
            }
            BuildUi();
        }

        private void Update()
        {
            bool inBattle = _controller.IsInBattle;
            _menu.SetActive(!inBattle);
            _battleBar.SetActive(inBattle && _showcase != Showcase.None);
            if (!inBattle)
            {
                _showcase = Showcase.None;
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                return;
            }
            if (_showcase == Showcase.None)
            {
                return;
            }
            TrackResult();
            DriveShowcase();
            _caption.text = _title + "\n" + GetProgress();
        }

        private void BuildUi()
        {
            var canvasObject = new GameObject("Battle Experiment Showcase Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasObject.transform.SetParent(transform, false);
            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 50;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            _menu = CreateGroup(canvasObject.transform, "Showcase Menu");
            AddButton(_menu.transform, 0, "약점 처치 추가 행동", () => Begin(Showcase.ExtraAction));
            AddButton(_menu.transform, 1, "각인 도트", () => Begin(Showcase.Dot));
            AddButton(_menu.transform, 2, "망각 추가 사출", () => Begin(Showcase.Projectile));
            AddButton(_menu.transform, 3, "잔상 반격", () => Begin(Showcase.Counter));
            _battleBar = CreateGroup(canvasObject.transform, "Showcase Battle Bar");
            AddButton(_battleBar.transform, 0, "시연 종료", ResetMonsters);
            _caption = CreateCaption(_battleBar.transform);
        }

        private static GameObject CreateGroup(Transform parent, string name)
        {
            var group = new GameObject(name, typeof(RectTransform));
            group.transform.SetParent(parent, false);
            var rect = group.GetComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            return group;
        }

        private void AddButton(Transform parent, int index, string text, UnityAction onClick)
        {
            const float Width = 300;
            const float Height = 64;
            GameObject buttonObject = TMP_DefaultControls.CreateButton(new TMP_DefaultControls.Resources());
            buttonObject.transform.SetParent(parent, false);
            var rect = buttonObject.GetComponent<RectTransform>();
            // 오른쪽 위 HUD(스킬 강화·파티 카드)를 가리지 않게 오른쪽 가운데부터 쌓는다.
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(1, 0.5f);
            rect.sizeDelta = new Vector2(Width, Height);
            rect.anchoredPosition = new Vector2(-24, 60 - index * (Height + 10));
            buttonObject.GetComponent<Image>().color = new Color(0.12f, 0.12f, 0.16f, 0.85f);
            buttonObject.GetComponent<Button>().onClick.AddListener(onClick);
            TMP_Text label = buttonObject.GetComponentInChildren<TMP_Text>();
            label.text = text;
            ApplyText(label, 26);
        }

        private TMP_Text CreateCaption(Transform parent)
        {
            var background = new GameObject("Showcase Caption", typeof(RectTransform), typeof(Image));
            background.transform.SetParent(parent, false);
            var rect = background.GetComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 1);
            rect.sizeDelta = new Vector2(1200, 120);
            rect.anchoredPosition = new Vector2(0, -150);
            background.GetComponent<Image>().color = new Color(0.07f, 0.08f, 0.12f, 0.8f);
            var textObject = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            textObject.transform.SetParent(background.transform, false);
            var textRect = textObject.GetComponent<RectTransform>();
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = new Vector2(24, 8);
            textRect.offsetMax = new Vector2(-24, -8);
            var caption = textObject.GetComponent<TextMeshProUGUI>();
            caption.alignment = TextAlignmentOptions.Center;
            ApplyText(caption, 28);
            return caption;
        }

        private void ApplyText(TMP_Text label, float size)
        {
            label.color = Color.white;
            label.fontSize = size;
            if (_font != null)
            {
                label.font = _font;
            }
        }

        private void Begin(Showcase showcase)
        {
            if (_controller.IsInBattle)
            {
                return;
            }
            // 시연은 늘 실험 규칙과 각성 스킬로 진행한다.
            if (!_controller.IsBattleExperimentOn)
            {
                _controller.ToggleBattleExperiment();
            }
            if (!_controller.IsTestAwakeningAll)
            {
                _controller.ToggleTestAwakening();
            }
            ResetMonsters();
            _showcase = showcase;
            _title = GetTitle(showcase);
            _isFinished = false;
            _hasAppliedDot = false;
            _casts = _extraActions = _dotTicks = _projectiles = _counters = 0;
            _lastActionId = -1;
            _actAt = -1f;
            // 도트는 한 대상에 집중해 보이도록 망각 몬스터 1기, 나머지는 3기 전투로 보여 준다.
            // 선제 진입의 첫 행동은 보너스 행동이라 약점 처치 추가 행동이 붙지 않으므로 일반 진입으로 시작한다.
            EnemyStateMachine[] members = showcase == Showcase.Dot ? new[] { _trio[2] } : _trio;
            if (!_controller.BeginBattle(members[0], BattleEntryCondition.Normal, members))
            {
                _showcase = Showcase.None;
                Debug.LogWarning("BattleExperimentTestPanel: 전투 진입 실패. 전투 자리와 Console을 확인하세요.", this);
            }
        }

        private static string GetTitle(Showcase showcase)
        {
            switch (showcase)
            {
                case Showcase.ExtraAction: return "약점 처치 추가 행동 · 약점 속성으로 쓰러뜨리면 같은 차례에 한 번 더 (연쇄 없음)";
                case Showcase.Dot: return "각성 각인 도트 · 준 피해의 15%가 대상이 행동할 때마다 3번";
                case Showcase.Projectile: return "각성 망각 추가 사출 · 주 타격 뒤 HP가 가장 낮은 다른 적에게 50% 구체";
                case Showcase.Counter: return "각성 잔상 반격 · 다음 차례까지 맞으면 잔상 위력 40%로 되받아침";
                default: return string.Empty;
            }
        }

        private string GetProgress()
        {
            string progress;
            switch (_showcase)
            {
                case Showcase.ExtraAction: progress = "추가 행동 " + _extraActions + "회"; break;
                case Showcase.Dot: progress = "도트 " + _dotTicks + " / 3"; break;
                case Showcase.Projectile: progress = "사출 " + _projectiles + "회"; break;
                default: progress = "반격 " + _counters + "회"; break;
            }
            return _isFinished ? progress + " · 시연 끝: 직접 조작하거나 [시연 종료]" : progress + " · 자동 진행 중";
        }

        private void TrackResult()
        {
            BattleActionResult result = _controller.PendingResult;
            if (result == null || result.ActionId == _lastActionId)
            {
                return;
            }
            _lastActionId = result.ActionId;
            bool isPlayer = result.Request.ActorId == "player";
            if (isPlayer && result.GrantsExtraAction)
            {
                _extraActions++;
            }
            if (result.IsTurnStartEffect && result.Changes.Any(change => change.HpDelta < 0 && change.Before.ImprintDamage > 0
                && change.After.InstanceId != "player"))
            {
                _dotTicks++;
            }
            if (isPlayer && result.Hit != null && result.Hit.ProjectileTargetId != null)
            {
                _projectiles++;
            }
            if (!isPlayer && result.Hit != null && result.Hit.CounterDamage > 0)
            {
                _counters++;
            }
        }

        // 플레이어 차례마다 시연 목적에 맞는 행동을 고른다. 목적을 보여 주면 자동 진행을 멈춘다.
        private void DriveShowcase()
        {
            if (_isFinished || !_controller.CanChooseAction)
            {
                _actAt = -1f;
                return;
            }
            if (_actAt < 0f)
            {
                _actAt = Time.time + _thinkSeconds;
            }
            if (Time.time < _actAt)
            {
                return;
            }
            _actAt = -1f;
            CombatantState[] monsters = _controller.Snapshot.Combatants
                .Where(unit => unit.InstanceId != "player" && !unit.IsDead).ToArray();
            if (monsters.Length == 0)
            {
                _isFinished = true;
                return;
            }
            switch (_showcase)
            {
                case Showcase.ExtraAction: DriveExtraAction(monsters); break;
                case Showcase.Dot: DriveDot(monsters[0]); break;
                case Showcase.Projectile: DriveRepeated(monsters, BattleElement.Oblivion); break;
                default: DriveRepeated(monsters, BattleElement.Afterimage); break;
            }
        }

        private void DriveExtraAction(CombatantState[] monsters)
        {
            if (_extraActions > 0)
            {
                // 받은 추가 행동을 쓰는 모습까지 보여 주고 멈춘다.
                Attack(monsters.OrderBy(unit => unit.Hp).First(), BattleElement.Oblivion);
                _isFinished = true;
                return;
            }
            // 잔상이 약점인 각인 몬스터를 쓰러질 때까지 노린다.
            CombatantState target = monsters.FirstOrDefault(unit => unit.CurrentElement == BattleElement.Imprint)
                ?? monsters.OrderBy(unit => unit.Hp).First();
            Attack(target, BattleElement.Afterimage);
        }

        private void DriveDot(CombatantState target)
        {
            if (!_hasAppliedDot)
            {
                Attack(target, BattleElement.Imprint);
                _hasAppliedDot = true;
                return;
            }
            if (target.ImprintTurns > 0)
            {
                _controller.Defend();
                return;
            }
            _isFinished = true;
        }

        // 같은 스킬을 정해진 횟수만큼 쓴다. 주 대상은 오래 버티는 망각 몬스터(없으면 HP가 가장 높은 적).
        private void DriveRepeated(CombatantState[] monsters, BattleElement skillElement)
        {
            if (_casts >= Repeats)
            {
                _isFinished = true;
                return;
            }
            CombatantState target = monsters.FirstOrDefault(unit => unit.CurrentElement == BattleElement.Oblivion)
                ?? monsters.OrderByDescending(unit => unit.Hp).First();
            Attack(target, skillElement);
            _casts++;
        }

        private void Attack(CombatantState target, BattleElement element)
        {
            int skill = -1;
            for (int i = 0; i < _controller.Skills.Count && skill < 0; i++)
            {
                if (_controller.Skills[i].Element == element && _controller.Skills[i].IsAwakened)
                {
                    skill = i;
                }
            }
            if (skill < 0)
            {
                Debug.LogWarning("BattleExperimentTestPanel: 시연에 쓸 각성 " + element + " 스킬을 찾지 못했습니다.", this);
                _isFinished = true;
                return;
            }
            _controller.SelectTarget(GetMonsterIndex(target.InstanceId));
            _controller.UseSkill(skill);
        }

        // 컨트롤러의 몬스터 ID 규칙: 0번은 "monster", 그 뒤는 "monster_번호".
        private static int GetMonsterIndex(string instanceId)
        {
            int separator = instanceId.LastIndexOf('_');
            return separator < 0 ? 0 : int.Parse(instanceId.Substring(separator + 1));
        }

        // 쓰러진 몬스터를 처음 자리로 되살리고 플레이어 HP·메모리를 채운다.
        private void ResetMonsters()
        {
            _controller.CancelBattle();
            _showcase = Showcase.None;
            PlayerSessionState.Current.RestoreFull();
            for (int i = 0; i < _trio.Length; i++)
            {
                EnemyStateMachine monster = _trio[i];
                NavMeshAgent agent = monster.GetComponent<NavMeshAgent>();
                agent.enabled = false;
                monster.transform.SetPositionAndRotation(_homes[i].position, _homes[i].rotation);
                monster.gameObject.SetActive(true);
                monster.enabled = true;
                agent.enabled = true;
            }
            Physics.SyncTransforms();
        }
    }
}
