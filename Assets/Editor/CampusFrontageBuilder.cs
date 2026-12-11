using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// Tools → 校園 → 建立大學路校園側人行道與圍牆
///
/// The campus side (north side) of Daxue Rd, from the photos in Reference/ (2026/12/10, taken at night walking along it):
/// from the kerb out, a 4 m sidewalk of dark grey tiles engraved with circles, a thin concrete edge, a grass verge with
/// black post lamps (round white globes), a raised shrub bed with a wavy red brick edge (ixora with red flowers and
/// golden-leaved shrubs), and the campus fence: red brick pillars with stepped white concrete caps (a square panel on
/// the face) and black iron railings with a row of arches under the top rail. The trees stand behind the fence.
/// Everything is modelled; the tiles and bricks are textures drawn here in code (not photos).
///
/// It runs along both stretches of the campus front: from the map's west edge (x' -330) to the gate plaza (x' -35),
/// and from the plaza (x' 35) to the map's east edge (x' 202), in Daxue Rd's frame (x' along the road eastwards,
/// z' across it northwards, 0 = the south kerb face, 22 = the north kerb face).
///
/// Makes Assets/Prefabs/CampusFrontage.prefab (meshes in CampusFrontage_Meshes.asset, materials in
/// Assets/Materials/Campus, textures in Assets/Road/Textures) and puts one instance in the open scene (root object
/// CampusFrontage). Running it again rebuilds the prefab; hand edits inside it are lost: change this script.
/// The road generators no longer lay a sidewalk, trees or lamps on this side (ShennongRoadBuilder.BuildDaxueRoad,
/// DistrictRoadsBuilder.BuildDaxueExt); RemoveOldNorthSide takes them out of the existing ShennongRoad prefab.
/// </summary>
public static class CampusFrontageBuilder
{
    const string PrefabPath = "Assets/Prefabs/CampusFrontage.prefab";
    const string MeshPath = "Assets/Road/Meshes/CampusFrontage_Meshes.asset";
    const string MatDir = "Assets/Materials/Campus";
    const string TexDir = "Assets/Road/Textures";
    const string InstanceName = "CampusFrontage";

    // Daxue Rd's frame (as ShennongRoadBuilder / DistrictRoadsBuilder build it)
    const float DaxueSouth = 150f, DaxueAngle = 20f;
    // the two stretches (x'), the gate plaza between them
    static readonly (float a, float b)[] Stretches = { (-330f, -35f), (35f, 202f) };
    const float FenceInset = .6f;   // the fence stops this far short of the map-edge ends (the barricades)

    // the gate plaza's slanted kerb (CCU_Gate_Additions/Outer_Continuous_Kerb, measured): |x'| at z'; the stretches'
    // plaza-side ends follow it so the sidewalk, verge, bed and fence run right up to it
    static float PlazaEdge(float z) => 33.75f - .35f * (z - WalkZ0);
    // a stretch's west / east end at z' (the plaza-side end follows the plaza)
    static float EndA(float a, float z) => a > 0f ? PlazaEdge(z) : a;
    static float EndB(float b, float z) => b < 0f ? -PlazaEdge(z) : b;

    // across the road (z')
    const float WalkZ0 = 22.25f, WalkZ1 = 26.25f;   // the sidewalk (behind the 0.25 m kerb)
    const float WalkH = .15f;
    const float EdgeZ1 = 26.37f;                    // thin concrete edge behind it
    const float VergeZ1 = 30.3f, VergeH = .1f;      // grass from the edge to just behind the fence
    const float BedFront = 27.75f, BedWave = .3f;   // the shrub bed's wavy brick edge: mean z' and how far it swings
    const float BedBack = 29.3f, BedH = .17f;       // soil up to the fence's foot
    const float FenceZ = 29.6f;
    const float LampZ = 26.75f, LampEvery = 16f;
    const float TreeZ = 32.6f;

    // the fence (heights in m)
    const float PillarW = .6f, PillarBrickH = 1.35f, PillarSpacing = 4f;
    const float RailBottom = .12f, RailMid = 1.04f, RailTop = 1.46f, BarW = .022f, BarSpacing = .125f;

    static readonly List<Mesh> meshes = new();
    static Material walkMat, edgeMat, grassMat, soilMat, brickMat, capMat, capPanelMat, ironMat, globeMat,
                    shrubGreenMat, shrubGoldMat, flowerMat;
    static GameObject treePf;

    [MenuItem("Tools/校園/建立大學路校園側人行道與圍牆")]
    static void Menu()
    {
        try { Debug.Log(Build(true)); }
        catch (Exception e) { EditorUtility.DisplayDialog("大學路校園側人行道與圍牆", e.Message, "OK"); throw; }
    }

    // ───────────── the gate plaza's low stone walls (scene objects of CCU_Gate_Additions) ─────────────
    // The two low stone walls along the gate plaza's slanted sides ran down to the kerb of 大學路 (their first pier at
    // z' 22.5), across the campus-side sidewalk. Their two southern bays (piers + walls, z' < WallTrimZ) are switched off
    // (SetActive false, not deleted), and the merged meshes that draw them (Stone_Boundary_Combined_*) are replaced by
    // copies without those parts (GateWallTrim_SceneMeshes.asset; the originals are untouched). Each wall then starts at
    // its third pier, z' 29.3, beside the end pillar of this fence (z' 29.6).
    const float WallTrimZ = 28f;
    const string WallTrimMeshPath = "Assets/Road/Meshes/GateWallTrim_SceneMeshes.asset";
    static readonly string[] GateWalls = { "Restored_Left_School_Stone_Wall", "Right_Low_Stone_Boundary_Wall_Combination" };

    [MenuItem("Tools/校園/校門廣場兩側石牆退到人行道後面")]
    static void TrimWallsMenu()
    {
        try
        {
            if (!EditorUtility.DisplayDialog("校門廣場兩側石牆", "會修改並儲存主場景（停用石牆最南邊兩段）。\n修改場景前請先跟組員說一聲。要繼續嗎？", "繼續", "取消")) return;
            Debug.Log(TrimGateWalls(true));
        }
        catch (Exception e) { EditorUtility.DisplayDialog("校門廣場兩側石牆", e.Message, "OK"); throw; }
    }

    public static string TrimGateWalls(bool save)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new Exception("請先離開 Play 模式再執行。");
        var scene = EditorSceneManager.GetActiveScene();
        var gate = GameObject.Find("/CCU_Gate_Additions") ?? throw new Exception("找不到 CCU_Gate_Additions，請先開啟主場景。");
        float c = Mathf.Cos(DaxueAngle * Mathf.Deg2Rad), s = Mathf.Sin(DaxueAngle * Mathf.Deg2Rad);
        float Zp(Vector3 p) => p.x * s + (p.z - DaxueSouth) * c;
        var newMeshes = new List<Mesh>();
        int parts = 0;
        foreach (var name in GateWalls)
        {
            var wall = gate.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == name)
                       ?? throw new Exception("找不到 " + name);
            // the parts to remove: every original piece whose centre is south of WallTrimZ (already off or not)
            var cut = wall.GetComponentsInChildren<MeshRenderer>(true)
                .Where(r => !r.name.StartsWith("Stone_Boundary_Combined") && r.GetComponent<MeshFilter>()?.sharedMesh)
                .Where(r => Zp(r.transform.position) < WallTrimZ).ToList();
            // world → each part's mesh space, to test whether a merged triangle belongs to it
            var boxes = cut.Select(r => (inv: r.transform.worldToLocalMatrix, b: r.GetComponent<MeshFilter>().sharedMesh.bounds)).ToList();
            bool InCut(Vector3 w) => boxes.Any(x =>
            {
                var l = x.inv.MultiplyPoint3x4(w); var b = x.b; b.Expand(.02f); return b.Contains(l);
            });
            foreach (var r in cut.Where(r => r.gameObject.activeSelf))
            {
                Undo.RecordObject(r.gameObject, "trim gate walls");
                r.gameObject.SetActive(false);
                parts++;
            }
            foreach (var mf in wall.GetComponentsInChildren<MeshFilter>(true).Where(m => m.name.StartsWith("Stone_Boundary_Combined")))
            {
                var src = mf.sharedMesh;
                var v = src.vertices; var tr = mf.transform;
                var m = Object.Instantiate(src);
                m.name = name + "_" + mf.name + "_Trimmed";
                for (int sub = 0; sub < src.subMeshCount; sub++)
                {
                    var t = src.GetTriangles(sub);
                    var keep = new List<int>(t.Length);
                    for (int i = 0; i < t.Length; i += 3)
                    {
                        var cen = tr.TransformPoint((v[t[i]] + v[t[i + 1]] + v[t[i + 2]]) / 3f);
                        if (!InCut(cen)) keep.AddRange(new[] { t[i], t[i + 1], t[i + 2] });
                    }
                    m.SetTriangles(keep, sub);
                }
                m.RecalculateBounds();
                newMeshes.Add(m);
                Undo.RecordObject(mf, "trim gate walls");
                mf.sharedMesh = m;
            }
        }
        // the copies: rebuilt from the current mesh every time, so the asset is replaced (keep the original-based ones
        // working if run twice: a mesh already in the asset is copied before the asset is deleted)
        if (AssetDatabase.LoadMainAssetAtPath(WallTrimMeshPath)) AssetDatabase.DeleteAsset(WallTrimMeshPath);
        AssetDatabase.CreateAsset(new Mesh { name = "GateWallTrim_SceneMeshes" }, WallTrimMeshPath);
        foreach (var m in newMeshes) AssetDatabase.AddObjectToAsset(m, WallTrimMeshPath);
        AssetDatabase.SaveAssets();
        Physics.SyncTransforms();
        EditorSceneManager.MarkSceneDirty(scene);
        if (save && !EditorSceneManager.SaveScene(scene)) throw new Exception("場景存檔失敗");
        return $"校門廣場兩側石牆：停用 {parts} 個物件（z' < {WallTrimZ}），{newMeshes.Count} 個合併網格換成裁過的複本（{WallTrimMeshPath}）。";
    }

    /// <summary>Builds the prefab and (re)places its instance in the open scene; saves the scene if save.</summary>
    public static string Build(bool save)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new Exception("請先離開 Play 模式再執行。");
        var scene = EditorSceneManager.GetActiveScene();
        if (!GameObject.Find("/ShennongRoad")) throw new Exception("請先開啟主場景 FirstPerson_CCU_Gate（找不到 ShennongRoad）。");
        LoadAssets();
        meshes.Clear();
        pillarMesh = panelMesh = lampMesh = null;
        var rng = new System.Random(20261210);

        var root = new GameObject(InstanceName);
        var counts = new Dictionary<string, int>();
        void Count(string k, int n = 1) => counts[k] = (counts.TryGetValue(k, out var v) ? v : 0) + n;
        try
        {
            foreach (var (a, b) in Stretches)
            {
                string side = a < 0f ? "W" : "E";
                var g = new GameObject("Frontage_" + side).transform;
                g.SetParent(root.transform, false);
                BuildGround(g, a, b);
                Count("bed", BuildBeds(g, a, b, rng));
                Count("pillar", BuildFence(g, a > 0f ? EndA(a, FenceZ) + .35f : a + FenceInset, b < 0f ? EndB(b, FenceZ) - .35f : b - FenceInset));
                Count("lamp", BuildLamps(g, a, b));
                Count("tree", BuildTrees(g, a, b, rng));
            }

            // meshes into one asset, then the prefab
            if (AssetDatabase.LoadMainAssetAtPath(MeshPath)) AssetDatabase.DeleteAsset(MeshPath);
            var holder = new Mesh { name = Path.GetFileNameWithoutExtension(MeshPath) };
            AssetDatabase.CreateAsset(holder, MeshPath);
            foreach (var m in meshes) AssetDatabase.AddObjectToAsset(m, MeshPath);
            AssetDatabase.SaveAssets();
            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath, out bool ok);
            if (!ok) throw new Exception("Prefab 存檔失敗：" + PrefabPath);
        }
        finally { Object.DestroyImmediate(root); }

        // the scene instance: in Daxue's frame
        foreach (var old in scene.GetRootGameObjects().Where(g => g.name == InstanceName)) Undo.DestroyObjectImmediate(old);
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath), scene);
        inst.transform.SetPositionAndRotation(new Vector3(0f, 0f, DaxueSouth), Quaternion.Euler(0f, DaxueAngle, 0f));
        Undo.RegisterCreatedObjectUndo(inst, "campus frontage");
        Physics.SyncTransforms();   // so the traffic network check and the boundary scan see the colliders where they are
        EditorSceneManager.MarkSceneDirty(scene);
        if (save && !EditorSceneManager.SaveScene(scene)) throw new Exception("場景存檔失敗");
        meshes.Clear();
        return $"大學路校園側人行道與圍牆：{PrefabPath}（磚柱 {counts["pillar"]} 根、路燈 {counts["lamp"]} 支、灌木 {counts["bed"]} 叢、樹 {counts["tree"]} 棵），" +
               "場景裡的實例 " + InstanceName + "。之後請執行 Tools → 小地圖 → 重新產生小地圖。";
    }

    // ───────────────────────── sidewalk, edge, verge ─────────────────────────

    static void BuildGround(Transform g, float a, float b)
    {
        Layer("Sidewalk_Campus", g, a, b, WalkZ0, WalkZ1, WalkH, walkMat, 1.2f, true);
        Layer("Sidewalk_Edge", g, a, b, WalkZ1, EdgeZ1, .16f, edgeMat, 1f, false);
        Layer("Verge", g, a, b, EdgeZ1, VergeZ1, VergeH, grassMat, 4f, true);
    }

    // a flat-topped strip z0..z1, 0..h high, from the stretch's west end to its east end (which may slant with the
    // plaza), with its side faces; a box collider over it if collide
    static void Layer(string name, Transform g, float a, float b, float z0, float z1, float h, Material m, float tile, bool collide)
    {
        float a0 = EndA(a, z0), a1 = EndA(a, z1), b0 = EndB(b, z0), b1 = EndB(b, z1);
        var mb = new MB(1);
        Vector3 P(float x, float y, float z) => new(x, y, z);
        mb.Quad(0, P(a0, h, z0), P(b0, h, z0), P(b1, h, z1), P(a1, h, z1), tile, null, Vector3.up);
        Vector2[] Side(float u0, float u1) => new[] { new Vector2(u0, 0f) / tile, new Vector2(u1, 0f) / tile, new Vector2(u1, h) / tile, new Vector2(u0, h) / tile };
        mb.Quad(0, P(a0, 0f, z0), P(b0, 0f, z0), P(b0, h, z0), P(a0, h, z0), tile, Side(a0, b0), Vector3.back);
        mb.Quad(0, P(a1, 0f, z1), P(b1, 0f, z1), P(b1, h, z1), P(a1, h, z1), tile, Side(a1, b1), Vector3.forward);
        mb.Quad(0, P(a0, 0f, z0), P(a1, 0f, z1), P(a1, h, z1), P(a0, h, z0), tile, Side(z0, z1), new Vector3(-(z1 - z0), 0f, a1 - a0));
        mb.Quad(0, P(b0, 0f, z0), P(b1, 0f, z1), P(b1, h, z1), P(b0, h, z0), tile, Side(z0, z1), new Vector3(z1 - z0, 0f, -(b1 - b0)));
        var go = Emit(name, g, mb, m);
        if (!collide) return;
        float ca = (a0 + a1) / 2f, cb = (b0 + b1) / 2f;
        AddBox(go, new Vector3((ca + cb) / 2f, h / 2f, (z0 + z1) / 2f), new Vector3(cb - ca, h, z1 - z0));
    }

    static void AddBox(GameObject go, Vector3 centre, Vector3 size)
    {
        var c = go.AddComponent<BoxCollider>();
        c.center = centre; c.size = size;
    }

    // ───────────────────────── shrub bed ─────────────────────────

    static float BedEdge(float x) => BedFront + BedWave * Mathf.Sin(x * 2f * Mathf.PI / 7.3f) + .12f * Mathf.Sin(x * 2f * Mathf.PI / 2.9f + 1.3f);

    // the bed in chunks of about 30 m: soil, the wavy brick edge, bushes (golden-leaved and ixora with red flowers)
    static int BuildBeds(Transform g, float a, float b, System.Random rng)
    {
        float R(float lo, float hi) => lo + (float)rng.NextDouble() * (hi - lo);
        int bushes = 0;
        float x0 = a > 0f ? EndA(a, BedBack) + .3f : a + FenceInset, x1 = b < 0f ? EndB(b, BedBack) - .3f : b - FenceInset;
        int chunks = Mathf.Max(1, Mathf.RoundToInt((x1 - x0) / 30f));
        bool gold = false; int run = 0;
        for (int c = 0; c < chunks; c++)
        {
            float ca = Mathf.Lerp(x0, x1, c / (float)chunks), cb = Mathf.Lerp(x0, x1, (c + 1) / (float)chunks);
            var soil = new MB(1); var edge = new MB(1); var shrubs = new MB(3);
            int steps = Mathf.CeilToInt((cb - ca) / .35f);
            for (int i = 0; i < steps; i++)
            {
                float u0 = Mathf.Lerp(ca, cb, i / (float)steps), u1 = Mathf.Lerp(ca, cb, (i + 1) / (float)steps);
                float e0 = BedEdge(u0), e1 = BedEdge(u1);
                soil.Quad(0, new Vector3(u0, BedH, e0), new Vector3(u0, BedH, BedBack), new Vector3(u1, BedH, BedBack), new Vector3(u1, BedH, e1), 1f);
                // brick edge: 0.11 m wide, 0.26 m high, laid along the curve
                edge.Wall(0, new Vector2(u0, e0), new Vector2(u1, e1), .11f, 0f, .26f);
            }
            // bushes in two rows, in runs of one kind, packed so the bed reads as a hedge
            foreach (bool front in new[] { true, false })
                for (float x = ca + R(.1f, .5f); x < cb - .2f; x += R(.5f, .8f))
                {
                    if (run-- <= 0) { gold = !gold; run = (int)R(3f, 8f); }
                    float r = R(.38f, .55f), h = R(.75f, 1.05f) * (gold ? 1f : .9f);
                    // the front row stays behind the brick edge, the back row in front of the fence
                    float z = front ? BedEdge(x) + .08f + r * .8f : BedBack - r * .55f;
                    Bush(shrubs, gold ? 0 : 1, new Vector3(x, BedH, z + R(-.06f, .06f)), r, h * r * 1.35f, rng, gold ? 0 : R(14f, 24f));
                    bushes++;
                }
            // close the bed's two ends with the same brick edge
            if (c == 0) edge.Wall(0, new Vector2(ca, BedEdge(ca)), new Vector2(ca, BedBack), .11f, 0f, .26f);
            if (c == chunks - 1) edge.Wall(0, new Vector2(cb, BedEdge(cb)), new Vector2(cb, BedBack), .11f, 0f, .26f);
            Emit("Bed_Soil", g, soil, soilMat);
            Emit("Bed_BrickEdge", g, edge, brickMat);
            Emit("Bed_Shrubs", g, shrubs, shrubGoldMat, shrubGreenMat, flowerMat);
        }
        return bushes;
    }

    static Vector3[] icoV; static int[] icoT;

    // a lumpy dome of leaves: an icosphere (one subdivision) squashed onto the ground, its points pushed in and out
    static void Bush(MB mb, int sub, Vector3 foot, float r, float h, System.Random rng, float flowers)
    {
        if (icoV == null) Icosphere(out icoV, out icoT);
        int k = mb.verts.Count;
        var n = new Vector3[icoV.Length];
        float seed = (float)rng.NextDouble() * 100f;
        for (int i = 0; i < icoV.Length; i++)
        {
            var d = icoV[i];
            float lump = 1f + .16f * Mathf.Sin(d.x * 5.1f + seed) * Mathf.Cos(d.z * 4.3f + seed * .7f) + .1f * Mathf.Sin(d.y * 7f + seed)
                         + .12f * ((float)rng.NextDouble() - .5f);
            float y = d.y < -.3f ? -.3f : d.y;   // flat underneath, sunk a little into the soil
            mb.verts.Add(foot + new Vector3(d.x * r * lump, (y + .3f) / 1.3f * h, d.z * r * lump));
            mb.norms.Add(new Vector3(d.x, Mathf.Max(d.y, .1f) + .3f, d.z).normalized);
            mb.uvs.Add(Vector2.zero);
        }
        foreach (int t in icoT) mb.tris[sub].Add(k + t);
        // ixora: clusters of small red flowers on the upper half
        for (int f = 0; f < (int)flowers; f++)
        {
            float az = (float)rng.NextDouble() * Mathf.PI * 2f, el = .25f + (float)rng.NextDouble() * 1.1f;
            var dir = new Vector3(Mathf.Cos(az) * Mathf.Cos(el), Mathf.Sin(el), Mathf.Sin(az) * Mathf.Cos(el));
            var p = foot + new Vector3(dir.x * r * 1.03f, (dir.y + .3f) / 1.3f * h * 1.03f, dir.z * r * 1.03f);
            float s = .032f + (float)rng.NextDouble() * .02f;
            mb.Octa(2, p, s);
        }
    }

    static void Icosphere(out Vector3[] v, out int[] t)
    {
        float p = (1f + Mathf.Sqrt(5f)) / 2f;
        var vs = new List<Vector3>
        {
            new(-1, p, 0), new(1, p, 0), new(-1, -p, 0), new(1, -p, 0), new(0, -1, p), new(0, 1, p),
            new(0, -1, -p), new(0, 1, -p), new(p, 0, -1), new(p, 0, 1), new(-p, 0, -1), new(-p, 0, 1),
        };
        for (int i = 0; i < vs.Count; i++) vs[i] = vs[i].normalized;
        int[] f =
        {
            0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
            3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
        };
        var mid = new Dictionary<long, int>();
        int Mid(int a, int b)
        {
            long key = Math.Min(a, b) * 1000L + Math.Max(a, b);
            if (mid.TryGetValue(key, out int m)) return m;
            vs.Add(((vs[a] + vs[b]) / 2f).normalized);
            return mid[key] = vs.Count - 1;
        }
        var tris = new List<int>();
        for (int i = 0; i < f.Length; i += 3)
        {
            int a = f[i], b = f[i + 1], c = f[i + 2], ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
            tris.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
        }
        v = vs.ToArray();
        // outward winding for Unity (clockwise seen from outside)
        for (int i = 0; i < tris.Count; i += 3)
        {
            var n = Vector3.Cross(v[tris[i + 1]] - v[tris[i]], v[tris[i + 2]] - v[tris[i]]);
            if (Vector3.Dot(n, v[tris[i]]) < 0f) (tris[i + 1], tris[i + 2]) = (tris[i + 2], tris[i + 1]);
        }
        t = tris.ToArray();
    }

    // ───────────────────────── fence ─────────────────────────

    static Mesh pillarMesh, panelMesh, lampMesh;

    // pillars every ~4 m from a to b, railing panels between them (one shared mesh each), one collider for the lot
    static int BuildFence(Transform g, float a, float b)
    {
        pillarMesh ??= PillarMesh();
        panelMesh ??= PanelMesh();
        var f = new GameObject("Fence").transform;
        f.SetParent(g, false);
        int n = Mathf.Max(1, Mathf.RoundToInt((b - a) / PillarSpacing));
        float step = (b - a) / n;
        for (int i = 0; i <= n; i++)
        {
            var p = new GameObject("Pillar");
            p.transform.SetParent(f, false);
            p.transform.localPosition = new Vector3(a + i * step, 0f, FenceZ);
            p.AddComponent<MeshFilter>().sharedMesh = pillarMesh;
            p.AddComponent<MeshRenderer>().sharedMaterials = new[] { brickMat, capMat, capPanelMat };
            if (i == n) continue;
            var r = new GameObject("Railing");
            r.transform.SetParent(f, false);
            r.transform.localPosition = new Vector3(a + (i + .5f) * step, 0f, FenceZ);
            r.transform.localScale = new Vector3(step - PillarW, 1f, 1f);
            r.AddComponent<MeshFilter>().sharedMesh = panelMesh;
            r.AddComponent<MeshRenderer>().sharedMaterial = ironMat;
        }
        // one collider: the fence and the shrub bed in front of it
        var col = f.gameObject.AddComponent<BoxCollider>();
        float z0 = BedFront - BedWave + .1f, z1 = FenceZ + PillarW / 2f;
        col.center = new Vector3((a + b) / 2f, 1.1f, (z0 + z1) / 2f);
        col.size = new Vector3(b - a, 2.2f, z1 - z0);
        return n + 1;
    }

    // a brick pillar with a stepped white concrete cap (a square panel framed on its road face and back)
    static Mesh PillarMesh()
    {
        var mb = new MB(3);
        float h = PillarW / 2f;
        mb.Box(0, new Vector3(-h, 0f, -h), new Vector3(h, PillarBrickH, h), .5f, sideTiled: true);
        float y = PillarBrickH;
        mb.Box(1, new Vector3(-.37f, y, -.37f), new Vector3(.37f, y + .1f, .37f), 1f);            // base slab
        mb.Box(1, new Vector3(-.35f, y + .1f, -.35f), new Vector3(.35f, y + .5f, .35f), 1f);      // the block
        mb.Box(1, new Vector3(-.25f, y + .5f, -.35f), new Vector3(.25f, y + .64f, .35f), 1f);     // stepped top
        mb.Box(1, new Vector3(-.13f, y + .64f, -.35f), new Vector3(.13f, y + .72f, .35f), 1f);
        // the square panel: a dark frame proud of both faces (road side z -, campus side z +)
        foreach (float sz in new[] { -1f, 1f })
        {
            float z0 = sz * .35f, z1 = sz * .362f;
            float py0 = y + .16f, py1 = y + .44f, px = .14f, t = .025f;
            mb.Box(2, new Vector3(-px, py0, Mathf.Min(z0, z1)), new Vector3(px, py0 + t, Mathf.Max(z0, z1)), 1f);
            mb.Box(2, new Vector3(-px, py1 - t, Mathf.Min(z0, z1)), new Vector3(px, py1, Mathf.Max(z0, z1)), 1f);
            mb.Box(2, new Vector3(-px, py0, Mathf.Min(z0, z1)), new Vector3(-px + t, py1, Mathf.Max(z0, z1)), 1f);
            mb.Box(2, new Vector3(px - t, py0, Mathf.Min(z0, z1)), new Vector3(px, py1, Mathf.Max(z0, z1)), 1f);
        }
        return mb.ToMesh("Fence_Pillar");
    }

    // one railing panel, 1 m wide (scaled to the gap between pillars): bottom, middle and top rails, vertical bars,
    // and a row of arches springing from the middle rail between every other bar (as in the photos)
    static Mesh PanelMesh()
    {
        var mb = new MB(1);
        float hw = BarW / 2f;
        // bars: the panel is scaled to ~3.4 m, so space them for that width
        const float nominal = 3.4f;
        int bars = Mathf.RoundToInt(nominal / BarSpacing);
        float sp = 1f / bars, bw = BarW / nominal;   // in the unit panel
        foreach (var (y0, y1) in new[] { (RailBottom, RailBottom + .035f), (RailMid, RailMid + .03f), (RailTop, RailTop + .04f) })
            mb.Box(0, new Vector3(-.5f, y0, -hw * 1.6f), new Vector3(.5f, y1, hw * 1.6f), 1f);
        for (int i = 0; i <= bars; i++)
        {
            float x = -.5f + i * sp;
            mb.Box(0, new Vector3(x - bw / 2f, RailBottom, -hw), new Vector3(x + bw / 2f, RailTop + .04f, hw), 1f);
        }
        // arches: half circles of radius one bar spacing (~0.125 m tall), from bar i to bar i + 2
        float rise = BarSpacing;
        for (int i = 0; i + 2 <= bars; i += 2)
        {
            float cx = -.5f + (i + 1) * sp;
            const int seg = 6;
            for (int k = 0; k < seg; k++)
            {
                float t0 = Mathf.PI * k / seg, t1 = Mathf.PI * (k + 1) / seg;
                var p0 = new Vector2(cx - Mathf.Cos(t0) * sp, RailMid + .03f + Mathf.Sin(t0) * rise);
                var p1 = new Vector2(cx - Mathf.Cos(t1) * sp, RailMid + .03f + Mathf.Sin(t1) * rise);
                mb.Strut(0, p0, p1, .016f, hw, nominal);
            }
        }
        return mb.ToMesh("Fence_Railing");
    }

    // ───────────────────────── lamps ─────────────────────────

    // black post lamps with a round white globe under a small dark cap, in the verge just behind the sidewalk
    static int BuildLamps(Transform g, float a, float b)
    {
        lampMesh ??= LampMesh();
        var l = new GameObject("Lamps").transform;
        l.SetParent(g, false);
        int n = 0;
        for (float x = a + LampEvery / 2f; x < b - 3f; x += LampEvery)
        {
            var p = new GameObject("PostLamp");
            p.transform.SetParent(l, false);
            p.transform.localPosition = new Vector3(x, VergeH, LampZ);
            p.AddComponent<MeshFilter>().sharedMesh = lampMesh;
            p.AddComponent<MeshRenderer>().sharedMaterials = new[] { ironMat, globeMat };
            var c = p.AddComponent<CapsuleCollider>();
            c.center = new Vector3(0f, 1.8f, 0f); c.height = 3.6f; c.radius = .09f;
            n++;
        }
        return n;
    }

    static Mesh LampMesh()
    {
        var mb = new MB(2);
        mb.Cylinder(0, 0f, .28f, .11f, .09f, 12);      // base
        mb.Cylinder(0, .28f, 3.25f, .05f, .045f, 10);   // post
        mb.Cylinder(0, 3.25f, 3.35f, .07f, .07f, 12);   // collar
        mb.Sphere(1, new Vector3(0f, 3.58f, 0f), .24f, 14, 9);   // globe
        mb.Cylinder(0, 3.78f, 3.84f, .2f, .14f, 14);    // cap
        mb.Cylinder(0, 3.84f, 3.92f, .05f, .015f, 8);   // finial
        return mb.ToMesh("PostLamp");
    }

    // ───────────────────────── trees ─────────────────────────

    // the campus trees just behind the fence (the photos: big trees leaning over the sidewalk)
    static int BuildTrees(Transform g, float a, float b, System.Random rng)
    {
        float R(float lo, float hi) => lo + (float)rng.NextDouble() * (hi - lo);
        var t = new GameObject("Trees").transform;
        t.SetParent(g, false);
        int n = 0;
        for (float x = a + R(3f, 6f); x < b - 3f; x += R(8.5f, 12.5f))
        {
            var tree = (GameObject)PrefabUtility.InstantiatePrefab(treePf, t);
            tree.transform.localPosition = new Vector3(x, 0f, TreeZ + R(-.7f, 1.2f));
            tree.transform.localRotation = Quaternion.Euler(0f, R(0f, 360f), 0f);
            tree.transform.localScale = Vector3.one * R(1.05f, 1.3f);
            n++;
        }
        return n;
    }

    // ───────────────────────── materials and textures ─────────────────────────

    static void LoadAssets()
    {
        if (!AssetDatabase.IsValidFolder(MatDir)) AssetDatabase.CreateFolder("Assets/Materials", "Campus");
        treePf = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Tree.prefab") ?? throw new Exception("找不到 Assets/Prefabs/Tree.prefab");
        grassMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Grass.mat") ?? throw new Exception("找不到 Assets/Materials/Grass.mat");
        var tiles = Texture("CampusWalk_Circles", 512, DrawCircleTiles);
        var bricks = Texture("CampusBrick", 256, DrawBricks);
        walkMat = Mat("CampusSidewalk_Circles", Color.white, .18f, tiles);
        edgeMat = Mat("CampusVerge_Kerb", new Color(.52f, .52f, .5f), .1f);
        soilMat = Mat("CampusBed_Soil", new Color(.24f, .18f, .13f), .05f);
        brickMat = Mat("CampusFence_Brick", Color.white, .08f, bricks);
        capMat = Mat("CampusFence_Cap", new Color(.80f, .80f, .77f), .1f);
        capPanelMat = Mat("CampusFence_CapPanel", new Color(.42f, .42f, .4f), .1f);
        ironMat = Mat("CampusFence_Iron", new Color(.045f, .045f, .05f), .4f, null, .4f);
        globeMat = Mat("CampusLamp_Globe", new Color(.95f, .95f, .92f), .75f);
        shrubGreenMat = Mat("CampusHedge_Ixora", new Color(.13f, .27f, .09f), .15f);
        shrubGoldMat = Mat("CampusHedge_Golden", new Color(.46f, .56f, .14f), .15f);
        flowerMat = Mat("CampusHedge_Flower", new Color(.86f, .2f, .1f), .2f);
    }

    static Material Mat(string name, Color c, float smooth, Texture2D tex = null, float metal = 0f)
    {
        string path = $"{MatDir}/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m)
        {
            m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(m, path);
        }
        m.SetColor("_BaseColor", c);
        m.SetTexture("_BaseMap", tex);
        m.SetFloat("_Smoothness", smooth);
        m.SetFloat("_Metallic", metal);
        m.enableInstancing = true;
        EditorUtility.SetDirty(m);
        return m;
    }

    static Texture2D Texture(string name, int size, Func<int, int, int, Color> draw)
    {
        string path = $"{TexDir}/{name}.png";
        var tex = new Texture2D(size, size, TextureFormat.RGB24, false);
        var px = new Color[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                px[y * size + x] = draw(x, y, size);
        tex.SetPixels(px);
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path);
        var imp = (TextureImporter)AssetImporter.GetAtPath(path);
        imp.wrapMode = TextureWrapMode.Repeat;
        imp.mipmapEnabled = true;
        imp.anisoLevel = 4;
        imp.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    static float Hash(int a, int b) { uint h = (uint)(a * 374761393 + b * 668265263); h = (h ^ (h >> 13)) * 1274126177u; return (h ^ (h >> 16)) / (float)uint.MaxValue; }

    // the sidewalk: 0.3 m dark grey tiles (4 × 4 on the 1.2 m texture), each engraved with a circle, quarter circles
    // round its corners joining the neighbours' (the pattern of loops in the photos), dark joints between tiles
    static Color DrawCircleTiles(int x, int y, int size)
    {
        float cell = size / 4f;
        int tx = (int)(x / cell), ty = (int)(y / cell);
        float fx = x / cell - tx, fy = y / cell - ty;   // 0..1 in the tile
        float tone = .36f + .035f * (Hash(tx, ty) - .5f) + .02f * (Hash(x, y) - .5f);
        var col = new Color(tone, tone, tone * 1.03f);
        float px = 1f / cell;   // one pixel in tile units
        float joint = Mathf.Min(Mathf.Min(fx, 1f - fx), Mathf.Min(fy, 1f - fy));
        if (joint < 1.5f * px) return col * .62f;
        float d = Mathf.Abs(new Vector2(fx - .5f, fy - .5f).magnitude - .36f);
        float dc = Mathf.Abs(new Vector2(Mathf.Min(fx, 1f - fx), Mathf.Min(fy, 1f - fy)).magnitude - .36f);
        float line = Mathf.Min(d, dc);
        if (line < 1.6f * px) return col * .7f;
        if (line < 2.6f * px) return col * .86f;
        return col;
    }

    // bricks: 0.23 × 0.065 m in running bond with light mortar, on a 0.5 m texture
    static Color DrawBricks(int x, int y, int size)
    {
        float m = size / .5f;   // pixels per metre
        float course = .0725f * m, len = .25f * m, mortar = .01f * m;
        int row = (int)(y / course);
        float off = row % 2 == 0 ? 0f : len / 2f;
        int col = (int)((x + off) / len);
        float fy = y - row * course, fx = (x + off) - col * len;
        if (fy < mortar || fx < mortar) return new Color(.78f, .76f, .7f);
        float v = Hash(col * 7 + 3, row) - .5f, n = Hash(x, y) - .5f;
        return new Color(.64f + .09f * v + .03f * n, .33f + .05f * v + .02f * n, .25f + .04f * v + .02f * n);
    }

    // ───────────────────────── mesh building ─────────────────────────

    static GameObject Emit(string name, Transform g, MB mb, params Material[] mats)
    {
        var go = new GameObject(name);
        go.transform.SetParent(g, false);
        go.AddComponent<MeshFilter>().sharedMesh = mb.ToMesh(name);
        go.AddComponent<MeshRenderer>().sharedMaterials = mats;
        return go;
    }

    sealed class MB
    {
        public readonly List<Vector3> verts = new(), norms = new();
        public readonly List<Vector2> uvs = new();
        public readonly List<int>[] tris;
        public MB(int subs) { tris = new List<int>[subs]; for (int i = 0; i < subs; i++) tris[i] = new List<int>(); }

        public Mesh ToMesh(string name)
        {
            var m = new Mesh { name = name, indexFormat = verts.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
            m.SetVertices(verts); m.SetNormals(norms); m.SetUVs(0, uvs);
            m.subMeshCount = tris.Length;
            for (int i = 0; i < tris.Length; i++) m.SetTriangles(tris[i], i);
            m.RecalculateBounds();
            m.RecalculateTangents();
            meshes.Add(m);
            return m;
        }

        // a quad p0..p3 (in order round it) facing `towards` (default up); a triangle a b c faces where Cross(b - a, c - a) points
        public void Quad(int sub, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float tile, Vector2[] uv = null, Vector3? towards = null)
        {
            var n = (towards ?? Vector3.up).normalized;
            int k = verts.Count;
            var ps = new[] { p0, p1, p2, p3 };
            for (int i = 0; i < 4; i++)
            {
                verts.Add(ps[i]); norms.Add(n);
                uvs.Add(uv != null ? uv[i] : new Vector2(ps[i].x, ps[i].z) / tile);
            }
            bool front = Vector3.Dot(Vector3.Cross(p1 - p0, p2 - p0), n) > 0f;
            tris[sub].AddRange(front ? new[] { k, k + 1, k + 2, k, k + 2, k + 3 } : new[] { k, k + 2, k + 1, k, k + 3, k + 2 });
        }

        // an axis-aligned box; top tiled in x–z, sides tiled along the face (sideTiled: sides in metres / tile, for bricks)
        public void Box(int sub, Vector3 a, Vector3 b, float tile, bool sideTiled = false)
        {
            Vector3 P(float x, float y, float z) => new(x == 0 ? a.x : b.x, y == 0 ? a.y : b.y, z == 0 ? a.z : b.z);
            Vector2[] UV(Vector2 o, Vector2 u, Vector2 v) => new[] { o / tile, (o + u) / tile, (o + u + v) / tile, (o + v) / tile };
            float sx = b.x - a.x, sy = b.y - a.y, sz = b.z - a.z;
            Quad(sub, P(0, 1, 0), P(1, 1, 0), P(1, 1, 1), P(0, 1, 1), tile, null, Vector3.up);
            Quad(sub, P(0, 0, 0), P(1, 0, 0), P(1, 0, 1), P(0, 0, 1), tile, null, Vector3.down);
            var su = sideTiled;
            Quad(sub, P(0, 0, 0), P(1, 0, 0), P(1, 1, 0), P(0, 1, 0), tile, su ? UV(new Vector2(a.x, a.y), new Vector2(sx, 0), new Vector2(0, sy)) : null, Vector3.back);
            Quad(sub, P(0, 0, 1), P(1, 0, 1), P(1, 1, 1), P(0, 1, 1), tile, su ? UV(new Vector2(a.x, a.y), new Vector2(sx, 0), new Vector2(0, sy)) : null, Vector3.forward);
            Quad(sub, P(0, 0, 0), P(0, 0, 1), P(0, 1, 1), P(0, 1, 0), tile, su ? UV(new Vector2(a.z, a.y), new Vector2(sz, 0), new Vector2(0, sy)) : null, Vector3.left);
            Quad(sub, P(1, 0, 0), P(1, 0, 1), P(1, 1, 1), P(1, 1, 0), tile, su ? UV(new Vector2(a.z, a.y), new Vector2(sz, 0), new Vector2(0, sy)) : null, Vector3.right);
        }

        // a low wall of width w along p0 → p1 (x–z), y0..y1: top and both faces, textured along its length (0.5 m tile)
        public void Wall(int sub, Vector2 p0, Vector2 p1, float w, float y0, float y1)
        {
            var d = (p1 - p0).normalized; var n = new Vector2(-d.y, d.x) * (w / 2f);
            Vector3 V(Vector2 p, float y) => new(p.x, y, p.y);
            float len = (p1 - p0).magnitude, run = p0.x;
            Vector2[] UV(float h0, float h1) => new[] { new Vector2(run, h0) / .5f, new Vector2(run + len, h0) / .5f, new Vector2(run + len, h1) / .5f, new Vector2(run, h1) / .5f };
            Quad(sub, V(p0 - n, y1), V(p1 - n, y1), V(p1 + n, y1), V(p0 + n, y1), .5f, UV(0f, w), Vector3.up);
            Quad(sub, V(p0 - n, y0), V(p1 - n, y0), V(p1 - n, y1), V(p0 - n, y1), .5f, UV(y0, y1), V(-n, 0f));
            Quad(sub, V(p0 + n, y0), V(p1 + n, y0), V(p1 + n, y1), V(p0 + n, y1), .5f, UV(y0, y1), V(n, 0f));
        }

        // a thin bar in the panel's x–y plane from p0 to p1 (x in unit-panel units, scaled by xScale to metres)
        public void Strut(int sub, Vector2 p0, Vector2 p1, float t, float hz, float xScale)
        {
            var a = new Vector2(p0.x * xScale, p0.y); var b = new Vector2(p1.x * xScale, p1.y);
            var d = (b - a).normalized; var n = new Vector2(-d.y, d.x) * (t / 2f);
            Vector3 V(Vector2 p, float z) => new(p.x / xScale, p.y, z);
            Quad(sub, V(a - n, -hz), V(b - n, -hz), V(b + n, -hz), V(a + n, -hz), 1f, null, Vector3.back);
            Quad(sub, V(a - n, hz), V(b - n, hz), V(b + n, hz), V(a + n, hz), 1f, null, Vector3.forward);
            Quad(sub, V(a + n, -hz), V(b + n, -hz), V(b + n, hz), V(a + n, hz), 1f, null, new Vector3(n.x, n.y, 0f));
            Quad(sub, V(a - n, -hz), V(b - n, -hz), V(b - n, hz), V(a - n, hz), 1f, null, new Vector3(-n.x, -n.y, 0f));
        }

        public void Octa(int sub, Vector3 c, float s)
        {
            var pts = new[] { Vector3.up, Vector3.down, Vector3.left, Vector3.right, Vector3.forward, Vector3.back };
            int[] f = { 0, 3, 4, 0, 4, 2, 0, 2, 5, 0, 5, 3, 1, 4, 3, 1, 2, 4, 1, 5, 2, 1, 3, 5 };
            for (int i = 0; i < f.Length; i += 3)
            {
                Vector3 a = c + pts[f[i]] * s, b = c + pts[f[i + 1]] * s, d = c + pts[f[i + 2]] * s;
                var n = (pts[f[i]] + pts[f[i + 1]] + pts[f[i + 2]]).normalized;
                int k = verts.Count;
                verts.AddRange(new[] { a, b, d }); norms.AddRange(new[] { n, n, n }); uvs.AddRange(new[] { Vector2.zero, Vector2.zero, Vector2.zero });
                bool front = Vector3.Dot(Vector3.Cross(b - a, d - a), n) > 0f;
                tris[sub].AddRange(front ? new[] { k, k + 1, k + 2 } : new[] { k, k + 2, k + 1 });
            }
        }

        // a (tapered) cylinder round the y axis, y0..y1, with a top cap
        public void Cylinder(int sub, float y0, float y1, float r0, float r1, int segs)
        {
            int k = verts.Count;
            float slope = (r0 - r1) / (y1 - y0);
            for (int i = 0; i <= segs; i++)
            {
                float a = 2f * Mathf.PI * i / segs;
                var d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                var n = (d + Vector3.up * slope).normalized;
                verts.Add(d * r0 + Vector3.up * y0); norms.Add(n); uvs.Add(new Vector2(i / (float)segs, 0f));
                verts.Add(d * r1 + Vector3.up * y1); norms.Add(n); uvs.Add(new Vector2(i / (float)segs, 1f));
            }
            for (int i = 0; i < segs; i++)
            {
                int a = k + 2 * i;
                tris[sub].AddRange(new[] { a, a + 1, a + 3, a, a + 3, a + 2 });
            }
            int c = verts.Count;
            verts.Add(Vector3.up * y1); norms.Add(Vector3.up); uvs.Add(Vector2.zero);
            for (int i = 0; i <= segs; i++)
            {
                float a = 2f * Mathf.PI * i / segs;
                verts.Add(new Vector3(Mathf.Cos(a) * r1, y1, Mathf.Sin(a) * r1)); norms.Add(Vector3.up); uvs.Add(Vector2.zero);
            }
            for (int i = 0; i < segs; i++) tris[sub].AddRange(new[] { c, c + 2 + i, c + 1 + i });
        }

        public void Sphere(int sub, Vector3 c, float r, int lon, int lat)
        {
            int k = verts.Count;
            for (int j = 0; j <= lat; j++)
            {
                float th = Mathf.PI * j / lat;
                for (int i = 0; i <= lon; i++)
                {
                    float ph = 2f * Mathf.PI * i / lon;
                    var n = new Vector3(Mathf.Sin(th) * Mathf.Cos(ph), Mathf.Cos(th), Mathf.Sin(th) * Mathf.Sin(ph));
                    verts.Add(c + n * r); norms.Add(n); uvs.Add(new Vector2(i / (float)lon, j / (float)lat));
                }
            }
            for (int j = 0; j < lat; j++)
                for (int i = 0; i < lon; i++)
                {
                    int a = k + j * (lon + 1) + i, b = a + lon + 1;
                    tris[sub].AddRange(new[] { a, a + 1, b, a + 1, b + 1, b });
                }
        }
    }
}
