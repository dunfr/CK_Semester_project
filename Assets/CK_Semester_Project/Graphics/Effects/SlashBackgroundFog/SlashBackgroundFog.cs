using UnityEngine;
using UnityEngine.Rendering;

namespace CK.SemesterProject.Tutorial
{
    [ExecuteAlways]
    public sealed class SlashBackgroundFog : MonoBehaviour
    {
        [SerializeField] private Material _material;
        [SerializeField] private Mesh _quad;
        [SerializeField, Min(0.1f)] private float _behindImpact = 2.5f;
        private Camera _camera;

        public void Bind(Camera camera) => _camera = camera;
        private void OnEnable() => RenderPipelineManager.beginCameraRendering += Draw;
        private void OnDisable() => RenderPipelineManager.beginCameraRendering -= Draw;

        private void Draw(ScriptableRenderContext context, Camera camera)
        {
            if (camera != _camera || _material == null || _quad == null)
                return;

            Transform view = camera.transform;
            float depth = Vector3.Dot(transform.position - view.position, view.forward) + _behindImpact;
            depth = Mathf.Clamp(depth, camera.nearClipPlane + 0.01f, camera.farClipPlane - 0.01f);
            Vector3 bottomLeft = camera.ViewportToWorldPoint(new Vector3(0, 0, depth));
            Vector3 topRight = camera.ViewportToWorldPoint(new Vector3(1, 1, depth));
            Vector3 diagonal = topRight - bottomLeft;
            var size = new Vector3(Vector3.Dot(diagonal, view.right), Vector3.Dot(diagonal, view.up), 1);
            var matrix = Matrix4x4.TRS((bottomLeft + topRight) * 0.5f, view.rotation, size);
            var render = new RenderParams(_material)
            {
                camera = camera,
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = false
            };
            Graphics.RenderMesh(render, _quad, 0, matrix);
        }
    }
}