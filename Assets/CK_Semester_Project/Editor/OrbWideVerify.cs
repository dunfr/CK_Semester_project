using System;
using System.IO;
using System.Linq;
using CK.SemesterProject.Editor;
using Unity.Cinemachine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Playables;
using Object=UnityEngine.Object;

[InitializeOnLoad]
internal static class OrbWideVerify
{
    static OrbWideVerify()=>EditorApplication.update+=Run;
    const string Flag="Temp/OrbWideVerify.request", Result="Temp/OrbWideVerify.txt";
    static void Run()
    {
        if(EditorApplication.isCompiling||EditorApplication.isPlayingOrWillChangePlaymode||!File.Exists(Flag))return;
        File.Delete(Flag);
        try { Verify(); }
        catch(Exception e) {File.WriteAllText(Result,e.ToString());Debug.LogException(e);}
    }
    static void Verify()
    {
        var scene=EditorSceneManager.OpenPreviewScene(FuchsiaUltCinemachineBuilder.ScenePath);
        var roots=scene.GetRootGameObjects();
        var director=roots.SelectMany(r=>r.GetComponentsInChildren<PlayableDirector>(true)).Single();
        var brain=roots.SelectMany(r=>r.GetComponentsInChildren<CinemachineBrain>(true)).Single();
        var camera=brain.OutputCamera;
        var target=new RenderTexture(960,540,24);
        var pixels=new Texture2D(960,540,TextureFormat.RGB24,false);
        try
        {
            brain.UpdateMethod=CinemachineBrain.UpdateMethods.ManualUpdate;
            brain.ChannelMask=(OutputChannels)(1u<<29);
            foreach(var v in roots.SelectMany(r=>r.GetComponentsInChildren<CinemachineCamera>(true)))v.OutputChannel=brain.ChannelMask;
            camera.scene=scene;camera.aspect=16f/9f;camera.targetTexture=target;
            director.timeUpdateMode=DirectorUpdateMode.Manual;
            director.Play();
            var root=director.transform.Find("FX_OrbCollection_230F");
            var dome=root.Cast<Transform>().Single(t=>t.name.StartsWith("04B",StringComparison.Ordinal));
            var burst = dome.Find("Timeline Burst Motion");
            Vector3 burstScale = burst.localScale;
            var surface = dome.Find("Living Pink Surface Placement");
            var highlights = dome.Find("Hemispherical Magenta Highlights Placement");
            Vector3 surfaceScale = surface.localScale, highlightsScale = highlights.localScale;
            var monster = roots.Single(r => r.name == "character_Monster_red_01 (1)");
            var renderers = monster.GetComponentsInChildren<Renderer>(true);
            Bounds targetBounds = renderers[0].bounds;
            foreach (var part in renderers.Skip(1)) targetBounds.Encapsulate(part.bounds);
            if (Vector3.Distance(surface.position, targetBounds.center) > .01f
                || Vector3.Distance(highlights.position, targetBounds.center) > .01f)
                throw new InvalidOperationException($"Target center {targetBounds.center:R}, surface {surface.position:R}, highlights {highlights.position:R}.");
            Vector3 surfacePosition = surface.localPosition, highlightsPosition = highlights.localPosition;
            using var report = new StreamWriter(Result);
            foreach (int frame in new[] { 243, 244, 245, 246, 247, 248, 249, 250, 251, 258, 261, 263, 264, 250, 244, 243 })
            {
                director.time = frame / 30d + .0001;
                director.Evaluate();
                brain.ManualUpdate();
                bool visible = frame >= 244 && frame < 264;
                float progress = Mathf.Clamp01((frame - 244) / 6f);
                float scale = visible ? Mathf.SmoothStep(.055f, 1f, progress) : 1f;
                if (dome.gameObject.activeInHierarchy != visible || Vector3.Distance(burst.localScale, burstScale * scale) > .005f)
                    throw new InvalidOperationException($"Frame {frame}: dome {dome.gameObject.activeInHierarchy}, scale {burst.localScale:R}, expected {scale}.");
                float layerScale = visible ? Mathf.SmoothStep(.5f, 1f, progress) : 1f;
                if (Vector3.Distance(surface.localScale, surfaceScale * layerScale) > .005f
                    || Vector3.Distance(highlights.localScale, highlightsScale * layerScale) > .005f
                    || surface.localPosition != surfacePosition || highlights.localPosition != highlightsPosition)
                    throw new InvalidOperationException($"Frame {frame}: fixed surface placement or growth mismatch.");
                var block = new MaterialPropertyBlock();
                surface.GetComponentInChildren<ParticleSystemRenderer>(true).GetPropertyBlock(block);
                if ((block.GetVector("_VerticalDissolve").z > 0) != (frame >= 258 && frame <= 263))
                    throw new InvalidOperationException($"Frame {frame}: vertical dissolve state mismatch.");
                report.WriteLine($"{frame}: dome={visible}, scale={burst.localScale:R}");
                if (frame == 244 || frame == 250)
                {
                    camera.Render();RenderTexture.active=target;
                    pixels.ReadPixels(new Rect(0,0,960,540),0,0);pixels.Apply();
                    File.WriteAllBytes($"Temp/OrbWideVerify-{frame}.png",pixels.EncodeToPNG());
                }
            }
        }
        finally
        {
            director.Stop();camera.targetTexture=null;RenderTexture.active=null;
            Object.DestroyImmediate(target);Object.DestroyImmediate(pixels);EditorSceneManager.ClosePreviewScene(scene);
        }
    }
}