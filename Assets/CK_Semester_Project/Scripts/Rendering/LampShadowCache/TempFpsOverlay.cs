using UnityEngine;

namespace CK.SemesterProject.Rendering
{
    /// <summary>
    /// 임시 프레임 표시. 화면 중앙 상단에 초록색으로 FPS와 프레임 시간을 그린다.
    /// 지울 때는 이 파일만 삭제하면 된다.
    /// </summary>
    public sealed class TempFpsOverlay : MonoBehaviour
    {
        private const bool AutoCreate = true;
        private const float UpdateInterval = 0.25f;

        private float _accum;
        private int _frames;
        private float _fps;
        private float _ms;
        private bool _visible = true;
        private GUIStyle _style;
        private GUIStyle _shadow;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (!AutoCreate) return;
            var go = new GameObject("TempFpsOverlay");
            DontDestroyOnLoad(go);
            go.AddComponent<TempFpsOverlay>();
        }

        private void Update()
        {
            _accum += Time.unscaledDeltaTime;
            _frames++;
            if (_accum >= UpdateInterval)
            {
                _fps = _frames / _accum;
                _ms = _accum / _frames * 1000f;
                _accum = 0f;
                _frames = 0;
            }
        }

        private void OnGUI()
        {
            if (!_visible) return;

            if (_style == null)
            {
                _style = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.UpperCenter,
                    fontStyle = FontStyle.Bold,
                };
                _style.normal.textColor = new Color(0.1f, 1f, 0.1f);
                _shadow = new GUIStyle(_style);
                _shadow.normal.textColor = Color.black;
            }

            int size = Mathf.Max(18, Screen.height / 28);
            _style.fontSize = size;
            _shadow.fontSize = size;

            string text = _fps.ToString("F0") + " FPS  (" + _ms.ToString("F1") + " ms)";
            var rect = new Rect(0f, 8f, Screen.width, size * 1.6f);

            // 검은 외곽선: 밝은 배경에서도 읽히도록
            for (int x = -2; x <= 2; x += 2)
            {
                for (int y = -2; y <= 2; y += 2)
                {
                    if (x == 0 && y == 0) continue;
                    GUI.Label(new Rect(rect.x + x, rect.y + y, rect.width, rect.height), text, _shadow);
                }
            }
            GUI.Label(rect, text, _style);
        }
    }
}
