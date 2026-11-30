using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

public static class OrbRefBuilder
{
    public const string PrefabPath = "Assets/CK_Semester_Project/Cinematics/FuchsiaUlt/OrbCollection/PF_OrbCollection_230F.prefab";

    public static string ScaleGroup(string groupPrefix, float factor)
    {
        var root = PrefabUtility.LoadPrefabContents(PrefabPath);
        try
        {
            var g = root.transform.Cast<Transform>().First(t => t.name.StartsWith(groupPrefix));
            g.localScale = Vector3.one * factor;
            foreach (var ps in g.GetComponentsInChildren<ParticleSystem>(true))
            {
                var m = ps.main; m.scalingMode = ParticleSystemScalingMode.Hierarchy;
            }
            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            return "scaled " + g.name + " x" + factor;
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }
}

public static class OrbRefCamera
{
    const string Dir = "Assets/CK_Semester_Project/Cinematics/FuchsiaUlt/OrbCollection/";

    static AnimationClip MakeClip(string name, Vector3 p0, Quaternion r0, Vector3 p1, Quaternion r1, float len)
    {
        var path = Dir + name + ".anim";
        var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
        if (clip == null) { clip = new AnimationClip { frameRate = 30 }; AssetDatabase.CreateAsset(clip, path); }
        clip.ClearCurves();
        void Set(string prop, float a, float b) => AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve("", typeof(Transform), prop), AnimationCurve.Linear(0, a, len, b));
        Set("m_LocalPosition.x", p0.x, p1.x); Set("m_LocalPosition.y", p0.y, p1.y); Set("m_LocalPosition.z", p0.z, p1.z);
        Set("m_LocalRotation.x", r0.x, r1.x); Set("m_LocalRotation.y", r0.y, r1.y); Set("m_LocalRotation.z", r0.z, r1.z); Set("m_LocalRotation.w", r0.w, r1.w);
        EditorUtility.SetDirty(clip); AssetDatabase.SaveAssets();
        return clip;
    }

    // Reassigns the motion of a timeline shot clip (matched by display-name prefix) to a new straight push-in.
    public static string SetShot(string clipPrefix, string motionName, Vector3 from, Vector3 aimFrom, Vector3 to, Vector3 aimTo, float hfov)
    {
        var rot0 = Quaternion.LookRotation((aimFrom - from).normalized, Vector3.up);
        var rot1 = Quaternion.LookRotation((aimTo - to).normalized, Vector3.up);
        var clip = MakeClip(motionName, from, rot0, to, rot1, 1f);
        var d = Object.FindFirstObjectByType<UnityEngine.Playables.PlayableDirector>();
        var tl = d.playableAsset as UnityEngine.Timeline.TimelineAsset;
        foreach (var tr in tl.GetOutputTracks())
            foreach (var c in tr.GetClips())
                if (c.displayName.StartsWith(clipPrefix) && c.asset is CK.SemesterProject.Tutorial.FuchsiaCinemachineShotClip a)
                {
                    a.Motion = clip; a.SourceIn = 0; a.SourceOut = 1; a.HorizontalFieldOfView = hfov;
                    EditorUtility.SetDirty(a);
                    EditorUtility.SetDirty(tl);
                    AssetDatabase.SaveAssets();
                    return "set " + c.displayName;
                }
        return "clip not found";
    }
}
