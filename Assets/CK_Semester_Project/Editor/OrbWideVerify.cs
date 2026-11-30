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
            var baseline=Vector3.zero;var rotation=Quaternion.identity;float fov=0;
            using var report=new StreamWriter(Result);
            foreach(int frame in new[]{298,300,301,302,330,374,375,301})
            {
                director.time=frame/30d+.0001;director.Evaluate();brain.ManualUpdate();
                if(frame==300){baseline=camera.transform.position;rotation=camera.transform.rotation;fov=camera.fieldOfView;}
                float shift=Vector3.Distance(baseline,camera.transform.position);
                float turn=Quaternion.Angle(rotation,camera.transform.rotation);
                if(frame>=301&&frame<375&&(!dome.gameObject.activeInHierarchy||shift>.0001f||turn>.06f||Mathf.Abs(camera.fieldOfView-fov)>.001f))
                    throw new InvalidOperationException($"Frame {frame}: camera move {shift}, angle {turn}, FOV {camera.fieldOfView} vs {fov}.");
                report.WriteLine($"{frame} position={camera.transform.position:R} angleDelta={turn:F3} fov={camera.fieldOfView:F3} dome={dome.gameObject.activeInHierarchy}");
                if(frame==300||frame==302)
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