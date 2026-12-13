using System;
using System.Collections.Generic;
using System.Linq;
using CK.SemesterProject.LevelDesign;
using CK.SemesterProject.Tutorial;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;
using UnityEngine.Timeline;
using Object = UnityEngine.Object;

namespace CK.SemesterProject.EditorTools
{
    /// <summary>
    /// 소나 이펙트 에디터의 '전투에서 조정'. 플레이 중인 실제 소나전에서 소나 공격을 멈춰 놓고
    /// 이펙트 트랜스폼을 고친 뒤, 그 값을 작업 씬에 되돌려 저장한다.
    /// - 멈춤: Time.timeScale을 0으로 두고, 소나 Animator 시간을 직접 옮겨 프레임을 넘겨 본다.
    /// - 조정: 선택한 이펙트의 로컬 위치·회전·크기가 바뀌면 조정 값으로 기억한다.
    ///   전투용 이펙트는 공격마다 새로 만들어지므로, 새로 생길 때마다 기억한 값을 다시 입힌다.
    /// - 반영: 플레이를 끈 뒤 작업 씬의 같은 이펙트에 값을 쓰고, 씬을 저장하고, 전투 프리팹을 다시 내보낸다.
    /// 소나 이펙트 에디터 창이 열려 있는 동안만 동작한다(창이 Tick을 부른다).
    /// </summary>
    public static class SonaVfxBattleTuner
    {
        /// <summary>전투에서 바꾼 트랜스폼 하나. 값은 전투 프리팹 안에서의 로컬 값이다.</summary>
        [Serializable]
        public sealed class Adjustment
        {
            /// <summary>타임라인 클립이 가리키는 이펙트의 exposedName.</summary>
            public string Key;
            /// <summary>이펙트 이름(표시용).</summary>
            public string Effect;
            /// <summary>이펙트 루트에서 이 트랜스폼까지의 경로. 루트 자신이면 빈 문자열.</summary>
            public string Path;
            public Vector3 Position;
            public Quaternion Rotation;
            public Vector3 Scale;

            public string Label => string.IsNullOrEmpty(Path) ? Effect : Effect + "/" + Path;
        }

        /// <summary>전투 프리팹에 들어 있는 이펙트 하나(타임라인 클립이 켜고 끄는 단위).</summary>
        public sealed class EffectInfo
        {
            public string Key;
            public string Name;
            /// <summary>트랙이 음소거돼 전투에서 나오지 않는 이펙트.</summary>
            public bool IsMuted;
            /// <summary>지금 살아 있는 전투 이펙트 오브젝트. 소나가 공격 중일 때만 있다.</summary>
            public GameObject Live;

            internal PropertyName Exposed;
            internal readonly List<Vector2> Ranges = new List<Vector2>();

            public bool IsVisibleAt(float seconds)
            {
                return !IsMuted && Ranges.Any(range => seconds >= range.x && seconds < range.y);
            }

            public float FirstStart => Ranges.Count > 0 ? Ranges.Min(range => range.x) : 0f;
        }

        [Serializable]
        private sealed class Store
        {
            public List<Adjustment> Items = new List<Adjustment>();
        }

        private struct Pose
        {
            public Vector3 Position;
            public Quaternion Rotation;
            public Vector3 Scale;

            public static Pose Of(Transform transform)
            {
                return new Pose { Position = transform.localPosition, Rotation = transform.localRotation, Scale = transform.localScale };
            }

            public void ApplyTo(Transform transform)
            {
                transform.SetLocalPositionAndRotation(Position, Rotation);
                transform.localScale = Scale;
            }
        }

        // 전투 프리팹 안의 트랜스폼 하나. Baseline은 프리팹에 저장된 값이다.
        private sealed class Slot
        {
            public EffectInfo Effect;
            public string Path;
            public Pose Baseline;
            public Transform Live;
            public Pose Seen;
        }

        private const string StoreKey = "CK.SonaVfx.BattleTuning.Adjustments";
        private const string ApplyAfterPlayKey = "CK.SonaVfx.BattleTuning.ApplyAfterPlay";
        private const string UndoApply = "전투에서 조정한 값 반영";
        private const float SeekStep = 1f / 60f;
        // 손을 떼고 이만큼(초) 지나면 그 자리에서 이펙트를 처음부터 다시 계산해 보여 준다.
        private const double SettleSeconds = 0.25d;
        private const float ReplayHoldSeconds = 0.35f;
        private const double SearchSeconds = 0.1d;

        private static readonly List<EffectInfo> EffectList = new List<EffectInfo>();
        private static readonly List<Slot> Slots = new List<Slot>();
        private static bool _hasBaseline;
        private static float _frameRate = 30f;
        private static Store _store;

        private static SonaAttackVfx _live;
        private static PlayableDirector _liveDirector;
        private static Animator _animator;
        private static int _attackStateHash;
        private static float _clipLength;
        private static float _seconds;
        private static bool _isAttackPlaying;

        private static bool _frozen;
        private static float _savedTimeScale = 1f;
        private static float _freezeSeconds;
        private static int _handledInstanceId;

        private static bool _replaying;
        private static bool _replayLoop;
        private static float _replayTime;
        private static float _replayReturn;
        private static float _replayHold;
        private static double _lastRealtime;

        private static double _changedAt = -1d;
        private static double _nextSearchAt;
        // 플레이를 끄는 중. 꺼질 때까지 게임을 다시 멈추거나 새 이펙트를 건드리지 않는다.
        private static bool _exiting;
        private static string _selectedKey;
        private static string _selectedPath;

        #region 설정·상태

        /// <summary>켜 두면 소나 공격이 <see cref="AutoFreezeFrame"/>에 닿는 순간 자동으로 멈춘다.</summary>
        public static bool AutoFreeze { get; set; }
        public static int AutoFreezeFrame { get; set; } = 34;

        /// <summary>소나 공격 이펙트가 재생 중인지(멈춰 있을 때도 true).</summary>
        public static bool IsAttackPlaying => _isAttackPlaying;
        public static bool IsFrozen => _frozen;
        public static bool IsReplaying => _replaying;
        public static float FrameRate => _frameRate;
        /// <summary>지금 소나 공격 모션의 프레임(타임라인 기준).</summary>
        public static float CurrentFrame => _seconds * _frameRate;
        /// <summary>넘겨 볼 수 있는 마지막 프레임. 이 뒤로 가면 게임이 이펙트를 끄고 다시 켜지 않는다.</summary>
        public static int LastFrame { get; private set; }
        public static bool ApplyAfterPlayRequested => SessionState.GetBool(ApplyAfterPlayKey, false);

        public static IReadOnlyList<EffectInfo> Effects
        {
            get
            {
                EnsureBaseline();
                return EffectList;
            }
        }

        public static IReadOnlyList<Adjustment> Adjustments => GetStore().Items;

        #endregion

        #region 매 프레임 처리

        /// <summary>소나 이펙트 에디터 창이 매 에디터 프레임 부른다.</summary>
        public static void Tick()
        {
            if (!EditorApplication.isPlaying)
            {
                // 플레이를 꺼도 스크립트는 다시 로드되지 않는다. 남아 있는 플레이 중 상태를 지운다.
                _exiting = false;
                _live = null;
                _isAttackPlaying = false;
                _frozen = false;
                _replaying = false;
                return;
            }
            if (_exiting)
            {
                return;
            }
            SonaAttackVfx live = FindLive();
            if (live != _live)
            {
                BindLive(live);
            }
            if (_live == null)
            {
                _isAttackPlaying = false;
                if (_frozen)
                {
                    Unfreeze(false);
                }
                return;
            }

            bool hasTime = _live.Driver.TryGetAttackTime(out float seconds, out _);
            _isAttackPlaying = hasTime && _live.IsPlaying;
            if (hasTime)
            {
                _seconds = seconds;
            }
            if (_isAttackPlaying && _clipLength <= 0f)
            {
                PrepareAnimator();
            }

            if (_frozen)
            {
                if (!_isAttackPlaying)
                {
                    Unfreeze(false);
                }
                else if (Time.timeScale != 0f)
                {
                    // 게임 쪽(일시정지 메뉴 등)이 시간을 다시 흐르게 했다. 멈춤이 풀린 것으로 본다.
                    _frozen = false;
                    _replaying = false;
                }
            }
            else if (AutoFreeze && _isAttackPlaying && _live.GetInstanceID() != _handledInstanceId
                && CurrentFrame >= AutoFreezeFrame && AutoFreezeFrame <= LastFrame)
            {
                if (Freeze())
                {
                    // 멈춘 순간은 게임 프레임에 따라 조금 지나 있으므로, 지정한 프레임에 정확히 맞춰 보여 준다.
                    Seek(AutoFreezeFrame);
                }
            }

            if (_replaying)
            {
                StepReplay();
                return;
            }
            TrackChanges();
            if (_changedAt >= 0d && EditorApplication.timeSinceStartup - _changedAt > SettleSeconds)
            {
                _changedAt = -1d;
                SaveStore();
                if (_frozen)
                {
                    // 월드 좌표로 뿌려진 파티클은 옮기기 전 자리에 남아 있다. 지금 프레임까지 다시 계산해 새 자리에서 나오게 한다.
                    Seek(CurrentFrame);
                }
            }
        }

        /// <summary>창을 닫거나 플레이를 끌 때 부른다. 멈춰 둔 게임 시간을 되돌린다.</summary>
        public static void Shutdown()
        {
            if (_frozen)
            {
                Unfreeze(EditorApplication.isPlaying);
            }
            if (_changedAt >= 0d)
            {
                _changedAt = -1d;
                SaveStore();
            }
            _live = null;
            _liveDirector = null;
            _animator = null;
            _isAttackPlaying = false;
            _replaying = false;
            _hasBaseline = false;
        }

        /// <summary>플레이가 꺼지기 시작할 때 부른다. 멈춘 시간을 되돌리고, 꺼질 때까지 아무것도 하지 않는다.</summary>
        public static void NotifyExitingPlayMode()
        {
            Shutdown();
            _exiting = true;
        }

        private static SonaAttackVfx FindLive()
        {
            if (_live != null)
            {
                return _live;
            }
            // 소나가 공격하지 않는 동안에는 씬 전체를 매 프레임 뒤지지 않는다.
            double now = EditorApplication.timeSinceStartup;
            if (now < _nextSearchAt)
            {
                return null;
            }
            _nextSearchAt = now + SearchSeconds;
            foreach (SonaAttackVfx vfx in Object.FindObjectsByType<SonaAttackVfx>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (vfx.Driver != null)
                {
                    return vfx;
                }
            }
            return null;
        }

        // 소나가 공격할 때마다 전투 이펙트가 새로 만들어진다. 기억해 둔 조정 값을 새 이펙트에 다시 입힌다.
        private static void BindLive(SonaAttackVfx live)
        {
            _live = live;
            _liveDirector = live != null ? live.GetComponent<PlayableDirector>() : null;
            _animator = null;
            _clipLength = 0f;
            _replaying = false;
            EnsureBaseline();
            foreach (EffectInfo effect in EffectList)
            {
                effect.Live = _liveDirector != null
                    ? _liveDirector.GetReferenceValue(effect.Exposed, out bool isValid) as GameObject : null;
            }
            foreach (Slot slot in Slots)
            {
                Transform root = slot.Effect.Live != null ? slot.Effect.Live.transform : null;
                slot.Live = root == null ? null : slot.Path.Length == 0 ? root : root.Find(slot.Path);
                if (slot.Live == null)
                {
                    continue;
                }
                Adjustment adjustment = FindAdjustment(slot.Effect.Key, slot.Path);
                if (adjustment != null)
                {
                    new Pose { Position = adjustment.Position, Rotation = adjustment.Rotation, Scale = adjustment.Scale }.ApplyTo(slot.Live);
                }
                slot.Seen = Pose.Of(slot.Live);
            }
            if (live == null)
            {
                return;
            }
            LastFrame = Mathf.Max(0, Mathf.CeilToInt((float)live.EndTime * _frameRate) - 1);
            // 직전 공격에서 고르던 이펙트를 새 이펙트에서도 이어서 고를 수 있게 다시 선택한다.
            if (_selectedKey != null && Selection.activeObject == null)
            {
                Slot selected = FindSlot(_selectedKey, _selectedPath);
                if (selected != null && selected.Live != null)
                {
                    Selection.activeGameObject = selected.Live.gameObject;
                }
            }
        }

        // 선택한 트랜스폼이 바뀌었으면 조정 값으로 기억한다. 선택하지 않은 것이 바뀐 것은 사용자가 고친 것이 아니므로 넘긴다.
        private static void TrackChanges()
        {
            foreach (Slot slot in Slots)
            {
                if (slot.Live == null)
                {
                    continue;
                }
                bool isSelected = Selection.Contains(slot.Live.gameObject);
                if (isSelected && Selection.activeGameObject == slot.Live.gameObject)
                {
                    _selectedKey = slot.Effect.Key;
                    _selectedPath = slot.Path;
                }
                Pose pose = Pose.Of(slot.Live);
                if (IsSame(pose, slot.Seen))
                {
                    continue;
                }
                slot.Seen = pose;
                if (!isSelected)
                {
                    continue;
                }
                Record(slot, pose);
                _changedAt = EditorApplication.timeSinceStartup;
            }
        }

        private static void RefreshSeen()
        {
            foreach (Slot slot in Slots)
            {
                if (slot.Live != null)
                {
                    slot.Seen = Pose.Of(slot.Live);
                }
            }
        }

        #endregion

        #region 멈춤·프레임 이동

        /// <summary>소나 공격을 지금 프레임에서 멈춘다. 소나가 공격 중이 아니거나 게임이 이미 멈춰 있으면 false.</summary>
        public static bool Freeze()
        {
            if (_frozen)
            {
                return true;
            }
            if (_live == null || !_isAttackPlaying || Time.timeScale <= 0f || !PrepareAnimator())
            {
                return false;
            }
            _savedTimeScale = Time.timeScale;
            _freezeSeconds = _seconds;
            _handledInstanceId = _live.GetInstanceID();
            Time.timeScale = 0f;
            _frozen = true;
            RefreshSeen();
            return true;
        }

        /// <summary>멈춘 자리로 돌아가 게임을 이어서 재생한다.</summary>
        public static void Resume()
        {
            if (_frozen)
            {
                Unfreeze(true);
            }
        }

        private static void Unfreeze(bool restorePose)
        {
            _replaying = false;
            if (restorePose && _live != null && _live.IsPlaying && _clipLength > 0f)
            {
                // 넘겨 보던 프레임이 아니라 멈춘 순간으로 돌아가야 전투 진행과 모션이 어긋나지 않는다.
                SeekSeconds(_freezeSeconds);
            }
            Time.timeScale = _savedTimeScale > 0f ? _savedTimeScale : 1f;
            _frozen = false;
        }

        /// <summary>멈춘 상태에서 프레임을 옮긴다. 처음부터 그 프레임까지 다시 계산하므로 이펙트가 실제 재생과 같은 모양으로 나온다.</summary>
        public static void Seek(float frame)
        {
            if (!_frozen || _live == null || _clipLength <= 0f)
            {
                return;
            }
            _replaying = false;
            SeekSeconds(Mathf.Clamp(frame, 0f, LastFrame) / _frameRate);
        }

        private static void SeekSeconds(float target)
        {
            float time = 0f;
            while (true)
            {
                SetTime(Mathf.Min(time, target));
                if (time >= target)
                {
                    break;
                }
                time += SeekStep;
            }
            _seconds = target;
            RefreshSeen();
        }

        // 소나 모션과 이펙트 타임라인을 같은 시간으로 옮긴다. 게임이 LateUpdate에서 하는 일과 같다.
        private static void SetTime(float seconds)
        {
            _animator.Play(_attackStateHash, 0, seconds / _clipLength);
            _animator.Update(0f);
            _liveDirector.time = seconds;
            _liveDirector.Evaluate();
        }

        private static bool PrepareAnimator()
        {
            MonsterAnimationDriver driver = _live.Driver;
            _animator = driver.GetComponent<Animator>();
            SerializedProperty stateName = new SerializedObject(driver).FindProperty("_attackState");
            _attackStateHash = Animator.StringToHash(stateName != null && !string.IsNullOrEmpty(stateName.stringValue) ? stateName.stringValue : "Attack");

            bool isNext = _animator.IsInTransition(0) && _animator.GetNextAnimatorStateInfo(0).shortNameHash == _attackStateHash;
            AnimatorClipInfo[] clips = isNext ? _animator.GetNextAnimatorClipInfo(0) : _animator.GetCurrentAnimatorClipInfo(0);
            _clipLength = clips.Length > 0 && clips[0].clip != null ? clips[0].clip.length : 0f;
            if (_clipLength <= 0f)
            {
                return false;
            }
            float lastSeconds = Mathf.Min((float)_live.EndTime, _clipLength);
            LastFrame = Mathf.Max(0, Mathf.CeilToInt(lastSeconds * _frameRate) - 1);
            return true;
        }

        /// <summary>멈춘 상태에서 공격을 처음부터 실제 속도로 다시 본다. 끝나면 보던 프레임으로 돌아온다.</summary>
        public static void StartReplay(bool loop)
        {
            if (!_frozen || _live == null || _clipLength <= 0f)
            {
                return;
            }
            if (!_replaying)
            {
                _replayReturn = _seconds;
            }
            _replaying = true;
            _replayLoop = loop;
            _replayTime = 0f;
            _replayHold = 0f;
            _lastRealtime = EditorApplication.timeSinceStartup;
            SetTime(0f);
            _seconds = 0f;
        }

        public static void StopReplay()
        {
            if (!_replaying)
            {
                return;
            }
            _replaying = false;
            if (_frozen && _live != null)
            {
                SeekSeconds(_replayReturn);
            }
        }

        private static void StepReplay()
        {
            double now = EditorApplication.timeSinceStartup;
            float delta = Mathf.Clamp((float)(now - _lastRealtime), 0f, 0.05f);
            _lastRealtime = now;
            if (_replayHold > 0f)
            {
                _replayHold -= delta;
                if (_replayHold > 0f)
                {
                    return;
                }
                _replayHold = 0f;
                if (_replayLoop)
                {
                    _replayTime = 0f;
                    SetTime(0f);
                    _seconds = 0f;
                }
                else
                {
                    StopReplay();
                }
                return;
            }
            float end = LastFrame / _frameRate;
            _replayTime = Mathf.Min(_replayTime + delta, end);
            SetTime(_replayTime);
            _seconds = _replayTime;
            if (_replayTime >= end)
            {
                _replayHold = ReplayHoldSeconds;
            }
        }

        #endregion

        #region 이펙트 고르기·조정 값

        /// <summary>전투 이펙트를 씬에서 선택한다. 멈춰 있고 지금 프레임에서 안 보이는 이펙트면 보이는 프레임으로 옮긴다.</summary>
        public static bool Select(string key)
        {
            EffectInfo effect = Effects.FirstOrDefault(item => item.Key == key);
            if (effect == null || effect.Live == null)
            {
                return false;
            }
            if (_frozen && !effect.IsMuted && !effect.IsVisibleAt(_seconds))
            {
                Seek(Mathf.Min(effect.FirstStart * _frameRate + 2f, LastFrame));
            }
            Selection.activeGameObject = effect.Live;
            _selectedKey = key;
            _selectedPath = string.Empty;
            return true;
        }

        /// <summary>조정 값 하나를 버리고, 살아 있는 전투 이펙트도 원래 값으로 돌린다.</summary>
        public static void Revert(Adjustment adjustment)
        {
            if (adjustment == null || !GetStore().Items.Remove(adjustment))
            {
                return;
            }
            Slot slot = FindSlot(adjustment.Key, adjustment.Path);
            if (slot != null && slot.Live != null)
            {
                slot.Baseline.ApplyTo(slot.Live);
                slot.Seen = slot.Baseline;
                _changedAt = EditorApplication.timeSinceStartup;
            }
            SaveStore();
        }

        public static void RevertAll()
        {
            foreach (Adjustment adjustment in GetStore().Items.ToArray())
            {
                Revert(adjustment);
            }
        }

        /// <summary>조정 값이 원래 값에서 얼마나 바뀌었는지 한 줄로 적는다.</summary>
        public static string Describe(Adjustment adjustment)
        {
            Slot slot = FindSlot(adjustment.Key, adjustment.Path);
            if (slot == null)
            {
                return "위치 " + Format(adjustment.Position);
            }
            var parts = new List<string>();
            if (!IsSamePosition(adjustment.Position, slot.Baseline.Position))
            {
                parts.Add("위치 " + Format(adjustment.Position - slot.Baseline.Position, true));
            }
            if (!IsSameRotation(adjustment.Rotation, slot.Baseline.Rotation))
            {
                parts.Add("회전 " + Format(adjustment.Rotation.eulerAngles));
            }
            if (!IsSameScale(adjustment.Scale, slot.Baseline.Scale))
            {
                parts.Add("크기 " + Format(adjustment.Scale));
            }
            return string.Join(" · ", parts);
        }

        private static string Format(Vector3 value, bool signed = false)
        {
            string format = signed ? "+0.###;-0.###;0" : "0.###";
            return "(" + value.x.ToString(format) + ", " + value.y.ToString(format) + ", " + value.z.ToString(format) + ")";
        }

        private static void Record(Slot slot, Pose pose)
        {
            Store store = GetStore();
            Adjustment adjustment = FindAdjustment(slot.Effect.Key, slot.Path);
            if (IsSame(pose, slot.Baseline))
            {
                // 원래 값으로 돌아왔으면 조정한 것이 아니다.
                if (adjustment != null)
                {
                    store.Items.Remove(adjustment);
                }
                return;
            }
            if (adjustment == null)
            {
                adjustment = new Adjustment { Key = slot.Effect.Key, Effect = slot.Effect.Name, Path = slot.Path };
                store.Items.Add(adjustment);
            }
            adjustment.Position = pose.Position;
            adjustment.Rotation = pose.Rotation;
            adjustment.Scale = pose.Scale;
        }

        private static Adjustment FindAdjustment(string key, string path)
        {
            foreach (Adjustment adjustment in GetStore().Items)
            {
                if (adjustment.Key == key && adjustment.Path == path)
                {
                    return adjustment;
                }
            }
            return null;
        }

        private static Slot FindSlot(string key, string path)
        {
            EnsureBaseline();
            foreach (Slot slot in Slots)
            {
                if (slot.Effect.Key == key && slot.Path == path)
                {
                    return slot;
                }
            }
            return null;
        }

        private static Store GetStore()
        {
            if (_store == null)
            {
                _store = new Store();
                string json = SessionState.GetString(StoreKey, string.Empty);
                if (!string.IsNullOrEmpty(json))
                {
                    JsonUtility.FromJsonOverwrite(json, _store);
                }
            }
            return _store;
        }

        // 플레이를 끄면 스크립트가 다시 로드되므로, 조정 값은 에디터 세션에 적어 두었다가 다시 읽는다.
        private static void SaveStore()
        {
            SessionState.SetString(StoreKey, JsonUtility.ToJson(GetStore()));
        }

        private static bool IsSame(Pose a, Pose b)
        {
            return IsSamePosition(a.Position, b.Position) && IsSameRotation(a.Rotation, b.Rotation) && IsSameScale(a.Scale, b.Scale);
        }

        private static bool IsSamePosition(Vector3 a, Vector3 b) => (a - b).sqrMagnitude < 1e-10f;

        private static bool IsSameRotation(Quaternion a, Quaternion b) => Mathf.Abs(Quaternion.Dot(a, b)) > 1f - 1e-7f;

        private static bool IsSameScale(Vector3 a, Vector3 b) => (a - b).sqrMagnitude < 1e-10f;

        #endregion

        #region 전투 프리팹 읽기

        // 전투 프리팹에서 이펙트와 그 아래 트랜스폼의 원래 값을 읽는다. 조정 값은 이 값과 달라진 것만 기억한다.
        private static void EnsureBaseline()
        {
            if (_hasBaseline)
            {
                return;
            }
            _hasBaseline = true;
            EffectList.Clear();
            Slots.Clear();
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(SonaVfxBattleExport.PrefabPath);
            PlayableDirector director = prefab != null ? prefab.GetComponent<PlayableDirector>() : null;
            if (director == null || !(director.playableAsset is TimelineAsset timeline))
            {
                return;
            }
            _frameRate = Mathf.Max(1f, (float)timeline.editorSettings.frameRate);
            var byKey = new Dictionary<string, EffectInfo>();
            foreach (ControlTrack track in timeline.GetOutputTracks().OfType<ControlTrack>())
            {
                foreach (TimelineClip clip in track.GetClips())
                {
                    if (!(clip.asset is ControlPlayableAsset asset))
                    {
                        continue;
                    }
                    PropertyName exposed = asset.sourceGameObject.exposedName;
                    string key = exposed.ToString();
                    if (!byKey.TryGetValue(key, out EffectInfo effect))
                    {
                        var root = director.GetReferenceValue(exposed, out bool isValid) as GameObject;
                        if (!isValid || root == null)
                        {
                            continue;
                        }
                        effect = new EffectInfo { Key = key, Name = root.name, Exposed = exposed, IsMuted = true };
                        byKey.Add(key, effect);
                        EffectList.Add(effect);
                        AddSlots(effect, root.transform);
                    }
                    effect.IsMuted &= track.muted;
                    effect.Ranges.Add(new Vector2((float)clip.start, (float)clip.end));
                }
            }
        }

        private static void AddSlots(EffectInfo effect, Transform root)
        {
            var paths = new Dictionary<string, int>();
            Transform[] transforms = root.GetComponentsInChildren<Transform>(true);
            foreach (Transform transform in transforms)
            {
                string path = AnimationUtility.CalculateTransformPath(transform, root);
                paths[path] = paths.TryGetValue(path, out int count) ? count + 1 : 1;
            }
            foreach (Transform transform in transforms)
            {
                string path = AnimationUtility.CalculateTransformPath(transform, root);
                // 같은 이름의 형제가 있으면 경로로 구분할 수 없어 다루지 않는다.
                if (paths[path] == 1)
                {
                    Slots.Add(new Slot { Effect = effect, Path = path, Baseline = Pose.Of(transform) });
                }
            }
        }

        #endregion

        #region 작업 씬에 반영

        /// <summary>플레이를 끄고, 꺼진 뒤 조정 값을 작업 씬에 반영하도록 예약한다(반영은 소나 이펙트 에디터 창이 한다).</summary>
        public static void RequestApplyAfterPlay()
        {
            Shutdown();
            SessionState.SetBool(ApplyAfterPlayKey, true);
            if (EditorApplication.isPlaying)
            {
                _exiting = true;
                EditorApplication.ExitPlaymode();
            }
        }

        public static void ClearApplyAfterPlay()
        {
            SessionState.EraseBool(ApplyAfterPlayKey);
        }

        /// <summary>
        /// 조정 값을 작업 씬의 같은 이펙트에 쓰고, 작업 씬을 저장하고, 전투 프리팹을 다시 내보낸다.
        /// 작업 씬이 열려 있지 않으면 잠깐 열었다가 닫는다. 플레이 중에는 쓸 수 없다.
        /// </summary>
        public static bool ApplyToWorkbench(out string message)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                message = "플레이 모드를 끈 뒤 반영할 수 있습니다.";
                return false;
            }
            Store store = GetStore();
            if (store.Items.Count == 0)
            {
                message = "반영할 조정 값이 없습니다.";
                return false;
            }
            PlayableDirector director = SonaVfxWorkbench.FindDirector();
            Scene opened = default;
            bool openedHere = false;
            if (director == null)
            {
                if (!SonaVfxWorkbench.Exists(SonaVfxWorkbench.ScenePath))
                {
                    message = "소나 이펙트 작업 씬이 없습니다.";
                    return false;
                }
                opened = EditorSceneManager.OpenScene(SonaVfxWorkbench.ScenePath, OpenSceneMode.Additive);
                openedHere = true;
                director = SonaVfxWorkbench.FindDirector();
            }
            try
            {
                if (director == null || !(director.playableAsset is TimelineAsset timeline)
                    || !SonaVfxBattleExport.TryGetAnchors(director, out Animator sona, out Vector3 worldOrigin, out Vector3 targetGround))
                {
                    message = "작업 씬에서 소나 이펙트 타임라인이나 소나, 피격 위치를 찾지 못했습니다.";
                    return false;
                }
                _hasBaseline = false;
                EnsureBaseline();
                var effects = new Dictionary<string, GameObject>();
                foreach (ControlPlayableAsset asset in timeline.GetOutputTracks().OfType<ControlTrack>()
                    .SelectMany(track => track.GetClips()).Select(clip => clip.asset).OfType<ControlPlayableAsset>())
                {
                    effects[asset.sourceGameObject.exposedName.ToString()] = asset.sourceGameObject.Resolve(director);
                }

                int applied = 0;
                var missing = new List<string>();
                foreach (Adjustment adjustment in store.Items)
                {
                    effects.TryGetValue(adjustment.Key, out GameObject effect);
                    Transform transform = effect == null ? null
                        : adjustment.Path.Length == 0 ? effect.transform : effect.transform.Find(adjustment.Path);
                    if (transform == null)
                    {
                        missing.Add(adjustment.Label);
                        continue;
                    }
                    // 바뀐 성분만 쓴다. 손대지 않은 값까지 다시 쓰면 작업 씬 파일에 의미 없는 차이가 생긴다.
                    Slot slot = FindSlot(adjustment.Key, adjustment.Path);
                    bool position = slot == null || !IsSamePosition(adjustment.Position, slot.Baseline.Position);
                    bool rotation = slot == null || !IsSameRotation(adjustment.Rotation, slot.Baseline.Rotation);
                    bool scale = slot == null || !IsSameScale(adjustment.Scale, slot.Baseline.Scale);
                    if (!openedHere)
                    {
                        Undo.RecordObject(transform, UndoApply);
                    }
                    if (adjustment.Path.Length == 0 && !SonaVfxBattleExport.UsesSocket(effect, sona))
                    {
                        // 내보낼 때 '작업 씬 월드 값 - 기준점'으로 바꿔 넣은 이펙트. 같은 식을 거꾸로 푼다.
                        Vector3 origin = SonaVfxBattleExport.UsesTargetAnchor(effect) ? targetGround : worldOrigin;
                        if (position) transform.position = origin + adjustment.Position;
                        if (rotation) transform.rotation = adjustment.Rotation;
                        if (scale) transform.localScale = ToLocalScale(transform, adjustment.Scale);
                    }
                    else
                    {
                        // 소나 본에 붙은 이펙트와 이펙트 안쪽 트랜스폼은 로컬 값이 전투에서도 그대로 쓰인다.
                        if (position) transform.localPosition = adjustment.Position;
                        if (rotation) transform.localRotation = adjustment.Rotation;
                        if (scale) transform.localScale = adjustment.Scale;
                    }
                    PrefabUtility.RecordPrefabInstancePropertyModifications(transform);
                    EditorUtility.SetDirty(transform);
                    applied++;
                }
                if (applied == 0)
                {
                    message = "작업 씬에서 같은 이펙트를 찾지 못해 반영하지 못했습니다: " + string.Join(", ", missing);
                    return false;
                }

                Scene scene = director.gameObject.scene;
                // 실행 취소 기록은 프레임 끝에 처리되면서 씬을 '바뀜'으로 표시한다. 저장 뒤에 그렇게 되지 않도록 먼저 처리한다.
                Undo.FlushUndoRecordObjects();
                EditorSceneManager.MarkSceneDirty(scene);
                if (!SonaVfxWorkbench.SaveSceneOnly(scene))
                {
                    message = "작업 씬을 저장하지 못했습니다. 조정 값은 그대로 남겨 두었습니다.";
                    return false;
                }
                // 값은 이미 작업 씬에 들어갔으므로, 내보내기가 실패해도 조정 값은 비운다(다시 반영하면 같은 값을 또 쓸 뿐이다).
                store.Items.Clear();
                SaveStore();
                _hasBaseline = false;
                try
                {
                    SonaVfxBattleExport.ExportSavedWorkbench();
                    message = $"전투에서 조정한 트랜스폼 {applied}개를 작업 씬에 반영하고 전투 이펙트를 다시 내보냈습니다.";
                }
                catch (Exception exception)
                {
                    Debug.LogException(exception);
                    message = $"전투에서 조정한 트랜스폼 {applied}개를 작업 씬에 반영했습니다. 전투 이펙트 내보내기는 실패했습니다(Console 확인).";
                }
                if (missing.Count > 0)
                {
                    message += "\n작업 씬에서 찾지 못해 건너뜀: " + string.Join(", ", missing);
                }
                return true;
            }
            finally
            {
                if (openedHere)
                {
                    EditorSceneManager.CloseScene(opened, true);
                }
            }
        }

        // 내보낼 때 크기는 월드 크기(lossyScale)로 들어간다. 부모 크기로 나눠 로컬 크기로 되돌린다.
        private static Vector3 ToLocalScale(Transform transform, Vector3 worldScale)
        {
            Vector3 parent = transform.parent != null ? transform.parent.lossyScale : Vector3.one;
            Vector3 local = transform.localScale;
            return new Vector3(
                Mathf.Abs(parent.x) > 1e-6f ? worldScale.x / parent.x : local.x,
                Mathf.Abs(parent.y) > 1e-6f ? worldScale.y / parent.y : local.y,
                Mathf.Abs(parent.z) > 1e-6f ? worldScale.z / parent.z : local.z);
        }

        #endregion
    }
}
