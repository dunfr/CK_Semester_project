using System.Collections;
using CK.SemesterProject.Audio;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

namespace CK.SemesterProject.UI
{
    // 지정한 UI 아래에 화면을 꽉 채우는 영상을 만들어 재생한다. 화면 비율이 영상과 달라도 남는 부분은 검게 둔다.
    // 소리는 설정 화면의 BGM 또는 효과음 음량을 따르고, 게임 시간이 멈춰 있어도 재생된다.
    public sealed class FullScreenVideo
    {
        private const float TimeoutPadding = 5f;

        private readonly VideoClip _clip;
        private readonly Object _owner;
        private GameObject _root;
        private RenderTexture _texture;
        private VideoPlayer _player;

        public GameObject Root => _root;
        public CanvasGroup Group { get; private set; }

        // parent 아래 전체 화면으로 붙인다. 검은 바탕 대신 다른 색을 쓰려면 background를 넘긴다.
        public FullScreenVideo(VideoClip clip, Transform parent, AudioChannel channel, Object owner, Color? background = null)
        {
            _clip = clip;
            _owner = owner;
            _root = new GameObject($"Video_{clip.name}", typeof(RectTransform), typeof(CanvasGroup), typeof(Image),
                typeof(VideoPlayer), typeof(AudioSource));
            _root.layer = parent.gameObject.layer;
            var rect = (RectTransform)_root.transform;
            rect.SetParent(parent, false);
            Stretch(rect);
            rect.SetAsLastSibling();
            Group = _root.GetComponent<CanvasGroup>();
            Group.interactable = false;
            Group.blocksRaycasts = false;
            var backdrop = _root.GetComponent<Image>();
            backdrop.color = background ?? Color.black;
            backdrop.raycastTarget = false;

            _texture = new RenderTexture((int)clip.width, (int)clip.height, 0);
            var screen = new GameObject("Screen", typeof(RectTransform), typeof(RawImage), typeof(AspectRatioFitter));
            screen.layer = _root.layer;
            screen.transform.SetParent(_root.transform, false);
            Stretch((RectTransform)screen.transform);
            var image = screen.GetComponent<RawImage>();
            image.texture = _texture;
            image.raycastTarget = false;
            var fitter = screen.GetComponent<AspectRatioFitter>();
            fitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            fitter.aspectRatio = (float)clip.width / clip.height;
            // 첫 프레임이 준비되기 전에는 바탕색만 보이게 한다.
            image.enabled = false;

            var audioSource = _root.GetComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 0f;
            GameAudioSettings.Register(audioSource, channel).BaseVolume = 1f;

            _player = _root.GetComponent<VideoPlayer>();
            _player.playOnAwake = false;
            _player.isLooping = false;
            _player.waitForFirstFrame = true;
            _player.skipOnDrop = true;
            _player.clip = clip;
            _player.renderMode = VideoRenderMode.RenderTexture;
            _player.targetTexture = _texture;
            _player.audioOutputMode = VideoAudioOutputMode.AudioSource;
            _player.SetTargetAudioSource(0, audioSource);
            _player.frameReady += (_, _) => image.enabled = true;
            _player.sendFrameReadyEvents = true;
        }

        // 끝까지 재생한다. 마지막 프레임은 Dispose 전까지 화면에 남는다.
        public IEnumerator PlayToEnd()
        {
            bool isDone = false;
            _player.loopPointReached += _ => isDone = true;
            _player.errorReceived += (_, message) =>
            {
                Debug.LogError($"영상 '{_clip.name}' 재생 실패 - {message}", _owner);
                isDone = true;
            };
            _player.Prepare();
            float deadline = Time.unscaledTime + (float)_clip.length + TimeoutPadding;
            while (!_player.isPrepared && !isDone && Time.unscaledTime < deadline) yield return null;
            _player.Play();
            while (!isDone && Time.unscaledTime < deadline) yield return null;
            // 마지막 프레임만 남기고 더는 프레임 이벤트를 받지 않는다.
            _player.sendFrameReadyEvents = false;
        }

        public void Dispose()
        {
            if (_root != null) Object.Destroy(_root);
            _root = null;
            if (_texture != null)
            {
                _texture.Release();
                Object.Destroy(_texture);
                _texture = null;
            }
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            rect.pivot = new Vector2(.5f, .5f);
        }
    }
}
