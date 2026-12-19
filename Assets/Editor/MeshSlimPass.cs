using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// Strips inactive scene objects, unused vertex attributes, and CPU read/write on scene-referenced
// .asset meshes during throw-away batch WebGL mobile builds only (guarded by -slimMeshes + batch mode).
public static class MeshSlimPass
{
    const string CutShopName = "a咖美食_阿梅簡餐";

    static readonly HashSet<string> ProtectedNames = new HashSet<string>(StringComparer.Ordinal)
    {
        CutShopName,
        "engBuilding",
        "Player",
        "PlayerMotorcycle",
        "Traffic",
        "HUD",
    };

    public static string StripInactive(bool dryRun)
    {
        if (!dryRun)
        {
            string[] args = Environment.GetCommandLineArgs();
            if (!Application.isBatchMode || !args.Contains("-slimMeshes"))
                throw new InvalidOperationException("MeshSlimPass.StripInactive(false) requires batch mode and -slimMeshes.");
        }

        var sb = new StringBuilder();
        sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "MeshSlimPass.StripInactive ({0})", dryRun ? "dry-run" : "applied"));

        if (dryRun)
        {
            int sceneCount = SceneManager.sceneCount;
            for (int i = 0; i < sceneCount; i++)
            {
                Scene scene = SceneManager.GetSceneAt(i);
                if (scene.isLoaded)
                    StripInactiveInScene(scene, true, sb);
            }
        }
        else
        {
            string[] scenePaths = EditorBuildSettingsScene.GetActiveSceneList(EditorBuildSettings.scenes);
            foreach (string scenePath in scenePaths)
            {
                Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
                StripInactiveInScene(scene, false, sb);
            }
        }

        return sb.ToString();
    }

    static void StripInactiveInScene(Scene scene, bool dryRun, StringBuilder sb)
    {
        GameObject[] roots = scene.GetRootGameObjects();

        // Find topmost inactive objects (activeSelf == false with null or activeInHierarchy parent).
        var targets = new List<GameObject>();
        for (int r = 0; r < roots.Length; r++)
            CollectTopmostInactive(roots[r].transform, targets);

        // Map every GameObject in each target's subtree to its owning topmost target.
        var goToTarget = new Dictionary<GameObject, GameObject>();
        for (int i = 0; i < targets.Count; i++)
        {
            GameObject target = targets[i];
            foreach (Transform t in target.GetComponentsInChildren<Transform>(true))
                goToTarget[t.gameObject] = target;
        }

        // Scan all MonoBehaviours in the scene (including inactive) for serialized references into target subtrees.
        var referencedTargets = new HashSet<GameObject>();
        if (targets.Count > 0)
        {
            for (int r = 0; r < roots.Length; r++)
            {
                foreach (MonoBehaviour mb in roots[r].GetComponentsInChildren<MonoBehaviour>(true))
                {
                    if (mb == null) continue;
                    goToTarget.TryGetValue(mb.gameObject, out GameObject mbOwnerTarget);

                    using (var so = new SerializedObject(mb))
                    {
                        SerializedProperty prop = so.GetIterator();
                        while (prop.NextVisible(true))
                        {
                            if (prop.propertyType != SerializedPropertyType.ObjectReference) continue;
                            UnityEngine.Object obj = prop.objectReferenceValue;
                            if (obj == null) continue;

                            // Handles GameObject, Transform, and any other Component references.
                            GameObject refGo = obj as GameObject ?? (obj as Component)?.gameObject;
                            if (refGo == null) continue;

                            if (goToTarget.TryGetValue(refGo, out GameObject refOwnerTarget) && refOwnerTarget != mbOwnerTarget)
                                referencedTargets.Add(refOwnerTarget);
                        }
                    }
                }
            }
        }

        int keptByRef = 0;
        int keptByName = 0;
        int keptByComponent = 0;
        var removedTargets = new List<GameObject>();

        for (int i = 0; i < targets.Count; i++)
        {
            GameObject target = targets[i];
            if (referencedTargets.Contains(target)) { keptByRef++; continue; }
            if (HasProtectedNameOrAncestor(target.transform)) { keptByName++; continue; }
            if (ContainsProtectedComponent(target)) { keptByComponent++; continue; }
            removedTargets.Add(target);
        }

        // Collect all GameObjects and Renderers in removed subtrees before destroying anything.
        var removedObjects = new HashSet<GameObject>();
        int removedRenderers = 0;
        for (int i = 0; i < removedTargets.Count; i++)
        {
            GameObject target = removedTargets[i];
            foreach (Transform t in target.GetComponentsInChildren<Transform>(true))
                removedObjects.Add(t.gameObject);
            removedRenderers += target.GetComponentsInChildren<Renderer>(true).Length;
        }

        // Compute mesh vertex+index bytes used ONLY by MeshFilters inside removed subtrees.
        var removedOnlyMeshes = new HashSet<Mesh>();
        var keptMeshes = new HashSet<Mesh>();
        for (int r = 0; r < roots.Length; r++)
        {
            foreach (MeshFilter mf in roots[r].GetComponentsInChildren<MeshFilter>(true))
            {
                Mesh mesh = mf.sharedMesh;
                if (mesh == null) continue;
                if (removedObjects.Contains(mf.gameObject))
                    removedOnlyMeshes.Add(mesh);
                else
                    keptMeshes.Add(mesh);
            }
        }
        removedOnlyMeshes.ExceptWith(keptMeshes);

        long removedOnlyMeshBytes = 0;
        foreach (Mesh mesh in removedOnlyMeshes)
            removedOnlyMeshBytes += ComputeMeshDataBytes(mesh);

        if (!dryRun && removedTargets.Count > 0)
        {
            var unpackedRoots = new HashSet<GameObject>();
            for (int i = 0; i < removedTargets.Count; i++)
            {
                GameObject target = removedTargets[i];
                if (target == null) continue;

                if (PrefabUtility.IsPartOfPrefabInstance(target))
                {
                    GameObject outermostRoot = PrefabUtility.GetOutermostPrefabInstanceRoot(target);
                    if (outermostRoot != null && unpackedRoots.Add(outermostRoot))
                        PrefabUtility.UnpackPrefabInstance(outermostRoot, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                }

                // Re-evaluate target after unpacking (unpacking preserves the same GameObjects).
                if (target != null && !target.activeSelf)
                    UnityEngine.Object.DestroyImmediate(target);
            }

            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene))
                throw new InvalidOperationException("Failed to save scene after stripping inactive objects: " + scene.path);
        }

        int keptTotal = keptByRef + keptByName + keptByComponent;
        string sceneLabel = string.IsNullOrEmpty(scene.name) ? scene.path : scene.name;
        sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "Scene: {0}", sceneLabel));
        sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "  Targets (topmost inactive): {0}", targets.Count));
        sb.AppendLine(string.Format(
            CultureInfo.InvariantCulture,
            "  Kept: {0} (referenced: {1}, protected name: {2}, protected component: {3})",
            keptTotal, keptByRef, keptByName, keptByComponent));
        sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "  Removed targets: {0}", removedTargets.Count));
        sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "  Removed objects (all descendants): {0}", removedObjects.Count));
        sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "  Removed renderers: {0}", removedRenderers));
        sb.AppendLine(string.Format(
            CultureInfo.InvariantCulture,
            "  Removed-only mesh data (approx): {0} bytes ({1:F2} MB, {2} meshes)",
            removedOnlyMeshBytes, removedOnlyMeshBytes / 1048576.0, removedOnlyMeshes.Count));
    }

    static void CollectTopmostInactive(Transform t, List<GameObject> targets)
    {
        if (!t.gameObject.activeSelf)
        {
            targets.Add(t.gameObject);
            return;
        }

        int childCount = t.childCount;
        for (int i = 0; i < childCount; i++)
            CollectTopmostInactive(t.GetChild(i), targets);
    }

    static bool HasProtectedNameOrAncestor(Transform t)
    {
        while (t != null)
        {
            if (ProtectedNames.Contains(t.name)) return true;
            t = t.parent;
        }
        return false;
    }

    static bool ContainsProtectedComponent(GameObject target)
    {
        return target.GetComponentInChildren<Camera>(true) != null
            || target.GetComponentInChildren<Light>(true) != null
            || target.GetComponentInChildren<AudioSource>(true) != null
            || target.GetComponentInChildren<TrafficSystem>(true) != null
            || target.GetComponentInChildren<TrafficLightController>(true) != null;
    }

    static long ComputeMeshDataBytes(Mesh mesh)
    {
        long stride = 0;
        VertexAttributeDescriptor[] attrs = mesh.GetVertexAttributes();
        for (int i = 0; i < attrs.Length; i++)
            stride += (long)FormatBytes(attrs[i].format) * attrs[i].dimension;

        long indexCount = 0;
        int subMeshCount = mesh.subMeshCount;
        for (int s = 0; s < subMeshCount; s++)
            indexCount += mesh.GetIndexCount(s);

        return stride * mesh.vertexCount + indexCount * 2L;
    }

    public static string Apply(bool dryRun)
    {
        if (!dryRun)
        {
            string[] args = Environment.GetCommandLineArgs();
            if (!Application.isBatchMode || !args.Contains("-slimMeshes"))
                throw new InvalidOperationException("MeshSlimPass.Apply(false) requires batch mode and -slimMeshes.");
        }

        var candidateMeshes = new HashSet<Mesh>();
        var meshesWithBumpMap = new HashSet<Mesh>();
        var skipCollider = new HashSet<Mesh>();
        var skipCutShop = new HashSet<Mesh>();
        var skipTraffic = new HashSet<Mesh>();

        if (dryRun)
        {
            int sceneCount = SceneManager.sceneCount;
            for (int i = 0; i < sceneCount; i++)
            {
                Scene scene = SceneManager.GetSceneAt(i);
                if (scene.isLoaded)
                    ScanScene(scene, candidateMeshes, meshesWithBumpMap, skipCollider, skipCutShop, skipTraffic);
            }
        }
        else
        {
            string[] scenePaths = EditorBuildSettingsScene.GetActiveSceneList(EditorBuildSettings.scenes);
            foreach (string scenePath in scenePaths)
            {
                Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
                ScanScene(scene, candidateMeshes, meshesWithBumpMap, skipCollider, skipCutShop, skipTraffic);
            }
        }

        int processed = 0;
        int skippedCollider = 0;
        int skippedCutShop = 0;
        int skippedTraffic = 0;
        int skippedNotReadable = 0;
        long tangentBytesRemoved = 0;
        long uv2BytesRemoved = 0;
        long cpuCopyBytesFreed = 0;

        foreach (Mesh mesh in candidateMeshes)
        {
            if (mesh == null) continue;
            if (skipCollider.Contains(mesh)) { skippedCollider++; continue; }
            if (skipCutShop.Contains(mesh)) { skippedCutShop++; continue; }
            if (skipTraffic.Contains(mesh)) { skippedTraffic++; continue; }
            if (!mesh.isReadable) { skippedNotReadable++; continue; }

            bool stripTangent = mesh.HasVertexAttribute(VertexAttribute.Tangent) && !meshesWithBumpMap.Contains(mesh);
            bool stripUv2 = mesh.HasVertexAttribute(VertexAttribute.TexCoord1);

            if (stripTangent) tangentBytesRemoved += (long)mesh.vertexCount * 16L;
            if (stripUv2) uv2BytesRemoved += (long)mesh.vertexCount * 8L;
            cpuCopyBytesFreed += ComputeRemainingVertexBufferBytes(mesh, stripTangent, stripUv2);

            if (!dryRun)
            {
                if (stripTangent) mesh.tangents = null;
                if (stripUv2) mesh.uv2 = null;

                using (var so = new SerializedObject(mesh))
                {
                    SerializedProperty readableProp = so.FindProperty("m_IsReadable");
                    if (readableProp != null) readableProp.boolValue = false;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }
                EditorUtility.SetDirty(mesh);
            }

            processed++;
        }

        if (!dryRun)
            AssetDatabase.SaveAssets();

        var sb = new StringBuilder();
        sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "MeshSlimPass ({0})", dryRun ? "dry-run" : "applied"));
        sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "Meshes processed: {0}", processed));
        sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "Skipped (a - MeshCollider): {0}", skippedCollider));
        sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "Skipped (b - {0}): {1}", CutShopName, skippedCutShop));
        sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "Skipped (c - TrafficSystem): {0}", skippedTraffic));
        sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "Skipped (d - already non-readable): {0}", skippedNotReadable));
        sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "Tangent bytes removed: {0} ({1:F2} MB)", tangentBytesRemoved, tangentBytesRemoved / 1048576.0));
        sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "UV2 bytes removed: {0} ({1:F2} MB)", uv2BytesRemoved, uv2BytesRemoved / 1048576.0));
        sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "CPU copy bytes no longer kept: {0} ({1:F2} MB)", cpuCopyBytesFreed, cpuCopyBytesFreed / 1048576.0));
        return sb.ToString();
    }

    static void ScanScene(
        Scene scene,
        HashSet<Mesh> candidateMeshes,
        HashSet<Mesh> meshesWithBumpMap,
        HashSet<Mesh> skipCollider,
        HashSet<Mesh> skipCutShop,
        HashSet<Mesh> skipTraffic)
    {
        GameObject[] roots = scene.GetRootGameObjects();
        for (int r = 0; r < roots.Length; r++)
        {
            GameObject root = roots[r];

            foreach (MeshFilter mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                Mesh mesh = mf.sharedMesh;
                if (!IsAssetMesh(mesh)) continue;

                candidateMeshes.Add(mesh);

                if (IsUnderNamedObject(mf.transform, CutShopName))
                    skipCutShop.Add(mesh);

                if (!meshesWithBumpMap.Contains(mesh) && mf.TryGetComponent(out MeshRenderer mr))
                {
                    Material[] mats = mr.sharedMaterials;
                    if (mats != null)
                    {
                        for (int m = 0; m < mats.Length; m++)
                        {
                            Material mat = mats[m];
                            if (mat != null && mat.HasTexture("_BumpMap") && mat.GetTexture("_BumpMap") != null)
                            {
                                meshesWithBumpMap.Add(mesh);
                                break;
                            }
                        }
                    }
                }
            }

            foreach (MeshCollider mc in root.GetComponentsInChildren<MeshCollider>(true))
            {
                if (mc.sharedMesh != null)
                    skipCollider.Add(mc.sharedMesh);
            }

            foreach (TrafficSystem ts in root.GetComponentsInChildren<TrafficSystem>(true))
                CollectTrafficSystemMeshes(ts, skipTraffic);
        }
    }

    static void CollectTrafficSystemMeshes(TrafficSystem ts, HashSet<Mesh> skipTraffic)
    {
        var visitedRoots = new HashSet<GameObject>();
        using (var so = new SerializedObject(ts))
        {
            SerializedProperty prop = so.GetIterator();
            while (prop.NextVisible(true))
            {
                if (prop.propertyType != SerializedPropertyType.ObjectReference) continue;
                UnityEngine.Object obj = prop.objectReferenceValue;
                if (obj == null) continue;

                // Handle both direct GameObject references and Component references (e.g. TrafficVehicle, Pedestrian prefabs).
                GameObject go = obj as GameObject ?? (obj as Component)?.gameObject;
                if (go == null || go == ts.gameObject) continue;

                GameObject root = PrefabUtility.IsPartOfPrefabAsset(go) ? go.transform.root.gameObject : go;
                if (!visitedRoots.Add(root)) continue;

                foreach (MeshFilter mf in root.GetComponentsInChildren<MeshFilter>(true))
                    if (mf.sharedMesh != null) skipTraffic.Add(mf.sharedMesh);
                foreach (SkinnedMeshRenderer smr in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    if (smr.sharedMesh != null) skipTraffic.Add(smr.sharedMesh);
            }
        }
    }

    static bool IsAssetMesh(Mesh mesh)
    {
        if (mesh == null) return false;
        string path = AssetDatabase.GetAssetPath(mesh);
        return !string.IsNullOrEmpty(path) && path.EndsWith(".asset", StringComparison.OrdinalIgnoreCase);
    }

    static bool IsUnderNamedObject(Transform t, string targetName)
    {
        while (t != null)
        {
            if (t.name == targetName) return true;
            t = t.parent;
        }
        return false;
    }

    static long ComputeRemainingVertexBufferBytes(Mesh mesh, bool stripTangent, bool stripUv2)
    {
        long stride = 0;
        VertexAttributeDescriptor[] attrs = mesh.GetVertexAttributes();
        for (int i = 0; i < attrs.Length; i++)
        {
            VertexAttribute attr = attrs[i].attribute;
            if (stripTangent && attr == VertexAttribute.Tangent) continue;
            if (stripUv2 && attr == VertexAttribute.TexCoord1) continue;
            stride += (long)FormatBytes(attrs[i].format) * attrs[i].dimension;
        }
        return stride * mesh.vertexCount;
    }

    static int FormatBytes(VertexAttributeFormat format)
    {
        switch (format)
        {
            case VertexAttributeFormat.Float32: return 4;
            case VertexAttributeFormat.Float16:
            case VertexAttributeFormat.UNorm16:
            case VertexAttributeFormat.SNorm16:
            case VertexAttributeFormat.UInt16:
            case VertexAttributeFormat.SInt16: return 2;
            default: return 1;
        }
    }
}
