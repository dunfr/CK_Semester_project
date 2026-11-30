using System.Text;
using UnityEditor;
using UnityEngine;
public static class OrbReferenceTools2
{
    public static string Curves(string clipPath, string filter)
    {
        var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(clipPath);
        var sb = new StringBuilder();
        foreach (var b in AnimationUtility.GetCurveBindings(clip))
        {
            if (!b.path.Contains(filter)) continue;
            var c = AnimationUtility.GetEditorCurve(clip, b);
            sb.Append(b.path.Replace("·", "-")).Append(" :: ").Append(b.propertyName).Append(" :: ");
            foreach (var k in c.keys) sb.Append($"({k.time * 30 + 230:F0}f {k.value:0.###}) ");
            sb.AppendLine();
        }
        return sb.ToString();
    }
}
