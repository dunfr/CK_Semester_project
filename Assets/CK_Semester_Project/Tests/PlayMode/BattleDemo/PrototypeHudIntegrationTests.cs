using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using CK.SemesterProject.Battle;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace CK.SemesterProject.Battle.Tests
{
    public sealed class PrototypeHudIntegrationTests
    {
        private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
        private Component _battle;
        private Component _hud;
        private PlayerRuntimeState _playerState;
        private TutorialBattleTestArena _arena;

        // Tutorial 코드는 기존 Assembly-CSharp에 있어 asmdef 테스트에서는 런타임 타입으로 접근한다.
        [UnitySetUp]
        public IEnumerator LoadScene()
        {
            SceneManager.LoadScene("Assets/CK_Semester_Project/Prototype/Scenes/TutorialDummyModelingDemo.unity");
            yield return null;
            _battle = GameObject.Find("Tutorial Battle").GetComponent("TutorialBattleController");
            _hud = _battle.GetComponent("PrototypeHudPresenter");
            _battle.GetType().GetField("_automaticEncounters", PrivateInstance).SetValue(_battle, false);
            _playerState = (PlayerRuntimeState)Type.GetType("CK.SemesterProject.Tutorial.PlayerSessionState, Assembly-CSharp")
                .GetProperty("Current").GetValue(null);
            _playerState.RestoreFull();
            _arena = new TutorialBattleTestArena(_battle);
            yield return null;
            yield return null;
            _hud.GetType().GetField("_bannerStartedAt", PrivateInstance).SetValue(_hud, Time.unscaledTime);
        }

        [UnityTearDown]
        public IEnumerator RestoreScene()
        {
            if (_battle != null)
            {
                _battle.GetType().GetMethod("CancelBattle").Invoke(_battle, null);
            }
            _arena?.Dispose();
            _arena = null;
            yield return null;
        }

        [UnityTest]
        public IEnumerator FieldVitalsAndMovementRemainWithoutUnavailableControls()
        {
            _playerState.SetVitals(731, 143);
            yield return null;
            Assert.That(Text("Runtime Field Vitals"), Does.Contain("731/1500").And.Contain("143/200"));
            Assert.That(GameObject.Find("Fuchsia Player").GetComponent("FloorTravelButtons"), Is.Null);
            string[] unavailable = { "Travel First Floor", "Travel Second Floor", "03_Menu_C", "04_Menu_J",
                "05_Menu_ESC", "07_Tab_Button", "08_R_Button", "11_Interact_E",
                "SkillButton_LockedBoundary", "SkillDetailsPrompt" };
            Transform[] ui = _hud.GetType().GetField("_fieldRoot", PrivateInstance).GetValue(_hud)
                is GameObject field ? field.GetComponentInParent<Canvas>().GetComponentsInChildren<Transform>(true) : null;
            Assert.That(ui, Is.Not.Null);
            Assert.That(ui.Any(item => unavailable.Contains(item.name)), Is.False);
            Component movement = GameObject.Find("Fuchsia Player").GetComponent("PlayerMovement");
            Assert.That(((Behaviour)movement).enabled, Is.True);
            Vector3 destination = movement.transform.position + Vector3.right * 3f;
            movement.GetType().GetMethod("Teleport").Invoke(movement, new object[] { destination });
            yield return null;
            Assert.That(Vector3.ProjectOnPlane(movement.transform.position - destination, Vector3.up).magnitude,
                Is.LessThan(.01f));
            Component progress = UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None)
                .Single(item => item.GetType().Name == "LevelProgress");
            Assert.That(Text("Runtime Location"), Is.Not.Null.And.Not.Empty);
            Assert.That(Text("Runtime Location"), Is.EqualTo(progress.GetType().GetProperty("AreaName").GetValue(progress)));
            Assert.That(Text("Runtime Location EN"), Is.Not.Null.And.Not.Empty);
            Assert.That(Text("Runtime Location EN"), Is.EqualTo(progress.GetType().GetProperty("AreaNameEnglish").GetValue(progress)));
            Assert.That(Text("Story Objective"), Is.EqualTo(progress.GetType().GetProperty("Objective").GetValue(progress)));
            Assert.That(GameObject.Find("Tutorial Level Content"), Is.Null);
        }

        [UnityTest]
        public IEnumerator AreaBannerFadesAndSprintButtonResetsOnDisable()
        {
            CanvasGroup banner = GameObject.Find("02_Floor_Banner").GetComponent<CanvasGroup>();
            Assert.That(banner.alpha, Is.EqualTo(1f));
            Assert.That(banner.blocksRaycasts, Is.False);
            _hud.GetType().GetField("_bannerStartedAt", PrivateInstance).SetValue(_hud, Time.unscaledTime - 3.1f);
            yield return null;
            Assert.That(banner.alpha, Is.InRange(0.35f, 0.65f));
            _hud.GetType().GetField("_bannerStartedAt", PrivateInstance).SetValue(_hud, Time.unscaledTime - 4f);
            yield return null;
            Assert.That(banner.gameObject.activeSelf, Is.False);
            Component movement = GameObject.Find("Fuchsia Player").GetComponent("PlayerMovement");
            Click("12_Sprint_Shift");
            Assert.That(movement.GetType().GetProperty("IsSprintToggled").GetValue(movement), Is.True);
            Click("12_Sprint_Shift");
            Assert.That(movement.GetType().GetProperty("IsSprintToggled").GetValue(movement), Is.False);
            Click("12_Sprint_Shift");
            ((Behaviour)movement).enabled = false;
            Assert.That(movement.GetType().GetProperty("IsSprintToggled").GetValue(movement), Is.False);
            ((Behaviour)movement).enabled = true;
            Assert.That(GameObject.Find("11_Interact_LMB"), Is.Not.Null);
        }

        [UnityTest]
        public IEnumerator SprintMovesFasterAndLeftClickUiStartsNearbyBattle()
        {
            Component movement = GameObject.Find("Fuchsia Player").GetComponent("PlayerMovement");
            MethodInfo move = movement.GetType().GetMethod("Move", PrivateInstance);
            Vector3 start = movement.transform.position;
            move.Invoke(movement, new object[] { Vector2.up, false, false });
            float walkDistance = Vector3.ProjectOnPlane(movement.transform.position - start, Vector3.up).magnitude;
            start = movement.transform.position;
            move.Invoke(movement, new object[] { Vector2.up, true, false });
            float sprintDistance = Vector3.ProjectOnPlane(movement.transform.position - start, Vector3.up).magnitude;
            Assert.That(walkDistance, Is.GreaterThan(0f));
            Assert.That(sprintDistance / walkDistance, Is.EqualTo(1.8f).Within(.05f));
            move.Invoke(movement, new object[] { Vector2.zero, true, false });
            Assert.That(movement.GetType().GetProperty("IsSprinting").GetValue(movement), Is.False);
            Assert.That(BeginBattle(true), Is.True, "좌클릭 UI로 실제 필드 전투가 시작되어야 합니다.");
            yield return null;
            Assert.That(Snapshot(), Is.Not.Null);
        }

        [UnityTest, Category("BattleSkillMenu")]
        public IEnumerator ArrowSelectionOpensDescriptionWithoutExecutingAndWraps()
        {
            Assert.That(BeginBattle(), Is.True);
            yield return new WaitForSeconds(1.1f);
            _battle.GetType().GetMethod("SelectTarget").Invoke(_battle, new object[] { 0 });
            yield return null;
            Transform details = UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .SelectMany(canvas => canvas.GetComponentsInChildren<Transform>(true)).Single(item => item.name == "SkillDescriptionPanel");
            Assert.That(details.gameObject.activeSelf, Is.False);
            BattleSnapshot before = Snapshot();
            MethodInfo move = _hud.GetType().GetMethod("MoveSkillSelection");
            move.Invoke(_hud, new object[] { 1 });
            Assert.That(_hud.GetType().GetProperty("IsCommandPhase").GetValue(_hud), Is.False);
            Assert.That(_hud.GetType().GetProperty("SelectedSkill").GetValue(_hud), Is.EqualTo(1));
            Assert.That(details.gameObject.activeSelf, Is.True);
            Assert.That(Text("SkillNameText"), Is.EqualTo("테스트_각인"));
            Assert.That(Snapshot(), Is.SameAs(before), "방향키 선택은 비용을 소모하거나 턴을 진행하지 않습니다.");
            move.Invoke(_hud, new object[] { 1 });
            move.Invoke(_hud, new object[] { 1 });
            Assert.That(_hud.GetType().GetProperty("SelectedSkill").GetValue(_hud), Is.EqualTo(0));
            move.Invoke(_hud, new object[] { -1 });
            Assert.That(_hud.GetType().GetProperty("SelectedSkill").GetValue(_hud), Is.EqualTo(2));
            _battle.GetType().GetMethod("CancelBattle").Invoke(_battle, null);
            yield return null;
            Assert.That(BeginBattle(), Is.True);
            yield return new WaitForSeconds(1.1f);
            _battle.GetType().GetMethod("SelectTarget").Invoke(_battle, new object[] { 0 });
            yield return null;
            Assert.That(details.gameObject.activeSelf, Is.False, "다음 전투에는 설명을 닫아야 합니다.");
            Assert.That(_hud.GetType().GetProperty("IsCommandPhase").GetValue(_hud), Is.True);
        }

        [UnityTest, Category("BattleSkillMenu")]
        public IEnumerator SkillViewShowsElementTagAndOptionalRange()
        {
            Assert.That(BeginBattle(), Is.True);
            yield return new WaitForSeconds(1.1f);
            _battle.GetType().GetMethod("SelectTarget").Invoke(_battle, new object[] { 0 });
            yield return null;
            _hud.GetType().GetMethod("ExecuteCommand").Invoke(_hud, new object[] { 3 });
            GameObject details = (GameObject)_hud.GetType().GetField("_skillDetailsPanel", PrivateInstance).GetValue(_hud);
            Assert.That(details.activeInHierarchy, Is.True);
            Component type = (Component)_hud.GetType().GetField("_skillType", PrivateInstance).GetValue(_hud);
            Assert.That(type, Is.Not.Null);
            Assert.That((string)type.GetType().GetProperty("text").GetValue(type), Does.StartWith("속성 : "));
            Component range = (Component)_hud.GetType().GetField("_skillRange", PrivateInstance).GetValue(_hud);
            if (range != null)
            {
                Assert.That((string)range.GetType().GetProperty("text").GetValue(range), Is.EqualTo("단일").Or.EqualTo("전체"));
            }
        }

        [UnityTest, Category("BattleSkillMenu")]
        public IEnumerator EnterKeepsUsingHighlightedSkillWithoutExtraConfirmation()
        {
            Assert.That(BeginBattle(), Is.True);
            yield return new WaitForSeconds(1.1f);
            _battle.GetType().GetMethod("SelectTarget").Invoke(_battle, new object[] { 0 });
            yield return null;
            MethodInfo confirm = _hud.GetType().GetMethod("ExecuteSelectedSkill");
            Assert.That(_hud.GetType().GetProperty("HasSkillSelection").GetValue(_hud), Is.False);
            confirm.Invoke(_hud, null);
            Assert.That(Snapshot().Phase, Is.EqualTo(BattlePhase.AwaitingPresentation));
            yield return null;
            Transform details = (Transform)((GameObject)_hud.GetType().GetField("_skillDetailsPanel", PrivateInstance).GetValue(_hud)).transform;
            Assert.That(details.gameObject.activeSelf, Is.False);
        }

        [UnityTest, Category("BattleSkillMenu")]
        public IEnumerator InvestmentPanelFollowsSelectedSkillPositionAndRotation()
        {
            Assert.That(BeginBattle(), Is.True);
            yield return new WaitForSeconds(1.1f);
            _battle.GetType().GetMethod("SelectTarget").Invoke(_battle, new object[] { 0 });
            yield return null;
            _hud.GetType().GetMethod("ExecuteCommand").Invoke(_hud, new object[] { 0 });
            _hud.GetType().GetMethod("MoveSkillSelection").Invoke(_hud, new object[] { 1 });
            RectTransform panel = (RectTransform)GameObject.Find("MemoryThrowPanel").transform;
            RectTransform skill = (RectTransform)GameObject.Find("SkillButton_QuickSlash").transform;
            Assert.That(panel.anchoredPosition, Is.EqualTo(skill.anchoredPosition));
            Assert.That(panel.localRotation, Is.EqualTo(skill.localRotation));
        }

        [UnityTest, Category("BattleSkillMenu")]
        public IEnumerator SelectingSkillThenExecutingUsesCoreCostsAndRestoresField()
        {
            Assert.That(BeginBattle(), Is.True, "테스트 전투 공간에서 단독 전투 배치를 확보해야 합니다.");
            yield return new WaitForSeconds(1.1f);
            _battle.GetType().GetMethod("SelectTarget").Invoke(_battle, new object[] { 0 });
            yield return null;
            Assert.That((bool)_battle.GetType().GetProperty("CanChooseAction").GetValue(_battle), Is.True);
            BattleSnapshot before = Snapshot();
            Click("Command_SkillSelect");
            Click("SkillButton_QuickSlash");
            Assert.That(Snapshot().TurnId, Is.EqualTo(before.TurnId), "선택만으로 행동하면 안 됩니다.");
            Assert.That(_hud.GetType().GetProperty("SelectedSkill").GetValue(_hud), Is.EqualTo(1));
            Click("MemoryThrowPanel");
            yield return null;
            Assert.That(Text("Runtime Investment"), Does.Contain("비용 20"));
            Assert.That(Text("SkillNameText"), Is.EqualTo("테스트_각인"));
            Click("Use Selected Skill");
            BattleSnapshot after = Snapshot();
            Assert.That(after.Phase, Is.EqualTo(BattlePhase.AwaitingPresentation));
            Assert.That(after.Combatants.Single(unit => unit.InstanceId == "player").Memory,
                Is.EqualTo(before.Combatants.Single(unit => unit.InstanceId == "player").Memory - 35));
            Assert.That(after.Combatants.Single(unit => unit.InstanceId == "monster").Hp,
                Is.LessThan(before.Combatants.Single(unit => unit.InstanceId == "monster").Hp));
            yield return null;
            Assert.That(GameObject.Find("PlayerTurnUI"), Is.Null, "연출 중에는 조작 패널이 숨겨져야 합니다.");
            _battle.GetType().GetMethod("CancelBattle").Invoke(_battle, null);
            yield return null;
            Assert.That(GameObject.Find("Default_State"), Is.Not.Null);
            Assert.That(GameObject.Find("Battle_State"), Is.Null);
            Assert.That(Text("Runtime Field Vitals"), Does.Contain("200/200"));
        }

        [UnityTest, Category("BattleSkillMenu")]
        public IEnumerator UnaffordableInvestmentDisablesActionsAndShowsLocks()
        {
            _playerState.SetVitals(1000, 10);
            Assert.That(BeginBattle(), Is.True);
            yield return new WaitForSeconds(1.1f);
            _battle.GetType().GetMethod("SelectTarget").Invoke(_battle, new object[] { 0 });
            yield return null;
            _hud.GetType().GetMethod("ExecuteCommand").Invoke(_hud, new object[] { 0 });
            Click("SkillButton_NormalAttack");
            _battle.GetType().GetMethod("SetInvestmentStage").Invoke(_battle, new object[] { 5 });
            yield return null;
            Component execute = GameObject.Find("Use Selected Skill").GetComponent("Button");
            Assert.That(execute.GetType().GetProperty("interactable").GetValue(execute), Is.False);
            Transform investment = GameObject.Find("MemoryThrowPanel").transform;
            Assert.That(investment.Find("MemorySlot_05/Lock").gameObject.activeSelf, Is.True);
            Assert.That(Text("Runtime Investment"), Does.Contain("비용 100"));
            _hud.GetType().GetMethod("ReturnToCommands").Invoke(_hud, null);
            Component defend = GameObject.Find("Command_Defend").GetComponent("Button");
            Assert.That(defend.GetType().GetProperty("interactable").GetValue(defend), Is.False);
            BattleSnapshot before = Snapshot();
            _hud.GetType().GetMethod("ExecuteCommand").Invoke(_hud, new object[] { 1 });
            Assert.That(Snapshot(), Is.SameAs(before), "투자 비용이 부족하면 방어 커맨드도 실행하지 않습니다.");
        }

        [UnityTest]
        public IEnumerator ExistingArtworkAndPanelsFitSupportedViewportsWithoutCovers()
        {
            GameObject field = (GameObject)_battle.GetType().GetField("_fieldUI", PrivateInstance).GetValue(_battle);
            Canvas canvas = field.GetComponentInParent<Canvas>();
            Assert.That(canvas.GetComponentsInChildren<Transform>(true).Any(t => t.name.EndsWith("Backdrop")), Is.False);
            Component panel = canvas.GetComponentsInChildren<Component>(true)
                .Single(c => c.name == "SkillPanel" && c.GetType().Name == "Image");
            UnityEngine.Object sprite = (UnityEngine.Object)panel.GetType().GetProperty("sprite").GetValue(panel);
            Assert.That(sprite.name, Is.EqualTo("Turn_SkillPanel_Shell_BlankNumber"));
            ((Behaviour)canvas.GetComponent("CanvasScaler")).enabled = false;
            canvas.renderMode = RenderMode.WorldSpace;
            RectTransform root = (RectTransform)canvas.transform;
            string[] panels = { "01_Location", "02_Floor_Banner", "06_Student_Card", "09_Story_Panel", "10_Minimap",
                "CombatHeader", "EnemyNameBanner", "WaveTurnControls", "EnemyCard", "SkillPanel", "SkillDescriptionPanel",
                "MemoryThrowPanel", "Use Selected Skill", "HUD Defend", "PlayerPortrait", "Runtime Field Vitals", "11_Interact_LMB", "12_Sprint_Shift", "Runtime Interaction Hint Panel", "Runtime Level Feedback Panel", "Runtime Route Hint Panel" };
            foreach (Vector2 size in new[] { new Vector2(1920, 1080), new Vector2(1920, 1440), new Vector2(2520, 1080) })
            {
                root.sizeDelta = size;
                Canvas.ForceUpdateCanvases();
                foreach (RectTransform rect in canvas.GetComponentsInChildren<RectTransform>(true).Where(r => panels.Contains(r.name)))
                {
                    Vector3[] corners = new Vector3[4];
                    rect.GetWorldCorners(corners);
                    foreach (Vector3 corner in corners)
                    {
                        Vector3 local = root.InverseTransformPoint(corner);
                        Assert.That(local.x, Is.InRange(root.rect.xMin - 1, root.rect.xMax + 1), rect.name + " / " + size);
                        Assert.That(local.y, Is.InRange(root.rect.yMin - 1, root.rect.yMax + 1), rect.name + " / " + size);
                    }
                }
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator MinimapDrawsFloorPlanAndStopsInBattle()
        {
            // 청사진 미니맵은 위에서 찍는 카메라 없이 NavMesh로 평면도를 굽는다.
            Assert.That(GameObject.Find("Field Minimap Camera"), Is.Null);
            Component map = GameObject.Find("Runtime Minimap").GetComponent("RawImage");
            Component blueprint = map.GetComponent("FieldMinimapBlueprint");
            Assert.That(blueprint, Is.Not.Null);
            PropertyInfo hasFloorPlan = blueprint.GetType().GetProperty("HasFloorPlan");
            float start = Time.unscaledTime;
            while (!(bool)hasFloorPlan.GetValue(blueprint) && Time.unscaledTime - start < 5f)
            {
                yield return null;
            }
            Assert.That(hasFloorPlan.GetValue(blueprint), Is.True);
            Assert.That(map.GetType().GetProperty("texture").GetValue(map), Is.Not.Null);
            Assert.That(BeginBattle(), Is.True);
            yield return null;
            Assert.That(((Behaviour)blueprint).isActiveAndEnabled, Is.False);
        }

        [UnityTest]
        public IEnumerator ObjectiveTargetDrawsRouteOnMinimap()
        {
            Component blueprint = GameObject.Find("Runtime Minimap").GetComponent("FieldMinimapBlueprint");
            PropertyInfo routePoints = blueprint.GetType().GetProperty("RoutePointCount");
            Component progress = UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None)
                .Single(item => item.GetType().Name == "LevelProgress");
            MethodInfo setObjective = progress.GetType().GetMethod("SetObjective", new[] { typeof(string), typeof(Transform) });
            Transform desk = GameObject.Find("I03_DeskCardKey").transform;
            setObjective.Invoke(progress, new object[] { "안내선 확인", desk });
            yield return null;
            yield return null;
            Assert.That(progress.GetType().GetProperty("ObjectiveTarget").GetValue(progress), Is.SameAs(desk));
            Assert.That((int)routePoints.GetValue(blueprint), Is.GreaterThanOrEqualTo(2));
            setObjective.Invoke(progress, new object[] { "안내선 없음", null });
            yield return null;
            yield return null;
            Assert.That((int)routePoints.GetValue(blueprint), Is.EqualTo(0));
        }

        [UnityTest, Category("BattleSkillMenu")]
        public IEnumerator EnemyClickOpensCommandUiOnlyAfterTargeting()
        {
            Assert.That(BeginBattle(false, false), Is.True);
            yield return new WaitForSeconds(1.1f);
            Transform commands = UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .SelectMany(canvas => canvas.GetComponentsInChildren<Transform>(true))
                .Single(item => item.name == "PlayerTurnUI");
            Assert.That(commands.gameObject.activeSelf, Is.False);
            Assert.That(GameObject.Find("EnemyName_TMP"), Is.Not.Null);
            Assert.That(GameObject.Find("PlayerStatusPanel"), Is.Not.Null);
            Vector2 emptyPoint = new Vector2(4, 4);
            Assert.That(_battle.GetType().GetMethod("TrySelectBattleTargetAtScreenPoint")
                .Invoke(_battle, new object[] { emptyPoint }), Is.False);
            Assert.That(commands.gameObject.activeSelf, Is.False);
            Transform enemy = GameObject.Find("emey AI").transform;
            Vector3 point = Camera.main.WorldToScreenPoint(enemy.GetComponentInChildren<Collider>().bounds.center);
            Assert.That(_battle.GetType().GetMethod("TrySelectBattleTargetAtScreenPoint")
                .Invoke(_battle, new object[] { (Vector2)point }), Is.True);
            yield return null;
            Assert.That(commands.gameObject.activeSelf, Is.True);
            Assert.That(commands.Find("CommandSelect").gameObject.activeSelf, Is.True);
            Assert.That(_hud.GetType().GetProperty("IsCommandPhase").GetValue(_hud), Is.True);
            GameObject skills = (GameObject)_hud.GetType().GetField("_skillPanel", PrivateInstance).GetValue(_hud);
            Assert.That(skills.activeSelf, Is.False);
            Assert.That(GameObject.Find("MemoryThrowPanel"), Is.Null);
            _hud.GetType().GetMethod("ExecuteCommand").Invoke(_hud, new object[] { 0 });
            Assert.That(commands.Find("CommandSelect").gameObject.activeSelf, Is.False);
            Assert.That(_hud.GetType().GetProperty("HasSkillSelection").GetValue(_hud), Is.False);
            Assert.That(GameObject.Find("SkillPanel"), Is.Not.Null);
            Assert.That(GameObject.Find("MemoryThrowPanel"), Is.Not.Null);
            Assert.That(GameObject.Find("EnemyCard"), Is.Null);
            _battle.GetType().GetMethod("CancelBattle").Invoke(_battle, null);
            yield return null;
            Assert.That(BeginBattle(false, false), Is.True);
            yield return new WaitForSeconds(1.1f);
            Assert.That(commands.gameObject.activeSelf, Is.False, "새 전투에서 타깃 선택 상태가 초기화되어야 합니다.");
        }

        [UnityTest, Category("BattleSkillMenu")]
        public IEnumerator SkillViewReturnsToCommandsAndDefendAdvancesTurn()
        {
            Assert.That(BeginBattle(), Is.True);
            yield return new WaitForSeconds(1.1f);
            _battle.GetType().GetMethod("SelectTarget").Invoke(_battle, new object[] { 0 });
            yield return null;
            Assert.That(_hud.GetType().GetProperty("IsCommandPhase").GetValue(_hud), Is.True);
            GameObject details = (GameObject)_hud.GetType().GetField("_skillDetailsPanel", PrivateInstance).GetValue(_hud);
            GameObject back = (GameObject)_hud.GetType().GetField("_backHint", PrivateInstance).GetValue(_hud);
            Assert.That(details.activeSelf, Is.False);
            Assert.That(back.activeSelf, Is.False);
            BattleSnapshot before = Snapshot();
            _hud.GetType().GetMethod("ExecuteCommand").Invoke(_hud, new object[] { 3 });
            Assert.That(_hud.GetType().GetProperty("IsCommandPhase").GetValue(_hud), Is.False);
            Assert.That(_hud.GetType().GetProperty("HasSkillSelection").GetValue(_hud), Is.True);
            Assert.That(details.activeInHierarchy, Is.True);
            Assert.That(back.activeInHierarchy, Is.True);
            _hud.GetType().GetMethod("ReturnToCommands").Invoke(_hud, null);
            Assert.That(_hud.GetType().GetProperty("IsCommandPhase").GetValue(_hud), Is.True);
            Assert.That(_hud.GetType().GetProperty("HasSkillSelection").GetValue(_hud), Is.False);
            Assert.That(GameObject.Find("CommandSelect"), Is.Not.Null);
            Assert.That(details.activeSelf, Is.False);
            Assert.That(back.activeSelf, Is.False);
            Assert.That(Snapshot(), Is.SameAs(before), "메뉴 전환만으로 턴을 진행하지 않습니다.");
            _hud.GetType().GetMethod("ExecuteCommand").Invoke(_hud, new object[] { 1 });
            BattleSnapshot after = Snapshot();
            Assert.That(after.TurnId != before.TurnId || after.Phase != before.Phase, Is.True,
                "방어 커맨드는 전투 코어의 턴을 진행해야 합니다.");
        }

        [UnityTest, Category("BattleSkillMenu")]
        public IEnumerator TurnSlotsKeepPlayerFirstAndHighlightCurrentActor()
        {
            Assert.That(BeginBattle(), Is.True);
            yield return new WaitForSeconds(1.1f);
            _battle.GetType().GetMethod("SelectTarget").Invoke(_battle, new object[] { 0 });
            yield return null;
            BattleSnapshot state = Snapshot();
            CombatantState[] units = new[] { state.Combatants.Single(unit => unit.Data.Team == BattleTeam.Player) }
                .Concat(state.Combatants.Where(unit => unit.Data.Team == BattleTeam.Monster)).ToArray();
            object[] slots = ((Array)_hud.GetType().GetField("_turnSlots", PrivateInstance).GetValue(_hud))
                .Cast<object>().ToArray();
            Assert.That(slots.Length, Is.GreaterThanOrEqualTo(units.Length), "테스트 씬에는 모든 유닛의 슬롯이 필요합니다.");
            GameObject[] roots = slots.Select(slot => (GameObject)slot.GetType().GetProperty("Root").GetValue(slot)).ToArray();
            GameObject[] highlights = slots.Select(slot => (GameObject)slot.GetType().GetProperty("Highlight").GetValue(slot)).ToArray();
            Component name = (Component)slots[0].GetType().GetProperty("Name").GetValue(slots[0]);
            Assert.That(name.GetType().GetProperty("text").GetValue(name), Is.EqualTo("01"));
            Assert.That(roots.Count(root => root != null && root.activeInHierarchy), Is.EqualTo(units.Length));
            Assert.That(highlights.Count(highlight => highlight != null && highlight.activeInHierarchy), Is.EqualTo(1));
            int actorSlot = Array.FindIndex(units, unit => unit.InstanceId == state.CurrentActorId);
            Assert.That(actorSlot, Is.GreaterThanOrEqualTo(0));
            Assert.That(highlights[actorSlot], Is.Not.Null);
            Assert.That(highlights[actorSlot].activeInHierarchy, Is.True, "현재 행동할 유닛의 고정 슬롯을 강조해야 합니다.");
            for (int index = 0; index < roots.Length; index++)
            {
                Assert.That(roots[index], Is.Not.Null);
                Assert.That(roots[index].activeSelf, Is.EqualTo(index < units.Length));
            }
        }

        [UnityTest, Category("BattleSkillMenu")]
        public IEnumerator EnemyHeadBarsMatchLivingMonstersAfterTargetSelection()
        {
            Array bars = (Array)_hud.GetType().GetField("_enemyHeadBars", PrivateInstance).GetValue(_hud);
            if (bars == null || bars.Length == 0)
            {
                Assert.Ignore("머리 위 체력바가 연결되지 않은 씬입니다.");
            }
            Assert.That(BeginBattle(), Is.True);
            yield return new WaitForSeconds(1.1f);
            _battle.GetType().GetMethod("SelectTarget").Invoke(_battle, new object[] { 0 });
            yield return null;
            Canvas.ForceUpdateCanvases();
            int living = Snapshot().Combatants.Count(unit => unit.Data.Team == BattleTeam.Monster && !unit.IsDead);
            RectTransform[] roots = bars.Cast<object>().Where(bar => bar != null)
                .Select(bar => (RectTransform)bar.GetType().GetProperty("Root").GetValue(bar)).ToArray();
            Assert.That(roots.Count(root => root != null && root.gameObject.activeInHierarchy), Is.EqualTo(living),
                "살아 있는 몬스터마다 머리 위 체력바 하나가 켜져야 합니다.");
        }

        private bool BeginBattle(bool useFieldUi = false, bool selectTarget = true)
        {
            MonoBehaviour enemy = UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None)
                .Single(item => item.GetType().Name == "EnemyStateMachine" && item.name == "emey AI");
            CharacterController player = GameObject.Find("Fuchsia Player").GetComponent<CharacterController>();
            Array members = Array.CreateInstance(enemy.GetType(), 1);
            members.SetValue(enemy, 0);
            for (int index = 0; index < 8; index++)
            {
                NavMeshHit hit;
                Vector3 offset = Quaternion.Euler(0f, index * 45f, 0f) * Vector3.forward * 2f;
                if (!NavMesh.SamplePosition(enemy.transform.position + offset, out hit, 1f, NavMesh.AllAreas))
                {
                    continue;
                }
                player.enabled = false;
                player.transform.position = hit.position + Vector3.up * 0.05f;
                player.enabled = true;
                Physics.SyncTransforms();
                _battle.GetType().GetMethod("CancelBattle").Invoke(_battle, null);
                bool entered;
                if (useFieldUi)
                {
                    if (!(bool)_battle.GetType().GetProperty("CanInitiateNearbyBattle").GetValue(_battle))
                    {
                        continue;
                    }
                    // 선제공격 모션·히트스톱을 끄면 클릭한 프레임에 바로 진입한다.
                    _battle.GetType().GetField("_fieldStrikeHitStopSeconds", PrivateInstance).SetValue(_battle, 0f);
                    _battle.GetType().GetField("_fieldStrikeAnimatorState", PrivateInstance).SetValue(_battle, "");
                    Click("11_Interact_LMB");
                    entered = Snapshot() != null;
                }
                else
                {
                    entered = (bool)_battle.GetType().GetMethod("BeginBattle").Invoke(_battle,
                        new object[] { enemy, BattleEntryCondition.PlayerInitiated, members });
                }
                if (entered)
                {
                    if (selectTarget)
                    {
                        _battle.GetType().GetMethod("SelectTarget").Invoke(_battle, new object[] { 0 });
                    }
                    return true;
                }
            }
            return false;
        }

        private BattleSnapshot Snapshot()
        {
            return (BattleSnapshot)_battle.GetType().GetProperty("Snapshot").GetValue(_battle);
        }

        private static void Click(string name)
        {
            Component button = GameObject.Find(name).GetComponent("Button");
            ((UnityEvent)button.GetType().GetProperty("onClick").GetValue(button)).Invoke();
        }

        private static string Text(string name)
        {
            Component text = GameObject.Find(name).GetComponent("TextMeshProUGUI");
            return (string)text.GetType().GetProperty("text").GetValue(text);
        }
    }
}
