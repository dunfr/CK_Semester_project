using Unity.Cinemachine;
using UnityEngine;

namespace CK.SemesterProject.Tutorial
{
    [ExecuteAlways, DisallowMultipleComponent]
    public sealed class FuchsiaUltImpactShake : CinemachineExtension
    {
        [SerializeField] private FuchsiaUltImpact _impact;

        protected override void PostPipelineStageCallback(CinemachineVirtualCameraBase vcam,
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
