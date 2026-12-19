using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

public static class ScenePerformancePass
{
    const float FlatHeightLimit = 0.15f;
    const float GroundHeightLimit = 0.5f;

    [MenuItem("Tools/效能/套用場景最佳化")]
    static void Run() => Debug.Log(Apply(true));

    public static string Apply(bool save)
    {
        if (Application.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode)
            return "ScenePerformancePass refused: cannot modify the scene while playing or entering Play mode.";

        var scene = SceneManager.GetActiveScene();
        if (!scene.IsValid() || !scene.isLoaded)
            return "ScenePerformancePass refused: active scene is not valid or not loaded.";

        // Only disable probe sampling when the active scene has neither LightProbeGroups nor ReflectionProbes.
        int lightProbeCount = CountInScene(
            UnityEngine.Object.FindObjectsByType<LightProbeGroup>(FindObjectsInactive.Include),
            scene);
        int reflectionProbeCount = CountInScene(
            UnityEngine.Object.FindObjectsByType<ReflectionProbe>(FindObjectsInactive.Include),
            scene);
        bool applyProbesRule = lightProbeCount == 0 && reflectionProbeCount == 0;

        int visited = 0;
        int shadowsDisabled = 0;
        int lightProbesDisabled = 0;
        int reflectionProbesDisabled = 0;
        int changedRenderers = 0;

        var buffer = new List<MeshRenderer>();
        foreach (var root in scene.GetRootGameObjects())
        {
            // Never touch inactive hierarchies (disabled templates must be preserved) or player roots.
            if (!root.activeInHierarchy) continue;
            if (IsPlayerRoot(root)) continue;

            buffer.Clear();
            root.GetComponentsInChildren(false, buffer);
            foreach (var renderer in buffer)
            {
                if (renderer == null || !renderer.gameObject.activeInHierarchy) continue;
                visited++;

                bool changed = false;

                // Flat paint, paving, and markings cast no visible shadow and only add shadow-pass draw calls.
                // Only near the ground: a thin slab up high (bridge deck, canopy, bench seat) still shades what is below.
                if (renderer.enabled &&
                    renderer.bounds.size.y < FlatHeightLimit &&
                    renderer.bounds.min.y < GroundHeightLimit &&
                    renderer.shadowCastingMode != ShadowCastingMode.Off)
                {
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
                    shadowsDisabled++;
                    changed = true;
                }

                if (applyProbesRule)
                {
                    if (renderer.lightProbeUsage != LightProbeUsage.Off)
                    {
                        renderer.lightProbeUsage = LightProbeUsage.Off;
                        lightProbesDisabled++;
                        changed = true;
                    }

                    if (renderer.reflectionProbeUsage != ReflectionProbeUsage.Off)
                    {
                        renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
                        reflectionProbesDisabled++;
                        changed = true;
                    }
                }

                if (changed)
                {
                    // Skip Undo records (scenes can hold 24k+ objects) while persisting prefab instance overrides.
                    if (PrefabUtility.IsPartOfPrefabInstance(renderer))
                        PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
                    EditorUtility.SetDirty(renderer);
                    changedRenderers++;
                }
            }
        }

        string saveStatus;
        if (changedRenderers > 0)
        {
            EditorSceneManager.MarkSceneDirty(scene);
            if (save)
                saveStatus = EditorSceneManager.SaveScene(scene) ? "saved" : "save failed";
            else
                saveStatus = "marked dirty (not saved)";
        }
        else
        {
            saveStatus = "unchanged (no save needed)";
        }

        string probesNote = applyProbesRule
            ? "applied (no LightProbeGroup or ReflectionProbe in scene)"
            : $"skipped (scene has {lightProbeCount} LightProbeGroup, {reflectionProbeCount} ReflectionProbe)";

        return $"ScenePerformancePass [{scene.name}]: visited {visited} active MeshRenderers, " +
               $"changed {changedRenderers} (flat shadows off: {shadowsDisabled}, " +
               $"lightProbeUsage off: {lightProbesDisabled}, reflectionProbeUsage off: {reflectionProbesDisabled}); " +
               $"probes rule {probesNote}; scene {saveStatus}.";
    }

    static bool IsPlayerRoot(GameObject root) =>
        root.name == "Player" || root.name == "PlayerMotorcycle";

    static int CountInScene<T>(T[] items, Scene scene) where T : Component
    {
        int count = 0;
        foreach (var item in items)
            if (item != null && item.gameObject.scene == scene)
                count++;
        return count;
    }
}
