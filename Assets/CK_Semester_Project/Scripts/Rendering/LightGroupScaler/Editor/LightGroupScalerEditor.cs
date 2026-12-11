using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace CK.SemesterProject.Rendering.Editor
{
    /// <summary>
    /// 조명 일괄 조정 인스펙터. 모든 조명의 밝기·범위를 "같은 비율"로 바꾼다(같은 값으로 맞추지 않는다).
    /// 예) 밝기 배율 1.2 → 밝기 3 인 조명은 3.6, 밝기 10 인 조명은 12.
    /// </summary>
    [CustomEditor(typeof(LightGroupScaler))]
    public sealed class LightGroupScalerEditor : UnityEditor.Editor
    {
        private const float Eps = 0.0005f;
        private const string FogTypeName = "BattleFog";

        private bool _showList;
        private bool _showAdvanced;
        private Vector2 _scroll;

        private LightGroupScaler Scaler => (LightGroupScaler)target;

        private void OnEnable()
        {
            if (Scaler != null && Scaler.lights.Count == 0)
            {
                Gather(Scaler);
            }
        }

        public override void OnInspectorGUI()
        {
            LightGroupScaler s = Scaler;
            bool battle = s.kind == LightGroupKind.Battle;

            EditorGUILayout.HelpBox(
                (battle ? "전투 구역 조명" : "전투 구역을 뺀 필드 조명") +
                "의 밝기, 범위, 반사광 세기(Indirect Multiplier)를 같은 비율로 한꺼번에 바꿔요.\n" +
                "조명마다 원래 값에 배율을 곱해요. 배율 1.2 → 밝기 3 은 3.6, 밝기 10 은 12.\n" +
                "배율을 1 로 돌리면 원래 값으로 돌아와요.",
                MessageType.None);

            if (EditorApplication.isPlaying)
            {
                EditorGUILayout.HelpBox("플레이 중에 바꾼 값은 플레이를 끝내면 되돌아가요. 확인만 하고, 정할 때는 플레이를 끈 상태에서 바꾸세요.", MessageType.Warning);
            }

            DrawTargets(s);
            EditorGUILayout.Space(6);
            DrawScales(s);

            if (battle)
            {
                EditorGUILayout.Space(10);
                DrawFog(s);
            }

            EditorGUILayout.Space(10);
            DrawBakeNotice(s);

            EditorGUILayout.Space(6);
            DrawAdvanced(s);
        }

        // ───────── 대상 ─────────

        private void DrawTargets(LightGroupScaler s)
        {
            int missing = 0;
            int mixed = 0;
            foreach (LightGroupScaler.Entry e in s.lights)
            {
                if (e.light == null) { missing++; continue; }
                if (e.light.lightmapBakeType != LightmapBakeType.Realtime) mixed++;
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField($"대상 조명 {s.lights.Count - missing}개", EditorStyles.boldLabel);
                if (GUILayout.Button("대상 다시 찾기", GUILayout.Width(110)))
                {
                    Gather(s);
                }
            }
            if (missing > 0)
            {
                EditorGUILayout.HelpBox($"지워진 조명 {missing}개가 목록에 남아 있어요. '대상 다시 찾기'를 누르면 정리돼요.", MessageType.Info);
            }

            _showList = EditorGUILayout.Foldout(_showList, "목록 보기 (현재 밝기 / 범위 / 반사광)", true);
            if (_showList)
            {
                _scroll = EditorGUILayout.BeginScrollView(_scroll, GUILayout.MaxHeight(220));
                using (new EditorGUI.DisabledScope(true))
                {
                    foreach (LightGroupScaler.Entry e in s.lights)
                    {
                        if (e.light == null) continue;
                        using (new EditorGUILayout.HorizontalScope())
                        {
                            EditorGUILayout.ObjectField(e.light, typeof(Light), true);
                            string range = e.light.type == LightType.Directional ? "-" : e.light.range.ToString("0.##");
                            EditorGUILayout.LabelField($"{e.light.intensity:0.##} / {range} / {e.light.bounceIntensity:0.##}", GUILayout.Width(120));
                        }
                    }
                }
                EditorGUILayout.EndScrollView();
            }
        }

        // ───────── 배율 ─────────

        private void DrawScales(LightGroupScaler s)
        {
            EditorGUILayout.LabelField("배율", EditorStyles.boldLabel);

            EditorGUI.BeginChangeCheck();
            float intensity = EditorGUILayout.Slider(new GUIContent("밝기 배율", "각 조명의 원래 밝기에 곱해요."), s.intensityScale, 0f, 3f);
            float range = EditorGUILayout.Slider(new GUIContent("범위 배율", "각 조명의 원래 범위(Range)에 곱해요."), s.rangeScale, 0.1f, 3f);
            float indirect = EditorGUILayout.Slider(new GUIContent("반사광 배율", "각 조명의 원래 Indirect Multiplier 에 곱해요. Mixed/Baked 조명의 반사광(APV)에만 쓰여서, 바꾼 뒤 반사광을 다시 구워야 보여요."), s.indirectScale, 0f, 3f);
            if (EditorGUI.EndChangeCheck())
            {
                ApplyLights(s, intensity, range, indirect);
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent("배율 1로 되돌리기", "모든 조명을 원래 값으로 되돌려요.")))
                {
                    ApplyLights(s, 1f, 1f, 1f);
                }
                if (GUILayout.Button(new GUIContent("지금 값을 원래 값으로", "지금 밝기·범위·반사광을 새 기준(배율 1)으로 삼아요. 되돌리기는 이 값으로 돌아와요.")))
                {
                    Undo.RecordObject(s, "조명 기준 확정");
                    SyncManualEdits(s);
                    foreach (LightGroupScaler.Entry e in s.lights)
                    {
                        if (e.light == null) continue;
                        e.baseIntensity = e.light.intensity;
                        e.baseRange = e.light.range;
                        e.baseIndirect = e.light.bounceIntensity;
                        e.hasBaseIndirect = true;
                    }
                    s.intensityScale = 1f;
                    s.rangeScale = 1f;
                    s.indirectScale = 1f;
                    EditorUtility.SetDirty(s);
                }
            }
        }

        private static void ApplyLights(LightGroupScaler s, float intensityScale, float rangeScale, float indirectScale)
        {
            SyncManualEdits(s);

            var objects = new List<Object> { s };
            foreach (LightGroupScaler.Entry e in s.lights)
            {
                if (e.light != null) objects.Add(e.light);
            }
            Undo.RecordObjects(objects.ToArray(), "조명 일괄 조정");

            s.intensityScale = intensityScale;
            s.rangeScale = rangeScale;
            s.indirectScale = indirectScale;
            foreach (LightGroupScaler.Entry e in s.lights)
            {
                if (e.light == null) continue;
                e.light.intensity = e.baseIntensity * intensityScale;
                if (e.light.type != LightType.Directional)
                {
                    e.light.range = e.baseRange * rangeScale;
                }
                e.light.bounceIntensity = e.baseIndirect * indirectScale;
                EditorUtility.SetDirty(e.light);
            }
            EditorUtility.SetDirty(s);
        }

        /// <summary>
        /// 누군가 조명을 직접 고쳤으면(지금 값 ≠ 기준 × 배율), 그 값을 살리도록 기준을 다시 계산한다.
        /// 그래야 배율을 움직일 때 손으로 고친 값이 덮어써지지 않는다.
        /// </summary>
        private static void SyncManualEdits(LightGroupScaler s)
        {
            foreach (LightGroupScaler.Entry e in s.lights)
            {
                if (e.light == null) continue;
                if (s.intensityScale > Eps && Mathf.Abs(e.light.intensity - e.baseIntensity * s.intensityScale) > Eps)
                {
                    e.baseIntensity = e.light.intensity / s.intensityScale;
                }
                if (e.light.type != LightType.Directional && s.rangeScale > Eps &&
                    Mathf.Abs(e.light.range - e.baseRange * s.rangeScale) > Eps)
                {
                    e.baseRange = e.light.range / s.rangeScale;
                }
                // 반사광 배율이 생기기 전에 저장된 항목은 지금 값을 기준으로 채운다.
                if (!e.hasBaseIndirect)
                {
                    e.baseIndirect = s.indirectScale > Eps ? e.light.bounceIntensity / s.indirectScale : e.light.bounceIntensity;
                    e.hasBaseIndirect = true;
                }
                else if (s.indirectScale > Eps && Mathf.Abs(e.light.bounceIntensity - e.baseIndirect * s.indirectScale) > Eps)
                {
                    e.baseIndirect = e.light.bounceIntensity / s.indirectScale;
                }
            }
        }

        // ───────── 대상 찾기 ─────────

        private static void Gather(LightGroupScaler s)
        {
            Undo.RecordObject(s, "조명 대상 다시 찾기");
            SyncManualEdits(s);

            var keep = new Dictionary<Light, LightGroupScaler.Entry>();
            foreach (LightGroupScaler.Entry e in s.lights)
            {
                if (e.light != null && !keep.ContainsKey(e.light)) keep.Add(e.light, e);
            }

            var result = new List<LightGroupScaler.Entry>();
            foreach (Light light in Object.FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (light.gameObject.scene != s.gameObject.scene) continue;
                if (light.type == LightType.Directional && !s.includeDirectional) continue;
                if (light.type != LightType.Directional && light.type != LightType.Point && light.type != LightType.Spot) continue;
                if (!s.includeInactive && !(light.enabled && light.gameObject.activeInHierarchy)) continue;
                if (!s.InGroup(light)) continue;

                if (keep.TryGetValue(light, out LightGroupScaler.Entry old))
                {
                    result.Add(old);
                }
                else
                {
                    // 새로 들어온 조명은 지금 값을 유지하도록 기준을 역산한다.
                    result.Add(new LightGroupScaler.Entry
                    {
                        light = light,
                        baseIntensity = s.intensityScale > Eps ? light.intensity / s.intensityScale : light.intensity,
                        baseRange = s.rangeScale > Eps ? light.range / s.rangeScale : light.range,
                        baseIndirect = s.indirectScale > Eps ? light.bounceIntensity / s.indirectScale : light.bounceIntensity,
                        hasBaseIndirect = true,
                    });
                }
            }
            result.Sort((a, b) => string.CompareOrdinal(a.light.name, b.light.name));
            s.lights = result;

            if (s.kind == LightGroupKind.Battle)
            {
                FindFog(s);
            }
            EditorUtility.SetDirty(s);
        }

        // ───────── 전투 안개 ─────────

        private static void FindFog(LightGroupScaler s)
        {
            if (s.fog != null) return;
            foreach (MonoBehaviour mb in Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (mb != null && mb.GetType().Name == FogTypeName && mb.gameObject.scene == s.gameObject.scene)
                {
                    s.fog = mb;
                    var so = new SerializedObject(mb);
                    s.baseFogStart = so.FindProperty("_startDistance").floatValue / Mathf.Max(Eps, s.fogDistanceScale);
                    s.baseFogEnd = so.FindProperty("_endDistance").floatValue / Mathf.Max(Eps, s.fogDistanceScale);
                    return;
                }
            }
        }

        private void DrawFog(LightGroupScaler s)
        {
            EditorGUILayout.LabelField("전투 안개", EditorStyles.boldLabel);
            if (s.fog == null)
            {
                FindFog(s);
            }
            if (s.fog == null)
            {
                EditorGUILayout.HelpBox("이 씬에는 전투 안개(BattleFog)가 없어요. 지금은 feat/Prototype-demo 에만 있어서, 그 브랜치와 합쳐지면 여기서 자동으로 잡혀요.", MessageType.Info);
                return;
            }

            var so = new SerializedObject(s.fog);
            SerializedProperty color = so.FindProperty("_fogColor");
            SerializedProperty start = so.FindProperty("_startDistance");
            SerializedProperty end = so.FindProperty("_endDistance");
            if (color == null || start == null || end == null)
            {
                EditorGUILayout.HelpBox("BattleFog 의 필드 이름이 바뀌어서 읽을 수 없어요.", MessageType.Warning);
                return;
            }

            // 안개 거리를 직접 고쳤으면 그 값을 기준으로 삼는다.
            if (s.fogDistanceScale > Eps)
            {
                if (Mathf.Abs(start.floatValue - s.baseFogStart * s.fogDistanceScale) > Eps) s.baseFogStart = start.floatValue / s.fogDistanceScale;
                if (Mathf.Abs(end.floatValue - s.baseFogEnd * s.fogDistanceScale) > Eps) s.baseFogEnd = end.floatValue / s.fogDistanceScale;
            }

            EditorGUI.BeginChangeCheck();
            float scale = EditorGUILayout.Slider(new GUIContent("안개 거리 배율", "안개 시작·끝 거리에 같은 비율로 곱해요. 작을수록 안개가 가까이 와요."), s.fogDistanceScale, 0.1f, 3f);
            Color newColor = EditorGUILayout.ColorField(new GUIContent("안개 색"), color.colorValue);
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObjects(new Object[] { s, s.fog }, "전투 안개 조정");
                s.fogDistanceScale = scale;
                start.floatValue = s.baseFogStart * scale;
                end.floatValue = s.baseFogEnd * scale;
                color.colorValue = newColor;
                so.ApplyModifiedProperties();
                EditorUtility.SetDirty(s);
            }
            EditorGUILayout.LabelField(" ", $"시작 {start.floatValue:0.#} m · 끝 {end.floatValue:0.#} m (원래 {s.baseFogStart:0.#} · {s.baseFogEnd:0.#})", EditorStyles.miniLabel);
            EditorGUILayout.HelpBox("안개는 전투 중에만 보여요. 플레이에서 전투에 들어간 뒤 바꾸면 바로 보이지만, 플레이 중 변경은 끝나면 되돌아가요.", MessageType.None);
        }

        // ───────── 반사광 ─────────

        private static void DrawBakeNotice(LightGroupScaler s)
        {
            int baked = 0;
            foreach (LightGroupScaler.Entry e in s.lights)
            {
                if (e.light != null && e.light.lightmapBakeType != LightmapBakeType.Realtime) baked++;
            }
            if (baked == 0) return;

            EditorGUILayout.HelpBox($"이 중 {baked}개는 Mixed/Baked 조명이라 반사광(APV)이 구워져 있어요. 밝기·범위·반사광 배율을 바꾼 뒤 반사광을 다시 구워야 반사광에도 반영돼요(직접광은 바로 바뀌어요).", MessageType.Info);
            using (new EditorGUI.DisabledScope(Lightmapping.isRunning || EditorApplication.isPlaying))
            {
                if (GUILayout.Button(Lightmapping.isRunning ? "반사광 굽는 중..." : "반사광 다시 굽기 (약 10분)"))
                {
                    if (EditorUtility.DisplayDialog("반사광 다시 굽기", "씬을 저장하고 APV 반사광을 다시 구워요. 10분쯤 걸리고, 그동안 에디터가 느려질 수 있어요.", "굽기", "취소"))
                    {
                        UnityEditor.SceneManagement.EditorSceneManager.SaveScene(s.gameObject.scene);
                        Lightmapping.BakeAsync();
                    }
                }
            }
        }

        // ───────── 고급 ─────────

        private void DrawAdvanced(LightGroupScaler s)
        {
            _showAdvanced = EditorGUILayout.Foldout(_showAdvanced, "고급 (대상 고르는 기준)", true);
            if (!_showAdvanced) return;

            EditorGUI.BeginChangeCheck();
            bool dir = EditorGUILayout.Toggle(new GUIContent("방향광 포함", "Directional 조명도 밝기 배율을 받게 해요. 캐릭터 주광은 플레이 중 RoomKeyLightDirector 가 바꿔서 기본은 빼요."), s.includeDirectional);
            bool inactive = EditorGUILayout.Toggle(new GUIContent("꺼진 조명 포함"), s.includeInactive);
            float minX = EditorGUILayout.FloatField(new GUIContent("전투 구역 시작 x", "이 값보다 x 가 큰 조명을 전투 조명으로 봐요. 두 도구가 같은 값을 써야 겹치지 않아요."), s.battleMinX);
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(s, "조명 대상 기준 변경");
                s.includeDirectional = dir;
                s.includeInactive = inactive;
                bool xChanged = !Mathf.Approximately(minX, s.battleMinX);
                s.battleMinX = minX;
                if (xChanged)
                {
                    // 필드·전투 도구가 같은 경계를 쓰도록 맞춘다.
                    foreach (LightGroupScaler other in Object.FindObjectsByType<LightGroupScaler>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    {
                        if (other == s || other.gameObject.scene != s.gameObject.scene) continue;
                        Undo.RecordObject(other, "조명 대상 기준 변경");
                        other.battleMinX = minX;
                        Gather(other);
                    }
                }
                Gather(s);
            }
        }
    }
}
