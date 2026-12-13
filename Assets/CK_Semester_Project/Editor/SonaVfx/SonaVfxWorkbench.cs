using System.Collections.Generic;
using System.IO;
using System.Linq;
using CK.SemesterProject.Prototype;
using CK.SemesterProject.Rendering;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.Timeline;

namespace CK.SemesterProject.EditorTools
{
    /// <summary>
    /// 소나 이펙트 작업 환경. 원본(BossSona 프리팹·공격 FBX·머티리얼)은 건드리지 않고,
    /// 복사본(모델 프리팹·머티리얼·애니메이션 클립)과 전용 작업 씬·타임라인을 Sandbox/SonaVfx 폴더에 만든다.
    /// 이미 있는 파일은 다시 만들지 않으므로, 복사본에 한 수정은 그대로 남는다.
    /// </summary>
    internal static class SonaVfxWorkbench
    {
        internal const string Root = "Assets/CK_Semester_Project/Prototype/Sandbox/SonaVfx";
        internal const string ScenePath = Root + "/SonaVfxWorkbench.unity";
        internal const string ModelPrefabPath = Root + "/Model/Sona_VfxCopy.prefab";
        internal const string MaterialFolder = Root + "/Model/Materials";
        internal const string ClipPath = Root + "/Animation/Sona_Attack_VfxCopy.anim";
        internal const string TimelinePath = Root + "/Timeline/SonaVfx_Attack.playable";
        internal const string EffectsFolder = Root + "/Effects";
        internal const string GroundMaterialPath = Root + "/Stage/M_SonaVfx_Ground.mat";
        internal const string TargetMaterialPath = Root + "/Stage/M_SonaVfx_Target.mat";

        internal const string SourceBossPrefabPath = "Assets/CK_Semester_Project/Prefabs/Characters/BossSona.prefab";
        internal const string SourceModelFolder = "Assets/CK_Semester_Project/Graphics/Models/Characters/Sona";

        internal const string StageName = "SonaVfxStage";
        internal const string TargetName = "Target_Player (맞는 위치 참고용)";
        internal const string WorldEffectsName = "Effects (월드 고정)";
        private const string AnimationTrackName = "소나 애니메이션 (복사본)";
        private const string AttackStateName = "Attack";
        // 보스가 공격할 때 플레이어와의 거리(적 기본 공격 시퀀스의 공격 거리 1.2m + 플레이어 반지름)에 맞춘 참고 위치.
        private const float TargetDistance = 1.6f;

        // 전투 씬(TutorialDummyModelingDemo)이 쓰는 후처리. 복사하지 않고 같은 프로필을 참조해 게임과 같은 번짐·색으로 본다.
        private static readonly (string Name, string Path, float Priority)[] PostProfiles =
        {
            ("기본", "Assets/CK_Semester_Project/Settings/SampleSceneProfile.asset", 0f),
            ("톤매핑·색보정", "Assets/CK_Semester_Project/Prototype/Scenes/TutorialDummyModelingDemo/LampBloomProfile.asset", 10f),
            ("캐릭터 블룸", "Assets/CK_Semester_Project/Prototype/Scenes/TutorialDummyModelingDemo/DynamicObjectBloomProfile.asset", 10f),
            ("배경·이펙트 블룸", "Assets/CK_Semester_Project/Prototype/Scenes/TutorialDummyModelingDemo/BackgroundBloomProfile.asset", 10f)
        };

        /// <summary>복사본과 작업 씬이 모두 있는지.</summary>
        internal static bool IsCreated => Exists(ScenePath) && Exists(ModelPrefabPath) && Exists(ClipPath) && Exists(TimelinePath);

        internal static bool Exists(string assetPath)
        {
            return !string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(assetPath, AssetPathToGUIDOptions.OnlyExistingAssets));
        }

        /// <summary>원본 공격 클립. 보스 프리팹의 Animator Controller에서 Attack 상태의 클립을 찾는다.</summary>
        internal static AnimationClip FindSourceClip()
        {
            GameObject boss = AssetDatabase.LoadAssetAtPath<GameObject>(SourceBossPrefabPath);
            Animator animator = boss != null ? boss.GetComponentInChildren<Animator>(true) : null;
            RuntimeAnimatorController controller = animator != null ? animator.runtimeAnimatorController : null;
            if (controller == null)
            {
                return null;
            }
            if (controller is AnimatorController editable)
            {
                foreach (AnimatorControllerLayer layer in editable.layers)
                {
                    foreach (ChildAnimatorState child in layer.stateMachine.states)
                    {
                        if (child.state.name == AttackStateName && child.state.motion is AnimationClip attack)
                        {
                            return attack;
                        }
                    }
                }
            }
            return controller.animationClips.FirstOrDefault(clip => clip != null);
        }

        /// <summary>지금 열린 씬에서 작업 타임라인을 재생하는 PlayableDirector.</summary>
        internal static PlayableDirector FindDirector()
        {
            TimelineAsset timeline = AssetDatabase.LoadAssetAtPath<TimelineAsset>(TimelinePath);
            if (timeline == null)
            {
                return null;
            }
            foreach (PlayableDirector director in Object.FindObjectsByType<PlayableDirector>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (director.playableAsset == timeline)
                {
                    return director;
                }
            }
            return null;
        }

        /// <summary>작업 씬의 소나 복사본 Animator. 타임라인 애니메이션 트랙에 연결된 것을 쓴다.</summary>
        internal static Animator FindSonaAnimator(PlayableDirector director)
        {
            if (director == null || !(director.playableAsset is TimelineAsset timeline))
            {
                return null;
            }
            foreach (TrackAsset track in timeline.GetOutputTracks())
            {
                if (track is AnimationTrack && director.GetGenericBinding(track) is Animator animator && animator != null)
                {
                    return animator;
                }
            }
            return director.GetComponentInChildren<Animator>(true);
        }

        /// <summary>없는 복사본·타임라인·작업 씬을 만든다. 이미 있는 것은 그대로 둔다.</summary>
        internal static bool EnsureCreated(out string error)
        {
            error = null;
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                error = "플레이 모드를 끈 뒤 다시 실행하세요.";
                return false;
            }
            AnimationClip sourceClip = FindSourceClip();
            if (sourceClip == null)
            {
                error = "원본 소나 프리팹이나 공격 애니메이션을 찾지 못했습니다.\n" + SourceBossPrefabPath;
                return false;
            }
            foreach (string folder in new[] { Root + "/Model", MaterialFolder, Root + "/Animation", Root + "/Timeline", EffectsFolder, Root + "/Stage" })
            {
                EnsureFolder(folder);
            }
            AnimationClip clip = EnsureClip(sourceClip);
            GameObject model = EnsureModelPrefab();
            TimelineAsset timeline = EnsureTimeline(clip);
            SaveOwnAssets();
            if (!Exists(ScenePath))
            {
                try
                {
                    CreateScene(model, timeline);
                }
                catch (System.InvalidOperationException exception)
                {
                    // 저장한 적 없는 새 씬(Untitled)이 열려 있으면 Unity가 씬을 하나 더 만들지 못한다.
                    error = "작업 씬을 만들지 못했습니다. 지금 열린 씬을 먼저 저장한 뒤 다시 실행하세요.\n" + exception.Message;
                    return false;
                }
            }
            SaveOwnAssets();
            return true;
        }

        /// <summary>
        /// 작업 폴더 안의 에셋만 저장한다. 프로젝트 전체 저장(AssetDatabase.SaveAssets)은 에디터가 들고 있던
        /// 다른 변경(TMP 폰트 아틀라스 등)까지 디스크에 쓰므로 쓰지 않는다.
        /// </summary>
        internal static void SaveOwnAssets()
        {
            foreach (string guid in AssetDatabase.FindAssets(string.Empty, new[] { Root }))
            {
                AssetDatabase.SaveAssetIfDirty(new GUID(guid));
            }
        }

        /// <summary>
        /// 씬 하나만 저장한다. EditorSceneManager.SaveScene은 씬과 함께, 에디터가 '바뀜'으로 들고 있던 다른 에셋
        /// (플레이 중에 글자가 추가된 TMP 폰트 아틀라스 등)까지 디스크에 쓴다. 그래서 저장하는 동안만 작업 폴더 밖
        /// 에셋의 '바뀜' 표시를 내려 두었다가 저장이 끝나면 다시 올린다. 그 변경은 사용자가 직접 저장할 때 쓰인다.
        /// </summary>
        internal static bool SaveSceneOnly(Scene scene)
        {
            var held = new List<Object>();
            foreach (Object asset in Resources.FindObjectsOfTypeAll<Object>())
            {
                if (EditorUtility.IsPersistent(asset) && EditorUtility.IsDirty(asset) && IsOutsideWorkFolder(AssetDatabase.GetAssetPath(asset)))
                {
                    held.Add(asset);
                }
            }
            try
            {
                foreach (Object asset in held)
                {
                    EditorUtility.ClearDirty(asset);
                }
                return EditorSceneManager.SaveScene(scene);
            }
            finally
            {
                foreach (Object asset in held)
                {
                    if (asset != null)
                    {
                        EditorUtility.SetDirty(asset);
                    }
                }
            }
        }

        // 패키지·내장 리소스는 저장 대상이 아니므로 건드리지 않는다.
        private static bool IsOutsideWorkFolder(string path)
        {
            if (string.IsNullOrEmpty(path) || path.StartsWith(Root + "/"))
            {
                return false;
            }
            return path.StartsWith("Assets/") || path.StartsWith("ProjectSettings/");
        }

        private static void EnsureFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder))
            {
                return;
            }
            string parent = Path.GetDirectoryName(folder).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(folder));
        }

        // FBX 안의 클립은 읽기 전용이라, 내용을 그대로 옮긴 .anim을 따로 만들어야 이벤트 추가·키 수정을 할 수 있다.
        private static AnimationClip EnsureClip(AnimationClip source)
        {
            AnimationClip existing = AssetDatabase.LoadAssetAtPath<AnimationClip>(ClipPath);
            if (existing != null)
            {
                return existing;
            }
            var copy = new AnimationClip();
            EditorUtility.CopySerialized(source, copy);
            copy.hideFlags = HideFlags.None;
            copy.name = Path.GetFileNameWithoutExtension(ClipPath);
            AssetDatabase.CreateAsset(copy, ClipPath);
            return copy;
        }

        private static GameObject EnsureModelPrefab()
        {
            GameObject existing = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPrefabPath);
            if (existing != null)
            {
                return existing;
            }
            GameObject source = PrefabUtility.LoadPrefabContents(SourceBossPrefabPath);
            Scene buildScene = EditorSceneManager.NewPreviewScene();
            try
            {
                var root = new GameObject(Path.GetFileNameWithoutExtension(ModelPrefabPath));
                SceneManager.MoveGameObjectToScene(root, buildScene);
                // 보스 루트 아래 놓인 위치·크기를 그대로 유지해, 복사본 루트가 게임의 보스 발밑과 같은 기준이 되게 한다.
                Animator sourceAnimator = source.GetComponentInChildren<Animator>(true);
                GameObject model = Object.Instantiate(sourceAnimator.gameObject, root.transform, false);
                model.name = "Model";
                // 전투·이동용 스크립트는 작업 씬에서 동작하지 않으므로 뺀다. 얼굴·머리 명암용 스크립트만 남긴다.
                foreach (MonoBehaviour behaviour in model.GetComponentsInChildren<MonoBehaviour>(true))
                {
                    if (behaviour != null && !(behaviour is FuchsiaStyleAxes))
                    {
                        Object.DestroyImmediate(behaviour);
                    }
                }
                Animator animator = model.GetComponent<Animator>();
                animator.runtimeAnimatorController = null;
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

                var copies = new Dictionary<Material, Material>();
                foreach (Renderer renderer in model.GetComponentsInChildren<Renderer>(true))
                {
                    Material[] materials = renderer.sharedMaterials;
                    for (int i = 0; i < materials.Length; i++)
                    {
                        materials[i] = CopyMaterial(materials[i], copies);
                    }
                    renderer.sharedMaterials = materials;
                }

                CharacterLighting sourceLighting = source.GetComponent<CharacterLighting>();
                if (sourceLighting != null)
                {
                    CopyValues(sourceLighting, root.AddComponent<CharacterLighting>());
                }
                return PrefabUtility.SaveAsPrefabAsset(root, ModelPrefabPath);
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(buildScene);
                PrefabUtility.UnloadPrefabContents(source);
            }
        }

        private static Material CopyMaterial(Material source, Dictionary<Material, Material> copies)
        {
            if (source == null)
            {
                return null;
            }
            if (copies.TryGetValue(source, out Material copy))
            {
                return copy;
            }
            copy = source;
            string sourcePath = AssetDatabase.GetAssetPath(source);
            if (AssetDatabase.IsMainAsset(source) && sourcePath.EndsWith(".mat"))
            {
                string path = MaterialFolder + "/" + source.name + "_VfxCopy.mat";
                if (!Exists(path))
                {
                    AssetDatabase.CopyAsset(sourcePath, path);
                }
                Material loaded = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (loaded != null)
                {
                    copy = loaded;
                }
            }
            copies[source] = copy;
            return copy;
        }

        private static void CopyValues(Component source, Component target)
        {
            var from = new SerializedObject(source);
            var to = new SerializedObject(target);
            SerializedProperty property = from.GetIterator();
            bool enterChildren = true;
            while (property.NextVisible(enterChildren))
            {
                enterChildren = false;
                if (property.propertyPath != "m_Script")
                {
                    to.CopyFromSerializedProperty(property);
                }
            }
            to.ApplyModifiedPropertiesWithoutUndo();
        }

        private static TimelineAsset EnsureTimeline(AnimationClip clip)
        {
            TimelineAsset timeline = AssetDatabase.LoadAssetAtPath<TimelineAsset>(TimelinePath);
            if (timeline != null)
            {
                return timeline;
            }
            timeline = ScriptableObject.CreateInstance<TimelineAsset>();
            AssetDatabase.CreateAsset(timeline, TimelinePath);
            timeline.editorSettings.frameRate = clip.frameRate;
            AnimationTrack track = timeline.CreateTrack<AnimationTrack>(null, AnimationTrackName);
            TimelineClip timelineClip = track.CreateClip(clip);
            timelineClip.displayName = clip.name;
            EditorUtility.SetDirty(track);
            EditorUtility.SetDirty(timeline);
            return timeline;
        }

        private static void CreateScene(GameObject modelPrefab, TimelineAsset timeline)
        {
            Scene previousActive = SceneManager.GetActiveScene();
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            try
            {
                // 조명·배경 설정은 활성 씬 기준으로 저장되므로, 만드는 동안만 새 씬을 활성 씬으로 둔다.
                SceneManager.SetActiveScene(scene);
                RenderSettings.skybox = null;
                RenderSettings.ambientMode = AmbientMode.Flat;
                RenderSettings.ambientLight = new Color(0.22f, 0.24f, 0.28f);
                RenderSettings.fog = false;

                // 전투 구역 주광과 같은 방향(50, 330).
                GameObject lightObject = CreateRoot("Directional Light", scene);
                lightObject.transform.rotation = Quaternion.Euler(50f, 330f, 0f);
                Light light = lightObject.AddComponent<Light>();
                light.type = LightType.Directional;
                light.intensity = 1f;
                light.shadows = LightShadows.Soft;

                GameObject cameraObject = CreateRoot("Main Camera", scene);
                cameraObject.tag = "MainCamera";
                // 소나가 공격하며 앞으로 1m 넘게 파고들기 때문에, 처음 자세와 베는 자세가 모두 보이도록 옆에서 본다.
                cameraObject.transform.position = new Vector3(4.8f, 1.6f, 1.9f);
                cameraObject.transform.LookAt(new Vector3(0f, 1f, 0.8f));
                Camera camera = cameraObject.AddComponent<Camera>();
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(0.05f, 0.055f, 0.07f);
                camera.fieldOfView = 45f;
                camera.nearClipPlane = 0.1f;
                camera.allowHDR = true;
                camera.GetUniversalAdditionalCameraData().renderPostProcessing = true;
                cameraObject.AddComponent<AudioListener>();

                GameObject post = CreateRoot("PostFX (전투 씬과 같은 프로필 · 값을 바꾸면 게임도 바뀜)", scene);
                foreach ((string name, string path, float priority) in PostProfiles)
                {
                    VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
                    if (profile == null)
                    {
                        continue;
                    }
                    var volumeObject = new GameObject(name);
                    volumeObject.transform.SetParent(post.transform, false);
                    Volume volume = volumeObject.AddComponent<Volume>();
                    volume.isGlobal = true;
                    volume.priority = priority;
                    volume.sharedProfile = profile;
                }

                Material groundMaterial = EnsureGroundMaterial();
                GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
                ground.name = "Ground";
                SceneManager.MoveGameObjectToScene(ground, scene);
                ground.transform.localScale = new Vector3(2f, 1f, 2f);
                ground.GetComponent<Renderer>().sharedMaterial = groundMaterial;

                GameObject stage = CreateRoot(StageName, scene);
                PlayableDirector director = stage.AddComponent<PlayableDirector>();
                director.playableAsset = timeline;
                director.playOnAwake = true;
                director.extrapolationMode = DirectorWrapMode.Loop;
                director.timeUpdateMode = DirectorUpdateMode.GameTime;

                var sona = (GameObject)PrefabUtility.InstantiatePrefab(modelPrefab, stage.transform);
                AnimationTrack animationTrack = timeline.GetOutputTracks().OfType<AnimationTrack>().FirstOrDefault();
                if (animationTrack != null)
                {
                    director.SetGenericBinding(animationTrack, sona.GetComponentInChildren<Animator>(true));
                }

                var worldEffects = new GameObject(WorldEffectsName);
                worldEffects.transform.SetParent(stage.transform, false);

                GameObject target = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                target.name = TargetName;
                Object.DestroyImmediate(target.GetComponent<Collider>());
                target.transform.SetParent(stage.transform, false);
                target.transform.localPosition = new Vector3(0f, 0.85f, TargetDistance);
                target.transform.localScale = new Vector3(0.6f, 0.85f, 0.6f);
                // 소나가 이 위치까지 파고들어 겹치므로, 가리지 않게 반투명으로 두고 그림자도 끈다.
                Renderer targetRenderer = target.GetComponent<Renderer>();
                targetRenderer.sharedMaterial = EnsureTargetMaterial();
                targetRenderer.shadowCastingMode = ShadowCastingMode.Off;
                targetRenderer.receiveShadows = false;

                EditorSceneManager.SaveScene(scene, ScenePath);
            }
            finally
            {
                if (previousActive.IsValid() && previousActive.isLoaded)
                {
                    SceneManager.SetActiveScene(previousActive);
                }
                EditorSceneManager.CloseScene(scene, true);
            }
        }

        private static GameObject CreateRoot(string name, Scene scene)
        {
            var gameObject = new GameObject(name);
            SceneManager.MoveGameObjectToScene(gameObject, scene);
            return gameObject;
        }

        private static Material EnsureGroundMaterial()
        {
            Material material = AssetDatabase.LoadAssetAtPath<Material>(GroundMaterialPath);
            if (material != null)
            {
                return material;
            }
            material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            material.SetColor("_BaseColor", new Color(0.16f, 0.17f, 0.2f));
            material.SetFloat("_Smoothness", 0.15f);
            AssetDatabase.CreateAsset(material, GroundMaterialPath);
            return material;
        }

        private static Material EnsureTargetMaterial()
        {
            Material material = AssetDatabase.LoadAssetAtPath<Material>(TargetMaterialPath);
            if (material != null)
            {
                return material;
            }
            // URP Unlit을 반투명(알파 블렌드)으로 설정한다.
            material = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_Blend", 0f);
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            material.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0f);
            material.SetOverrideTag("RenderType", "Transparent");
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.SetShaderPassEnabled("DepthOnly", false);
            material.SetShaderPassEnabled("ShadowCaster", false);
            material.renderQueue = (int)RenderQueue.Transparent;
            material.SetColor("_BaseColor", new Color(0.55f, 0.75f, 1f, 0.16f));
            AssetDatabase.CreateAsset(material, TargetMaterialPath);
            return material;
        }
    }
}
