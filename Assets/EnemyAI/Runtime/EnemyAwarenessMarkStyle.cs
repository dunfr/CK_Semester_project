using TMPro;
using UnityEngine;

namespace Semester.Enemies
{
    /// <summary>
    /// 적 머리 위 ? / ! 표시의 모양과 움직임. 모든 적이 Resources의 이 에셋 하나를 같이 쓴다.
    /// (Assets/EnemyAI/Resources/EnemyAwarenessMarkStyle.asset — 값을 바꾸면 모든 적에 적용된다)
    /// </summary>
    [CreateAssetMenu(menuName = "Enemy AI/Awareness Mark Style", fileName = "EnemyAwarenessMarkStyle")]
    public sealed class EnemyAwarenessMarkStyle : ScriptableObject
    {
        public const string ResourcePath = "EnemyAwarenessMarkStyle";

        [Header("모양")]
        [Tooltip("비워 두면 TextMeshPro 기본 폰트를 쓴다.")]
        public TMP_FontAsset font;
        [Tooltip("외곽선이 켜진 글자 머티리얼(위 폰트용). 빌드에 외곽선 셰이더가 포함되도록 에셋으로 둔다. 비워 두면 외곽선 없이 그린다.")]
        public Material outlineMaterial;
        [Min(0.1f), Tooltip("글자 크기(월드 기준). 클수록 크다.")]
        public float size = 6f;
        [Min(0f), Tooltip("적의 머리 꼭대기에서 표시 아래쪽까지의 간격(m)")]
        public float gapAboveHead = 0.05f;
        public Color questionColor = new Color(1f, 0.82f, 0.24f);
        public Color alertColor = new Color(1f, 0.23f, 0.29f);
        public Color outlineColor = new Color(0.07f, 0.08f, 0.12f);
        [Range(0f, 0.4f)] public float outlineWidth = 0.1f;

        [Header("? (의심)")]
        [Min(0.02f), Tooltip("글자가 여러 개일 때 한 글자씩 찍히는 간격(초). 지금은 ? 한 글자라 쓰이지 않는다.")]
        public float questionStepSeconds = 0.16f;
        [Range(0f, 0.6f), Tooltip("?가 나타날 때 순간적으로 커지는 정도")]
        public float questionPunch = 0.22f;
        [Range(0f, 30f), Tooltip("?가 찍힌 뒤 갸웃하는 각도(도)")]
        public float questionTilt = 12f;
        [Min(0f), Tooltip("가만히 있을 때 위아래로 떠다니는 폭(m)")]
        public float idleBob = 0.03f;

        [Header("! (발견) — 확 튀어나온다")]
        [Range(0f, 1f), Tooltip("처음 나타날 때의 크기(1 = 최종 크기)")]
        public float alertStartScale = 0.2f;
        [Min(1f), Tooltip("튀어나오는 빠르기. 클수록 빨리 자리 잡는다.")]
        public float alertSpring = 9f;
        [Min(1f), Tooltip("튀어나오며 출렁이는 빠르기")]
        public float alertBounce = 22f;
        [Range(0f, 1f), Tooltip("튀어나올 때 세로로 늘어나는 정도")]
        public float alertStretch = 0.5f;
        [Min(0f), Tooltip("나타난 직후 좌우로 떨리는 폭(m)")]
        public float alertShake = 0.04f;
        [Min(0f), Tooltip("흰색으로 번쩍였다가 본래 색으로 돌아오는 시간(초)")]
        public float alertFlashSeconds = 0.1f;
        [Min(0f), Tooltip("뒤에서 퍼져 나가는 잔상이 사라지는 시간(초). 0이면 잔상 없음")]
        public float alertEchoSeconds = 0.35f;
        [Min(1f), Tooltip("잔상이 커지는 최종 배율")]
        public float alertEchoScale = 2.2f;

        [Header("사라질 때")]
        [Min(0f)] public float hideSeconds = 0.1f;

        private static EnemyAwarenessMarkStyle s_shared;

        public static EnemyAwarenessMarkStyle Shared
        {
            get
            {
                if (s_shared != null) return s_shared;
                s_shared = Resources.Load<EnemyAwarenessMarkStyle>(ResourcePath);
                if (s_shared == null)
                {
                    // 에셋이 없어도 기본값으로 동작한다.
                    s_shared = CreateInstance<EnemyAwarenessMarkStyle>();
                    s_shared.hideFlags = HideFlags.HideAndDontSave;
                }
                return s_shared;
            }
        }
    }
}
