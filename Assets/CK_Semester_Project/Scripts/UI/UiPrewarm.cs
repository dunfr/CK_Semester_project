using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CK.SemesterProject.UI
{
    /// <summary>
    /// 씬이 켜지면 꺼져 있는 UI를 미리 한 번 그려 둔다.
    /// 처음 켜지는 UI는 그 프레임에 텍스처 올리기·폰트 글자 굽기·UI 셰이더 준비가 한꺼번에 몰려 멈칫한다(HUD가 한 번에 뜰 때).
    /// 인트로가 화면을 가리는 씬 시작 직후, 각 캔버스의 사본을 거의 투명하게(알파 1/255) 두 프레임 그려 그 비용을 미리 치르고 지운다.
    /// 사본은 깨어나기 전에 UI 그리기 컴포넌트(UnityEngine.UI, TextMeshPro)만 남기고 게임 스크립트·카메라·소리·애니메이터를 지운다.
    /// </summary>
    public sealed class UiPrewarm : MonoBehaviour
    {
        private const int RenderFrames = 2;

        // 에디터(Mono)는 메서드를 처음 부를 때 컴파일한다. HUD가 처음 열리는 프레임에 같이 도는 코드(미니맵 평면도 굽기 등)를
        // 시작 로딩 중에 미리 컴파일해 그 프레임이 멈칫하지 않게 한다.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void PrepareCode()
        {
            foreach (string name in new[]
            {
                "CK.SemesterProject.Tutorial.FieldMinimapBlueprint",
                "CK.SemesterProject.Tutorial.NavMeshFloorPlanBaker",
                "CK.SemesterProject.Tutorial.FieldHudPanels",
                "CK.SemesterProject.Tutorial.PrototypeHudPresenter",
            })
            {
                System.Type outer = typeof(UiPrewarm).Assembly.GetType(name);
                if (outer == null)
                {
                    continue;
                }
                // 코루틴 본문은 컴파일러가 만든 안쪽 클래스에 있으므로 함께 준비한다.
                var types = new System.Collections.Generic.List<System.Type> { outer };
                types.AddRange(outer.GetNestedTypes(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic));
                foreach (System.Type type in types)
                {
                if (type.ContainsGenericParameters)
                {
                    continue;
                }
                foreach (System.Reflection.MethodInfo method in type.GetMethods(System.Reflection.BindingFlags.Instance
                    | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public
                    | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly))
                {
                    if (method.IsAbstract || method.ContainsGenericParameters || method.GetMethodBody() == null)
                    {
                        continue;
                    }
                    try
                    {
                        System.Runtime.CompilerServices.RuntimeHelpers.PrepareMethod(method.MethodHandle);
                    }
                    catch (System.Exception)
                    {
                        // 미리 컴파일할 수 없는 메서드는 처음 부를 때 컴파일된다.
                    }
                }
                }
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            SceneManager.sceneLoaded += (scene, mode) => Run(scene);
            Run(SceneManager.GetActiveScene());
        }

        private static void Run(Scene scene)
        {
            var host = new GameObject(nameof(UiPrewarm));
            SceneManager.MoveGameObjectToScene(host, scene);
            host.AddComponent<UiPrewarm>();
        }

        private IEnumerator Start()
        {
            // 씬의 다른 스크립트가 Start에서 UI를 정리한 뒤에 복사한다.
            yield return null;

            var root = new GameObject("UiPrewarm Copies");
            root.SetActive(false);
            Canvas canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = short.MinValue;
            CanvasGroup group = root.AddComponent<CanvasGroup>();
            // 0이면 그리기 자체를 건너뛰므로, 보이지 않을 만큼만 남긴다.
            group.alpha = 1f / 255f;
            group.interactable = false;
            group.blocksRaycasts = false;

            int copied = 0;
            foreach (Canvas source in FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (source == null || source.gameObject.scene != gameObject.scene || !source.isRootCanvas || source.transform.parent != null)
                {
                    continue;
                }
                GameObject copy = Instantiate(source.gameObject, root.transform, false);
                Strip(copy);
                copied++;
            }

            if (copied == 0)
            {
                Destroy(root);
                Destroy(gameObject);
                yield break;
            }

            root.SetActive(true);
            Canvas.ForceUpdateCanvases();
            for (int i = 0; i < RenderFrames; i++)
            {
                yield return new WaitForEndOfFrame();
            }
            Destroy(root);
            Destroy(gameObject);
        }

        private static void Strip(GameObject copy)
        {
            // 사본 루트의 캔버스는 하위 캔버스가 되어 위 사본 캔버스의 투명도를 따른다.
            Canvas canvas = copy.GetComponent<Canvas>();
            if (canvas != null)
            {
                canvas.overrideSorting = false;
            }
            Transform[] nodes = copy.GetComponentsInChildren<Transform>(true);
            // 게임 스크립트가 RequireComponent로 다른 컴포넌트를 붙잡고 있으므로 스크립트를 먼저 지운다.
            foreach (Transform node in nodes)
            {
                node.gameObject.SetActive(true);
                foreach (MonoBehaviour behaviour in node.GetComponents<MonoBehaviour>())
                {
                    if (behaviour != null && !IsUiDrawing(behaviour))
                    {
                        DestroyImmediate(behaviour);
                    }
                }
            }
            foreach (Transform node in nodes)
            {
                foreach (Component component in node.GetComponents<Component>())
                {
                    if (component == null || component is Transform || component is Canvas || component is CanvasRenderer
                        || component is CanvasGroup || component is MonoBehaviour)
                    {
                        continue;
                    }
                    DestroyImmediate(component);
                }
                CanvasGroup nested = node.GetComponent<CanvasGroup>();
                if (nested != null)
                {
                    // 꺼진 상태로 저장된 패널(알파 0)도 그려지게 한다. 전체 투명도는 위 사본 캔버스가 정한다.
                    nested.alpha = 1f;
                    nested.ignoreParentGroups = false;
                }
            }
        }

        private static bool IsUiDrawing(MonoBehaviour behaviour)
        {
            string ns = behaviour.GetType().Namespace;
            if (ns == null)
            {
                return false;
            }
            if (ns == "TMPro")
            {
                return true;
            }
            // 레이아웃·그래픽·마스크만 남기고 버튼·스크롤 같은 입력 부품은 지운다(이벤트가 엉뚱하게 불리지 않게).
            return ns == "UnityEngine.UI" && !(behaviour is UnityEngine.UI.Selectable) && !(behaviour is UnityEngine.UI.ScrollRect)
                && !(behaviour is UnityEngine.UI.CanvasScaler) && !(behaviour is UnityEngine.UI.GraphicRaycaster);
        }
    }
}
