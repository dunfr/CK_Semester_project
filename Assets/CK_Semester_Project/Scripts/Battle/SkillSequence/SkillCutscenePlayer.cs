using System;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.Playables;

namespace CK.SemesterProject.SkillSequence
{
    /// <summary>
    /// 스킬 컷신 재생기. SkillCutscenePlayer.Play(컷신, 시전자, 대상)로 컷신 프리팹을 만들고 타임라인을 재생한다.
    /// - 트랙 이름이 Caster / Target(SkillCutsceneAsset에서 변경 가능)인 트랙은 시전자·대상에 자동 연결한다.
    /// - Cinemachine·Camera 트랙이 비어 있으면 메인 카메라(CinemachineBrain·Camera)에 자동 연결한다.
    /// - 컷신 에셋이 켜 두면 재생하는 동안 시전자 모델을 제작 씬의 자리·크기로 맞추고 되돌린다.
    /// - 끝나면 Finished 이벤트를 알리고(설정 시) 프리팹을 지운다.
    /// </summary>
    public sealed class SkillCutscenePlayer : MonoBehaviour
    {
        private PlayableDirector _director;
        private bool _destroyOnFinish;
        private bool _hasFinished;
        private Transform _casterModel;
        private Vector3 _casterModelHomePosition;
        private Quaternion _casterModelHomeRotation;
        private Vector3 _casterModelHomeScale;

        public event Action Finished;

        public PlayableDirector Director => _director;
        public bool IsPlaying => _director != null && !_hasFinished;

        /// <summary>컷신을 재생한다. 컷신·프리팹·타임라인이 없으면 null을 돌려준다.</summary>
        public static SkillCutscenePlayer Play(SkillCutsceneAsset cutscene, Transform caster, Transform target)
        {
            if (cutscene == null || cutscene.Prefab == null)
            {
                return null;
            }
            bool align = cutscene.AlignToCaster && caster != null;
            Transform model = align && cutscene.MatchCasterModel ? FindCasterModel(caster) : null;
            Vector3 origin = align ? caster.position : Vector3.zero;
            if (model != null)
            {
                // 제작 씬의 바닥은 모델 발밑이므로, 컷신 루트의 높이를 플레이어 루트가 아니라 모델 높이에 맞춘다.
                origin.y = model.position.y;
            }
            GameObject instance = align
                ? Instantiate(cutscene.Prefab, origin, Quaternion.Euler(0f, caster.eulerAngles.y, 0f))
                : Instantiate(cutscene.Prefab);
            PlayableDirector director = instance.GetComponentInChildren<PlayableDirector>(true);
            if (director == null || director.playableAsset == null)
            {
                Debug.LogWarning("SkillCutscenePlayer: 컷신 프리팹에 PlayableDirector(타임라인)가 없습니다. " + cutscene.name, cutscene);
                Destroy(instance);
                return null;
            }

            BindTracks(director, cutscene, caster, target);
            foreach (SkillCutsceneCasterCamera casterCamera in instance.GetComponentsInChildren<SkillCutsceneCasterCamera>(true))
            {
                casterCamera.Bind(caster);
            }
            foreach (SkillCutsceneCasterSocket casterSocket in instance.GetComponentsInChildren<SkillCutsceneCasterSocket>(true))
            {
                casterSocket.Bind(caster);
            }
            var player = instance.AddComponent<SkillCutscenePlayer>();
            player._director = director;
            player._destroyOnFinish = cutscene.DestroyOnFinish;
            if (model != null)
            {
                player.PlaceCasterModel(model, instance.transform, cutscene);
            }
            director.extrapolationMode = DirectorWrapMode.None;
            director.stopped += player.OnDirectorStopped;
            director.time = 0d;
            director.Play();
            return player;
        }

        /// <summary>재생 중인 컷신을 바로 끝낸다(스킵 등).</summary>
        public void Stop()
        {
            if (_director != null)
            {
                _director.Stop();
            }
        }

        private void OnDestroy()
        {
            if (_director != null)
            {
                _director.stopped -= OnDirectorStopped;
            }
            Finish();
        }

        private void OnDirectorStopped(PlayableDirector director)
        {
            Finish();
            if (_destroyOnFinish && this != null)
            {
                Destroy(gameObject);
            }
        }

        private void Finish()
        {
            if (_hasFinished)
            {
                return;
            }
            _hasFinished = true;
            RestoreCasterModel();
            Finished?.Invoke();
        }

        // 타임라인의 Caster 트랙이 연결되는 것과 같은 Animator.
        private static Transform FindCasterModel(Transform caster)
        {
            Animator animator = caster.GetComponentInChildren<Animator>(true);
            return animator != null && animator.transform != caster ? animator.transform : null;
        }

        // 전투용 모델은 자리·크기가 제작 씬과 다를 수 있다(카메라가 얼굴을 빗나간다). 컷신 동안만 제작 씬 값으로 맞춘다.
        private void PlaceCasterModel(Transform model, Transform stage, SkillCutsceneAsset cutscene)
        {
            _casterModel = model;
            _casterModelHomePosition = model.localPosition;
            _casterModelHomeRotation = model.localRotation;
            _casterModelHomeScale = model.localScale;
            model.SetPositionAndRotation(stage.TransformPoint(cutscene.CasterModelPosition), stage.rotation * cutscene.CasterModelRotation);
            Vector3 parentScale = model.parent.lossyScale;
            Vector3 scale = cutscene.CasterModelScale;
            model.localScale = new Vector3(scale.x / parentScale.x, scale.y / parentScale.y, scale.z / parentScale.z);
        }

        private void RestoreCasterModel()
        {
            if (_casterModel == null)
            {
                return;
            }
            _casterModel.SetLocalPositionAndRotation(_casterModelHomePosition, _casterModelHomeRotation);
            _casterModel.localScale = _casterModelHomeScale;
            _casterModel = null;
        }

        private static void BindTracks(PlayableDirector director, SkillCutsceneAsset cutscene, Transform caster, Transform target)
        {
            CinemachineBrain brain = Camera.main != null ? Camera.main.GetComponent<CinemachineBrain>() : null;
            foreach (PlayableBinding binding in director.playableAsset.outputs)
            {
                if (binding.sourceObject == null)
                {
                    continue;
                }
                if (!string.IsNullOrEmpty(cutscene.CasterTrackName) && binding.streamName == cutscene.CasterTrackName)
                {
                    director.SetGenericBinding(binding.sourceObject, Resolve(binding.outputTargetType, caster));
                }
                else if (!string.IsNullOrEmpty(cutscene.TargetTrackName) && binding.streamName == cutscene.TargetTrackName)
                {
                    director.SetGenericBinding(binding.sourceObject, Resolve(binding.outputTargetType, target));
                }
                else if (binding.outputTargetType == typeof(CinemachineBrain) && brain != null
                    && director.GetGenericBinding(binding.sourceObject) == null)
                {
                    director.SetGenericBinding(binding.sourceObject, brain);
                }
                else if (binding.outputTargetType == typeof(Camera) && brain != null
                    && director.GetGenericBinding(binding.sourceObject) == null)
                {
                    // 화면 효과 트랙(흑백 임팩트 플래시 등)은 게임 메인 카메라에 건다.
                    director.SetGenericBinding(binding.sourceObject, brain.GetComponent<Camera>());
                }
            }
        }

        // 트랙이 원하는 종류(Animator, GameObject 등)에 맞춰 연결할 대상을 찾는다.
        private static UnityEngine.Object Resolve(Type outputType, Transform owner)
        {
            if (owner == null)
            {
                return null;
            }
            if (outputType == null || outputType == typeof(GameObject))
            {
                return owner.gameObject;
            }
            if (typeof(Component).IsAssignableFrom(outputType))
            {
                return owner.GetComponentInChildren(outputType, true);
            }
            return owner.gameObject;
        }
    }
}
