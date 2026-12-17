using System;
using System.Collections.Generic;
using System.Reflection;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace CK.SemesterProject.Rendering
{
    /// <summary>
    /// 화면 밖을 비추는 조명 그림자 면을 건너뛰어서 프레임을 줄인다. 화면은 바뀌지 않는다.
    /// 포인트 조명은 그림자를 여섯 면(동서남북위아래)으로 그리는데, URP 는 조명이 조금이라도 화면에 걸리면 여섯 면을 다 그린다.
    /// 면이 비추는 공간이 화면(카메라 시야)과 아예 겹치지 않으면 그 그림자를 읽는 픽셀이 없으므로 그리지 않는다.
    /// URP 에는 면을 고르는 기능이 없어서 내부 목록을 리플렉션으로 고친다. URP 가 바뀌어 목록을 못 찾으면 아무것도 하지 않는다.
    /// 씬에 놓지 않아도 게임이 시작될 때 스스로 붙는다. 끄려면 Enabled 를 false 로 바꾼다.
    /// </summary>
    public static class LampShadowFaceCuller
    {
        public static bool Enabled = true;

        /// <summary>URP 가 그리려던 면 수(확인용).</summary>
        public static int LastFaces { get; private set; }

        /// <summary>실제로 그린 면 수(확인용).</summary>
        public static int LastDrawnFaces { get; private set; }

        private const float Slack = 0.1f; // 시야 경계에서 이 거리(m) 안이면 겹치는 것으로 친다.

        private static readonly ChoosePass Pass = new ChoosePass { renderPassEvent = RenderPassEvent.AfterRenderingShadows };
        private static readonly Plane[] ViewPlanes = new Plane[6]; // 왼쪽, 오른쪽, 아래, 위, 앞, 먼 쪽
        private static ShadowLists _lists;
        private static bool _broken;
        private static Camera _camera;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install()
        {
            _broken = false;
            _lists = null;
            RenderPipelineManager.beginCameraRendering -= Enqueue;
            RenderPipelineManager.beginCameraRendering += Enqueue;
        }

        private static void Enqueue(ScriptableRenderContext context, Camera camera)
        {
            // 게임 화면을 그리는 카메라에만 붙인다(에디터 씬 뷰, 텍스처에 그리는 카메라, 겹쳐 그리는 카메라 제외).
            if (!Enabled || _broken || !Application.isPlaying || camera.cameraType != CameraType.Game || camera.targetTexture != null
                || !camera.TryGetComponent(out UniversalAdditionalCameraData data) || data.renderType != CameraRenderType.Base)
            {
                return;
            }
            ScriptableRenderer renderer = data.scriptableRenderer;
            if (renderer == null)
            {
                return;
            }
            if (_lists == null || _lists.renderer != renderer)
            {
                _lists = ShadowLists.Find(renderer);
                if (_lists == null)
                {
                    _broken = true;
                    Debug.LogWarning("[LampShadowFaceCuller] URP 안의 그림자 목록을 찾지 못해 쉬는 중입니다. 화면은 정상이고 프레임만 덜 나옵니다.");
                    return;
                }
            }
            _camera = camera;
            renderer.EnqueuePass(Pass);
        }

        private static void ChooseFaces(UniversalLightData lightData)
        {
            List<short> sliceToLight = _lists.sliceToLight;
            int sliceCount = sliceToLight.Count;
            LastFaces = sliceCount;
            LastDrawnFaces = sliceCount;
            if (sliceCount == 0 || !_lists.TryGetUnusedLight(out short unused))
            {
                return;
            }
            GeometryUtility.CalculateFrustumPlanes(_camera.projectionMatrix * _camera.worldToCameraMatrix, ViewPlanes);

            NativeArray<VisibleLight> visibleLights = lightData.visibleLights;
            short[] lightToVisible = _lists.LightToVisible;
            int drawn = 0;
            int spare = 0;                          // 하나도 안 남으면 되살릴 면
            short spareLight = sliceToLight[0];
            bool spareSoft = false;
            bool drewSoft = false;
            for (int first = 0, end; first < sliceCount; first = end)
            {
                short lightIndex = sliceToLight[first];
                end = first + 1;
                while (end < sliceCount && sliceToLight[end] == lightIndex)
                {
                    end++;
                }
                VisibleLight visible = visibleLights[lightToVisible[lightIndex]];
                bool soft = visible.light != null && visible.light.shadows == LightShadows.Soft;
                if (soft && !spareSoft)
                {
                    spareSoft = true;
                    spare = first;
                    spareLight = lightIndex;
                }
                bool isPoint = visible.lightType == LightType.Point;
                Vector3 position = visible.localToWorldMatrix.GetColumn(3);
                for (int i = first; i < end; i++)
                {
                    if (!isPoint || IsInView(position, visible.range, _lists.sliceToFace[i]))
                    {
                        drawn++;
                        drewSoft |= soft;
                    }
                    else
                    {
                        sliceToLight[i] = unused;
                    }
                }
            }
            // 한 면도 안 그리면 URP 가 그림자 키워드를 꺼서 다른 셰이더로 바뀐다. 하나는 남겨 둔다.
            if (sliceToLight[spare] == unused && (drawn == 0 || (spareSoft && !drewSoft)))
            {
                sliceToLight[spare] = spareLight;
                drawn++;
            }
            LastDrawnFaces = drawn;
        }

        // 면은 조명에서 한 축으로 퍼지는 사각뿔이고 조명 범위에서 끝난다. 시야의 한 면 바깥에 통째로 있으면 화면에 없다.
        private static bool IsInView(Vector3 position, float range, int face)
        {
            int axis = face >> 1;                   // URP 의 CubeMapFaceID: 0 +X, 1 -X, 2 +Y, 3 -Y, 4 +Z, 5 -Z
            float sign = (face & 1) == 0 ? 1f : -1f;
            for (int i = 0; i < 5; i++)
            {
                Vector3 normal = ViewPlanes[i].normal;
                float x = Mathf.Abs(normal.x);
                float y = Mathf.Abs(normal.y);
                float z = Mathf.Abs(normal.z);
                float sides = axis == 0 ? y + z : axis == 1 ? x + z : x + y;
                float reach = Mathf.Min(normal[axis] * sign + sides, 1f); // 사각뿔이 이 방향으로 뻗는 정도. 범위(공)를 넘지 않는다.
                if (Vector3.Dot(normal, position) + ViewPlanes[i].distance + Mathf.Max(reach, 0f) * range < -Slack)
                {
                    return false;
                }
            }
            return true;
        }

        private sealed class ChoosePass : ScriptableRenderPass
        {
            // URP 가 이번 프레임의 그림자 패스를 적어 넣은 뒤, 실제로 그리기 전에 불린다.
            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                // 그림자를 드리우는 조명이 하나도 안 보이면 URP 는 목록을 비우지 않고 지나간다. 남아 있는 것은 예전 프레임의 목록이다.
                if (!frameData.Get<UniversalShadowData>().supportsAdditionalLightShadows)
                {
                    LastFaces = 0;
                    LastDrawnFaces = 0;
                    return;
                }
                try
                {
                    ChooseFaces(frameData.Get<UniversalLightData>());
                }
                catch (Exception exception)
                {
                    // 여기서 예외가 밖으로 나가면 그 프레임 화면이 통째로 안 그려진다. 기록만 남기고 쉰다.
                    _broken = true;
                    Debug.LogException(exception);
                }
            }
        }

        /// <summary>URP 의 AdditionalLightsShadowCasterPass 안에 있는 "몇 번째 면이 어느 조명의 어느 쪽인가" 목록.</summary>
        private sealed class ShadowLists
        {
            public ScriptableRenderer renderer;
            public List<short> sliceToLight;
            public List<byte> sliceToFace;
            private object _pass;
            private FieldInfo _lightToVisible;
            private FieldInfo _lightToParams;

            public short[] LightToVisible => (short[])_lightToVisible.GetValue(_pass);

            public static ShadowLists Find(ScriptableRenderer renderer)
            {
                const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;
                object pass = renderer is UniversalRenderer
                    ? typeof(UniversalRenderer).GetField("m_AdditionalLightsShadowCasterPass", Flags)?.GetValue(renderer) : null;
                if (pass == null)
                {
                    return null;
                }
                Type type = pass.GetType();
                var lists = new ShadowLists
                {
                    renderer = renderer,
                    _pass = pass,
                    sliceToLight = type.GetField("m_ShadowSliceToAdditionalLightIndex", Flags)?.GetValue(pass) as List<short>,
                    sliceToFace = type.GetField("m_GlobalShadowSliceIndexToPerLightShadowSliceIndex", Flags)?.GetValue(pass) as List<byte>,
                    _lightToVisible = type.GetField("m_AdditionalLightIndexToVisibleLightIndex", Flags),
                    _lightToParams = type.GetField("m_AdditionalLightIndexToShadowParams", Flags),
                };
                return lists.sliceToLight != null && lists.sliceToFace != null
                    && lists._lightToVisible?.FieldType == typeof(short[]) && lists._lightToParams?.FieldType == typeof(Vector4[]) ? lists : null;
            }

            // 그림자 세기가 0인 조명의 면은 URP 가 그리지 않는다. 쓰지 않는 조명 번호를 찾아 면을 그쪽으로 돌려 놓는다.
            public bool TryGetUnusedLight(out short index)
            {
                var parameters = (Vector4[])_lightToParams.GetValue(_pass);
                for (int i = parameters.Length - 1; i >= 0; i--)
                {
                    if (parameters[i].x == 0f)
                    {
                        index = (short)i;
                        return true;
                    }
                }
                index = 0;
                return false;
            }
        }
    }
}
