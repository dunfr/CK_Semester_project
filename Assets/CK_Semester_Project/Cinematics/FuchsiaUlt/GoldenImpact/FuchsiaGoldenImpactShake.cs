using Unity.Cinemachine;
using UnityEngine;

namespace CK.SemesterProject.Tutorial
{
    [ExecuteAlways, DisallowMultipleComponent]
    public sealed class FuchsiaGoldenImpactShake : CinemachineExtension
    {
        [SerializeField] private FuchsiaGoldenImpact _impact;

        protected override void PostPipelineStageCallback(CinemachineVirtualCameraBase camera,
            CinemachineCore.Stage stage, ref CameraState state, float deltaTime)
        {
            if (stage != CinemachineCore.Stage.Noise || !_impact)
                return;

            _impact.GetShake(out Vector3 offset, out Quaternion rotation);
            state.PositionCorrection += state.RawOrientation * offset;
            state.OrientationCorrection *= rotation;
        }
    }
}
