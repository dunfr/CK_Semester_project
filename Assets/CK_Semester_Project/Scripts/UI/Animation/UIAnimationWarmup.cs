using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace CK.SemesterProject.UIAnimation
{
    /// <summary>
    /// UI 등장 효과 코드를 게임 시작 로딩 중에 한 번 미리 돌려 둔다.
    /// 에디터(Mono)는 메서드를 처음 부를 때 컴파일하므로, HUD가 처음 열리는 프레임에 효과 코드 컴파일이 몰려 50 ms쯤 멈췄다.
    /// 빌드(IL2CPP)는 미리 컴파일되어 있어 이 비용이 없지만, 돌려 두어도 해는 없다.
    /// </summary>
    internal static class UIAnimationWarmup
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Warm()
        {
            PrepareAssembly(typeof(UIAnimationWarmup).Assembly);
            RunEffectsOnce();
        }

        // 씬의 UI 효과음을 미리 메모리에 올리고, 효과음 재생기도 소리 없이 한 번 울려 둔다.
        // (HUD가 처음 열릴 때 첫 효과음 준비로 6 ms쯤 멈췄다.)
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void InstallSoundWarmup()
        {
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += (scene, mode) => WarmSounds();
            WarmSounds();
        }

        private static void WarmSounds()
        {
            var clips = new HashSet<AudioClip>();
            foreach (UIAnimationPlayer player in Object.FindObjectsByType<UIAnimationPlayer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                UIAnimationPreset preset = player.Preset;
                if (preset == null)
                {
                    continue;
                }
                foreach (UIAnimationState state in System.Enum.GetValues(typeof(UIAnimationState)))
                {
                    AudioClip clip = preset.Get(state)?.Sound;
                    if (clip != null)
                    {
                        clips.Add(clip);
                    }
                }
            }
            AudioClip any = null;
            foreach (AudioClip clip in clips)
            {
                if (clip.loadState == AudioDataLoadState.Unloaded)
                {
                    clip.LoadAudioData();
                }
                any = clip;
            }
            UIAnimationSound.Warm(any);
        }

        // 이 어셈블리의 일반(제네릭 아닌) 메서드를 모두 미리 컴파일한다.
        internal static void PrepareAssembly(Assembly assembly)
        {
            System.Type[] types;
            try
            {
                types = assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException exception)
            {
                types = exception.Types;
            }
            foreach (System.Type type in types)
            {
                PrepareType(type);
            }
        }

        internal static void PrepareType(System.Type type)
        {
            if (type == null || type.ContainsGenericParameters)
            {
                return;
            }
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public
                | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            foreach (MethodBase method in type.GetMethods(flags))
            {
                Prepare(method);
            }
            foreach (MethodBase method in type.GetConstructors(flags))
            {
                Prepare(method);
            }
        }

        private static void Prepare(MethodBase method)
        {
            if (method.IsAbstract || method.ContainsGenericParameters || method.GetMethodBody() == null)
            {
                return;
            }
            try
            {
                RuntimeHelpers.PrepareMethod(method.MethodHandle);
            }
            catch (System.Exception)
            {
                // 미리 컴파일할 수 없는 메서드는 처음 부를 때 컴파일된다.
            }
        }

        // 메서드 안에서 쓰는 List<UIVertex> 같은 제네릭 코드까지 준비되도록 모든 효과를 켠 사각형 하나를 실제로 잘라 본다.
        private static void RunEffectsOnce()
        {
            var stream = new List<UIVertex>(6);
            UIVertex v = UIVertex.simpleVert;
            v.position = new Vector3(-50f, -20f); stream.Add(v);
            v.position = new Vector3(-50f, 20f); stream.Add(v);
            v.position = new Vector3(50f, 20f); stream.Add(v);
            stream.Add(stream[0]); stream.Add(stream[2]);
            v.position = new Vector3(50f, -20f); stream.Add(v);
            var values = new UIAnimationFxValues
            {
                Skew = 5f, Wipe = 0.5f, Slice = 0.5f, Split = 0.5f, Scan = 0.5f, Dissolve = 0.5f, Sheen = 0.5f, Flash = 0.5f, Seed = 1f
            };
            var shape = new UIAnimationFxShape
            {
                Bounds = new Rect(-50f, -20f, 100f, 40f), WipeAxis = Vector2.right, WipeSoftness = 0.1f, CellSize = 16f,
                SheenAxis = UIAnimationFxGeometry.Axis(25f), SheenWidth = 0.2f, SheenIntensity = 1f, Bands = 6
            };
            UIAnimationFxGeometry.Apply(stream, values, shape, true, new UIAnimationFxGeometry.Workspace());
        }
    }
}
