using System.IO;
using UnityEditor;
[InitializeOnLoad]
static class DomeShakeCheck
{
    static DomeShakeCheck() => EditorApplication.update += Run;
    static void Run()
    {
        const string flag = "Temp/DomeShakeCheck.request";
        if (EditorApplication.isCompiling || !File.Exists(flag)) return;
        File.Delete(flag);
        OrbReferenceCapture.Capture("293,294,295,296,297,298,299,304", "dome_shake_final");
    }
}
