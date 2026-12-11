using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

/// <summary>
/// 神農路以外的道路網與地面：北到大學路一段、西到裕農路、東到富農路、南到三興路（地圖範圍，依 Google 空拍圖）。
/// 選單：Tools → 神農路 → 建立周邊道路與地面
///
/// 已經做好的神農路、各路口、大學路（±120 m）、校門區、店家都不動：這裡只從它們的道路盡頭接下去。
/// 現有路口的位置是實測的、以它為準；空拍圖只用來決定其他道路的相對位置與形狀，
/// 換算方式：x 用空拍圖的比例尺（0.358 m／像素），z 在神農路已知的路口之間分段內插
/// （大學路 150、校門路口 81.5、原點 0、B -71、C -189.5、S -240.5），所以東西向道路的 z 會跟著現有路口伸縮。
///
/// 產生的東西都在 Assets/Prefabs/DistrictRoads.prefab（網格在 Assets/Road/Meshes/DistrictRoads_Meshes.asset），
/// 場景裡只放一個實例；重新執行會重建這個 Prefab（Prefab 裡的手動修改會被蓋掉，要改就改這個腳本）。
/// 建築物還沒做：建築用地先留草地。地圖邊界（x ±200，裕農路以西到升學路外 x -316；z -269、大學路兩端）有看不見的牆，道路伸出邊界的地方放路障。
/// </summary>
public static class DistrictRoadsBuilder
{
    const string ScenePath = "Assets/Scenes/FirstPerson_CCU_Gate.unity";
    const string PrefabPath = "Assets/Prefabs/DistrictRoads.prefab";
    const string MeshPath = "Assets/Road/Meshes/DistrictRoads_Meshes.asset";
    const string InstanceName = "DistrictRoads";
    const string MatDir = "Assets/Materials/District";
    const float Tile = 1.2f;                         // sidewalk texture tile, same as the other roads
    const float DashLen = 4f, DashStep = 10f;        // lane dashes 4 m, gaps 6 m (Taiwan standard)
    const float RoadY = .02f, PaintY0 = .025f, PaintY1 = .035f, KerbH = .16f, WalkH = .15f;
    const float BoundW = -200f, BoundE = 200f, BoundS = -269f;   // the ground ends at x ±200; Shennong Rd ends at z -269
    // West of Yunong Rd the map takes in the block of the L-shaped row of shops on Daxue Rd and Yunong Rd (FamilyMart …
    // My Warm Day), from the Google aerial: Shengxue Rd (升學路) meets Daxue Rd at right angles 105 m west of the
    // Yunong corner and bends south (x -310) to Wenxue Rd; Shengxue 1st St (升學一街) runs behind the shops, along Daxue
    // Rd 58 m south of it from Shengxue Rd, then bends south (x -238.4) to Wenxue Rd. Walls at x BoundW2 and along
    // Wenxue Rd's south side.
    const float BoundW2 = -316f, Sx1X = -238.4f;          // Shengxue 1st St's N–S leg
    const float SxLuXp = -302.5f, SxLuBendZp = -76f;      // Shengxue Rd's leg off Daxue Rd (x'), where it bends (z')
    const float Sx1Zp = -58f;                             // Shengxue 1st St's leg along Daxue Rd (z')
    // a point of Daxue's frame (x', z') in the world (x, z), and back
    static Vector2 DW(float xp, float zp) => new Vector2(xp * Cos + zp * Sin, DaxueSouth - xp * Sin + zp * Cos);
    static float Xp(float x, float z) => x * Cos - (z - DaxueSouth) * Sin;
    static Vector2 SxLuBend => DW(SxLuXp, SxLuBendZp);
    static Vector2 Sx1Bend => new Vector2(Sx1X, ZOnDaxue(Sx1X, Sx1Zp));

    // Daxue Rd as ShennongRoadBuilder builds it: the south kerb face runs through (0, 150), 20° south of east.
    // Its own frame: x' along the road (east-south-east), z' across (0 = south kerb face, 22 = north kerb face).
    const float DaxueSouth = 150f, DaxueW = 22f, DaxueKerb = .25f, DaxueWalk = 4f, DaxueOld = 120f;
    const float DaxueEndW = 330f, DaxueEndE = 202f;  // |x'| of the new ends; the corners stay inside x BoundW2 … 199
    static readonly float Sin = Mathf.Sin(20f * Mathf.Deg2Rad), Cos = Mathf.Cos(20f * Mathf.Deg2Rad);
    static float Zp(float x, float z) => x * Sin + (z - DaxueSouth) * Cos;
    static float ZOnDaxue(float x, float zp) => DaxueSouth + (zp - x * Sin) / Cos;
    // the part of a world polygon south of Daxue's line z' = zp
    static List<Vector2> SouthOf(List<Vector2> p, float zp) => Clip(p, -Sin, -Cos, -zp - Cos * DaxueSouth);

    enum Kind { Main, Lane }

    // An axis-aligned street. Along = z for N–S streets, x for E–W ones; across = offset from the centre line.
    sealed class Road
    {
        public string Name;
        public bool NS;
        public float C, Hw, A, B;            // centre line (x or z), half width kerb to kerb, extent along (A < B)
        public Kind Kind = Kind.Main;        // Lane: asphalt only (no kerbs, sidewalks or paint), like the narrow lanes here
        public float KerbW = .25f, WalkW = 3f;
        public Material Walk;                // null = Sidewalk
        public bool JoinA, JoinB;            // the end carries on an existing road: nothing added across it
        public bool CapA, CapB;              // dead end: a kerb across
        public bool BarrierA, BarrierB;      // runs out of the map: road-closed barrier (and the boundary wall)
        public bool Daxue;                   // the B end runs into Daxue Rd: everything is cut along its south edge
        public bool Local;                   // laid out in Daxue's frame (C, A, B in x' / z'): built under a group turned with it
        public float[] Lanes = new float[0]; // dashed white lane lines at ± these offsets
        public bool Centre = true, Edge = true, Crosswalks, Lights;
        public float? Phase;                 // dashes start at Phase + 10 k, to carry on an existing street's dashes
        public float? YellowDash;            // centre line as yellow dashes starting at YellowDash + 10 k (the gate street's style)
        public bool Apron;                   // no kerbs or sidewalks: the asphalt runs out to where the sidewalk's outer edge would be
        public bool IsMain => Kind == Kind.Main;
        public float AsphaltHw => Apron ? Outer : Hw;
        public float Outer => Hw + KerbW + WalkW;
    }

    static Material grassGround;
    static Material asphalt, curb, sidewalk, slabs, gutter, white, yellow, fieldSoil, fieldSoilDark, crop, cropDry, pineapple,
        weeds, bush, lawn, barRed, barWhite, barPost;
    static GameObject treePf, streetLightPf, planterLampPf;
    static readonly List<Mesh> meshes = new List<Mesh>();
    static System.Random rng;

    [MenuItem("Tools/神農路/建立周邊道路與地面（大學路–裕農路–富農路–三興路）")]
    static void Menu()
    {
        try { Debug.Log(Build()); }
        catch (Exception e) { EditorUtility.DisplayDialog("周邊道路與地面", e.Message, "OK"); throw; }
    }

    public static string Build()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new Exception("請先離開 Play 模式再執行。");
        var scene = EditorSceneManager.GetActiveScene();
        if (scene.path != ScenePath) throw new Exception("請先打開 " + ScenePath + " 再執行。");
        var (count, lights, trees) = BuildPrefabAsset();

        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("建立周邊道路與地面");
        int group = Undo.GetCurrentGroup();
        var old = scene.GetRootGameObjects().FirstOrDefault(g => g.name == InstanceName);
        if (old) Undo.DestroyObjectImmediate(old);
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath), scene);
        inst.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        Undo.RegisterCreatedObjectUndo(inst, "建立周邊道路與地面");
        Undo.CollapseUndoOperations(group);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);

        return $"周邊道路與地面完成：{count} 條道路、{lights} 支路燈、{trees} 棵樹（{PrefabPath}，{meshes.Count} 個網格存在 {MeshPath}）；場景已存檔。之後請重新產生小地圖。";
    }

    // Rebuilds only the prefab (and its mesh asset); the scene's instance follows it as long as it has no overrides.
    // Used when the scene has unsaved changes of someone else's that must not be saved along with it.
    public static string BuildPrefabOnly()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new Exception("請先離開 Play 模式再執行。");
        var (count, lights, trees) = BuildPrefabAsset();
        return $"周邊道路 Prefab 重建完成：{count} 條道路、{lights} 支路燈、{trees} 棵樹（{PrefabPath}）；場景沒有存檔。之後請重新產生小地圖。";
    }

    static (int roads, int lights, int trees) BuildPrefabAsset()
    {
        LoadAssets();
        rng = new System.Random(20261206);
        meshes.Clear();

        var roads = Roads();
        var root = new GameObject(InstanceName);
        int lights = 0, trees = 0;
        try
        {
            var rg = Group("Roads", root.transform);
            var rl = Group("Roads_大學路方向", root.transform);
            rl.localPosition = new Vector3(0f, 0f, DaxueSouth);
            rl.localRotation = Quaternion.Euler(0f, 20f, 0f);
            foreach (var r in roads) lights += BuildRoad(r.Local ? rl : rg, r, roads);
            BuildSpecialPieces(rg);
            BuildCorners(rg, roads);
            BuildBends(rg, roads);
            BuildDaxueExt(root.transform, roads, ref trees);
            trees += BuildGroundCover(Group("Ground", root.transform));
            BuildBoundary(Group("MapBoundary", root.transform));
            SavePrefab(root);
        }
        finally { Object.DestroyImmediate(root); }
        return (roads.Count, lights, trees);
    }

    // ───────────────────────── the streets ─────────────────────────
    // Positions from the aerial (see the header). Cross-sections follow the streets they join: the side streets at
    // B / C / S have 0.25 m kerbs and 3 m sidewalks, the gate junction's cross street 0.2 m kerbs and 4 m stone slabs.

    const float YunongX = -173f, MidX = -106.3f, ParkWX = -96.7f, ParkEX = 96.7f, Gy1X = 103.5f, FunongX = 172.6f;
    const float BZ = -71f, CZ = -189.5f, SZ = -240.5f, GateZ = 81.5f;
    const float WenxueZ = 77f, Yunong1Z = 61.6f, Lane186Z = 60.2f, Funong1Z = -9.4f, RuifengZ = -129.1f, ZhengyiZ = -160.1f;

    static List<Road> Roads() => new List<Road>
    {
        // boundary streets: four lanes, double yellow centre line
        // 裕農路 has no sidewalks (decided 2026/12/8): asphalt out to where their outer edge was (x -183.75 … -162.25)
        new Road { Name = "裕農路", NS = true, C = YunongX, Hw = 7.5f, A = BoundS, B = 220f, BarrierA = true, Daxue = true, Apron = true,
                   Lanes = new[] { 3.75f }, Crosswalks = true, Lights = true },
        new Road { Name = "富農路", NS = true, C = FunongX, Hw = 8f, A = BoundS, B = 95f, BarrierA = true, Daxue = true,
                   Lanes = new[] { 3.9f }, Crosswalks = true, Lights = true },
        new Road { Name = "三興路_西段", C = SZ, Hw = 5f, A = BoundW, B = -50.25f, BarrierA = true, JoinB = true, Crosswalks = true, Lights = true, Apron = true },   // no sidewalks (2026/12/9, street view)
        new Road { Name = "三興路_東段", C = SZ, Hw = 5f, A = 50.25f, B = BoundE, JoinA = true, BarrierB = true, Crosswalks = true, Lights = true, Apron = true },

        // Park Rd (公園路): from B and C it runs out to a loop round the two parks (the N–S legs at x ±96.7)
        // 公園路北 has no sidewalks (decided 2026/12/6, like 神農一街／二街): asphalt out to |z - BZ| 10.25
        new Road { Name = "公園路北_西段", C = BZ, Hw = 7f, A = MidX - 3f, B = -50.25f, CapA = true, JoinB = true, Apron = true,
                   Lanes = new[] { 3.5f }, Phase = 9.6f, Lights = true },
        new Road { Name = "公園路北_東段", C = BZ, Hw = 7f, A = 50.25f, B = Gy1X + 3.5f, JoinA = true, CapB = true, Apron = true,
                   Lanes = new[] { 3.5f }, Phase = 6.4f, Lights = true },
        new Road { Name = "公園路南_西段", C = CZ, Hw = 7f, A = ParkWX - 7f, B = -50.25f, JoinB = true, Apron = true,
                   Lanes = new[] { 3.5f }, Phase = 9.6f, Lights = true },
        new Road { Name = "公園路南_東段", C = CZ, Hw = 7f, A = 50.25f, B = ParkEX + 7f, JoinA = true, Apron = true,
                   Lanes = new[] { 3.5f }, Phase = 6.4f, Lights = true },
        new Road { Name = "公園路_西側南北段", NS = true, C = ParkWX, Hw = 7f, A = CZ - 7f, B = BZ + 7f, Lanes = new[] { 3.5f }, Lights = true },
        new Road { Name = "公園路_東側南北段", NS = true, C = ParkEX, Hw = 7f, A = CZ - 7f, B = BZ + 7f, Lanes = new[] { 3.5f }, Lights = true },

        // other streets
        new Road { Name = "瑞豐路", C = RuifengZ, Hw = 6f, A = BoundW, B = ParkWX, BarrierA = true, Lanes = new[] { 3f }, Crosswalks = true, Lights = true },
        new Road { Name = "正義路", C = ZhengyiZ, Hw = 6f, A = ParkEX, B = BoundE, BarrierB = true, Lanes = new[] { 3f }, Crosswalks = true, Lights = true },
        new Road { Name = "文學路_路口段", C = WenxueZ, Hw = 4f, A = BoundW2, B = YunongX, BarrierA = true, Crosswalks = true },
        // Shengxue Rd and Shengxue 1st St (west of Yunong Rd): the N–S legs here, the legs along / across Daxue Rd in
        // its frame; the bends between them are BuildBends
        new Road { Name = "升學路_南北段", NS = true, C = SxLuBend.x, Hw = 4f, A = WenxueZ - 4f, B = SxLuBend.y - 3f, JoinB = true, Crosswalks = true },
        new Road { Name = "升學路_接大學路段", NS = true, Local = true, C = SxLuXp, Hw = 4f, A = SxLuBendZp + 3f, B = 5f, JoinA = true,
                   Daxue = true, Crosswalks = true, Apron = true },
        new Road { Name = "升學一街_南北段", NS = true, C = Sx1X, Hw = 4f, A = WenxueZ - 4f, B = Sx1Bend.y - 8f, JoinB = true, Crosswalks = true },
        new Road { Name = "升學一街_沿大學路段", Local = true, C = Sx1Zp, Hw = 4f, A = SxLuXp, B = Xp(Sx1Bend.x, Sx1Bend.y) - 8f, JoinB = true },
        new Road { Name = "富農一街_路口段", C = Funong1Z, Hw = 4f, A = FunongX, B = BoundE, BarrierB = true, Crosswalks = true },
        // no sidewalks on 神農一街／二街 (street view): asphalt out to |z| 7.6 like Road/Asphalt_CrossWest in the scene
        new Road { Name = "神農二街_延伸", Kind = Kind.Lane, C = 0f, Hw = 7.6f, A = MidX, B = -100f, JoinB = true },
        new Road { Name = "校門路口橫向道路_西段延伸", C = GateZ, Hw = 7.6f, KerbW = .2f, WalkW = 4f, A = MidX, B = -97f, JoinB = true,
                   Centre = false, Edge = false },
        new Road { Name = "校門路口橫向道路_東段延伸", C = GateZ, Hw = 7.6f, KerbW = .2f, WalkW = 4f, A = 65f, B = ParkEX, JoinA = true, CapB = true,
                   Centre = false, Edge = false, YellowDash = 68.5f },

        // narrow lanes: asphalt only
        new Road { Name = "巷道_裕農路與神農路之間", NS = true, Kind = Kind.Lane, C = MidX, Hw = 3f, A = BZ, B = 93.3f },
        new Road { Name = "公園一街_南北段", NS = true, Kind = Kind.Lane, C = Gy1X, Hw = 3.5f, A = BZ, B = Lane186Z },
        new Road { Name = "神農路186巷_公園一街", Kind = Kind.Lane, C = Lane186Z, Hw = 3.5f, A = 16.5f, B = FunongX, JoinA = true },
        new Road { Name = "裕農一街", Kind = Kind.Lane, C = Yunong1Z, Hw = 3f, A = YunongX, B = -36f },
    };

    // the gate street's stone slabs (same UVs as the gate area: world metres, z shifted 34.5 m)
    static Material WalkMat(Road r) => r.Walk ? r.Walk : r.KerbW < .24f ? slabs : sidewalk;

    // does p (perpendicular to r) leave r on side s (+1 = east / north)?
    static bool Attached(Road r, Road p, int s)
    {
        if (p.Local != r.Local || p.NS == r.NS || p.C < r.A - .05f || p.C > r.B + .05f) return false;
        float edge = r.C + s * r.Hw;
        return s > 0 ? p.B > edge + .3f && p.A < edge + .05f : p.A < edge - .3f && p.B > edge - .05f;
    }

    static bool Crosses(Road r, Road p) => Attached(r, p, 1) || Attached(r, p, -1);
    static bool Crosswalk(Road r, Road p) => r.Crosswalks && p.Crosswalks;

    // z of the crosswalk's north edge where a street meets Daxue Rd: just short of Daxue's sidewalk at the street's lowest corner
    static float DaxueTop(Road r) => r.Local ? -DaxueKerb - DaxueWalk - .75f : Mathf.Min(ZOnDaxue(r.C - r.Outer, -DaxueKerb - DaxueWalk), ZOnDaxue(r.C + r.Outer, -DaxueKerb - DaxueWalk)) - .75f;

    static int BuildRoad(Transform parent, Road r, List<Road> all)
    {
        var g = Group(r.Name, parent);
        var mb = new MB();
        float? clipRoad = r.Daxue ? .5f : (float?)null, clipKerb = r.Daxue ? 0f : (float?)null, clipWalk = r.Daxue ? -DaxueKerb - DaxueWalk : (float?)null;
        RRect(mb, r, asphalt, r.A, r.B, -r.AsphaltHw, r.AsphaltHw, 0f, RoadY, clipRoad);
        int lights = 0;
        if (r.IsMain)
        {
            float ExtKerb(bool join, bool barrier) => join || barrier ? 0f : r.KerbW;
            float ExtWalk(bool join, bool barrier, bool cap) => join || barrier ? 0f : cap ? r.KerbW : r.KerbW + r.WalkW;
            foreach (int s in new[] { -1, 1 })
            {
                if (r.Apron) break;
                var others = all.Where(p => Attached(r, p, s)).ToList();
                // a rounded corner takes over the kerb and sidewalk for the length of its arc
                float Lo(Road p) => RoundAt(r, s, p, -1);
                float Hi(Road p) => RoundAt(r, s, p, 1);
                var kerbGaps = others.Select(p => (p.C - p.AsphaltHw - Lo(p), p.C + p.AsphaltHw + Hi(p)));
                var walkGaps = others.Select(p => p.IsMain && !p.Apron
                    ? (p.C - (Lo(p) > 0f ? p.Hw + Lo(p) : p.Hw + p.KerbW), p.C + (Hi(p) > 0f ? p.Hw + Hi(p) : p.Hw + p.KerbW))
                    : (p.C - p.AsphaltHw - Lo(p), p.C + p.AsphaltHw + Hi(p)));
                // past an end the kerb and sidewalk turn the corner, unless another street's asphalt is there
                float Ext(float e, int end, float v0, float v1) =>
                    e > 0f && Occupied(r, end < 0 ? r.A - e : r.B, end < 0 ? r.A : r.B + e, s * v0, s * v1, all) ? 0f : e;
                float k0 = r.A - Ext(ExtKerb(r.JoinA, r.BarrierA), -1, r.Hw, r.Hw + r.KerbW);
                float k1 = r.B + (r.Daxue ? 0f : Ext(ExtKerb(r.JoinB, r.BarrierB), 1, r.Hw, r.Hw + r.KerbW));
                var dc = r.Daxue ? DaxueCorner(r, s) : null;   // rounded into Daxue Rd: both end square at the arc
                float? ck = dc != null ? null : clipKerb, cw = dc != null ? null : clipWalk;
                if (dc != null) k1 = DW(dc.T2.x, dc.T2.y).y;
                foreach (var (lo, hi) in Subtract(k0, k1, kerbGaps))
                    RRect(mb, r, curb, lo, hi, s * r.Hw, s * (r.Hw + r.KerbW), 0f, KerbH, ck);
                float w0 = r.A - Ext(ExtWalk(r.JoinA, r.BarrierA, r.CapA), -1, r.Hw + r.KerbW, r.Outer);
                float w1 = r.B + (r.Daxue ? 0f : Ext(ExtWalk(r.JoinB, r.BarrierB, r.CapB), 1, r.Hw + r.KerbW, r.Outer));
                if (dc != null) w1 = k1;
                foreach (var (lo, hi) in Subtract(w0, w1, walkGaps))
                    RRect(mb, r, WalkMat(r), lo, hi, s * (r.Hw + r.KerbW), s * r.Outer, 0f, WalkH, cw);
            }
            float capV = r.Apron ? r.Outer : r.Hw + r.KerbW;
            if (r.CapA) RRect(mb, r, curb, r.A - r.KerbW, r.A, -capV, capV, 0f, KerbH, null);
            if (r.CapB) RRect(mb, r, curb, r.B, r.B + r.KerbW, -capV, capV, 0f, KerbH, null);
            BuildMarkings(g, r, all);
            lights = PlaceLights(g, r, all);
            var bar = new MB();
            if (r.BarrierA) Barricade(bar, RPoint(r, r.A + .6f, -r.Outer), RPoint(r, r.A + .6f, r.Outer));
            if (r.BarrierB) Barricade(bar, RPoint(r, r.B - .6f, -r.Outer), RPoint(r, r.B - .6f, r.Outer));
            Emit(g, "路障", bar, false);
        }
        Emit(g, "路面", mb, true);
        return lights;
    }

    // does the rectangle (along u0..u1, across v0..v1 of r) overlap another street's asphalt?
    static bool Occupied(Road r, float u0, float u1, float v0, float v1, List<Road> all)
    {
        var a = RPoint(r, Mathf.Min(u0, u1), Mathf.Min(v0, v1));
        var b = RPoint(r, Mathf.Max(u0, u1), Mathf.Max(v0, v1));
        float x0 = Mathf.Min(a.x, b.x), x1 = Mathf.Max(a.x, b.x), z0 = Mathf.Min(a.z, b.z), z1 = Mathf.Max(a.z, b.z);
        foreach (var p in all)
        {
            if (p == r || p.Local != r.Local) continue;
            float h = p.AsphaltHw;
            float px0 = p.NS ? p.C - h : p.A, px1 = p.NS ? p.C + h : p.B, pz0 = p.NS ? p.A : p.C - h, pz1 = p.NS ? p.B : p.C + h;
            if (x0 < px1 - .05f && x1 > px0 + .05f && z0 < pz1 - .05f && z1 > pz0 + .05f) return true;
        }
        return false;
    }

    static Vector3 RPoint(Road r, float u, float v) => r.NS ? new Vector3(r.C + v, 0f, u) : new Vector3(u, 0f, r.C + v);

    static void RRect(MB mb, Road r, Material m, float u0, float u1, float v0, float v1, float y0, float y1, float? clip)
    {
        if (r.Local)   // Daxue's frame: the clip is simply z' <= clip
        {
            float x0 = r.NS ? r.C + v0 : u0, x1 = r.NS ? r.C + v1 : u1, z0 = r.NS ? u0 : r.C + v0, z1 = r.NS ? u1 : r.C + v1;
            if (Mathf.Abs(x1 - x0) < 1e-3f || Mathf.Abs(z1 - z0) < 1e-3f) return;
            var p = RectPoly(Mathf.Min(x0, x1), Mathf.Max(x0, x1), Mathf.Min(z0, z1), Mathf.Max(z0, z1));
            if (clip.HasValue) p = Clip(p, 0f, -1f, -clip.Value);
            mb.Prism(m, p, y0, y1);
            return;
        }
        if (r.NS) Rect(mb, m, r.C + v0, r.C + v1, u0, u1, y0, y1, clip);
        else Rect(mb, m, u0, u1, r.C + v0, r.C + v1, y0, y1, clip);
    }

    static void Rect(MB mb, Material m, float x0, float x1, float z0, float z1, float y0, float y1, float? clip)
    {
        if (Mathf.Abs(x1 - x0) < 1e-3f || Mathf.Abs(z1 - z0) < 1e-3f) return;
        var p = RectPoly(Mathf.Min(x0, x1), Mathf.Max(x0, x1), Mathf.Min(z0, z1), Mathf.Max(z0, z1));
        if (clip.HasValue) p = SouthOf(p, clip.Value);
        mb.Prism(m, p, y0, y1);
    }

    // ───────────────────────── rounded corners (2026/12/9) ─────────────────────────
    // Where two streets meet at right angles and at least one has kerbs, each corner is rounded (CornerKit): the kerb
    // follows an arc tangent to both kerb lines, the old square corner becomes road, the sidewalk follows the arc and
    // the crosswalks carry on over the new road up to it. The radius goes with the narrower street (half width less
    // 1 m, 3 … 6 m), so the right turns (TrafficBuilder) keep about 1.5 m or more off the kerb. Not where the shops on
    // Yunong Rd's west side stand on the corner (文學路), nor on the lanes or the streets in Daxue's frame.

    const float CornerMin = 3f, CornerMax = 6f;

    static float CornerR(Road ns, Road ew, int sx, int sz)
    {
        if (!ns.NS || ew.NS || !ns.IsMain || !ew.IsMain || ns.Local || ew.Local || (ns.Apron && ew.Apron)) return 0f;
        if (ew.Name.StartsWith("文學路")) return 0f;
        if (ew.C < ns.A - .05f || ew.C > ns.B + .05f || ns.C < ew.A - .05f || ns.C > ew.B + .05f) return 0f;
        float r = Mathf.Clamp(Mathf.Min(ns.Hw, ew.Hw) - 1f, CornerMin, CornerMax);
        // both streets carry on past the corner for more than the arc
        float nsArm = sz > 0 ? ns.B - (ew.C + ew.AsphaltHw) : ew.C - ew.AsphaltHw - ns.A;
        float ewArm = sx > 0 ? ew.B - (ns.C + ns.AsphaltHw) : ns.C - ns.AsphaltHw - ew.A;
        return nsArm > r + 1f && ewArm > r + 1f ? r : 0f;
    }

    // the radius of the corner on side s of r, at the end e (along r) of the crossing street p
    static float RoundAt(Road r, int s, Road p, int e) => r.NS ? CornerR(r, p, s, e) : CornerR(p, r, e, s);

    static CornerKit Corner(Road ns, Road ew, int sx, int sz, float R) =>
        new CornerKit(new Vector2(ns.C + sx * ns.AsphaltHw, ew.C + sz * ew.AsphaltHw), new Vector2(0f, sz), new Vector2(sx, 0f), R);

    static float KerbOf(Road a, Road b) => a.Apron ? b.KerbW : b.Apron ? a.KerbW : Mathf.Min(a.KerbW, b.KerbW);
    static float Reach(Road r) => r.Apron ? 0f : r.KerbW + r.WalkW;

    // the kerb arc, the road filling the old corner and the sidewalk inside the arc
    static void CornerPieces(MB mb, CornerKit c, float kerb, float out1, float out2, Material walk, float gutterW = 0f)
    {
        foreach (var q in c.Band(c.R - kerb, c.R)) mb.Prism(curb, q, 0f, KerbH);
        if (gutterW > 0f) foreach (var q in c.Band(c.R, c.R + gutterW)) mb.Prism(gutter, q, 0f, RoadY + .002f);
        mb.Prism(asphalt, c.Wedge(c.R + gutterW), 0f, RoadY);
        foreach (var half in c.Sidewalk(c.R - kerb, out1, out2)) mb.Prism(walk, half, 0f, WalkH);
    }

    // more stripes of a crosswalk (bars 0.45 m every 0.85 m, 4 m long) past the kerb line, each as long as the road
    // under it allows: `first` is the centre of the first new stripe, `step` the way they go, `start` where they start
    // (along `dir`)
    static void CornerStripes(MB paint, CornerKit c, Func<float, Vector2> start, Vector2 dir, float first, float step, float limit, float margin = .15f)
    {
        for (float v = first; Mathf.Abs(v - first) < limit; v += step)
        {
            var s0 = start(v);
            float len = c.StripeLength(s0, dir, .45f, 4f, margin);
            if (len >= 1f) paint.Prism(white, CornerKit.Stripe(s0, dir, len, .45f), PaintY0, PaintY1);
        }
    }

    static void BuildCorners(Transform parent, List<Road> roads)
    {
        var g = Group("轉角", parent);
        var mb = new MB(); var paint = new MB();
        int n = 0;
        foreach (var ns in roads.Where(r => r.NS))
        foreach (var ew in roads.Where(r => !r.NS))
        foreach (int sx in new[] { -1, 1 })
        foreach (int sz in new[] { -1, 1 })
        {
            float R = CornerR(ns, ew, sx, sz);
            if (R <= 0f) continue;
            var c = Corner(ns, ew, sx, sz, R);
            CornerPieces(mb, c, KerbOf(ns, ew), Reach(ns), Reach(ew), WalkMat(ns.Apron ? ew : ns));
            n++;
            if (!Crosswalk(ns, ew)) continue;
            int Bars(Road r) => Mathf.FloorToInt(2f * (r.Hw - .6f) / .85f) + 1;
            // across ns, on its arm sz (as BuildMarkings: from ew.Hw + 0.75 beyond ew's centre, 4 m on)
            if (!ns.Apron && ArmLen(ns, ew, sz) > ew.Hw + 6.5f)
            {
                float near = ew.C + sz * (ew.Hw + .75f);
                CornerStripes(paint, c, v => new Vector2(ns.C + sx * v, near), new Vector2(0f, sz), (Bars(ns) - 1) * .85f / 2f + .85f, .85f, R + 2f);
            }
            if (!ew.Apron && ArmLen(ew, ns, sx) > ns.Hw + 6.5f)
            {
                float near = ns.C + sx * (ns.Hw + .75f);
                CornerStripes(paint, c, v => new Vector2(near, ew.C + sz * v), new Vector2(sx, 0f), (Bars(ew) - 1) * .85f / 2f + .85f, .85f, R + 2f);
            }
        }
        Emit(g, "路面", mb, true);
        Emit(g, "標線", paint, false);
    }

    // The corners where a street runs into Daxue Rd (70° on the east side of the mouth, 110° on the west), in Daxue's
    // frame (x', z'); null where the corner stays square.
    static readonly Dictionary<string, float> ObtuseR = new Dictionary<string, float> { { "富農路", 20f }, { "裕農路", 12f } };

    static CornerKit DaxueCorner(Road r, int side)
    {
        if (!r.Daxue || r.Local || !r.IsMain) return null;
        // the west corner is obtuse: the right turn from Daxue sweeps in from the stop line, well before the corner, so
        // the kerb needs a much bigger radius to stay 1.5 m clear of it (fitted to the TrafficBuilder paths, 2026/12/9)
        float R = side < 0 && ObtuseR.TryGetValue(r.Name, out float big) ? big : Mathf.Clamp(r.Hw - 1f, CornerMin, CornerMax);
        float x = r.C + side * r.AsphaltHw;   // the street's kerb (or the apron's edge) in world x
        var k = new Vector2((x - 0f * Sin) / Cos, 0f);
        return new CornerKit(k, new Vector2(side, 0f), new Vector2(Sin, -Cos), R);
    }

    // Lane lines, edge lines, centre line, crosswalks and stop lines (Taiwan style, like the side streets at B and C).
    // Lines stop at a crosswalk's stop line (2 m before it), or just past the sidewalk of a street without crosswalks;
    // a lane coming in only breaks the edge line on its side.
    static void BuildMarkings(Transform g, Road r, List<Road> all)
    {
        var mb = new MB();
        var cuts = new List<(float, float)>();
        var edgeCuts = new Dictionary<int, List<(float, float)>> { { -1, new List<(float, float)>() }, { 1, new List<(float, float)>() } };
        foreach (var p in all.Where(p => Crosses(r, p)))
        {
            if (p.IsMain)
            {
                float half = StopDist(r, p) + .4f;   // lines end at the stop line
                cuts.Add((p.C - half, p.C + half));
            }
            else
                foreach (int s in new[] { -1, 1 })
                    if (Attached(r, p, s)) edgeCuts[s].Add((p.C - p.Hw - .5f, p.C + p.Hw + .5f));
        }
        float Pad(bool join, bool cap, bool barrier) => join ? 0f : cap ? .5f : barrier ? 1.5f : 0f;
        float lo = r.A + Pad(r.JoinA, r.CapA, r.BarrierA), hi = r.B - Pad(r.JoinB, r.CapB, r.BarrierB);
        if (r.Daxue) hi = DaxueTop(r) - 6.15f;

        void Line(float v0, float v1, Material m, IEnumerable<(float, float)> gaps)
        {
            foreach (var (a, b) in Subtract(lo, hi, gaps))
                if (b - a > 3f) RRect(mb, r, m, a, b, v0, v1, PaintY0, PaintY1, null);   // no stubs left between two cuts
        }
        if (r.Centre && !r.YellowDash.HasValue)
            foreach (int s in new[] { -1, 1 }) Line(s * .08f, s * .23f, yellow, cuts);
        if (r.YellowDash.HasValue)
            for (float a = r.YellowDash.Value; a + DashLen <= hi + .01f; a += DashStep)
                if (a >= lo - .01f) RRect(mb, r, yellow, a, a + DashLen, -.06f, .06f, PaintY0, PaintY1 + .01f, null);
        if (r.Edge)
            foreach (int s in new[] { -1, 1 }) Line(s * (r.Hw - .375f), s * (r.Hw - .225f), white, cuts.Concat(edgeCuts[s]));
        foreach (float o in r.Lanes)
            foreach (var (a, b) in Subtract(lo, hi, cuts))
            {
                // a dash may hang over an end that carries on an existing street (its dashes were cut short there)
                float slackLo = r.JoinA && Mathf.Abs(a - lo) < .01f ? DashLen : 0f, slackHi = r.JoinB && Mathf.Abs(b - hi) < .01f ? DashLen : 0f;
                var starts = new List<float>();
                if (r.Phase.HasValue)
                {
                    float first = r.Phase.Value + Mathf.Ceil((a - slackLo - r.Phase.Value - .01f) / DashStep) * DashStep;
                    for (float d = first; d + DashLen <= b + slackHi + .01f; d += DashStep) starts.Add(d);
                }
                else
                    for (float d = a; d + DashLen <= b + .01f; d += DashStep) starts.Add(d);
                foreach (float d in starts)
                    foreach (int s in new[] { -1, 1 }) RRect(mb, r, white, d, d + DashLen, s * o - .075f, s * o + .075f, PaintY0, PaintY1, null);
            }

        // crosswalks: 4 m long in front of the crossing street's sidewalk, bars 0.45 m every 0.85 m; stop line 1 m behind
        void CrosswalkAt(float near, int arm)   // near: along-distance of the crosswalk's junction side; arm: which way the arm runs
        {
            int bars = Mathf.FloorToInt(2f * (r.Hw - .6f) / .85f) + 1;
            float first = -(bars - 1) * .85f / 2f;
            for (int i = 0; i < bars; i++)
                RRect(mb, r, white, near, near + arm * 4f, first + i * .85f - .225f, first + i * .85f + .225f, PaintY0, PaintY1, null);
            int half = r.NS ? -arm : arm;   // keep right: traffic coming in on this arm uses this half
            RRect(mb, r, white, near + arm * 5f, near + arm * 5.4f, half * .15f, half * (r.Hw - .22f), PaintY0, PaintY1, null);
        }
        void StopLine(float far, int arm)   // far: along-distance of the stop line's edge away from the junction
        {
            int half = r.NS ? -arm : arm;
            RRect(mb, r, white, far - arm * .4f, far, half * .15f, half * (r.Hw - .22f), PaintY0, PaintY1, null);
        }
        foreach (var p in all.Where(p => p.IsMain && Crosses(r, p)))
            foreach (int arm in new[] { -1, 1 })
            {
                float stop = StopDist(r, p), len = ArmLen(r, p, arm);
                if (Crosswalk(r, p)) { if (len > p.Hw + 6.5f) CrosswalkAt(p.C + arm * (p.Hw + .75f), arm); }
                else if (len > stop + 1.4f) StopLine(p.C + arm * (stop + .4f), arm);
                // arrows: 2 m behind the stop line, for the ways the traffic coming in on this arm can go
                if (len < stop + 7.5f + 1f) continue;
                var d = r.NS ? new Vector2(0f, -arm) : new Vector2(-arm, 0f);
                var left = new Vector2(-d.y, d.x);
                int ls = (int)Mathf.Sign(p.NS ? left.y : left.x);
                LaneArrows(mb, r, p.C + arm * (stop + 6.5f), arm, HasArm(r, p, -arm), HasArm(p, r, ls), HasArm(p, r, -ls));
            }
        if (r.Daxue)
        {
            float top = DaxueTop(r);
            CrosswalkAt(top, -1);
            LaneArrows(mb, r, top - 11.5f, -1, false, true, true);   // a T junction: left or right onto Daxue Rd
        }
        if (!r.NS) CornerGuides(mb, r, all);
        Emit(g, "標線", mb, false);
    }

    // how far a street keeps out from the junction: the stop line's junction-side edge
    // (crosswalk: 1 m behind it; otherwise just past the crossing street's sidewalk)
    static float StopDist(Road r, Road p) => Crosswalk(r, p) ? p.Hw + 5.75f : p.Outer + .5f;
    // how far r runs on past p's centre line on side a, and whether that is a real arm (more than a stub)
    static float ArmLen(Road r, Road p, int a) => a > 0 ? r.B - p.C : p.C - r.A;
    static bool HasArm(Road r, Road p, int a) => ArmLen(r, p, a) > p.Hw + 4f;

    // Direction arrows for the traffic coming in on arm `arm` of r, base at along-distance `u`. Two lanes each way:
    // the inner lane turns left (and goes straight), the outer one turns right; one lane: one arrow with every way.
    static void LaneArrows(MB mb, Road r, float u, int arm, bool S, bool L, bool R)
    {
        if (!S && !L && !R) return;
        int half = r.NS ? -arm : arm;
        var d = r.NS ? new Vector2(0f, -arm) : new Vector2(-arm, 0f);
        Vector2 At(float v) { var p = RPoint(r, u, half * v); return new Vector2(p.x, p.z); }
        float edge = r.Hw - .375f;
        if (r.Lanes.Length > 0)
        {
            float o = r.Lanes[0];
            // inner: left (+ straight); without a left, straight; else right. Outer: the mirror image.
            if (L) ArrowShape(mb, At((.23f + o) / 2f), d, S, true, false);
            else ArrowShape(mb, At((.23f + o) / 2f), d, S, false, !S && R);
            if (R) ArrowShape(mb, At((o + edge) / 2f), d, S, false, true);
            else ArrowShape(mb, At((o + edge) / 2f), d, S, !S && L, false);
        }
        else ArrowShape(mb, At((.23f + edge) / 2f), d, S, L, R);
    }

    // the road arrow of the original junction: shaft 3 m × 0.22 m, head 1.1 m long and 0.9 m wide; a turn adds a 45°
    // branch (or, without straight ahead, the shaft bends 90° to that side)
    static void ArrowShape(MB mb, Vector2 p, Vector2 d, bool S, bool L, bool R)
    {
        var right = new Vector2(d.y, -d.x);
        Vector2 P(float side, float fwd) => p + right * side + d * fwd;
        void Bar(Vector2 a, Vector2 b) => mb.Prism(white, OBox((a + b) / 2f, (b - a).normalized, (b - a).magnitude / 2f, .11f), PaintY0, PaintY1);
        void Head(Vector2 a, Vector2 dir, float scale)
        {
            var n = new Vector2(dir.y, -dir.x);
            mb.Prism(white, new List<Vector2> { a - n * .45f * scale, a + n * .45f * scale, a + dir * 1.1f * scale }, PaintY0, PaintY1);
        }
        if (S)
        {
            Bar(P(0f, 0f), P(0f, 3f));
            Head(P(0f, 3f), d, 1f);
            foreach (var (on, side) in new[] { (L, -1f), (R, 1f) })
            {
                if (!on) continue;
                var dir = (d + right * side).normalized;
                Bar(P(0f, 1.3f), P(side * .78f, 2.08f));
                Head(P(side * .78f, 2.08f), dir, .8f);
            }
        }
        else
        {
            Bar(P(0f, 0f), P(0f, 2.11f));
            foreach (var (on, side) in new[] { (L, -1f), (R, 1f) })
            {
                if (!on) continue;
                Bar(P(0f, 2f), P(side * .9f, 2f));
                Head(P(side * .9f, 2f), right * side, .9f);
            }
        }
    }

    // Where two streets meet in a corner (each has only the one arm), a dashed guide line carries the centre line round
    // the bend, like the ones at the Daxue junction: 0.5 m dashes, 0.5 m gaps, 0.15 m wide.
    static void CornerGuides(MB mb, Road r, List<Road> all)
    {
        foreach (var p in all.Where(p => p.IsMain && p.NS && Crosses(r, p)))
        {
            var ra = new[] { -1, 1 }.Where(a => HasArm(r, p, a)).ToList();
            var pa = new[] { -1, 1 }.Where(a => HasArm(p, r, a)).ToList();
            if (ra.Count != 1 || pa.Count != 1) continue;
            int ar = ra[0], ap = pa[0];
            var pts = new List<Vector2> { new Vector2(p.C + ar * (StopDist(r, p) + .4f), r.C) };
            var c = new Vector2(p.C + ar * p.Hw, r.C + ap * r.Hw);
            for (int i = 0; i <= 24; i++)
            {
                float t = Mathf.PI / 2f * i / 24f;
                pts.Add(c + new Vector2(-ar * p.Hw * Mathf.Sin(t), -ap * r.Hw * Mathf.Cos(t)));
            }
            pts.Add(new Vector2(p.C, r.C + ap * (StopDist(p, r) + .4f)));
            DashedPath(mb, pts, .5f, .5f, .075f, white);
        }
    }

    static void DashedPath(MB mb, List<Vector2> pts, float dash, float gap, float halfW, Material m)
    {
        var cum = new List<float> { 0f };
        for (int i = 1; i < pts.Count; i++) cum.Add(cum[i - 1] + Vector2.Distance(pts[i - 1], pts[i]));
        Vector2 At(float s)
        {
            int i = 1;
            while (i < pts.Count - 1 && cum[i] < s) i++;
            float seg = cum[i] - cum[i - 1];
            return seg < 1e-5f ? pts[i] : Vector2.Lerp(pts[i - 1], pts[i], (s - cum[i - 1]) / seg);
        }
        float total = cum[cum.Count - 1];
        for (float s = gap; s + dash <= total - gap + .01f; s += dash + gap)
        {
            Vector2 a = At(s), b = At(s + dash);
            if ((b - a).sqrMagnitude < 1e-6f) continue;
            mb.Prism(m, OBox((a + b) / 2f, (b - a).normalized, (b - a).magnitude / 2f, halfW), PaintY0, PaintY1);
        }
    }

    // street lights every 40 m, staggered between the two sidewalks, clear of junctions
    static int PlaceLights(Transform g, Road r, List<Road> all)
    {
        if (!r.Lights) return 0;
        var busy = all.Where(p => Crosses(r, p)).Select(p => (p.C - p.Outer - 3f, p.C + p.Outer + 3f)).ToList();
        float hi = r.Daxue ? DaxueTop(r) - 8f : r.B - 3f;
        var t = Group("路燈", g);
        int n = 0;
        foreach (int s in new[] { -1, 1 })
            for (float u = r.A + (s < 0 ? 20f : 40f); u < hi; u += 40f)
            {
                if (u < r.A + 3f || busy.Any(b => u > b.Item1 && u < b.Item2)) continue;
                float rot = r.NS ? (s < 0 ? 90f : -90f) : (s < 0 ? 0f : 180f);
                var pos = RPoint(r, u, s * (r.Hw + r.KerbW + .6f));
                Place(streetLightPf, t, new Vector3(pos.x, r.Apron ? RoadY : WalkH, pos.z), rot, 1f);   // apron: same spot, on the road
                n++;
            }
        return n;
    }

    // Small fills where the new streets meet what is already there.
    static void BuildSpecialPieces(Transform parent)
    {
        var g = Group("接合處", parent);
        var mb = new MB();
        // the lane west of the car park runs on north as the plaza block's dirt road (x -110 .. -104.7, raised 0.15 from
        // z 93.3): a ramp up to it
        {
            float x0 = -109.3f, x1 = -104.7f, z0 = 90.3f, z1 = 93.3f;
            Vector3 a0 = new(x0, RoadY, z0), a1 = new(x1, RoadY, z0), b0 = new(x0, WalkH, z1), b1 = new(x1, WalkH, z1);
            mb.Poly(asphalt, new[] { a0, b0, b1, a1 }, new Vector3(0f, z1 - z0, -(WalkH - RoadY)).normalized);
            mb.Poly(asphalt, new[] { a0, new Vector3(x0, 0f, z0), new Vector3(x0, 0f, z1), b0 }, Vector3.left);
            mb.Poly(asphalt, new[] { a1, b1, new Vector3(x1, 0f, z1), new Vector3(x1, 0f, z0) }, Vector3.right);
        }
        Emit(g, "坡道_接廣場泥土路", mb, true);
    }

    // ───────────────────────── Daxue Rd, carried on to Yunong Rd and Funong Rd ─────────────────────────

    static void BuildDaxueExt(Transform root, List<Road> roads, ref int trees)
    {
        var g = Group("DaxueRoad_Ext", root);
        g.localPosition = new Vector3(0f, 0f, DaxueSouth);
        g.localRotation = Quaternion.Euler(0f, 20f, 0f);
        var mb = new MB();
        var paint = new MB();
        float W = DaxueW, k = DaxueKerb, w = DaxueWalk, mid = W / 2f;
        var mouths = roads.Where(r => r.Daxue).ToList();
        var islandGrass = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Grass.mat") ?? throw new Exception("找不到材質 Grass");
        var noseYellow = RefugeIsland.Yellow(); var noseBlack = RefugeIsland.Black();
        var islands = new[] { (4.25f, 6.75f), (W - 6.75f, W - 4.25f) };
        var roadGaps = mouths.Select(r => (r.C - r.AsphaltHw, r.C + r.AsphaltHw, r.Local)).ToList();
        var walkGaps = mouths.Select(r =>
        {
            float halfWidth = r.Apron ? r.AsphaltHw : r.Hw + r.KerbW;
            return (r.C - halfWidth, r.C + halfWidth, r.Local);
        }).ToList();
        // rounded mouths (DaxueCorner): Daxue's kerb and sidewalk stop square where the arcs start (x', so "local")
        (float, float, bool) Rounded(Road r, (float, float, bool) square)
        {
            var w = DaxueCorner(r, -1); var e = DaxueCorner(r, 1);
            return w != null && e != null ? (w.T1.x, e.T1.x, true) : square;
        }
        var kerbGaps = mouths.Select((r, i) => Rounded(r, roadGaps[i])).ToList();
        walkGaps = mouths.Select((r, i) => Rounded(r, walkGaps[i])).ToList();
        // x' at z' of a side street's line at `c` across it (world x, or x' already for a street in Daxue's frame)
        float MX(Road r, float c, float zp) => r.Local ? c : (c - zp * Sin) / Cos;
        // Crosswalks across Daxue on each side of a mouth, as at the built junction: 4 m wide, bars 0.45 m every 0.85 m
        // from z' 0.6, the stop line 1 m behind across the half coming in. Their near edges clear the side street's
        // sidewalk corner at every z'. A side that runs out of road before the map edge gets none (only a stub is left).
        float Near(Road r, int side) => side > 0 ? MX(r, r.C + r.Outer, 0f) + .75f : MX(r, r.C - r.Outer, W) - .75f;
        bool Fits(Road r, int side) => side > 0 ? Near(r, 1) + 5.4f < DaxueEndE - 1.5f : Near(r, -1) - 5.4f > -DaxueEndW + 1.5f;
        // where Daxue's lines stop at a mouth: the stop line, or just past the junction where there is none
        IEnumerable<(float, float)> LineCuts(float zp) => mouths.Select(r =>
            (Fits(r, -1) ? Near(r, -1) - 5.4f : MX(r, r.C - r.Outer - 1f, zp),
             Fits(r, 1) ? Near(r, 1) + 5.4f : MX(r, r.C + r.Outer + 1f, zp)));
        // where the islands stop: just past the crosswalk (the refuge nose is on its junction side), or clear of the
        // junction where there is none
        IEnumerable<(float, float)> IslandCuts(float zp) => mouths.Select(r =>
            (Fits(r, -1) ? Near(r, -1) - 4.2f : MX(r, r.C - r.Outer - 1f, zp) - 1.1f,
             Fits(r, 1) ? Near(r, 1) + 4.2f : MX(r, r.C + r.Outer + 1f, zp) + 1.1f));
        foreach (var r in mouths)
            foreach (int side in new[] { -1, 1 })
            {
                if (!Fits(r, side)) continue;
                float n0 = Near(r, side);
                for (float z = .6f; z + .45f <= W - 1.4f + .01f; z += .85f)
                    paint.Prism(white, RectPoly(Mathf.Min(n0, n0 + side * 4f), Mathf.Max(n0, n0 + side * 4f), z, z + .45f), PaintY0, PaintY1);
                float s0 = n0 + side * 5f, s1 = n0 + side * 5.4f;
                // keep right: westbound traffic (coming from the east side) uses the north half; split round its island
                var (iz0, iz1) = side > 0 ? islands[1] : islands[0];
                foreach (var (a, b) in side > 0 ? new[] { (mid + .25f, iz0 - .3f), (iz1 + .3f, W - .5f) } : new[] { (.5f, iz0 - .3f), (iz1 + .3f, mid - .25f) })
                    paint.Prism(white, RectPoly(Mathf.Min(s0, s1), Mathf.Max(s0, s1), a, b), PaintY0, PaintY1);
                // refuge noses on the junction side of the crosswalk (the crosswalk crosses the islands at road level)
                foreach (var (z0, z1) in islands)
                {
                    float tip = n0 - side * 2.5f, flat = n0 - side * .2f;
                    var nose = RefugeIsland.Nose(tip, flat, z0, z1);
                    foreach (var (poly, yellowBand) in RefugeIsland.Stripes(nose, tip, flat))
                        mb.Prism(yellowBand ? noseYellow : noseBlack, poly, 0f, RefugeIsland.NoseH);
                    foreach (var q in RefugeIsland.Outline(nose)) paint.Prism(white, q, PaintY0, PaintY1);
                }
                // arrows 2 m behind the stop line, one per lane of the 1+2+1 road: from the east the middle lane goes
                // straight or left into the side street, the side lane straight; from the west the middle lane straight,
                // the side lane straight or right
                float u = n0 + side * 11.5f;
                var d = new Vector2(-side, 0f);
                if (side > 0)
                {
                    ArrowShape(paint, new Vector2(u, 13.1f), d, true, true, false);
                    ArrowShape(paint, new Vector2(u, 19.6f), d, true, false, false);
                }
                else
                {
                    ArrowShape(paint, new Vector2(u, 8.9f), d, true, false, false);
                    ArrowShape(paint, new Vector2(u, 2.4f), d, true, false, true);
                }
            }

        // guide lines through each T junction (as on the aerial at Yunong Rd): white 0.5 m dashes from Daxue's centre
        // line on the west side round into the side street's centre line, and from there round to the east side's
        // centre line. They start and end at the crosswalks (or just clear of the junction where there is none).
        foreach (var r in mouths)
        {
            Vector2 Local(float x, float z) => new Vector2(x * Cos - (z - DaxueSouth) * Sin, x * Sin + (z - DaxueSouth) * Cos);
            var south = r.Local ? new Vector2(0f, -1f) : new Vector2(Sin, -Cos);   // down the side street, in Daxue's frame
            var st = r.Local ? new Vector2(r.C, DaxueTop(r) + .5f) : Local(r.C, DaxueTop(r) + .5f);
            float xw = Fits(r, -1) ? Near(r, -1) + .5f : MX(r, r.C - r.Outer - 1f, mid);
            float xe = Fits(r, 1) ? Near(r, 1) - .5f : MX(r, r.C + r.Outer + 1f, mid);
            foreach (var (p0, t0, p3, t3) in new[] { (new Vector2(xw, mid), Vector2.right, st, south), (st, -south, new Vector2(xe, mid), Vector2.right) })
            {
                float d = Vector2.Distance(p0, p3) * .5f;
                Vector2 p1 = p0 + t0 * d, p2 = p3 - t3 * d;
                var pts = new List<Vector2>();
                for (int i = 0; i <= 40; i++)
                {
                    float t = i / 40f, u = 1f - t;
                    pts.Add(u * u * u * p0 + 3f * u * u * t * p1 + 3f * u * t * t * p2 + t * t * t * p3);
                }
                DashedPath(paint, pts, .5f, .5f, .075f, white);
            }
        }

        foreach (int s in new[] { -1, 1 })
        {
            float a = s < 0 ? -DaxueEndW : DaxueOld, b = s < 0 ? -DaxueOld : DaxueEndE;
            mb.Prism(asphalt, RectPoly(a, b, .45f, W - .45f), 0f, RoadY);
            Gapped(mb, gutter, a, b, 0f, .5f, 0f, RoadY, kerbGaps);
            Gapped(mb, curb, a, b, -k, 0f, 0f, KerbH, kerbGaps);
            Gapped(mb, sidewalk, a, b, -k - w, -k, 0f, WalkH, walkGaps);
            mb.Prism(gutter, RectPoly(a, b, W - .5f, W), 0f, RoadY);
            mb.Prism(curb, RectPoly(a, b, W, W + k), 0f, KerbH);
            // (the north sidewalk, its lamps and the trees along it are CampusFrontageBuilder's since 2026/12/10)

            // as on the built part (1+2+1): double yellow centre line; the two islands (kerb 0.2 m, grass on top) with a
            // white edge line 0.3 m off each on the middle road, stopping 1.1 m behind the stop lines at the junctions
            float end = (s < 0 ? DaxueEndW : DaxueEndE) - 1.5f;
            foreach (float o in new[] { -.25f, .1f })
                foreach (var (lo, hi) in Subtract(DaxueOld, end, LineCuts(mid).Select(j => s > 0 ? j : (-j.Item2, -j.Item1))))
                    paint.Prism(yellow, RectPoly(s * lo, s * hi, mid + o, mid + o + .15f), PaintY0, PaintY1);
            var islandTrees = Group("IslandTrees_" + (s < 0 ? "W" : "E"), g);
            foreach (var (z0, z1) in islands)
            {
                var cut = IslandCuts((z0 + z1) / 2f).Select(j => s > 0 ? j : (-j.Item2, -j.Item1));
                foreach (var (lo, hi) in Subtract(DaxueOld, end - 1.5f, cut))
                {
                    if (hi - lo < 8f) continue;   // no stubs in the short bits between a junction and the map edge
                    float x0 = s * lo, x1 = s * hi;
                    mb.Prism(curb, RectPoly(Mathf.Min(x0, x1), Mathf.Max(x0, x1), z0, z1), 0f, .2f);
                    // grass inset 0.2 m, except where it meets the built part's island at |x'| 120
                    float g0 = lo <= DaxueOld + .01f ? lo : lo + .2f, g1 = hi - .2f;
                    mb.Prism(islandGrass, RectPoly(Mathf.Min(s * g0, s * g1), Mathf.Max(s * g0, s * g1), z0 + .2f, z1 - .2f), .2f, .21f);
                    float e = z0 < mid ? z1 + .3f : z0 - .45f;
                    paint.Prism(white, RectPoly(Mathf.Min(x0, x1), Mathf.Max(x0, x1), e, e + .15f), PaintY0, PaintY1);
                    // trees every 10 m, halfway between the sidewalk trees, as on the built part
                    for (float x = 130f; x <= hi - 3f; x += 10f)
                        if (x >= lo + 3f)
                        {
                            Place(treePf, islandTrees, new Vector3(s * x, .21f, (z0 + z1) / 2f), (x * 53f + z0 * 17f) % 360f, 1f);
                            trees++;
                        }
                }
            }

            // trees every 10 m with a planter lamp between, as on the built part, clear of the junctions
            var t = Group("Trees_" + (s < 0 ? "W" : "E"), g);
            foreach (float z in new[] { -k - 1.35f, W + k + 1.35f })
            {
                // clear of the junction and of where the crosswalks land on both sidewalks
                var busy = mouths.Select(r => (Mathf.Min(MX(r, r.C - r.Outer - 3f, z), Near(r, -1) - 5f),
                                               Mathf.Max(MX(r, r.C + r.Outer + 3f, z), Near(r, 1) + 5f)))
                                 .Select(j => s > 0 ? j : (-j.Item2, -j.Item1)).ToList();
                bool Free(float x) => !busy.Any(c => x > c.Item1 - 1f && x < c.Item2 + 1f);
                for (float x = 125f; x < end - 2f; x += 10f)
                {
                    if (z > W)   // the campus side: CampusFrontageBuilder's (the random numbers are still drawn)
                    {
                        if (Free(x)) { R(0f, 360f); R(.95f, 1.1f); }
                        continue;
                    }
                    if (Free(x) && s < 0 && x < ParkSideEndXp)
                    {
                        // along the park (樹林_西北, the plaza park carried on west): no street trees, they are in the
                        // park (小組 2026/12/11, ParkSideTreeSpots); the numbers are still drawn, the lamps stay
                        R(0f, 360f); R(.95f, 1.1f);
                    }
                    else if (Free(x))
                    {
                        Place(treePf, t, new Vector3(s * x, WalkH, z), R(0f, 360f), R(.95f, 1.1f));
                        mb.Prism(fieldSoil, RectPoly(s * x - .6f, s * x + .6f, z - .6f, z + .6f), WalkH, WalkH + .01f);
                        trees++;
                    }
                    if (Free(x - 5f)) Place(planterLampPf, t, new Vector3(s * (x - 5f), WalkH, z), 0f, 1f);
                }
            }
            // road closed at the map edge
            float xe = s * ((s < 0 ? DaxueEndW : DaxueEndE) - .6f);
            Barricade(paint, new Vector3(xe, 0f, -k - w), new Vector3(xe, 0f, W + k + w));
            var wall = new GameObject("邊界牆").AddComponent<BoxCollider>();
            wall.transform.SetParent(g, false);
            wall.center = new Vector3(s * ((s < 0 ? DaxueEndW : DaxueEndE) + .5f), 3f, mid);
            wall.size = new Vector3(1f, 6f, W + 2f * (k + w) + 2f);
        }
        // the rounded corners of each mouth, and the crosswalks carried on over the new road up to the arcs
        foreach (var r in mouths)
            foreach (int side in new[] { -1, 1 })
            {
                var c = DaxueCorner(r, side);
                if (c == null) continue;
                CornerPieces(mb, c, r.Apron ? k : Mathf.Min(k, r.KerbW), k + w, Reach(r), sidewalk, .5f);   // Daxue's gutter goes round too
                if (Fits(r, side))   // across Daxue: more bars below z' 0.6
                    CornerStripes(paint, c, z => new Vector2(Near(r, side), z), new Vector2(side, 0f), .6f + .225f - .85f, -.85f, c.R + 3f, .65f);
                if (!r.Apron && r.Crosswalks)   // across the street, at its top: more bars past its kerb
                {
                    int bars = Mathf.FloorToInt(2f * (r.Hw - .6f) / .85f) + 1;
                    float top = DaxueTop(r);
                    CornerStripes(paint, c, v => ToDaxue(new Vector2(r.C + side * v, top)), new Vector2(Sin, -Cos),
                                  (bars - 1) * .85f / 2f + .85f, .85f, c.R + 2f, .65f);
                }
            }
        Emit(g, "路面", mb, true);
        Emit(g, "標線與路障", paint, false);
    }

    static Vector2 ToDaxue(Vector2 w) => new Vector2(w.x * Cos - (w.y - DaxueSouth) * Sin, w.x * Sin + (w.y - DaxueSouth) * Cos);

    // a strip of Daxue (its own frame) with gaps where world x (or x', for a street in Daxue's frame) falls in the ranges
    static void Gapped(MB mb, Material m, float a, float b, float z0, float z1, float y0, float y1, List<(float, float, bool)> gaps)
    {
        float lo = float.NegativeInfinity;
        bool loLocal = false;
        foreach (var (g0, g1, local) in gaps.OrderBy(t => t.Item3 ? t.Item1 * Cos : t.Item1)
                                             .Append((float.PositiveInfinity, float.PositiveInfinity, false)))
        {
            var p = RectPoly(a, b, z0, z1);
            if (!float.IsInfinity(lo)) p = loLocal ? Clip(p, 1f, 0f, lo) : Clip(p, Cos, Sin, lo);   // world x = x' cos + z' sin >= lo
            if (!float.IsInfinity(g0)) p = local ? Clip(p, -1f, 0f, -g0) : Clip(p, -Cos, -Sin, -g0); // world x <= g0
            mb.Prism(m, p, y0, y1);
            lo = g1;
            loLocal = local;
        }
    }

    // Where a street bends between a N–S leg and a leg in Daxue's frame (Shengxue Rd and Shengxue 1st St): the same
    // bands (asphalt, kerbs, sidewalks, double yellow, edge lines) round a mitred corner, from the end of one leg (e) by
    // the corner (v) to the start of the other (f), all in world x–z.
    static void BuildBends(Transform parent, List<Road> roads)
    {
        var g = Group("轉彎", parent);
        void Bend(string name, Road r, Vector2 e, Vector2 v, Vector2 f)
        {
            var mb = new MB();
            Vector2 d1 = (v - e).normalized, d2 = (f - v).normalized;
            Vector2 n1 = new Vector2(-d1.y, d1.x), n2 = new Vector2(-d2.y, d2.x), m = (n1 + n2).normalized;
            Vector2 Vm(float o) => v + m * (o / Vector2.Dot(m, n1));
            void Band(Material mat, float o0, float o1, float y0, float y1)
            {
                mb.Prism(mat, new List<Vector2> { e + n1 * o0, Vm(o0), Vm(o1), e + n1 * o1 }, y0, y1);
                mb.Prism(mat, new List<Vector2> { Vm(o0), f + n2 * o0, f + n2 * o1, Vm(o1) }, y0, y1);
            }
            Band(asphalt, -r.Hw, r.Hw, 0f, RoadY);
            foreach (int s in new[] { -1, 1 })
            {
                Band(curb, s * r.Hw, s * (r.Hw + r.KerbW), 0f, KerbH);
                Band(WalkMat(r), s * (r.Hw + r.KerbW), s * r.Outer, 0f, WalkH);
            }
            var paint = new MB();
            void Paint(Material mat, float o0, float o1)
            {
                paint.Prism(mat, new List<Vector2> { e + n1 * o0, Vm(o0), Vm(o1), e + n1 * o1 }, PaintY0, PaintY1);
                paint.Prism(mat, new List<Vector2> { Vm(o0), f + n2 * o0, f + n2 * o1, Vm(o1) }, PaintY0, PaintY1);
            }
            foreach (int s in new[] { -1, 1 })
            {
                if (r.Centre) Paint(yellow, s * .08f, s * .23f);
                if (r.Edge) Paint(white, s * (r.Hw - .375f), s * (r.Hw - .225f));
            }
            var t = Group(name, g);
            Emit(t, "路面", mb, true);
            Emit(t, "標線", paint, false);
        }
        var lu = roads.First(r => r.Name == "升學路_南北段");
        var lu2 = roads.First(r => r.Name == "升學路_接大學路段");
        Bend("升學路", lu, new Vector2(lu.C, lu.B), SxLuBend, DW(lu2.C, lu2.A));
        var y1 = roads.First(r => r.Name == "升學一街_南北段");
        var y2 = roads.First(r => r.Name == "升學一街_沿大學路段");
        Bend("升學一街", y1, new Vector2(y1.C, y1.B), Sx1Bend, DW(y2.B, y2.C));
    }

    // ───────────────────────── ground: fields, parks, weedy lots, woods ─────────────────────────
    // From the aerial; building plots stay grass until the buildings are made.

    static int BuildGroundCover(Transform g)
    {
        int trees = 0;
        // north-west: woods along Daxue Rd (the plaza park carried on west), two crop plots, then four fallow plots
        trees += Woods(g, "樹林_西北", -161.5f, -111.5f, 124f, 230f, 45, true);
        trees += PlantParkSideTrees(g.Find("樹林_西北"));
        Field(g, "農地_西北_1", -161.5f, -111.5f, 94.8f, 114.5f, true, crop, 1f, .55f, .35f);
        Field(g, "農地_西北_2", -161.5f, -111.5f, 68f, 92.8f, true, crop, 1f, .55f, .3f);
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
        trees += Woods(g, "樹林_東北_2", 100f, 161f, 64.5f, 120f, 28, true);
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
        foreach (var (z0, z1) in new[] { (-268f, -249f), (-232f, -169.6f), (-150.6f, -16.9f), (-1.9f, 100f) })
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

    // 林清江紀念公園's Shennong Rd corner is laid out by ShennongShopsBuilder (BuildLinPark: the corner plaza, the round
    // plaza, the paths, tree benches, lamps, stone benches and the playground); the random trees keep off them.
    // Keep this list in step with LinPaths / LinTreeBenches there. (a, b, r): within r of the segment a–b.
    static readonly (Vector2 a, Vector2 b, float r)[] LinParkClear =
    {
        (new(-16.5f, -81.25f), new(-16.5f, -81.25f), 13.5f),   // red corner plaza
        (new(-28f, -93f), new(-28f, -93f), 7f),                // round plaza and the stone
        (new(-19.75f, -91f), new(-19.75f, -110.5f), 4f),       // paths (half width + room for lamps and benches)
        (new(-32.6f, -95f), new(-50f, -101f), 3.5f),
        (new(-50f, -101f), new(-70f, -103.5f), 3.5f),
        (new(-70f, -103.5f), new(-86f, -104f), 3.5f),
        (new(-50f, -101f), new(-50f, -129.8f), 3.5f),
        (new(-21.5f, -110.5f), new(-50f, -110.5f), 3.5f),
        (new(-24f, -98f), new(-24f, -98f), 3f),                 // tree benches (they hold their own trees)
        (new(-24f, -104.5f), new(-24f, -104.5f), 3f),
        (new(-41f, -106.5f), new(-41f, -106.5f), 3f),
        (new(-38.5f, -114.5f), new(-38.5f, -114.5f), 3f),
        (new(-31f, -118.5f), new(-31f, -118.5f), 7.5f),        // playground
    };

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

    static readonly List<Vector2> planted = new List<Vector2>();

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

    // ───────────────────────── helpers ─────────────────────────

    static float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);

    static void LoadAssets()
    {
        Material M(string path) => AssetDatabase.LoadAssetAtPath<Material>(path) ?? throw new Exception("找不到材質 " + path);
        GameObject P(string n) => AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Prefabs/{n}.prefab") ?? throw new Exception("找不到 Prefab " + n);
        asphalt = M("Assets/Materials/Asphalt.mat"); curb = M("Assets/Materials/Curb.mat"); sidewalk = M("Assets/Materials/Sidewalk.mat");
        gutter = M("Assets/Materials/Gutter.mat"); white = M("Assets/Materials/LineWhite.mat"); yellow = M("Assets/Materials/LineYellow.mat");
        slabs = M("Assets/CCU_Gate_Additions/EntranceRefit/Materials/Gray_Stone_Slabs.mat");
        grassGround = M("Assets/Materials/Grass.mat");
        if (!AssetDatabase.IsValidFolder(MatDir)) AssetDatabase.CreateFolder("Assets/Materials", "District");
        fieldSoil = Mat("District_FieldSoil", C(0x8A6A4A));
        fieldSoilDark = Mat("District_FieldSoilDark", C(0x6A4E36));
        crop = Mat("District_Crop", C(0x5E8C3A));
        cropDry = Mat("District_CropDry", C(0x9C9255));
        pineapple = Mat("District_Pineapple", C(0x3F6A3C));
        weeds = Mat("District_WeedLot", C(0x8E9257));
        bush = Mat("District_WeedBush", C(0x6C7A3C));
        lawn = Mat("District_ParkLawn", C(0x6F9148));
        barRed = Mat("District_BarrierRed", C(0xD22F2F));
        barWhite = Mat("District_BarrierWhite", C(0xF2F2F2));
        barPost = Mat("District_BarrierPost", C(0x5A5A5A));
        treePf = P("Tree"); streetLightPf = P("StreetLight"); planterLampPf = P("PlanterLamp");
        planted.Clear();
    }

    static Material Mat(string name, Color c)
    {
        string path = $"{MatDir}/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m)
        {
            m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(m, path);
        }
        m.SetColor("_BaseColor", c);
        m.SetFloat("_Smoothness", .1f);
        m.SetFloat("_Metallic", 0f);
        EditorUtility.SetDirty(m);
        return m;
    }

    static Color C(int hex) => new Color(((hex >> 16) & 255) / 255f, ((hex >> 8) & 255) / 255f, (hex & 255) / 255f);

    static Transform Group(string name, Transform parent)
    {
        var g = new GameObject(name).transform;
        g.SetParent(parent, false);
        return g;
    }

    static void Emit(Transform parent, string name, MB mb, bool collider, Action<Transform> after = null)
    {
        if (mb.Empty) return;
        var mesh = mb.ToMesh(parent.name + "_" + name, out var mats);
        meshes.Add(mesh);
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterials = mats;
        if (collider) go.AddComponent<MeshCollider>().sharedMesh = mesh;
        go.isStatic = true;
        after?.Invoke(go.transform);
    }

    static GameObject Place(GameObject prefab, Transform parent, Vector3 pos, float rotY, float scale)
    {
        var g = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        g.transform.localPosition = pos;
        g.transform.localRotation = Quaternion.Euler(0f, rotY, 0f);
        g.transform.localScale = Vector3.one * scale;
        return g;
    }

    static List<(float, float)> Subtract(float lo, float hi, IEnumerable<(float, float)> gaps)
    {
        var parts = new List<(float, float)>();
        if (hi - lo > .01f) parts.Add((lo, hi));
        foreach (var (g0, g1) in gaps)
        {
            var next = new List<(float, float)>();
            foreach (var (a, b) in parts)
            {
                if (g1 <= a || g0 >= b) { next.Add((a, b)); continue; }
                if (g0 > a + .01f) next.Add((a, g0));
                if (g1 < b - .01f) next.Add((g1, b));
            }
            parts = next;
        }
        return parts;
    }

    static List<Vector2> RectPoly(float x0, float x1, float z0, float z1) =>
        new List<Vector2> { new Vector2(x0, z0), new Vector2(x1, z0), new Vector2(x1, z1), new Vector2(x0, z1) };

    // a rectangle centred on c, half lengths hu along u and hv across it
    static List<Vector2> OBox(Vector2 c, Vector2 u, float hu, float hv)
    {
        var v = new Vector2(-u.y, u.x);
        return new List<Vector2> { c - u * hu - v * hv, c + u * hu - v * hv, c + u * hu + v * hv, c - u * hu + v * hv };
    }

    // keeps the part of a convex polygon where a·x + b·z >= c
    static List<Vector2> Clip(List<Vector2> poly, float a, float b, float c)
    {
        var res = new List<Vector2>();
        for (int i = 0; i < poly.Count; i++)
        {
            Vector2 p = poly[i], q = poly[(i + 1) % poly.Count];
            float dp = a * p.x + b * p.y - c, dq = a * q.x + b * q.y - c;
            if (dp >= 0f) res.Add(p);
            if ((dp >= 0f) != (dq >= 0f)) res.Add(Vector2.Lerp(p, q, dp / (dp - dq)));
        }
        return res;
    }

    // Collects faces by material into one mesh. UVs: tops use x, z (sidewalk tiles 1.2 m; the gate street's slabs in
    // metres, 34.5 m shifted like the gate area); sides use the run along the face and the height.
    sealed class MB
    {
        readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>();
        readonly List<Vector2> uv = new List<Vector2>();
        readonly List<(Material m, List<int> t)> subs = new List<(Material, List<int>)>();
        public bool Empty => v.Count == 0;

        List<int> Sub(Material m)
        {
            foreach (var s in subs) if (s.m == m) return s.t;
            var l = new List<int>();
            subs.Add((m, l));
            return l;
        }

        static Vector2 UV(Material m, Vector3 p, Vector3 nrm)
        {
            bool slab = m == slabs;
            if (Mathf.Abs(nrm.y) > .5f) return slab ? new Vector2(p.x, p.z + 34.5f) : new Vector2(p.x, p.z) / Tile;
            float run = Mathf.Abs(nrm.x) > Mathf.Abs(nrm.z) ? p.z : p.x;
            return slab ? new Vector2(run, p.y) : new Vector2(run, p.y) / Tile;
        }

        // a convex polygon facing nrm (any winding)
        public void Poly(Material m, IList<Vector3> pts, Vector3 nrm)
        {
            if (pts.Count < 3) return;
            var newell = Vector3.zero;
            for (int i = 0; i < pts.Count; i++) newell += Vector3.Cross(pts[i], pts[(i + 1) % pts.Count]);
            if (newell.sqrMagnitude < 1e-10f) return;
            bool front = Vector3.Dot(newell, nrm) > 0f;
            int i0 = v.Count;
            foreach (var p in pts) { v.Add(p); n.Add(nrm); uv.Add(UV(m, p, nrm)); }
            var t = Sub(m);
            for (int i = 1; i + 1 < pts.Count; i++)
                if (front) t.AddRange(new[] { i0, i0 + i, i0 + i + 1 }); else t.AddRange(new[] { i0, i0 + i + 1, i0 + i });
        }

        // a convex x–z polygon extruded from y0 to y1 (top and sides; the bottom is never seen)
        public void Prism(Material m, List<Vector2> poly, float y0, float y1)
        {
            var p = new List<Vector2>();
            foreach (var q in poly) if (p.Count == 0 || (q - p[p.Count - 1]).sqrMagnitude > 1e-8f) p.Add(q);
            if (p.Count > 1 && (p[0] - p[p.Count - 1]).sqrMagnitude < 1e-8f) p.RemoveAt(p.Count - 1);
            if (p.Count < 3) return;
            Poly(m, p.Select(q => new Vector3(q.x, y1, q.y)).ToList(), Vector3.up);
            if (y1 - y0 < 1e-4f) return;
            var c = p.Aggregate(Vector2.zero, (s, q) => s + q) / p.Count;
            for (int i = 0; i < p.Count; i++)
            {
                Vector2 a = p[i], b = p[(i + 1) % p.Count];
                var e = (b - a).normalized;
                var n2 = new Vector2(e.y, -e.x);
                if (Vector2.Dot(n2, (a + b) * .5f - c) < 0f) n2 = -n2;
                Poly(m, new[] { new Vector3(a.x, y0, a.y), new Vector3(b.x, y0, b.y), new Vector3(b.x, y1, b.y), new Vector3(a.x, y1, a.y) },
                     new Vector3(n2.x, 0f, n2.y));
            }
        }

        public Mesh ToMesh(string name, out Material[] mats)
        {
            var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(v);
            mesh.SetNormals(n);
            mesh.SetUVs(0, uv);
            mesh.subMeshCount = subs.Count;
            for (int i = 0; i < subs.Count; i++) mesh.SetTriangles(subs[i].t, i);
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            mats = subs.Select(s => s.m).ToArray();
            return mesh;
        }
    }

    static void SavePrefab(GameObject root)
    {
        // the prefab is overwritten in place (same GUID), so the scene's instance stays linked to it
        if (AssetDatabase.LoadAssetAtPath<Object>(MeshPath)) AssetDatabase.DeleteAsset(MeshPath);
        AssetDatabase.CreateAsset(meshes[0], MeshPath);
        for (int i = 1; i < meshes.Count; i++) AssetDatabase.AddObjectToAsset(meshes[i], MeshPath);
        AssetDatabase.SaveAssets();
        PrefabUtility.SaveAsPrefabAsset(root, PrefabPath, out bool ok);
        if (!ok) throw new Exception("Prefab 存檔失敗：" + PrefabPath);
    }
}
