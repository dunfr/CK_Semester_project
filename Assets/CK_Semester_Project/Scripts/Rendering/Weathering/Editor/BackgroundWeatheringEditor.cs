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
                "이 오브젝트를 끄면 전부 원래 모습이 돼요.\n" +
                "캡슐방은 '구역' 박스, 다른 실내 맵은 바닥·벽·천장 모듈만 바뀌어요(조명·파이프·문·기둥·소품은 그대로).\n" +
                "다른 실내 맵은 구역마다 재질이 따로라(이름_구역_쉐이더) 구역별로 따로 조절할 수 있어요.",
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
            EditorGUILayout.LabelField("다른 실내 맵 (바닥·벽·천장)", EditorStyles.boldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("바닥·벽·천장에 적용"))
                {
                    ApplyToParts(w);
                }
                using (new EditorGUI.DisabledScope(EditorApplication.isPlaying))
                {
                    if (GUILayout.Button(w.brickAtlas == null ? "구석 굽기 (몇 분)" : "구석 다시 굽기 (몇 분)"))
                    {
                        BakeBricks(w);
                    }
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
            return !m.HasProperty("_Surface") || m.GetFloat("_Surface") < 0.5f || IsOpaqueLookingTransparent(m); // 불투명만
        }

        /// <summary>반투명으로 설정만 돼 있고 실제로는 안 비치는 재질(알파 1, 텍스처 없음). 예: 엘리베이터 흰 벽.</summary>
        private static bool IsOpaqueLookingTransparent(Material m)
        {
            if (!m.HasProperty("_Surface") || m.GetFloat("_Surface") < 0.5f) return false;
            bool noMap = !m.HasProperty("_BaseMap") || m.GetTexture("_BaseMap") == null;
            bool solid = !m.HasProperty("_BaseColor") || m.GetColor("_BaseColor").a >= 0.999f;
            return noMap && solid;
        }

        private static void MakeOpaque(Material m)
        {
            m.SetFloat("_Surface", 0f);
            m.SetFloat("_Blend", 0f);
            m.SetFloat("_ZWrite", 1f);
            m.SetFloat("_SrcBlend", 1f);
            m.SetFloat("_DstBlend", 0f);
            if (m.HasProperty("_SrcBlendAlpha")) m.SetFloat("_SrcBlendAlpha", 1f);
            if (m.HasProperty("_DstBlendAlpha")) m.SetFloat("_DstBlendAlpha", 0f);
            m.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            m.DisableKeyword("_ALPHAMODULATE_ON");
            m.SetOverrideTag("RenderType", "Opaque");
            m.SetShaderPassEnabled("DepthOnly", true);
            m.SetShaderPassEnabled("ShadowCaster", true);
            m.renderQueue = -1;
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

        /// <summary>'부위 루트' 아래에서 이름이 '부위 이름'으로 시작하는 모듈의 렌더러와 그 구역. 제외 구역은 빠진다.</summary>
        public static List<KeyValuePair<MeshRenderer, string>> FindPartsWithZone(BackgroundWeathering w)
        {
            var markers = new List<Transform>();
            if (w.zoneMarkers != null) foreach (Transform m in w.zoneMarkers) markers.Add(m);
            var result = new List<KeyValuePair<MeshRenderer, string>>();
            foreach (BackgroundWeathering.PartRoot pr in w.partRoots)
            {
                if (pr == null || pr.root == null) continue;
                foreach (Transform module in pr.root)
                {
                    if (!pr.allModules && !MatchesPart(w, module.name) && !MatchesAny(pr.extraNames, module.name)) continue;
                    foreach (MeshRenderer r in module.GetComponentsInChildren<MeshRenderer>(true))
                    {
                        string zone = pr.zone;
                        foreach (BackgroundWeathering.ZoneArea za in w.zoneAreas)
                        {
                            if (za != null && !string.IsNullOrEmpty(za.zone) && za.area.Contains(r.bounds.center))
                            {
                                zone = za.zone;
                                break;
                            }
                        }
                        if (string.IsNullOrEmpty(zone))
                        {
                            float best = float.MaxValue;
                            Vector3 c = r.bounds.center;
                            foreach (Transform m in markers)
                            {
                                float d = (m.position - c).sqrMagnitude;
                                if (d < best)
                                {
                                    best = d;
                                    zone = m.name.Trim();
                                }
                            }
                        }
                        if (string.IsNullOrEmpty(zone)) zone = pr.root.name;
                        if (w.excludeZones.Contains(zone)) continue;
                        result.Add(new KeyValuePair<MeshRenderer, string>(r, zone));
                    }
                }
            }
            return result;
        }

        public static List<MeshRenderer> FindParts(BackgroundWeathering w)
        {
            var result = new List<MeshRenderer>();
            foreach (var kv in FindPartsWithZone(w)) result.Add(kv.Key);
            return result;
        }

        private static bool MatchesAny(List<string> names, string name)
        {
            if (names == null) return false;
            foreach (string part in names)
            {
                if (!string.IsNullOrEmpty(part) && name.StartsWith(part, System.StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        private static bool MatchesPart(BackgroundWeathering w, string name)
        {
            foreach (string part in w.partNames)
            {
                if (!string.IsNullOrEmpty(part) && name.StartsWith(part, System.StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        public static void ApplyToParts(BackgroundWeathering w)
        {
            Shader shader = Shader.Find(ShaderName);
            if (shader == null)
            {
                Debug.LogError($"[웨더링] 셰이더 '{ShaderName}' 를 찾지 못했어요.");
                return;
            }
            Directory.CreateDirectory(Path.Combine(Folder, "Materials"));

            Undo.RecordObject(w, "웨더링 적용 (바닥·벽·천장)");
            var already = new HashSet<Renderer>();
            foreach (BackgroundWeathering.Swap s in w.swaps) if (s.renderer != null) already.Add(s.renderer);

            int changed = 0, skipped = 0;
            var zones = new SortedDictionary<string, int>();
            foreach (var kv in FindPartsWithZone(w))
            {
                MeshRenderer r = kv.Key;
                if (already.Contains(r)) continue;
                Material[] mats = r.sharedMaterials;
                bool any = false;
                var next = new Material[mats.Length];
                for (int i = 0; i < mats.Length; i++)
                {
                    next[i] = mats[i];
                    if (!IsWeatherable(mats[i])) continue;
                    next[i] = GetWeathered(w, mats[i], shader, kv.Value);
                    any = true;
                }
                if (!any)
                {
                    skipped++;
                    continue;
                }
                Undo.RecordObject(r, "웨더링 적용 (바닥·벽·천장)");
                w.swaps.Add(new BackgroundWeathering.Swap { renderer = r, original = mats });
                r.sharedMaterials = next;
                changed++;
                zones[kv.Value] = (zones.TryGetValue(kv.Value, out int n) ? n : 0) + 1;
            }
            int anchored = AnchorMovingParts(w);
            EditorUtility.SetDirty(w);
            EditorSceneManager.MarkSceneDirty(w.gameObject.scene);
            AssetDatabase.SaveAssets();
            if (anchored > 0) Debug.Log($"[웨더링] 움직이는 부품 {anchored}개에 '웨더링 고정'을 붙였어요(지금 위치를 제자리로).");
            var detail = new System.Text.StringBuilder();
            foreach (var z in zones) detail.Append($"{z.Key} {z.Value}, ");
            Debug.Log($"[웨더링] 바닥·벽·천장 렌더러 {changed}개에 적용 ({detail}), URP Lit 이 아니라 건너뜀 {skipped}개 (재질 복사본 {w.materials.Count}개).");
        }

        /// <summary>바뀐 렌더러 중 움직이는 부품(목록 + LevelDoor 문짝)에 WeatheringAnchor 를 붙인다.</summary>
        private static int AnchorMovingParts(BackgroundWeathering w)
        {
            var moving = new List<Transform>();
            foreach (Transform t in w.movingParts) if (t != null) moving.Add(t);
            foreach (MonoBehaviour mb in Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (mb == null || mb.GetType().Name != "LevelDoor" || mb.gameObject.scene != w.gameObject.scene) continue;
                var so = new SerializedObject(mb);
                SerializedProperty panel = so.FindProperty("_panel");
                if (panel != null && panel.objectReferenceValue is Transform pt) moving.Add(pt);
                SerializedProperty sinking = so.FindProperty("_sinkingParts");
                if (sinking != null && sinking.isArray)
                {
                    for (int i = 0; i < sinking.arraySize; i++)
                    {
                        if (sinking.GetArrayElementAtIndex(i).objectReferenceValue is Transform st) moving.Add(st);
                    }
                }
            }

            int count = 0;
            foreach (BackgroundWeathering.Swap s in w.swaps)
            {
                if (s.renderer == null) continue;
                bool isMoving = false;
                foreach (Transform m in moving)
                {
                    if (s.renderer.transform.IsChildOf(m))
                    {
                        isMoving = true;
                        break;
                    }
                }
                if (!isMoving) continue;
                var anchor = s.renderer.GetComponent<WeatheringAnchor>();
                if (anchor == null)
                {
                    anchor = Undo.AddComponent<WeatheringAnchor>(s.renderer.gameObject);
                    anchor.restPosition = s.renderer.transform.position;
                    anchor.Apply();
                    EditorUtility.SetDirty(anchor);
                    count++;
                }
            }
            return count;
        }

        private static readonly string[] WeatherProps =
        {
            "_WeatherStrength", "_WeatherTint", "_WeatherMacro", "_WeatherGrime", "_WeatherCavity", "_WeatherBase",
            "_WeatherSmoothLoss", "_WeatherMacroSmooth", "_WeatherScratch", "_WeatherCavityShadow",
            "_WeatherMacroTile", "_WeatherFineTile", "_WeatherBaseHeight",
        };


        /// <summary>
        /// 새 복사본은 캡슐방에서 맞춘 웨더링 값을 물려받는다: 같은 원본의 캡슐방 복사본,
        /// 없으면 이름이 같은 계열(예: "mod texture_01 1" → "mod texture_01")의 캡슐방 복사본.
        /// </summary>
        private static void CopyWeatherFromSibling(BackgroundWeathering w, Material original, Material copy)
        {
            string family = System.Text.RegularExpressions.Regex.Replace(original.name, @"( \d+)+$", "");
            Material source = null;
            foreach (BackgroundWeathering.MaterialPair p in w.materials)
            {
                if (p.original == null || p.weathered == null || !string.IsNullOrEmpty(p.zone)) continue;
                if (p.original == original)
                {
                    source = p.weathered;
                    break;
                }
                if (source == null && p.original.name == family) source = p.weathered;
            }
            if (source == null) return;
            foreach (string prop in WeatherProps)
            {
                if (!source.HasProperty(prop) || !copy.HasProperty(prop)) continue;
                if (prop == "_WeatherTint") copy.SetColor(prop, source.GetColor(prop));
                else copy.SetFloat(prop, source.GetFloat(prop));
            }
        }

        /// <summary>구역마다 따로인 웨더링 복사본. zone 이 비면 캡슐방(1구역)용 "이름_쉐이더", 아니면 "이름_구역_쉐이더".</summary>
        private static Material GetWeathered(BackgroundWeathering w, Material original, Shader shader, string zone = "")
        {
            zone = zone ?? "";
            foreach (BackgroundWeathering.MaterialPair p in w.materials)
            {
                if (p.original == original && p.weathered != null && (p.zone ?? "") == zone) return p.weathered;
            }
            string suffix = zone.Length == 0 ? "_쉐이더" : $"_{zone}_쉐이더";
            var copy = new Material(original) { name = original.name + suffix };
            // 원본이 재질 변형(Material Variant)이면 셰이더를 못 바꾸므로 부모를 끊는다(값은 그대로 남는다).
            if (copy.isVariant) copy.parent = null;
            copy.shader = shader;
            if (IsOpaqueLookingTransparent(original)) MakeOpaque(copy);
            CopyWeatherFromSibling(w, original, copy);
            string path = AssetDatabase.GenerateUniqueAssetPath($"{Folder}/Materials/{Sanitize(copy.name)}.mat");
            AssetDatabase.CreateAsset(copy, path);
            w.materials.Add(new BackgroundWeathering.MaterialPair { original = original, weathered = copy, zone = zone });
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
                var anchor = s.renderer.GetComponent<WeatheringAnchor>();
                if (anchor != null) Undo.DestroyObjectImmediate(anchor);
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

        // ───────── 다른 실내 맵 구석 굽기 (블록) ─────────
        // 맵 전체를 고운 3D 텍스처 한 장으로 구우면 너무 크다. 그래서
        //   1) 공간을 블록(칸 brickInner 개 = 약 4 m)으로 나누고, 바닥·벽·천장이 닿는 블록만 남긴다.
        //   2) 남은 블록마다 칸별 막힘 정도를 광선으로 재서 블록 묶음 텍스처에 모은다(테두리 1칸 포함, 이음매 없게).
        //   3) 색인 텍스처(칸마다 블록 번호 + 그 자리 바닥 높이)를 만든다.

        private const int PartLayer = 30;

        public static void BakeBricks(BackgroundWeathering w)
        {
            List<MeshRenderer> parts = FindParts(w);
            if (parts.Count == 0)
            {
                Debug.LogWarning("[웨더링] 바닥·벽·천장 모듈을 못 찾았어요. '부위 루트'를 확인해 주세요.");
                return;
            }
            float voxel = Mathf.Max(0.05f, w.brickVoxel);
            int inner = Mathf.Max(2, w.brickInner);
            int padded = inner + 2;
            float brick = voxel * inner;
            const float Margin = 0.6f;

            var partSet = new HashSet<MeshRenderer>(parts);
            Bounds all = parts[0].bounds;
            foreach (MeshRenderer r in parts) all.Encapsulate(r.bounds);
            all.Expand(2f);

            var root = new GameObject("__WeatheringBrickColliders") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                // 충돌체: 바닥·벽·천장 = PartLayer, 그 밖 정적 배경(기둥·파이프·소품 등) = TempLayer
                int colliders = 0;
                foreach (MeshRenderer r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                {
                    if (r.gameObject.scene != w.gameObject.scene || !r.enabled) continue;
                    bool isPart = partSet.Contains(r);
                    if (!isPart)
                    {
                        if (!all.Intersects(r.bounds)) continue;
                        if ((GameObjectUtility.GetStaticEditorFlags(r.gameObject) & StaticEditorFlags.ContributeGI) == 0) continue;
                    }
                    var mf = r.GetComponent<MeshFilter>();
                    if (mf == null || mf.sharedMesh == null) continue;
                    var go = new GameObject("c") { hideFlags = HideFlags.HideAndDontSave, layer = isPart ? PartLayer : TempLayer };
                    go.transform.SetParent(root.transform, false);
                    go.transform.SetPositionAndRotation(r.transform.position, r.transform.rotation);
                    go.transform.localScale = r.transform.lossyScale;
                    go.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
                    colliders++;
                }
                Physics.SyncTransforms();

                // 1) 표면이 닿는 블록
                var cells = new HashSet<Vector3Int>();
                foreach (MeshRenderer r in parts)
                {
                    Bounds b = r.bounds;
                    b.Expand(Margin * 2f);
                    Vector3Int a = Vector3Int.FloorToInt(b.min / brick);
                    Vector3Int z = Vector3Int.FloorToInt(b.max / brick);
                    for (int x = a.x; x <= z.x; x++)
                    for (int y = a.y; y <= z.y; y++)
                    for (int k = a.z; k <= z.z; k++)
                    {
                        cells.Add(new Vector3Int(x, y, k));
                    }
                }
                var bricks = new List<Vector3Int>();
                Vector3 half = Vector3.one * (brick * 0.5f + Margin);
                foreach (Vector3Int c in cells)
                {
                    Vector3 center = ((Vector3)c + Vector3.one * 0.5f) * brick;
                    if (Physics.CheckBox(center, half, Quaternion.identity, 1 << PartLayer, QueryTriggerInteraction.Ignore))
                    {
                        bricks.Add(c);
                    }
                }
                if (bricks.Count == 0)
                {
                    Debug.LogWarning("[웨더링] 구울 블록이 없어요.");
                    return;
                }
                Vector3Int cmin = bricks[0], cmax = bricks[0];
                foreach (Vector3Int c in bricks)
                {
                    cmin = Vector3Int.Min(cmin, c);
                    cmax = Vector3Int.Max(cmax, c);
                }
                Vector3Int dims = cmax - cmin + Vector3Int.one;

                // 블록 묶음 텍스처 배치 (2048 한도 안)
                int maxPerAxis = 2048 / padded;
                int nx = Mathf.Min(maxPerAxis, Mathf.CeilToInt(Mathf.Pow(bricks.Count, 1f / 3f)));
                int ny = Mathf.Min(maxPerAxis, Mathf.CeilToInt(Mathf.Sqrt(bricks.Count / (float)nx)));
                int nz = Mathf.CeilToInt(bricks.Count / (float)(nx * ny));
                if (nz > maxPerAxis)
                {
                    Debug.LogError($"[웨더링] 블록이 너무 많아요({bricks.Count}). '구석 칸 크기'를 키워 주세요.");
                    return;
                }
                int ax = nx * padded, ay = ny * padded, az = nz * padded;
                var atlas = new byte[ax * ay * az];

                // 3) 색인: 블록 번호 + 바닥 높이
                var index = new Color[dims.x * dims.y * dims.z];
                for (int i = 0; i < index.Length; i++) index[i] = new Color(-1f, -1f, -1f, -10000f);

                // 2) 블록마다 칸 막힘
                int perBrick = padded * padded * padded;
                int dirs = Directions.Length;
                int batchBricks = 16;
                var query = new QueryParameters((1 << TempLayer) | (1 << PartLayer), false, QueryTriggerInteraction.Ignore, true);
                var commands = new NativeArray<RaycastCommand>(perBrick * dirs * batchBricks, Allocator.TempJob);
                var hits = new NativeArray<RaycastHit>(perBrick * dirs * batchBricks, Allocator.TempJob);
                var floorQuery = new QueryParameters(1 << PartLayer, false, QueryTriggerInteraction.Ignore, false);
                var floorCmd = new NativeArray<RaycastCommand>(5, Allocator.TempJob);
                var floorHit = new NativeArray<RaycastHit>(5 * 4, Allocator.TempJob);
                var watch = System.Diagnostics.Stopwatch.StartNew();
                try
                {
                    for (int start = 0; start < bricks.Count; start += batchBricks)
                    {
                        int count = Mathf.Min(batchBricks, bricks.Count - start);
                        string eta = start > 0 ? $", 남은 시간 약 {watch.Elapsed.TotalSeconds / start * (bricks.Count - start) / 60.0:F1}분" : "";
                        if (EditorUtility.DisplayCancelableProgressBar("구석 굽기 (다른 실내 맵)", $"블록 {start + 1}/{bricks.Count}{eta}", (float)start / bricks.Count))
                        {
                            Debug.LogWarning("[웨더링] 구석 굽기를 취소했어요. 이전 데이터는 그대로예요.");
                            return;
                        }
                        int k = 0;
                        for (int b = 0; b < count; b++)
                        {
                            Vector3 origin = (Vector3)bricks[start + b] * brick;
                            for (int z = 0; z < padded; z++)
                            for (int y = 0; y < padded; y++)
                            for (int x = 0; x < padded; x++)
                            {
                                Vector3 p = origin + new Vector3((x - 0.5f) * voxel, (y - 0.5f) * voxel, (z - 0.5f) * voxel);
                                for (int d = 0; d < dirs; d++)
                                {
                                    commands[k++] = new RaycastCommand(p, Directions[d], query, RayLength);
                                }
                            }
                        }
                        RaycastCommand.ScheduleBatch(commands.GetSubArray(0, k), hits.GetSubArray(0, k), 256, 1).Complete();

                        for (int b = 0; b < count; b++)
                        {
                            int id = start + b;
                            int bx = id % nx, by = (id / nx) % ny, bz = id / (nx * ny);
                            int o = b * perBrick * dirs;
                            int v = 0;
                            for (int z = 0; z < padded; z++)
                            for (int y = 0; y < padded; y++)
                            for (int x = 0; x < padded; x++, v++)
                            {
                                int hit = 0;
                                for (int d = 0; d < dirs; d++)
                                {
                                    if (hits[o + v * dirs + d].colliderInstanceID != 0) hit++;
                                }
                                int tx = bx * padded + x, ty = by * padded + y, tz = bz * padded + z;
                                atlas[tx + ax * (ty + ay * tz)] = (byte)Mathf.RoundToInt(255f * hit / dirs);
                            }

                            // 바닥 높이: 블록 윗면에서 아래로 다섯 줄, 위를 보는 바닥·벽·천장 면 중 가운데 값
                            Vector3Int c = bricks[id];
                            Vector3 top = new Vector3((c.x + 0.5f) * brick, (c.y + 1f) * brick - 0.01f, (c.z + 0.5f) * brick);
                            float q = brick * 0.3f;
                            Vector3[] offs = { Vector3.zero, new Vector3(q, 0, q), new Vector3(-q, 0, q), new Vector3(q, 0, -q), new Vector3(-q, 0, -q) };
                            for (int f = 0; f < 5; f++)
                            {
                                floorCmd[f] = new RaycastCommand(top + offs[f], Vector3.down, floorQuery, brick + 30f);
                            }
                            RaycastCommand.ScheduleBatch(floorCmd, floorHit, 1, 4).Complete();
                            var ys = new List<float>();
                            for (int f = 0; f < 5; f++)
                            {
                                // 여러 맞은 곳 중 위를 보는 면에서 가장 높은 것 = 가장 가까운 바닥
                                float best = float.NegativeInfinity;
                                for (int h = 0; h < 4; h++)
                                {
                                    RaycastHit rh = floorHit[f * 4 + h];
                                    if (rh.colliderInstanceID == 0) continue;
                                    if (rh.normal.y > 0.7f && rh.point.y > best) best = rh.point.y;
                                }
                                if (!float.IsNegativeInfinity(best)) ys.Add(best);
                            }
                            float floorY = -10000f;
                            if (ys.Count > 0)
                            {
                                ys.Sort();
                                floorY = ys[ys.Count / 2];
                            }
                            Vector3Int ic = c - cmin;
                            index[ic.x + dims.x * (ic.y + dims.y * ic.z)] = new Color(bx, by, bz, floorY);
                        }
                    }
                }
                finally
                {
                    commands.Dispose();
                    hits.Dispose();
                    floorCmd.Dispose();
                    floorHit.Dispose();
                    EditorUtility.ClearProgressBar();
                }

                var atlasTex = new Texture3D(ax, ay, az, TextureFormat.R8, false)
                {
                    name = "T_Weathering_Bricks",
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear,
                };
                atlasTex.SetPixelData(atlas, 0);
                atlasTex.Apply(false, false);

                var indexTex = new Texture3D(dims.x, dims.y, dims.z, TextureFormat.RGBAHalf, false)
                {
                    name = "T_Weathering_BrickIndex",
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Point,
                };
                indexTex.SetPixels(index);
                indexTex.Apply(false, false);

                atlasTex = SaveTexture3D(atlasTex, $"{Folder}/T_Weathering_Bricks.asset");
                indexTex = SaveTexture3D(indexTex, $"{Folder}/T_Weathering_BrickIndex.asset");
                AssetDatabase.SaveAssets();

                Undo.RecordObject(w, "구석 굽기 (다른 실내 맵)");
                w.brickAtlas = atlasTex;
                w.brickIndex = indexTex;
                w.brickMin = (Vector3)cmin * brick;
                w.brickDims = dims;
                w.brickVoxel = voxel;
                w.brickInner = inner;
                EditorUtility.SetDirty(w);
                EditorSceneManager.MarkSceneDirty(w.gameObject.scene);
                w.Push();
                Debug.Log($"[웨더링] 다른 실내 맵 구석 굽기 완료: 블록 {bricks.Count}개, 묶음 {ax}×{ay}×{az} ({atlas.Length / 1048576f:F1} MB), 색인 {dims.x}×{dims.y}×{dims.z}, 충돌체 {colliders}개, {watch.Elapsed.TotalSeconds:F0}초.");
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        private static Texture3D SaveTexture3D(Texture3D tex, string path)
        {
            Directory.CreateDirectory(Folder);
            var existing = AssetDatabase.LoadAssetAtPath<Texture3D>(path);
            if (existing != null)
            {
                EditorUtility.CopySerialized(tex, existing);
                Object.DestroyImmediate(tex);
                return existing;
            }
            AssetDatabase.CreateAsset(tex, path);
            return tex;
        }
    }
}
