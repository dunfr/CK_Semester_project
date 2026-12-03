using UnityEngine;

namespace CK.SemesterProject.Audio
{
    /// <summary>레벨 오브젝트 효과음을 2D로 한 번 재생합니다. 효과음 음량 설정을 따릅니다.</summary>
    public static class GameSfx
    {
        private static AudioSource s_source;

        public static void Play(AudioClip clip, float volume = 1f)
        {
            if (clip == null || !Application.isPlaying)
            {
                return;
            }
            if (s_source == null)
            {
                var host = new GameObject("Game Sfx") { hideFlags = HideFlags.HideAndDontSave };
                Object.DontDestroyOnLoad(host);
                s_source = host.AddComponent<AudioSource>();
                s_source.playOnAwake = false;
                s_source.spatialBlend = 0f;
                GameAudioSettings.Register(s_source, AudioChannel.Sfx);
            }
            s_source.PlayOneShot(clip, volume);
        }
    }
}
