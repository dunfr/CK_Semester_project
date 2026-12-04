using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace CK.SemesterProject.Rendering
{
    // 에디터 씬 뷰에도 안티앨리어싱(기본: SMAA)을 건다.
    // URP는 씬 뷰 카메라의 안티앨리어싱을 항상 끄므로, 패스를 추가하기 직전에 이 카메라의 값만 바꿔 준다.
    // 씬 뷰 상단 Effects(후처리) 토글이 켜져 있어야 보인다. 게임 카메라와 빌드에는 영향이 없다.
    public sealed class SceneViewAntiAliasingFeature : ScriptableRendererFeature
    {
        [SerializeField, Tooltip("씬 뷰에 쓸 안티앨리어싱입니다. TAA는 씬 뷰에서 동작하지 않아 SMAA나 FXAA를 씁니다.")]
        private AntialiasingMode _mode = AntialiasingMode.SubpixelMorphologicalAntiAliasing;

        [SerializeField, Tooltip("SMAA 품질입니다.")]
        private AntialiasingQuality _quality = AntialiasingQuality.High;

        public override void Create()
        {
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
#if UNITY_EDITOR
            if (!renderingData.cameraData.isSceneViewCamera
                || _mode == AntialiasingMode.TemporalAntiAliasing)
            {
                return;
            }

            renderingData.cameraData.antialiasing = _mode;
            renderingData.cameraData.antialiasingQuality = _quality;
#endif
        }
    }
}
