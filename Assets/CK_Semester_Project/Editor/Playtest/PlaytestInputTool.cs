using System;
using System.Collections.Generic;
using System.Linq;
using CK.SemesterProject;
using MCPForUnity.Editor.Helpers;
using MCPForUnity.Editor.Tools;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace CK.SemesterProject.EditorTools
{
    /// <summary>
    /// MCP(에이전트)가 Play 모드 게임을 직접 조작하는 도구. Unity 창이 포커스를 잃어도 입력이 게임에 들어가도록
    /// 플레이테스트 모드를 켜고, Input System에 키보드·마우스 상태를 넣는다.
    /// MCP 화면 캡처(manage_camera screenshot)가 Play 모드를 일시정지시키므로, 플레이테스트 중에는 바로 다시 재생한다.
    /// </summary>
    [McpForUnityTool("playtest_input", Description =
        "Drive the game in Play mode: action=begin (enable playtest input, auto-unpause after screenshots), " +
        "hold (keys held for seconds), tap (keys pressed briefly), click (mouse button at x,y screen pixels, origin bottom-left), " +
        "timescale (seconds = Time.timeScale, e.g. 0.2 to slow-motion a cutscene), status, end. Keys are Input System Key names, comma separated (W, A, S, D, Space, Enter, Escape, Digit1, Q, LeftShift).")]
    public static class PlaytestInputTool
    {
        public class Parameters
        {
            [ToolParameter("begin | hold | tap | click | timescale | status | end")]
            public string action { get; set; }

            [ToolParameter("Comma separated Input System key names for hold/tap, e.g. 'W' or 'W,LeftShift'", Required = false)]
            public string keys { get; set; }

            [ToolParameter("Seconds to hold keys (hold, default 0.5) or the mouse button (click, default 0.1); Time.timeScale for timescale", Required = false)]
            public float? seconds { get; set; }

            [ToolParameter("Mouse x in screen pixels (click)", Required = false)]
            public float? x { get; set; }

            [ToolParameter("Mouse y in screen pixels from the bottom (click)", Required = false)]
            public float? y { get; set; }

            [ToolParameter("left | right (click, default left)", Required = false)]
            public string button { get; set; }
        }

        private const float DefaultHoldSeconds = 0.5f;
        private const float TapSeconds = 0.1f;

        // 키별 떼는 시각(realtimeSinceStartup).
        private static readonly Dictionary<Key, float> _heldKeys = new Dictionary<Key, float>();
        private static float _mouseReleaseTime = -1f;
        private static MouseState _mouseState;
        private static InputSettings.EditorInputBehaviorInPlayMode _savedEditorBehavior;
        private static InputSettings.BackgroundBehavior _savedBackgroundBehavior;

        public static object HandleCommand(JObject @params)
        {
            string action = @params["action"]?.ToString()?.ToLowerInvariant();
            if (action != "status" && action != "end" && !EditorApplication.isPlaying)
            {
                return new ErrorResponse("Play 모드가 아닙니다. manage_editor play로 먼저 시작하세요.");
            }
            try
            {
                switch (action)
                {
                    case "begin":
                        Begin();
                        return new SuccessResponse("플레이테스트 입력을 켰습니다.", GetStatus());
                    case "hold":
                    case "tap":
                        Begin();
                        float holdSeconds = action == "tap" ? TapSeconds : @params["seconds"]?.Value<float?>() ?? DefaultHoldSeconds;
                        List<Key> keys = ParseKeys(@params["keys"]?.ToString());
                        foreach (Key key in keys)
                        {
                            _heldKeys[key] = Time.realtimeSinceStartup + Mathf.Max(TapSeconds, holdSeconds);
                        }
                        QueueKeyboard();
                        return new SuccessResponse($"{string.Join(",", keys)} 키를 {holdSeconds:0.##}초 누릅니다.", GetStatus());
                    case "click":
                        Begin();
                        return Click(@params);
                    case "timescale":
                        Begin();
                        Time.timeScale = Mathf.Clamp(@params["seconds"]?.Value<float?>() ?? 1f, 0f, 10f);
                        return new SuccessResponse($"Time.timeScale = {Time.timeScale:0.##}", GetStatus());
                    case "status":
                        return new SuccessResponse("플레이테스트 상태", GetStatus());
                    case "end":
                        End();
                        return new SuccessResponse("플레이테스트 입력을 껐습니다.", GetStatus());
                    default:
                        return new ErrorResponse($"알 수 없는 action '{action}'. begin, hold, tap, click, timescale, status, end 중 하나입니다.");
                }
            }
            catch (ArgumentException e)
            {
                return new ErrorResponse(e.Message);
            }
        }

        private static void Begin()
        {
            if (!GameInputFocus.IsPlaytestActive)
            {
                GameInputFocus.IsPlaytestActive = true;
                // 에디터 창 포커스와 관계없이 장치 입력이 게임으로 가도록 한다. 끝날 때 원래 값으로 돌린다.
                _savedEditorBehavior = InputSystem.settings.editorInputBehaviorInPlayMode;
                _savedBackgroundBehavior = InputSystem.settings.backgroundBehavior;
                InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                EditorApplication.update += ReleaseExpiredInput;
                EditorApplication.pauseStateChanged += ResumeAfterCapturePause;
                EditorApplication.playModeStateChanged += EndOnPlayModeExit;
            }
            EditorApplication.isPaused = false;
        }

        private static void End()
        {
            if (!GameInputFocus.IsPlaytestActive)
            {
                return;
            }
            _heldKeys.Clear();
            _mouseReleaseTime = -1f;
            if (EditorApplication.isPlaying)
            {
                Time.timeScale = 1f;
                QueueKeyboard();
                _mouseState = new MouseState { position = _mouseState.position };
                QueueMouse();
            }
            InputSystem.settings.editorInputBehaviorInPlayMode = _savedEditorBehavior;
            InputSystem.settings.backgroundBehavior = _savedBackgroundBehavior;
            EditorApplication.update -= ReleaseExpiredInput;
            EditorApplication.pauseStateChanged -= ResumeAfterCapturePause;
            EditorApplication.playModeStateChanged -= EndOnPlayModeExit;
            GameInputFocus.IsPlaytestActive = false;
        }

        private static object Click(JObject @params)
        {
            Mouse mouse = Mouse.current;
            if (mouse == null)
            {
                return new ErrorResponse("마우스 장치가 없습니다.");
            }
            float x = @params["x"]?.Value<float?>() ?? Screen.width * 0.5f;
            float y = @params["y"]?.Value<float?>() ?? Screen.height * 0.5f;
            string buttonName = @params["button"]?.ToString()?.ToLowerInvariant() ?? "left";
            MouseButton button = buttonName == "right" ? MouseButton.Right : MouseButton.Left;
            float seconds = @params["seconds"]?.Value<float?>() ?? TapSeconds;
            _mouseState = new MouseState { position = new Vector2(x, y) }.WithButton(button);
            _mouseReleaseTime = Time.realtimeSinceStartup + Mathf.Max(TapSeconds, seconds);
            QueueMouse();
            return new SuccessResponse($"({x:0}, {y:0})에서 {buttonName} 클릭", GetStatus());
        }

        private static List<Key> ParseKeys(string keys)
        {
            if (string.IsNullOrWhiteSpace(keys))
            {
                throw new ArgumentException("keys가 비어 있습니다. 예: 'W' 또는 'W,LeftShift'");
            }
            var parsed = new List<Key>();
            foreach (string name in keys.Split(',').Select(k => k.Trim()).Where(k => k.Length > 0))
            {
                if (!Enum.TryParse(name, true, out Key key) || key == Key.None)
                {
                    throw new ArgumentException($"'{name}'은 Input System Key 이름이 아닙니다. 예: W, Space, Enter, Digit1, LeftShift");
                }
                parsed.Add(key);
            }
            return parsed;
        }

        private static void ReleaseExpiredInput()
        {
            float now = Time.realtimeSinceStartup;
            List<Key> expired = _heldKeys.Where(pair => pair.Value <= now).Select(pair => pair.Key).ToList();
            foreach (Key key in expired)
            {
                _heldKeys.Remove(key);
            }
            if (expired.Count > 0)
            {
                QueueKeyboard();
            }
            if (_mouseReleaseTime > 0f && _mouseReleaseTime <= now)
            {
                _mouseReleaseTime = -1f;
                _mouseState = new MouseState { position = _mouseState.position };
                QueueMouse();
            }
        }

        private static void QueueKeyboard()
        {
            if (Keyboard.current != null)
            {
                InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState(_heldKeys.Keys.ToArray()));
            }
        }

        private static void QueueMouse()
        {
            if (Mouse.current != null)
            {
                InputSystem.QueueStateEvent(Mouse.current, _mouseState);
            }
        }

        // MCP 화면 캡처는 EditorApplication.Step()으로 한 프레임을 진행시키며 Play 모드를 일시정지 상태로 남긴다.
        // 캡처가 끝난 다음 에디터 루프에서 다시 재생한다.
        private static void ResumeAfterCapturePause(PauseState state)
        {
            if (state == PauseState.Paused && GameInputFocus.IsPlaytestActive)
            {
                EditorApplication.delayCall += () =>
                {
                    if (GameInputFocus.IsPlaytestActive && EditorApplication.isPlaying)
                    {
                        EditorApplication.isPaused = false;
                    }
                };
            }
        }

        private static void EndOnPlayModeExit(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.ExitingPlayMode)
            {
                End();
            }
        }

        private static object GetStatus()
        {
            return new
            {
                isPlaying = EditorApplication.isPlaying,
                isPaused = EditorApplication.isPaused,
                playtestActive = GameInputFocus.IsPlaytestActive,
                heldKeys = _heldKeys.Keys.Select(k => k.ToString()).ToArray(),
                mousePressed = _mouseReleaseTime > 0f,
                gameTime = EditorApplication.isPlaying ? Time.time : 0f,
                timeScale = Time.timeScale,
                frame = Time.frameCount,
                screen = new { width = Screen.width, height = Screen.height }
            };
        }
    }
}
