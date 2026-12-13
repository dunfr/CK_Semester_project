using CK.SemesterProject.Prototype;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.Timeline;
using UnityEngine;

namespace CK.SemesterProject.EditorTools
{
    public sealed partial class SonaVfxEditorWindow
    {
        private readonly ParticleSystem[] _bloodLayers = new ParticleSystem[6];
        private static readonly string[] LayerNames = {
            "PS_Blood_LargeDroplets", "PS_Blood_MediumDroplets", "PS_Blood_MicroSplatter",
            "PS_Blood_LiquidStreak", "PS_Blood_Surface"
        };
        private int _bloodLayer;
        private int _bloodEffect;
        private bool _showBloodMaterial;
        private UnityEditor.Editor _bloodMaterialEditor;
        private static readonly string[] BloodLayers = { "큰 방울", "중간 방울", "미세 입자", "액체 꼬리", "바닥 얼룩" };

        private void DrawBloodControls()
        {
            int found = 0;
            Transform root = null;
            foreach (var entry in _effects)
            {
                if (!entry.Target) continue;
                var surface = entry.Target.GetComponentInChildren<BloodSurface>(true);
                if (!surface) continue;
                if (GUILayout.Toggle(_bloodEffect == found, entry.Target.name, "Button")) _bloodEffect = found;
                if (_bloodEffect == found++) root = surface.transform.parent;
            }
            if (!root)
            {
                _bloodEffect = 0;
                EditorGUILayout.HelpBox("BloodImpact 또는 이 프리팹을 포함한 이펙트를 추가하세요.", MessageType.Info);
                return;
            }

            var layers = _bloodLayers;
            layers[0] = root.GetComponent<ParticleSystem>();
            if (!layers[0]) return;
            for (int i = 0; i < LayerNames.Length; i++)
            {
                var child = root.Find(LayerNames[i]);
                if (child && child.TryGetComponent(out layers[i+1])) continue;
                EditorGUILayout.HelpBox(LayerNames[i] + " 레이어를 찾을 수 없습니다.",MessageType.Warning);
                return;
            }
            EditorGUILayout.HelpBox("파티클은 작업 씬에 저장됩니다. 재질은 해당 레이어의 모든 인스턴스에서 공유합니다.", MessageType.Info);
            EditorGUI.BeginChangeCheck();
            float scale = Mathf.Max(.001f, EditorGUILayout.DelayedFloatField("전체 크기 (로컬)", root.localScale.x));
            Vector3 angles = EditorGUILayout.Vector3Field("분출 방향 (로컬 회전)",root.localEulerAngles);
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(root,"혈액 방향과 크기");
                root.localScale = Vector3.one * scale;
                root.localEulerAngles = angles;
                BloodChanged(root);
            }
            int total = 0;
            foreach (var layer in layers) total += BurstSize(layer);
            EditorGUI.BeginChangeCheck();
            int amount = Mathf.Clamp(EditorGUILayout.DelayedIntField("전체 생성량 / 회",total),1,1000);
            if (EditorGUI.EndChangeCheck() && total > 0)
            {
                int remaining = amount;
                foreach (var ps in layers)
                {
                    int count = BurstSize(ps);
                    if (count == 0) continue;
                    int share = Mathf.RoundToInt((float)remaining * count / total);
                    SetBursts(ps,share);
                    remaining -= share;
                    total -= count;
                }
            }
            EditorGUI.BeginChangeCheck();
            float rate = EditorGUILayout.Slider("혈액 재생 배속",layers[0].main.simulationSpeed,.1f,3);
            if (EditorGUI.EndChangeCheck())
            {
                foreach (var ps in layers)
                {
                    Undo.RecordObject(ps,"혈액 배속");
                    var m = ps.main;
                    m.simulationSpeed = rate;
                    BloodChanged(ps);
                }
            }
            DrawDropletEmission(layers);
            var collision = layers[1].collision;
            bool stains = EditorGUILayout.Toggle("바닥 얼룩 (플레이 모드)",collision.enabled);
            if (collision.enabled != stains)
            {
                Undo.RecordObject(layers[1],"혈액 바닥 충돌");
                collision.enabled = stains;
                BloodChanged(layers[1]);
            }
            _bloodLayer = EditorGUILayout.Popup("편집 레이어",_bloodLayer,BloodLayers);
            var layerToEdit = layers[_bloodLayer+1];
            DrawBloodLayer(layerToEdit,_bloodLayer == BloodLayers.Length-1);
            if (GUILayout.Button("레이어 선택 · 전체 모듈 보기")) Selection.activeGameObject = layerToEdit.gameObject;
            if (GUILayout.Button("현재 프레임 다시 보기")) { ConnectTimeline(); ShowPoseNow(); }
            _showBloodMaterial = EditorGUILayout.Foldout(_showBloodMaterial,"색상 · 형태 · 광택 (공유 재질)",true);
            if (!_showBloodMaterial) return;
            var material = layerToEdit.GetComponent<Renderer>().sharedMaterial;
            if (!material) return;
            UnityEditor.Editor.CreateCachedEditor(material,typeof(MaterialEditor),ref _bloodMaterialEditor);
            _bloodMaterialEditor.OnInspectorGUI();
        }

        private static int BurstSize(ParticleSystem ps) =>
            ps.emission.burstCount == 0 ? 0 : Mathf.RoundToInt(ps.emission.GetBurst(0).count.constant);

        private static void SetBursts(ParticleSystem ps,int count)
        {
            Undo.RecordObject(ps,"혈액 생성량");
            var em = ps.emission;
            for (int i=0; i<em.burstCount; i++)
            {
                var burst = em.GetBurst(i);
                burst.count = count;
                em.SetBurst(i,burst);
            }
            var main = ps.main;
            main.maxParticles = Mathf.Max(main.maxParticles,count*em.burstCount);
            BloodChanged(ps);
        }

        private static ParticleSystem.MinMaxCurve RangeField(string label,ParticleSystem.MinMaxCurve current)
        {
            EditorGUI.BeginChangeCheck();
            bool curves = current.mode == ParticleSystemCurveMode.TwoCurves;
            Vector2 initial = curves
                ? new Vector2(current.Evaluate(0,0),current.Evaluate(0,1))
                : new Vector2(current.constantMin,current.constantMax);
            Vector2 range = EditorGUILayout.Vector2Field(label+" (최소 / 최대)",initial);
            if (!EditorGUI.EndChangeCheck()) return current;
            float lo = Mathf.Max(curves ? .001f : 0,range.x), hi = Mathf.Max(lo,range.y);
            if (!curves) return new ParticleSystem.MinMaxCurve(lo,hi);
            return new ParticleSystem.MinMaxCurve(current.curveMultiplier,
                ScaleCurve(current.curveMin,lo/initial.x),ScaleCurve(current.curveMax,hi/initial.y));
        }

        private static AnimationCurve ScaleCurve(AnimationCurve curve,float factor)
        {
            var keys = curve.keys;
            for (int i=0; i<keys.Length; i++)
            {
                keys[i].value *= factor;
                keys[i].inTangent *= factor;
                keys[i].outTangent *= factor;
            }
            return new AnimationCurve(keys);
        }

        private static void DrawDropletEmission(ParticleSystem[] layers)
        {
            const string property = "_EmissiveIntensity";
            var first = layers[1].GetComponent<ParticleSystemRenderer>().sharedMaterial;
            if (!first || !first.HasProperty(property)) return;

            float intensity = first.GetFloat(property);
            bool mixed = false;
            for (int i = 2; i < layers.Length - 1; i++)
            {
                var material = layers[i].GetComponent<ParticleSystemRenderer>().sharedMaterial;
                if (material && material.HasProperty(property))
                    mixed |= !Mathf.Approximately(intensity, material.GetFloat(property));
            }

            bool previousMixedValue = EditorGUI.showMixedValue;
            EditorGUI.showMixedValue = mixed;
            EditorGUI.BeginChangeCheck();
            float value = EditorGUILayout.Slider("핏방울 전체 발광", intensity, 0f, 2f);
            bool changed = EditorGUI.EndChangeCheck();
            EditorGUI.showMixedValue = previousMixedValue;
            if (!changed) return;

            for (int i = 1; i < layers.Length - 1; i++)
            {
                var material = layers[i].GetComponent<ParticleSystemRenderer>().sharedMaterial;
                if (!material || !material.HasProperty(property) ||
                    Mathf.Approximately(value, material.GetFloat(property))) continue;
                Undo.RecordObject(material, "핏방울 전체 발광");
                material.SetFloat(property, value);
                EditorUtility.SetDirty(material);
            }
            SceneView.RepaintAll();
        }

        private static void DrawBloodLayer(ParticleSystem ps,bool stain)
        {
            var main = ps.main;
            var shape = ps.shape;
            var drag = ps.limitVelocityOverLifetime;
            var size = ps.sizeOverLifetime;
            var custom = ps.customData;
            var motion = ps.velocityOverLifetime;
            if (!stain)
            {
                EditorGUI.BeginChangeCheck();
                int count = Mathf.Clamp(EditorGUILayout.DelayedIntField("레이어 생성량 / 회",BurstSize(ps)),0,1000);
                if (EditorGUI.EndChangeCheck()) SetBursts(ps,count);
            }
            EditorGUI.BeginChangeCheck();
            var radius = RangeField("크기",main.startSize);
            var life = RangeField("수명 (초)",main.startLifetime);
            var speed = main.startSpeed;
            var gravity = main.gravityModifier;
            float angle = shape.angle, resistance = drag.drag.constant;
            var travel = motion.enabled ? motion.speedModifier.curve : null;
            travel ??= AnimationCurve.Linear(0,1,1,1);
            var stretch = custom.GetVector(ParticleSystemCustomData.Custom1,0).curve;
            if (!stain)
            {
                speed = RangeField("분출 속도",speed);
                gravity = RangeField("중력 배율",gravity);
                angle = EditorGUILayout.Slider("분출 반각",angle,0,90);
                resistance = EditorGUILayout.Slider("공기저항",resistance,0,12);
                travel = EditorGUILayout.CurveField("이동 거리 (속도 배율)",travel);
                stretch = EditorGUILayout.CurveField("액체 늘어남",stretch);
            }
            var growth = EditorGUILayout.CurveField("생성 · 소멸 크기",size.size.curve);
            var fade = EditorGUILayout.GradientField("수명별 색상 · 투명도",ps.colorOverLifetime.color.gradient);
            if (!EditorGUI.EndChangeCheck()) return;
            Undo.RecordObject(ps,"혈액 파티클 수정");
            main.startSize = radius;
            main.startLifetime = life;
            if (!stain)
            {
                main.startSpeed = speed;
                main.gravityModifier = gravity;
                shape.angle = angle;
                drag.drag = resistance;
                motion.enabled = true;
                motion.speedModifier = new ParticleSystem.MinMaxCurve(1,travel);
                custom.SetVector(ParticleSystemCustomData.Custom1,0,new ParticleSystem.MinMaxCurve(1,stretch));
            }
            size.size = new ParticleSystem.MinMaxCurve(1,growth);
            var color = ps.colorOverLifetime;
            color.color = fade;
            BloodChanged(ps);
        }

        private static void BloodChanged(Component target)
        {
            PrefabUtility.RecordPrefabInstancePropertyModifications(target);
            EditorSceneManager.MarkSceneDirty(target.gameObject.scene);
            TimelineEditor.Refresh(RefreshReason.ContentsModified | RefreshReason.SceneNeedsUpdate);
            SceneView.RepaintAll();
        }

        private void SaveBloodMaterials()
        {
            foreach (var entry in _effects)
            {
                if (!entry.Target) continue;
                var surface = entry.Target.GetComponentInChildren<BloodSurface>(true);
                if (!surface) continue;
                foreach (var r in surface.transform.parent.GetComponentsInChildren<ParticleSystemRenderer>(true))
                    if (r.sharedMaterial && r.sharedMaterial.shader.name == "CK/Particles/Procedural Blood")
                        AssetDatabase.SaveAssetIfDirty(r.sharedMaterial);
            }
        }
    }
}
