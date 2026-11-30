using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

public static class OrbReferenceTools
{
    public static string DumpHierarchy(string rootName, string outFile)
    {
        var go = GameObject.Find(rootName);
        if (go == null)
        {
            foreach (var d in Object.FindObjectsByType<PlayableDirector>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var t = d.transform.Find(rootName);
                if (t) { go = t.gameObject; break; }
            }
        }
        if (go == null) return "not found";
        var sb = new StringBuilder();
        Walk(go.transform, 0, sb);
        File.WriteAllText(outFile, sb.ToString());
        return "ok " + sb.Length;
    }

    static void Walk(Transform t, int depth, StringBuilder sb)
    {
        sb.Append(' ', depth * 2).Append(t.name).Append(t.gameObject.activeSelf ? "" : " [off]");
        sb.Append($" pos={t.localPosition:F2} scl={t.localScale:F2}");
        foreach (var c in t.GetComponents<Component>())
        {
            if (c is Transform) continue;
            sb.Append(" <").Append(c.GetType().Name);
            if (c is ParticleSystemRenderer r)
            {
                var m = r.sharedMaterial;
                sb.Append($":{r.renderMode},{(m ? m.name + "/" + m.shader.name : "nomat")}");
            }
            else if (c is MeshRenderer mr)
            {
                var m = mr.sharedMaterial;
                sb.Append($":{(m ? m.name + "/" + m.shader.name : "nomat")}");
            }
            else if (c is ParticleSystem ps)
            {
                var main = ps.main;
                sb.Append($":dur={main.duration:F2},life={main.startLifetime.constantMax:F2},max={main.maxParticles},loop={main.loop},em={ps.emission.rateOverTime.constantMax:F0}");
            }
            sb.Append('>');
        }
        sb.AppendLine();
        foreach (Transform c in t) Walk(c, depth + 1, sb);
    }

    public static string DumpTimeline(string outFile)
    {
        var d = Object.FindObjectsByType<PlayableDirector>(FindObjectsInactive.Include, FindObjectsSortMode.None).First();
        var tl = d.playableAsset as TimelineAsset;
        var sb = new StringBuilder();
        sb.AppendLine("Timeline " + tl.name + " duration=" + tl.duration);
        foreach (var track in tl.GetOutputTracks())
        {
            var bound = d.GetGenericBinding(track);
            sb.AppendLine($"TRACK {track.GetType().Name} '{track.name}' muted={track.muted} bound={(bound ? bound.name + ":" + bound.GetType().Name : "none")}");
            foreach (var clip in track.GetClips())
                sb.AppendLine($"   clip '{clip.displayName}' start={clip.start:F3} ({clip.start * 30:F1}f) dur={clip.duration:F3} end={clip.end * 30:F1}f asset={clip.asset?.GetType().Name}");
        }
        File.WriteAllText(outFile, sb.ToString());
        return "ok";
    }
}
