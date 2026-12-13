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
public static partial class ShennongRoadBuilder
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
    static readonly float NorthClip = OldNorth + GateShift;  // north end of the main road = where the gate area's own road starts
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
        public float CornerR;        // > 0: the corners are rounded with this kerb radius (see BuildRoundCorner)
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
                       NoSidewalk = true, MedianSignals = true,   // 公園路北 has no sidewalks (2026/12/6); signals on the median (street view)
                       CornerR = 6f },   // rounded corners (2026/12/10, like C and S; see RoundOriginAndBCornersMenu)
        new Junction { Name = "T_ParkCrosswalk", Z = -120f, Hw = 2f, Crossing = true },
        new Junction { Name = "C_ParkRdSouth_Korean", Z = -189.5f, Hw = 7f, West = true, East = true, Lights = true,
                       NoSidewalk = true, MedianSignals = true, CornerSignals = true,   // corner poles + pedestrian heads (2026/12/8)
                       CornerR = 6f },   // rounded corners (2026/12/9): as big as the 6 m sidewalk allows
        new Junction { Name = "S_Sanxing_HiLife", Z = -240.5f, Hw = 5f, West = true, East = true, Lights = true, MedianSignals = true,   // signals after street view (2026/12/7)
                       NoSidewalk = true,   // 三興路 has no sidewalks (2026/12/9, street view: the shops' aprons meet the road)
                       CornerR = 6f },   // rounded corners (2026/12/9): the right turns into 三興路 ran 0.5 m from the square kerbs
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
            F.Gutter => j.Sw + j.CornerR,      // rounded corner: the arc takes over CornerR before the side street
            F.Curb => j.Sw + j.CornerR,
            F.Walk => j.CornerR > 0f ? j.Sw + j.CornerR : j.Sw + .25f,
            F.Inner => j.CornerR > 0f ? j.Sw + j.CornerR : j.Hw + 5f,   // corner landing (or the round corner) fills the rest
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

    static readonly float[] DaxueSignalLanes = { 2.375f, 8.875f, 13.125f, 19.625f };   // z' of the lane centres: EB side, EB middle, WB middle, WB side

    // ───────────────────────── helpers ─────────────────────────

    static Transform Group(string name, Transform parent)
    {
        var g = new GameObject(name).transform;
        g.SetParent(parent, false);
        return g;
    }

    // Under the seam between 神農路's asphalt (a long mesh with no vertices along its edge here) and a side street's
    // Asphalt_Cross at |x| 9.8: the two meet exactly, but the long edge against the box's corners leaves hairline cracks
    // when drawn, and from above the green ground showed through them as two thin lines across the junction (2026/12/10).
    // A strip of asphalt 1 cm lower fills them; it is under both surfaces, so it never flickers against them.
    static void SeamFill(Transform g, int s, float z0, float z1) =>
        Box("Asphalt_SeamFill", g, s * 9.6f, s * 10f, 0f, .01f, z0, z1, asphalt, false);

    // Adds the seam strips (SeamFill) beside every Asphalt_Cross of the junctions in the existing prefab, without
    // rebuilding anything. Returns how many were added.
    public static int AddSeamFillsToPrefab()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new Exception("請先離開 Play 模式再執行。");
        LoadAssets();
        var root = PrefabUtility.LoadPrefabContents(PrefabPath);
        int n = 0;
        try
        {
            foreach (Transform j in root.transform)
            {
                if (!j.name.StartsWith("Junction_")) continue;
                foreach (Transform old in j.Cast<Transform>().Where(t => t.name == "Asphalt_SeamFill").ToList()) Object.DestroyImmediate(old.gameObject);
                foreach (Transform a in j.Cast<Transform>().Where(t => t.name == "Asphalt_Cross").ToList())
                {
                    var p = a.localPosition; var sc = a.localScale;
                    SeamFill(j, p.x > 0f ? 1 : -1, p.z - sc.z / 2f, p.z + sc.z / 2f);
                    n++;
                }
            }
            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath, out bool ok);
            if (!ok) throw new Exception("Prefab 存檔失敗：" + PrefabPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
        return n;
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
