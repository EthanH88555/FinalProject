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
/// and on to the avenue's end. Redrawn after Street View photos of the real avenue (2025-08):
/// double yellow centre line, two lanes each way (4/6 m dashes), a solid white line along the bike lanes, a bus lane at
/// the bus stop (double white line, "公車專用" written in the lane, transverse speed-reduction lines before it),
/// crosswalks / stop lines / arrows / bike crossings at the junctions.
/// Menu: Tools → 校園 → 重畫校園大道標線
///
/// The avenue was built by the CCU_Gate_Additions / CCU_CampusBridge generators (and several layers of fixes on top).
/// Nothing of theirs is rebuilt: the old painted lines on the avenue are only switched off (SetActive false, listed in
/// OldMarkings), the bike symbols, speed humps, bollards and the gate's stop line stay. The new markings are
/// Assets/Prefabs/CampusAvenueMarkings.prefab (meshes in Assets/Road/Meshes/CampusAvenueMarkings_Meshes.asset), one instance
/// in the scene; running it again rebuilds the prefab.
///
/// The avenue's own frame: origin at the roundabout's centre (14.5, 189.9), `a` along the avenue (20° east of north),
/// `b` across it (+ = east). Drivable ±7.5 m, bike lanes 7.5–11.5 m on both sides. The bridge over the lake is 1 m up:
/// the road climbs from a = 70 to 104, runs level to 200 and comes down by 232; the paint follows it.
/// </summary>
public static class CampusAvenueBuilder
{
    const string ScenePath = "Assets/Scenes/FirstPerson_CCU_Gate.unity";
    const string PrefabPath = "Assets/Prefabs/CampusAvenueMarkings.prefab";
    const string MeshPath = "Assets/Road/Meshes/CampusAvenueMarkings_Meshes.asset";
    const string InstanceName = "CampusAvenueMarkings";
    const string FontFile = "Assets/Fonts/NotoSansTC-Bold-Road.otf";          // subset: 公車專用慢停
    const string FontAssetPath = "Assets/Fonts/NotoSansTC-Bold-Road SDF.asset";

    static readonly Vector2 Origin = new Vector2(14.5f, 189.9f);
    static readonly float Sin = Mathf.Sin(20f * Mathf.Deg2Rad), Cos = Mathf.Cos(20f * Mathf.Deg2Rad);
    const float HalfRoad = 7.5f, BikeOuter = 11.5f, LaneOff = 3.75f;
    const float Start = 32f, End = 528f;                 // north of the guard booth's island … the avenue's end (532)
    const float DashLen = 4f, DashStep = 10f;

    // junctions and other places along the avenue (a)
    const float SideC = 48f, SideHw = 5.5f, SideEnd = -56f;              // side road to the west by the gate
    const float BridgeCw0 = 73.5f, BridgeCw1 = 76.5f;                    // crosswalk at the foot of the bridge
    const float XC = 341f, XHw = 9f, XArmEnd = 120f;                     // campus crossroad, arms out to |b| 120
    const float XCwS0 = 326.2f, XCwS1 = 329.2f, XCwN0 = 353.8f, XCwN1 = 356.8f, XArmCw0 = 16f, XArmCw1 = 19f;
    const float BusA0 = 218f, BusA1 = 248f;                              // southbound bus lane beside the shelter (227–239)

    // the old painted lines on the avenue (switched off, not deleted)
    static readonly HashSet<string> OldMarkings = new HashSet<string>
    {
        "Double_Yellow_Bridge", "Double_Yellow_Continuation", "White_Edge_Bridge", "Bridge_Entrance_Zebra",
        "Left_Cycle_White_Boundary", "Entry_Cycle_Boundary", "Cycle_Lane_Painted_Divider",
        "Cycle_Lane_White_Edge", "Cycle_White_Edge", "Avenue_Double_Yellow", "Main_Zebra_Crossing", "Side_Zebra_Crossing",
        "South_Approach_Stop_Line", "North_Approach_Stop_Line", "Campus_Avenue_Baked_2", "Campus_Avenue_Baked_3",
        "Two_Way_Centre_Line", "Road_Direction_Arrow",
    };

    static Material white, yellow;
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
        white = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/LineWhite.mat") ?? throw new Exception("找不到 LineWhite");
        yellow = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/LineYellow.mat") ?? throw new Exception("找不到 LineYellow");
        LoadFont();

        var root = new GameObject(InstanceName);
        var meshes = new List<Mesh>();
        try
        {
            var mb = new MB();
            Avenue(mb);
            Crossroad(mb);
            SideRoad(mb);
            var mesh = mb.ToMesh("CampusAvenueMarkings", out var mats);
            meshes.Add(mesh);
            var go = new GameObject("標線");
            go.transform.SetParent(root.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = mats;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            go.isStatic = true;
            BusLaneText(root.transform);
            FreezeFont();
            SavePrefab(root, meshes);
        }
        finally { Object.DestroyImmediate(root); }

        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("重畫校園大道標線");
        int group = Undo.GetCurrentGroup();
        int off = SwitchOffOld(scene);
        var old = scene.GetRootGameObjects().FirstOrDefault(g => g.name == InstanceName);
        if (old) Undo.DestroyObjectImmediate(old);
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath), scene);
        Undo.RegisterCreatedObjectUndo(inst, "重畫校園大道標線");
        Undo.CollapseUndoOperations(group);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        return $"校園大道標線完成（{PrefabPath}）；舊標線停用 {off} 個物件；場景已存檔。之後請重新產生小地圖。";
    }

    // ───────────────────────── the avenue ─────────────────────────

    static void Avenue(MB mb)
    {
        // where the lines along the avenue stop: crosswalks with their stop lines, the side road's mouth (west half only),
        // the crossroad
        var cutAll = new List<(float, float)> { (BridgeCw0 - 2.4f, BridgeCw1 + 2.4f), (XCwS0 - 1.6f, XCwN1 + 1.6f) };
        var cutWest = new List<(float, float)>(cutAll) { (SideC - SideHw, SideC + SideHw) };
        var cutCentre = new List<(float, float)>(cutAll) { (SideC - SideHw, SideC + SideHw) };   // turning into the side road

        // double yellow centre line
        foreach (int s in new[] { -1, 1 })
            foreach (var (lo, hi) in Subtract(Start, End, cutCentre)) Strip(mb, yellow, lo, hi, s * .08f, s * .23f);
        // solid white line along each bike lane
        foreach (var (lo, hi) in Subtract(Start, End, cutAll)) Strip(mb, white, lo, hi, HalfRoad - .15f, HalfRoad);
        foreach (var (lo, hi) in Subtract(Start, End, cutWest)) Strip(mb, white, lo, hi, -HalfRoad, -HalfRoad + .15f);
        // lane lines: 4 m dashes, 6 m gaps; the southbound one becomes a double solid line along the bus lane
        foreach (int s in new[] { -1, 1 })
        {
            var cut = new List<(float, float)>(s < 0 ? cutWest : cutAll);
            if (s < 0) cut.Add((BusA0, BusA1));
            foreach (var (lo, hi) in Subtract(Start, End, cut))
                for (float d = lo + (s > 0 ? 1f : 3f); d + DashLen <= hi - 1f; d += DashStep)
                    Strip(mb, white, d, d + DashLen, s * LaneOff - .075f, s * LaneOff + .075f);
        }
        foreach (float o in new[] { -3.67f, -3.83f }) Strip(mb, white, BusA0, BusA1, o - .06f, o + .06f);

        // crosswalk at the foot of the bridge (where the paths cross), stop lines 2 m before it
        Zebra(mb, BridgeCw0, BridgeCw1, -BikeOuter + .3f, BikeOuter - .3f);
        Strip(mb, white, BridgeCw0 - 2.4f, BridgeCw0 - 2f, .3f, HalfRoad - .15f);
        Strip(mb, white, BridgeCw1 + 2f, BridgeCw1 + 2.4f, -HalfRoad + .15f, -.3f);

        // the side road by the gate (to the west): northbound turns left from the inner lane, southbound right from the
        // outer one; the bike lane crosses its mouth
        Arrows(mb, Start + 1f, 1, straightIn: false, leftIn: true, straightOut: true, rightOut: false);
        Arrows(mb, SideC + SideHw + 8.6f, -1, straightIn: true, leftIn: false, straightOut: true, rightOut: true);
        BikeCrossing(mb, SideC - SideHw, SideC + SideHw, -HalfRoad - .25f, -BikeOuter + .25f, alongAvenue: true);

        // the crossroad: stop lines 1.4 m before the crosswalks, arrows behind them
        Strip(mb, white, XCwS0 - 1.6f, XCwS0 - 1.2f, .3f, HalfRoad - .15f);
        Strip(mb, white, XCwN1 + 1.2f, XCwN1 + 1.6f, -HalfRoad + .15f, -.3f);
        Arrows(mb, XCwS0 - 1.6f - 6.1f, 1, true, true, true, true);
        Arrows(mb, XCwN1 + 1.6f + 6.1f, -1, true, true, true, true);

        // the bus lane: "公車專用" (see BusLaneText) and speed-reduction lines across the road before the bus stop;
        // more before the crossroad, as in the photos
        SlowLines(mb, BusA1 + 3f, -HalfRoad + .2f, HalfRoad - .2f);
        SlowLines(mb, XCwS0 - 24f, .35f, HalfRoad - .2f);
        SlowLines(mb, XCwN1 + 20f, -HalfRoad + .2f, -.35f);
    }

    // The crossroad's two arms (west b < 0, east b > 0; the arm's own centre line is at a = XC): crosswalks across the
    // avenue and the arms, bike crossings where the bike lanes cross the arms, double yellow, lane and edge lines,
    // stop lines and arrows on the arms.
    static void Crossroad(MB mb)
    {
        Zebra(mb, XCwS0, XCwS1, -BikeOuter + .3f, BikeOuter - .3f);
        Zebra(mb, XCwN0, XCwN1, -BikeOuter + .3f, BikeOuter - .3f);
        foreach (int s in new[] { -1, 1 })
        {
            // crosswalk across the arm: bars along b
            int bars = Mathf.FloorToInt((2f * XHw - 1.2f) / .85f) + 1;
            float first = XC - (bars - 1) * .85f / 2f;
            for (int i = 0; i < bars; i++)
                Rect(mb, white, first + i * .85f - .225f, first + i * .85f + .225f, s * XArmCw0, s * XArmCw1);
            BikeCrossing(mb, XC - XHw, XC + XHw, s * (HalfRoad + .25f), s * (BikeOuter - .25f), alongAvenue: true);

            float near = XArmCw1 + 1.2f, far = XArmEnd - 1f;
            foreach (int h in new[] { -1, 1 }) Rect(mb, yellow, XC + h * .08f, XC + h * .23f, s * near, s * far);
            foreach (int h in new[] { -1, 1 }) Rect(mb, white, XC + h * (XHw - .375f), XC + h * (XHw - .225f), s * near, s * far);
            foreach (int h in new[] { -1, 1 })
                for (float d = near + 6f; d + DashLen <= far; d += DashStep)
                    Rect(mb, white, XC + h * XHw / 2f - .075f, XC + h * XHw / 2f + .075f, s * d, s * (d + DashLen));
            // traffic coming in on the west arm drives east (+b) and keeps right: the south half (a < XC); the east arm
            // the north half
            int half = s;
            Rect(mb, white, XC + half * .3f, XC + half * (XHw - .3f), s * (near - .4f), s * near);
            var dir = new Vector2(0f, -s);   // (a, b) of the direction of travel
            float u = near + 2f + 4.1f;
            ArrowShape(mb, new Vector2(XC + half * XHw / 4f, s * u), dir, true, true, false);
            ArrowShape(mb, new Vector2(XC + half * XHw * .75f, s * u), dir, true, false, true);
        }
    }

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
        var g = new GameObject("公車專用").transform;
        g.SetParent(root, false);
        const string text = "公車專用";
        float b = -(HalfRoad + LaneOff) / 2f - .05f;
        for (int i = 0; i < text.Length; i++)
        {
            float a = BusA1 - 3f - (text.Length - 1 - i) * 3.8f;   // 用 nearest the drivers coming from the north
            var go = new GameObject(text[i].ToString());
            go.transform.SetParent(g, false);
            var w = World(a, b);
            go.transform.position = new Vector3(w.x, Surf(a) + .016f, w.y);
            // lying flat, the top of the character pointing the way the traffic goes (south-south-west, -a)
            go.transform.rotation = Quaternion.Euler(90f, 200f, 0f);
            go.transform.localScale = new Vector3(1f, 1.67f, 1f);
            var t = go.AddComponent<TextMeshPro>();
            t.font = font;
            t.text = text[i].ToString();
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

    // ───────────────────────── geometry ─────────────────────────

    static Vector2 World(float a, float b) => Origin + new Vector2(Sin, Cos) * a + new Vector2(Cos, -Sin) * b;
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

    // Flat paint in the avenue's frame: (a, b) polygons, each vertex lifted onto the road (+1.2 cm), top face only.
    sealed class MB
    {
        readonly List<Vector3> v = new List<Vector3>();
        readonly List<(Material m, List<int> t)> subs = new List<(Material, List<int>)>();

        public void Flat(Material m, List<Vector2> poly)
        {
            if (poly.Count < 3) return;
            float area = 0f;
            for (int i = 0; i < poly.Count; i++) area += poly[i].x * poly[(i + 1) % poly.Count].y - poly[(i + 1) % poly.Count].x * poly[i].y;
            int i0 = v.Count;
            foreach (var p in poly)
            {
                var w = World(p.x, p.y);
                v.Add(new Vector3(w.x, Surf(p.x) + .012f, w.y));
            }
            var t = subs.FirstOrDefault(s => s.m == m).t;
            if (t == null) { t = new List<int>(); subs.Add((m, t)); }
            // (a, b) → world mirrors the winding (b points to the right of a), so a counter-clockwise (a, b) polygon
            // is clockwise seen from above, which is Unity's front face
            for (int i = 1; i + 1 < poly.Count; i++)
                if (area > 0f) t.AddRange(new[] { i0, i0 + i, i0 + i + 1 }); else t.AddRange(new[] { i0, i0 + i + 1, i0 + i });
        }

        public Mesh ToMesh(string name, out Material[] mats)
        {
            var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(v);
            mesh.subMeshCount = subs.Count;
            for (int i = 0; i < subs.Count; i++) mesh.SetTriangles(subs[i].t, i);
            mesh.SetNormals(Enumerable.Repeat(Vector3.up, v.Count).ToList());
            mesh.RecalculateBounds();
            mats = subs.Select(s => s.m).ToArray();
            return mesh;
        }
    }

    static void SavePrefab(GameObject root, List<Mesh> meshes)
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
