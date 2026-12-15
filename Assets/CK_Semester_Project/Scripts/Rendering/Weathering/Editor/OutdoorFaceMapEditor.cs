using UnityEditor;
using UnityEngine;

namespace CK.SemesterProject.Rendering.Editor
{
    /// <summary>
    /// '외벽 구운 빛 차단' 인스펙터. 기본 칸 아래에 [실내 지도 굽기] 버튼과 결과를 붙인다.
    /// </summary>
    [CustomEditor(typeof(OutdoorFaceMap))]
    public sealed class OutdoorFaceMapEditor : UnityEditor.Editor
    {
        private string _report;
        private bool _reportOk;

        public override void OnInspectorGUI()
        {
            var map = (OutdoorFaceMap)target;
            EditorGUILayout.HelpBox(
                "외벽이 안쪽 방의 구운 빛으로 얼룩지는 것을 막는다. 건물 밖을 향한 면만 구운 빛 대신 실외 환경광을 받고, 실내는 바뀌지 않는다.\n"
                + "건물 모양(벽·바닥·천장)을 바꿨으면 [실내 지도 굽기]를 다시 누른다. 조명·프로브는 다시 굽지 않아도 된다.",
                MessageType.Info);

            DrawDefaultInspector();

            EditorGUILayout.Space();
            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
            {
                if (GUILayout.Button("실내 지도 굽기", GUILayout.Height(28f)))
                {
                    _report = OutdoorFaceMapBaker.Bake(map, out _reportOk);
                    GUIUtility.ExitGUI();
                }
            }
            if (map.map == null)
            {
                EditorGUILayout.HelpBox("아직 지도가 없어서 꺼져 있다. '건물 부모'를 넣고 [실내 지도 굽기]를 누른다.", MessageType.Warning);
            }
            if (!string.IsNullOrEmpty(_report))
            {
                EditorGUILayout.HelpBox(_report, _reportOk ? MessageType.Info : MessageType.Error);
            }
        }
    }
}
