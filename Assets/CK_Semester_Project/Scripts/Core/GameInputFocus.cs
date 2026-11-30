using UnityEngine;

namespace CK.SemesterProject
{
    /// <summary>
    /// 게임이 키보드·마우스 입력을 읽어도 되는지 판단한다. 평소에는 창 포커스와 커서 잠금을 그대로 따르고,
    /// 에디터에서 MCP 자동 플레이테스트가 켜져 있으면 Unity 창이 포커스를 잃어도 입력을 받는다.
    /// </summary>
    public static class GameInputFocus
    {
        /// <summary>자동 플레이테스트 중인지. 에디터 도구(PlaytestInputTool)만 켜고 끈다.</summary>
        public static bool IsPlaytestActive { get; set; }

        /// <summary>게임 창이 포커스를 가진 것으로 볼지.</summary>
        public static bool HasFocus => Application.isFocused || IsPlaytestActive;

        /// <summary>탐색 조작(이동·시점·점프)이 쓰는 커서 잠금 상태로 볼지.</summary>
        public static bool IsCursorLocked => Cursor.lockState == CursorLockMode.Locked || IsPlaytestActive;
    }
}
