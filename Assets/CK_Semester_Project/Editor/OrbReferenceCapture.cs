using System;
using System.IO;
using System.Linq;
using CK.SemesterProject.Editor;
using Unity.Cinemachine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Playables;
using Object = UnityEngine.Object;

/// <summary>Renders the FuchsiaUlt reference timeline at chosen frames into Temp/OrbCap for visual comparison.</summary>
public static class OrbReferenceCapture
{
    public static string Capture(string frameList, string prefix = "cap", int width = 960, int height = 540)
    {
        var frames = frameList.Split(',').Select(s => int.Parse(s.Trim())).ToArray();
        Directory.CreateDirectory("Temp/OrbCap");
        var scene = EditorSceneManager.OpenPreviewScene(FuchsiaUltCinemachineBuilder.ScenePath);
        var roots = scene.GetRootGameObjects();
        var director = roots.SelectMany(r => r.GetComponentsInChildren<PlayableDirector>(true)).Single();
        var brain = roots.SelectMany(r => r.GetComponentsInChildren<CinemachineBrain>(true)).Single();
        var camera = brain.OutputCamera;
        var target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
        var pixels = new Texture2D(width, height, TextureFormat.RGB24, false);
        try
        {
            brain.UpdateMethod = CinemachineBrain.UpdateMethods.ManualUpdate;
            brain.ChannelMask = (OutputChannels)(1u << 29);
            foreach (var v in roots.SelectMany(r => r.GetComponentsInChildren<CinemachineCamera>(true))) v.OutputChannel = brain.ChannelMask;
            camera.scene = scene; camera.aspect = width / (float)height; camera.targetTexture = target;
            director.timeUpdateMode = DirectorUpdateMode.Manual;
            director.Play();
            foreach (int frame in frames)
            {
                // step in small increments so particle simulations accumulate naturally
                double t = frame / 30d + .0001;
                director.time = t; director.Evaluate(); brain.ManualUpdate();
                camera.Render(); RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0); pixels.Apply();
                File.WriteAllBytes($"Temp/OrbCap/{prefix}_{frame:000}.png", pixels.EncodeToPNG()); File.AppendAllText("Temp/OrbCap/log.txt", $"{prefix} {frame} cam={camera.transform.position:F2} fwd={camera.transform.forward:F2} fov={camera.fieldOfView:F1}\n");
            }
        }
        finally
        {
            director.Stop(); camera.targetTexture = null; RenderTexture.active = null;
            Object.DestroyImmediate(target); Object.DestroyImmediate(pixels); EditorSceneManager.ClosePreviewScene(scene);
        }
        return "ok " + frames.Length;
    }
}
