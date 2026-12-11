using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// Tools → 樹木 → 換掉校園的舊樹
///
/// The campus generators (CCU_Gate_Additions, CCU_CampusBridge_Additions) made their trees out of a cylinder trunk and
/// sphere crowns. This finds those trees (a bark-coloured cylinder with leaf-coloured spheres above it) and puts a
/// Tree.prefab of about the same height in their place, under the scene root object CampusTrees.
/// Nothing old is deleted: the old trunk and crowns only get their MeshRenderer turned off (the GameObjects stay
/// active, so the tool still finds them when it runs again). Some of them are drawn by a merged "…_Baked_N" mesh;
/// that renderer is turned off too, and anything else merged into it (the avenue's roadside hedges) gets its own
/// renderer back. Running it again replaces CampusTrees. If the campus generators are run again and bring the old
/// trees back, run this again.
/// </summary>
public static partial class TreeBuilder
{
    const string CampusRoot = "CampusTrees";
    static readonly string[] CampusScopes = { "CCU_Gate_Additions", "CCU_CampusBridge_Additions" };
    static readonly Regex BarkMat = new(@"bark|trunk", RegexOptions.IgnoreCase);
    static readonly Regex LeafMat = new(@"hedge_green|sunlit_leaves|foliage|leaves|canopy_green", RegexOptions.IgnoreCase);

    [MenuItem("Tools/樹木/換掉校園的舊樹")]
    static void CampusMenu()
    {
        try
        {
            var msg = ReplaceCampusTrees();
            Debug.Log(msg);
            EditorUtility.DisplayDialog("樹木", msg, "OK");
        }
        catch (Exception e) { EditorUtility.DisplayDialog("樹木", e.Message, "OK"); throw; }
    }

    class OldTree
    {
        public MeshRenderer Trunk;
        public readonly List<MeshRenderer> Crowns = new();
        public Bounds TrunkB;
        public float Top, Width;
    }

    public static string ReplaceCampusTrees(bool dryRun = false)
    {
        if (Application.isPlaying) throw new Exception("請先離開 Play 模式再執行（Play 模式中的修改都會消失）。");
        var scene = EditorSceneManager.GetActiveScene();
        var treePf = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Prefabs/{Street.Prefab}.prefab")
                     ?? throw new Exception("找不到 Assets/Prefabs/Tree.prefab，請先執行 Tools → 樹木 → 重新產生樹木模型。");
        var roots = scene.GetRootGameObjects();
        var scopes = roots.Where(r => CampusScopes.Contains(r.name) && r.activeInHierarchy).ToList();
        if (scopes.Count == 0) throw new Exception("場景裡找不到 CCU_Gate_Additions／CCU_CampusBridge_Additions。");

        // trees this tool placed last time (their old trees have their renderers off already)
        var oldRoot = roots.FirstOrDefault(r => r.name == CampusRoot);
        var placedBefore = oldRoot ? oldRoot.GetComponentsInChildren<Transform>(true).Where(t => t.parent == oldRoot.transform).Select(t => t.position).ToList() : new List<Vector3>();

        var renderers = scopes.SelectMany(s => s.GetComponentsInChildren<MeshRenderer>(false)).ToList();
        string MeshName(Component r) => MeshOf(r) ? MeshOf(r).name : "";
        string MatName(Renderer r) => r.sharedMaterial ? r.sharedMaterial.name : "";
        var trunks = renderers.Where(r => MeshName(r) == "Cylinder" && BarkMat.IsMatch(MatName(r))).ToList();
        var crowns = renderers.Where(r => MeshName(r) == "Sphere" && LeafMat.IsMatch(MatName(r))).ToList();

        // each crown to the nearest trunk under it
        var trees = trunks.Select(t => new OldTree { Trunk = t, TrunkB = WorldBounds(t) }).ToList();
        foreach (var c in crowns)
        {
            var cb = WorldBounds(c);
            if (cb.min.y < 1.2f) continue;   // hedges, flower beds
            OldTree best = null;
            float bestD = float.MaxValue;
            foreach (var t in trees)
            {
                if (cb.center.y < t.TrunkB.center.y) continue;
                float d = new Vector2(cb.center.x - t.TrunkB.center.x, cb.center.z - t.TrunkB.center.z).magnitude;
                if (d < Mathf.Max(2.5f, cb.extents.x * .8f) && d < bestD) { bestD = d; best = t; }
            }
            best?.Crowns.Add(c);
        }
        trees.RemoveAll(t => t.Crowns.Count == 0);
        foreach (var t in trees)
        {
            t.Top = t.Crowns.Max(c => WorldBounds(c).max.y);
            t.Width = t.Crowns.Max(c =>
            {
                var b = WorldBounds(c);
                return new Vector2(b.center.x - t.TrunkB.center.x, b.center.z - t.TrunkB.center.z).magnitude + b.extents.x;
            }) * 2f;
        }

        // parts drawn by a merged mesh: turn that off and give the rest of it its own renderers back
        var bakedOff = new HashSet<MeshRenderer>();
        var restored = new List<MeshRenderer>();
        var skipped = 0;
        var placeable = new List<OldTree>();
        var parts = new HashSet<MeshRenderer>(trees.SelectMany(t => t.Crowns.Append(t.Trunk)));
        foreach (var t in trees)
        {
            bool individual = t.Trunk.enabled || t.Crowns.Any(c => c.enabled);
            bool before = placedBefore.Any(p => new Vector2(p.x - t.TrunkB.center.x, p.z - t.TrunkB.center.z).magnitude < .3f);
            bool baked = true;
            foreach (var part in t.Crowns.Append(t.Trunk).Where(p => !p.enabled))
            {
                var merged = FindBaked(part, parts, out var others);
                if (merged == null) { if (!before) baked = false; continue; }
                bakedOff.Add(merged);
                foreach (var o in others) if (!restored.Contains(o)) restored.Add(o);
            }
            if (individual || before || baked) placeable.Add(t);
            else skipped++;
        }

        if (dryRun)
            return $"（試算）會換掉 {placeable.Count} 棵、關掉 {bakedOff.Count} 個合併網格（{string.Join(", ", bakedOff.Select(b => b.name))}）、" +
                   $"還原 {restored.Count} 個（{string.Join(", ", restored.Select(r => r.name).Distinct())}）、沒顯示而跳過 {skipped} 棵；" +
                   $"樹幹 {trunks.Count}、樹冠 {crowns.Count}（配到樹的 {trees.Sum(t => t.Crowns.Count)}）";

        Undo.SetCurrentGroupName("換掉校園的舊樹");
        int undo = Undo.GetCurrentGroup();
        foreach (var t in placeable)
            foreach (var r in t.Crowns.Append(t.Trunk))
                if (r.enabled) { Undo.RecordObject(r, "hide old tree"); r.enabled = false; }
        foreach (var b in bakedOff) if (b.enabled) { Undo.RecordObject(b, "hide merged trees"); b.enabled = false; }
        foreach (var r in restored) if (!r.enabled) { Undo.RecordObject(r, "show merged part"); r.enabled = true; }

        if (oldRoot) Undo.DestroyObjectImmediate(oldRoot);
        var root = new GameObject(CampusRoot);
        Undo.RegisterCreatedObjectUndo(root, "CampusTrees");
        float newTop = Street.CrownCenter.y + Street.CrownRadius.y;
        float newWidth = Mathf.Max(Street.CrownRadius.x, Street.CrownRadius.z) * 2f;
        foreach (var t in placeable.OrderBy(t => t.TrunkB.center.z).ThenBy(t => t.TrunkB.center.x))
        {
            var foot = new Vector3(t.TrunkB.center.x, t.TrunkB.min.y, t.TrunkB.center.z);
            float scale = Mathf.Clamp(Mathf.Lerp(t.Top / newTop, t.Width / newWidth, .35f), .7f, 1.6f);
            var go = (GameObject)PrefabUtility.InstantiatePrefab(treePf, root.transform);
            go.transform.SetPositionAndRotation(foot, Quaternion.Euler(0f, Mathf.Repeat(foot.x * 53.1f + foot.z * 17.3f, 360f), 0f));
            go.transform.localScale = Vector3.one * scale;
        }
        Undo.CollapseUndoOperations(undo);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        return $"校園的樹：換掉 {placeable.Count} 棵（場景根物件 {CampusRoot}），關掉 {bakedOff.Count} 個合併網格、" +
               $"還原 {restored.Count} 個合併網格裡的其他物件" + (skipped > 0 ? $"；{skipped} 棵原本就沒有顯示，沒有換" : "") +
               "；場景已存檔。舊的樹只關掉 MeshRenderer，沒有刪除。";
    }

    // The "…_Baked_N" mesh that draws this (renderer-off) part: in the part's group, a mesh with the same material whose
    // vertex count is the sum of all renderer-off pieces with that material there. Also returns those pieces that
    // aren't old tree parts (they need their own renderer back when the merged mesh goes).
    static MeshRenderer FindBaked(MeshRenderer part, HashSet<MeshRenderer> treeParts, out List<MeshRenderer> others)
    {
        others = new List<MeshRenderer>();
        var mat = part.sharedMaterial;
        for (var group = part.transform.parent; group != null; group = group.parent)
        {
            var all = group.GetComponentsInChildren<MeshRenderer>(false);
            var bakedCandidates = all.Where(r => r.sharedMaterial == mat && r.sharedMaterials.Length == 1
                                                 && MeshOf(r) && MeshOf(r).name.Contains("_Baked_")).ToList();
            if (bakedCandidates.Count == 0) continue;
            var sources = all.Where(r => !r.enabled && r.sharedMaterial == mat && !bakedCandidates.Contains(r)
                                          && MeshOf(r) && !MeshOf(r).name.Contains("_Baked_")).ToList();
            int sum = sources.Sum(r => MeshOf(r).vertexCount);
            foreach (var b in bakedCandidates)
                if (MeshOf(b).vertexCount == sum && sources.Contains(part))
                {
                    // the rest gets its own renderer back; leaf balls that didn't go with a trunk stay hidden
                    others = sources.Where(s => !treeParts.Contains(s) && !(MeshOf(s).name == "Sphere" && LeafMat.IsMatch(mat.name))).ToList();
                    return b;
                }
            return null;   // the nearest group with merged meshes doesn't account for it: leave it
        }
        return null;
    }

    static Mesh MeshOf(Component c) => c.TryGetComponent(out MeshFilter f) ? f.sharedMesh : null;

    static Bounds WorldBounds(Component r)
    {
        var mesh = MeshOf(r);
        var lb = mesh.bounds;
        var m = r.transform.localToWorldMatrix;
        var b = new Bounds(m.MultiplyPoint3x4(lb.center), Vector3.zero);
        for (int i = 0; i < 8; i++)
            b.Encapsulate(m.MultiplyPoint3x4(lb.center + Vector3.Scale(lb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1))));
        return b;
    }
}
