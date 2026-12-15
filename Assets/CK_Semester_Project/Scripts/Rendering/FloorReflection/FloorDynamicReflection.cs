using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace CK.SemesterProject.Rendering
{
    /// <summary>
    /// 바닥에 움직이는 물체(캐릭터·몬스터·무기)만 약하게 비치게 한다.
    ///   1. 플레이어가 선 바닥 높이를 거울로 삼아, 뒤집힌 카메라로 움직이는 물체만 작은 텍스처에 그린다(그림자·배경 없음).
    ///   2. 바닥 셰이더(Semester/Background/Lit Weathered)가 그 텍스처를 읽어 프레넬(비스듬히 볼수록 강함)과
    ///      때 묻은 뒤의 매끈함만큼만 더한다. 거친 곳일수록 흐리고 약하다.
    /// 배경은 비치지 않으므로 불 꺼진 방이 반사 때문에 밝아지지 않는다.
    /// 거울 높이와 다른 바닥(다른 방, 책상 윗면)에서는 반사가 서서히 사라진다.
    /// 재질마다 세기는 재질 인스펙터 '웨더링' 칸의 '동적객체 반사'로 조절한다.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [AddComponentMenu("CK/Rendering/바닥 동적객체 반사")]
    public sealed class FloorDynamicReflection : MonoBehaviour
    {
        [Tooltip("반사를 계산할 카메라. 비우면 Main Camera.")]
        public Camera sourceCamera;
        [Tooltip("움직이는 물체만 그리는 URP 렌더러 번호(PC_RPAsset 의 Renderer List 에서 FloorReflection_Renderer 의 순서).")]
        public int rendererIndex = 2;

        [Tooltip("켜면 배경(캡슐, 책상, 벽, 조명 기구 등 정적인 물체)도 바닥에 비친다. 끄면 캐릭터·몬스터·무기만 비친다. 켜면 배경을 한 번 더 그리므로 더 비싸다.")]
        public bool includeStatic = false;
        [Tooltip("배경까지 그리는 URP 렌더러 번호(PC_RPAsset 의 Renderer List 에서 FloorReflectionFull_Renderer 의 순서).")]
        public int fullRendererIndex = 3;

        [Header("모습")]
        [Tooltip("전체 세기. 1이면 물리 값 그대로(정면 약 4%, 비스듬히 10~20%).")]
        [Range(0f, 3f)] public float strength = 0.2f;
        [Tooltip("카메라의 X가 이 값보다 크면(전투맵) 반사를 아예 끈다. 그리지도 않는다.")]
        public float offBeyondX = -120f;
        [Tooltip("위에서 똑바로 내려다볼 때 남는 반사 비율(아주 비스듬히 볼 때를 1로 봤을 때). 물리 값은 0.04. 올리면 각도와 상관없이 비슷하게 비친다.")]
        [Range(0.02f, 1f)] public float keepWhenLookingDown = 0.06f;
        [Tooltip("각도에 따라 반사가 달라지는 정도. 클수록 비스듬한 곳에만 비친다. 물리 값은 5.")]
        [Range(1f, 6f)] public float fresnelSharpness = 4f;
        [Tooltip("바닥에서 이만큼(m) 떨어진 부분은 반사가 절반으로 준다. 거친 바닥은 거울이 아니라서 발 근처만 또렷하고 상체·얼굴은 거의 안 비친다. 작을수록 발 근처에만 비친다. 0이면 거울처럼 전신이 비친다.")]
        [Range(0f, 3f)] public float contactFade = 0.35f;
        [Tooltip("바닥에서 멀어질수록 더 흐려지는 정도.")]
        [Range(0f, 6f)] public float distanceBlur = 2.5f;
        [Tooltip("거친 바닥일수록 흐려지는 정도. 클수록 더 흐리다.")]
        [Range(0f, 6f)] public float roughBlur = 4f;
        [Tooltip("화면 대비 반사 텍스처 크기.")]
        [Range(0.25f, 1f)] public float resolutionScale = 1f;

        [Header("벽·천장 등 다른 면")]
        [Tooltip("바닥 거울이 닿지 않는 면(벽, 천장, 기둥, 문, 높이가 다른 바닥)에 비치는 세기. 기본은 0(꺼짐): 카메라가 벽·천장을 비스듬히 볼 일이 없어 뺐다. 0이면 추가 렌더도 하지 않는다.")]
        [Range(0f, 3f)] public float surfaceStrength = 0f;
        [Tooltip("면에서 이 거리(m) 안에 있는 물체만 비친다.")]
        [Range(0.5f, 8f)] public float surfaceReach = 3.5f;
        [Tooltip("물체 두께로 보는 값(m). 작으면 반사가 끊기고, 크면 번진다.")]
        [Range(0.05f, 1f)] public float surfaceThickness = 0.3f;

        [Header("웨더링 따라가기")]
        [Tooltip("웨더링 무늬(때·긁힘)의 요철 세기. 클수록 무늬 경계에서 반사가 더 꺾이고 프레넬이 픽셀마다 달라진다. 0이면 평평한 거울.")]
        [Range(0f, 40f)] public float weatherBump = 12f;
        [Tooltip("요철에 따라 반사가 밀리는 거리(m).")]
        [Range(0f, 0.5f)] public float weatherDistort = 0.12f;
        [Tooltip("때 묻고 거친 곳에서 반사가 줄어드는 정도. 클수록 깨끗한 곳에만 비친다.")]
        [Range(0.5f, 8f)] public float weatherFalloff = 3f;

        [Header("거울 높이")]
        [Tooltip("이 대상이 선 바닥을 거울 높이로 쓴다. 비우면 'Player' 태그를 찾고, 없거나 카메라에서 멀면 화면 가운데 바닥을 쓴다.")]
        public Transform followFloorOf;
        [Tooltip("새 바닥 높이가 지금과 이 값(m) 이내면 거울을 옮기지 않는다(타일 높이 차로 반사가 튀는 것 방지).")]
        public float heightTolerance = 0.03f;
        [Tooltip("거울 높이에서 이만큼(m)까지는 반사가 온전하다.")]
        public float fadeStart = 0.08f;
        [Tooltip("거울 높이에서 이만큼(m) 벗어난 바닥은 반사가 없다.")]
        public float fadeEnd = 0.3f;
        [Tooltip("이 거리(m)보다 먼 물체는 반사에 그리지 않는다. 가림막으로 그리는 배경도 이 거리까지만이라, 짧을수록 싸다.")]
        public float maxDistance = 40f;

        private static readonly int TextureId = Shader.PropertyToID("_FloorDynRefl");
        private static readonly int MatrixId = Shader.PropertyToID("_FloorDynReflVP");
        private static readonly int ParamsId = Shader.PropertyToID("_FloorDynReflParams");
        private static readonly int ShapeId = Shader.PropertyToID("_FloorDynReflShape");
        private static readonly int ScreenId = Shader.PropertyToID("_DynScreen");
        private static readonly int ScreenDepthId = Shader.PropertyToID("_DynScreenDepth");
        private static readonly int ScreenMatrixId = Shader.PropertyToID("_DynScreenVP");
        private static readonly int ScreenParamsId = Shader.PropertyToID("_DynScreenParams");
        private static readonly int DepthId = Shader.PropertyToID("_FloorDynReflDepth");
        private static readonly int FadeId = Shader.PropertyToID("_FloorDynReflFade");
        private static readonly int BlurId = Shader.PropertyToID("_FloorDynReflBlur");
        private static readonly RaycastHit[] Hits = new RaycastHit[16];

        private Camera _reflectionCamera;
        private RenderTexture _texture;
        private RenderTexture _nearDepth;
        private RTHandle _nearDepthHandle;
        private RenderTexture _textureDepth;
        private RTHandle _textureDepthHandle;
        private RenderTexture _screen;
        private RenderTexture _screenDepth;
        private RTHandle _screenDepthHandle;
        private Transform _player;
        private float _planeY = float.NaN;
        private bool _rendering;

        private void OnEnable()
        {
            _planeY = float.NaN;
            Shader.SetGlobalVector(ParamsId, Vector4.zero);
            Shader.SetGlobalVector(ScreenParamsId, Vector4.zero);
            RenderPipelineManager.beginCameraRendering += OnBeginCamera;
        }

        private void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= OnBeginCamera;
            Shader.SetGlobalVector(ParamsId, Vector4.zero);
            Shader.SetGlobalTexture(TextureId, Texture2D.blackTexture);
            Shader.SetGlobalTexture(DepthId, Texture2D.blackTexture);
            Shader.SetGlobalVector(FadeId, Vector4.zero);
            if (_nearDepthHandle != null) { _nearDepthHandle.Release(); _nearDepthHandle = null; }
            ReleaseTexture(ref _nearDepth);
            if (_textureDepthHandle != null) { _textureDepthHandle.Release(); _textureDepthHandle = null; }
            ReleaseTexture(ref _textureDepth);
            Shader.SetGlobalVector(ScreenParamsId, Vector4.zero);
            Shader.SetGlobalTexture(ScreenId, Texture2D.blackTexture);
            Shader.SetGlobalTexture(ScreenDepthId, Texture2D.blackTexture);
            if (_screenDepthHandle != null) { _screenDepthHandle.Release(); _screenDepthHandle = null; }
            ReleaseTexture(ref _screen);
            ReleaseTexture(ref _screenDepth);
            if (_reflectionCamera != null)
            {
                DestroySafe(_reflectionCamera.gameObject);
                _reflectionCamera = null;
            }
            if (_texture != null)
            {
                _texture.Release();
                DestroySafe(_texture);
                _texture = null;
            }
        }

        private static void ReleaseTexture(ref RenderTexture texture)
        {
            if (texture == null) return;
            texture.Release();
            DestroySafe(texture);
            texture = null;
        }

        private static void DestroySafe(Object o)
        {
            if (Application.isPlaying) Destroy(o);
            else DestroyImmediate(o);
        }

        private void OnBeginCamera(ScriptableRenderContext context, Camera camera)
        {
            Camera source = sourceCamera != null ? sourceCamera : Camera.main;
            if (_rendering || camera != source || camera.cameraType != CameraType.Game)
            {
                return;
            }
            bool off = camera.transform.position.x > offBeyondX;
            if (off || surfaceStrength <= 0f)
            {
                Shader.SetGlobalVector(ScreenParamsId, Vector4.zero);
            }
            if (off || strength <= 0f || !UpdatePlane(camera))
            {
                Shader.SetGlobalVector(ParamsId, Vector4.zero);
                if (!off && surfaceStrength > 0f)
                {
                    EnsureResources(camera);
                    RenderScreen(camera);
                }
                return;
            }

            EnsureResources(camera);
            if (surfaceStrength > 0f)
            {
                RenderScreen(camera);
            }
            Camera rc = _reflectionCamera;
            SetupCamera(rc, camera, _texture, maxDistance, includeStatic ? fullRendererIndex : rendererIndex);

            // 높이 _planeY 의 수평 거울
            var plane = new Vector4(0f, 1f, 0f, -_planeY);
            Matrix4x4 reflection = ReflectionMatrix(plane);
            rc.transform.position = reflection.MultiplyPoint(camera.transform.position);
            rc.transform.rotation = Quaternion.LookRotation(
                Vector3.Reflect(camera.transform.forward, Vector3.up), Vector3.Reflect(camera.transform.up, Vector3.up));
            rc.worldToCameraMatrix = camera.worldToCameraMatrix * reflection;
            // 거울 아래에 있는 것(아래층 물체)은 잘라 낸다.
            Vector3 clipPosition = rc.worldToCameraMatrix.MultiplyPoint(new Vector3(0f, _planeY, 0f));
            Vector3 clipNormal = rc.worldToCameraMatrix.MultiplyVector(Vector3.up).normalized;
            // 거울 아래를 잘라 내는 투영은 먼 쪽 면이 기울어져, 카메라 각도에 따라 물체가 통째로 빠질 수 있다.
            // 어떤 물체를 그릴지는 기울이지 않은 원래 시야로 정한다.
            rc.cullingMatrix = camera.projectionMatrix * rc.worldToCameraMatrix;
            rc.projectionMatrix = rc.CalculateObliqueMatrix(
                new Vector4(clipNormal.x, clipNormal.y, clipNormal.z, -Vector3.Dot(clipPosition, clipNormal)));

            bool previousCulling = GL.invertCulling;
            _rendering = true;
            try
            {
                GL.invertCulling = !previousCulling;
                // 반사 속의 바닥이 지난 프레임의 반사를 다시 읽지 않게 잠깐 끈다.
                Shader.SetGlobalVector(ParamsId, Vector4.zero);
                // 비친 물체까지의 거리도 같이 기록한다(바닥에서 먼 부분을 흐리고 약하게 하는 데 쓴다).
                FloorReflectionDrawFeature.DepthTarget = includeStatic ? null : _textureDepthHandle;
                FloorReflectionDrawFeature.NearDepth = _nearDepthHandle;
                var request = new UniversalRenderPipeline.SingleCameraRequest { destination = _texture };
                RenderPipeline.SubmitRenderRequest(rc, request);
            }
            finally
            {
                FloorReflectionDrawFeature.DepthTarget = null;
                FloorReflectionDrawFeature.NearDepth = null;
                GL.invertCulling = previousCulling;
                _rendering = false;
            }
            _texture.GenerateMips();

            Matrix4x4 gpuProjection = GL.GetGPUProjectionMatrix(rc.projectionMatrix, true);
            Shader.SetGlobalTexture(TextureId, _texture);
            Shader.SetGlobalTexture(DepthId, _textureDepth);
            Shader.SetGlobalVector(FadeId, new Vector4(includeStatic ? 0f : contactFade, distanceBlur, 0f, 0f));
            Shader.SetGlobalMatrix(MatrixId, gpuProjection * rc.worldToCameraMatrix);
            Shader.SetGlobalVector(ParamsId, new Vector4(strength, _planeY, fadeStart, Mathf.Max(fadeEnd, fadeStart + 0.01f)));
            Shader.SetGlobalVector(ShapeId, new Vector4(weatherDistort, weatherBump, weatherFalloff, keepWhenLookingDown));
            Shader.SetGlobalVector(BlurId, new Vector4(roughBlur, 1f / _texture.width, 1f / _texture.height, fresnelSharpness));
        }

        private void SetupCamera(Camera rc, Camera camera, RenderTexture target, float far, int renderer)
        {
            rc.CopyFrom(camera);
            rc.enabled = false;
            rc.cameraType = CameraType.Reflection;
            rc.clearFlags = CameraClearFlags.SolidColor;
            rc.backgroundColor = Color.clear;
            rc.useOcclusionCulling = false;
            rc.allowMSAA = false;
            rc.targetTexture = target;
            rc.farClipPlane = Mathf.Max(far, rc.nearClipPlane + 1f);
            rc.ResetProjectionMatrix();
            rc.ResetWorldToCameraMatrix();
            rc.ResetCullingMatrix();
            UniversalAdditionalCameraData data = rc.GetUniversalAdditionalCameraData();
            data.SetRenderer(renderer);
            data.renderPostProcessing = false;
            data.antialiasing = AntialiasingMode.None;
            data.renderShadows = false;
            data.requiresColorOption = CameraOverrideOption.Off;
            data.requiresDepthOption = CameraOverrideOption.Off;
        }

        // 벽·천장용: 카메라가 보는 그대로, 움직이는 물체만 색과 카메라 거리를 따로 그려 둔다.
        // 셰이더가 면에서 반사 방향으로 조금씩 나아가며 이 그림 속 물체에 닿는지 본다.
        private void RenderScreen(Camera camera)
        {
            Camera rc = _reflectionCamera;
            SetupCamera(rc, camera, _screen, maxDistance, rendererIndex);
            rc.transform.SetPositionAndRotation(camera.transform.position, camera.transform.rotation);
            _rendering = true;
            try
            {
                FloorReflectionDrawFeature.DepthTarget = _screenDepthHandle;
                FloorReflectionDrawFeature.NearDepth = _nearDepthHandle;
                var request = new UniversalRenderPipeline.SingleCameraRequest { destination = _screen };
                RenderPipeline.SubmitRenderRequest(rc, request);
            }
            finally
            {
                FloorReflectionDrawFeature.DepthTarget = null;
                FloorReflectionDrawFeature.NearDepth = null;
                _rendering = false;
            }
            _screen.GenerateMips();
            Matrix4x4 gpuProjection = GL.GetGPUProjectionMatrix(rc.projectionMatrix, true);
            Shader.SetGlobalTexture(ScreenId, _screen);
            Shader.SetGlobalTexture(ScreenDepthId, _screenDepth);
            Shader.SetGlobalMatrix(ScreenMatrixId, gpuProjection * rc.worldToCameraMatrix);
            Shader.SetGlobalVector(ScreenParamsId, new Vector4(surfaceStrength, surfaceReach, surfaceThickness, 0f));
            Shader.SetGlobalVector(ShapeId, new Vector4(weatherDistort, weatherBump, weatherFalloff, keepWhenLookingDown));
            Shader.SetGlobalVector(BlurId, new Vector4(roughBlur, 1f / _screen.width, 1f / _screen.height, fresnelSharpness));
        }

        // ───────── 거울 높이 ─────────

        private bool UpdatePlane(Camera camera)
        {
            float found = float.NaN;
            Transform target = followFloorOf != null ? followFloorOf : FindPlayer();
            if (target != null && (target.position - camera.transform.position).sqrMagnitude < maxDistance * maxDistance)
            {
                found = FloorBelow(target.position + Vector3.up * 0.5f, target, 3.5f);
            }
            if (float.IsNaN(found))
            {
                // 화면 가운데가 보는 바닥
                int n = Physics.RaycastNonAlloc(camera.transform.position, camera.transform.forward, Hits, maxDistance, ~0, QueryTriggerInteraction.Ignore);
                float best = float.MaxValue;
                for (int i = 0; i < n; i++)
                {
                    if (Hits[i].normal.y > 0.7f && Hits[i].distance < best)
                    {
                        best = Hits[i].distance;
                        found = Hits[i].point.y;
                    }
                }
            }
            if (!float.IsNaN(found) && (float.IsNaN(_planeY) || Mathf.Abs(found - _planeY) > heightTolerance))
            {
                _planeY = found;
            }
            return !float.IsNaN(_planeY);
        }

        private Transform FindPlayer()
        {
            if (_player == null)
            {
                GameObject go = null;
                try { go = GameObject.FindWithTag("Player"); }
                catch (UnityException) { }
                _player = go != null ? go.transform : null;
            }
            return _player;
        }

        private static float FloorBelow(Vector3 from, Transform ignore, float distance)
        {
            int n = Physics.RaycastNonAlloc(from, Vector3.down, Hits, distance, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            float y = float.NaN;
            for (int i = 0; i < n; i++)
            {
                if (Hits[i].transform.IsChildOf(ignore) || Hits[i].normal.y < 0.7f || Hits[i].distance >= best) continue;
                best = Hits[i].distance;
                y = Hits[i].point.y;
            }
            return y;
        }

        // ───────── 자원 ─────────

        private void EnsureResources(Camera camera)
        {
            if (_reflectionCamera == null)
            {
                var go = new GameObject("Floor Dynamic Reflection Camera") { hideFlags = HideFlags.HideAndDontSave };
                _reflectionCamera = go.AddComponent<Camera>();
                _reflectionCamera.enabled = false;
                go.AddComponent<UniversalAdditionalCameraData>();
            }
            int width = Mathf.Max(64, Mathf.RoundToInt(camera.pixelWidth * resolutionScale));
            int height = Mathf.Max(64, Mathf.RoundToInt(camera.pixelHeight * resolutionScale));
            if (_texture != null && (_texture.width != width || _texture.height != height))
            {
                _texture.Release();
                DestroySafe(_texture);
                _texture = null;
            }
            if (_texture == null)
            {
                if (_textureDepthHandle != null) { _textureDepthHandle.Release(); _textureDepthHandle = null; }
                ReleaseTexture(ref _textureDepth);
                _textureDepth = new RenderTexture(width, height, 0, RenderTextureFormat.RHalf)
                {
                    name = "Floor Dynamic Reflection Depth",
                    hideFlags = HideFlags.HideAndDontSave,
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp,
                };
                _textureDepth.Create();
                _textureDepthHandle = RTHandles.Alloc(_textureDepth);

                // 전부 '아주 가까움'(깊이 값 1, 반전 Z 기준)인 텍스처. 반사를 그릴 때 화면 깊이 대신 쓴다.
                if (_nearDepthHandle != null) { _nearDepthHandle.Release(); _nearDepthHandle = null; }
                ReleaseTexture(ref _nearDepth);
                _nearDepth = new RenderTexture(width, height, 0, RenderTextureFormat.RFloat)
                {
                    name = "Dynamic Reflection Near Depth",
                    hideFlags = HideFlags.HideAndDontSave,
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp,
                };
                _nearDepth.Create();
                RenderTexture previous = RenderTexture.active;
                RenderTexture.active = _nearDepth;
                float near = SystemInfo.usesReversedZBuffer ? 1f : 0f;
                GL.Clear(false, true, new Color(near, near, near, near));
                RenderTexture.active = previous;
                _nearDepthHandle = RTHandles.Alloc(_nearDepth);
            }
            if (_screen != null && (_screen.width != width || _screen.height != height))
            {
                if (_screenDepthHandle != null) { _screenDepthHandle.Release(); _screenDepthHandle = null; }
                ReleaseTexture(ref _screen);
                ReleaseTexture(ref _screenDepth);
            }
            if (_screen == null)
            {
                _screen = new RenderTexture(width, height, 16, RenderTextureFormat.DefaultHDR)
                {
                    name = "Dynamic Reflection Screen",
                    hideFlags = HideFlags.HideAndDontSave,
                    useMipMap = true,
                    autoGenerateMips = false,
                    filterMode = FilterMode.Trilinear,
                    wrapMode = TextureWrapMode.Clamp,
                };
                _screen.Create();
                _screenDepth = new RenderTexture(width, height, 0, RenderTextureFormat.RHalf)
                {
                    name = "Dynamic Reflection Screen Depth",
                    hideFlags = HideFlags.HideAndDontSave,
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp,
                };
                _screenDepth.Create();
                _screenDepthHandle = RTHandles.Alloc(_screenDepth);
            }
            if (_texture == null)
            {
                _texture = new RenderTexture(width, height, 16, RenderTextureFormat.DefaultHDR)
                {
                    name = "Floor Dynamic Reflection",
                    hideFlags = HideFlags.HideAndDontSave,
                    useMipMap = true,
                    autoGenerateMips = false,
                    filterMode = FilterMode.Trilinear,
                    wrapMode = TextureWrapMode.Clamp,
                };
                _texture.Create();
            }
        }

        private static Matrix4x4 ReflectionMatrix(Vector4 p)
        {
            Matrix4x4 m = Matrix4x4.identity;
            m.m00 = 1f - 2f * p.x * p.x; m.m01 = -2f * p.x * p.y; m.m02 = -2f * p.x * p.z; m.m03 = -2f * p.w * p.x;
            m.m10 = -2f * p.y * p.x; m.m11 = 1f - 2f * p.y * p.y; m.m12 = -2f * p.y * p.z; m.m13 = -2f * p.w * p.y;
            m.m20 = -2f * p.z * p.x; m.m21 = -2f * p.z * p.y; m.m22 = 1f - 2f * p.z * p.z; m.m23 = -2f * p.w * p.z;
            return m;
        }
    }
}
