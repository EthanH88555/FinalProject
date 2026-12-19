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

        int batched = 0;
        int culled = 0;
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
            if (!EnvironmentRoot(root.name)) continue;

            buffer.Clear();
            root.GetComponentsInChildren(false, buffer);
            foreach (var renderer in buffer)
            {
                if (!renderer || !renderer.enabled || Protected(renderer.transform)) continue;
                visited++;

                bool changed = false;

                // Flat paint, paving, and markings cast no visible shadow and only add shadow-pass draw calls.
                // Only near the ground: a thin slab up high (bridge deck, canopy, bench seat) still shades what is below.
                var size = renderer.bounds.size;
                float extent = Mathf.Max(size.x, Mathf.Max(size.y, size.z));
                var mesh = renderer.GetComponent<MeshFilter>()?.sharedMesh;
                if (mesh && mesh.name == "Sphere" && AssetDatabase.GetAssetPath(mesh) == "Library/unity default resources" &&
                    (renderer.name is "Broad_Crown" or "Crown_Lobe" or "Shrub" or "Bank_Hedge" or
                        "Trimmed_Hedge_Rim" or "Globe_Lamp" or "White_Globe_Lamp"))
                {
                    var filter = renderer.GetComponent<MeshFilter>();
                    filter.sharedMesh = StreetDetailMeshes.Sphere();
                    if (PrefabUtility.IsPartOfPrefabInstance(filter))
                        PrefabUtility.RecordPrefabInstancePropertyModifications(filter);
                    EditorUtility.SetDirty(filter);
                    changed = true;
                }
                if (mesh && mesh.name == "StreetScooter_Far")
                {
                    var near = renderer.transform.parent.GetComponent<MeshRenderer>();
                    if (near && renderer.sharedMaterial != near.sharedMaterial)
                    {
                        renderer.sharedMaterials = near.sharedMaterials;
                        changed = true;
                    }
                }
                // Limit vertex duplication to inexpensive, fixed street geometry.
                if (mesh && mesh.vertexCount <= 100 &&
                    (root.name is "ShennongRoad" or "DistrictRoads" or "Road" or "Sidewalks") &&
                    (renderer.name is "Rung" or "Bar" or "Post" or "Crosswalk_Bar" or "Sep" or "Guide_Dash" or
                        "Dash" or "Cross_Dash" or "Parking_Line" or "Curb_Road" or "Curb_End" or "Railing" or
                        "Pillar" or "PlanterRim" or "TreePit" or "Bracket" or "Gutter"))
                {
                    var go = renderer.gameObject;
                    var flags = GameObjectUtility.GetStaticEditorFlags(go);
                    if ((flags & StaticEditorFlags.BatchingStatic) == 0)
                    {
                        GameObjectUtility.SetStaticEditorFlags(go, flags | StaticEditorFlags.BatchingStatic);
                        if (PrefabUtility.IsPartOfPrefabInstance(go))
                            PrefabUtility.RecordPrefabInstancePropertyModifications(go);
                        batched++;
                        changed = true;
                    }
                }
                bool tree = mesh && mesh.name.StartsWith("Tree_");
                bool distantTree = tree && (mesh.name.EndsWith("_LOD1") || mesh.name.EndsWith("_LOD2"));
                if (mesh && extent > 0 && extent <= 4f && Detail(renderer.name) &&
                    !renderer.GetComponentInParent<LODGroup>() && !renderer.GetComponentInChildren<LODGroup>(true))
                {
                    var group = renderer.gameObject.AddComponent<LODGroup>();
                    // Keep even the smallest fittings visible out to roughly 30 m at 72 degrees.
                    group.SetLODs(new[] { new LOD(Mathf.Min(.012f, extent * .022f), new Renderer[] { renderer }) });
                    group.RecalculateBounds();
                    culled++;
                    changed = true;
                }
                if ((distantTree || (!tree && (extent < .6f ||
                     (size.y < FlatHeightLimit && renderer.bounds.min.y < GroundHeightLimit)))) &&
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
               $"changed {changedRenderers} (static: {batched}, detail LODs: {culled}, shadows off: {shadowsDisabled}, " +
               $"lightProbeUsage off: {lightProbesDisabled}, reflectionProbeUsage off: {reflectionProbesDisabled}); " +
               $"probes rule {probesNote}; scene {saveStatus}.";
    }

    // Explicit scene roots keep runtime spawns and player hierarchies out of the pass.
    static bool EnvironmentRoot(string name) => name is
        "Road" or "ShennongRoad" or "DistrictRoads" or "Sidewalks" or "StreetFurniture" or
        "CampusAvenueMarkings" or "CampusFrontage" or "CampusTrees" or "CampusPavingSkirts" or
        "CCU_CampusBridge_Additions" or "CCU_Gate_Additions" or "ShennongShops" or "Ground" or "engBuilding";

    static bool Protected(Transform t)
    {
        for (; t; t = t.parent)
            if (t.name is "a咖美食_阿梅簡餐" or "Player" or "PlayerMotorcycle" or "StreetColliders" ||
                t.name.Contains("Traffic") || t.name.Contains("Treasure") || t.name.Contains("Delivery") ||
                t.name.Contains("Barrier") || t.name.Contains("GateEntranceSequence") ||
                t.GetComponent<Rigidbody>() || t.GetComponent<Animator>()) return true;
        return false;
    }

    static bool Detail(string name) => name is "Rung" or "Bar" or "Post" or "Bracket" or
        "PlanterRim" or "Black_Iron_Fence_Bar" or "Parapet_Post_Cap" or "Stone_Parapet_Post" or
        "Railing" or "Pillar" or "Spoke" or "Hanger";

    static int CountInScene<T>(T[] items, Scene scene) where T : Component
    {
        int count = 0;
        foreach (var item in items)
            if (item != null && item.gameObject.scene == scene)
                count++;
        return count;
    }
}
