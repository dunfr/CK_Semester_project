using System.Collections;
using System.Linq;
using CK.SemesterProject.Battle;
using UnityEngine;

namespace CK.SemesterProject.Tutorial
{
    // TODO 테스트 버전: BattleExperimentRules 결과(망각 추가 사출, 각인 도트, 잔상 반격, 보스 페이즈, 약점 처치 추가 행동)를 연출한다.
    // 실험 규칙을 정식 채택하면 TutorialBattleController 연출로 옮기고, 버리면 이 컴포넌트와 BattleExperiment 프리팹을 지운다.
    [RequireComponent(typeof(TutorialBattleController))]
    public sealed class BattleExperimentPresenter : MonoBehaviour
    {
        [SerializeField, Tooltip("각성 망각 추가 사출 구체. 주 대상에서 추가 대상까지 날아갑니다")]
        private GameObject _projectilePrefab;
        [SerializeField, Tooltip("추가 사출이 주 대상에서 피어나 출발하는 순간의 이펙트")]
        private GameObject _projectileLaunchPrefab;
        [SerializeField, Tooltip("추가 사출이 닿은 자리의 이펙트")]
        private GameObject _projectileImpactPrefab;
        [SerializeField, Tooltip("각인 도트 피해가 들어갈 때 대상 위치의 이펙트")]
        private GameObject _imprintTickPrefab;
        [SerializeField, Tooltip("보스 페이즈(속성) 전환 이펙트")]
        private GameObject _phasePrefab;
        [SerializeField, Min(0f), Tooltip("주 타격이 닿은 뒤 추가 사출이 피어나기 시작하기까지의 지연(초)")]
        private float _projectileDelay = 0.45f;
        [SerializeField, Min(0f), Tooltip("구체가 주 대상 위에서 커지며 모이는 시간(초). 이 시간이 끝나면 날아갑니다")]
        private float _projectileChargeSeconds = 0.35f;
        [SerializeField, Min(0.05f), Tooltip("추가 사출 비행 시간(초)")]
        private float _projectileFlightSeconds = 0.6f;
        [SerializeField, Min(0.1f), Tooltip("일회성 이펙트를 지우기까지의 시간(초)")]
        private float _effectLifetime = 2.2f;
        [SerializeField, Tooltip("이펙트를 띄우는 높이(m)")]
        private float _height = 1f;

        private const float MaxHitWaitSeconds = 4f;

        private TutorialBattleController _controller;
        private BattleDamageLabels _labels;
        private long _lastActionId = -1;
        private long _counterActionId = -1;

        private void Awake()
        {
            _controller = GetComponent<TutorialBattleController>();
            _labels = GetComponent<BattleDamageLabels>();
        }

        // 컨트롤러가 Update에서 행동을 제출·완료한 뒤에 새 결과를 읽는다.
        private void LateUpdate()
        {
            if (!_controller.IsInBattle || !_controller.IsBattleExperimentOn)
            {
                _lastActionId = -1;
                _counterActionId = -1;
                return;
            }
            BattleActionResult pending = _controller.PendingResult;
            if (pending != null && pending.ActionId != _lastActionId)
            {
                _lastActionId = pending.ActionId;
                OnNewResult(pending);
            }
            if (pending != null && pending.ActionId == _counterActionId && _controller.HasMonsterHitLanded)
            {
                _counterActionId = -1;
                PresentCounter(pending);
            }
        }

        private void OnNewResult(BattleActionResult result)
        {
            bool isPlayer = result.Request.ActorId == "player";
            foreach (BattleStateChange change in result.Changes)
            {
                if (change.Before.CurrentElement != change.After.CurrentElement && !change.After.IsDead)
                {
                    Spawn(_phasePrefab, change.After.InstanceId);
                    _controller.AppendNotice(change.After.Data.DisplayName + " 페이즈 전환 → "
                        + TutorialMonster.GetElementName(change.After.CurrentElement) + " (약점 "
                        + TutorialMonster.GetElementName(BattleMath.WeaknessOf(change.After.CurrentElement)) + ")");
                }
            }
            if (result.IsTurnStartEffect)
            {
                PresentImprintTick(result);
                return;
            }
            if (result.WasSkipped || result.Request.Kind != BattleActionKind.Skill)
            {
                return;
            }
            if (isPlayer && result.GrantsExtraAction)
            {
                _controller.AppendNotice("약점 처치 · 추가 행동");
            }
            if (isPlayer && result.Hit != null && result.Hit.ProjectileTargetId != null)
            {
                StartCoroutine(FlyProjectile(result.Request.TargetId, result.Hit.ProjectileTargetId));
            }
            if (!isPlayer && result.Hit != null && result.Hit.CounterDamage > 0)
            {
                // 몬스터 공격이 플레이어에게 닿은 순간 반격 피해를 보여 준다.
                _counterActionId = result.ActionId;
            }
        }

        private void PresentImprintTick(BattleActionResult result)
        {
            BattleStateChange tick = result.Changes.FirstOrDefault(change => change.HpDelta < 0 && change.Before.ImprintDamage > 0);
            if (tick == null)
            {
                return;
            }
            string id = tick.After.InstanceId;
            // 이 이펙트는 플레이어 각성 각인용이라, 몬스터 각인 공격이 플레이어에게 남긴 도트에는 피해 숫자와 알림만 띄운다.
            if (id != "player")
            {
                Spawn(_imprintTickPrefab, id);
            }
            if (_labels != null && TryGetUnit(id, out Transform unit))
            {
                _labels.Show(unit, -tick.HpDelta, id == "player", false, _controller.BattleCamera);
            }
            int remaining = tick.After.ImprintTurns;
            _controller.AppendNotice("각인 도트 " + -tick.HpDelta + (remaining > 0 ? " (남은 " + remaining + "회)" : " (종료)"));
        }

        private void PresentCounter(BattleActionResult result)
        {
            string attacker = result.Request.ActorId;
            if (_labels != null && TryGetUnit(attacker, out Transform unit))
            {
                _labels.Show(unit, result.Hit.CounterDamage, false, false, _controller.BattleCamera);
            }
            _controller.AppendNotice("잔상 반격 " + result.Hit.CounterDamage);
        }

        private IEnumerator FlyProjectile(string fromId, string toId)
        {
            // 주 타격이 닿아 HP 표시가 실제 값까지 내려간 뒤에 출발한다(스킬 모션 길이가 스킬마다 다르다).
            for (float waited = 0f; waited < MaxHitWaitSeconds && IsHitPending(fromId); waited += Time.deltaTime)
            {
                yield return null;
            }
            yield return new WaitForSeconds(_projectileDelay);
            // 적이 하나라 같은 대상에 다시 사출하면 머리 위에서 차오르는 연출 없이 바로 꽂는다(보스가 기를 모으는 것처럼 보이지 않게).
            if (fromId == toId)
            {
                Spawn(_projectileImpactPrefab, toId);
                yield break;
            }
            if (_projectilePrefab == null || !TryGetUnit(fromId, out Transform from) || !TryGetUnit(toId, out Transform to))
            {
                yield break;
            }
            // 주 대상 머리 위에서 구체가 피어나 커진 뒤 출발해야 사출되는 과정이 보인다.
            Vector3 start = from.position + Vector3.up * (_height + 0.6f);
            Spawn(_projectileLaunchPrefab, start);
            GameObject orb = Instantiate(_projectilePrefab, start, Quaternion.identity);
            for (float t = 0f; t < 1f; t += Time.deltaTime / Mathf.Max(_projectileChargeSeconds, 0.01f))
            {
                orb.transform.localScale = Vector3.one * Mathf.SmoothStep(0.05f, 1f, t);
                yield return null;
            }
            orb.transform.localScale = Vector3.one;
            Vector3 lift = Vector3.up * _height;
            const float arc = 1.2f;
            for (float t = 0f; t < 1f; t += Time.deltaTime / _projectileFlightSeconds)
            {
                if (to == null)
                {
                    break;
                }
                Vector3 end = to.position + lift;
                orb.transform.position = Vector3.Lerp(start, end, t) + Vector3.up * (arc * 4f * t * (1f - t));
                yield return null;
            }
            if (to != null)
            {
                Spawn(_projectileImpactPrefab, to.position + lift);
            }
            // 꼬리와 흩날린 입자가 자연스럽게 사라지도록 방출만 멈추고 조금 뒤에 지운다.
            foreach (ParticleSystem system in orb.GetComponentsInChildren<ParticleSystem>())
            {
                system.Stop(false, ParticleSystemStopBehavior.StopEmitting);
            }
            Destroy(orb, 1.2f);
        }

        private bool IsHitPending(string unitId)
        {
            CombatantState unit = _controller.Snapshot?.Combatants.FirstOrDefault(state => state.InstanceId == unitId);
            return unit != null && _controller.GetDisplayedHp(unit) > unit.Hp;
        }

        private void Spawn(GameObject prefab, string unitId)
        {
            if (TryGetUnit(unitId, out Transform unit))
            {
                Spawn(prefab, unit.position + Vector3.up * _height);
            }
        }

        private void Spawn(GameObject prefab, Vector3 position)
        {
            if (prefab != null)
            {
                Destroy(Instantiate(prefab, position, Quaternion.identity), _effectLifetime);
            }
        }

        private bool TryGetUnit(string id, out Transform unit)
        {
            if (id == "player")
            {
                unit = _controller.PlayerRoot;
                return unit != null;
            }
            return _controller.TryGetMonsterTransform(id, out unit);
        }
    }
}
