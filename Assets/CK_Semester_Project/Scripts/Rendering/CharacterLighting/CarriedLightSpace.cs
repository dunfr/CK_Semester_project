using UnityEngine;

namespace CK.SemesterProject.Rendering
{
    /// <summary>
    /// 엘리베이터처럼 움직이는 칸 안에서는 캐릭터도 출발 자리의 빛을 받게 한다.
    /// BakedLightCarrier(구운 빛 들고 가기)가 셰이더 전역값으로 넘기는 '지금 칸 상자'와 '움직인 거리'를 읽어서,
    /// 칸 상자 안의 위치를 출발 자리 위치로 되돌린다. 칸이 출발 자리에 있거나 상자 밖이면 위치를 그대로 돌려준다.
    /// 같은 칸 안이면 내려가는 동안에도 방 주광·간접광이 바뀌지 않는다(배경 셰이더와 같은 규칙).
    /// </summary>
    public static class CarriedLightSpace
    {
        private static readonly int CenterId = Shader.PropertyToID("_BgCarryCenter");
        private static readonly int ExtentId = Shader.PropertyToID("_BgCarryExtent");
        private static readonly int OffsetId = Shader.PropertyToID("_BgCarryOffset");

        public static Vector3 ToOrigin(Vector3 position)
        {
            Vector4 center = Shader.GetGlobalVector(CenterId);
            if (center.w < 0.5f)
            {
                return position;
            }
            Vector4 extent = Shader.GetGlobalVector(ExtentId);
            Vector3 d = position - new Vector3(center.x, center.y, center.z);
            if (Mathf.Abs(d.x) > extent.x || Mathf.Abs(d.y) > extent.y || Mathf.Abs(d.z) > extent.z)
            {
                return position;
            }
            Vector4 offset = Shader.GetGlobalVector(OffsetId);
            return position - new Vector3(offset.x, offset.y, offset.z);
        }
    }
}
