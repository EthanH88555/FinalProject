using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// 神農路街廓：圓環 → 三興路，路口位置依 Google 地圖量測。
/// 選單：Tools → 神農路 → 建立圓環到三興路的街廓
///
/// 做的事：
/// 1. 在原本的道路（z -100 ~ 100）上，只在落在其中的路口處，把擋到的人行道、分隔島、標線、樹、燈截短或移除；
///    被切到的機車停車格整格移除，空出來的地方鋪成人行道、補上路緣石。
///    校門區往南移到原本道路的範圍內時，原本道路超過校門區起點（NorthClip）的部分會被截掉。
/// 2. 新的路口與往南延伸的主幹道全部放在 Assets/Prefabs/ShennongRoad.prefab，場景裡只放一個實例。
///
/// 路口位置（z，+z = 北）：圓環中心約 +152.8（十字路口往北 40.5 m 道路後才到圓環，見 LiftRoundabout）、
/// 校門區的十字路口 +81.5（組員的校門區整區往南移 34.5 m，見 GateShift）、
/// 神農一街/二街 0（原有）、B 公園路北（蝦皮/DHL）-71、T 公園旁的路中斑馬線 -120（沒有支線）、
/// C 公園路南（韓食館）-189.5、S 三興路（Hi-Life）-231.5；主幹道南端 -260。
/// 相鄰路口之間的道路長度依 Google 地圖實測，量的是「支線道路邊緣到下一條支線道路邊緣」（路口中心 ± Hw；
/// 大學路口的支線寬 14 m，半寬 7；路中斑馬線用斑馬線邊緣，寬 4 m）：
/// 大學路口–原點 70.5 m、原點–B 60 m、B–T 40 m、T–C 60.5 m、C–S 30 m。
/// 重新執行會重建 Prefab（Prefab 內的手動修改會被蓋掉），原本道路的切口不會重複切。
/// </summary>
public static class ShennongRoadBuilder
{
    const string ScenePath = "Assets/Scenes/FirstPerson_CCU_Gate.unity";
    const string PrefabPath = "Assets/Prefabs/ShennongRoad.prefab";
    const string MeshPath = "Assets/Road/Meshes/ShennongRoad_Meshes.asset";
    const string InstanceName = "ShennongRoad";
    const float Tile = 1.2f;        // sidewalk texture tile size, same as the original road
    const float CrossLen = 40f;     // side streets run this far beyond the main curb
    const float OldEnd = -100f;     // south end of the original road
    const float RoadEnd = -260f;    // south end of the extension (about 20 m past Sanxing Rd)
    const float OldNorth = 100f;    // north end of the original road
    // The gate area (teammate's CCU_Gate_Additions) is moved this far (negative = south) so that the road between
    // the university junction's side street (14 m wide) and the origin's side street is 70.5 m long (Google Maps).
    // When NorthClip < OldNorth, the original road north of NorthClip is cut away (see ClipOldRoadNorth).
    const float GateShift = -34.5f;
    const float GateRootZ = 32f + GateShift;          // the teammate's root sat at z = 32 before the move
    const float NorthClip = OldNorth + GateShift;     // north end of the main road = where the gate area's own road starts
    // In the gate area as built, the roundabout sits right behind the cross street. On the real road there are 40.5 m of
    // Shennong Rd between them (Google Maps), so the roundabout part of the gate area (everything north of the cross
    // street) is lifted north and the gap is filled with a normal stretch of main road (see LiftRoundabout).
    // Gate-area design coordinates (before any move): cross street 109..123, kerbs 108.2..108.4 / 123.6..123.8,
    // sidewalks 104.2..108.2 / 123.8..127.8, southbound stop line ends at 128.15, the plazas begin at 124.2.
    const float RoundaboutRoad = 40.5f;
    const float CrossNorth = 123f + GateShift;                         // north edge of the cross street
    const float ApproachEnd = CrossNorth + RoundaboutRoad;             // where the roundabout's plazas now begin
    const float RoundaboutLift = ApproachEnd - (124.2f + GateShift);   // how far the roundabout part moves north
    const float ApproachDashStart = 128.15f + GateShift;               // lane dashes start past the gate junction's stop line
    const string LiftMarker = "_ShennongRoad_RoundaboutLift";         // remembers how far it was already moved
    // the gate area's cross-street junction (CCUGateGardenJunction): these stay where they are
    static readonly HashSet<string> CrossStreetParts = new HashSet<string>
    {
        "Main_Road_Extension", "New_Left_Right_Cross_Street", "Cross_Street_Sidewalk", "Cross_Street_Kerb",
        "Crosswalk_Main", "Crosswalk_Side", "Main_Stop_Line", "Cross_Stop_Line", "Cross_Centre_Dash",
        "New_Junction_Operating_TrafficLights",
    };
    const float DashLen = 4f;       // lane line dash length (m)
    const float DashGap = 6f;       // gap between dashes (m)
    const float ExitMargin = 1f;    // leaving a junction, the first dash starts this far past the crosswalk

    sealed class Junction
    {
        public string Name;
        public float Z, Hw;          // centre and half width of the side street
        public bool West, East, Lights, InOldRoad;
        public bool Minor;           // narrow lane: no crosswalk or median opening on the main road
        public bool Crossing;        // mid-block crosswalk only (no side street); Hw = half the crosswalk width
        public bool Full => West && East && !Minor;
        // far edge of the crosswalk across the main road, measured from the centre
        public float CrossOuter => Crossing ? Hw : Hw + 4.5f;
    }

    static readonly Junction[] Junctions =
    {
        new Junction { Name = "B_ParkRdNorth_Shopee_DHL", Z = -71f, Hw = 7f, West = true, East = true, Lights = true, InOldRoad = true },
        new Junction { Name = "T_ParkCrosswalk", Z = -120f, Hw = 2f, Crossing = true },
        new Junction { Name = "C_ParkRdSouth_Korean", Z = -189.5f, Hw = 7f, West = true, East = true, Lights = true },
        new Junction { Name = "S_Sanxing_HiLife", Z = -231.5f, Hw = 5f, West = true, East = true },
    };

    enum F { Gutter, Curb, Inner, Walk, Edge, MedianCurb, MedianGrass, MedianYellow }

    // how far each kind of strip stays open on either side of a junction centre
    static float GapHalf(F f, Junction j) => j.Crossing
        ? f switch   // mid-block crosswalk: only the white edge line and the median open, ending in a median nose
        {
            F.Edge => j.Hw,
            F.MedianCurb => j.Hw + .5f,
            F.MedianGrass => j.Hw + .7f,
            F.MedianYellow => j.Hw + .5f,
            _ => 0f,
        }
        : f switch
        {
            F.Gutter => j.Hw,
            F.Curb => j.Hw,
            F.Walk => j.Hw + .25f,
            F.Inner => j.Hw + 5f,              // corner landing fills the rest
            F.Edge => j.Full ? j.Hw + 4.5f : j.Hw,
            F.MedianCurb => j.Hw + 5.5f,
            F.MedianGrass => j.Hw + 5.7f,
            F.MedianYellow => j.Hw + 7f,
            _ => 0f,
        };

    // side: -1 west, +1 east, 0 median
    static bool Applies(Junction j, int side) => side < 0 ? j.West : side > 0 ? j.East : j.Full;

    static IEnumerable<(float lo, float hi)> Gaps(F f, int side) =>
        Junctions.Where(j => j.Crossing ? GapHalf(f, j) > 0f : Applies(j, side)).Select(j => (j.Z - GapHalf(f, j), j.Z + GapHalf(f, j)));

    // the original junction at the origin (神農一街/二街) is not in Junctions but its lane lines follow the same rule
    static readonly Junction Origin = new Junction { Name = "Origin", Z = 0f, Hw = 4f, West = true, East = true };

    // Main-road lane dashes for one direction, over the whole road (RoadEnd .. NorthClip).
    // dir +1 = northbound lanes (x > 0, travelling +z), -1 = southbound lanes (x < 0, travelling -z).
    // Like the real road: each stretch is laid out from its stop line backwards in exact 4 m / 6 m steps,
    // so the last dash ends at the stop line; leaving a junction, the first dash starts 1 m past the crosswalk
    // (only that one gap can be 2–6 m, where the two ends of the rhythm meet).
    static List<(float lo, float hi)> MainLaneDashes(int dir)
    {
        // the stop line sits 2 m before the crosswalk and is 0.4 m deep
        var breaks = Junctions.Append(Origin).Where(j => j.Full || j.Crossing).Select(j => dir > 0
            ? (lo: j.Z - (j.CrossOuter + 2.4f), hi: j.Z + j.CrossOuter + ExitMargin)     // stop line to the south, crosswalk to the north
            : (lo: j.Z - (j.CrossOuter + ExitMargin), hi: j.Z + j.CrossOuter + 2.4f));
        var dashes = new List<(float lo, float hi)>();
        float step = DashLen + DashGap;
        // the main road runs on north of the gate junction up to the roundabout; skip the gate junction itself
        breaks = breaks.Append((lo: NorthClip, hi: ApproachDashStart));
        foreach (var (a, b) in Subtract(RoadEnd, ApproachEnd, breaks))
        {
            var seg = new List<(float lo, float hi)>();
            if (dir > 0)
            {
                for (float hi = b; hi - DashLen >= a - .01f; hi -= step) seg.Add((hi - DashLen, hi));
                float first = seg.Count > 0 ? seg.Min(s => s.lo) : b;
                if (first - a >= DashGap - .01f) seg.Add((a, a + DashLen));
            }
            else
            {
                for (float lo = a; lo + DashLen <= b + .01f; lo += step) seg.Add((lo, lo + DashLen));
                float last = seg.Count > 0 ? seg.Max(s => s.hi) : a;
                if (b - last >= DashGap - .01f) seg.Add((b - DashLen, b));
            }
            dashes.AddRange(seg);
        }
        return dashes;
    }

    static readonly Dictionary<string, F> Linear = new Dictionary<string, F>
    {
        { "Gutter", F.Gutter }, { "Curb_Road", F.Curb }, { "Walkway", F.Walk }, { "StorefrontBand", F.Walk },
        { "Sidewalk_Inner", F.Inner }, { "Main_Edge", F.Edge }, { "MedianCurb", F.MedianCurb },
        { "MedianGrass", F.MedianGrass }, { "Median_Yellow", F.MedianYellow },
    };

    static Material asphalt, curb, sidewalk, storefront, gutter, white, yellow, grass, tactile, soil;
    static GameObject treePf, planterLampPf, medianLightPf, streetLightPf;
    static readonly List<Mesh> meshes = new List<Mesh>();

    [MenuItem("Tools/神農路/建立圓環到三興路的街廓")]
    static void Menu()
    {
        try { Debug.Log(Build()); }
        catch (Exception e) { EditorUtility.DisplayDialog("神農路街廓", e.Message, "OK"); throw; }
    }

    public static string Build()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new Exception("請先離開 Play 模式再執行。");
        var scene = EditorSceneManager.GetActiveScene();
        if (scene.path != ScenePath) throw new Exception("請先打開 " + ScenePath + " 再執行。");
        LoadAssets();
        var log = new List<string>();

        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("建立神農路街廓");
        int group = Undo.GetCurrentGroup();

        var old = scene.GetRootGameObjects().FirstOrDefault(g => g.name == InstanceName);
        if (old) Undo.DestroyObjectImmediate(old);

        var gate = GameObject.Find("/CCU_Gate_Additions");
        if (gate && Mathf.Abs(gate.transform.position.z - GateRootZ) > .001f)
        {
            Undo.RecordObject(gate.transform, "move gate area");
            float from = gate.transform.position.z;
            gate.transform.position = new Vector3(gate.transform.position.x, gate.transform.position.y, GateRootZ);
            log.Add($"校門區（CCU_Gate_Additions）往北移 {GateRootZ - from:F1} m");
        }
        if (gate) LiftRoundabout(gate.transform, log);

        ClipOldRoadNorth(log);
        foreach (var j in Junctions.Where(j => j.InOldRoad)) CutOldRoad(j, log);
        ClearOldLaneLines(log);

        meshes.Clear();
        var root = new GameObject(InstanceName);
        try
        {
            BuildMainRoad(root.transform);
            foreach (var j in Junctions) BuildJunction(j, root.transform);
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground_South";
            ground.transform.SetParent(root.transform, false);
            ground.transform.localPosition = new Vector3(0f, 0f, -240f);   // original Ground ends at z = -200; this covers -200 .. -280
            ground.transform.localScale = new Vector3(40f, 1f, 8f);
            ground.GetComponent<Renderer>().sharedMaterial = grass;
            var groundN = GameObject.CreatePrimitive(PrimitiveType.Plane);
            groundN.name = "Ground_North";
            groundN.transform.SetParent(root.transform, false);
            groundN.transform.localPosition = new Vector3(0f, 0f, 225f);    // original Ground ends at z = 200; this covers 200 .. 250
            groundN.transform.localScale = new Vector3(40f, 1f, 5f);         // (the campus's own ground now reaches ~245)
            groundN.GetComponent<Renderer>().sharedMaterial = grass;
            SavePrefab(root);
        }
        finally { Object.DestroyImmediate(root); }

        var inst = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath), scene);
        Undo.RegisterCreatedObjectUndo(inst, "建立神農路街廓");
        Undo.CollapseUndoOperations(group);
        EditorSceneManager.MarkSceneDirty(scene);

        log.Add($"Prefab: {PrefabPath}（{meshes.Count} 個網格存在 {MeshPath}）");
        return "神農路街廓完成\n" + string.Join("\n", log);
    }

    static void LoadAssets()
    {
        Material M(string n) => AssetDatabase.LoadAssetAtPath<Material>($"Assets/Materials/{n}.mat") ?? throw new Exception("找不到材質 " + n);
        GameObject P(string n) => AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Prefabs/{n}.prefab") ?? throw new Exception("找不到 Prefab " + n);
        asphalt = M("Asphalt"); curb = M("Curb"); sidewalk = M("Sidewalk"); storefront = M("StorefrontTiles");
        gutter = M("Gutter"); white = M("LineWhite"); yellow = M("LineYellow"); grass = M("Grass");
        tactile = M("TactileYellow"); soil = M("Soil");
        treePf = P("Tree"); planterLampPf = P("PlanterLamp"); medianLightPf = P("MedianLight"); streetLightPf = P("StreetLight");
    }

    // ───────────────────────── 1. cut openings into the original road ─────────────────────────

    static void CutOldRoad(Junction j, List<string> log)
    {
        var items = new List<Transform>();
        foreach (var n in new[] { "Road", "Sidewalks", "StreetFurniture" })
        {
            var r = GameObject.Find("/" + n);
            if (r) Collect(r.transform, items);
        }
        int trimmed = 0, removed = 0, filled = 0;

        // Inner strip (parking bays, planters, inner sidewalk): a scooter bay that reaches into the opening is
        // removed as a whole unit (pad, curbs, lines, parked scooters); the freed strip is paved afterwards.
        float innerHalf = j.Hw + 5f;
        var inner = new Dictionary<int, (float lo, float hi)>();
        foreach (int s in new[] { -1, 1 })
        {
            if (!Applies(j, s)) continue;
            float lo = j.Z - innerHalf, hi = j.Z + innerHalf;
            foreach (var pad in items.Where(t => t && t.name == "ParkingPad"))
            {
                var pb = WorldBounds(pad);
                if (Mathf.Sign(pb.center.x) != s || pb.min.z >= j.Z + innerHalf - .01f || pb.max.z <= j.Z - innerHalf + .01f) continue;
                lo = Mathf.Min(lo, pb.min.z - .25f);
                hi = Mathf.Max(hi, pb.max.z + .25f);
            }
            inner[s] = (lo, hi);
        }

        foreach (var t in items)
        {
            if (!t || t.name.StartsWith("Asphalt")) continue;
            var b = WorldBounds(t);
            if (b.size == Vector3.zero) continue;
            float cx = PrefabUtility.IsAnyPrefabInstanceRoot(t.gameObject) ? t.position.x : b.center.x;
            int side = cx < -2.8f ? -1 : cx > 2.8f ? 1 : 0;

            if (Linear.TryGetValue(t.name, out var f))
            {
                if (!Applies(j, side)) continue;
                float h = GapHalf(f, j);
                if (Trim(t, b, j.Z - h, j.Z + h)) trimmed++;
                continue;
            }
            if (t.parent && t.parent.name == "LaneLines") continue;   // all lane lines are redrawn by the prefab
            if (!Applies(j, side)) continue;

            bool instance = PrefabUtility.IsAnyPrefabInstanceRoot(t.gameObject);
            float ax = Mathf.Abs(cx), lo, hi;
            if (ax < 2.8f) { lo = j.Z - (j.Hw + 6.5f); hi = j.Z + j.Hw + 6.5f; }   // median trees and lights near the opening
            else if (ax < 9.75f) continue;                                         // lanes: only the lane lines above
            else if (ax < 12.75f) (lo, hi) = inner[side];                          // inner strip: trees, lamps, planters, parking
            else if (ax < 16.6f) { lo = j.Z - (j.Hw + .25f); hi = j.Z + j.Hw + .25f; } // walkway
            else continue;
            if (!instance && b.size.z > 20f) { log.Add("略過長條物件 " + t.name); continue; }
            float zMin = instance ? t.position.z - .6f : b.min.z, zMax = instance ? t.position.z + .6f : b.max.z;
            if (zMin < hi - .01f && zMax > lo + .01f)
            {
                Undo.DestroyObjectImmediate(t.gameObject);
                removed++;
            }
        }
        // pave what the removed parking bays left behind, and close the curb line where the bays had none
        var sidewalks = GameObject.Find("/Sidewalks").transform;
        foreach (var kv in inner)
        {
            int s = kv.Key;
            var (lo, hi) = kv.Value;
            float zl = j.Z - innerHalf, zh = j.Z + innerHalf;
            if (lo < zl - .01f) { FillStrip(sidewalks, s, lo, zl); filled++; }
            if (hi > zh + .01f) { FillStrip(sidewalks, s, zh, hi); filled++; }
            var curbs = Object.FindObjectsByType<Transform>().Where(t => t.name == "Curb_Road" && Mathf.Sign(t.position.x) == s && Mathf.Abs(Mathf.Abs(t.position.x) - 10.375f) < .05f)
                .Select(t => WorldBounds(t)).Select(b => (lo: b.min.z, hi: b.max.z)).ToList();
            foreach (var (a, c) in Subtract(lo, j.Z - j.Hw, curbs).Concat(Subtract(j.Z + j.Hw, hi, curbs)))
                if (c - a > .05f)
                {
                    var g = Box("Curb_Road", sidewalks, s * 10.25f, s * 10.5f, 0f, .16f, a, c, curb);
                    Undo.RegisterCreatedObjectUndo(g, "curb");
                    filled++;
                }
        }
        log.Add($"{j.Name}（z={j.Z}）：截短 {trimmed} 個、移除 {removed} 個原有物件" + (filled > 0 ? $"、補上人行道／路緣石 {filled} 塊" : ""));
    }

    // inner-strip sidewalk (x 10.5 .. 12.75) where parking bays used to be; lives in the scene like the original strips
    static void FillStrip(Transform parent, int side, float z0, float z1)
    {
        Vector3 min = new Vector3(Mathf.Min(side * 10.5f, side * 12.75f), 0f, z0), max = new Vector3(Mathf.Max(side * 10.5f, side * 12.75f), .15f, z1);
        var c = (min + max) * .5f;
        var g = new GameObject("Sidewalk_Inner");
        g.transform.SetParent(parent, false);
        g.transform.position = c;
        g.AddComponent<MeshFilter>().sharedMesh = BoxMesh("Sidewalk_Inner", c, max - min);
        g.AddComponent<MeshRenderer>().sharedMaterial = sidewalk;
        g.AddComponent<BoxCollider>().size = max - min;
        Undo.RegisterCreatedObjectUndo(g, "sidewalk fill");
    }

    // The main road's lane lines are all drawn by the prefab (MainRoad_LaneLines), so the original
    // road's own lane-line objects are removed; running again finds nothing left to remove.
    static void ClearOldLaneLines(List<string> log)
    {
        var group = GameObject.Find("/Road/Markings/LaneLines");
        if (!group) return;
        int removed = 0;
        foreach (var t in group.transform.Cast<Transform>().ToList()) { Undo.DestroyObjectImmediate(t.gameObject); removed++; }
        if (removed > 0) log.Add($"原本道路的車道線物件 {removed} 個已移除（改由 Prefab 統一畫）");
    }

    // The gate area now starts inside the original road: cut the original road back to NorthClip.
    // Straight strips are shortened; trees, lamps and other small pieces past (or within 1 m of) the cut are removed.
    static void ClipOldRoadNorth(List<string> log)
    {
        if (NorthClip >= OldNorth - .01f) return;
        var items = new List<Transform>();
        foreach (var n in new[] { "Road", "Sidewalks", "StreetFurniture" })
        {
            var r = GameObject.Find("/" + n);
            if (r) Collect(r.transform, items);
        }
        int trimmed = 0, removed = 0;
        foreach (var t in items)
        {
            if (!t || t.parent && t.parent.name == "LaneLines") continue;   // all lane lines are removed anyway
            bool instance = PrefabUtility.IsAnyPrefabInstanceRoot(t.gameObject);
            if (instance)
            {
                if (t.position.z > NorthClip - 1f) { Undo.DestroyObjectImmediate(t.gameObject); removed++; }
                continue;
            }
            var b = WorldBounds(t);
            if (b.size == Vector3.zero || b.max.z <= NorthClip + .01f) continue;
            if (b.min.z >= NorthClip - 1f || b.size.z < 3f) { Undo.DestroyObjectImmediate(t.gameObject); removed++; }
            else if (Trim(t, b, NorthClip, b.max.z + 1f)) trimmed++;
        }
        log.Add($"原本道路在 z = {NorthClip} 以北的部分：截短 {trimmed} 個、移除 {removed} 個物件（校門區從這裡開始）");
    }

    static void Collect(Transform t, List<Transform> list)
    {
        foreach (Transform c in t)
        {
            if (PrefabUtility.IsAnyPrefabInstanceRoot(c.gameObject) || c.childCount == 0) list.Add(c);
            else Collect(c, list);
        }
    }

    static Bounds WorldBounds(Transform t)
    {
        var rs = t.GetComponentsInChildren<Renderer>(true);
        if (rs.Length == 0) return new Bounds();
        var b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        return b;
    }

    // Keeps the parts of a straight strip outside [lo, hi]; returns true if anything changed.
    static bool Trim(Transform t, Bounds b, float lo, float hi)
    {
        if (b.max.z <= lo + .01f || b.min.z >= hi - .01f) return false;
        var parts = new List<(float lo, float hi)>();
        if (b.min.z < lo - .01f) parts.Add((b.min.z, lo));
        if (b.max.z > hi + .01f) parts.Add((hi, b.max.z));
        if (parts.Count == 0) { Undo.DestroyObjectImmediate(t.gameObject); return true; }
        if (Quaternion.Angle(t.rotation, Quaternion.identity) > .01f) throw new Exception(t.name + " 有旋轉，無法自動截短");

        var mf = t.GetComponent<MeshFilter>();
        bool cube = mf && mf.sharedMesh && mf.sharedMesh.name == "Cube" && AssetDatabase.GetAssetPath(mf.sharedMesh).StartsWith("Library");
        if (parts.Count == 2)
        {
            var dup = Object.Instantiate(t.gameObject, t.parent);
            dup.name = t.name;
            dup.transform.SetSiblingIndex(t.GetSiblingIndex() + 1);
            Undo.RegisterCreatedObjectUndo(dup, "trim");
            Resize(dup.transform, b, parts[1], cube);
        }
        Resize(t, b, parts[0], cube);
        return true;
    }

    static void Resize(Transform t, Bounds b, (float lo, float hi) p, bool cube)
    {
        float len = p.hi - p.lo, cz = (p.lo + p.hi) * .5f;
        Undo.RecordObject(t, "trim");
        if (cube)
        {
            var s = t.localScale;
            s.z *= len / b.size.z;
            t.position = new Vector3(t.position.x, t.position.y, cz);
            t.localScale = s;
            return;
        }
        // the original sidewalk strips are box meshes centred on their pivot, textured in world space
        var mf = t.GetComponent<MeshFilter>();
        var c = new Vector3(b.center.x, b.center.y, cz);
        var size = new Vector3(b.size.x, b.size.y, len);
        Undo.RecordObject(mf, "trim");
        t.position = c;
        mf.sharedMesh = BoxMesh(mf.sharedMesh.name, c, size);
        var col = t.GetComponent<BoxCollider>();
        if (col) { Undo.RecordObject(col, "trim"); col.center = Vector3.zero; col.size = size; }
    }

    // ───────────────────────── 2. main road south of z = -100 ─────────────────────────

    static void BuildMainRoad(Transform root)
    {
        var rng = new System.Random(2026);
        // south: below the original road; north: between the original road and the (moved) gate area, if there is a gap
        BuildSegment(Group("MainRoad_South", root), RoadEnd, OldEnd, rng);
        if (NorthClip > OldNorth + .01f) BuildSegment(Group("MainRoad_North", root), OldNorth, NorthClip, rng);
        BuildGateConnection(Group("Gate_Connection", root));
        BuildRoundaboutApproach(Group("MainRoad_RoundaboutApproach", root), rng);

        // lane lines for the whole main road (old part and extensions), see MainLaneDashes
        var lanes = Group("MainRoad_LaneLines", root);
        foreach (int dir in new[] { -1, 1 })
            foreach (var (lo, hi) in MainLaneDashes(dir))
                Box("Dash", lanes, dir * 5.175f, dir * 5.325f, .025f, .035f, lo, hi, white, false);
    }

    // The gate area's own road starts at NorthClip, but its south sidewalk only starts 4.2 m later (z 104.2 before the
    // move) and stops 13 m from the road centre: pave the corner so the sidewalks and curbs run on without a gap.
    static void BuildGateConnection(Transform g)
    {
        float sidewalkStart = 104.2f + GateShift, kerb0 = 108.2f + GateShift, kerb1 = 108.4f + GateShift;
        foreach (int s in new[] { -1, 1 })
        {
            Box("Gutter", g, s * 9.75f, s * 10.25f, 0f, .02f, NorthClip, kerb1, gutter);
            Box("Curb_Road", g, s * 10.25f, s * 10.5f, 0f, .16f, NorthClip, kerb1, curb);
            Slab("Sidewalk_Inner", g, s * 10.5f, s * 12.75f, 0f, .15f, NorthClip, sidewalkStart, sidewalk);
            Slab("Walkway", g, s * 12.75f, s * 15f, 0f, .15f, NorthClip, sidewalkStart, sidewalk);
            Slab("StorefrontBand", g, s * 15f, s * 16.5f, 0f, .15f, NorthClip, sidewalkStart, storefront);
            Slab("CornerLanding", g, s * 10.5f, s * 13f, 0f, .15f, sidewalkStart, kerb0, sidewalk);
            Box("Curb_Cross", g, s * 10.5f, s * 13f, 0f, .16f, kerb0, kerb1, curb);
        }
    }

    // Moves the roundabout part of the gate area north by RoundaboutLift: every direct child of the gate area's (active)
    // groups whose geometry starts north of the cross street's north kerb. The cross street, its signals, crosswalks and
    // sidewalks stay. Main_Road_Extension (the asphalt from the old road through the junction to the roundabout's own road)
    // is stretched instead. The marker child remembers the lift already applied, so running the builder again is safe.
    static void LiftRoundabout(Transform gate, List<string> log)
    {
        var marker = gate.Find(LiftMarker);
        float applied = marker ? marker.localPosition.z : 0f, delta = RoundaboutLift - applied;
        float threshold = 124f + GateShift;   // design z 124: just past the cross street's north kerb (123.8)
        int moved = 0;
        foreach (Transform group in gate)
        {
            if (!group.gameObject.activeSelf || group.name == LiftMarker) continue;
            foreach (Transform u in group)
            {
                // the cross street's own pieces always stay, including its north crosswalk and southbound stop line
                if (CrossStreetParts.Contains(u.name)) continue;
                var rs = u.GetComponentsInChildren<Renderer>(false);
                if (rs.Length == 0) continue;
                if (rs.Min(r => r.bounds.min.z) - applied < threshold - .01f) continue;
                if (Mathf.Abs(delta) > .001f)
                {
                    Undo.RecordObject(u, "lift roundabout");
                    u.position += new Vector3(0f, 0f, delta);
                }
                moved++;
            }
        }
        var ext = gate.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Main_Road_Extension");
        if (ext)
        {
            float lo = 100f + GateShift, hi = 132f + GateShift + RoundaboutLift;
            Undo.RecordObject(ext, "stretch asphalt");
            ext.position = new Vector3(ext.position.x, ext.position.y, (lo + hi) * .5f);
            var s = ext.localScale;
            s.z = (hi - lo) / ext.parent.lossyScale.z;
            ext.localScale = s;
        }
        if (!marker)
        {
            marker = new GameObject(LiftMarker).transform;
            marker.SetParent(gate, false);
            Undo.RegisterCreatedObjectUndo(marker.gameObject, "lift marker");
        }
        Undo.RecordObject(marker, "lift marker");
        marker.localPosition = new Vector3(0f, 0f, RoundaboutLift);
        log.Add($"校門區圓環以北的 {moved} 組物件往北移到 {RoundaboutLift:F1} m（這次移動 {delta:F1} m），中間補上 {RoundaboutRoad} m 道路");
    }

    // The 40.5 m of Shennong Rd between the gate area's cross street and the roundabout, with the original cross-section.
    // The asphalt is the gate area's stretched Main_Road_Extension; at the south end the cross street's north kerb and
    // sidewalk (x > 13) are the gate area's own, so only the corner (x 10.5 .. 13) is paved here, like BuildGateConnection.
    static void BuildRoundaboutApproach(Transform g, System.Random rng)
    {
        float kerb0 = 123.6f + GateShift, kerb1 = 123.8f + GateShift, sidewalkEnd = 127.8f + GateShift;
        float z0 = kerb0, z1 = ApproachEnd;
        float medianStart = CrossNorth + 5.5f, yellowStart = CrossNorth + 7f;   // like a junction with Hw = 7 centred on 116
        foreach (int s in new[] { -1, 1 })
        {
            Box("Gutter", g, s * 9.75f, s * 10.25f, 0f, .02f, z0, z1, gutter);
            Box("Curb_Road", g, s * 10.25f, s * 10.5f, 0f, .16f, z0, z1, curb);
            Box("Curb_Cross", g, s * 10.5f, s * 13f, 0f, .16f, kerb0, kerb1, curb);
            Slab("CornerLanding", g, s * 10.5f, s * 13f, 0f, .15f, kerb1, sidewalkEnd, sidewalk);
            Slab("Sidewalk_Inner", g, s * 10.5f, s * 12.75f, 0f, .15f, sidewalkEnd, z1, sidewalk);
            Slab("Walkway", g, s * 12.75f, s * 15f, 0f, .15f, sidewalkEnd, z1, sidewalk);
            Slab("StorefrontBand", g, s * 15f, s * 16.5f, 0f, .15f, sidewalkEnd, z1, storefront);
            Box("Main_Edge", g, s * 8.75f, s * 8.9f, .025f, .035f, ApproachDashStart, z1, white, false);
            Box("Median_Yellow", g, s * 1.58f, s * 1.73f, .025f, .035f, yellowStart, z1, yellow, false);
        }
        Box("MedianCurb", g, -1.5f, 1.5f, 0f, .2f, medianStart, z1, curb);
        Box("MedianGrass", g, -1.3f, 1.3f, .2f, .21f, medianStart + .2f, z1 - .2f, grass, false);

        float Rand(float a, float b) => a + (float)rng.NextDouble() * (b - a);
        IEnumerable<float> Every(float phase, float period, float lo, float hi)
        {
            for (float z = phase + Mathf.Ceil((lo - phase) / period) * period; z < hi; z += period) yield return z;
        }
        foreach (int s in new[] { -1, 1 })
        {
            foreach (float z in Every(6f, 10f, sidewalkEnd + 2f, z1 - 2f))
            {
                Place(treePf, g, new Vector3(s * 11.6f, .15f, z), Rand(0f, 360f), Rand(.95f, 1.1f));
                Box("TreePit", g, s * 11f, s * 12.2f, .15f, .16f, z - .6f, z + .6f, soil, false);
            }
            foreach (float z in Every(1f, 10f, sidewalkEnd + 2f, z1 - 2f))
                Place(planterLampPf, g, new Vector3(s * 11.6f, .15f, z), 0f, 1f);
        }
        foreach (float z in Every(5f, 10f, medianStart + 2f, z1 - 2f))
            Place(treePf, g, new Vector3(0f, .2f, z), Rand(0f, 360f), Rand(.8f, 1.05f));
    }

    // one stretch of main road with the original cross-section; street furniture keeps the original 10 m rhythm
    static void BuildSegment(Transform g, float z0, float z1, System.Random rng)
    {
        Box("Asphalt", g, -9.8f, 9.8f, 0f, .02f, z0, z1, asphalt);
        foreach (int s in new[] { -1, 1 })
        {
            Strip(F.Gutter, s, "Gutter", g, 9.75f, 10.25f, 0f, .02f, gutter, false, true, z0, z1);
            Strip(F.Curb, s, "Curb_Road", g, 10.25f, 10.5f, 0f, .16f, curb, false, true, z0, z1);
            Strip(F.Inner, s, "Sidewalk_Inner", g, 10.5f, 12.75f, 0f, .15f, sidewalk, true, true, z0, z1);
            Strip(F.Walk, s, "Walkway", g, 12.75f, 15f, 0f, .15f, sidewalk, true, true, z0, z1);
            Strip(F.Walk, s, "StorefrontBand", g, 15f, 16.5f, 0f, .15f, storefront, true, true, z0, z1);
            Strip(F.Edge, s, "Main_Edge", g, 8.75f, 8.9f, .025f, .035f, white, false, false, z0, z1);
            foreach (var (lo, hi) in Subtract(z0, z1, Gaps(F.MedianYellow, 0)))
                Box("Median_Yellow", g, s * 1.58f, s * 1.73f, .025f, .035f, lo, hi, yellow, false);
        }
        foreach (var (lo, hi) in Subtract(z0, z1, Gaps(F.MedianCurb, 0)))
            Box("MedianCurb", g, -1.5f, 1.5f, 0f, .2f, lo, hi, curb);
        foreach (var (lo, hi) in Subtract(z0, z1, Gaps(F.MedianGrass, 0)))
            Box("MedianGrass", g, -1.3f, 1.3f, .2f, .21f, lo, hi, grass, false);

        float Rand(float a, float b) => a + (float)rng.NextDouble() * (b - a);
        // positions z = phase + period * k that fall inside (z0 + 2, z1 - 2)
        IEnumerable<float> Every(float phase, float period)
        {
            for (float z = phase + Mathf.Ceil((z0 + 2f - phase) / period) * period; z < z1 - 2f; z += period) yield return z;
        }
        foreach (int s in new[] { -1, 1 })
        {
            var busy = Junctions.Where(j => Applies(j, s) || j.Crossing).Select(j => (lo: j.Z - j.Hw - 6f, hi: j.Z + j.Hw + 6f)).ToList();
            bool Free(float z) => !busy.Any(b => z > b.lo && z < b.hi);
            foreach (float z in Every(6f, 10f))      // ... -106, -96 ... 106, 116 ... like the original south stretch
            {
                if (!Free(z)) continue;
                Place(treePf, g, new Vector3(s * 11.6f, .15f, z), Rand(0f, 360f), Rand(.95f, 1.1f));
                Box("TreePit", g, s * 11f, s * 12.2f, .15f, .16f, z - .6f, z + .6f, soil, false);
            }
            foreach (float z in Every(1f, 10f))
                if (Free(z)) Place(planterLampPf, g, new Vector3(s * 11.6f, .15f, z), 0f, 1f);
        }
        var medianBusy = Junctions.Where(j => j.Full || j.Crossing).Select(j => (lo: j.Z - j.Hw - 7f, hi: j.Z + j.Hw + 7f)).ToList();
        bool MedianFree(float z) => !medianBusy.Any(b => z > b.lo && z < b.hi);
        foreach (float z in Every(5f, 10f))
            if (MedianFree(z)) Place(treePf, g, new Vector3(0f, .2f, z), Rand(0f, 360f), Rand(.8f, 1.05f));
        foreach (float z in Every(20f, 30f))
            if (MedianFree(z)) Place(medianLightPf, g, new Vector3(0f, .2f, z), 0f, 1f);
    }

    static void Strip(F f, int side, string name, Transform parent, float xa, float xb, float y0, float y1, Material m, bool slab, bool collider, float z0, float z1)
    {
        foreach (var (lo, hi) in Subtract(z0, z1, Gaps(f, side)))
        {
            if (slab) Slab(name, parent, side * xa, side * xb, y0, y1, lo, hi, m);
            else Box(name, parent, side * xa, side * xb, y0, y1, lo, hi, m, collider);
        }
    }

    static List<(float lo, float hi)> Subtract(float lo, float hi, IEnumerable<(float lo, float hi)> gaps)
    {
        var parts = new List<(float lo, float hi)> { (lo, hi) };
        foreach (var g in gaps)
        {
            var next = new List<(float lo, float hi)>();
            foreach (var p in parts)
            {
                if (g.hi <= p.lo || g.lo >= p.hi) { next.Add(p); continue; }
                if (g.lo > p.lo + .01f) next.Add((p.lo, g.lo));
                if (g.hi < p.hi - .01f) next.Add((g.hi, p.hi));
            }
            parts = next;
        }
        return parts;
    }

    // ───────────────────────── 3. junctions ─────────────────────────

    static void BuildJunction(Junction j, Transform root)
    {
        var g = Group("Junction_" + j.Name, root);
        float z = j.Z, hw = j.Hw, end = 10.25f + CrossLen;
        foreach (int s in new[] { -1, 1 })
        {
            if (!Applies(j, s)) continue;
            Box("Asphalt_Cross", g, s * 9.8f, s * end, 0f, .02f, z - hw, z + hw, asphalt);
            foreach (int n in new[] { -1, 1 })   // n = +1 north edge of the side street, -1 south edge
            {
                Box("Curb_Cross", g, s * 10.5f, s * end, 0f, .16f, z + n * hw, z + n * (hw + .25f), curb);
                Slab("Sidewalk_Cross", g, s * 16.5f, s * end, 0f, .15f, z + n * (hw + .25f), z + n * (hw + 3.25f), sidewalk);
                Slab("CornerLanding", g, s * 10.5f, s * 12.75f, 0f, .15f, z + n * (hw + .25f), z + n * (hw + 5f), sidewalk);
                Box("Tactile", g, s * 11.3f, s * 15f, .15f, .16f, z + n * (hw + .3f), z + n * (hw + .9f), tactile, false);
                if (j.Full) Box("Tactile", g, s * 10.6f, s * 11.2f, .15f, .16f, z + n * (hw + .5f), z + n * (hw + 4.5f), tactile, false);
                Box("Cross_Edge", g, s * 15.3f, s * end, .025f, .035f, z + n * (hw - .375f), z + n * (hw - .225f), white, false);
                Box("Cross_Center", g, s * 16.6f, s * end, .025f, .035f, z + n * .08f, z + n * .23f, yellow, false);
                if (hw >= 6f)   // lane lines: 4 m dash, 6 m gap (Taiwan standard, same as the main road)
                    for (float x = 16.4f; x + DashLen <= end; x += DashLen + DashGap)
                        Box("Cross_Dash", g, s * x, s * (x + DashLen), .025f, .035f, z + n * (hw / 2f - .075f), z + n * (hw / 2f + .075f), white, false);
            }
            // traffic keeps right: the east arm's inbound (westbound) half is the north half, and vice versa
            Box("Stop_Cross", g, s * 16f, s * 16.4f, .025f, .035f, z + s * .15f, z + s * (hw - .22f), white, false);
            int bars = Mathf.FloorToInt(2f * (hw - .6f) / .85f) + 1;
            float first = z - (bars - 1) * .85f / 2f;
            for (int i = 0; i < bars; i++)
                Box("Crosswalk_Bar", g, s * 11f, s * 15f, .025f, .035f, first + i * .85f - .225f, first + i * .85f + .225f, white, false);
            Place(streetLightPf, g, new Vector3(s * 34f, .15f, z - (hw + 1.05f)), 0f, 1f);
        }
        if (j.Crossing)
        {
            // mid-block crosswalk (like the one beside the park): one 4 m crosswalk across the whole road, the median
            // opened with a nose on each side (see GapHalf), a stop line 2 m before it in each direction,
            // and tactile paving on both sidewalks where people step off the curb
            float dc = j.CrossOuter - 8.5f;   // the original crosswalks/stop lines sit at |z| 4.5–8.5 / 10.5–10.9
            Copy("/Road/Markings/Crosswalks/Crosswalk_North", g, z - (8.5f - hw));
            Copy("/Road/Markings/StopLines/Stop_Northbound", g, z - dc);
            Copy("/Road/Markings/StopLines/Stop_Southbound", g, z + dc);
            foreach (int s in new[] { -1, 1 })
                Box("Tactile", g, s * 10.6f, s * 11.2f, .15f, .16f, z - hw, z + hw, tactile, false);
            return;
        }
        if (!j.Full) return;

        // markings across the main road: copies of the original junction's, moved to this one
        float d = hw - 4f;
        Copy("/Road/Markings/Crosswalks/Crosswalk_North", g, z + d);
        Copy("/Road/Markings/Crosswalks/Crosswalk_South", g, z - d);
        Copy("/Road/Markings/StopLines/Stop_Northbound", g, z - d);
        Copy("/Road/Markings/StopLines/Stop_Southbound", g, z + d);
        Copy("/Road/Markings/Arrows/Northbound_Inner_StraightLeft", g, z - d);
        Copy("/Road/Markings/Arrows/Northbound_Outer_StraightRight", g, z - d);
        Copy("/Road/Markings/Arrows/Southbound_Inner_StraightLeft", g, z + d);
        Copy("/Road/Markings/Arrows/Southbound_Outer_StraightRight", g, z + d);
        if (j.Lights)
        {
            var src = GameObject.Find("/StreetFurniture/TrafficLights") ?? throw new Exception("找不到原本的紅綠燈");
            var tl = Object.Instantiate(src, g);
            tl.name = "TrafficLights";
            tl.transform.position = new Vector3(0f, 0f, z);
            void Pole(string n, float x, float dz) => tl.transform.Find(n).localPosition = new Vector3(x, .15f, dz);
            Pole("Signal_Northbound", 10.9f, hw + 4.75f);
            Pole("Signal_Southbound", -10.9f, -(hw + 4.75f));
            Pole("Signal_Eastbound", 17.3f, -(hw + 1.5f));
            Pole("Signal_Westbound", -17.3f, hw + 1.5f);
        }
    }

    static void Copy(string path, Transform parent, float dz)
    {
        var src = GameObject.Find(path) ?? throw new Exception("找不到 " + path);
        var c = Object.Instantiate(src, parent);
        c.name = src.name;
        c.transform.position = src.transform.position + new Vector3(0f, 0f, dz);
        var b = WorldBounds(c.transform);
        if (b.max.z > NorthClip + .01f || b.min.z < RoadEnd - .01f) Object.DestroyImmediate(c);   // would hang off the road
    }

    // ───────────────────────── helpers ─────────────────────────

    static Transform Group(string name, Transform parent)
    {
        var g = new GameObject(name).transform;
        g.SetParent(parent, false);
        return g;
    }

    static GameObject Box(string name, Transform parent, float x0, float x1, float y0, float y1, float z0, float z1, Material m, bool collider = true)
    {
        Vector3 min = new Vector3(Mathf.Min(x0, x1), y0, Mathf.Min(z0, z1)), max = new Vector3(Mathf.Max(x0, x1), y1, Mathf.Max(z0, z1));
        var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
        g.name = name;
        g.transform.SetParent(parent, false);
        g.transform.localPosition = (min + max) * .5f;
        g.transform.localScale = max - min;
        g.GetComponent<Renderer>().sharedMaterial = m;
        if (!collider) Object.DestroyImmediate(g.GetComponent<Collider>());
        return g;
    }

    // a box with world-space tiled UVs, like the original sidewalks
    static GameObject Slab(string name, Transform parent, float x0, float x1, float y0, float y1, float z0, float z1, Material m)
    {
        Vector3 min = new Vector3(Mathf.Min(x0, x1), y0, Mathf.Min(z0, z1)), max = new Vector3(Mathf.Max(x0, x1), y1, Mathf.Max(z0, z1));
        var c = (min + max) * .5f;
        var g = new GameObject(name);
        g.transform.SetParent(parent, false);
        g.transform.localPosition = c;
        var mesh = BoxMesh(name, c, max - min);
        meshes.Add(mesh);
        g.AddComponent<MeshFilter>().sharedMesh = mesh;
        g.AddComponent<MeshRenderer>().sharedMaterial = m;
        g.AddComponent<BoxCollider>().size = max - min;
        return g;
    }

    static GameObject Place(GameObject prefab, Transform parent, Vector3 pos, float rotY, float scale)
    {
        var g = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        g.transform.localPosition = pos;
        g.transform.localRotation = Quaternion.Euler(0f, rotY, 0f);
        g.transform.localScale = Vector3.one * scale;
        return g;
    }

    // UVs follow the original strips: top uses world x/z, sides use the long axis and height, 1 tile = 1.2 m
    static Mesh BoxMesh(string name, Vector3 center, Vector3 size)
    {
        var h = size * .5f;
        var verts = new List<Vector3>(); var norms = new List<Vector3>(); var uvs = new List<Vector2>(); var tris = new List<int>();
        void Face(Vector3 n, Vector3 u, Vector3 v, Func<Vector3, Vector2> uv)
        {
            Vector3 o = Vector3.Scale(n, h), du = Vector3.Scale(u, h), dv = Vector3.Scale(v, h);
            var c = new[] { o - du - dv, o - du + dv, o + du + dv, o + du - dv };
            int i0 = verts.Count;
            foreach (var p in c) { verts.Add(p); norms.Add(n); uvs.Add(uv(center + p)); }
            bool front = Vector3.Dot(Vector3.Cross(c[1] - c[0], c[2] - c[0]), n) > 0f;
            tris.AddRange(front ? new[] { i0, i0 + 1, i0 + 2, i0, i0 + 2, i0 + 3 } : new[] { i0, i0 + 2, i0 + 1, i0, i0 + 3, i0 + 2 });
        }
        Vector2 Top(Vector3 w) => new Vector2(w.x / Tile, w.z / Tile);
        Vector2 SideX(Vector3 w) => new Vector2(w.z / Tile, w.y / Tile);
        Vector2 SideZ(Vector3 w) => new Vector2(w.x / Tile, w.y / Tile);
        Face(Vector3.up, Vector3.right, Vector3.forward, Top);
        Face(Vector3.down, Vector3.right, Vector3.forward, Top);
        Face(Vector3.right, Vector3.forward, Vector3.up, SideX);
        Face(Vector3.left, Vector3.forward, Vector3.up, SideX);
        Face(Vector3.forward, Vector3.right, Vector3.up, SideZ);
        Face(Vector3.back, Vector3.right, Vector3.up, SideZ);
        var m = new Mesh { name = name };
        m.SetVertices(verts); m.SetNormals(norms); m.SetUVs(0, uvs); m.SetTriangles(tris, 0);
        m.RecalculateBounds(); m.RecalculateTangents();
        return m;
    }

    static void SavePrefab(GameObject root)
    {
        if (AssetDatabase.LoadAssetAtPath<Object>(PrefabPath)) AssetDatabase.DeleteAsset(PrefabPath);
        if (AssetDatabase.LoadAssetAtPath<Object>(MeshPath)) AssetDatabase.DeleteAsset(MeshPath);
        AssetDatabase.CreateAsset(meshes[0], MeshPath);
        for (int i = 1; i < meshes.Count; i++) AssetDatabase.AddObjectToAsset(meshes[i], MeshPath);
        AssetDatabase.SaveAssets();
        PrefabUtility.SaveAsPrefabAsset(root, PrefabPath, out bool ok);
        if (!ok) throw new Exception("Prefab 存檔失敗：" + PrefabPath);
    }
}
