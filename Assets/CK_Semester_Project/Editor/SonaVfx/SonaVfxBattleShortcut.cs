using System;
using System.Collections.Generic;
using System.Reflection;
using CK.SemesterProject.LevelDesign;
using CK.SemesterProject.Tutorial;
using Unity.Cinemachine;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CK.SemesterProject.EditorTools
{
    /// <summary>
    /// 임시 지름길. 플레이를 시작하면 시작 연출과 첫 전투(경비병)를 건너뛰고 바로 소나전에 들어간다.
    /// 게임 코드와 씬은 바꾸지 않는다. 게임이 원래 가진 길(시작 연출 건너뛰기, 보스룸 영역에 들어서면 시작되는 강제 전투)을
    /// 에디터가 대신 밟을 뿐이라, 전투는 걸어서 들어갔을 때와 같은 방식으로 시작된다.
    /// </summary>
    public static class SonaVfxBattleShortcut
    {
        private enum Step { Idle, SkipOpening, EnterBossRoom, WaitForBattle, Done }

        private const string LogPrefix = "[소나 이펙트 에디터] ";
        // 사람이 건너뛰기 키로 낼 수 있는 가장 빠른 시점(1초 동안 누름)보다 앞서지 않는다.
        private const float SkipAfterSeconds = 1f;
        // 플레이가 이미 진행된 뒤(창을 나중에 열었을 때 등)에는 끼어들지 않는다.
        private const float StartWindowSeconds = 3f;
        private const float TimeoutSeconds = 20f;
        // 건너뛴 직후 카메라 전환이 다음 프레임에 끝나므로, 그 뒤에 플레이어를 옮긴다.
        private const int SettleFrames = 3;
        // 소나전은 원래 두 번째 전투다. 첫 전투를 건너뛰므로 그 전투 하나를 치른 것으로 맞춘다.
        private const int SkippedBattles = 1;
        // BossBattleTrigger가 플레이어를 찾는 높이(발 기준 몸통 높이)와 같은 값.
        private const float BodyHeight = 0.9f;

        private static Step _step;
        private static bool _decided;
        private static float _deadline;
        private static int _settleFrame;
        private static LevelProgress _progress;
        private static BossBattleTrigger _trigger;

        /// <summary>창이 매 프레임 부른다. enabled는 '플레이를 시작하면 바로 소나전으로 이동' 토글 값.</summary>
        public static void Tick(bool enabled)
        {
            if (!EditorApplication.isPlaying)
            {
                Reset();
                return;
            }
            if (!_decided)
            {
                // 이번 플레이에서 할지 말지는 시작할 때 한 번만 정한다. 플레이 도중에 토글을 켜면 다음 플레이부터 적용된다.
                _decided = true;
                _trigger = Object.FindFirstObjectByType<BossBattleTrigger>();
                _progress = Object.FindFirstObjectByType<LevelProgress>();
                // 보스룸이 없는 씬(작업 씬 등)에서는 아무것도 하지 않는다.
                if (enabled && Time.time <= StartWindowSeconds && _trigger != null && _trigger.Boss != null && _progress != null)
                {
                    _step = Step.SkipOpening;
                    _deadline = Time.unscaledTime + TimeoutSeconds;
                }
            }
            if (_step == Step.Idle || _step == Step.Done)
            {
                return;
            }
            if (_progress == null || _trigger == null || _progress.Player == null)
            {
                Fail("씬에서 플레이어나 보스룸을 찾지 못했습니다.");
                return;
            }
            if (Time.unscaledTime > _deadline)
            {
                Fail("시간 안에 전투가 시작되지 않았습니다.");
                return;
            }
            switch (_step)
            {
                case Step.SkipOpening:
                    if (Time.time < SkipAfterSeconds)
                    {
                        return;
                    }
                    TutorialStartSequence opening = Object.FindFirstObjectByType<TutorialStartSequence>();
                    if (opening != null && opening.isActiveAndEnabled)
                    {
                        opening.SkipOpening();
                    }
                    if (!MarkEarlierBattlesDone())
                    {
                        Debug.LogWarning(LogPrefix + "전투 안내 진행 상태를 맞추지 못했습니다. 소나전에서 첫 전투용 안내가 나올 수 있습니다.");
                    }
                    _settleFrame = Time.frameCount + SettleFrames;
                    _step = Step.EnterBossRoom;
                    return;
                case Step.EnterBossRoom:
                    // 연출이 아직 조작을 잡고 있으면 풀릴 때까지 기다린다.
                    if (Time.frameCount < _settleFrame || _progress.IsControlLocked || _progress.IsInBattle)
                    {
                        return;
                    }
                    EnterBossRoom(_progress.Player, _trigger);
                    _step = Step.WaitForBattle;
                    return;
                case Step.WaitForBattle:
                    if (_progress.IsInBattle)
                    {
                        _step = Step.Done;
                        Debug.Log(LogPrefix + "시작 연출과 첫 전투를 건너뛰고 소나전에 들어갔습니다. "
                            + "끄려면 소나 이펙트 에디터의 '전투에서 조정'에서 '플레이를 시작하면 바로 소나전으로 이동'을 끄세요.");
                    }
                    return;
            }
        }

        private static void Reset()
        {
            _step = Step.Idle;
            _decided = false;
            _progress = null;
            _trigger = null;
        }

        private static void Fail(string reason)
        {
            _step = Step.Done;
            Debug.LogWarning(LogPrefix + "바로 소나전으로 이동하지 못했습니다. " + reason);
        }

        // 플레이어를 보스룸 영역 한가운데 바닥에 세운다. 전투는 BossBattleTrigger가 평소처럼 시작한다.
        private static void EnterBossRoom(Transform player, BossBattleTrigger trigger)
        {
            Bounds bounds = trigger.GetComponent<BoxCollider>().bounds;
            Transform boss = trigger.Boss.transform;
            var feet = new Vector3(bounds.center.x, FindFloorHeight(bounds, player, boss), bounds.center.z);
            Vector3 toBoss = Vector3.ProjectOnPlane(boss.position - feet, Vector3.up);
            Quaternion rotation = toBoss.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(toBoss) : player.rotation;

            // TutorialBattleController.SetPlayerPose와 같은 순서(이동 중에는 CharacterController를 끈다).
            CharacterController controller = player.GetComponent<CharacterController>();
            bool wasEnabled = controller != null && controller.enabled;
            if (controller != null)
            {
                controller.enabled = false;
            }
            player.SetPositionAndRotation(feet, rotation);
            if (controller != null)
            {
                controller.enabled = wasEnabled;
            }
            CinemachineCamera follow = player.GetComponentInChildren<CinemachineCamera>();
            if (follow != null)
            {
                follow.PreviousStateIsValid = false;
            }
            Physics.SyncTransforms();
        }

        // 영역 안에서 설 수 있는 가장 높은 바닥. 몸통 높이가 영역 안에 들어와야 전투가 시작된다.
        private static float FindFloorHeight(Bounds bounds, Transform player, Transform boss)
        {
            float lowest = bounds.min.y - BodyHeight;
            float highest = bounds.max.y - BodyHeight;
            float best = float.NegativeInfinity;
            var origin = new Vector3(bounds.center.x, bounds.max.y, bounds.center.z);
            foreach (RaycastHit hit in Physics.RaycastAll(origin, Vector3.down, bounds.size.y + BodyHeight + 1f, ~0, QueryTriggerInteraction.Ignore))
            {
                Transform target = hit.collider.transform;
                if (target.IsChildOf(player) || target.IsChildOf(boss))
                {
                    continue;
                }
                if (hit.point.y >= lowest && hit.point.y <= highest && hit.point.y > best)
                {
                    best = hit.point.y;
                }
            }
            if (!float.IsNegativeInfinity(best))
            {
                return best;
            }
            // 바닥을 못 찾으면 보스가 서 있는 높이를 쓰고, 그것도 영역 밖이면 영역 안으로 맞춘다.
            return Mathf.Clamp(boss.position.y, lowest, highest);
        }

        // 전투 안내(BattleTutorialDirector)는 전투 횟수로 무엇을 보여 줄지 정한다. 건너뛴 전투의 안내는 본 것으로,
        // 그 전투에서 해금되는 기능은 해금된 것으로 맞춰서 소나전이 평소처럼 두 번째 전투로 다뤄지게 한다.
        // 게임 코드에 테스트용 입구를 새로 내지 않으려고 비공개 값을 직접 고친다. 이름이 바뀌면 false를 돌려준다.
        private static bool MarkEarlierBattlesDone()
        {
            BattleTutorialDirector director = Object.FindFirstObjectByType<BattleTutorialDirector>();
            if (director == null)
            {
                return true;
            }
            const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
            Type type = typeof(BattleTutorialDirector);
            FieldInfo count = type.GetField("_battleCount", flags);
            var completed = type.GetField("CompletedTutorials", flags)?.GetValue(null) as HashSet<string>;
            var unlocked = type.GetField("UnlockedFeatures", flags)?.GetValue(null) as HashSet<string>;
            var table = new SerializedObject(director).FindProperty("_table")?.objectReferenceValue as TextAsset;
            if (count == null || count.FieldType != typeof(int) || completed == null || unlocked == null || table == null)
            {
                return false;
            }
            foreach (BattleTutorialEntry entry in BattleTutorialTable.Parse(table.text))
            {
                if (entry.Condition >= SkippedBattles)
                {
                    continue;
                }
                completed.Add(entry.Id);
                foreach (string feature in entry.Features)
                {
                    unlocked.Add(feature);
                }
            }
            count.SetValue(null, Mathf.Max((int)count.GetValue(null), SkippedBattles));
            return true;
        }
    }
}
