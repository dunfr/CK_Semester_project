using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace CK.SemesterProject.Rendering
{
    // 하늘빛(환경광)을 실외 메쉬에만 준다.
    // Unity의 환경광은 굽지 않으면 천장에 가려지지 않고 실내까지 똑같이 밝히므로,
    // 씬 전체 환경광은 꺼 두고(Lighting 창 > Environment) 이 컴포넌트가 실외 메쉬에만 같은 빛을 넣는다.
    // 실외 메쉬 = Mesh Renderer의 Rendering Layers에 "Outdoor Sky Light"(6번째 칸)가 켜진 것.
    // 메쉬를 실외로 만들거나 빼려면 그 칸만 켜고 끄면 된다(플레이를 시작하거나 이 컴포넌트를 껐다 켜면 반영).
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public sealed class OutdoorSkyLight : MonoBehaviour
    {
        public const uint OutdoorLayerBit = 1u << 5;

        [SerializeField, ColorUsage(false, true), Tooltip("위에서 내려오는 하늘빛 색입니다. 위를 향한 면(바닥, 지붕)에 가장 많이 들어갑니다.")]
        private Color _skyColor = new Color(.34f, .40f, .52f);

        [SerializeField, ColorUsage(false, true), Tooltip("옆에서 들어오는 빛 색입니다. 벽처럼 옆을 향한 면에 들어갑니다.")]
        private Color _horizonColor = new Color(.24f, .27f, .33f);

        [SerializeField, ColorUsage(false, true), Tooltip("땅에서 올라오는 빛 색입니다. 아래를 향한 면에 들어갑니다.")]
        private Color _groundColor = new Color(.13f, .13f, .15f);

        [SerializeField, Min(0f), Tooltip("세 색에 함께 곱하는 밝기입니다. 0이면 하늘빛이 없습니다.")]
        private float _intensity = 1f;

        private readonly List<Renderer> _applied = new List<Renderer>();
        private readonly SphericalHarmonicsL2[] _probe = new SphericalHarmonicsL2[1];
        private MaterialPropertyBlock _block;

        private void OnEnable()
        {
            Apply();
        }

        private void OnDisable()
        {
            Clear();
        }

        private void OnValidate()
        {
            if (isActiveAndEnabled)
            {
                Apply();
            }
        }

        // 실외 표시가 된 메쉬를 다시 찾아 하늘빛을 넣는다.
        [ContextMenu("실외 메쉬 다시 찾아 적용")]
        public void Apply()
        {
            Clear();
            _block ??= new MaterialPropertyBlock();
            _probe[0] = BuildProbe();
            foreach (MeshRenderer renderer in FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if ((renderer.renderingLayerMask & OutdoorLayerBit) == 0)
                {
                    continue;
                }
                renderer.GetPropertyBlock(_block);
                _block.CopySHCoefficientArraysFrom(_probe);
                renderer.SetPropertyBlock(_block);
                renderer.lightProbeUsage = LightProbeUsage.CustomProvided;
                _applied.Add(renderer);
            }
        }

        private void Clear()
        {
            foreach (Renderer renderer in _applied)
            {
                if (renderer == null)
                {
                    continue;
                }
                renderer.lightProbeUsage = LightProbeUsage.BlendProbes;
                renderer.SetPropertyBlock(null);
            }
            _applied.Clear();
        }

        // 위·옆·아래 세 색을 방향별 환경광(SH)으로 바꾼다. 위를 향한 면은 하늘색, 옆은 수평색, 아래는 땅색을 받는다.
        private SphericalHarmonicsL2 BuildProbe()
        {
            bool linear = QualitySettings.activeColorSpace == ColorSpace.Linear;
            Color sky = (linear ? _skyColor.linear : _skyColor) * _intensity;
            Color horizon = (linear ? _horizonColor.linear : _horizonColor) * _intensity;
            Color ground = (linear ? _groundColor.linear : _groundColor) * _intensity;
            var probe = new SphericalHarmonicsL2();
            probe.AddAmbientLight(horizon);
            probe.AddDirectionalLight(Vector3.up, sky - horizon, 1f);
            probe.AddDirectionalLight(Vector3.down, ground - horizon, 1f);
            return probe;
        }
    }
}
