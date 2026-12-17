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
public static partial class DistrictRoadsBuilder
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
            GateLinks(rg);
            BuildWenxueSignals(rg);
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
    internal const float FarmLaneEnd = 120.5f;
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
        new Road { Name = "文學路_路口段", C = WenxueZ, Hw = 4f, A = BoundW2, B = YunongX, BarrierA = true, JoinB = true, Crosswalks = true },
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
        new Road { Name = "校門路口橫向道路_西段延伸", C = GateZ, Hw = 7.6f, KerbW = .2f, WalkW = 4f, A = -102.5f, B = -97f, JoinB = true, JoinA = true,
                   Centre = false, Edge = false },
        new Road { Name = "校門路口橫向道路_東段延伸", C = GateZ, Hw = 7.6f, KerbW = .2f, WalkW = 4f, A = 65f, B = ParkEX, JoinA = true, JoinB = true,
                   Centre = false, Edge = false, YellowDash = 68.5f },

        // narrow lanes: asphalt only
        new Road { Name = "巷道_裕農路與神農路之間", NS = true, Kind = Kind.Lane, C = MidX, Hw = 3f, A = BZ, B = FarmLaneEnd },
        new Road { Name = "公園一街_南北段", NS = true, Kind = Kind.Lane, C = Gy1X, Hw = 3.5f, A = BZ, B = Lane186Z },
        new Road { Name = "神農路186巷_公園一街", Kind = Kind.Lane, C = Lane186Z, Hw = 3.5f, A = 16.5f, B = BoundE, JoinA = true },
        new Road { Name = "裕農一街", Kind = Kind.Lane, C = Yunong1Z, Hw = 3f, A = YunongX, B = -42f },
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

    // The corners where a street runs into Daxue Rd (70° on the east side of the mouth, 110° on the west), in Daxue's
    // frame (x', z'); null where the corner stays square.
    static readonly Dictionary<string, float> ObtuseR = new Dictionary<string, float> { { "富農路", 20f }, { "裕農路", 12f } };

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

    static readonly List<Vector2> planted = new List<Vector2>();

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
