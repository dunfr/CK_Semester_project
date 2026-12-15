using System;
using UnityEditor;
using UnityEngine;

namespace CK.SemesterProject.Rendering.Editor
{
    /// <summary>
    /// "Semester/Background/Lit Weathered" 재질 인스펙터.
    /// 위쪽은 URP Lit 인스펙터 그대로, 맨 위에 '웨더링' 칸을 붙인다.
    /// </summary>
    public sealed class WeatheredLitShaderGUI : ShaderGUI
    {
        private static Type s_LitGuiType;
        private ShaderGUI _lit;
        private static bool s_Open = true;

        private static readonly (string name, string tip)[] Amounts =
        {
            ("_WeatherMacro", "큰 면이 한 색으로 반들거리지 않게 넓게 얼룩지게 한다."),
            ("_WeatherGrime", "작은 때 자국. 바닥 윗면·구석·벽 아래에 더 많이 생긴다."),
            ("_WeatherCavity", "바닥과 벽 사이, 틈, 모서리처럼 구석진 곳에 쌓인 먼지."),
            ("_WeatherBase", "바닥에서 조금 올라온 벽 아래쪽이 어두워진다."),
        };

        private static readonly (string name, string tip)[] Finish =
        {
            ("_WeatherSmoothLoss", "때 묻은 곳의 반들거림을 줄인다."),
            ("_WeatherMacroSmooth", "넓은 면 전체의 반들거림을 얼룩지게 줄인다."),
            ("_WeatherScratch", "긁힌 자국(반들거림이 깎인 선)."),
            ("_WeatherCavityShadow", "구석을 살짝 그늘지게 한다."),
            ("_DynReflection", "바닥에 캐릭터·몬스터가 비치는 세기. 0이면 이 재질은 비치지 않는다(씬에 '바닥 동적객체 반사'가 있어야 보인다)."),
        };

        private static readonly (string name, string tip)[] Size =
        {
            ("_WeatherMacroTile", "넓은 얼룩 무늬 한 장의 크기(m). 크면 얼룩이 커진다."),
            ("_WeatherFineTile", "잔때·긁힘 무늬 한 장의 크기(m)."),
            ("_WeatherBaseHeight", "바닥에서 이 높이까지 벽 아래 때가 생긴다."),
        };

        private ShaderGUI Lit
        {
            get
            {
                if (_lit != null) return _lit;
                if (s_LitGuiType == null)
                {
                    s_LitGuiType = Type.GetType("UnityEditor.Rendering.Universal.ShaderGUI.LitShader, Unity.RenderPipelines.Universal.Editor");
                }
                if (s_LitGuiType != null)
                {
                    _lit = (ShaderGUI)Activator.CreateInstance(s_LitGuiType, true);
                }
                return _lit;
            }
        }

        public override void OnGUI(MaterialEditor editor, MaterialProperty[] props)
        {
            DrawWeathering(editor, props);
            EditorGUILayout.Space(8);
            if (Lit != null)
            {
                Lit.OnGUI(editor, props);
            }
            else
            {
                base.OnGUI(editor, props);
            }
        }

        private static void DrawWeathering(MaterialEditor editor, MaterialProperty[] props)
        {
            s_Open = EditorGUILayout.BeginFoldoutHeaderGroup(s_Open, "웨더링");
            if (s_Open)
            {
                Prop(editor, props, "_WeatherStrength", "숫자 하나로 아래 전부를 줄이거나 키운다.");
                Prop(editor, props, "_WeatherTint", "때 묻은 곳에 곱하는 색. 흰색에 가까울수록 옅다.");

                EditorGUILayout.LabelField("양", EditorStyles.boldLabel);
                foreach (var p in Amounts) Prop(editor, props, p.name, p.tip);
                EditorGUILayout.LabelField("반들거림", EditorStyles.boldLabel);
                foreach (var p in Finish) Prop(editor, props, p.name, p.tip);
                EditorGUILayout.LabelField("크기", EditorStyles.boldLabel);
                foreach (var p in Size) Prop(editor, props, p.name, p.tip);

                if (GUILayout.Button("웨더링 값 기본으로"))
                {
                    foreach (UnityEngine.Object t in editor.targets)
                    {
                        var m = (Material)t;
                        Undo.RecordObject(m, "웨더링 기본값");
                        Shader s = m.shader;
                        for (int i = 0; i < s.GetPropertyCount(); i++)
                        {
                            string n = s.GetPropertyName(i);
                            if (!n.StartsWith("_Weather")) continue;
                            if (s.GetPropertyType(i) == UnityEngine.Rendering.ShaderPropertyType.Color)
                                m.SetColor(n, s.GetPropertyDefaultVectorValue(i));
                            else
                                m.SetFloat(n, s.GetPropertyDefaultFloatValue(i));
                        }
                        EditorUtility.SetDirty(m);
                    }
                }
            }
            EditorGUILayout.EndFoldoutHeaderGroup();
        }

        private static void Prop(MaterialEditor editor, MaterialProperty[] props, string name, string tip)
        {
            MaterialProperty p = FindProperty(name, props, false);
            if (p == null) return;
            editor.ShaderProperty(p, new GUIContent(p.displayName, tip));
        }

        public override void ValidateMaterial(Material material)
        {
            if (Lit != null) Lit.ValidateMaterial(material);
        }

        public override void AssignNewShaderToMaterial(Material material, Shader oldShader, Shader newShader)
        {
            if (Lit != null) Lit.AssignNewShaderToMaterial(material, oldShader, newShader);
            else base.AssignNewShaderToMaterial(material, oldShader, newShader);
        }

        public override void OnClosed(Material material)
        {
            if (Lit != null) Lit.OnClosed(material);
        }
    }
}
