using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

// ShennongRoadBuilder, part: in-place edits of the prefab and scene: round corners at B / the origin / the gate, removals, one-junction rebuild, main mesh. Moved unchanged from ShennongRoadBuilder.cs.
public static partial class ShennongRoadBuilder
{
    // ───────────────────────── round corners at B and the origin (2026/12/10) ─────────────────────────
    // Both junctions sit in the original road, which lives in the scene: B's corner pieces are in the prefab
    // (Junction_B_*) but the main road's kerbs, gutters and sidewalks beside it are scene objects, and the origin
    // (神農一街／二街, not in Junctions) is all scene. This menu
    //  1. rounds B's corners in the prefab (RoundCornersInPrefab, only B),
    //  2. shortens the scene's strips beside both junctions where the arcs begin (Trim, like CutOldRoad),
    //  3. switches off (does not delete) the old square-corner pieces and anything else standing on the new arc
    //     or asphalt (corner landings, kerbs across the end, tactile paving, shrubs),
    //  4. builds the origin's four round corners in the scene under /Sidewalks/RoundCorners_Origin
    //     (meshes in OriginCornersMeshPath), and saves the scene.
    // Running it again is safe: nothing is left to shorten, and the origin's corners are replaced.

    const string OriginCornersMeshPath = "Assets/Road/Meshes/OriginCorners_Meshes.asset";
    const string OriginCornersName = "RoundCorners_Origin";
    const float OriginCornerR = 6f;   // as big as the 6.25 m sidewalk allows, like B, C and S (right turns stay 5 m+ clear)

    // the origin as BuildRoundCorner sees it: side-street asphalt (and the kerb across the sidewalk's end) at |z| 7.35,
    // no sidewalks on the side streets, no crosswalk across 神農路 (the median runs through: Minor makes Full false)
    static Junction OriginJunction => new Junction
    {
        Name = "Origin", Z = 0f, Hw = 4.1f, West = true, East = true, Minor = true, NoSidewalk = true, CornerR = OriginCornerR,
    };

    [MenuItem("Tools/神農路/原點與 B 路口轉角修成圓角（會修改並儲存主場景）")]
    static void RoundOriginAndBCornersMenu()
    {
        try
        {
            Debug.Log(RoundOriginAndBCorners(true) +
                      "\n之後請執行 Tools → 交通 → 只更新路網、Tools → 小地圖 → 重新產生小地圖。");
        }
        catch (Exception e) { EditorUtility.DisplayDialog("原點與 B 路口轉角修成圓角", e.Message, "OK"); throw; }
    }

    // save = false leaves the scene changes unsaved (and undoable) to look at first; the prefab is saved either way
    public static string RoundOriginAndBCorners(bool save)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new Exception("請先離開 Play 模式再執行。");
        var scene = EditorSceneManager.GetActiveScene();
        if (!GameObject.Find("/Sidewalks") || !GameObject.Find("/Road"))
            throw new Exception("請先開啟主場景 FirstPerson_CCU_Gate（找不到 Sidewalks／Road）。");
        var b = Junctions.First(j => j.Name.StartsWith("B_"));
        var log = new List<string>();

        // 1. the prefab
        var (done, _) = RoundCornersInPrefab(j => j == b, false);
        log.Add($"Prefab：{string.Join("、", done)} 路口的轉角換成圓角");

        // 2–4. the scene
        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("原點與 B 路口轉角修成圓角");
        int group = Undo.GetCurrentGroup();
        LoadAssets();
        RoundCornersInScene(b, log);
        RoundCornersInScene(OriginJunction, log);
        BuildOriginCorners(log);
        Undo.CollapseUndoOperations(group);
        EditorSceneManager.MarkSceneDirty(scene);
        if (save && !EditorSceneManager.SaveScene(scene)) throw new Exception("場景存檔失敗");
        return "原點與 B 路口轉角修成圓角：\n" + string.Join("\n", log);
    }

    // Shortens the scene's strips beside junction j to where its arcs begin and switches off what stands where the
    // arcs, the kerb and the new asphalt go.
    static void RoundCornersInScene(Junction j, List<string> log)
    {
        var items = new List<Transform>();
        foreach (var n in new[] { "Road", "Sidewalks", "StreetFurniture" })
        {
            var r = GameObject.Find("/" + n);
            if (r) Collect(r.transform, items);
        }
        float R = j.CornerR, kz = j.Sw, h = kz + R, cu = KerbX + R;
        int trimmed = 0;
        var off = new List<string>();
        foreach (var t in items)
        {
            if (!t || !t.gameObject.activeInHierarchy || t.name.StartsWith("Asphalt") || t.name.StartsWith("Ground")) continue;
            if (t.parent && t.parent.name == "RoundCorner") continue;   // the origin's new corners (when run again)
            bool instance = PrefabUtility.IsAnyPrefabInstanceRoot(t.gameObject);
            var bnd = WorldBounds(t);
            if (!instance && bnd.size == Vector3.zero) continue;
            Vector3 c = instance ? t.position : bnd.center;
            int side = c.x < -2.8f ? -1 : c.x > 2.8f ? 1 : 0;
            if (side == 0 || !Applies(j, side)) continue;

            // the straight strips along 神農路: they now stop where the arcs begin
            if (Linear.TryGetValue(t.name, out var f) && f != F.Edge && f != F.MedianCurb && f != F.MedianGrass && f != F.MedianYellow)
            {
                if (bnd.size.x > 3f) continue;
                if (Trim(t, bnd, j.Z - h, j.Z + h)) trimmed++;
                continue;
            }
            // anything else whose middle is in a corner square, on the new kerb or outside it (asphalt): switch off
            float u = Mathf.Abs(c.x), v = Mathf.Abs(c.z - j.Z);
            if (u < KerbX - .5f || u > cu || v < kz - .3f || v > kz + R) continue;
            if (v < kz && u > 11f) continue;   // the crosswalk across the side street (x 11–15) stays
            float d = Mathf.Sqrt((cu - u) * (cu - u) + (kz + R - v) * (kz + R - v));
            // the square corner's own pieces go (the corner planter is rebuilt along the arc, see BuildOriginCorners);
            // lamps, trees and the like stay unless they stand on the new kerb or beyond, wide things (shrubs) keep 0.3 m clear
            bool squarePiece = t.name == "CornerLanding" || t.name == "Curb_Cross" || t.name == "Tactile" || t.name == "Sidewalk_Cross" || t.name == "Planter";
            if (!squarePiece && d < R - .25f - (instance ? 0f : .3f)) continue;   // stays on the sidewalk inside the arc
            Undo.RecordObject(t.gameObject, "switch off");
            t.gameObject.SetActive(false);
            off.Add(t.name);
        }
        log.Add($"場景 {j.Name} 路口（z = {j.Z}）：截短 {trimmed} 段路緣石／水溝／人行道，停用 {off.Count} 個舊物件" +
                (off.Count > 0 ? "（" + string.Join("、", off.GroupBy(x => x).Select(g => g.Count() > 1 ? $"{g.Key}×{g.Count()}" : g.Key)) + "）" : ""));
    }

    // The origin's four round corners, in the scene (the origin is not part of the prefab).
    static void BuildOriginCorners(List<string> log)
    {
        var sidewalks = GameObject.Find("/Sidewalks").transform;
        if (sidewalks.position != Vector3.zero || sidewalks.rotation != Quaternion.identity || sidewalks.lossyScale != Vector3.one)
            throw new Exception("Sidewalks 物件不在原點（位置、旋轉、縮放），圓角會放錯位置。");
        var old = sidewalks.Find(OriginCornersName);
        if (old) Undo.DestroyObjectImmediate(old.gameObject);
        meshes.Clear();
        var g = Group(OriginCornersName, sidewalks);
        var j = OriginJunction;
        // the corner planters (soil strip on the inner sidewalk, x 10.5–12.6, between the corner and the scooter bays)
        // were switched off by RoundCornersInScene: each comes back cut along the arc, clear of the new kerb
        var planters = sidewalks.GetComponentsInChildren<Transform>(true)
            .Where(t => t.name == "Planter" && !t.gameObject.activeSelf && t.GetComponent<Renderer>()).ToList();
        int planted = 0;
        float R = j.CornerR, cu = KerbX + R, cv = j.Sw + R, inner = R - .25f;
        foreach (int s in new[] { -1, 1 })
            foreach (int n in new[] { -1, 1 })
            {
                var corner = Group("RoundCorner", g);
                BuildRoundCorner(corner, j, s, n, 9f * .85f);   // the origin's stripes are centred on z = 0
                var old2 = planters.FirstOrDefault(t =>
                {
                    var c = t.GetComponent<Renderer>().bounds.center;
                    return Mathf.Sign(c.x) == s && Mathf.Sign(c.z) == n && Mathf.Abs(c.z) < cv + 3f;
                });
                if (!old2) continue;
                var r = old2.GetComponent<Renderer>();
                var pb = r.bounds;
                // the planter's rectangle (u = |x|, v = |z|) ∩ the disc inside the kerb (chords of a 96-gon: a bit inside it)
                var poly = Rect(Mathf.Abs(pb.min.x) < Mathf.Abs(pb.max.x) ? Mathf.Abs(pb.min.x) : Mathf.Abs(pb.max.x),
                                Mathf.Max(Mathf.Abs(pb.min.x), Mathf.Abs(pb.max.x)),
                                Mathf.Min(Mathf.Abs(pb.min.z), Mathf.Abs(pb.max.z)), Mathf.Max(Mathf.Abs(pb.min.z), Mathf.Abs(pb.max.z)));
                for (int k = 0; k < 96; k++)
                {
                    float a0 = 2f * Mathf.PI * k / 96f, a1 = 2f * Mathf.PI * (k + 1) / 96f;
                    var p0 = new Vector2(cu + inner * Mathf.Cos(a0), cv + inner * Mathf.Sin(a0));
                    var p1 = new Vector2(cu + inner * Mathf.Cos(a1), cv + inner * Mathf.Sin(a1));
                    var nrm = new Vector2(-(p1.y - p0.y), p1.x - p0.x);   // points to the centre (counter-clockwise chord)
                    poly = Clip(poly, nrm.x, nrm.y, Vector2.Dot(nrm, p0));
                    if (poly.Count < 3) break;
                }
                if (poly.Count < 3) continue;
                var go = Prism("Planter", corner, poly.Select(p => new Vector2(s * p.x, n * p.y)).ToList(), pb.min.y, pb.max.y, r.sharedMaterial,
                               old2.GetComponent<Collider>() != null);
                if (go) planted++;
            }
        Undo.RegisterCreatedObjectUndo(g.gameObject, "origin corners");
        if (AssetDatabase.LoadAssetAtPath<Object>(OriginCornersMeshPath)) AssetDatabase.DeleteAsset(OriginCornersMeshPath);
        AssetDatabase.CreateAsset(meshes[0], OriginCornersMeshPath);
        for (int i = 1; i < meshes.Count; i++) AssetDatabase.AddObjectToAsset(meshes[i], OriginCornersMeshPath);
        AssetDatabase.SaveAssets();
        log.Add($"場景原點路口：四個圓角（R {OriginCornerR} m）放在 Sidewalks/{OriginCornersName}，轉角花台 {planted} 個沿圓弧重做，" +
                $"網格 {meshes.Count} 個存在 {OriginCornersMeshPath}");
        meshes.Clear();
    }

    // Takes the north (campus) side's sidewalk, trees, tree pits and planter lamps out of DaxueRoad_Sec1 in the existing
    // prefab (CampusFrontageBuilder lays that side now). Nothing else changes. Returns how many objects went.
    public static int RemoveDaxueNorthSide()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new Exception("請先離開 Play 模式再執行。");
        var root = PrefabUtility.LoadPrefabContents(PrefabPath);
        int n = 0;
        try
        {
            var daxue = root.transform.Find("DaxueRoad_Sec1") ?? throw new Exception(PrefabPath + " 裡找不到 DaxueRoad_Sec1。");
            var names = new HashSet<string> { "Sidewalk", "Tree", "TreePit", "PlanterLamp" };
            var gone = new List<Mesh>();
            foreach (Transform c in daxue.Cast<Transform>().ToList())
            {
                if (!names.Contains(c.name)) continue;
                var b = WorldBounds(c);
                float z = b.size == Vector3.zero ? daxue.InverseTransformPoint(c.position).z : daxue.InverseTransformPoint(b.center).z;
                if (z < DaxueW) continue;
                gone.AddRange(c.GetComponentsInChildren<MeshFilter>(true).Select(f => f.sharedMesh).Where(m => m && AssetDatabase.GetAssetPath(m) == MeshPath));
                Object.DestroyImmediate(c.gameObject);
                n++;
            }
            var used = new HashSet<Mesh>(root.GetComponentsInChildren<MeshFilter>(true).Select(f => f.sharedMesh).Where(m => m));
            foreach (var m in gone.Distinct().Where(m => !used.Contains(m)))
            {
                AssetDatabase.RemoveObjectFromAsset(m);
                Object.DestroyImmediate(m, true);
            }
            KeepMainMesh();
            AssetDatabase.SaveAssets();
            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath, out bool ok);
            if (!ok) throw new Exception("Prefab 存檔失敗：" + PrefabPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
        return n;
    }

    // 2026/12/11: the street trees (and their pits) on the south sidewalk west of the junction, along the park, out of the
    // existing prefab (BuildDaxueRoad no longer makes them; ShennongShopsBuilder plants as many in the park). The lamps,
    // the sidewalk and everything else stay as they are. Returns how many objects went.
    public static int RemoveDaxueParkSideTrees()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new Exception("請先離開 Play 模式再執行。");
        LoadAssets();   // IsTree needs treePf
        var root = PrefabUtility.LoadPrefabContents(PrefabPath);
        int n = 0;
        try
        {
            var daxue = root.transform.Find("DaxueRoad_Sec1") ?? throw new Exception(PrefabPath + " 裡找不到 DaxueRoad_Sec1。");
            var gone = new List<Mesh>();
            foreach (Transform c in daxue.Cast<Transform>().ToList())
            {
                if (!IsTree(c)) continue;
                var b = WorldBounds(c);
                var local = daxue.InverseTransformPoint(c.name == "TreePit" && b.size != Vector3.zero ? b.center : c.position);
                if (local.x >= 0f || local.z > 0f) continue;   // west of the junction, on the south sidewalk (z' < 0)
                gone.AddRange(c.GetComponentsInChildren<MeshFilter>(true).Select(f => f.sharedMesh).Where(m => m && AssetDatabase.GetAssetPath(m) == MeshPath));
                Object.DestroyImmediate(c.gameObject);
                n++;
            }
            var used = new HashSet<Mesh>(root.GetComponentsInChildren<MeshFilter>(true).Select(f => f.sharedMesh).Where(m => m));
            foreach (var m in gone.Distinct().Where(m => !used.Contains(m)))
            {
                AssetDatabase.RemoveObjectFromAsset(m);
                Object.DestroyImmediate(m, true);
            }
            KeepMainMesh();
            AssetDatabase.SaveAssets();
            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath, out bool ok);
            if (!ok) throw new Exception("Prefab 存檔失敗：" + PrefabPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
        return n;
    }

    // ───────────────────────── round corners at the gate junction (2026/12/10) ─────────────────────────
    // The junction's Shennong side is in the prefab (Gate_Connection south of it, MainRoad_RoundaboutApproach north),
    // its cross street's sidewalks and kerbs are the gate area's (CCU_Gate_Additions, scene). This menu rebuilds
    // Gate_Connection (only strips and corners), swaps the approach's square corner pieces and south strips for the round
    // ones (BuildGateCorners, BuildApproachNorthEnd), shortens the cross street's four sidewalks and kerbs in the scene to
    // start at |x| 16.5 (copies of their meshes with the texture coordinates moved too, in GateSceneMeshPath) and saves
    // the scene. Running it again is safe.
    const string GateSceneMeshPath = "Assets/Road/Meshes/GateCorners_SceneMeshes.asset";

    [MenuItem("Tools/神農路/校門十字路口轉角修成圓角（會修改並儲存主場景）")]
    static void RoundGateCornersMenu()
    {
        try
        {
            Debug.Log(RoundGateCorners(true) + "\n之後請執行 Tools → 交通 → 只更新路網、Tools → 小地圖 → 重新產生小地圖。");
        }
        catch (Exception e) { EditorUtility.DisplayDialog("校門十字路口轉角修成圓角", e.Message, "OK"); throw; }
    }

    public static string RoundGateCorners(bool save)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new Exception("請先離開 Play 模式再執行。");
        var scene = EditorSceneManager.GetActiveScene();
        var junction = GameObject.Find("/CCU_Gate_Additions/Garden_Paving_And_New_Signal_Junction")
                       ?? throw new Exception("請先開啟主場景 FirstPerson_CCU_Gate（找不到 CCU_Gate_Additions/Garden_Paving_And_New_Signal_Junction）。");
        var log = new List<string>();

        // 1. the prefab
        LoadAssets();
        var root = PrefabUtility.LoadPrefabContents(PrefabPath);
        try
        {
            meshes.Clear();
            var oldMeshes = new List<Mesh>();
            void Drop(GameObject go)
            {
                oldMeshes.AddRange(go.GetComponentsInChildren<MeshFilter>(true).Select(f => f.sharedMesh)
                    .Where(m => m && AssetDatabase.GetAssetPath(m) == MeshPath));
                Object.DestroyImmediate(go);
            }
            var gate = root.transform.Find("Gate_Connection") ?? throw new Exception(PrefabPath + " 裡找不到 Gate_Connection。");
            foreach (Transform c in gate.Cast<Transform>().ToList()) Drop(c.gameObject);
            BuildGateConnection(gate);
            var approach = root.transform.Find("MainRoad_RoundaboutApproach") ?? throw new Exception(PrefabPath + " 裡找不到 MainRoad_RoundaboutApproach。");
            var north = new HashSet<string> { "Gutter", "Curb_Road", "Sidewalk_Inner", "Walkway", "StorefrontBand", "Tactile" };
            foreach (Transform c in approach.Cast<Transform>().ToList())
                if (c.name == "Curb_Cross" || c.name == "CornerLanding" || c.name == "RoundCorners" ||
                    (north.Contains(c.name) && WorldBounds(c).max.z > 130f))
                    Drop(c.gameObject);
            BuildApproachNorthEnd(approach);
            BuildGateCorners(approach, 1);

            var used = new HashSet<Mesh>(root.GetComponentsInChildren<MeshFilter>(true).Select(f => f.sharedMesh).Where(m => m));
            foreach (var m in used.Where(m => string.IsNullOrEmpty(AssetDatabase.GetAssetPath(m))))
                AssetDatabase.AddObjectToAsset(m, MeshPath);
            foreach (var m in oldMeshes.Distinct().Where(m => !used.Contains(m)))
            {
                AssetDatabase.RemoveObjectFromAsset(m);
                Object.DestroyImmediate(m, true);
            }
            KeepMainMesh();
            AssetDatabase.SaveAssets();
            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath, out bool ok);
            if (!ok) throw new Exception("Prefab 存檔失敗：" + PrefabPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); meshes.Clear(); }
        log.Add("Prefab：Gate_Connection 重做、MainRoad_RoundaboutApproach 的直角轉角換成圓角（R " + GateCornerR + " m）");

        // 2. the scene: the cross street's sidewalks (unit cubes with world-space texture coordinates) and kerbs start at |x| 16.5
        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("校門十字路口轉角修成圓角");
        int group = Undo.GetCurrentGroup();
        var newMeshes = new List<Mesh>();
        int cut = 0;
        foreach (var t in junction.GetComponentsInChildren<Transform>(true).Where(t => t.name == "Cross_Street_Sidewalk" || t.name == "Cross_Street_Kerb").ToList())
        {
            if (Quaternion.Angle(t.rotation, Quaternion.identity) > .01f) throw new Exception(t.name + " 有旋轉，無法自動截短");
            float x0 = t.position.x - t.lossyScale.x / 2f, x1 = t.position.x + t.lossyScale.x / 2f;
            int side = x0 + x1 > 0f ? 1 : -1;
            float inner = side > 0 ? x0 : -x1, outer = side > 0 ? x1 : -x0;
            if (inner >= 16.49f || outer <= 16.5f) continue;
            float f = (16.5f - inner) / (outer - inner);   // how much of the length goes
            var mf = t.GetComponent<MeshFilter>();
            var mesh = mf.sharedMesh;
            if (!AssetDatabase.GetAssetPath(mesh).StartsWith("Library"))
            {
                // the inner end's vertices take the texture coordinates a fraction f of the way to the outer end's
                // (the partner on the same face: same normal, height and depth), so the paving pattern stays put
                var m = Object.Instantiate(mesh);
                m.name = mesh.name + "_RoundCorner";
                var v = m.vertices; var nrm = m.normals; var uv = m.uv;
                float innerLocal = -.5f * side;
                var uv2 = (Vector2[])uv.Clone();
                for (int i = 0; i < v.Length; i++)
                {
                    if (Mathf.Abs(v[i].x - innerLocal) > 1e-3f) continue;
                    for (int j = 0; j < v.Length; j++)
                        if (j != i && Mathf.Abs(v[j].x + innerLocal) < 1e-3f && Vector3.Distance(nrm[i], nrm[j]) < 1e-3f &&
                            Mathf.Abs(v[i].y - v[j].y) < 1e-3f && Mathf.Abs(v[i].z - v[j].z) < 1e-3f)
                        {
                            uv2[i] = Vector2.Lerp(uv[i], uv[j], f);
                            break;
                        }
                }
                m.uv = uv2;
                m.RecalculateBounds();
                newMeshes.Add(m);
                Undo.RecordObject(mf, "round gate corners");
                mf.sharedMesh = m;
            }
            Undo.RecordObject(t, "round gate corners");
            var sc = t.localScale; sc.x *= 1f - f;
            t.localScale = sc;
            t.position = new Vector3(side * (16.5f + outer) / 2f, t.position.y, t.position.z);
            cut++;
        }
        if (newMeshes.Count > 0)
        {
            // earlier copies (from running this before) are only kept while something uses them
            var meshesInUse = new HashSet<Mesh>(Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include)
                .Select(filter => filter.sharedMesh));
            bool hasMeshInUse = AssetDatabase.LoadAllAssetsAtPath(GateSceneMeshPath).OfType<Mesh>().Any(meshesInUse.Contains);
            if (!hasMeshInUse && AssetDatabase.LoadMainAssetAtPath(GateSceneMeshPath)) AssetDatabase.DeleteAsset(GateSceneMeshPath);
            if (!AssetDatabase.LoadMainAssetAtPath(GateSceneMeshPath)) { AssetDatabase.CreateAsset(newMeshes[0], GateSceneMeshPath); newMeshes.RemoveAt(0); }
            foreach (var m in newMeshes) AssetDatabase.AddObjectToAsset(m, GateSceneMeshPath);
            AssetDatabase.SaveAssets();
        }
        Undo.CollapseUndoOperations(group);
        log.Add($"場景：橫向道路的人行道、路緣石 {cut} 段改成從 |x| 16.5 開始");
        EditorSceneManager.MarkSceneDirty(scene);
        if (save && !EditorSceneManager.SaveScene(scene)) throw new Exception("場景存檔失敗");
        return "校門十字路口轉角修成圓角：\n" + string.Join("\n", log);
    }

    // ───────────────────────── rebuild one junction in place ─────────────────────────
    // Regenerates Junction_<name>, MainRoad_South and MainRoad_LaneLines in memory from the current junction table and
    // merges them into the saved prefab: a child that comes out exactly the same (name, transform, mesh, materials,
    // colliders, children) keeps its old object, only the ones that differ are swapped. The rest of the prefab (and the
    // scene instance's overrides on it, e.g. switched-off colliders) is untouched, and the scene is not touched at all
    // (unlike 建立圓環到三興路的街廓, which rebuilds the whole prefab and re-instances it). dryRun: report only, save nothing.
    public static string RebuildJunctionInPrefab(string junctionName, bool dryRun)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new Exception("請先離開 Play 模式再執行。");
        var j = Junctions.FirstOrDefault(x => x.Name == junctionName) ?? throw new Exception("路口表裡沒有 " + junctionName);
        LoadAssets();
        meshes.Clear();
        var root = PrefabUtility.LoadPrefabContents(PrefabPath);
        var temp = new GameObject("_rebuild");
        temp.transform.SetParent(root.transform, false);   // in the prefab's own scene, so the pieces can move across
        var report = new List<string>();
        var oldMeshes = new List<Mesh>();
        try
        {
            var rng = new System.Random(2026);   // as in BuildMainRoad: the south segment is built first
            var south = Group("MainRoad_South", temp.transform);
            BuildSegment(south, RoadEnd, OldEnd, rng);
            BuildParkParkingBays(south);
            var lanes = Group("MainRoad_LaneLines", temp.transform);
            foreach (int dir in new[] { -1, 1 })
                foreach (var (lo, hi) in MainLaneDashes(dir))
                    Box("Dash", lanes, dir * 5.175f, dir * 5.325f, .025f, .035f, lo, hi, white, false);
            BuildJunction(j, temp.transform);

            foreach (Transform fresh in temp.transform.Cast<Transform>().ToList())
            {
                var old = root.transform.Find(fresh.name) ?? throw new Exception($"{PrefabPath} 裡找不到 {fresh.name}");
                MergeChildren(old, fresh, report, oldMeshes, dryRun);
            }
            // the trees stay where they are (a fresh build draws its random numbers differently since the earlier junction
            // edits and would move every tree from B to 三興路); only the ones now standing in this junction are switched off
            var hidden = new List<string>();
            foreach (var t in root.transform.Find("MainRoad_South").Cast<Transform>().Where(IsTree).ToList())
            {
                if (!t.gameObject.activeSelf) continue;
                var p = t.position;
                float dz = Mathf.Abs(p.z - j.Z), x = Mathf.Abs(p.x);
                bool onMedian = x < 2f, side = p.x < 0f ? j.West : j.East;
                bool blocked = onMedian ? j.Full && dz < GapHalf(F.MedianGrass, j) + 1f : side && x > 10f && dz < GapHalf(F.Walk, j) + 1f;
                if (!blocked) continue;
                hidden.Add($"{t.name} ({p.x:0.#}, {p.z:0.#})");
                if (!dryRun) t.gameObject.SetActive(false);
            }
            report.Add("停用擋到路口的樹：" + (hidden.Count == 0 ? "沒有" : string.Join("、", hidden)));
            Object.DestroyImmediate(temp);   // the fresh pieces that matched old ones go with it
            if (!dryRun)
            {
                var used = new HashSet<Mesh>(root.GetComponentsInChildren<MeshFilter>(true).Select(f => f.sharedMesh)
                    .Concat(root.GetComponentsInChildren<MeshCollider>(true).Select(c => c.sharedMesh)).Where(m => m));
                foreach (var m in used.Where(m => string.IsNullOrEmpty(AssetDatabase.GetAssetPath(m))))
                    AssetDatabase.AddObjectToAsset(m, MeshPath);
                foreach (var m in oldMeshes.Distinct().Where(m => !used.Contains(m)))
                {
                    AssetDatabase.RemoveObjectFromAsset(m);
                    Object.DestroyImmediate(m, true);
                }
                KeepMainMesh();
                AssetDatabase.SaveAssets();
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath, out bool ok);
                if (!ok) throw new Exception("Prefab 存檔失敗：" + PrefabPath);
            }
        }
        finally
        {
            if (temp) Object.DestroyImmediate(temp);
            PrefabUtility.UnloadPrefabContents(root);
            foreach (var m in meshes.Where(m => m && string.IsNullOrEmpty(AssetDatabase.GetAssetPath(m)))) Object.DestroyImmediate(m);
            meshes.Clear();
        }
        return (dryRun ? "（只比對，沒有存檔）\n" : "") + string.Join("\n", report);
    }

    // street and median trees and their pits: generated with random numbers, left alone by RebuildJunctionInPrefab
    static bool IsTree(Transform t) => t.name == "TreePit" || t.name == "Tree" || (treePf && PrefabUtility.GetCorrespondingObjectFromSource(t.gameObject) == treePf);

    static void MergeChildren(Transform old, Transform fresh, List<string> report, List<Mesh> oldMeshes, bool dryRun)
    {
        var pool = new Dictionary<string, Queue<Transform>>();
        foreach (Transform c in old)
        {
            if (IsTree(c)) continue;
            var s = Signature(c);
            if (!pool.TryGetValue(s, out var q)) pool[s] = q = new Queue<Transform>();
            q.Enqueue(c);
        }
        var add = new List<Transform>();
        int kept = 0;
        foreach (Transform c in fresh)
        {
            if (IsTree(c)) continue;
            if (pool.TryGetValue(Signature(c), out var q) && q.Count > 0) { q.Dequeue(); kept++; }
            else add.Add(c);
        }
        var gone = pool.Values.SelectMany(q => q).ToList();
        string Where(Transform t)
        {
            var r = t.GetComponentsInChildren<Renderer>(true);
            if (r.Length == 0) return $"({t.position.x:0.#}, {t.position.z:0.#})";
            var b = r[0].bounds;
            foreach (var x in r) b.Encapsulate(x.bounds);
            return $"x {b.min.x:0.#}～{b.max.x:0.#}、z {b.min.z:0.#}～{b.max.z:0.#}";
        }
        report.Add($"{old.name}：相同 {kept}、換掉 {gone.Count}、新增 {add.Count}");
        foreach (var t in gone.Take(40)) report.Add($"  － {t.name} {Where(t)}");
        foreach (var t in add.Take(40)) report.Add($"  ＋ {t.name} {Where(t)}");
        if (dryRun) return;
        foreach (var t in gone)
        {
            oldMeshes.AddRange(t.GetComponentsInChildren<MeshFilter>(true).Select(f => f.sharedMesh).Where(m => m && AssetDatabase.GetAssetPath(m) == MeshPath));
            Object.DestroyImmediate(t.gameObject);
        }
        foreach (var t in add) t.SetParent(old, false);
    }

    // What a generated object looks like, to tell an unchanged one from a changed one (positions to the millimetre).
    static string Signature(Transform t)
    {
        static string V(Vector3 v) => $"{v.x:0.000},{v.y:0.000},{v.z:0.000}";
        var sb = new System.Text.StringBuilder();
        sb.Append(t.name).Append(t.gameObject.activeSelf ? '+' : '-').Append(V(t.localPosition)).Append('|')
          .Append(V(t.localRotation.eulerAngles)).Append('|').Append(V(t.localScale));
        var src = PrefabUtility.GetCorrespondingObjectFromSource(t.gameObject);
        if (src) sb.Append("|pf:").Append(AssetDatabase.GetAssetPath(src));
        var mf = t.GetComponent<MeshFilter>();
        if (mf && mf.sharedMesh)
        {
            var m = mf.sharedMesh;
            double h = 0;
            var v = m.vertices;
            for (int i = 0; i < v.Length; i++) h += v[i].x * 1.31 + v[i].y * 7.17 + v[i].z * 3.73 + (i % 7) * v[i].x;
            sb.Append("|m:").Append(v.Length).Append(',').Append(m.triangles.Length).Append(',').Append(h.ToString("0.00"));
        }
        var r = t.GetComponent<Renderer>();
        if (r) sb.Append("|r:").Append(r.enabled).Append(string.Join(",", r.sharedMaterials.Select(x => x ? x.name : "-")));
        foreach (var c in t.GetComponents<Collider>())
        {
            sb.Append("|c:").Append(c.GetType().Name).Append(c.enabled);
            if (c is BoxCollider bc) sb.Append(V(bc.center)).Append(V(bc.size));
        }
        if (!src) foreach (Transform c in t) sb.Append("{").Append(Signature(c)).Append("}");
        return sb.ToString();
    }

    // The mesh asset's main object is a mesh named after the file; a targeted rebuild that removes it (it used to be the
    // first road mesh) leaves "Main Object could not be found" on every import. SetMainObject alone does not stick for
    // this asset (the .meta keeps the old mainObjectFileID), so an empty placeholder named after the file is added and
    // the .meta pointed at it.
    public static void KeepMainMesh()
    {
        string file = System.IO.Path.GetFileNameWithoutExtension(MeshPath);
        var main = AssetDatabase.LoadMainAssetAtPath(MeshPath);
        if (main && main.name == file) return;
        var holder = AssetDatabase.LoadAllAssetsAtPath(MeshPath).OfType<Mesh>().FirstOrDefault(m => m.name == file);
        if (!holder)
        {
            holder = new Mesh { name = file };
            AssetDatabase.AddObjectToAsset(holder, MeshPath);
            AssetDatabase.SaveAssets();
        }
        AssetDatabase.SetMainObject(holder, MeshPath);
        if (AssetDatabase.TryGetGUIDAndLocalFileIdentifier(holder, out string _, out long id))
        {
            string meta = MeshPath + ".meta";
            var text = System.IO.File.ReadAllText(meta);
            text = System.Text.RegularExpressions.Regex.Replace(text, @"mainObjectFileID: -?\d+", "mainObjectFileID: " + id);
            System.IO.File.WriteAllText(meta, text);
        }
        AssetDatabase.ImportAsset(MeshPath, ImportAssetOptions.ForceUpdate);
    }
}
