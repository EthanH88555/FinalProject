using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

// DistrictRoadsBuilder, part: fields, parks, weedy lots, woods, park-side trees, map boundary. Moved unchanged from DistrictRoadsBuilder.cs.
public static partial class DistrictRoadsBuilder
{
    // ───────────────────────── ground: fields, parks, weedy lots, woods ─────────────────────────
    // From the aerial; building plots stay grass until the buildings are made.

    static int BuildGroundCover(Transform g)
    {
        int trees = 0;
        // north-west: woods along Daxue Rd (the plaza park carried on west), two crop plots, then four fallow plots
        trees += Woods(g, "樹林_西北", -161.5f, -111.5f, 124f, 230f, 45, true);
        trees += PlantParkSideTrees(g.Find("樹林_西北"));
        Field(g, "農地_西北_1", -161.5f, -111.5f, 94.8f, 114.5f, true, crop, 1f, .55f, .35f);
        Field(g, "農地_西北_2", -161.5f, GateTaperX, 85f, 92.8f, true, crop, 1f, .55f, .3f);
        Field(g, "農地_西_1", -161.5f, -111.5f, 30f, 57.5f, true, fieldSoilDark, .9f, .45f, .16f);
        Field(g, "農地_西_2", -161.5f, -111.5f, 0f, 28f, true, fieldSoilDark, .9f, .45f, .16f);
        Field(g, "農地_西_3", -161.5f, -111.5f, -28.5f, -2f, true, cropDry, 1f, .5f, .25f);
        Field(g, "農地_西_4", -161.5f, -111.5f, -59.5f, -30.5f, true, fieldSoilDark, .9f, .45f, .16f);
        // west: a weedy lot with a row of trees along its east side, south of it farmland down to Sanxing Rd
        WeedLot(g, "空地_瑞豐路北", -161.5f, -110.5f, -119.5f, -63.5f, 160);
        trees += TreeRow(g, "樹列_瑞豐路北", new Vector2(-113.5f, -117f), new Vector2(-113.5f, -66f), 6f);
        Field(g, "農地_西南_1", -161.5f, -107.5f, -165f, -139f, true, crop, 1f, .55f, .35f);
        Field(g, "農地_西南_2", -161.5f, -107.5f, -195f, -166.5f, true, cropDry, 1f, .5f, .25f);
        // inside the west loop: Lin Ching-chiang park (林清江紀念公園), farmland south of it
        trees += Park(g, "公園_林清江紀念公園", new[] { (-86f, -37f, -130f, -81.5f), (-37f, -17.5f, -111f, -81.5f) }, 34, InLinParkClear);
        Field(g, "農地_公園路西側", -86f, -59f, -178.8f, -132.5f, true, cropDry, 1f, .5f, .25f);
        // inside the east loop: Sanxing Square (三興廣場), pineapples south of it
        trees += Park(g, "公園_三興廣場", new[] { (44f, 72f, -130f, -81.5f), (17.5f, 44f, -121f, -81.5f) }, 22);
        Field(g, "農地_公園路東側_1", 44.5f, 86f, -157f, -134f, true, pineapple, .9f, .6f, .45f);
        Field(g, "農地_公園路東側_2", 44.5f, 86f, -178.8f, -158f, false, pineapple, .9f, .6f, .45f);
        // east of Park Rd's east leg
        WeedLot(g, "空地_正義路北", 107.5f, 161f, -150.5f, -118.5f, 120);
        WeedLot(g, "空地_公園路北東側", 107.5f, 161f, -60.5f, -25f, 110);
        Field(g, "農地_富農路西側_北", 150f, 161f, -24f, 5f, true, crop, 1f, .55f, .35f);
        Field(g, "農地_富農路西側_南", 139.5f, 161f, -232f, -170f, true, cropDry, 1f, .5f, .25f);
        // north-east: the woods between the gate street and Daxue Rd (around 興中村)
        trees += Woods(g, "樹林_東北_1", 20f, 96f, 94f, 160f, 34, true);
        trees += Scatter(Group("樹林_東北_2", g), 100f, 161f, 64.5f, 120f, 28, 4.5f, true, InGateLink);
        // outside the boundary streets: farmland out to the edge of the map (not reachable, it fills the view)
        foreach (var (z0, z1) in new[] { (-268f, -249f), (-232f, -138.6f), (-119.6f, 69.5f) })
            Field(g, "農地_裕農路外側", -199f, -184.5f, z0, z1, true, (z0 > 0 ? crop : cropDry), 1f, .55f, .3f);
        // west of Yunong Rd (the shops' block, Shengxue 1st St and beyond): the old ground stops at x -200, so a grass
        // plate carries it on (named Ground_… so the minimap draws it as ground). The shops' block between Yunong Rd and
        // Shengxue 1st St is building land (grass for now); west of Shengxue 1st St a weedy lot; south of Wenxue Rd
        // (outside the wall) farmland to fill the view.
        {
            var mb = new MB();
            Rect(mb, grassGround, BoundW2 - 14f, BoundW, 40f, 320f, -.02f, 0f, null);
            Emit(g, "Ground_West", mb, true);
        }
        WeedLot(g, "空地_升學路與升學一街之間", SxLuBend.x + 7.75f, Sx1X - 7.75f, WenxueZ + 7.75f, 168f, 90);
        Field(g, "農地_文學路外側", BoundW2 - 12f, BoundW - 1f, 44f, 68.5f, false, crop, 1f, .55f, .3f);
        foreach (var (z0, z1) in new[] { (-268f, -249f), (-232f, -169.6f), (-150.6f, -16.9f), (-1.9f, Lane186Z - 7.25f), (Lane186Z + 7.25f, 100f) })
            Field(g, "農地_富農路外側", 184.5f, 199f, z0, z1, true, (z0 < -150f ? cropDry : crop), 1f, .55f, .3f);
        Field(g, "農地_三興路外側_西", -161.9f, -40f, -268f, -249.5f, false, cropDry, 1f, .5f, .25f);
        Field(g, "農地_三興路外側_東", 45f, 161f, -268f, -249.5f, false, crop, 1f, .55f, .3f);
        return trees;
    }

    // a ploughed plot: soil, with ridges of crop (or bare soil) along it; clipped at Daxue Rd's sidewalk
    static void Field(Transform g, string name, float x0, float x1, float z0, float z1, bool rowsNS, Material rows, float spacing, float rowW, float rowH)
    {
        var mb = new MB();
        Rect(mb, fieldSoil, x0, x1, z0, z1, 0f, .03f, -5f);
        if (rowsNS)
            for (float x = x0 + spacing * .5f; x + rowW * .5f < x1; x += spacing)
                Rect(mb, rows, x - rowW * .5f, x + rowW * .5f, z0 + .6f, z1 - .6f, .03f, rowH, -5.6f);
        else
            for (float z = z0 + spacing * .5f; z + rowW * .5f < z1; z += spacing)
                Rect(mb, rows, x0 + .6f, x1 - .6f, z - rowW * .5f, z + rowW * .5f, .03f, rowH, -5.6f);
        Emit(g, name, mb, false);
    }

    static void WeedLot(Transform g, string name, float x0, float x1, float z0, float z1, int bushes)
    {
        var mb = new MB();
        Rect(mb, weeds, x0, x1, z0, z1, 0f, .03f, null);
        for (int i = 0; i < bushes; i++)
        {
            var c = new Vector2(R(x0 + 1f, x1 - 1f), R(z0 + 1f, z1 - 1f));
            float a = R(0f, Mathf.PI), h = R(.3f, .9f);
            mb.Prism(bush, OBox(c, new Vector2(Mathf.Cos(a), Mathf.Sin(a)), R(.3f, .8f), R(.25f, .6f)), .03f, h);
        }
        Emit(g, name, mb, false);
    }

    static bool InLinParkClear(Vector2 p)
    {
        foreach (var (a, b, r) in LinParkClear)
        {
            var ab = b - a;
            float t = ab.sqrMagnitude < 1e-6f ? 0f : Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            if ((a + ab * t - p).sqrMagnitude < r * r) return true;
        }
        return false;
    }

    static int Park(Transform g, string name, (float x0, float x1, float z0, float z1)[] parts, int trees, Func<Vector2, bool> keepClear = null)
    {
        var t = Group(name, g);
        var mb = new MB();
        foreach (var p in parts) Rect(mb, lawn, p.x0, p.x1, p.z0, p.z1, 0f, .03f, null);
        Emit(t, "草地", mb, false);
        float area = parts.Sum(p => (p.x1 - p.x0) * (p.z1 - p.z0));
        int n = 0;
        foreach (var p in parts)
            n += Scatter(t, p.x0 + 2f, p.x1 - 2f, p.z0 + 2f, p.z1 - 2f, Mathf.RoundToInt(trees * (p.x1 - p.x0) * (p.z1 - p.z0) / area), 5f, false, keepClear);
        return n;
    }

    static int Woods(Transform g, string name, float x0, float x1, float z0, float z1, int trees, bool clipDaxue) =>
        Scatter(Group(name, g), x0, x1, z0, z1, trees, 4.5f, clipDaxue);

    // keepClear: a tree landing there is left out, but still draws its numbers (so every later tree stays put)
    static int Scatter(Transform t, float x0, float x1, float z0, float z1, int count, float minDist, bool clipDaxue, Func<Vector2, bool> keepClear = null)
    {
        int n = 0;
        for (int tries = 0; n < count && tries < count * 40; tries++)
        {
            var p = new Vector2(R(x0, x1), R(z0, z1));
            if (clipDaxue && Zp(p.x, p.y) > -DaxueKerb - DaxueWalk - 2.5f) continue;
            if (planted.Any(q => (q - p).sqrMagnitude < minDist * minDist)) continue;
            planted.Add(p);
            float yaw = R(0f, 360f), scale = R(.85f, 1.2f);
            if (keepClear == null || !keepClear(p)) Place(treePf, t, new Vector3(p.x, 0f, p.y), yaw, scale);
            n++;
        }
        return n;
    }

    // 小組 2026/12/11：大學路廣場（公園）那側人行道的行道樹移除，改種在公園裡. West of ShennongRoad's part, the south
    // sidewalk runs along the park's woods (樹林_西北) from x' -120 out to 裕農路's junction (kept clear from x' ≈ -175):
    // its street trees (x' -125 … -165) and their pits go, and as many trees go into the woods instead. Their places
    // come from their own random numbers and only look at the woods' own trees, so nothing else moves and the menu
    // below gives the same places as a rebuild.
    const float ParkSideEndXp = 170f;
    const int ParkSideTreeCount = 5;

    static List<(Vector2 p, float yaw, float scale)> ParkSideTreeSpots(List<Vector2> woods)
    {
        var r = new System.Random(202612112);
        float F(float a, float b) => a + (float)r.NextDouble() * (b - a);
        var taken = new List<Vector2>(woods);
        var spots = new List<(Vector2, float, float)>();
        for (int tries = 0; spots.Count < ParkSideTreeCount && tries < 5000; tries++)
        {
            var p = new Vector2(F(-158f, -115f), F(126f, 228f));
            float yaw = F(0f, 360f), scale = F(.85f, 1.2f);
            if (Zp(p.x, p.y) > -DaxueKerb - DaxueWalk - 2.5f) continue;   // off the sidewalk, as the woods' own
            if (taken.Any(q => (q - p).sqrMagnitude < 4.5f * 4.5f)) continue;
            taken.Add(p);
            spots.Add((p, yaw, scale));
        }
        return spots;
    }

    static int PlantParkSideTrees(Transform woods)
    {
        var have = woods.Cast<Transform>().Select(t => new Vector2(t.localPosition.x, t.localPosition.z)).ToList();
        int n = 0;
        foreach (var (p, yaw, scale) in ParkSideTreeSpots(have))
        {
            Place(treePf, woods, new Vector3(p.x, 0f, p.y), yaw, scale).name = "Tree_從大學路移來";
            n++;
        }
        return n;
    }

    // The same in the existing prefab, without building anything else again: the 5 street trees out of
    // DaxueRoad_Ext/Trees_W, their pits out of DaxueRoad_Ext/路面 (the soil squares, a sub-mesh of the merged mesh),
    // 5 trees into Ground/樹林_西北. Once: if the woods already have them, nothing happens. Returns what it did.
    public static string MoveParkSideTreesInPrefab()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new Exception("請先離開 Play 模式再執行。");
        // only the tree (LoadAssets would set the district materials' colours again)
        treePf = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Tree.prefab") ?? throw new Exception("找不到 Assets/Prefabs/Tree.prefab");
        var root = PrefabUtility.LoadPrefabContents(PrefabPath);
        try
        {
            var woods = root.transform.Find("Ground/樹林_西北") ?? throw new Exception(PrefabPath + " 裡找不到 Ground/樹林_西北");
            if (woods.Cast<Transform>().Any(t => t.name == "Tree_從大學路移來")) return "已經移過了，沒有變更";
            var ext = root.transform.Find("DaxueRoad_Ext") ?? throw new Exception(PrefabPath + " 裡找不到 DaxueRoad_Ext");
            var row = ext.Find("Trees_W") ?? throw new Exception("找不到 DaxueRoad_Ext/Trees_W");
            // the street trees: south side (z' < 0), between ShennongRoad's part and 裕農路
            var gone = new List<Vector3>();
            foreach (Transform t in row.Cast<Transform>().ToList())
            {
                if (PrefabUtility.GetCorrespondingObjectFromOriginalSource(t.gameObject) != treePf) continue;
                var w = t.position;
                float xp = Xp(w.x, w.z), zp = Zp(w.x, w.z);
                if (zp > 0f || xp > -120f || xp < -ParkSideEndXp) continue;
                gone.Add(w);
                Object.DestroyImmediate(t.gameObject);
            }
            // their pits: the soil sub-mesh's triangles that lie in a 1.2 m square round one of them
            var road = ext.Find("路面") ?? throw new Exception("找不到 DaxueRoad_Ext/路面");
            var mf = road.GetComponent<MeshFilter>();
            var mats = road.GetComponent<MeshRenderer>().sharedMaterials;
            var mesh = mf.sharedMesh;
            int soil = Array.FindIndex(mats, m => m && m.name.Contains("FieldSoil"));
            int pits = 0;
            if (soil >= 0 && soil < mesh.subMeshCount && gone.Count > 0)
            {
                var v = mesh.vertices;
                var tri = mesh.GetTriangles(soil);
                var keep = new List<int>();
                bool InPit(int i)
                {
                    var w = road.TransformPoint(v[i]);
                    return gone.Any(c => Mathf.Abs(Xp(w.x, w.z) - Xp(c.x, c.z)) < .65f && Mathf.Abs(Zp(w.x, w.z) - Zp(c.x, c.z)) < .65f);
                }
                for (int i = 0; i < tri.Length; i += 3)
                {
                    if (InPit(tri[i]) && InPit(tri[i + 1]) && InPit(tri[i + 2])) { pits++; continue; }
                    keep.Add(tri[i]); keep.Add(tri[i + 1]); keep.Add(tri[i + 2]);
                }
                mesh.SetTriangles(keep, soil);
                EditorUtility.SetDirty(mesh);
                var col = road.GetComponent<MeshCollider>();
                if (col && col.sharedMesh == mesh) { col.sharedMesh = null; col.sharedMesh = mesh; }
            }
            int added = PlantParkSideTrees(woods);
            AssetDatabase.SaveAssets();
            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath, out bool ok);
            if (!ok) throw new Exception("Prefab 存檔失敗：" + PrefabPath);
            return $"移除行道樹 {gone.Count} 棵、樹穴三角形 {pits} 個，樹林_西北 加種 {added} 棵";
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    static int TreeRow(Transform g, string name, Vector2 a, Vector2 b, float step)
    {
        var t = Group(name, g);
        int n = 0;
        float len = Vector2.Distance(a, b);
        for (float d = 0f; d <= len + .01f; d += step, n++)
        {
            var p = Vector2.Lerp(a, b, d / len);
            planted.Add(p);
            Place(treePf, t, new Vector3(p.x, 0f, p.y), R(0f, 360f), R(.9f, 1.15f));
        }
        return n;
    }

    // ───────────────────────── map boundary ─────────────────────────
    // Invisible walls just outside the ground (x ±200, z -269). The west wall runs up to the end of the ground (z 320);
    // the east one stops at Daxue Rd, where the campus begins (its bridges reach past x 200). Daxue Rd's two ends have
    // their own walls (see BuildDaxueExt).

    static void BuildBoundary(Transform g)
    {
        void Wall(string name, Vector3 c, Vector3 size)
        {
            var w = new GameObject(name).AddComponent<BoxCollider>();
            w.transform.SetParent(g, false);
            w.center = c;
            w.size = size;
        }
        float eastTop = ZOnDaxue(BoundE, DaxueW + DaxueKerb + DaxueWalk) + 1f;
        // west: x -200 up to Wenxue Rd's south sidewalk, along it out to BoundW2, then north at BoundW2 to the end of the
        // ground (z 320), closed off there
        float wz = WenxueZ - 4f - .25f - 3f;
        Wall("邊界牆_西", new Vector3(BoundW - .5f, 3f, (BoundS - 1f + wz) / 2f), new Vector3(1f, 6f, wz - BoundS + 1f));
        Wall("邊界牆_文學路南側", new Vector3((BoundW2 + BoundW) / 2f - .5f, 3f, wz - .5f), new Vector3(BoundW - BoundW2 + 1f, 6f, 1f));
        Wall("邊界牆_西_升學路外", new Vector3(BoundW2 - .5f, 3f, (wz + 320f) / 2f), new Vector3(1f, 6f, 320f - wz + 1f));
        Wall("邊界牆_西北", new Vector3((BoundW2 + BoundW) / 2f, 3f, 320.5f), new Vector3(BoundW - BoundW2 + 1f, 6f, 1f));
        Wall("邊界牆_東", new Vector3(BoundE + .5f, 3f, (BoundS - 1f + eastTop) / 2f), new Vector3(1f, 6f, eastTop - BoundS + 1f));
        Wall("邊界牆_南", new Vector3(0f, 3f, BoundS - .5f), new Vector3(BoundE - BoundW + 2f, 6f, 1f));
    }

    // a road-closed barrier from p0 to p1: posts every 2 m with two rails striped red and white
    static void Barricade(MB mb, Vector3 p0, Vector3 p1)
    {
        var d = new Vector2(p1.x - p0.x, p1.z - p0.z);
        float len = d.magnitude;
        var u = d / len;
        Vector2 P(float t) => new Vector2(p0.x, p0.z) + u * t;
        int posts = Mathf.Max(1, Mathf.RoundToInt(len / 2f));
        for (int i = 0; i <= posts; i++) mb.Prism(barPost, OBox(P(len * i / posts), u, .05f, .05f), 0f, 1.15f);
        int segs = Mathf.Max(1, Mathf.RoundToInt(len / .6f));
        for (int i = 0; i < segs; i++)
        {
            var c = P(len * (i + .5f) / segs);
            var m = i % 2 == 0 ? barRed : barWhite;
            mb.Prism(m, OBox(c - new Vector2(-u.y, u.x) * .06f, u, len / segs / 2f, .025f), .55f, .75f);
            mb.Prism(m, OBox(c - new Vector2(-u.y, u.x) * .06f, u, len / segs / 2f, .025f), .9f, 1.1f);
        }
    }
}
