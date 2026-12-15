using UnityEngine;

namespace CK.SemesterProject.Rendering
{
    /// <summary>
    /// 움직이는 배경 부품(엘리베이터 문 등)에 붙인다. 웨더링은 월드 좌표로 그려져서 그대로면 문이 움직일 때
    /// 때 무늬가 제자리에 남고 문만 미끄러진다. 이 컴포넌트가 '제자리(닫힌) 위치'를 셰이더에 알려 주면
    /// 무늬·구석 먼지·벽 아래 때가 제자리에 있을 때 모습 그대로 문에 붙어 다닌다.
    /// 제자리 위치는 '배경 웨더링'의 [바닥·벽·천장에 적용] 버튼이 넣는다(문이 닫힌 상태에서).
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Renderer))]
    [AddComponentMenu("CK/Rendering/웨더링 고정 (움직이는 부품)")]
    public sealed class WeatheringAnchor : MonoBehaviour
    {
        [Tooltip("제자리(닫힌) 상태일 때 이 물체의 월드 위치.")]
        public Vector3 restPosition;

        private static readonly int AnchorId = Shader.PropertyToID("_WeatherAnchor");
        private static MaterialPropertyBlock s_Block;

        private void OnEnable() => Apply();
        private void OnValidate() => Apply();

        public void Apply()
        {
            var r = GetComponent<Renderer>();
            if (r == null) return;
            s_Block ??= new MaterialPropertyBlock();
            r.GetPropertyBlock(s_Block);
            s_Block.SetVector(AnchorId, new Vector4(restPosition.x, restPosition.y, restPosition.z, 1f));
            r.SetPropertyBlock(s_Block);
        }

        private void OnDisable()
        {
            var r = GetComponent<Renderer>();
            if (r == null) return;
            s_Block ??= new MaterialPropertyBlock();
            r.GetPropertyBlock(s_Block);
            s_Block.SetVector(AnchorId, Vector4.zero);
            r.SetPropertyBlock(s_Block);
        }
    }
}
