using System;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;

public static class MobileWebBuild
{
    const string Simulate = "Tools/手機/模擬觸控介面";
    const string Key = "Delivery.SimulateTouch";
    [MenuItem(Simulate)]
    static void Toggle() => SessionState.SetBool(Key, !SessionState.GetBool(Key, false));

    [MenuItem(Simulate, true)]
    static bool Validate()
    {
        Menu.SetChecked(Simulate, SessionState.GetBool(Key, false));
        return !EditorApplication.isPlayingOrWillChangePlaymode;
    }

    // Run from a WebGL batch editor, leaving the interactive editor's target intact.
    public static void Build()
    {
        if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.WebGL ||
            PlayerSettings.WebGL.template != "PROJECT:Delivery")
            throw new InvalidOperationException("Expected WebGL and the Delivery template.");
        if (System.Environment.GetCommandLineArgs().Contains("-slimMeshes"))
        {
            UnityEngine.Debug.Log(MeshSlimPass.StripInactive(false));
            UnityEngine.Debug.Log(MeshSlimPass.Apply(false));
        }
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
            scenes = EditorBuildSettingsScene.GetActiveSceneList(EditorBuildSettings.scenes),
            locationPathName = "Builds/MobileWeb",
            target = BuildTarget.WebGL
        });
        if (report.summary.result != BuildResult.Succeeded)
            throw new Exception("WebGL build failed: " + report.summary.result);
    }
}
