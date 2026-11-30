using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.Timeline;

namespace CK.SemesterProject.Tutorial
{
    [ExecuteAlways, DisallowMultipleComponent]
    public sealed class SwordFlashClimax : MonoBehaviour, ITimeControl, IPropertyPreview
    {
        [SerializeField] private PlayableDirector _director;
        [SerializeField] private Camera _camera;
        [SerializeField] private SkinnedMeshRenderer[] _characterMeshes;
        [SerializeField] private Transform _bladeBase;
        [SerializeField] private Transform _bladeEnd;
        [SerializeField] private Material _flashMaterial;
        [SerializeField, Min(.01f)] private float _sequenceDuration = .3f;
        [SerializeField] private Vector2 _framingPoint = new(.70f, .51f);
        [SerializeField, Range(0f, 1f)] private float _bladeAlignment = .48f;

        private SwordFlashRenderPass _pass;
        private float _frame = -1f;

        private void OnEnable()
        {
            _pass = new SwordFlashRenderPass();
            if (_director)
                _director.stopped += DirectorStopped;
            RenderPipelineManager.beginCameraRendering += EnqueueFlash;
        }

        private void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= EnqueueFlash;
            if (_director)
                _director.stopped -= DirectorStopped;
            OnControlTimeStop();
        }

        public void OnControlTimeStart() => _frame = -1f;
        public void OnControlTimeStop() => _frame = -1f;
        private void DirectorStopped(PlayableDirector director) => OnControlTimeStop();

        public void SetTime(double time)
        {
            // The Timeline stores seconds. The look is authored in nine 30 fps reference frames.
            _frame = time >= 0 && time < _sequenceDuration
                ? Mathf.Min(8.999f, (float)(time * 9 / _sequenceDuration) + .0001f)
                : -1f;
        }

        // The Control clip owns only the transient sample time. There are no scene properties to restore.
        public void GatherProperties(PlayableDirector director, IPropertyCollector driver) { }

        private void EnqueueFlash(ScriptableRenderContext context, Camera camera)
        {
            if (camera != _camera || _frame < 0f || !_flashMaterial || !_director ||
                !_director.playableGraph.IsValid() ||
                !camera.TryGetComponent(out UniversalAdditionalCameraData data))
                return;

            Vector2 center = ProjectBlade(camera);
            if (SystemInfo.graphicsUVStartsAtTop)
                center.y = 1f - center.y;

            _pass.Setup(_flashMaterial, _characterMeshes, center, _frame);
            data.scriptableRenderer.EnqueuePass(_pass);
        }

        private Vector2 ProjectBlade(Camera camera)
        {
            if (!_bladeBase || !_bladeEnd)
                return _framingPoint;

            Vector3 start = camera.WorldToViewportPoint(_bladeBase.position);
            Vector3 end = camera.WorldToViewportPoint(_bladeEnd.position);
            if (start.z <= 0f || end.z <= 0f)
            {
                Vector3 visibleEnd = start.z > 0f ? start : end;
                return visibleEnd.z > 0f ? FrameContact(visibleEnd) : _framingPoint;
            }

            Vector2 blade = (Vector2)end - (Vector2)start;
            float t = Vector2.Dot(_framingPoint - (Vector2)start, blade)
                / Mathf.Max(blade.sqrMagnitude, .00001f);
            return FrameContact((Vector2)start + blade * Mathf.Clamp01(t));
        }

        private Vector2 FrameContact(Vector2 point)
        {
            point.x = Mathf.Clamp(point.x, .14f, .87f);
            point.y = Mathf.Clamp(point.y, .17f, .83f);
            return Vector2.Lerp(_framingPoint, point, _bladeAlignment);
        }
    }
}
