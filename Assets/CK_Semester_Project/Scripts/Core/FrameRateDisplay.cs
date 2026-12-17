using UnityEngine;
using UnityEngine.InputSystem;

namespace CK.SemesterProject
{
    /// <summary>
    /// F6으로 켜고 끄는 프레임 표시. 씬에 놓지 않아도 게임이 시작될 때 스스로 생기고, 에디터와 빌드(exe) 모두에서 동작한다.
    /// 에디터는 에디터 자체 비용이 섞이므로 정확한 프레임은 빌드에서 본다.
    /// 표시: 최근 1초 평균 FPS·프레임 시간, 그 1초 중 가장 느린 프레임, 해상도와 수직 동기화 상태.
    /// CPU·GPU 시간은 Player Settings의 Frame Timing Stats가 켜져 있을 때만 나온다.
    /// </summary>
    public sealed class FrameRateDisplay : MonoBehaviour
    {
        public const Key ToggleKey = Key.F6;

        private const int MaxSamples = 1024;
        private const float Window = 1f;
        private const float RefreshInterval = 0.5f;

        private static bool _visible;

        private Overlay _overlay;
        private readonly float[] _times = new float[MaxSamples];
        private readonly float[] _durations = new float[MaxSamples];
        private readonly FrameTiming[] _timing = new FrameTiming[1];
        private int _head;
        private int _count;
        private float _nextRefresh;
        private string _text = string.Empty;
        private GUIStyle _style;
        private GUIStyle _shadow;
        private int _styleHeight;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Create()
        {
            if (FindAnyObjectByType<FrameRateDisplay>() != null)
            {
                return;
            }
            var go = new GameObject(nameof(FrameRateDisplay));
            DontDestroyOnLoad(go);
            go.AddComponent<FrameRateDisplay>();
        }

        private void Awake()
        {
            _overlay = gameObject.AddComponent<Overlay>();
            _overlay.Owner = this;
            _overlay.enabled = _visible;
        }

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && GameInputFocus.HasFocus && keyboard[ToggleKey].wasPressedThisFrame)
            {
                _visible = !_visible;
                _overlay.enabled = _visible;
                _nextRefresh = 0f;
            }

            float now = Time.realtimeSinceStartup;
            _times[_head] = now;
            _durations[_head] = Time.unscaledDeltaTime;
            _head = (_head + 1) % MaxSamples;
            _count = Mathf.Min(_count + 1, MaxSamples);

            if (!_visible)
            {
                return;
            }
            FrameTimingManager.CaptureFrameTimings();
            if (now >= _nextRefresh)
            {
                _nextRefresh = now + RefreshInterval;
                Refresh(now);
            }
        }

        private void Refresh(float now)
        {
            float sum = 0f;
            float worst = 0f;
            int n = 0;
            for (int i = 0; i < _count; i++)
            {
                int index = (_head - 1 - i + MaxSamples) % MaxSamples;
                if (now - _times[index] > Window)
                {
                    break;
                }
                float duration = _durations[index];
                sum += duration;
                worst = Mathf.Max(worst, duration);
                n++;
            }
            if (n == 0 || sum <= 0f)
            {
                return;
            }
            float averageMs = sum / n * 1000f;
            string vsync = QualitySettings.vSyncCount > 0 ? "VSync on" : "VSync off";
            string text = $"FPS {n / sum:F0}  ({averageMs:F1} ms)\nworst {worst * 1000f:F1} ms\n{Screen.width}x{Screen.height}  {vsync}";
            if (FrameTimingManager.GetLatestTimings(1, _timing) > 0 && _timing[0].cpuMainThreadFrameTime > 0)
            {
                text += $"\nCPU {_timing[0].cpuMainThreadFrameTime:F1}  render {_timing[0].cpuRenderThreadFrameTime:F1}  GPU {_timing[0].gpuFrameTime:F1} ms";
            }
            _text = text;
        }

        // OnGUI가 있는 컴포넌트는 켜져 있기만 해도 매 프레임 비용이 든다. 그래서 따로 두고 표시할 때만 켠다.
        private sealed class Overlay : MonoBehaviour
        {
            public FrameRateDisplay Owner;

            private void OnGUI()
            {
                Owner.Draw();
            }
        }

        private void Draw()
        {
            if (_text.Length == 0 || Event.current.type != EventType.Repaint)
            {
                return;
            }
            if (_style == null || _styleHeight != Screen.height)
            {
                _styleHeight = Screen.height;
                int size = Mathf.Max(12, Screen.height / 45);
                _style = new GUIStyle(GUI.skin.label) { fontSize = size, fontStyle = FontStyle.Bold, alignment = TextAnchor.UpperCenter };
                _style.normal.textColor = Color.white;
                _shadow = new GUIStyle(_style);
                _shadow.normal.textColor = new Color(0f, 0f, 0f, 0.85f);
            }
            float width = Screen.width * 0.4f;
            var rect = new Rect((Screen.width - width) * 0.5f, Screen.height * 0.01f, width, Screen.height * 0.2f);
            int offset = Mathf.Max(1, _style.fontSize / 12);
            GUI.Label(new Rect(rect.x + offset, rect.y + offset, rect.width, rect.height), _text, _shadow);
            GUI.Label(rect, _text, _style);
        }
    }
}
