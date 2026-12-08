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
/// 路口位置（z，+z = 北）：大學路一段（斜向，往東偏南 20°）南側路緣在神農路中線上 +150，
/// 圓環在大學路北側（校區整批轉 20° 面向大學路，見 PlaceCampus）、
/// 校門區的十字路口 +81.5（組員的校門區整區往南移 34.5 m，見 GateShift），十字路口到大學路之間的神農路斑馬線到斑馬線 45 m、
/// 神農一街/二街 0（原有）、B 公園路北（蝦皮/DHL）-71、T 公園旁的路中斑馬線 -120（沒有支線）、
/// C 公園路南（韓食館）-189.5、S 三興路（Hi-Life）-240.5；主幹道南端 -269。
/// 相鄰路口之間的道路長度依 Google 地圖實測，量的是「支線道路邊緣到下一條支線道路邊緣」（路口中心 ± Hw；
/// 校門區十字路口的支線寬 14 m，半寬 7；路中斑馬線用斑馬線邊緣，寬 4 m）：
/// 十字路口–原點 70.5 m、原點–B 60 m、B–T 40 m、T–C 60.5 m、C–S 斑馬線到斑馬線 30 m（C 南側斑馬線外緣 -201 → S 北側斑馬線外緣 -231）。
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
    const float RoadEnd = -269f;    // south end of the extension (28.5 m past Sanxing Rd's centre line, as before)
    const float OldNorth = 100f;    // north end of the original road
    // The gate area (teammate's CCU_Gate_Additions) is moved this far (negative = south) so that the road between
    // the university junction's side street (14 m wide) and the origin's side street is 70.5 m long (Google Maps).
    // When NorthClip < OldNorth, the original road north of NorthClip is cut away (see ClipOldRoadNorth).
    const float GateShift = -34.5f;
    const float GateRootZ = 32f + GateShift;          // the teammate's root sat at z = 32 before the move
    const float NorthClip = OldNorth + GateShift;     // north end of the main road = where the gate area's own road starts
    // In the gate area as built, the roundabout sits right behind the cross street. On the real road (Google Maps aerial)
    // Shennong Rd runs on north of the cross street (45 m from crosswalk to crosswalk), then ends at Daxue Rd Sec. 1 (大學路一段, a T
    // junction), and the roundabout lies on the far (north) side of Daxue Rd, with the campus facing it squarely.
    // So everything of the gate area north of the cross street is turned and moved onto the north side of Daxue Rd
    // (see PlaceCampus), Shennong Rd is filled in up to Daxue Rd (BuildRoundaboutApproach), and Daxue Rd is built
    // (BuildDaxueRoad).
    // Gate-area design coordinates (before any move): cross street 109..123, kerbs 108.2..108.4 / 123.6..123.8,
    // sidewalks 104.2..108.2 / 123.8..127.8, north crosswalk 124..127, southbound stop line ends at 128.15,
    // the plazas begin at 124.2, the roundabout's own road begins at 132 and the roundabout centre is at 148.
    // This stretch is measured (Google Maps) from crosswalk to crosswalk: the cross street's north crosswalk (outer edge)
    // to the crosswalk across Shennong at Daxue Rd (near edge).
    const float CrosswalkGap = 45f;
    const float MouthDepth = 12.5f;            // Shennong's crosswalk at Daxue Rd starts this far short of Daxue's kerb (centre line)
    const float CrossNorth = 123f + GateShift;                         // north edge of the cross street
    const float CrossCwNorth = 127f + GateShift;                       // outer edge of the cross street's north crosswalk (92.5)
    const float ApproachEnd = CrossCwNorth + CrosswalkGap + MouthDepth;  // 150: Daxue Rd's south kerb on Shennong's centre line
    const float ApproachDashStart = 128.15f + GateShift;               // lane dashes start past the gate junction's stop line
    const string LiftMarker = "_ShennongRoad_RoundaboutLift";         // remembers how the campus part was already moved

    // ── Daxue Rd Sec. 1 (大學路一段) ── local frame: origin on Shennong's centre line at its south kerb face, x' along the
    // road (east-south-east), z' across it (north-north-east). Heading east the road drifts DaxueAngle to the south.
    const float DaxueAngle = 20f;
    const float DaxueSouth = ApproachEnd;
    const float DaxueW = 22f;        // kerb face to kerb face, 1+2+1 (see BuildDaxueIslands): each way gutter .5 + side lane 3.75,
                                     // island 2.5, middle lane 4.25; double yellow in the middle
    // the two islands (z' ranges); each starts again just past the crosswalk (|x'|), with a refuge nose on the junction
    // side of the crosswalk (see BuildDaxueIslands)
    static readonly (float z0, float z1)[] DaxueIslands = { (4.25f, 6.75f), (DaxueW - 6.75f, DaxueW - 4.25f) };
    const float DaxueIslandStart = 17.7f, DaxueNoseTip = 10.8f;
    const float DaxueKerb = .25f;
    const float DaxueWalk = 4f;
    const float DaxueLen = 120f;     // each way from Shennong's centre line
    const float DaxueCw0 = 13.5f, DaxueCw1 = 17.5f;   // |x'| of the crosswalks across Daxue Rd on either side of the junction
    const float DaxueStop = 19.5f;                     // |x'| of the stop lines' junction side (2 m before the crosswalks)
    static readonly float DaxueSin = Mathf.Sin(DaxueAngle * Mathf.Deg2Rad), DaxueCos = Mathf.Cos(DaxueAngle * Mathf.Deg2Rad);
    static Quaternion DaxueRot => Quaternion.Euler(0f, DaxueAngle, 0f);
    // Shennong's mouth: crosswalk across Shennong just short of the corners, northbound stop line 2 m before it
    const float MouthCw0 = DaxueSouth - MouthDepth, MouthCw1 = MouthCw0 + 4f;   // the east corner's sidewalk ends ~8.3 m short of DaxueSouth (x = 10.5)
    const float MouthAsphalt = DaxueSouth - 5f;         // the gate area's Main_Road_Extension ends here, the rest is cut to fit
    // The campus is placed so that the gate-area design point (0, CampusKerb) — where the roundabout's own road leaves the
    // plazas — sits on Daxue Rd's north kerb face, straight across from Shennong's centre line. Gate-area pieces are cut
    // off just behind that kerb (the plazas then serve as Daxue's north sidewalk).
    const float CampusKerb = 127.5f + GateShift;
    const float CampusRoadStart = 132f + GateShift;     // the roundabout's own asphalt (Road_Connection_To_Existing_North_End)
    const string ClipMeshPath = "Assets/CCU_Gate_Additions/Meshes/DaxueRoad_Clipped.asset";
    // campus: pre-move world point p → DaxueOrigin + DaxueRot * (p - (0, 0, CampusKerb) + (0, 0, DaxueW))
    static Vector3 CampusOffset => new Vector3(0f, 0f, DaxueSouth) + DaxueRot * new Vector3(0f, 0f, DaxueW - CampusKerb);
    static float campusWalkStart = 35f;                 // |x'| where Daxue's north sidewalk takes over from the plazas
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
        public bool NoSidewalk;      // side street without sidewalks: asphalt out to hw + 3.25, where the main road's sidewalks stop
        public bool MedianSignals;   // the main road's signals stand on the median noses (see BuildJunctionSignals), not on the corners
        public bool CornerSignals;   // a signal pole on each of the four corners, with pedestrian heads for the four crosswalks
        public bool Full => West && East && !Minor;
        // where the main road's sidewalks, kerbs and gutters stop, measured from the centre (the side street's asphalt edge)
        public float Sw => NoSidewalk ? Hw + 3.25f : Hw;
        // far edge of the crosswalk across the main road, measured from the centre: the crosswalk starts 0.5 m past the
        // side street's asphalt (with no side-street sidewalks that is Sw, so the crosswalk, stop lines, arrows, median
        // nose and edge-line openings all sit 3.25 m further out)
        public float CrossOuter => Crossing ? Hw : Sw + 4.5f;
    }

    static readonly Junction[] Junctions =
    {
        new Junction { Name = "B_ParkRdNorth_Shopee_DHL", Z = -71f, Hw = 7f, West = true, East = true, Lights = true, InOldRoad = true,
                       NoSidewalk = true, MedianSignals = true },   // 公園路北 has no sidewalks (2026/12/6); signals on the median (street view)
        new Junction { Name = "T_ParkCrosswalk", Z = -120f, Hw = 2f, Crossing = true },
        new Junction { Name = "C_ParkRdSouth_Korean", Z = -189.5f, Hw = 7f, West = true, East = true, Lights = true,
                       NoSidewalk = true, MedianSignals = true, CornerSignals = true },   // corner poles + pedestrian heads (2026/12/8)
        new Junction { Name = "S_Sanxing_HiLife", Z = -240.5f, Hw = 5f, West = true, East = true, Lights = true, MedianSignals = true },   // C–S: 30 m crosswalk to crosswalk; signals after street view (2026/12/7)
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
            F.Gutter => j.Sw,
            F.Curb => j.Sw,
            F.Walk => j.Sw + .25f,
            F.Inner => j.Hw + 5f,              // corner landing fills the rest
            F.Edge => j.Full ? j.Sw + 4.5f : j.Hw,
            F.MedianCurb => j.Sw + 5.5f,
            F.MedianGrass => j.Sw + 5.7f,
            F.MedianYellow => j.Sw + 7f,
            _ => 0f,
        };

    // side: -1 west, +1 east, 0 median
    static bool Applies(Junction j, int side) => side < 0 ? j.West : side > 0 ? j.East : j.Full;

    static IEnumerable<(float lo, float hi)> Gaps(F f, int side) =>
        Junctions.Where(j => j.Crossing ? GapHalf(f, j) > 0f : Applies(j, side)).Select(j => (j.Z - GapHalf(f, j), j.Z + GapHalf(f, j)));

    // The original junction at the origin (神農一街/二街) is not in Junctions. Like the real road, the median runs through it
    // (side streets right-in / right-out only): no crosswalks across Shennong, no stop lines or signals on Shennong, so the
    // lane dashes run straight through it (Minor = not a break, see MainLaneDashes). The median itself and the switched-off
    // markings are in the scene (Road/Median/Median_Origin and the original Road/Markings).
    static readonly Junction Origin = new Junction { Name = "Origin", Z = 0f, Hw = 4f, West = true, East = true, Minor = true };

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
        // the main road runs on north of the gate junction up to Daxue Rd; skip the gate junction itself
        breaks = breaks.Append((lo: NorthClip, hi: ApproachDashStart));
        // at Daxue Rd: northbound dashes end at the stop line, southbound ones start 1 m past the crosswalk
        breaks = breaks.Append(dir > 0 ? (lo: MouthCw0 - 2.4f, hi: ApproachEnd) : (lo: MouthCw0 - ExitMargin, hi: ApproachEnd));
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

    // Redraws only DaxueRoad_Sec1/GuideLines and DaxueRoad_Sec1/RoundaboutMarkings inside the existing prefab;
    // nothing else in the prefab or the scene changes.
    [MenuItem("Tools/神農路/重畫大學路口導引線與圓環標線")]
    static void MarkingsMenu()
    {
        try
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new Exception("請先離開 Play 模式再執行。");
            LoadAssets();
            var root = PrefabUtility.LoadPrefabContents(PrefabPath);
            int guide, ring;
            try
            {
                var daxue = root.transform.Find("DaxueRoad_Sec1") ?? throw new Exception(PrefabPath + " 裡找不到 DaxueRoad_Sec1，請先執行「建立圓環到三興路的街廓」。");
                var oldMeshes = new List<Mesh>();
                foreach (var name in new[] { GuideGroup, RoundaboutGroup })
                {
                    var old = daxue.Find(name);
                    if (!old) continue;
                    oldMeshes.AddRange(old.GetComponentsInChildren<MeshFilter>(true).Select(f => f.sharedMesh)
                        .Where(m => m && AssetDatabase.GetAssetPath(m) == MeshPath));
                    Object.DestroyImmediate(old.gameObject);
                }
                meshes.Clear();
                guide = BuildDaxueGuideLines(daxue);
                ring = BuildRoundaboutMarkings(daxue);
                foreach (var m in oldMeshes.Distinct())
                {
                    AssetDatabase.RemoveObjectFromAsset(m);
                    Object.DestroyImmediate(m, true);
                }
                foreach (var m in meshes) AssetDatabase.AddObjectToAsset(m, MeshPath);
                AssetDatabase.SaveAssets();
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath, out bool ok);
                if (!ok) throw new Exception("Prefab 存檔失敗：" + PrefabPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); meshes.Clear(); }
            Debug.Log($"大學路口導引線 {guide} 段、圓環標線 {ring} 件完成（{PrefabPath} → DaxueRoad_Sec1/{GuideGroup}、{RoundaboutGroup}）");
        }
        catch (Exception e) { EditorUtility.DisplayDialog("大學路口與圓環標線", e.Message, "OK"); throw; }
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
        campusWalkStart = 35f;
        if (gate) PlaceCampus(gate.transform, log);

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
            groundN.transform.localPosition = new Vector3(0f, 0f, 260f);    // original Ground ends at z = 200; this covers 200 .. 320
            groundN.transform.localScale = new Vector3(40f, 1f, 12f);        // (the turned campus's own ground now reaches ~295)
            groundN.GetComponent<Renderer>().sharedMaterial = grass;
            CCULakeGrassFix.ClipGeneratedGround(groundN);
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
            if (ax < 2.8f) { lo = j.Z - (j.Sw + 6.5f); hi = j.Z + j.Sw + 6.5f; }   // median trees and lights near the opening
            else if (ax < 9.75f) continue;                                         // lanes: only the lane lines above
            else if (ax < 12.75f)                                                  // inner strip: trees, lamps, planters, parking
            {
                (lo, hi) = inner[side];
                if (instance || t.name == "TreePit")   // trees, lamps and scooters also keep clear of the crosswalk's landing
                {
                    lo = Mathf.Min(lo, j.Z - (j.CrossOuter + 1f));
                    hi = Mathf.Max(hi, j.Z + j.CrossOuter + 1f);
                }
            }
            else if (ax < 16.6f) { lo = j.Z - (j.Sw + .25f); hi = j.Z + j.Sw + .25f; } // walkway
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
            foreach (var (a, c) in Subtract(lo, j.Z - j.Sw, curbs).Concat(Subtract(j.Z + j.Sw, hi, curbs)))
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
        var south = Group("MainRoad_South", root);
        BuildSegment(south, RoadEnd, OldEnd, rng);
        BuildParkParkingBays(south);
        if (NorthClip > OldNorth + .01f) BuildSegment(Group("MainRoad_North", root), OldNorth, NorthClip, rng);
        BuildGateConnection(Group("Gate_Connection", root));
        BuildRoundaboutApproach(Group("MainRoad_RoundaboutApproach", root), rng);
        BuildDaxueRoad(root, rng);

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

    // Turns the roundabout part of the gate area to face Daxue Rd and sets it on Daxue's north side: every direct child of
    // the gate area's (active) groups whose geometry starts north of the cross street's north kerb. The cross street, its
    // signals, crosswalks and sidewalks stay. Pieces that would reach into Daxue Rd (the plazas' south ends) are cut off
    // behind its north kerb. The marker child remembers the move already applied (position = offset, rotation = turn,
    // applied to the pre-move positions), so running the builder again is safe.
    static void PlaceCampus(Transform gate, List<string> log)
    {
        var marker = gate.Find(LiftMarker);
        Vector3 tOld = marker ? marker.localPosition : Vector3.zero, tNew = CampusOffset;
        Quaternion qOld = marker ? marker.localRotation : Quaternion.identity, qNew = DaxueRot;
        Vector3 Unmove(Vector3 w, Quaternion q, Vector3 t) => Quaternion.Inverse(q) * (w - t);
        float threshold = 124f + GateShift;   // design z 124: just past the cross street's north kerb (123.8)
        var moved = new List<Transform>();
        foreach (Transform group in gate)
        {
            if (!group.gameObject.activeSelf || group.name == LiftMarker) continue;
            foreach (Transform u in group)
            {
                // the cross street's own pieces always stay, including its north crosswalk and southbound stop line
                if (CrossStreetParts.Contains(u.name)) continue;
                float min = MinZ(u, w => Unmove(w, qOld, tOld));
                if (min == float.MaxValue || min < threshold - .01f) continue;
                moved.Add(u);
            }
        }
        foreach (var u in moved)
        {
            Undo.RecordObject(u, "place campus");
            u.SetPositionAndRotation(qNew * Unmove(u.position, qOld, tOld) + tNew, qNew * Quaternion.Inverse(qOld) * u.rotation);
        }

        // cut what reaches into Daxue Rd (pre-move z below the back of its north kerb)
        float cut = CampusKerb + DaxueKerb;
        int clipped = 0;
        float edge = 0f;
        foreach (var mf in moved.SelectMany(u => u.GetComponentsInChildren<MeshFilter>(true)).ToList())
        {
            var mesh = mf.sharedMesh;
            if (!mesh || !mesh.isReadable) continue;
            var l2w = mf.transform.localToWorldMatrix;
            var v = mesh.vertices;
            var d = new float[v.Length];
            for (int i = 0; i < v.Length; i++)
            {
                var p = Unmove(l2w.MultiplyPoint3x4(v[i]), qNew, tNew);
                d[i] = p.z - cut;
                if (Mathf.Abs(d[i]) < .02f) edge = Mathf.Max(edge, Mathf.Abs(p.x));   // where the cut plazas end along the kerb
            }
            if (d.Length == 0 || d.Min() >= -.001f) continue;
            if (d.Max() <= .001f)
            {
                Undo.RecordObject(mf.gameObject, "hide");
                mf.gameObject.SetActive(false);
                continue;
            }
            var m = ClipMesh(mesh, d);
            foreach (var x in m.vertices)
            {
                var p = Unmove(l2w.MultiplyPoint3x4(x), qNew, tNew);
                if (Mathf.Abs(p.z - cut) < .02f) edge = Mathf.Max(edge, Mathf.Abs(p.x));
            }
            if (AssetDatabase.LoadAssetAtPath<Object>(ClipMeshPath)) AssetDatabase.AddObjectToAsset(m, ClipMeshPath);
            else AssetDatabase.CreateAsset(m, ClipMeshPath);
            Undo.RecordObject(mf, "clip");
            mf.sharedMesh = m;
            foreach (var mc in mf.GetComponents<MeshCollider>().Where(c => c.sharedMesh == mesh))
            {
                Undo.RecordObject(mc, "clip");
                mc.sharedMesh = m;
            }
            foreach (var bc in mf.GetComponents<BoxCollider>())
            {
                Undo.RecordObject(bc, "clip");
                bc.center = m.bounds.center;
                bc.size = m.bounds.size;
            }
            clipped++;
        }
        if (clipped > 0) AssetDatabase.SaveAssets();
        if (edge > 9.8f) campusWalkStart = edge;

        var ext = gate.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Main_Road_Extension");
        if (ext)
        {
            float lo = 100f + GateShift, hi = MouthAsphalt;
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
        marker.localPosition = tNew;
        marker.localRotation = qNew;
        var centre = qNew * new Vector3(0f, 0f, 148f + GateShift) + tNew;
        log.Add($"校門區圓環以北的 {moved.Count} 組物件轉 {DaxueAngle}° 移到大學路北側（圓環中心 x {centre.x:F1}, z {centre.z:F1}），" +
                $"裁掉伸進大學路的 {clipped} 個網格");
    }

    // lowest z of a piece's geometry, measured in the frame `toFrame` maps world points into
    static float MinZ(Transform u, Func<Vector3, Vector3> toFrame)
    {
        float min = float.MaxValue;
        foreach (var r in u.GetComponentsInChildren<Renderer>(false))
        {
            var mf = r.GetComponent<MeshFilter>();
            if (mf && mf.sharedMesh && mf.sharedMesh.isReadable)
            {
                var l2w = mf.transform.localToWorldMatrix;
                foreach (var v in mf.sharedMesh.vertices) min = Mathf.Min(min, toFrame(l2w.MultiplyPoint3x4(v)).z);
            }
            else min = Mathf.Min(min, toFrame(r.bounds.center).z);
        }
        return min;
    }

    // keeps the part of a mesh where d >= 0 (d given per vertex, linear across each triangle)
    static Mesh ClipMesh(Mesh src, float[] d)
    {
        var pos = src.vertices; var nrm = src.normals; var tan = src.tangents; var uv = src.uv; var uv2 = src.uv2; var col = src.colors;
        int n = pos.Length;
        bool hn = nrm.Length == n, ht = tan.Length == n, hu = uv.Length == n, hu2 = uv2.Length == n, hc = col.Length == n;
        var P = new List<Vector3>(); var N = new List<Vector3>(); var T = new List<Vector4>();
        var U = new List<Vector2>(); var U2 = new List<Vector2>(); var C = new List<Color>();
        var kept = new Dictionary<int, int>();
        var cuts = new Dictionary<(int, int), int>();
        int Keep(int i)
        {
            if (kept.TryGetValue(i, out int k)) return k;
            kept[i] = k = P.Count;
            P.Add(pos[i]);
            if (hn) N.Add(nrm[i]);
            if (ht) T.Add(tan[i]);
            if (hu) U.Add(uv[i]);
            if (hu2) U2.Add(uv2[i]);
            if (hc) C.Add(col[i]);
            return k;
        }
        int Cut(int i, int j)
        {
            int a = Mathf.Min(i, j), b = Mathf.Max(i, j);
            if (cuts.TryGetValue((a, b), out int k)) return k;
            float t = d[a] / (d[a] - d[b]);
            cuts[(a, b)] = k = P.Count;
            P.Add(Vector3.Lerp(pos[a], pos[b], t));
            if (hn) N.Add(Vector3.Lerp(nrm[a], nrm[b], t).normalized);
            if (ht) T.Add(Vector4.Lerp(tan[a], tan[b], t));
            if (hu) U.Add(Vector2.Lerp(uv[a], uv[b], t));
            if (hu2) U2.Add(Vector2.Lerp(uv2[a], uv2[b], t));
            if (hc) C.Add(Color.Lerp(col[a], col[b], t));
            return k;
        }
        var subs = new List<List<int>>();
        for (int s = 0; s < src.subMeshCount; s++)
        {
            var tris = src.GetTriangles(s);
            var o = new List<int>();
            for (int t = 0; t < tris.Length; t += 3)
            {
                int a = tris[t], b = tris[t + 1], c = tris[t + 2];
                int inside = (d[a] >= 0f ? 1 : 0) + (d[b] >= 0f ? 1 : 0) + (d[c] >= 0f ? 1 : 0);
                if (inside == 0) continue;
                if (inside == 3) { o.Add(Keep(a)); o.Add(Keep(b)); o.Add(Keep(c)); continue; }
                if (inside == 1)
                {
                    while (d[a] < 0f) (a, b, c) = (b, c, a);
                    int ka = Keep(a), ab = Cut(a, b), ac = Cut(a, c);
                    o.Add(ka); o.Add(ab); o.Add(ac);
                }
                else
                {
                    while (d[c] >= 0f) (a, b, c) = (b, c, a);
                    int ka = Keep(a), kb = Keep(b), bc = Cut(b, c), ca = Cut(c, a);
                    o.Add(ka); o.Add(kb); o.Add(bc);
                    o.Add(ka); o.Add(bc); o.Add(ca);
                }
            }
            subs.Add(o);
        }
        var m = new Mesh { name = src.name.EndsWith("_DaxueCut") ? src.name : src.name + "_DaxueCut" };
        if (P.Count > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        m.SetVertices(P);
        if (hn) m.SetNormals(N);
        if (ht) m.SetTangents(T);
        if (hu) m.SetUVs(0, U);
        if (hu2) m.SetUVs(1, U2);
        if (hc) m.SetColors(C);
        m.subMeshCount = subs.Count;
        for (int s = 0; s < subs.Count; s++) m.SetTriangles(subs[s], s);
        m.RecalculateBounds();
        return m;
    }

    // Shennong Rd between the gate area's cross street and Daxue Rd (45 m crosswalk to crosswalk), with the original cross-section.
    // The asphalt is the gate area's Main_Road_Extension (up to MouthAsphalt) plus a piece cut to Daxue's slanted edge;
    // at the south end the cross street's north kerb and sidewalk (x > 13) are the gate area's own, so only the corner
    // (x 10.5 .. 13) is paved here, like BuildGateConnection. At the north end every strip is cut along Daxue Rd:
    // gutters at its kerb face, the kerbs at the back of Daxue's kerb, the sidewalks where Daxue's sidewalk begins.
    static void BuildRoundaboutApproach(Transform g, System.Random rng)
    {
        float kerb0 = 123.6f + GateShift, kerb1 = 123.8f + GateShift, sidewalkEnd = 127.8f + GateShift;
        float z0 = kerb0;
        float medianStart = CrossNorth + 5.5f, yellowStart = CrossNorth + 7f;   // like a junction with Hw = 7 centred on 116
        float walkCut = -(DaxueKerb + DaxueWalk);
        foreach (int s in new[] { -1, 1 })
        {
            Cut("Gutter", g, s * 9.75f, s * 10.25f, 0f, .02f, z0, 0f, gutter);
            Cut("Curb_Road", g, s * 10.25f, s * 10.5f, 0f, .16f, z0, -DaxueKerb, curb);
            Box("Curb_Cross", g, s * 10.5f, s * 13f, 0f, .16f, kerb0, kerb1, curb);
            Slab("CornerLanding", g, s * 10.5f, s * 13f, 0f, .15f, kerb1, sidewalkEnd, sidewalk);
            Cut("Sidewalk_Inner", g, s * 10.5f, s * 12.75f, 0f, .15f, sidewalkEnd, walkCut, sidewalk);
            Cut("Walkway", g, s * 12.75f, s * 15f, 0f, .15f, sidewalkEnd, walkCut, sidewalk);
            Cut("StorefrontBand", g, s * 15f, s * 16.5f, 0f, .15f, sidewalkEnd, walkCut, storefront);
            Box("Main_Edge", g, s * 8.75f, s * 8.9f, .025f, .035f, ApproachDashStart, MouthCw0, white, false);
            Box("Median_Yellow", g, s * 1.58f, s * 1.73f, .025f, .035f, yellowStart, MouthCw0 - 2.5f, yellow, false);
            Box("Tactile", g, s * 10.6f, s * 11.2f, .15f, .16f, MouthCw0, MouthCw1, tactile, false);
        }
        Box("MedianCurb", g, -1.5f, 1.5f, 0f, .2f, medianStart, MouthCw0 - 1f, curb);
        Box("MedianGrass", g, -1.3f, 1.3f, .2f, .21f, medianStart + .2f, MouthCw0 - 1.2f, grass, false);
        Prism("Asphalt_Mouth", g, BelowDaxue(Rect(-9.8f, 9.8f, MouthAsphalt, DaxueSouth + 12f), .45f), 0f, .02f, asphalt);

        // crosswalk across Shennong at the mouth, northbound stop line and arrows (copies of the original junction's)
        Copy("/Road/Markings/Crosswalks/Crosswalk_North", g, MouthCw0 - 4.5f, false);
        float dStop = MouthCw0 - 2.4f + 10.9f;
        Copy("/Road/Markings/StopLines/Stop_Northbound", g, dStop, false);
        Copy("/Road/Markings/Arrows/Northbound_Inner_StraightLeft", g, dStop, false);
        Copy("/Road/Markings/Arrows/Northbound_Outer_StraightRight", g, dStop, false);

        float Rand(float a, float b) => a + (float)rng.NextDouble() * (b - a);
        IEnumerable<float> Every(float phase, float period, float lo, float hi)
        {
            for (float z = phase + Mathf.Ceil((lo - phase) / period) * period; z < hi; z += period) yield return z;
        }
        foreach (int s in new[] { -1, 1 })
        {
            foreach (float z in Every(6f, 10f, sidewalkEnd + 2f, MouthCw0 - 1.5f))
            {
                Place(treePf, g, new Vector3(s * 11.6f, .15f, z), Rand(0f, 360f), Rand(.95f, 1.1f));
                Box("TreePit", g, s * 11f, s * 12.2f, .15f, .16f, z - .6f, z + .6f, soil, false);
            }
            foreach (float z in Every(1f, 10f, sidewalkEnd + 2f, MouthCw0 - 1.5f))
                Place(planterLampPf, g, new Vector3(s * 11.6f, .15f, z), 0f, 1f);
        }
        foreach (float z in Every(5f, 10f, medianStart + 2f, MouthCw0 - 3f))
            Place(treePf, g, new Vector3(0f, .2f, z), Rand(0f, 360f), Rand(.8f, 1.05f));
    }

    // a strip of the approach (x xa..xb from z0 northwards) cut off where Daxue's local z' reaches zLocal
    static void Cut(string name, Transform g, float xa, float xb, float y0, float y1, float z0, float zLocal, Material m) =>
        Prism(name, g, BelowDaxue(Rect(Mathf.Min(xa, xb), Mathf.Max(xa, xb), z0, DaxueSouth + 12f), zLocal), y0, y1, m);

    // Daxue Rd Sec. 1 (大學路一段): a straight two-way road at DaxueAngle, Shennong Rd ending at its south side and the
    // roundabout's own road leaving its north side. A 1+2+1 road as on the aerial: each way a side lane by the kerb, an
    // island, and one lane of the middle road; double yellow in the middle. Crosswalks on either side of the junction, stop lines
    // 2 m before them, a bus bay on each side like the aerial (eastbound east of the junction, westbound west of it).
    static void BuildDaxueRoad(Transform root, System.Random rng)
    {
        var g = Group("DaxueRoad_Sec1", root);
        g.localPosition = new Vector3(0f, 0f, DaxueSouth);
        g.localRotation = DaxueRot;
        float L = DaxueLen, W = DaxueW, k = DaxueKerb, w = DaxueWalk, mid = W / 2f;
        // pieces of the south side, cut where Shennong Rd comes in (world x in Daxue's frame: x' cos + z' sin)
        List<Vector2> East(List<Vector2> p, float x) => Clip(p, DaxueCos, DaxueSin, x);
        List<Vector2> West(List<Vector2> p, float x) => Clip(p, -DaxueCos, -DaxueSin, x);

        Box("Asphalt", g, -L, L, 0f, .02f, .45f, W - .45f, asphalt);
        foreach (var side in new Func<List<Vector2>, float, List<Vector2>>[] { East, West })
        {
            Prism("Gutter", g, side(Rect(-L, L, 0f, .5f), 9.75f), 0f, .02f, gutter);
            Prism("Curb_Road", g, side(Rect(-L, L, -k, 0f), 10.25f), 0f, .16f, curb);
            Prism("Sidewalk", g, side(Rect(-L, L, -k - w, -k), 10.5f), 0f, .15f, sidewalk);
        }
        // north side: open for the roundabout's own road; along the campus plazas the plazas are the sidewalk
        Box("Asphalt_ToRoundabout", g, -9.8f, 9.8f, 0f, .02f, W - .45f, W + (CampusRoadStart - CampusKerb) + .1f, asphalt);
        foreach (int s in new[] { -1, 1 })
        {
            Box("Gutter", g, s * 9.75f, s * L, 0f, .02f, W - .5f, W, gutter);
            Box("Curb_Road", g, s * 9.8f, s * L, 0f, .16f, W, W + k, curb);
            Slab("Sidewalk", g, s * campusWalkStart, s * L, 0f, .15f, W + k, W + k + w, sidewalk);
        }

        // markings. Eastbound = south half (travels +x'), its approach is the west arm; westbound = north half.
        float stopOut = DaxueStop + .4f, exit = DaxueCw1 + ExitMargin;
        foreach (int s in new[] { -1, 1 })
        {
            foreach (float o in new[] { -.25f, .1f })
                Box("Center_Yellow", g, s * stopOut, s * L, .025f, .035f, mid + o, mid + o + .15f, yellow, false);
            // crosswalk bars run along the road, 0.45 m wide every 0.85 m across it
            for (float z = .6f; z + .45f <= W - .6f; z += .85f)
                Box("Crosswalk_Bar", g, s * DaxueCw0, s * DaxueCw1, .025f, .035f, z, z + .45f, white, false);
            Box("Tactile", g, s * DaxueCw0, s * DaxueCw1, .15f, .16f, -k - .9f, -k - .3f, tactile, false);
            Box("Tactile", g, s * DaxueCw0, s * DaxueCw1, .15f, .16f, W + k + .3f, W + k + .9f, tactile, false);
        }
        BuildDaxueIslands(g);
        BuildDaxueSignals(g);
        void BusBay(float x0, float x1, float z0, float z1)
        {
            Box("BusBay", g, x0, x1, .025f, .035f, z0, z0 + .15f, yellow, false);
            Box("BusBay", g, x0, x1, .025f, .035f, z1 - .15f, z1, yellow, false);
            Box("BusBay", g, x0, x0 + .15f, .025f, .035f, z0, z1, yellow, false);
            Box("BusBay", g, x1 - .15f, x1, .025f, .035f, z0, z1, yellow, false);
        }
        BusBay(30f, 45f, .6f, 3.75f);
        BusBay(-45f, -30f, W - 3.75f, W - .6f);
        BuildDaxueGuideLines(g);
        BuildRoundaboutMarkings(g);

        // trees and planter lamps on the sidewalks, clear of the junction and its crosswalks
        float Rand(float a, float b) => a + (float)rng.NextDouble() * (b - a);
        foreach (int s in new[] { -1, 1 })
        {
            foreach (var (z, from) in new[] { (-k - 1.35f, 25f), (W + k + 1.35f, campusWalkStart + 3f) })
            {
                for (float x = 25f; x < L - 2f; x += 10f)
                {
                    if (x < from) continue;
                    Place(treePf, g, new Vector3(s * x, .15f, z), Rand(0f, 360f), Rand(.95f, 1.1f));
                    Box("TreePit", g, s * (x - .6f), s * (x + .6f), .15f, .16f, z - .6f, z + .6f, soil, false);
                    if (x + 5f < L - 2f) Place(planterLampPf, g, new Vector3(s * (x + 5f), .15f, z), 0f, 1f);
                }
            }
        }
    }

    // The two islands of the 1+2+1 road (Islands), as in the Street View photo: kerb 0.2 m high with grass and a row of
    // trees on top, from just past each crosswalk out to the end of this part (DistrictRoads carries them on), a solid
    // white edge line 0.3 m off each island on the middle road. The crosswalks cross at road level (pedestrian refuge),
    // and on their junction side each island has a short yellow-and-black nose with a white line round it
    // (RefugeIsland). The stop lines behind the crosswalks are split round the islands.
    static int BuildDaxueIslands(Transform daxue)
    {
        var g = Group("Islands", daxue);
        var noseYellow = RefugeIsland.Yellow(); var noseBlack = RefugeIsland.Black();
        float W = DaxueW, mid = W / 2f, stopOut = DaxueStop + .4f;
        int n = 0;
        foreach (int s in new[] { -1, 1 })
        {
            foreach (var (z0, z1) in DaxueIslands)
            {
                float x0 = s * DaxueIslandStart, x1 = s * DaxueLen;
                Box("IslandCurb", g, x0, x1, 0f, .2f, z0, z1, curb);
                Box("IslandGrass", g, x0 + s * .2f, x1, .2f, .21f, z0 + .2f, z1 - .2f, grass, false);
                float e = z0 < mid ? z1 + .3f : z0 - .45f;   // edge line on the middle road's side
                Box("Island_Edge", g, x0, x1, .025f, .035f, e, e + .15f, white, false);
                // trees every 10 m, halfway between the sidewalk trees
                for (float x = 30f; x <= DaxueLen - 3f; x += 10f)
                    Place(treePf, g, new Vector3(s * x, .21f, (z0 + z1) / 2f), (x * 53f + z0 * 17f) % 360f, 1f);
                // the refuge nose on the junction side of the crosswalk
                float tip = s * DaxueNoseTip, flat = s * (DaxueCw0 - .2f);
                var nose = RefugeIsland.Nose(tip, flat, z0, z1);
                foreach (var (poly, yellowBand) in RefugeIsland.Stripes(nose, tip, flat))
                    Prism("RefugeNose", g, poly, 0f, RefugeIsland.NoseH, yellowBand ? noseYellow : noseBlack);
                foreach (var q in RefugeIsland.Outline(nose)) Prism("RefugeNose_Line", g, q, .025f, .035f, white, false);
                n++;
            }
        }
        // stop lines 2 m behind the crosswalks across the half coming in (eastbound = south half, from the west arm),
        // split round the island
        var (i0, i1) = DaxueIslands[0]; var (j0, j1) = DaxueIslands[1];
        foreach (var (a, b) in new[] { (.5f, i0 - .3f), (i1 + .3f, mid - .25f) })
            Box("Stop_Eastbound", g, -stopOut, -DaxueStop, .025f, .035f, a, b, white, false);
        foreach (var (a, b) in new[] { (mid + .25f, j0 - .3f), (j1 + .3f, W - .5f) })
            Box("Stop_Westbound", g, DaxueStop, stopOut, .025f, .035f, a, b, white, false);
        // turn arrows 2 m behind the stop lines, as in the Street View photo (eastbound): the middle lane straight on or
        // left (into the roundabout's road / Shennong Rd), the side lane right only; westbound the same, mirrored
        float u = stopOut + 2f + 3.1f;
        LaneArrow(g, new Vector2(-u, (i1 + .45f + mid - .25f) / 2f), Vector2.right, true, true, false);
        LaneArrow(g, new Vector2(-u, (.5f + i0) / 2f), Vector2.right, false, false, true);
        LaneArrow(g, new Vector2(u, (mid + .25f + j0 - .45f) / 2f), Vector2.left, true, true, false);
        LaneArrow(g, new Vector2(u, (j1 + W - .5f) / 2f), Vector2.left, false, false, true);
        return n;
    }

    // Signals at the Daxue junction (小組決定 2026/12/8: the three crosswalks get lights), in the style of B / C / S: poles
    // on the four refuge noses (junction side of the crosswalks across Daxue Rd). Daxue Rd is the main
    // road (mainRoad); Shennong Rd northbound and the roundabout's way out are the cross street (crossStreet).
    //   far side for each way of Daxue Rd: the east nose of the eastbound island and the west nose of the westbound one carry
    //   a T top, an arm each way over both lanes of their way (middle and side lane, either side of the island), a head over
    //   each lane; the other two noses carry a short arm with one head over the middle lane (near side);
    //   no heads on the poles themselves (taken off 2026/12/8, 小組決定): Shennong northbound and the roundabout's way out have
    //   no head of their own here (the controller still runs their phases; the traffic obeys them).
    // Parts from SignalKit (the street view style of B / C / S); only the controller comes from the template. Returns it.
    const string DaxueSignalGroup = "TrafficLights";
    static readonly float[] DaxueSignalLanes = { 2.375f, 8.875f, 13.125f, 19.625f };   // z' of the lane centres: EB side, EB middle, WB middle, WB side
    const float DaxueMainGreen = 25f, DaxueCrossGreen = 22f;   // seconds of green: 大學路 / 神農路 and the roundabout's way out

    static TrafficLightController BuildDaxueSignals(Transform daxue)
    {
        var src = FindTemplate("/StreetFurniture/TrafficLights");
        var tl = Object.Instantiate(src, daxue);
        tl.name = DaxueSignalGroup;
        tl.SetActive(true);
        tl.transform.localPosition = new Vector3(0f, 0f, DaxueW / 2f);   // the junction's centre (TrafficSystem binds the nearest controller)
        tl.transform.localRotation = Quaternion.identity;
        foreach (Transform c in tl.transform.Cast<Transform>().ToList()) Object.DestroyImmediate(c.gameObject);

        var ctrl = tl.GetComponent<TrafficLightController>();
        var k = SignalKit.Begin(ctrl);
        // the shop street (神農路) brings the most traffic: a longer green for it than at B / C / S (30 / 15)
        k.so.FindProperty("mainGreen").floatValue = DaxueMainGreen;
        k.so.FindProperty("crossGreen").floatValue = DaxueCrossGreen;

        float mid = DaxueW / 2f;
        float poleX = DaxueCw0 - .2f - .65f;   // on the nose, just short of its flat end (the crosswalk side)
        foreach (var (island, s) in new[] { (0, 1), (0, -1), (1, -1), (1, 1) })
        {
            var (z0, z1) = DaxueIslands[island];
            bool eb = island == 0;                     // eastbound island (south half)
            bool far = eb ? s > 0 : s < 0;             // far side of the junction for this island's way
            float poleZ = (z0 + z1) / 2f;
            var p = SignalKit.Pole(k, tl.transform, $"Signal_{(eb ? "South" : "North")}{(s > 0 ? "East" : "West")}",
                                   new Vector3(s * poleX, RefugeIsland.NoseH, poleZ - mid));
            var faceMain = eb ? Vector3.left : Vector3.right;          // eastbound traffic comes from the west: heads look west
            if (far)
            {
                // a T top: an arm each way over the lanes either side of the island, a head over each lane
                float a = eb ? DaxueSignalLanes[0] : DaxueSignalLanes[2], b = eb ? DaxueSignalLanes[1] : DaxueSignalLanes[3];
                SignalKit.Arm(k, p, "Arm_0", Vector3.back, poleZ - a + .45f);
                SignalKit.Head(k, p, "SignalHead_0", SignalKit.Under(Vector3.back, poleZ - a), faceMain, "mainRoad");
                SignalKit.Arm(k, p, "Arm_1", Vector3.forward, b - poleZ + .45f);
                SignalKit.Head(k, p, "SignalHead_1", SignalKit.Under(Vector3.forward, b - poleZ), faceMain, "mainRoad");
            }
            else
            {
                // near side: a short arm over the middle lane (the island's inner side), one head
                var dir = eb ? Vector3.forward : Vector3.back;
                SignalKit.Arm(k, p, "Arm", dir, 2.5f);
                SignalKit.Head(k, p, "SignalHead_0", SignalKit.Under(dir, 2.05f), faceMain, "mainRoad");
            }
        }
        SignalKit.End(k);
        return ctrl;
    }

    // Adds (or replaces) only DaxueRoad_Sec1/TrafficLights in the existing prefab; nothing else in the prefab or the scene changes.
    [MenuItem("Tools/神農路/建立大學路口紅綠燈")]
    static void DaxueSignalsMenu()
    {
        try
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new Exception("請先離開 Play 模式再執行。");
            var root = PrefabUtility.LoadPrefabContents(PrefabPath);
            int heads;
            try
            {
                var daxue = root.transform.Find("DaxueRoad_Sec1") ?? throw new Exception(PrefabPath + " 裡找不到 DaxueRoad_Sec1，請先執行「建立圓環到三興路的街廓」。");
                foreach (Transform c in daxue.Cast<Transform>().ToList())
                    if (c.name == DaxueSignalGroup) Object.DestroyImmediate(c.gameObject);
                var ctrl = BuildDaxueSignals(daxue);
                heads = ctrl.GetComponentsInChildren<Transform>().Count(t => t.name.StartsWith("SignalHead"));
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath, out bool ok);
                if (!ok) throw new Exception("Prefab 存檔失敗：" + PrefabPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
            Debug.Log($"大學路口紅綠燈完成：4 支燈桿、{heads} 個燈頭（{PrefabPath} → DaxueRoad_Sec1/{DaxueSignalGroup}）。車流要重新執行 Tools → 交通 → 只更新路網。");
        }
        catch (Exception e) { EditorUtility.DisplayDialog("大學路口紅綠燈", e.Message, "OK"); throw; }
    }

    // A lane arrow in Daxue's frame, like the district roads' (DistrictRoadsBuilder.ArrowShape): shaft 3 m × 0.22 m and a
    // head 1.1 m long, 0.9 m across; a turn is a 45° branch off the shaft, or with no straight ahead the shaft bends 90°.
    // p is the arrow's base, d the way the traffic goes (x', z').
    static void LaneArrow(Transform g, Vector2 p, Vector2 d, bool S, bool L, bool R)
    {
        var t = Group("Arrow", g);
        var left = new Vector2(-d.y, d.x);
        Vector2 P(float side, float fwd) => p - left * side + d * fwd;   // side + = right
        void Bar(Vector2 a, Vector2 b)
        {
            var u = (b - a).normalized; var v = new Vector2(-u.y, u.x) * .11f;
            Prism("Arrow_Shaft", t, new List<Vector2> { a - v, b - v, b + v, a + v }, .025f, .035f, white, false);
        }
        void Head(Vector2 a, Vector2 dir, float k)
        {
            var nrm = new Vector2(-dir.y, dir.x);
            Prism("Arrow_Head", t, new List<Vector2> { a - nrm * .45f * k, a + nrm * .45f * k, a + dir * 1.1f * k }, .025f, .035f, white, false);
        }
        if (S)
        {
            Bar(P(0f, 0f), P(0f, 3f));
            Head(P(0f, 3f), d, 1f);
            foreach (var (on, side) in new[] { (L, -1f), (R, 1f) })
                if (on)
                {
                    Bar(P(0f, 1.3f), P(side * .78f, 2.08f));
                    Head(P(side * .78f, 2.08f), (d - left * side).normalized, .8f);
                }
        }
        else
        {
            Bar(P(0f, 0f), P(0f, 2.11f));
            foreach (var (on, side) in new[] { (L, -1f), (R, 1f) })
                if (on)
                {
                    Bar(P(0f, 2f), P(side * .9f, 2f));
                    Head(P(side * .9f, 2f), -left * side, .9f);
                }
        }
    }

    // Rebuilds only Daxue Rd's lane lines into the 1+2+1 layout inside the existing prefab: the old slow-lane lines, lane
    // dashes and stop lines (direct children Lane_Solid / Lane_Dash / Stop_* of DaxueRoad_Sec1) and any earlier Islands
    // go, the islands come in. Nothing else in the prefab or the scene changes.
    [MenuItem("Tools/神農路/重建大學路一段分隔島（1+2+1）")]
    static void IslandsMenu()
    {
        try
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new Exception("請先離開 Play 模式再執行。");
            LoadAssets();
            var root = PrefabUtility.LoadPrefabContents(PrefabPath);
            int n, removed = 0;
            try
            {
                var daxue = root.transform.Find("DaxueRoad_Sec1") ?? throw new Exception(PrefabPath + " 裡找不到 DaxueRoad_Sec1，請先執行「建立圓環到三興路的街廓」。");
                var oldMeshes = new List<Mesh>();
                foreach (Transform c in daxue.Cast<Transform>().ToList())
                    if (c.name == "Lane_Solid" || c.name == "Lane_Dash" || c.name == "Islands" || c.name == "Stop_Eastbound" || c.name == "Stop_Westbound")
                    {
                        oldMeshes.AddRange(c.GetComponentsInChildren<MeshFilter>(true).Select(f => f.sharedMesh)
                            .Where(m => m && AssetDatabase.GetAssetPath(m) == MeshPath));
                        Object.DestroyImmediate(c.gameObject);
                        removed++;
                    }
                meshes.Clear();
                n = BuildDaxueIslands(daxue);
                foreach (var m in oldMeshes.Distinct())
                {
                    AssetDatabase.RemoveObjectFromAsset(m);
                    Object.DestroyImmediate(m, true);
                }
                foreach (var m in meshes) AssetDatabase.AddObjectToAsset(m, MeshPath);
                AssetDatabase.SaveAssets();
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath, out bool ok);
                if (!ok) throw new Exception("Prefab 存檔失敗：" + PrefabPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); meshes.Clear(); }
            Debug.Log($"大學路一段改成 1+2+1：分隔島 {n} 段（含行人庇護島與行道樹），移除舊物件 {removed} 個（{PrefabPath} → DaxueRoad_Sec1/Islands）。之後請重新產生小地圖。");
        }
        catch (Exception e) { EditorUtility.DisplayDialog("大學路一段分隔島", e.Message, "OK"); throw; }
    }

    // Guide lines through the Daxue junction (路口導引線), as on the aerial: short white dashes along three curves that
    // carry the centre lines across the junction. West arm's centre line → the roundabout road's centre (left edge of the
    // eastbound left turn into campus), west arm's centre line → Shennong's centre line (left edge of the eastbound right
    // turn into Shennong), Shennong's centre line → east arm's centre line (left edge of the northbound right turn).
    // They are not lane lines, so they don't use the 4 m / 6 m lane dash.
    const string GuideGroup = "GuideLines";
    const float GuideDash = .5f, GuideGap = .5f, GuideWidth = .15f;

    static int BuildDaxueGuideLines(Transform daxue)
    {
        var g = Group(GuideGroup, daxue);
        // Shennong's centre line just past the crosswalk at its mouth, in Daxue's frame, and the direction "north" there
        float dz = MouthCw1 + .5f - DaxueSouth;
        var s = new Vector2(-dz * DaxueSin, dz * DaxueCos);
        var north = new Vector2(-DaxueSin, DaxueCos);
        float mid = DaxueW / 2f, edge = DaxueCw0 - .5f;
        Vector2 w = new Vector2(-edge, mid), e = new Vector2(edge, mid), r = new Vector2(0f, DaxueW);
        var placed = new List<Vector2>();
        GuideCurve(g, w, Vector2.right, r, Vector2.up, 8f, 8f, placed);
        GuideCurve(g, w, Vector2.right, s, -north, 9f, 9f, placed);   // shares its start with the first one: drawn once
        GuideCurve(g, s, north, e, Vector2.right, 9f, 7f, placed);
        return placed.Count;
    }

    // a cubic Bézier from p0 (heading t0) to p3 (arriving heading t3) in the parent's x–z plane, dashed from p0;
    // a dash whose middle lies on one already drawn is skipped
    static void GuideCurve(Transform g, Vector2 p0, Vector2 t0, Vector2 p3, Vector2 t3, float k0, float k3, List<Vector2> placed)
    {
        Vector2 p1 = p0 + t0.normalized * k0, p2 = p3 - t3.normalized * k3;
        const int N = 400;
        var pts = new Vector2[N + 1];
        var len = new float[N + 1];
        for (int i = 0; i <= N; i++)
        {
            float t = i / (float)N, u = 1f - t;
            pts[i] = u * u * u * p0 + 3f * u * u * t * p1 + 3f * u * t * t * p2 + t * t * t * p3;
            if (i > 0) len[i] = len[i - 1] + Vector2.Distance(pts[i - 1], pts[i]);
        }
        Vector2 At(float d)
        {
            int i = Array.BinarySearch(len, d);
            if (i >= 0) return pts[i];
            i = ~i;
            if (i <= 0) return pts[0];
            if (i > N) return pts[N];
            return Vector2.Lerp(pts[i - 1], pts[i], (d - len[i - 1]) / (len[i] - len[i - 1]));
        }
        for (float d = 0f; d + GuideDash <= len[N] + .01f; d += GuideDash + GuideGap)
        {
            Vector2 a = At(d), b = At(Mathf.Min(d + GuideDash, len[N])), m = (a + b) * .5f;
            if (placed.Any(q => (q - m).sqrMagnitude < .3f * .3f)) continue;
            placed.Add(m);
            Stripe(g, "Guide_Dash", a, b, GuideWidth, white);
        }
    }

    // a flat painted bar from a to b (parent's x–z plane), like the other markings: 1 cm thick at y .025–.035, no collider
    static int Stripe(Transform g, string name, Vector2 a, Vector2 b, float width, Material m)
    {
        var d = b - a;
        if (d.sqrMagnitude < .05f * .05f) return 0;
        var bar = GameObject.CreatePrimitive(PrimitiveType.Cube);
        bar.name = name;
        bar.transform.SetParent(g, false);
        var mid = (a + b) * .5f;
        bar.transform.localPosition = new Vector3(mid.x, .03f, mid.y);
        bar.transform.localRotation = Quaternion.LookRotation(new Vector3(d.x, 0f, d.y));
        bar.transform.localScale = new Vector3(width, .01f, d.magnitude);
        bar.GetComponent<Renderer>().sharedMaterial = m;
        Object.DestroyImmediate(bar.GetComponent<Collider>());
        return 1;
    }

    // ── markings on the roundabout (圓環標線), after the aerial ──
    // The roundabout runs one way, counter-clockwise: in on the east half of its road from Daxue Rd, round by the north,
    // out on the west half. The south part of the ring, between the island and Daxue Rd, is closed off by a yellow
    // channelising area (槽化線: outline + diagonal stripes) that splits the way in from the way out; its point faces the
    // guide line coming across the junction. Arrows on the ring and on both halves of its road show the direction.
    // Ring sizes are the gate area's (Garden_Loop_Road): the island's raised apron ends at r 11.55, the asphalt at r 16.52.
    const string RoundaboutGroup = "RoundaboutMarkings";
    const float RbApron = 11.55f, RbOuter = 16.52f;
    const float RbSplitAngle = 50f;   // the yellow area meets the apron this far either side of due south
    const float RbTip = .6f;          // its point stops this far past Daxue's north kerb (the guide line ends at the kerb)
    const float ChannelEdge = .15f, ChannelHatch = .3f, ChannelHatchStep = 1.5f;
    const float RbStopBack = .9f, RbStopW = .4f, RbOutKerb = -9.5f;   // stop line on the way out (see below)
    // the roundabout's centre in Daxue's frame: the gate-area design point (0, 148) after PlaceCampus (x' 0, z' ≈ 42.5)
    static Vector2 RbCentre => new Vector2(0f, DaxueW + 148f + GateShift - CampusKerb);

    static int BuildRoundaboutMarkings(Transform daxue)
    {
        var g = Group(RoundaboutGroup, daxue);
        int n = 0;
        Vector2 c = RbCentre;
        float rLine = RbApron + .15f, a = RbSplitAngle * Mathf.Deg2Rad;
        Vector2 OnRing(float t, float r) => c + new Vector2(Mathf.Sin(t), -Mathf.Cos(t)) * r;   // t from due south, + = east
        Vector2 tip = new Vector2(0f, DaxueW + RbTip), east = OnRing(a, rLine), west = OnRing(-a, rLine);

        // outline of the yellow area: two straight sides and an arc along the apron
        n += Stripe(g, "Channel_Edge", tip, east, ChannelEdge, yellow);
        n += Stripe(g, "Channel_Edge", tip, west, ChannelEdge, yellow);
        const int arc = 24;
        for (int i = 0; i < arc; i++)
        {
            float t0 = -a + 2f * a * i / arc, t1 = -a + 2f * a * (i + 1) / arc, over = .01f;   // overlap a little: no gaps
            n += Stripe(g, "Channel_Edge", OnRing(t0 - over, rLine), OnRing(t1 + over, rLine), ChannelEdge, yellow);
        }

        // diagonal stripes inside: the triangle (tip, east, west) minus the island's disc, kept clear of the outline
        var tri = new[] { tip, east, west };
        Vector2 dir = new Vector2(1f, 1f).normalized, nrm = new Vector2(1f, -1f).normalized;
        float oMin = tri.Min(p => Vector2.Dot(p, nrm)), oMax = tri.Max(p => Vector2.Dot(p, nrm));
        for (float o = oMin + ChannelHatchStep * .5f; o < oMax; o += ChannelHatchStep)
        {
            Vector2 o2 = nrm * o;
            float lo = float.NegativeInfinity, hi = float.PositiveInfinity;
            for (int k = 0; k < 3; k++)
            {
                Vector2 p = tri[k], q = tri[(k + 1) % 3], r = tri[(k + 2) % 3], e = q - p;
                float side = Mathf.Sign(Cross(e, r - p)), f0 = Cross(e, o2 - p) * side, f1 = Cross(e, dir) * side;
                // inside where f0 + t f1 >= 0 (shrunk by the outline's half width plus a gap)
                float need = (ChannelEdge * .5f + .1f) * e.magnitude;
                if (Mathf.Abs(f1) < 1e-6f) { if (f0 < need) { lo = 1f; hi = 0f; } continue; }
                float t = (need - f0) / f1;
                if (f1 > 0f) lo = Mathf.Max(lo, t); else hi = Mathf.Min(hi, t);
            }
            if (hi - lo < .3f) continue;
            // cut out the island's disc (plus the outline and a gap)
            float rr = rLine + ChannelEdge * .5f + .1f;
            Vector2 w = o2 - c;
            float bq = Vector2.Dot(w, dir), cq = w.sqrMagnitude - rr * rr, disc = bq * bq - cq;
            var pieces = new List<(float, float)>();
            if (disc <= 0f) pieces.Add((lo, hi));
            else
            {
                float s0 = -bq - Mathf.Sqrt(disc), s1 = -bq + Mathf.Sqrt(disc);
                if (s0 > lo) pieces.Add((lo, Mathf.Min(hi, s0)));
                if (s1 < hi) pieces.Add((Mathf.Max(lo, s1), hi));
            }
            foreach (var (p0, p1) in pieces)
                if (p1 - p0 >= .3f) n += Stripe(g, "Channel_Hatch", o2 + dir * p0, o2 + dir * p1, ChannelHatch, yellow);
        }

        // direction arrows: on the ring east, north and west (counter-clockwise), and on the ways in and out
        float rMid = (RbApron + RbOuter) * .5f;
        foreach (float deg in new[] { 0f, 90f, 180f })
        {
            float t = deg * Mathf.Deg2Rad;   // from east, counter-clockwise
            Arrow(g, c + new Vector2(Mathf.Cos(t), Mathf.Sin(t)) * rMid, new Vector2(-Mathf.Sin(t), Mathf.Cos(t)));
            n++;
        }
        Arrow(g, new Vector2(7f, DaxueW + 4.5f), Vector2.up);
        Arrow(g, new Vector2(-7f, DaxueW + 4.5f), Vector2.down);

        // stop line on the way out (west half), where it meets Daxue Rd: 0.4 m wide, 0.9 m back from the kerb line
        // (NPC traffic waits there: the out lane in TrafficBuilder ends at z' 23), from the road's west kerb
        // (x' -9.5) to just clear of the yellow area's west side
        float sNear = DaxueW + RbStopBack, sFar = sNear + RbStopW;
        float edgeX = Mathf.Lerp(tip.x, west.x, (sFar - tip.y) / (west.y - tip.y)) - ChannelEdge * .5f - .25f;
        n += Stripe(g, "Stop_Line_Out", new Vector2(RbOutKerb + .15f, (sNear + sFar) * .5f), new Vector2(edgeX, (sNear + sFar) * .5f), RbStopW, white);
        return n + 2;
    }

    static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

    // a straight-ahead arrow 3.1 m long (shaft 2 m, head 1.1 m, 0.9 m across) centred on p, pointing along dir
    static void Arrow(Transform g, Vector2 p, Vector2 dir)
    {
        var t = Group("Arrow", g);
        t.localPosition = new Vector3(p.x, 0f, p.y);
        t.localRotation = Quaternion.LookRotation(new Vector3(dir.x, 0f, dir.y));
        Stripe(t, "Shaft", new Vector2(0f, -1.55f), new Vector2(0f, .5f), .2f, white);
        Prism("Head", t, new List<Vector2> { new Vector2(-.45f, .45f), new Vector2(.45f, .45f), new Vector2(0f, 1.55f) },
              .025f, .035f, white, false);
    }

    // 4 m dashes with 6 m gaps from `near` (the junction end) out to `far`
    static IEnumerable<(float lo, float hi)> DashRun(float near, float far)
    {
        for (float a = near; a + DashLen <= far + .01f; a += DashLen + DashGap) yield return (a, a + DashLen);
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
            var busy = Junctions.Where(j => Applies(j, s) || j.Crossing).Select(j => (lo: j.Z - j.Sw - 6f, hi: j.Z + j.Sw + 6f)).ToList();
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
        var medianBusy = Junctions.Where(j => j.Full || j.Crossing).Select(j => (lo: j.Z - j.Sw - 7f, hi: j.Z + j.Sw + 7f)).ToList();
        bool MedianFree(float z) => !medianBusy.Any(b => z > b.lo && z < b.hi);
        foreach (float z in Every(5f, 10f))
            if (MedianFree(z)) Place(treePf, g, new Vector3(0f, .2f, z), Rand(0f, 360f), Rand(.8f, 1.05f));
        foreach (float z in Every(20f, 30f))
            if (MedianFree(z)) Place(medianLightPf, g, new Vector3(0f, .2f, z), 0f, 1f);
    }

    static void BuildParkParkingBays(Transform south)
    {
        // Each recess holds two parallel spaces. The mid-block crossing separates the
        // northern pair from the two southern pairs, which have a planting island between them.
        var gaps = new[] { (lo: -172.5f, hi: -158.5f), (lo: -152.5f, hi: -138.5f), (lo: -116f, hi: -102f) };
        var strips = south.Cast<Transform>()
            .Where(t => t.name == "Gutter" || t.name == "Curb_Road" || t.name == "Sidewalk_Inner")
            .ToArray();
        foreach (var strip in strips)
        {
            var bounds = WorldBounds(strip);
            var parts = Subtract(bounds.min.z, bounds.max.z, gaps);
            if (parts.Count == 1 && parts[0] == (bounds.min.z, bounds.max.z)) continue;

            bool slab = strip.name == "Sidewalk_Inner";
            var originalMesh = strip.GetComponent<MeshFilter>().sharedMesh;
            for (int i = parts.Count - 1; i >= 0; i--)
            {
                var piece = i == 0 ? strip : Object.Instantiate(strip.gameObject, south).transform;
                piece.name = strip.name;
                Resize(piece, bounds, parts[i], !slab);
                if (slab) meshes.Add(piece.GetComponent<MeshFilter>().sharedMesh);
            }
            if (parts.Count == 0) Object.DestroyImmediate(strip.gameObject);
            if (slab && meshes.Remove(originalMesh)) Object.DestroyImmediate(originalMesh);
        }

        foreach (var fixture in south.Cast<Transform>()
                     .Where(t => t.name == treePf.name || t.name == "TreePit" || t.name == planterLampPf.name))
        {
            var position = fixture.localPosition;
            if (Mathf.Abs(position.x - Mathf.Sign(position.x) * 11.6f) < .01f &&
                gaps.Any(gap => position.z + .6f > gap.lo && position.z - .6f < gap.hi))
            {
                position.x = Mathf.Sign(position.x) * 13.45f;
                fixture.localPosition = position;
            }
        }

        var parking = Group("Park_ParkingBays", south);
        foreach (int s in new[] { -1, 1 })
        foreach (var (lo, hi) in gaps)
        {
            Box("ParkingPad", parking, s * 9.8f, s * 12.5f, 0f, .02f, lo, hi, asphalt);
            Slab("Sidewalk_Back", parking, s * 12.5f, s * 12.75f, 0f, .15f, lo, hi, sidewalk);
            Box("Curb_Back", parking, s * 12.25f, s * 12.5f, 0f, .16f, lo, hi, curb);
            Box("Curb_Return", parking, s * 10.25f, s * 12.25f, 0f, .16f, lo, lo + .25f, curb);
            Box("Curb_Return", parking, s * 10.25f, s * 12.25f, 0f, .16f, hi - .25f, hi, curb);
            Box("Parking_Line", parking, s * 10.05f, s * 10.15f, .025f, .035f, lo + .4f, hi - .4f, white, false);
            Box("Parking_Line", parking, s * 10.15f, s * 12.2f, .025f, .035f, lo + .4f, lo + .5f, white, false);
            float middle = (lo + hi) * .5f;
            Box("Parking_Line", parking, s * 10.15f, s * 12.2f, .025f, .035f, middle - .05f, middle + .05f, white, false);
            Box("Parking_Line", parking, s * 10.15f, s * 12.2f, .025f, .035f, hi - .5f, hi - .4f, white, false);
        }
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
        float z = j.Z, hw = j.Hw, sw = j.Sw, end = 10.25f + CrossLen;
        foreach (int s in new[] { -1, 1 })
        {
            if (!Applies(j, s)) continue;
            float aw = j.NoSidewalk ? hw + 3.25f : hw;
            Box("Asphalt_Cross", g, s * 9.8f, s * end, 0f, .02f, z - aw, z + aw, asphalt);
            foreach (int n in new[] { -1, 1 })   // n = +1 north edge of the side street, -1 south edge
            {
                if (j.NoSidewalk)
                {
                    // the main road's sidewalk stops square at the side street's asphalt edge, with a kerb across its end
                    Box("Curb_Cross", g, s * 10.5f, s * 16.5f, 0f, .16f, z + n * sw, z + n * (sw + .25f), curb);
                }
                else
                {
                    Box("Curb_Cross", g, s * 10.5f, s * end, 0f, .16f, z + n * hw, z + n * (hw + .25f), curb);
                    Slab("Sidewalk_Cross", g, s * 16.5f, s * end, 0f, .15f, z + n * (hw + .25f), z + n * (hw + 3.25f), sidewalk);
                }
                Slab("CornerLanding", g, s * 10.5f, s * 12.75f, 0f, .15f, z + n * (sw + .25f), z + n * (hw + 5f), sidewalk);
                Box("Tactile", g, s * 11.3f, s * 15f, .15f, .16f, z + n * (sw + .3f), z + n * (sw + .9f), tactile, false);
                if (j.Full) Box("Tactile", g, s * 10.6f, s * 11.2f, .15f, .16f, z + n * (sw + .5f), z + n * (sw + 4.5f), tactile, false);   // ends of the crosswalk across the main road
                Box("Cross_Edge", g, s * 15.3f, s * end, .025f, .035f, z + n * (hw - .375f), z + n * (hw - .225f), white, false);
                Box("Cross_Center", g, s * 16.6f, s * end, .025f, .035f, z + n * .08f, z + n * .23f, yellow, false);
                if (hw >= 6f)   // lane lines: 4 m dash, 6 m gap (Taiwan standard, same as the main road)
                    for (float x = 16.4f; x + DashLen <= end; x += DashLen + DashGap)
                        Box("Cross_Dash", g, s * x, s * (x + DashLen), .025f, .035f, z + n * (hw / 2f - .075f), z + n * (hw / 2f + .075f), white, false);
            }
            // traffic keeps right: the east arm's inbound (westbound) half is the north half, and vice versa
            Box("Stop_Cross", g, s * 16f, s * 16.4f, .025f, .035f, z + s * .15f, z + s * (hw - .22f), white, false);
            int bars = Mathf.FloorToInt(2f * (sw - .6f) / .85f) + 1;   // reaches the sidewalks (over the asphalt apron, if any)
            float first = z - (bars - 1) * .85f / 2f;
            for (int i = 0; i < bars; i++)
                Box("Crosswalk_Bar", g, s * 11f, s * 15f, .025f, .035f, first + i * .85f - .225f, first + i * .85f + .225f, white, false);
            Place(streetLightPf, g, new Vector3(s * 34f, j.NoSidewalk ? .02f : .15f, z - (hw + 1.05f)), 0f, 1f);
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

        // markings across the main road: copies of the original junction's, moved to this one (crosswalk sw + .5 .. sw + 4.5)
        float d = sw - 4f;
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
            var src = FindTemplate("/StreetFurniture/TrafficLights");
            var tl = Object.Instantiate(src, g);
            tl.name = "TrafficLights";
            tl.SetActive(true);
            tl.transform.position = new Vector3(0f, 0f, z);
            BuildJunctionSignals(tl.transform, j);
        }
    }

    // Junctions B, C and S after the street view photos (Google 2024/2: 129 神農路 for the median, 302 公園路 for the
    // kerbside poles); parts from SignalKit. Rebuilds everything under the junction's TrafficLights (the controller keeps
    // its timing and lens materials).
    //   Median noses (MedianSignals): a pole on each nose with a T top. The long arm reaches over the lanes on the pole's
    //   own side of the junction, one head over their middle facing the traffic coming up to it (north nose → southbound
    //   lanes, facing north: the photo); the short arm over the other lanes carries one head facing the other way (far
    //   side for that traffic). A head on the pole for the side street (north nose faces east, for the westbound traffic;
    //   south nose faces west, for the eastbound), and a control cabinet on a yellow-and-black base behind the pole.
    //   Side street (kerbside poles): the pole bends into one long arm over the side street's lanes, a head at its tip with
    //   lights on both faces (both ways of the side street). Two poles, on the south-east and north-west corners.
    //   CornerSignals (C): a pole on each of the four corners instead, beside both crosswalks: south-east / north-west arm
    //   over the side street as above, north-east / south-west arm over the main road's lanes leaving the junction (heads
    //   facing the main road's traffic, both faces); on every pole two pedestrian heads, one facing across each crosswalk.
    static void BuildJunctionSignals(Transform tl, Junction j)
    {
        foreach (Transform c in tl.Cast<Transform>().ToList()) Object.DestroyImmediate(c.gameObject);
        var k = SignalKit.Begin(tl.GetComponent<TrafficLightController>());
        float sw = j.Sw, hw = j.Hw;
        Transform KerbPole(string name, Vector3 pos, Vector3 armDir, float armLen, Vector3 face, string group)
        {
            var p = SignalKit.Pole(k, tl, name, pos);
            SignalKit.Arm(k, p, "Arm", armDir, armLen);
            SignalKit.Head(k, p, "SignalHead_0", SignalKit.Under(armDir, armLen - .45f), face, group, group);
            return p;
        }
        if (j.MedianSignals)
        {
            float nose = sw + 5.5f + .6f;                  // on the median nose, just past the crosswalk and stop line
            foreach (int n in new[] { 1, -1 })            // 1: north nose
            {
                var p = SignalKit.Pole(k, tl, n > 0 ? "Signal_NorthNose" : "Signal_SouthNose", new Vector3(0f, .2f, n * nose));
                Vector3 face = new Vector3(0f, 0f, n), longDir = new Vector3(-n, 0f, 0f);
                SignalKit.Arm(k, p, "Arm_Long", longDir, 5.75f);
                SignalKit.Head(k, p, "SignalHead_0", SignalKit.Under(longDir, 5.25f), face, "mainRoad");   // over the lane line 5.25
                SignalKit.Arm(k, p, "Arm_Short", -longDir, 2.5f);
                SignalKit.Head(k, p, "SignalHead_Near", SignalKit.Under(-longDir, 2.05f), -face, "mainRoad");
                SignalKit.Cabinet(k, tl, new Vector3(0f, .2f, n * (nose + 1.7f)), Vector3.forward);
            }
        }
        else
        {
            // on the kerbs beside the far crosswalk, an arm over the lanes coming up to it
            foreach (int n in new[] { 1, -1 })
                KerbPole(n > 0 ? "Signal_Northbound" : "Signal_Southbound", new Vector3(n * 10.9f, .15f, n * (sw + 4.75f)),
                         new Vector3(-n, 0f, 0f), 6.4f, new Vector3(0f, 0f, -n), "mainRoad");
        }
        if (j.CornerSignals)
        {
            const float c = 11.1f;                         // on the corner, between the two crosswalks' ends
            foreach (var (sx, sz) in new[] { (1, 1), (1, -1), (-1, 1), (-1, -1) })
            {
                string name = $"Signal_{(sz > 0 ? "North" : "South")}{(sx > 0 ? "East" : "West")}";
                var pos = new Vector3(sx * c, .15f, sz * c);
                var p = sx == -sz
                    ? KerbPole(name, pos, new Vector3(0f, 0f, -sz), c - hw / 2f + .45f, new Vector3(-sx, 0f, 0f), "crossStreet")
                    : KerbPole(name, pos, new Vector3(-sx, 0f, 0f), c - 5.25f + .45f, new Vector3(0f, 0f, -sz), "mainRoad");
                SignalKit.PedHead(k, p, "PedHead_SideStreet", 2.75f, new Vector3(0f, 0f, -sz), "pedWithMain");
                SignalKit.PedHead(k, p, "PedHead_MainRoad", 2.75f, new Vector3(-sx, 0f, 0f), "pedWithCross");
            }
        }
        else
        {
            // no side street sidewalk: on the main road's sidewalk, just past the side street's asphalt
            float sx = j.NoSidewalk ? 16.1f : 17.3f, sz = j.NoSidewalk ? sw + .6f : hw + 1.5f;
            KerbPole("Signal_SouthEast", new Vector3(sx, .15f, -sz), Vector3.forward, sz - hw / 2f + .45f, Vector3.left, "crossStreet");
            KerbPole("Signal_NorthWest", new Vector3(-sx, .15f, sz), Vector3.back, sz - hw / 2f + .45f, Vector3.right, "crossStreet");
        }
        SignalKit.End(k);
    }

    // Rebuilds the signals of B, C, S and the 大學路口 in the existing prefab, and the parts of the StreetLight / MedianLight
    // prefabs; nothing else in the prefab or the scene changes.
    [MenuItem("Tools/神農路/重建紅綠燈與路燈（街景樣式）")]
    static void SignalsMenu()
    {
        try
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new Exception("請先離開 Play 模式再執行。");
            SignalKit.ResetMeshes();
            SignalKit.StyleMaterials();
            SignalKit.RebuildStreetLights();
            var root = PrefabUtility.LoadPrefabContents(PrefabPath);
            var done = new List<string>();
            try
            {
                foreach (var j in Junctions.Where(j => j.Lights))
                {
                    var tl = root.GetComponentsInChildren<Transform>(true)
                                 .FirstOrDefault(t => t.name == "TrafficLights" && t.parent && t.parent.name == "Junction_" + j.Name)
                             ?? throw new Exception($"{PrefabPath} 裡找不到 Junction_{j.Name}/TrafficLights。");
                    BuildJunctionSignals(tl, j);
                    done.Add(j.Name.Substring(0, 1));
                }
                var daxue = root.transform.Find("DaxueRoad_Sec1");
                if (daxue)
                {
                    foreach (Transform c in daxue.Cast<Transform>().ToList())
                        if (c.name == DaxueSignalGroup) Object.DestroyImmediate(c.gameObject);
                    BuildDaxueSignals(daxue);
                    done.Add("大學路口");
                }
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath, out bool ok);
                if (!ok) throw new Exception("Prefab 存檔失敗：" + PrefabPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
            Debug.Log($"紅綠燈與路燈完成：{string.Join("、", done)} 的紅綠燈（{PrefabPath}），路燈 Prefab（StreetLight、MedianLight）。車流要重新執行 Tools → 交通 → 只更新路網。");
        }
        catch (Exception e) { EditorUtility.DisplayDialog("紅綠燈與路燈", e.Message, "OK"); throw; }
    }

    static void Copy(string path, Transform parent, float dz, bool clipToRoad = true)
    {
        var src = FindTemplate(path);
        var c = Object.Instantiate(src, parent);
        c.name = src.name;
        c.SetActive(true);
        c.transform.position = src.transform.position + new Vector3(0f, 0f, dz);
        if (!clipToRoad) return;
        var b = WorldBounds(c.transform);
        if (b.max.z > NorthClip + .01f || b.min.z < RoadEnd - .01f) Object.DestroyImmediate(c);   // would hang off the road
    }

    // The original junction's markings and signals are the templates for every new junction. At the origin itself the
    // crosswalks across Shennong, its stop lines, arrows and signals are switched off (the median runs through, see
    // Origin), so the templates may be inactive: GameObject.Find would miss them.
    static GameObject FindTemplate(string path)
    {
        var parts = path.Trim('/').Split('/');
        var root = EditorSceneManager.GetActiveScene().GetRootGameObjects().FirstOrDefault(g => g.name == parts[0]);
        var t = root ? (parts.Length > 1 ? root.transform.Find(string.Join("/", parts.Skip(1))) : root.transform) : null;
        return t ? t.gameObject : throw new Exception("找不到 " + path);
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

    // ── convex polygons in the x–z plane (for pieces cut along the slanted Daxue Rd) ──

    static List<Vector2> Rect(float x0, float x1, float z0, float z1) =>
        new List<Vector2> { new Vector2(x0, z0), new Vector2(x1, z0), new Vector2(x1, z1), new Vector2(x0, z1) };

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

    // keeps the part of a world-space polygon south of Daxue Rd's local z' = zLocal
    // (z' = x sin + (z - DaxueSouth) cos; z' <= c  ⇔  -sin·x - cos·z >= -c - cos·DaxueSouth)
    static List<Vector2> BelowDaxue(List<Vector2> poly, float zLocal) =>
        Clip(poly, -DaxueSin, -DaxueCos, -zLocal - DaxueCos * DaxueSouth);

    // a convex polygon (parent's local x, z) extruded from y0 to y1; the top tiles like the sidewalks (1 tile = 1.2 m)
    static GameObject Prism(string name, Transform parent, List<Vector2> poly, float y0, float y1, Material m, bool collider = true)
    {
        if (poly.Count < 3) return null;
        var verts = new List<Vector3>(); var norms = new List<Vector3>(); var uvs = new List<Vector2>(); var tris = new List<int>();
        void Tri(int a, int b, int c, Vector3 n)
        {
            bool front = Vector3.Dot(Vector3.Cross(verts[b] - verts[a], verts[c] - verts[a]), n) > 0f;
            tris.AddRange(front ? new[] { a, b, c } : new[] { a, c, b });
        }
        int top = verts.Count;
        foreach (var p in poly) { verts.Add(new Vector3(p.x, y1, p.y)); norms.Add(Vector3.up); uvs.Add(p / Tile); }
        for (int i = 1; i + 1 < poly.Count; i++) Tri(top, top + i, top + i + 1, Vector3.up);
        var centre = poly.Aggregate(Vector2.zero, (s, p) => s + p) / poly.Count;
        float run = 0f;
        for (int i = 0; i < poly.Count; i++)
        {
            Vector2 p = poly[i], q = poly[(i + 1) % poly.Count];
            float len = Vector2.Distance(p, q);
            if (len < 1e-4f) continue;
            var e = (q - p) / len;
            var n2 = new Vector2(e.y, -e.x);
            if (Vector2.Dot(n2, (p + q) * .5f - centre) < 0f) n2 = -n2;
            var n = new Vector3(n2.x, 0f, n2.y);
            int k = verts.Count;
            verts.Add(new Vector3(p.x, y0, p.y)); verts.Add(new Vector3(q.x, y0, q.y));
            verts.Add(new Vector3(q.x, y1, q.y)); verts.Add(new Vector3(p.x, y1, p.y));
            for (int j = 0; j < 4; j++) norms.Add(n);
            uvs.Add(new Vector2(run / Tile, y0 / Tile)); uvs.Add(new Vector2((run + len) / Tile, y0 / Tile));
            uvs.Add(new Vector2((run + len) / Tile, y1 / Tile)); uvs.Add(new Vector2(run / Tile, y1 / Tile));
            run += len;
            Tri(k, k + 1, k + 2, n);
            Tri(k, k + 2, k + 3, n);
        }
        var mesh = new Mesh { name = name };
        mesh.SetVertices(verts); mesh.SetNormals(norms); mesh.SetUVs(0, uvs); mesh.SetTriangles(tris, 0);
        mesh.RecalculateBounds(); mesh.RecalculateTangents();
        meshes.Add(mesh);
        var g = new GameObject(name);
        g.transform.SetParent(parent, false);
        g.AddComponent<MeshFilter>().sharedMesh = mesh;
        g.AddComponent<MeshRenderer>().sharedMaterial = m;
        if (collider) g.AddComponent<MeshCollider>().sharedMesh = mesh;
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
