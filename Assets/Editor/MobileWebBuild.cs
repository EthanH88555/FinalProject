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
        // Phones' browsers mostly lack DXT: Unity then expands every texture to uncompressed at load (several times the
        // memory). "-astc" ships ASTC for them and WebGL keeps only one format, so desktop browsers without ASTC decompress at load. Workspace-only flag.
        if (System.Environment.GetCommandLineArgs().Contains("-astc")) UseAstcTextures();
        // "-bakeCollision" cooks MeshCollider data at build time instead of when the scene loads. Workspace-only flag.
        if (System.Environment.GetCommandLineArgs().Contains("-bakeCollision")) PlayerSettings.bakeCollisionMeshes = true;
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
            scenes = EditorBuildSettingsScene.GetActiveSceneList(EditorBuildSettings.scenes),
            locationPathName = "Builds/MobileWeb",
            target = BuildTarget.WebGL
        });
        if (report.summary.result != BuildResult.Succeeded)
            throw new Exception("WebGL build failed: " + report.summary.result);
    }

    // The per-platform texture format setters are internal in this Unity version, hence reflection.
    static void UseAstcTextures()
    {
        const System.Reflection.BindingFlags all = System.Reflection.BindingFlags.Static |
            System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
        var settings = typeof(PlayerSettings);
        var formats = new[] { TextureCompressionFormat.ASTC, TextureCompressionFormat.DXTC };
        settings.GetMethod("SetTextureCompressionFormatsImpl", all).Invoke(null, new object[] { BuildTarget.WebGL, formats });
        settings.GetMethod("SetDefaultTextureCompressionFormat", all).Invoke(null, new object[] { BuildTarget.WebGL, TextureCompressionFormat.ASTC });
        var now = (TextureCompressionFormat[])settings.GetMethod("GetTextureCompressionFormatsImpl", all).Invoke(null, new object[] { BuildTarget.WebGL });
        UnityEngine.Debug.Log("WebGL texture formats: " + string.Join(",", now) + ", default " +
            settings.GetMethod("GetDefaultTextureCompressionFormat", all).Invoke(null, new object[] { BuildTarget.WebGL }));
    }
}
