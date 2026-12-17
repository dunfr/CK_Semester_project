using System;
using System.Linq;
using CK.SemesterProject.Battle;
using CK.SemesterProject.LevelDesign;
using CK.SemesterProject.UI;
using CK.SemesterProject.UIAnimation;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace CK.SemesterProject.Tutorial
{
    // 필드의 스킬 강화(각성) 버튼과 노드 창. 창이 열린 동안 컷신처럼 시간을 멈추고 조작을 잠근다.
    public sealed class SkillAwakeningPanel : MonoBehaviour
    {
        [Serializable]
        private sealed class SkillNode
        {
            [SerializeField, Tooltip("클릭하면 이 스킬을 각성하는 각성 후 노드")]
            private Button _awakenButton;
            [SerializeField, Tooltip("각성 후 노드의 투명도. 잠김·가능·완료 상태를 나타낸다")]
            private CanvasGroup _awakenedGroup;
            [SerializeField, Tooltip("각성 전·후 노드를 잇는 선")]
            private Image _link;
            [SerializeField] private TMP_Text _title;
            [SerializeField] private TMP_Text _baseStats;
            [SerializeField] private TMP_Text _awakenedStats;
            [SerializeField] private TMP_Text _effect;
            [SerializeField] private TMP_Text _state;

            public Button AwakenButton => _awakenButton;

            public void Show(string title, string baseStats, string awakenedStats, string effect, string state,
                bool isAwakened, bool canAwaken, Color linkColor)
            {
                _title.text = title;
                _baseStats.text = baseStats;
                _awakenedStats.text = awakenedStats;
                _effect.text = effect;
                _state.text = state;
                _awakenButton.interactable = canAwaken;
                _awakenedGroup.alpha = isAwakened ? 1f : canAwaken ? .9f : .45f;
                _link.color = linkColor;
            }
        }

        [SerializeField, Tooltip("창을 열고 닫는 키. 창이 열린 동안 1·2·3으로 기본 스킬을 각성한다")]
        private Key _openKey = Key.K;
        [SerializeField, Tooltip("각성 전·후 노드를 잇는 선의 색. 잠김")]
        private Color _lockedLinkColor = new Color(.35f, .45f, .6f, .6f);
        [SerializeField, Tooltip("각성 전·후 노드를 잇는 선의 색. 각성 완료")]
        private Color _awakenedLinkColor = new Color(.45f, .9f, 1f, 1f);
        [SerializeField, Min(0.1f), Tooltip("BP·각성 안내 문구 표시 시간(초)")]
        private float _hintSeconds = 4f;

        [SerializeField] private TutorialBattleController _battle;
        [SerializeField, Tooltip("필드의 스킬 강화 버튼(K)")]
        private Button _entryButton;
        [SerializeField] private TMP_Text _entryPoints;
        [SerializeField, Tooltip("어두운 배경과 노드 창의 루트. 닫혀 있으면 비활성")]
        private GameObject _window;
        [SerializeField, Tooltip("노드 창의 열림·닫힘 애니메이션(TeamPanel·OptionPanel과 같은 것). 비우면 바로 켜고 끈다")]
        private UIAnimationPlayer _windowAnimation;
        [SerializeField] private TMP_Text _points;
        [SerializeField] private Button _closeButton;
        [SerializeField, Tooltip("BasicSkillEnhancement의 기본 스킬 순서(잔상·각인·망각)와 같은 순서")]
        private SkillNode[] _nodes;

        private LevelProgress _progress;
        private float _savedTimeScale = 1f;
        private int _shownPoints = -1;
        private bool _hasShownPointHint;
        private bool _hasShownAwakenHint;

        // InGameMenu(실행 순서 -200)가 먼저 Esc를 읽으므로, 열려 있는 동안 메뉴가 열리지 않게 막는 데 쓴다.
        public static bool IsOpen { get; private set; }

        private void Awake()
        {
            _progress = FindAnyObjectByType<LevelProgress>(FindObjectsInactive.Include);
            _window.SetActive(false);
            if (_windowAnimation != null)
            {
                _windowAnimation.CloseFinished.AddListener(OnWindowCloseFinished);
            }
            _entryButton.onClick.AddListener(Open);
            _closeButton.onClick.AddListener(Close);
            for (int i = 0; i < _nodes.Length; i++)
            {
                int index = i;
                _nodes[i].AwakenButton.onClick.AddListener(() => Awaken(index));
            }
        }

        private void Update()
        {
            RefreshEntry();
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null)
            {
                return;
            }
            if (!IsOpen)
            {
                if (keyboard[_openKey].wasPressedThisFrame)
                {
                    Open();
                }
                return;
            }
            // 다른 기능이 시간을 되돌려도 창이 떠 있는 동안은 멈춘 상태를 유지한다.
            Time.timeScale = 0f;
            if (keyboard[_openKey].wasPressedThisFrame || keyboard.escapeKey.wasPressedThisFrame)
            {
                Close();
                return;
            }
            for (int i = 0; i < _nodes.Length; i++)
            {
                if (keyboard[(Key)((int)Key.Digit1 + i)].wasPressedThisFrame)
                {
                    Awaken(i);
                }
            }
        }

        private void OnDisable()
        {
            Close();
            // 필드 HUD가 꺼지며 같이 꺼질 때는 닫힘 애니메이션을 기다리지 않고 바로 치운다.
            _window.SetActive(false);
        }

        private void OnDestroy()
        {
            if (_windowAnimation != null)
            {
                _windowAnimation.CloseFinished.RemoveListener(OnWindowCloseFinished);
            }
        }

        // 닫힘 애니메이션이 끝나면 어두운 배경까지 끈다. 닫히는 도중 다시 열었으면 그대로 둔다.
        private void OnWindowCloseFinished()
        {
            if (!IsOpen)
            {
                _window.SetActive(false);
            }
        }

        public void Open()
        {
            if (IsOpen || !CanOpen())
            {
                return;
            }
            IsOpen = true;
            _savedTimeScale = Time.timeScale;
            Time.timeScale = 0f;
            if (_progress != null)
            {
                _progress.LockControlsWhileTimeFrozen(this);
            }
            GameCursor.Show();
            _window.SetActive(true);
            if (_windowAnimation != null)
            {
                // 꺼져 있으면 켜면서 열림 애니메이션을 재생하고, 닫히는 중이었으면 다시 연다.
                _windowAnimation.Open();
            }
            RefreshNodes();
        }

        public void Close()
        {
            if (!IsOpen)
            {
                return;
            }
            IsOpen = false;
            if (_windowAnimation != null && _windowAnimation.isActiveAndEnabled && _windowAnimation.Preset != null)
            {
                // 닫힘 애니메이션이 끝나면 OnWindowCloseFinished가 배경까지 끈다.
                _windowAnimation.Close();
            }
            else
            {
                _window.SetActive(false);
            }
            Time.timeScale = _savedTimeScale > 0f ? _savedTimeScale : 1f;
            if (_progress != null)
            {
                _progress.UnlockControls(this);
            }
            GameCursor.Hide();
            if (EventSystem.current != null)
            {
                EventSystem.current.SetSelectedGameObject(null);
            }
        }

        // 시간이 이미 멈춰 있으면 Esc 메뉴·튜토리얼 팝업 같은 다른 화면이 떠 있는 것이다.
        private bool CanOpen()
        {
            bool isFieldReady = _battle != null && _battle.isActiveAndEnabled && !_battle.IsInBattle
                && _battle.PlayerState?.CharacterId != null;
            bool isLocked = _progress != null && _progress.IsControlLocked;
            return isFieldReady && !isLocked && Time.timeScale > 0f && !GameClearPanel.IsOpen;
        }

        private void Awaken(int index)
        {
            string[] ids = _battle.SkillEnhancement.BasicSkillIds.ToArray();
            if (IsOpen && index < ids.Length && _battle.TryAwakenSkill(ids[index]))
            {
                RefreshNodes();
            }
        }

        private void RefreshEntry()
        {
            if (_battle == null || _battle.PlayerState == null || _battle.PlayerState.BattlePoints == _shownPoints)
            {
                return;
            }
            bool isGained = _shownPoints >= 0 && _battle.PlayerState.BattlePoints > _shownPoints;
            _shownPoints = _battle.PlayerState.BattlePoints;
            int cost = _battle.SkillEnhancement.AwakeningCost;
            bool canAwaken = _shownPoints >= cost && _battle.PlayerState.AwakenedSkillIds.Count < _nodes.Length;
            // 새 스킬 강화 버튼(K)에는 BP 글자가 없다. 글자가 있는 배치에서만 채운다.
            if (_entryPoints != null)
            {
                _entryPoints.text = "BP " + _shownPoints + (canAwaken ? "  ·  강화 가능" : "");
            }
            if (isGained)
            {
                ShowAwakeningHint(canAwaken, cost);
            }
        }

        // 개편된 성장 방식(승리 → BP → 스킬 각성)을 처음 BP를 얻을 때와 처음 각성할 수 있게 될 때 한 번씩 알려 준다.
        private void ShowAwakeningHint(bool canAwaken, int cost)
        {
            if (_progress == null)
            {
                return;
            }
            if (canAwaken && !_hasShownAwakenHint)
            {
                _hasShownAwakenHint = true;
                _hasShownPointHint = true;
                _progress.ShowMessage("BP가 " + cost + " 모였습니다. " + _openKey + " 키로 각성 창을 열어 스킬을 각성하세요.", _hintSeconds);
            }
            else if (!_hasShownPointHint)
            {
                _hasShownPointHint = true;
                _progress.ShowMessage("전투 승리로 BP 1을 얻었습니다. BP " + cost + "로 스킬 하나를 각성할 수 있습니다(" + _openKey + " 키).", _hintSeconds);
            }
        }

        private void RefreshNodes()
        {
            PlayerRuntimeState state = _battle.PlayerState;
            BasicSkillEnhancementAsset enhancement = _battle.SkillEnhancement;
            string[] ids = enhancement.BasicSkillIds.ToArray();
            SkillData[] before = enhancement.CreateSkills(_battle.BaseSkills, Array.Empty<string>());
            SkillData[] after = enhancement.CreateSkills(_battle.BaseSkills, ids);
            int cost = enhancement.AwakeningCost;
            _points.text = "보유 BP  " + state.BattlePoints;
            for (int i = 0; i < _nodes.Length && i < ids.Length; i++)
            {
                bool isAwakened = state.AwakenedSkillIds.Contains(ids[i]);
                bool canAwaken = !isAwakened && state.BattlePoints >= cost;
                string status = isAwakened ? "각성 완료" : "[" + (i + 1) + "] 각성 · BP " + cost;
                _nodes[i].Show(TutorialMonster.GetElementName(before[i].Element), DescribeStats(before[i]),
                    DescribeStats(after[i]), DescribeEffect(after[i].Element), status, isAwakened, canAwaken,
                    isAwakened ? _awakenedLinkColor : _lockedLinkColor);
            }
        }

        private static string DescribeStats(SkillData skill)
        {
            return "위력 " + skill.Power + "   치명 +" + Mathf.RoundToInt((float)skill.BonusCriticalChance * 100f) + "%\n"
                + "과열 +" + skill.RageGain + "   메모리 " + skill.MemoryCost;
        }

        // 전투 규칙의 각성 효과 값을 그대로 보여 준다. 실험 규칙이 켜져 있으면 전투에 쓰는 값과 같은 기본값으로 부가 효과도 적는다.
        private string DescribeEffect(BattleElement element)
        {
            var rules = new BattleCombatRules();
            BattleExperimentRules experiment = _battle.IsBattleExperimentOn ? new BattleExperimentRules() : null;
            switch (element)
            {
                case BattleElement.Oblivion:
                    return "공격한 상대의 메모리를 " + rules.AwakenedOblivionSteal + " 강탈" + (experiment == null ? ""
                        : "\nHP가 가장 낮은 다른 적에게 피해 " + ToPercent(experiment.OblivionProjectileRatio) + "% 추가 사출");
                case BattleElement.Imprint:
                    // 실험 규칙에서는 1회 피해 대신 여러 번 나눠 준다.
                    return experiment == null
                        ? "상대가 행동할 때 스킬 데미지의 " + ToPercent(rules.AwakenedImprintRatio) + "% 피해"
                        : "상대가 행동할 때마다 스킬 데미지의 " + ToPercent(experiment.ImprintTickRatio) + "% 피해 (" + experiment.ImprintTicks + "회)";
                case BattleElement.Afterimage:
                    return "다음 턴 방어 시 메모리 " + rules.AwakenedAfterimageRecovery + " 회복" + (experiment == null ? ""
                        : "\n다음 차례 전에 맞으면 위력의 " + ToPercent(experiment.AfterimageCounterRatio) + "%로 반격");
                default:
                    return "";
            }
        }

        private static int ToPercent(double ratio)
        {
            return Mathf.RoundToInt((float)ratio * 100f);
        }
    }
}
