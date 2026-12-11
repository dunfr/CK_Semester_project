using System.Collections.Generic;
using System.IO;
using Unity.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace CK.SemesterProject.Rendering.Editor
{
    /// <summary>
    /// 배경 웨더링 인스펙터.
    ///   [구역에 적용]      구역 안 배경 재질을 웨더링 셰이더 복사본으로 바꾼다(원래 재질 파일은 그대로).
    ///   [원래 재질로 되돌리기] 바꾼 렌더러를 전부 원래 재질로 돌린다.
    ///   [구석 다시 굽기]    구역을 작은 칸으로 나눠, 칸마다 주변이 얼마나 막혔는지 광선으로 재서 3D 텍스처로 굽는다.
    /// </summary>
    [CustomEditor(typeof(BackgroundWeathering))]
    public sealed class BackgroundWeatheringEditor : UnityEditor.Editor
    {
        public const string ShaderName = "Semester/Background/Lit Weathered";
        private const string Folder = "Assets/CK_Semester_Project/Graphics/Environment/Weathering";
        private const float Voxel = 0.12f;
        private const float RayLength = 0.8f;
        private const int TempLayer = 31;

        public override void OnInspectorGUI()
        {
            var w = (BackgroundWeathering)target;

            EditorGUILayout.HelpBox(
                "배경에 먼지·때·긁힘을 넣어 반들거림을 줄여요. 구석일수록(바닥과 벽 사이, 틈, 모서리) 먼지가 더 쌓여요.\n" +
                "얼마나 더럽게 할지는 각 재질(이름_쉐이더)의 '웨더링' 칸에서 조절해요.\n" +
                "이 오브젝트를 끄면 전부 원래 모습이 돼요. 지금은 '구역' 박스 안의 렌더러만 바뀌어 있어요.",
                MessageType.None);

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button($"구역에 적용 ({w.swaps.Count}개 적용됨)"))
                {
                    ApplyToArea(w);
                }
                using (new EditorGUI.DisabledScope(w.swaps.Count == 0))
                {
                    if (GUILayout.Button("원래 재질로 되돌리기"))
                    {
                        Revert(w);
                    }
                }
            }
            using (new EditorGUI.DisabledScope(EditorApplication.isPlaying))
            {
                if (GUILayout.Button(w.cavity == null ? "구석 굽기 (처음 한 번, 1분 안팎)" : "구석 다시 굽기 (배경을 옮겼을 때)"))
                {
                    BakeCavity(w);
                }
            }
            EditorGUILayout.Space(6);

            DrawDefaultInspector();
        }

        // ───────── 재질 교체 ─────────

        private static bool IsWeatherable(Material m)
        {
            if (m == null) return false;
            string s = m.shader.name;
            if (s != "Universal Render Pipeline/Lit") return false;
            return !m.HasProperty("_Surface") || m.GetFloat("_Surface") < 0.5f; // 불투명만
        }

        public static void ApplyToArea(BackgroundWeathering w)
        {
            Shader shader = Shader.Find(ShaderName);
            if (shader == null)
            {
                Debug.LogError($"[웨더링] 셰이더 '{ShaderName}' 를 찾지 못했어요.");
                return;
            }
            Directory.CreateDirectory(Path.Combine(Folder, "Materials"));

            Undo.RecordObject(w, "웨더링 적용");
            var already = new HashSet<Renderer>();
            foreach (BackgroundWeathering.Swap s in w.swaps) if (s.renderer != null) already.Add(s.renderer);

            int changed = 0;
            foreach (MeshRenderer r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (r.gameObject.scene != w.gameObject.scene || already.Contains(r)) continue;
                if (!w.area.Intersects(r.bounds)) continue;
                Material[] mats = r.sharedMaterials;
                bool any = false;
                var next = new Material[mats.Length];
                for (int i = 0; i < mats.Length; i++)
                {
                    next[i] = mats[i];
                    if (!IsWeatherable(mats[i])) continue;
                    next[i] = GetWeathered(w, mats[i], shader);
                    any = true;
                }
                if (!any) continue;
                Undo.RecordObject(r, "웨더링 적용");
                w.swaps.Add(new BackgroundWeathering.Swap { renderer = r, original = mats });
                r.sharedMaterials = next;
                changed++;
            }
            EditorUtility.SetDirty(w);
            EditorSceneManager.MarkSceneDirty(w.gameObject.scene);
            AssetDatabase.SaveAssets();
            Debug.Log($"[웨더링] 렌더러 {changed}개에 적용 (재질 복사본 {w.materials.Count}개).");
        }

        private static Material GetWeathered(BackgroundWeathering w, Material original, Shader shader)
        {
            foreach (BackgroundWeathering.MaterialPair p in w.materials)
            {
                if (p.original == original && p.weathered != null) return p.weathered;
            }
            var copy = new Material(original) { name = original.name + "_쉐이더" };
            // 원본이 재질 변형(Material Variant)이면 셰이더를 못 바꾸므로 부모를 끊는다(값은 그대로 남는다).
            if (copy.isVariant) copy.parent = null;
            copy.shader = shader;
            string path = AssetDatabase.GenerateUniqueAssetPath($"{Folder}/Materials/{Sanitize(copy.name)}.mat");
            AssetDatabase.CreateAsset(copy, path);
            w.materials.Add(new BackgroundWeathering.MaterialPair { original = original, weathered = copy });
            return copy;
        }

        private static string Sanitize(string name)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            return name.Replace('#', '_');
        }

        public static void Revert(BackgroundWeathering w)
        {
            Undo.RecordObject(w, "웨더링 되돌리기");
            foreach (BackgroundWeathering.Swap s in w.swaps)
            {
                if (s.renderer == null) continue;
                Undo.RecordObject(s.renderer, "웨더링 되돌리기");
                s.renderer.sharedMaterials = s.original;
            }
            w.swaps.Clear();
            EditorUtility.SetDirty(w);
            EditorSceneManager.MarkSceneDirty(w.gameObject.scene);
        }

        // ───────── 구석 굽기 ─────────

        private static readonly Vector3[] Directions = BuildDirections();

        private static Vector3[] BuildDirections()
        {
            var list = new List<Vector3>();
            for (int x = -1; x <= 1; x++)
            for (int y = -1; y <= 1; y++)
            for (int z = -1; z <= 1; z++)
            {
                if (x == 0 && y == 0 && z == 0) continue;
                list.Add(new Vector3(x, y, z).normalized);
            }
            return list.ToArray(); // 26 방향
        }

        public static void BakeCavity(BackgroundWeathering w)
        {
            Bounds area = w.area;
            area.Expand(1f);
            Vector3Int dim = new Vector3Int(
                Mathf.CeilToInt(area.size.x / Voxel),
                Mathf.CeilToInt(area.size.y / Voxel),
                Mathf.CeilToInt(area.size.z / Voxel));

            // 광선이 맞을 임시 충돌체(구역의 정적 배경 메쉬만)
            var root = new GameObject("__WeatheringCavityColliders") { hideFlags = HideFlags.HideAndDontSave };
            int colliders = 0;
            try
            {
                foreach (MeshRenderer r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                {
                    if (r.gameObject.scene != w.gameObject.scene || !r.enabled) continue;
                    if (!area.Intersects(r.bounds)) continue;
                    if ((GameObjectUtility.GetStaticEditorFlags(r.gameObject) & StaticEditorFlags.ContributeGI) == 0) continue;
                    var mf = r.GetComponent<MeshFilter>();
                    if (mf == null || mf.sharedMesh == null) continue;
                    var go = new GameObject("c") { hideFlags = HideFlags.HideAndDontSave, layer = TempLayer };
                    go.transform.SetParent(root.transform, false);
                    go.transform.SetPositionAndRotation(r.transform.position, r.transform.rotation);
                    go.transform.localScale = r.transform.lossyScale;
                    go.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
                    colliders++;
                }
                Physics.SyncTransforms();

                var values = new byte[dim.x * dim.y * dim.z];
                int perSlab = dim.x * dim.z;
                int dirs = Directions.Length;
                var query = new QueryParameters(1 << TempLayer, false, QueryTriggerInteraction.Ignore, true);
                var commands = new NativeArray<RaycastCommand>(perSlab * dirs, Allocator.TempJob);
                var hits = new NativeArray<RaycastHit>(perSlab * dirs, Allocator.TempJob);
                try
                {
                    for (int y = 0; y < dim.y; y++)
                    {
                        if (EditorUtility.DisplayCancelableProgressBar("구석 굽기", $"높이 {y + 1}/{dim.y}", (float)y / dim.y))
                        {
                            Debug.LogWarning("[웨더링] 구석 굽기를 취소했어요.");
                            return;
                        }
                        int k = 0;
                        for (int z = 0; z < dim.z; z++)
                        for (int x = 0; x < dim.x; x++)
                        {
                            Vector3 p = area.min + new Vector3((x + 0.5f) * Voxel, (y + 0.5f) * Voxel, (z + 0.5f) * Voxel);
                            for (int d = 0; d < dirs; d++)
                            {
                                commands[k++] = new RaycastCommand(p, Directions[d], query, RayLength);
                            }
                        }
                        RaycastCommand.ScheduleBatch(commands, hits, 256, 1).Complete();
                        for (int i = 0; i < perSlab; i++)
                        {
                            int count = 0;
                            for (int d = 0; d < dirs; d++)
                            {
                                if (hits[i * dirs + d].colliderInstanceID != 0) count++;
                            }
                            int x = i % dim.x;
                            int z = i / dim.x;
                            values[x + dim.x * (y + dim.y * z)] = (byte)Mathf.RoundToInt(255f * count / dirs);
                        }
                    }
                }
                finally
                {
                    commands.Dispose();
                    hits.Dispose();
                    EditorUtility.ClearProgressBar();
                }

                var tex = new Texture3D(dim.x, dim.y, dim.z, TextureFormat.R8, false)
                {
                    name = "T_Weathering_Cavity",
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear,
                };
                tex.SetPixelData(values, 0);
                tex.Apply(false, false);

                string path = $"{Folder}/T_Weathering_Cavity.asset";
                Directory.CreateDirectory(Folder);
                var existing = AssetDatabase.LoadAssetAtPath<Texture3D>(path);
                if (existing != null)
                {
                    EditorUtility.CopySerialized(tex, existing);
                    tex = existing;
                }
                else
                {
                    AssetDatabase.CreateAsset(tex, path);
                }
                AssetDatabase.SaveAssets();

                Undo.RecordObject(w, "구석 굽기");
                w.cavity = tex;
                w.cavityMin = area.min;
                w.cavitySize = new Vector3(dim.x * Voxel, dim.y * Voxel, dim.z * Voxel);
                EditorUtility.SetDirty(w);
                EditorSceneManager.MarkSceneDirty(w.gameObject.scene);
                w.Push();
                Debug.Log($"[웨더링] 구석 굽기 완료: 충돌체 {colliders}개, 칸 {dim.x}×{dim.y}×{dim.z}, 광선 {(long)values.Length * dirs:N0}개.");
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }
    }
}
