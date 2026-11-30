using System;
using System.IO;
using System.Linq;
using CK.SemesterProject.Editor;
using CK.SemesterProject.Tutorial;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

[InitializeOnLoad]
internal static class FuchsiaCutWhiteFlashTemp
{
    const string Flag = "Temp/FuchsiaCutWhiteFlash.request";
    const string Response = "Temp/FuchsiaCutWhiteFlash.result";
    const string Root = "Assets/CK_Semester_Project/Cinematics/FuchsiaUlt/";
    const string TimelinePath = Root + "ReferenceEditable/TL_FuchsiaUlt_ReferenceEditable.playable";
    const string MaskPath = Root + "MonochromeImpact/T_FuchsiaFullWhiteFlash.png";
    const string FlashName = "Full Screen White Flash · 301–302F";

    static FuchsiaCutWhiteFlashTemp() => EditorApplication.update += Run;

    static void Run()
    {
        if (EditorApplication.isCompiling || EditorApplication.isPlayingOrWillChangePlaymode || !File.Exists(Flag))
            return;
        File.Delete(Flag);
        try { File.WriteAllText(Response, Apply()); }
        catch (Exception error) { File.WriteAllText(Response, error.ToString()); }
    }

    static string Apply()
    {
        var scene = UnityEngine.SceneManagement.SceneManager.GetSceneByPath(FuchsiaUltCinemachineBuilder.ScenePath);
        if (!scene.IsValid() || !scene.isLoaded || scene.isDirty)
            throw new InvalidOperationException("The preview scene must be loaded with its current edits saved.");
        var director = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<PlayableDirector>(true)).Single();
        var timeline = AssetDatabase.LoadAssetAtPath<TimelineAsset>(TimelinePath);
        var existingTrack = timeline.GetOutputTracks().OfType<FuchsiaMonochromeImpactTrack>().Single();
        var camera = director.GetGenericBinding(existingTrack) as Camera;
        if (!camera)
            throw new InvalidOperationException("Main Camera binding for the existing impact track is missing.");
        var mask = MakeWhiteMask();
        var material = AssetDatabase.LoadAssetAtPath<Material>(Root + "MonochromeImpact/M_FuchsiaMonochromeImpact.mat");
        if (!material)
            throw new InvalidOperationException("The fullscreen impact material is missing.");

        var track = timeline.CreateTrack<FuchsiaMonochromeImpactTrack>(null, FlashName);
        var clip = track.CreateDefaultClip();
        clip.start = 301d / 30d;
        clip.duration = 2d / 30d;
        clip.displayName = "White Flash";
        var asset = new SerializedObject(clip.asset);
        asset.FindProperty("_material").objectReferenceValue = material;
        var frames = asset.FindProperty("_frames");
        frames.arraySize = 2;
        frames.GetArrayElementAtIndex(0).objectReferenceValue = mask;
        frames.GetArrayElementAtIndex(1).objectReferenceValue = mask;
        asset.FindProperty("_invertedFrames").arraySize = 0;
        asset.ApplyModifiedPropertiesWithoutUndo();
        director.SetGenericBinding(track, camera);
        EditorUtility.SetDirty(clip.asset);
        EditorUtility.SetDirty(track);
        EditorUtility.SetDirty(timeline);
        EditorUtility.SetDirty(director);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssetIfDirty(timeline);
        director.RebuildGraph();
        var result = OrbReferenceCapture.Capture("300,301,302,303", "cut-white", 960, 540);
        VerifyPixels();
        return $"Full-screen white at 301–302F, normal image at 300 and 303F. Unity capture {result}.";
    }

    static Texture2D MakeWhiteMask()
    {
        var mask = AssetDatabase.LoadAssetAtPath<Texture2D>(MaskPath);
        if (mask) return mask;
        var work = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        work.SetPixels(new[] { Color.white, Color.white, Color.white, Color.white });
        work.Apply();
        File.WriteAllBytes(MaskPath, work.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(work);
        AssetDatabase.ImportAsset(MaskPath, ImportAssetOptions.ForceSynchronousImport);
        var importer = (TextureImporter)AssetImporter.GetAtPath(MaskPath);
        importer.mipmapEnabled = false;
        importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(MaskPath);
    }

    static void VerifyPixels()
    {
        var texture = new Texture2D(2, 2);
        try
        {
            foreach (var frame in new[] { 300, 301, 302, 303 })
            {
                if (!texture.LoadImage(File.ReadAllBytes($"Temp/OrbCap/cut-white_{frame}.png")))
                    throw new InvalidOperationException($"Could not read rendered frame {frame}.");
                bool white = texture.GetPixels32().All(p => p.r >= 254 && p.g >= 254 && p.b >= 254);
                if (white != (frame == 301 || frame == 302))
                    throw new InvalidOperationException($"Unexpected fullscreen white result at frame {frame}: {white}.");
            }
        }
        finally { UnityEngine.Object.DestroyImmediate(texture); }
    }
}
