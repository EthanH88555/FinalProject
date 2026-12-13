using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TextCore.LowLevel;
using Object = UnityEngine.Object;

/// <summary>
/// The markings of the campus avenue: from the gate (north of the roundabout) over the lake bridge to the campus crossroad
/// and on to the avenue's end. The lake bridge has one traffic lane each way and bike lanes beside the footways.
/// The north approach has a southbound bus bay and a shelter on its boarding island. The avenue beyond the
/// campus crossroad is paved with brick from the intersection edge to its end.
/// Menu: Tools → 校園 → 重畫校園大道標線
///
/// The avenue was built by the CCU_Gate_Additions / CCU_CampusBridge generators (and several layers of fixes on top).
/// Nothing of theirs is rebuilt. The superseded painted lines, bike symbols and shelter are switched off while
/// the bicycle direction arrows, speed humps and gate hardware stay. The new markings and shelter are in
/// Assets/Prefabs/CampusAvenueMarkings.prefab (meshes in Assets/Road/Meshes/CampusAvenueMarkings_Meshes.asset), one instance
/// in the scene; running it again rebuilds the prefab.
///
/// The avenue's own frame: origin at the roundabout's centre (14.5, 189.9), `a` along the avenue (20° east of north),
/// `b` across it (+ = east). Drivable ±7.5 m, bike lanes 7.5–11.5 m on both sides (painted after a night photo by the
/// gate: see GateBikeLanes). The bridge over the lake is 1 m up:
/// the road climbs from a = 70 to 104, runs level to 200 and comes down by 232; the paint follows it.
/// </summary>
public static partial class CampusAvenueBuilder
{
    const string ScenePath = "Assets/Scenes/FirstPerson_CCU_Gate.unity";
    const string PrefabPath = "Assets/Prefabs/CampusAvenueMarkings.prefab";
    const string MeshPath = "Assets/Road/Meshes/CampusAvenueMarkings_Meshes.asset";
    const string InstanceName = "CampusAvenueMarkings";
    const string FontFile = "Assets/Fonts/NotoSansTC-Bold-Road.otf";          // subset: 公車專用慢停自行
    const string FontAssetPath = "Assets/Fonts/NotoSansTC-Bold-Road SDF.asset";
    const string RoadTextChars = "公車專用自行慢";                             // what the road text writes
    const string RedLinePath = "Assets/Materials/LineRed.mat";                 // made from LineWhite when missing

    static readonly Vector2 Origin = new Vector2(14.5f, 189.9f);
    static readonly float Sin = Mathf.Sin(20f * Mathf.Deg2Rad), Cos = Mathf.Cos(20f * Mathf.Deg2Rad);
    const float HalfRoad = 7.5f, BikeOuter = 11.5f, LaneOff = 3.75f;
    const float Start = 32f, End = 532.05f;              // guard booth island to the end of Main_Avenue_Extension
    const float DashLen = 4f, DashStep = 10f;

    // junctions and other places along the avenue (a)
    const float SideC = 48f, SideHw = 5.5f, SideEnd = -56f;              // side road to the west by the gate
    const float BridgeCw0 = 73.5f, BridgeCw1 = 76.5f;                    // crosswalk at the foot of the bridge
    const float XC = 341f, XHw = 9f, XArmEnd = 120f;                     // campus crossroad, arms out to |b| 120
    const float XCwS0 = 326.2f, XCwS1 = 329.2f, XArmCw0 = 16f, XArmCw1 = 19f;
    const float BusA0 = 219f, BusA1 = 258f;                              // southbound bus lane and boarding island
    const float BusSplit = -3.75f, BusTaperStart = 208f, BusTaperEnd = 227f;
    const float BusPlatformNear = -7.62f, BusPlatformFar = -9.50f, BusPlatformHeight = .15f;
    const float PavingStart = XC + XHw + .05f, PavingCenter = .02f;       // match the existing avenue mesh's frame
    const float BrickBollardA = 360.6f;

    // The bike lanes by the gate, from the roundabout to the stop line before the bridge crosswalk, painted after the
    // night photo Reference/BD1CE0B1-FCBA-48B4-A267-1E48C59D87DE_1_105_c.jpeg (2026-12-12): short white dashes
    // towards the traffic lanes (1 m paint, 0.5 m gap, as in the photo), a red line along the kerb, bicycle symbols
    // with an arrow, and 自行車專用 in the way in. North of it the solid line of the Street View photos stays.
    const float GateBikeA0 = 15f, GateBikeA1 = BridgeCw0 - 2.4f, GateRedA0 = 13f;
    const float GateBikeDash = 1f, GateBikeGap = .5f;
    const float BikeLaneC = (HalfRoad + BikeOuter) / 2f;
    static readonly float[] GateBikeSymbolsNorth = { 15f, 44f };            // where each arrow starts (a)
    static readonly float[] GateBikeSymbolsSouth = { 68.6f, 32f, 21f };
    const float GateBikeTextNear = 21f, GateBikeTextStep = 3.3f;           // 用 begins at a 21, 自 farthest

    // the old painted lines on the avenue (switched off, not deleted)
    static readonly HashSet<string> OldMarkings = new HashSet<string>
    {
        "Double_Yellow_Bridge", "Double_Yellow_Continuation", "White_Edge_Bridge", "Bridge_Entrance_Zebra",
        "Left_Cycle_White_Boundary", "Entry_Cycle_Boundary", "Cycle_Lane_Painted_Divider",
        "Cycle_Lane_White_Edge", "Cycle_White_Edge", "Avenue_Double_Yellow", "Main_Zebra_Crossing", "Side_Zebra_Crossing",
        "South_Approach_Stop_Line", "North_Approach_Stop_Line", "Campus_Avenue_Baked_2", "Campus_Avenue_Baked_3",
        "Two_Way_Centre_Line", "Road_Direction_Arrow",
    };

    static Material white, yellow, red;
    static TMP_FontAsset font;

    [MenuItem("Tools/校園/重畫校園大道標線")]
    static void Menu()
    {
        try { Debug.Log(Build()); }
        catch (Exception e) { EditorUtility.DisplayDialog("校園大道標線", e.Message, "OK"); throw; }
    }

    public static string Build()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new Exception("請先離開 Play 模式再執行。");
        var scene = EditorSceneManager.GetActiveScene();
        if (scene.path != ScenePath) throw new Exception("請先打開 " + ScenePath + " 再執行。");
        UpdatePrefab();

        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("重畫校園大道標線");
        int group = Undo.GetCurrentGroup();
        int off = SwitchOffOld(scene) + SwitchOffLegacyShelterAndBikeSymbols(scene) + SwitchOffEngineeringStrips(scene);
        var old = scene.GetRootGameObjects().FirstOrDefault(g => g.name == InstanceName);
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        bool needsInstance = !old || PrefabUtility.GetCorrespondingObjectFromSource(old) != prefab;
        if (needsInstance)
        {
            if (old) Undo.DestroyObjectImmediate(old);
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            Undo.RegisterCreatedObjectUndo(inst, "重畫校園大道標線");
        }
        Undo.CollapseUndoOperations(group);
        if (off > 0 || needsInstance)
        {
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }
        return $"校園大道配置完成（{PrefabPath}）；舊標線與工學院原本的分隔島停用 {off} 個物件。之後請重新產生小地圖。";
    }

    static void UpdatePrefab()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new Exception("請先離開 Play 模式再執行。");
        white = LoadMaterial("Assets/Materials/LineWhite.mat");
        yellow = LoadMaterial("Assets/Materials/LineYellow.mat");
        red = AssetDatabase.LoadAssetAtPath<Material>(RedLinePath);
        if (!red)
        {
            red = new Material(white) { name = "LineRed", color = new Color(.78f, .14f, .12f) };
            AssetDatabase.CreateAsset(red, RedLinePath);
        }
        font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontAssetPath);
        bool prepareFont = !font || !RoadTextChars.All(character => font.HasCharacter(character));
        if (prepareFont)
        {
            // refill the atlas with what it had plus the road text's characters (the subset must have them)
            var keep = font ? font.characterTable.Select(c => c.unicode).ToList() : new List<uint>();
            LoadFont();
            font.TryAddCharacters(keep.Concat(RoadTextChars.Select(c => (uint)c)).Distinct().ToArray(), out uint[] missing);
            if (missing != null && missing.Length > 0)
                Debug.LogWarning("路面字型子集缺字：" + string.Concat(missing.Select(u => char.ConvertFromUtf32((int)u))) + "（重新擷取 " + FontFile + "）");
        }

        bool existing = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        var root = existing ? PrefabUtility.LoadPrefabContents(PrefabPath) : new GameObject(InstanceName);
        try
        {
            var markings = new MB();
            Avenue(markings);
            Crossroad(markings);
            SideRoad(markings);
            SetMesh(root.transform, "標線", InstanceName, markings);
            BusLaneText(root.transform);
            GateBikeText(root.transform);
            BusIsland(root.transform);
            ArmIslands(root.transform);
            ArmHumps(root.transform);
            ArmSlowText(root.transform);
            EngineeringIslands(root.transform);
            EngineeringMarkings(root.transform);
            EngineeringParking(root.transform);
            CsieSidewalks(root.transform);
            BrickEntrance(root.transform);
            BikeDirectionArrows(root.transform);
            BusShelter(root.transform);
            AttachRoutePlanting(root.transform);
            AssetDatabase.SaveAssetIfDirty(AssetDatabase.LoadMainAssetAtPath(MeshPath));
            if (prepareFont) FreezeFont();
            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath, out bool saved);
            if (!saved) throw new Exception("Prefab 存檔失敗：" + PrefabPath);
        }
        finally
        {
            if (existing) PrefabUtility.UnloadPrefabContents(root);
            else Object.DestroyImmediate(root);
        }
    }

    // ───────────────────────── the avenue ─────────────────────────

    static void Avenue(MB mb)
    {
        const float paintEnd = XCwS0 - 1.6f;
        var cutAll = new List<(float, float)> { (BridgeCw0 - 2.4f, BridgeCw1 + 2.4f) };
        var cutWest = new List<(float, float)>(cutAll) { (SideC - SideHw, SideC + SideHw) };
        var cutCentre = new List<(float, float)>(cutAll) { (SideC - SideHw, SideC + SideHw) };   // turning into the side road

        // double yellow centre line
        foreach (int s in new[] { -1, 1 })
            foreach (var (lo, hi) in Subtract(Start, paintEnd, cutCentre)) Strip(mb, yellow, lo, hi, s * .08f, s * .23f);
        // solid white line along each bike lane north of the bridge crosswalk; by the gate see GateBikeLanes
        foreach (var (lo, hi) in Subtract(GateBikeA1, paintEnd, cutAll)) Strip(mb, white, lo, hi, HalfRoad - .15f, HalfRoad);
        foreach (var (lo, hi) in Subtract(GateBikeA1, paintEnd, cutWest.Append((BusTaperStart, BusTaperEnd + 5f))))
            Strip(mb, white, lo, hi, -HalfRoad, -HalfRoad + .15f);
        GateBikeLanes(mb);

        // The bridge and the north approach have a single traffic lane in each direction.
        foreach (int s in new[] { -1, 1 })
        {
            foreach (var (lo, hi) in Subtract(Start, BridgeCw1, s < 0 ? cutWest : cutAll))
                for (float d = lo + (s > 0 ? 1f : 3f); d + DashLen <= hi - 1f; d += DashStep)
                    Strip(mb, white, d, d + DashLen, s * LaneOff - .075f, s * LaneOff + .075f);
        }
        BusMarkings(mb);

        // crosswalk at the foot of the bridge (where the paths cross), stop lines 2 m before it
        Zebra(mb, BridgeCw0, BridgeCw1, -BikeOuter + .3f, BikeOuter - .3f);
        Strip(mb, white, BridgeCw0 - 2.4f, BridgeCw0 - 2f, .3f, HalfRoad - .15f);
        Strip(mb, white, BridgeCw1 + 2f, BridgeCw1 + 2.4f, -HalfRoad + .15f, -.3f);

        // the side road by the gate (to the west): northbound turns left from the inner lane, southbound right from the
        // outer one; the bike lane crosses its mouth
        Arrows(mb, Start + 1f, 1, straightIn: false, leftIn: true, straightOut: true, rightOut: false);
        Arrows(mb, SideC + SideHw + 8.6f, -1, straightIn: true, leftIn: false, straightOut: true, rightOut: true);
        BikeCrossing(mb, SideC - SideHw, SideC + SideHw, -HalfRoad - .25f, -BikeOuter + .25f, alongAvenue: true);

        // The main approach splits left and right at the campus crossroad.
        Strip(mb, white, XCwS0 - 1.6f, XCwS0 - 1.2f, .3f, HalfRoad - .15f);
        ArrowShape(mb, new Vector2(XCwS0 - 7.7f, HalfRoad / 2f), Vector2.right, false, true, true);
        SlowLines(mb, XCwS0 - 24f, .35f, HalfRoad - .2f);
    }

    static void BusMarkings(MB mb)
    {
        foreach (float offset in new[] { -.08f, .08f })
            Strip(mb, white, BusA0, BusA1, BusSplit + offset - .06f, BusSplit + offset + .06f);
        foreach (float a in new[] { BusA0, BusA1 })
            Strip(mb, white, a - .075f, a + .075f, -HalfRoad, BusSplit);
        for (float a = BusA1 + 3f; a < BusA1 + 24f; a += DashStep)
            Strip(mb, white, a, a + DashLen, BusSplit - .075f, BusSplit + .075f);

        // The west bike lane bends around the south end of the bus bay, below the bridge landing.
        const float tip = -7.425f, outer = BusPlatformFar - .15f, inner = -7.55f;
        SlantedLine(mb, new Vector2(BusTaperStart, tip), new Vector2(BusA0, outer), .12f);
        SlantedLine(mb, new Vector2(BusTaperStart, tip), new Vector2(BusA0, inner), .12f);
        SlantedLine(mb, new Vector2(BusA0, outer), new Vector2(BusTaperEnd, outer), .12f);
        SlantedLine(mb, new Vector2(BusTaperEnd, outer), new Vector2(BusTaperEnd + 5f, tip), .12f);
        Strip(mb, white, BusA0, BusTaperEnd + 5f, -HalfRoad, -HalfRoad + .12f);
        for (float a = BusTaperStart + 2f; a + .9f < BusA0; a += 1.25f)
        {
            float flank = Mathf.Lerp(tip, outer, Mathf.InverseLerp(BusTaperStart, BusA0, a + .2f));
            SlantedLine(mb, new Vector2(a + .2f, flank + .1f), new Vector2(a + .85f, inner + .06f), .1f);
        }
        SlowLines(mb, BusA1 + 8f, -HalfRoad + .2f, HalfRoad - .2f);
        SlowLines(mb, BusA0 - 3.6f, BusSplit + .2f, HalfRoad - .2f);
    }

    // The crossroad's two arms (west b < 0, east b > 0; the arm's own centre line is at a = XC): crosswalks across the
    // avenue and the arms; on the arms (laid out after the 2010 Street View photos, see CampusAvenueBuilder.CampusArms)
    // a yellow centre line between the two car lanes, a yellow no-parking line along each kerb, a crosswalk half way,
    // stop lines, arrows and bicycles in the slow lanes. The dividers, humps and 慢 are built in ArmIslands / ArmHumps /
    // ArmSlowText.
    static void Crossroad(MB mb)
    {
        Zebra(mb, XCwS0, XCwS1, -BikeOuter + .3f, BikeOuter - .3f);
        int bars = Mathf.FloorToInt((2f * XHw - 1.2f) / .85f) + 1;
        float first = XC - (bars - 1) * .85f / 2f;
        foreach (int s in new[] { -1, 1 })
        {
            // crosswalks across the arm, by the crossroad and half way: bars along b
            foreach (var (u0, u1) in new[] { (XArmCw0, XArmCw1), (MidCw - MidCwHalf, MidCw + MidCwHalf) })
                for (int i = 0; i < bars; i++)
                    Rect(mb, white, first + i * .85f - .225f, first + i * .85f + .225f, s * u0, s * u1);

            float near = XArmCw1 + 1.2f, far = XArmEnd - 1f;
            float paint0 = ArmHumps0 + HumpDepth + .4f;                          // after the hump by the crossroad
            var humpZone = new[] { (MidCw - MidHumpOut - .4f, MidCw + MidHumpOut + .4f) };
            // centre line: double yellow by the crossroad and the crossing, a dashed yellow line between
            var solid = new[] { (paint0, ArmSolidNear), (MidCw - ArmSolidMid, MidCw + ArmSolidMid) };
            foreach (var (lo, hi) in solid)
                foreach (var (p0, p1) in Subtract(lo, hi, humpZone))
                    foreach (int h in new[] { -1, 1 }) Rect(mb, yellow, XC + h * .08f, XC + h * .23f, s * p0, s * p1);
            foreach (var (lo, hi) in Subtract(paint0, far, solid))
                for (float d = lo + 1f; d + DashLen <= hi - 1f; d += DashStep)
                    Rect(mb, yellow, XC - .075f, XC + .075f, s * d, s * (d + DashLen));
            // yellow no-parking line along both kerbs (the slow lanes' outer edges)
            foreach (var (lo, hi) in Subtract(paint0, far, humpZone))
                foreach (int h in new[] { -1, 1 }) Rect(mb, yellow, XC + h * (XHw - .4f), XC + h * (XHw - .25f), s * lo, s * hi);

            // traffic coming in on the west arm drives east (+b) and keeps right: the south half (a < XC); the east arm
            // the north half. Stop line across the car lane and the slow lane (the dividers start after it).
            int half = s;
            Rect(mb, white, XC + half * .3f, XC + half * (XHw - .3f), s * (near - .4f), s * near);
            var dir = new Vector2(0f, -s);   // (a, b) of the direction of travel
            float u = ArmArrowBase;

            // after the 2010 Street View photos (Reference/, 2026/12/13 23:07–23:15): at the crossing half way a stop line
            // across each car lane before the hump (the islands stop well before it). The white X painted before them
            // at first was taken out again (2026/12/14, asked for).
            Rect(mb, white, XC - s * .15f, XC - s * (ArmIsle0 - .2f), s * (MidCw - MidCwHalf - .8f), s * (MidCw - MidCwHalf - .4f));
            Rect(mb, white, XC + s * .15f, XC + s * (ArmIsle0 - .2f), s * (MidCw + MidCwHalf + .4f), s * (MidCw + MidCwHalf + .8f));
            // north of the crossroad is the brick pedestrian avenue: cars go straight or towards the gate (right from
            // the west arm, left from the east arm); bicycles also into the brick avenue from the east arm (right)
            ArrowShape(mb, new Vector2(XC + half * ArmCarLaneC, s * u), dir, true, s > 0, s < 0);
            ArrowShape(mb, new Vector2(XC + half * ArmSlowLaneC, s * u), dir, true, false, true);

            // a bicycle with its arrow in each slow lane after every divider start (outbound: away from the crossroad)
            foreach (float u0 in ArmBikeOut) ArmBikeSymbol(mb, s, u0, s);
            foreach (float u0 in ArmBikeIn) ArmBikeSymbol(mb, s, u0, -s);
        }
    }

    // the arrows by the crossroad start here (u), behind 慢 before the hump
    const float ArmArrowBase = 35.4f;

    // the side road by the gate: double yellow, edge lines and a stop line where it meets the avenue
    static void SideRoad(MB mb)
    {
        float near = -BikeOuter - 1.4f, far = SideEnd + 1f;
        foreach (int h in new[] { -1, 1 }) Rect(mb, yellow, SideC + h * .08f, SideC + h * .23f, far, near);
        foreach (int h in new[] { -1, 1 }) Rect(mb, white, SideC + h * (SideHw - .375f), SideC + h * (SideHw - .225f), far, near);
        // traffic coming out drives east (+b), keeping right: the south half (a < SideC)
        Rect(mb, white, SideC - SideHw + .3f, SideC - .3f, near - .4f, near);
        ArrowShape(mb, new Vector2(SideC - SideHw / 2f, near - 2.4f - 4.1f), new Vector2(0f, 1f), false, true, true);
    }

    // Arrows for the two lanes of one direction (dir +1 = northbound, on the east half), base at a.
    static void Arrows(MB mb, float a, int dir, bool straightIn, bool leftIn, bool straightOut, bool rightOut)
    {
        var d = new Vector2(dir, 0f);
        ArrowShape(mb, new Vector2(a, dir * (LaneOff / 2f + .1f)), d, straightIn, leftIn, false);
        ArrowShape(mb, new Vector2(a, dir * (LaneOff * 1.5f - .1f)), d, straightOut, false, rightOut);
    }

    // zebra crosswalk across the avenue between a0 and a1, bars 0.45 m every 0.85 m
    static void Zebra(MB mb, float a0, float a1, float b0, float b1)
    {
        int bars = Mathf.FloorToInt((b1 - b0) / .85f) + 1;
        float first = (b0 + b1) / 2f - (bars - 1) * .85f / 2f;
        for (int i = 0; i < bars; i++) Strip(mb, white, a0, a1, first + i * .85f - .225f, first + i * .85f + .225f);
    }

    // bike crossing: two rows of 0.5 m squares, 0.5 m apart, from a0 to a1 at b0 and b1 (its two edges)
    static void BikeCrossing(MB mb, float a0, float a1, float b0, float b1, bool alongAvenue)
    {
        foreach (float b in new[] { b0, b1 })
            for (float a = a0 + .25f; a + .5f <= a1 - .25f + .01f; a += 1f)
                Rect(mb, white, a, a + .5f, b - .25f, b + .25f);
    }

    // ───────────────────────── the bike lanes by the gate ─────────────────────────

    // short white dashes between the traffic lanes and each bike lane, a red line along the kerb on the far side (gaps
    // at the side road's mouth, where the bike crossing is), and the bicycle symbols
    static void GateBikeLanes(MB mb)
    {
        foreach (int s in new[] { -1, 1 })
        {
            var gaps = s < 0 ? new[] { (SideC - SideHw, SideC + SideHw) } : new (float, float)[0];
            foreach (var (lo, hi) in Subtract(GateBikeA0, GateBikeA1, gaps))
                for (float a = lo; a + GateBikeDash <= hi + .01f; a += GateBikeDash + GateBikeGap)
                    Strip(mb, white, a, a + GateBikeDash, s * (HalfRoad - .15f), s * HalfRoad);
            foreach (var (lo, hi) in Subtract(GateRedA0, GateBikeA1, gaps))
                Strip(mb, red, lo, hi, s * (BikeOuter - .12f), s * BikeOuter);
        }
        foreach (float a in GateBikeSymbolsNorth) BikeSymbol(mb, a, 1);
        foreach (float a in GateBikeSymbolsSouth) BikeSymbol(mb, a, -1);
    }

    // An arrow and, 0.9 m after it, a bicycle drawn from the side and laid in the lane with its front wheel ahead and
    // its top to the rider's left (as painted at the gate). a0 = the arrow's start; dir +1 northbound in the east lane,
    // -1 southbound in the west lane. 4.6 m long in all.
    static void BikeSymbol(MB mb, float a0, int dir) => BikeSymbol(mb, new Vector2(a0, dir * BikeLaneC), new Vector2(dir, 0f));

    // the same from `start` (a, b: the arrow's start, in the middle of the lane) in the direction `forward` (a, b)
    static void BikeSymbol(MB mb, Vector2 start, Vector2 forward)
    {
        var left = new Vector2(forward.y, -forward.x);
        Vector2 At(float along, float side) => start + forward * along + left * side;
        void Line(Vector2 p, Vector2 q, float width)
        {
            var d = q - p;
            mb.Flat(white, OBox((p + q) / 2f, d.normalized, d.magnitude / 2f + width / 2f, width / 2f));
        }

        // arrow: 1.2 m stem, 0.75 m head (the same as the bridge's arrows)
        mb.Flat(white, OBox(At(.6f, 0f), forward, .6f, .0625f));
        mb.Flat(white, new List<Vector2> { At(1.05f, .43f), At(1.8f, 0f), At(1.05f, -.43f) });

        // bicycle in side view: x forward from its middle, y up from the ground; 1.9 m long, 1.1 m high
        Vector2 Q(float x, float y) => At(3.65f + x, y - .55f);
        foreach (float cx in new[] { -.58f, .58f })
        {
            const int n = 20;
            for (int i = 0; i < n; i++)
            {
                float t0 = i * Mathf.PI * 2f / n, t1 = (i + 1) * Mathf.PI * 2f / n;
                mb.Flat(white, new List<Vector2>
                {
                    Q(cx + .36f * Mathf.Cos(t0), .36f + .36f * Mathf.Sin(t0)), Q(cx + .36f * Mathf.Cos(t1), .36f + .36f * Mathf.Sin(t1)),
                    Q(cx + .27f * Mathf.Cos(t1), .36f + .27f * Mathf.Sin(t1)), Q(cx + .27f * Mathf.Cos(t0), .36f + .27f * Mathf.Sin(t0)),
                });
            }
        }
        Vector2 rear = Q(-.58f, .36f), front = Q(.58f, .36f), crank = Q(-.02f, .34f), seat = Q(-.24f, .92f), head = Q(.4f, .92f);
        Line(rear, crank, .08f);                     // chain stay
        Line(rear, seat, .08f);                      // seat stay
        Line(crank, seat, .08f);                     // seat tube
        Line(seat, head, .08f);                      // top tube
        Line(crank, head, .08f);                     // down tube
        Line(head, front, .08f);                     // fork
        Line(Q(-.4f, .99f), Q(-.1f, .99f), .08f);    // saddle
        Line(head, Q(.32f, 1.08f), .08f);            // stem
        Line(Q(.24f, 1.08f), Q(.46f, 1.08f), .08f);  // handlebar
    }

    // 自行車專用 in the east (way in) bike lane past the gate barrier, upright for riders going north and read from the
    // far end (自 farthest ahead, 用 nearest), like 公車專用. Each character 1.55 m wide, stretched to 2.6 m.
    static void GateBikeText(Transform root)
    {
        const string text = "自行車專用";
        var group = Child(root, "自行車專用_東側入口");
        for (int i = 0; i < text.Length; i++)
        {
            float a = GateBikeTextNear + 1.3f + (text.Length - 1 - i) * GateBikeTextStep;
            string character = text[i].ToString();
            var go = Child(group, character).gameObject;
            if (!go.TryGetComponent<TextMeshPro>(out var t)) t = go.AddComponent<TextMeshPro>();
            go.transform.SetPositionAndRotation(Point(a, BikeLaneC, .016f), Quaternion.Euler(90f, 20f, 0f));
            go.transform.localScale = new Vector3(1f, 1.67f, 1f);
            t.font = font;
            t.text = character;
            t.color = new Color(.95f, .95f, .93f);
            t.alignment = TextAlignmentOptions.Center;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.rectTransform.sizeDelta = new Vector2(2.2f, 1.55f);
            t.enableAutoSizing = true;
            t.fontSizeMin = 1f;
            t.fontSizeMax = 60f;
            t.ForceMeshUpdate();
            go.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
        }
    }

    static void BikeDirectionArrows(Transform root)
    {
        var arrows = new MB();
        // Replace the bridge generator's fourteen east-side symbols at their original spacing.
        for (float a = 86f; a <= 242f; a += 12f)
        {
            const float b = 9.5f;
            Strip(arrows, white, a - .85f, a + .35f, b - .0625f, b + .0625f);
            arrows.Flat(white, new List<Vector2>
            {
                new(a + .2f, b - .43f), new(a + .95f, b), new(a + .2f, b + .43f),
            });
        }
        SetMesh(root, "東側自行車道方向箭頭", "CampusBikeDirectionArrows", arrows);
        root.Find("東側自行車道方向箭頭").gameObject.SetActive(true);
    }

    // speed-reduction lines: five white lines across the lanes, 0.3 m wide, 0.9 m apart, starting at a
    static void SlowLines(MB mb, float a, float b0, float b1)
    {
        for (int i = 0; i < 5; i++)
        {
            float c = a + i * .9f;
            if (b0 < -.3f && b1 > .3f)
            {
                Strip(mb, white, c, c + .3f, b0, -.35f);
                Strip(mb, white, c, c + .3f, .35f, b1);
            }
            else Strip(mb, white, c, c + .3f, b0, b1);
        }
    }

    // the road arrow used everywhere else: shaft 3 m × 0.22 m, head 1.1 m × 0.9 m, a 45° branch for a turn, or the
    // shaft bending 90° when there is no straight ahead. p, d in (a, b).
    static void ArrowShape(MB mb, Vector2 p, Vector2 d, bool S, bool L, bool R)
    {
        // right of the direction of travel, in (a, b): a points north-ish, b east-ish, so right of +a is +b
        var right = new Vector2(-d.y, d.x);
        Vector2 P(float side, float fwd) => p + right * side + d * fwd;
        void Bar(Vector2 a, Vector2 b) => mb.Flat(white, OBox((a + b) / 2f, (b - a).normalized, (b - a).magnitude / 2f, .11f));
        void Head(Vector2 a, Vector2 dir, float k)
        {
            var n = new Vector2(-dir.y, dir.x);
            mb.Flat(white, new List<Vector2> { a - n * .45f * k, a + n * .45f * k, a + dir * 1.1f * k });
        }
        if (S)
        {
            Bar(P(0f, 0f), P(0f, 3f));
            Head(P(0f, 3f), d, 1f);
            foreach (var (on, side) in new[] { (L, -1f), (R, 1f) })
                if (on)
                {
                    Bar(P(0f, 1.3f), P(side * .78f, 2.08f));
                    Head(P(side * .78f, 2.08f), (d + right * side).normalized, .8f);
                }
        }
        else
        {
            Bar(P(0f, 0f), P(0f, 2.11f));
            foreach (var (on, side) in new[] { (L, -1f), (R, 1f) })
                if (on)
                {
                    Bar(P(0f, 2f), P(side * .9f, 2f));
                    Head(P(side * .9f, 2f), right * side, .9f);
                }
        }
    }

    // ───────────────────────── "公車專用" ─────────────────────────
    // Written in the southbound bus lane, upright for the drivers; read from the far end as on the real road
    // (公 farthest ahead, 用 nearest). Each character 1.8 m wide, stretched to 3 m along the road.

    static void BusLaneText(Transform root)
    {
        const string text = "公車專用";
        float b = (BusSplit - HalfRoad) / 2f;
        foreach (var (name, start) in new[] { ("公車專用", BusA0 + 4.5f), ("公車專用_北", BusA1 - 15.5f) })
        {
            var group = Child(root, name);
            for (int i = 0; i < text.Length; i++)
            {
                float a = start + i * 3.8f;   // 用 nearest the drivers coming from the north
                string character = text[i].ToString();
                var go = Child(group, character).gameObject;
                if (!go.TryGetComponent<TextMeshPro>(out var t)) t = go.AddComponent<TextMeshPro>();
                float rise = Surf(a - .5f) - Surf(a + .5f);
                float pitch = 90f - Mathf.Atan(rise) * Mathf.Rad2Deg;
                go.transform.SetPositionAndRotation(Point(a, b, .016f), Quaternion.Euler(pitch, 200f, 0f));
                go.transform.localScale = new Vector3(1f, 1.67f, 1f);
                t.font = font;
                t.text = character;
                t.color = new Color(.95f, .95f, .93f);
                t.alignment = TextAlignmentOptions.Center;
                t.textWrappingMode = TextWrappingModes.NoWrap;
                t.rectTransform.sizeDelta = new Vector2(2.4f, 1.8f);
                t.enableAutoSizing = true;
                t.fontSizeMin = 1f;
                t.fontSizeMax = 60f;
                t.ForceMeshUpdate();
                go.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            }
        }
    }

    static void BusIsland(Transform root)
    {
        var kerb = LoadMaterial("Assets/Materials/Curb.mat");
        var paving = LoadMaterial("Assets/CCU_Gate_Additions/EntranceRefit/Materials/Gray_Stone_Slabs.mat");
        var island = new MB();
        const float start = BusA0 + .16f, end = BusTaperEnd - .16f, chamfer = .20f;
        var outline = new List<Vector2>
        {
            new(start, BusPlatformFar + chamfer), new(start, BusPlatformNear - chamfer),
            new(start + chamfer, BusPlatformNear), new(end - chamfer, BusPlatformNear),
            new(end, BusPlatformNear - chamfer), new(end, BusPlatformFar + chamfer),
            new(end - chamfer, BusPlatformFar), new(start + chamfer, BusPlatformFar),
        };
        island.Flat(paving, outline, BusPlatformHeight);
        island.Wall(kerb, outline, BusPlatformHeight);
        SetMesh(root, "公車站導流島", "CampusBusIsland", island, collider: true);
    }

    static void BrickEntrance(Transform root)
    {
        const string materials = "Assets/CCU_Gate_Additions/EntranceRefit/Materials/";
        var brick = LoadMaterial(materials + "Terracotta_Pedestrian_Brick.mat");
        var dark = LoadMaterial(materials + "Dark_Gate_Metal.mat");
        var band = LoadMaterial("Assets/CCU_CampusBridge/Materials/Barrier_Yellow.mat");
        var paving = new MB();
        foreach (var (start, end, low, high) in new[]
        {
            (PavingStart, PavingStart + 1f, .001f, .04f),
            (PavingStart + 1f, End - 1f, .04f, .04f),
            (End - 1f, End, .04f, .001f),
        })
            paving.Flat(brick, new List<Vector2>
            {
                new(start, PavingCenter - BikeOuter), new(end, PavingCenter - BikeOuter),
                new(end, PavingCenter + BikeOuter), new(start, PavingCenter + BikeOuter),
            }, low, high);
        SetMesh(root, "路口北側紅磚鋪面", "CampusCrossroadBrickPaving", paving, collider: true);

        var row = Child(root, "路口北側短柱");
        const float radius = .14f;
        for (int i = 0; i < 11; i++)
        {
            float b = (i - 5) * 2.1f;
            var post = Cylinder(row, $"短柱_{i + 1:D2}", Point(BrickBollardA, b, .04f + .31f), radius, .62f, dark, collider: true);
            Cylinder(post, "反光帶", Point(BrickBollardA, b, .04f + .43f), radius + .005f, .11f, band, collider: false);
        }
    }

    static Transform Child(Transform parent, string name)
    {
        var child = parent.Find(name);
        if (child) return child;
        child = new GameObject(name).transform;
        child.SetParent(parent, false);
        return child;
    }

    static Transform Cylinder(Transform parent, string name, Vector3 center, float radius, float height, Material material, bool collider)
    {
        var piece = parent.Find(name);
        if (!piece)
        {
            piece = GameObject.CreatePrimitive(PrimitiveType.Cylinder).transform;
            piece.name = name;
            piece.SetParent(parent, true);
            if (!collider) Object.DestroyImmediate(piece.GetComponent<Collider>());
        }
        piece.SetPositionAndRotation(center, Quaternion.identity);
        var parentScale = parent.lossyScale;
        piece.localScale = new Vector3(radius * 2f / parentScale.x, height / (2f * parentScale.y), radius * 2f / parentScale.z);
        piece.GetComponent<MeshRenderer>().sharedMaterial = material;
        piece.gameObject.isStatic = true;
        return piece;
    }

    static Material LoadMaterial(string path) =>
        AssetDatabase.LoadAssetAtPath<Material>(path) ?? throw new Exception("找不到材質 " + path);

    static void LoadFont()
    {
        var src = AssetDatabase.LoadAssetAtPath<Font>(FontFile) ?? throw new Exception("找不到字型 " + FontFile);
        font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontAssetPath);
        if (!font)
        {
            font = TMP_FontAsset.CreateFontAsset(src, 64, 8, GlyphRenderMode.SDFAA, 512, 512, AtlasPopulationMode.Dynamic, false);
            font.name = "NotoSansTC-Bold-Road SDF";
            AssetDatabase.CreateAsset(font, FontAssetPath);
            font.atlasTextures[0].name = font.name + " Atlas";
            AssetDatabase.AddObjectToAsset(font.atlasTextures[0], font);
            font.material.name = font.name + " Material";
            AssetDatabase.AddObjectToAsset(font.material, font);
        }
        font.atlasPopulationMode = AtlasPopulationMode.Dynamic;
        font.ClearFontAssetData(false);
    }

    static void FreezeFont()
    {
        font.atlasPopulationMode = AtlasPopulationMode.Static;
        EditorUtility.SetDirty(font);
        if (font.atlasTextures.Length > 0) EditorUtility.SetDirty(font.atlasTextures[0]);
        AssetDatabase.SaveAssets();
    }

    // ───────────────────────── the old markings ─────────────────────────

    static int SwitchOffOld(UnityEngine.SceneManagement.Scene scene)
    {
        int n = 0;
        foreach (var rootName in new[] { "CCU_Gate_Additions", "CCU_CampusBridge_Additions" })
        {
            var root = scene.GetRootGameObjects().FirstOrDefault(g => g.name == rootName);
            if (!root) continue;
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                if (!OldMarkings.Contains(t.name) || !t.gameObject.activeSelf) continue;
                // only on the avenue and its crossroad (some names are used elsewhere too)
                var rs = t.GetComponentsInChildren<Renderer>(true);
                if (rs.Length == 0) continue;
                var c = rs.Aggregate(rs[0].bounds, (b, r) => { b.Encapsulate(r.bounds); return b; }).center;
                var (a, b2) = Local(new Vector2(c.x, c.z));
                if (a < 10f || a > End + 10f || Mathf.Abs(b2) > XArmEnd + 5f) continue;
                if (Mathf.Abs(b2) > BikeOuter + 1f && Mathf.Abs(a - XC) > 20f) continue;
                Undo.RecordObject(t.gameObject, "重畫校園大道標線");
                t.gameObject.SetActive(false);
                n++;
            }
        }
        return n;
    }

    static int SwitchOffLegacyShelterAndBikeSymbols(UnityEngine.SceneManagement.Scene scene)
    {
        int count = 0;
        foreach (var root in scene.GetRootGameObjects().Where(go => go.name is "CCU_Gate_Additions" or "CCU_CampusBridge_Additions"))
        {
            foreach (var item in root.GetComponentsInChildren<Transform>(true))
            {
                if (!item.gameObject.activeInHierarchy) continue;
                if (item.name is "Cycle_Symbol_Wheel" or "Cycle_Wheel_Inset" or "Cycle_Frame"
                    or "Southbound_Left_Cycle_Symbol" or "Painted_Cycle_Wheel" or "Painted_Cycle_Frame")
                {
                    var renderers = item.GetComponentsInChildren<Renderer>();
                    if (renderers.Length == 0) continue;
                    var bounds = renderers.Aggregate(renderers[0].bounds, (current, renderer) =>
                    {
                        current.Encapsulate(renderer.bounds);
                        return current;
                    });
                    var (a, b) = Local(new Vector2(bounds.center.x, bounds.center.z));
                    if (a < 10f || a > End || Mathf.Abs(b) < 8f || Mathf.Abs(b) > 11.5f) continue;
                }
                else if (item.name != "Bus_Stop_At_North_Plaza_Access" || root.name != "CCU_Gate_Additions") continue;

                Undo.RecordObject(item.gameObject, "更新候車亭與自行車標示");
                item.gameObject.SetActive(false);
                count++;
            }
        }
        return count;
    }

    // ───────────────────────── geometry ─────────────────────────

    static Vector2 World(float a, float b) => Origin + new Vector2(Sin, Cos) * a + new Vector2(Cos, -Sin) * b;
    static Vector3 Point(float a, float b, float offset)
    {
        var world = World(a, b);
        return new Vector3(world.x, Surf(a) + offset, world.y);
    }

    static (float a, float b) Local(Vector2 w)
    {
        var d = w - Origin;
        return (d.x * Sin + d.y * Cos, d.x * Cos - d.y * Sin);
    }

    // the road's top along the avenue (the bridge ramps are straight)
    static float Surf(float a)
    {
        if (a <= 70f) return .02f;
        if (a < 104f) return .02f + (a - 70f) / 34f;
        if (a <= 200f) return 1.02f;
        if (a < 232f) return 1.02f - (a - 200f) / 32f;
        return .02f;
    }
    static readonly float[] Breaks = { 70f, 104f, 200f, 232f };

    // a strip along the avenue from a0 to a1, b0..b1 across; split where the ramps bend so it lies on the road
    static void Strip(MB mb, Material m, float a0, float a1, float b0, float b1)
    {
        if (a1 - a0 < .01f) return;
        var cuts = new List<float> { a0 };
        cuts.AddRange(Breaks.Where(x => x > a0 + .01f && x < a1 - .01f));
        cuts.Add(a1);
        for (int i = 0; i + 1 < cuts.Count; i++) Rect(mb, m, cuts[i], cuts[i + 1], b0, b1);
    }

    static void Rect(MB mb, Material m, float a0, float a1, float b0, float b1) =>
        mb.Flat(m, new List<Vector2> { new Vector2(Mathf.Min(a0, a1), Mathf.Min(b0, b1)), new Vector2(Mathf.Max(a0, a1), Mathf.Min(b0, b1)),
                                       new Vector2(Mathf.Max(a0, a1), Mathf.Max(b0, b1)), new Vector2(Mathf.Min(a0, a1), Mathf.Max(b0, b1)) });

    static void SlantedLine(MB mb, Vector2 start, Vector2 end, float width)
    {
        var direction = (end - start).normalized;
        mb.Flat(white, OBox((start + end) / 2f, direction, Vector2.Distance(start, end) / 2f, width / 2f));
    }

    static List<Vector2> OBox(Vector2 c, Vector2 u, float hu, float hv)
    {
        var v = new Vector2(-u.y, u.x);
        return new List<Vector2> { c - u * hu - v * hv, c + u * hu - v * hv, c + u * hu + v * hv, c - u * hu + v * hv };
    }

    static List<(float, float)> Subtract(float lo, float hi, IEnumerable<(float, float)> gaps)
    {
        var parts = new List<(float, float)> { (lo, hi) };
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
        return parts.Where(p => p.Item2 - p.Item1 > .5f).ToList();
    }

    // Surfaces in avenue coordinates. Paint floats 1.2 cm above the underlying road.
    sealed class MB
    {
        readonly List<Vector3> v = new List<Vector3>();
        readonly List<Vector2> uv = new List<Vector2>();
        readonly List<(Material m, List<int> t)> subs = new List<(Material, List<int>)>();

        List<int> Triangles(Material material)
        {
            var triangles = subs.FirstOrDefault(s => s.m == material).t;
            if (triangles != null) return triangles;
            triangles = new List<int>();
            subs.Add((material, triangles));
            return triangles;
        }

        public static float SignedArea(List<Vector2> poly)
        {
            float area = 0f;
            for (int i = 0; i < poly.Count; i++)
            {
                var a = poly[i];
                var b = poly[(i + 1) % poly.Count];
                area += a.x * b.y - a.y * b.x;
            }
            return area;
        }

        void Vertex(Vector2 p, float offset)
        {
            v.Add(Point(p.x, p.y, offset));
            uv.Add(new Vector2(p.y, p.x));
        }

        public void Flat(Material material, List<Vector2> poly, float offset = .012f, float? endOffset = null)
        {
            if (poly.Count < 3) return;
            int first = v.Count;
            float start = endOffset.HasValue ? poly.Min(p => p.x) : 0f;
            float end = endOffset.HasValue ? poly.Max(p => p.x) : 0f;
            foreach (var p in poly)
                Vertex(p, endOffset.HasValue ? Mathf.Lerp(offset, endOffset.Value, Mathf.InverseLerp(start, end, p.x)) : offset);
            var triangles = Triangles(material);
            bool front = SignedArea(poly) > 0f;
            for (int i = 1; i + 1 < poly.Count; i++)
                triangles.AddRange(front ? new[] { first, first + i, first + i + 1 } : new[] { first, first + i + 1, first + i });
        }

        // a convex polygon whose points each have their own height above the road (a speed hump's slopes)
        public void Flat(Material material, List<Vector2> poly, Func<Vector2, float> height)
        {
            if (poly.Count < 3) return;
            int first = v.Count;
            foreach (var p in poly) Vertex(p, height(p));
            var triangles = Triangles(material);
            bool front = SignedArea(poly) > 0f;
            for (int i = 1; i + 1 < poly.Count; i++)
                triangles.AddRange(front ? new[] { first, first + i, first + i + 1 } : new[] { first, first + i + 1, first + i });
        }

        // one side of a wall from start to end, low to high; front as for an outline whose SignedArea is > 0
        public void WallPiece(Material material, Vector2 start, Vector2 end, float low, float high, bool front)
        {
            if (!front) (start, end) = (end, start);
            int first = v.Count;
            Vertex(start, low);
            Vertex(end, low);
            Vertex(end, high);
            Vertex(start, high);
            Triangles(material).AddRange(new[] { first, first + 1, first + 2, first, first + 2, first + 3 });
        }

        public void Wall(Material material, List<Vector2> outline, float height)
        {
            bool front = SignedArea(outline) > 0f;
            var triangles = Triangles(material);
            for (int i = 0; i < outline.Count; i++)
            {
                var start = outline[i];
                var end = outline[(i + 1) % outline.Count];
                if (!front) (start, end) = (end, start);
                int first = v.Count;
                Vertex(start, 0f);
                Vertex(end, 0f);
                Vertex(end, height);
                Vertex(start, height);
                triangles.AddRange(new[] { first, first + 1, first + 2, first, first + 2, first + 3 });
            }
        }

        public Mesh ToMesh(string name, out Material[] mats)
        {
            var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(v);
            mesh.SetUVs(0, uv);
            mesh.subMeshCount = subs.Count;
            for (int i = 0; i < subs.Count; i++) mesh.SetTriangles(subs[i].t, i);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            mats = subs.Select(s => s.m).ToArray();
            return mesh;
        }
    }

    static void SetMesh(Transform root, string objectName, string meshName, MB builder, bool collider = false)
    {
        var generated = builder.ToMesh(meshName, out var materials);
        var go = SetMesh(root, objectName, meshName, generated, materials, collider);
        if (!collider) go.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
    }

    // puts a generated mesh on root/objectName, kept in MeshPath under meshName (updated in place when it is there)
    static GameObject SetMesh(Transform root, string objectName, string meshName, Mesh generated, Material[] materials, bool collider)
    {
        var go = Child(root, objectName).gameObject;
        if (!go.TryGetComponent<MeshFilter>(out var filter)) filter = go.AddComponent<MeshFilter>();
        if (!go.TryGetComponent<MeshRenderer>(out var renderer)) renderer = go.AddComponent<MeshRenderer>();
        var collision = go.GetComponent<MeshCollider>();
        if (collider && !collision) collision = go.AddComponent<MeshCollider>();
        if (collision) collision.sharedMesh = null;

        var mesh = StoreMesh(meshName, generated, filter.sharedMesh);
        filter.sharedMesh = mesh;
        renderer.sharedMaterials = materials;
        renderer.shadowCastingMode = ShadowCastingMode.On;
        if (collision) collision.sharedMesh = mesh;
        go.isStatic = true;
        return go;
    }

    // the mesh asset named meshName in MeshPath (or `current`, when it is already one of them) made equal to `generated`
    static Mesh StoreMesh(string meshName, Mesh generated, Mesh current = null)
    {
        var container = AssetDatabase.LoadMainAssetAtPath(MeshPath);
        var mesh = current;
        if (!mesh && container)
            mesh = AssetDatabase.LoadAllAssetsAtPath(MeshPath).OfType<Mesh>().FirstOrDefault(asset => asset.name == meshName);
        if (!mesh)
        {
            mesh = generated;
            mesh.name = meshName;
            if (container) AssetDatabase.AddObjectToAsset(mesh, container);
            else AssetDatabase.CreateAsset(mesh, MeshPath);
        }
        else
        {
            if (AssetDatabase.GetAssetPath(mesh) != MeshPath)
                throw new Exception("無法更新其他資產的網格：" + mesh.name);
            mesh.Clear();
            mesh.indexFormat = generated.indexFormat;
            mesh.vertices = generated.vertices;
            mesh.uv = generated.uv;
            mesh.normals = generated.normals;
            mesh.subMeshCount = generated.subMeshCount;
            for (int i = 0; i < generated.subMeshCount; i++) mesh.SetTriangles(generated.GetTriangles(i), i);
            mesh.RecalculateBounds();
            mesh.UploadMeshData(false);
            Object.DestroyImmediate(generated);
        }
        EditorUtility.SetDirty(mesh);
        return mesh;
    }
}
