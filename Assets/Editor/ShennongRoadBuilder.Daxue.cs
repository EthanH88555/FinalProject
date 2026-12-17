using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

// ShennongRoadBuilder, part: Daxue Rd Sec. 1, its islands, signals, lane arrows, guide lines and the roundabout markings. Moved unchanged from ShennongRoadBuilder.cs.
public static partial class ShennongRoadBuilder
{
    // Daxue Rd Sec. 1 (大學路一段): a straight two-way road at DaxueAngle, Shennong Rd ending at its south side and the
    // roundabout's own road leaving its north side. A 1+2+1 road as on the aerial: each way a side lane by the kerb, an
    // island, and one lane of the middle road; double yellow in the middle. Crosswalks on either side of the junction, stop lines
    // 2 m before them, a bus bay on each side like the aerial (eastbound east of the junction, westbound west of it).
    static void BuildDaxueRoad(Transform root, System.Random rng)
    {
        var g = Group("DaxueRoad_Sec1", root);
        g.localPosition = new Vector3(0f, 0f, DaxueSouth);
        g.localRotation = DaxueRot;
        float L = DaxueLen, W = DaxueW, k = DaxueKerb, mid = W / 2f;
        Box("Asphalt", g, -L, L, 0f, .02f, .45f, W - .45f, asphalt);
        BuildDaxueSouthSide(g);   // gutter, kerb and sidewalk, from the rounded corners of Shennong's mouth out
        // north side: open for the roundabout's own road; along the campus plazas the plazas are the sidewalk
        Box("Asphalt_ToRoundabout", g, -9.8f, 9.8f, 0f, .02f, W - .45f, W + (CampusRoadStart - CampusKerb) + .1f, asphalt);
        foreach (int s in new[] { -1, 1 })
        {
            Box("Gutter", g, s * 9.75f, s * L, 0f, .02f, W - .5f, W, gutter);
            Box("Curb_Road", g, s * 9.8f, s * L, 0f, .16f, W, W + k, curb);
            // (the north sidewalk, its lamps and the trees along it are CampusFrontageBuilder's since 2026/12/10)
        }

        // markings. Eastbound = south half (travels +x'), its approach is the west arm; westbound = north half.
        float stopOut = DaxueStop + .4f;
        foreach (int s in new[] { -1, 1 })
        {
            foreach (float o in new[] { -.25f, .1f })
                Box("Center_Yellow", g, s * stopOut, s * L, .025f, .035f, mid + o, mid + o + .15f, yellow, false);
            // crosswalk bars run along the road, 0.45 m wide every 0.85 m across it
            for (float z = .6f; z + .45f <= W - .6f; z += .85f)
                Box("Crosswalk_Bar", g, s * DaxueCw0, s * DaxueCw1, .025f, .035f, z, z + .45f, white, false);
            // (the south side's tactile paving runs round the corner's arc: BuildDaxueMouthCorners)
            Box("Tactile", g, s * DaxueCw0, s * DaxueCw1, .15f, .16f, W + k + .3f, W + k + .9f, tactile, false);
        }
        BuildDaxueIslands(g);
        BuildDaxueMouthCorners(g);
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

        // trees and planter lamps on the south sidewalk, clear of the junction and its crosswalks (the north side is
        // CampusFrontageBuilder's: its random numbers are still drawn, so the south side stays as it was)
        float Rand(float a, float b) => a + (float)rng.NextDouble() * (b - a);
        foreach (int s in new[] { -1, 1 })
        {
            foreach (var (z, from) in new[] { (-k - 1.35f, 25f), (W + k + 1.35f, campusWalkStart + 3f) })
            {
                for (float x = 25f; x < L - 2f; x += 10f)
                {
                    if (x < from) continue;
                    if (z > W) { Rand(0f, 360f); Rand(.95f, 1.1f); continue; }
                    // west of the junction the south side is the park (廣場公園): no street trees on its sidewalk, they are
                    // planted in the park instead (小組 2026/12/11, ShennongShopsBuilder.BuildW4MovedTrees); lamps stay
                    if (s < 0) { Rand(0f, 360f); Rand(.95f, 1.1f); }
                    else
                    {
                        Place(treePf, g, new Vector3(s * x, .15f, z), Rand(0f, 360f), Rand(.95f, 1.1f));
                        Box("TreePit", g, s * (x - .6f), s * (x + .6f), .15f, .16f, z - .6f, z + .6f, soil, false);
                    }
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
    //   no heads on the poles themselves (taken off 2026/12/8, 小組決定). Shennong northbound and the roundabout's way out
    //   have their heads on two corner poles at Shennong's mouth (2026/12/10), and the three crosswalks pedestrian heads.
    // Parts from SignalKit (the street view style of B / C / S); only the controller comes from the template. Returns it.
    const string DaxueSignalGroup = "TrafficLights";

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

        // 2026/12/10 (小組): heads for 神農路北上 and the roundabout's way out too, on the two corners of 神農路's mouth just
        // past its crosswalk (z 137.5–141.5), like C's corner poles: the south-east pole's arm over the northbound lanes
        // (front facing south, for 神農路北上; back facing north, the far side for the way out of the roundabout), the
        // south-west pole's over the southbound lanes (front north for the way out, back south). Positions are worked out
        // in the world (神農路's frame) and turned into the group's frame (Daxue's, centred on the junction).
        Vector3 Loc(float x, float y, float z)
        {
            float dz = z - DaxueSouth;
            return new Vector3(x * DaxueCos - dz * DaxueSin, y, x * DaxueSin + dz * DaxueCos - mid);
        }
        Vector3 Dir(float x, float z) => new Vector3(x * DaxueCos - z * DaxueSin, 0f, x * DaxueSin + z * DaxueCos);
        const float mouthCwN = 141.5f, laneLine = 5.25f;
        // south-east: the corner is a 6 m arc from z 137.7, so the pole stands on the arc's sidewalk, 0.5 m inside the
        // kerb's back, 0.5 m past the crosswalk (clear of the walking line at x 13.4–13.6)
        float ox = KerbX + DaxueCornerE, oz = DaxueSouth + (-DaxueCornerE - ox * DaxueSin) / DaxueCos;
        float seZ = mouthCwN + .5f, seX = ox - Mathf.Sqrt(Mathf.Pow(DaxueCornerE - .5f, 2f) - Mathf.Pow(seZ - oz, 2f));
        float swX = -(KerbX + .65f), swZ = mouthCwN + .8f;   // the west kerb runs straight here (its arc starts at z 146.7)
        foreach (var (name, x, z) in new[] { ("Signal_MouthSouthEast", seX, seZ), ("Signal_MouthSouthWest", swX, swZ) })
        {
            int sx = x > 0f ? 1 : -1;
            var p = SignalKit.Pole(k, tl.transform, name, Loc(x, .15f, z));
            var armDir = Dir(-sx, 0f);
            float len = sx * x - laneLine + .45f;
            SignalKit.Arm(k, p, "Arm", armDir, len);
            var front = Dir(0f, sx > 0 ? -1f : 1f);   // SE: facing south (北上); SW: facing north (the way out)
            SignalKit.Head(k, p, "SignalHead_0", SignalKit.Under(armDir, len - .45f), front, "crossStreet", "crossStreet");
            // pedestrians: the crosswalk across 神農路 goes with 大學路's green
            SignalKit.PedHead(k, p, "PedHead_Shennong", 2.75f, Dir(-sx, 0f), "pedWithMain");
        }
        // pedestrian poles at both ends of the two crosswalks across 大學路 (they go while 大學路 is red), on the side away
        // from the junction: on the south sidewalk and on the gate plaza; each head faces across to the other end
        foreach (int s in new[] { -1, 1 })
            foreach (bool north in new[] { false, true })
            {
                var p = SignalKit.PedPole(k, tl.transform, $"PedSignal_{(s < 0 ? "West" : "East")}{(north ? "North" : "South")}",
                                          new Vector3(s * (DaxueCw1 + .8f), north ? .16f : .15f, (north ? DaxueW + 1f : -.9f) - mid));
                SignalKit.PedHead(k, p, "PedHead_Daxue", 2.5f, north ? Vector3.back : Vector3.forward, "pedWithCross");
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
            Debug.Log($"大學路口紅綠燈完成：6 支燈桿＋4 支行人號誌桿、{heads} 個燈頭（{PrefabPath} → DaxueRoad_Sec1/{DaxueSignalGroup}）。車流要重新執行 Tools → 交通 → 只更新路網。");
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
        // CampusAvenueBuilder now paints the widened roundabout. Retain the old group as a template.
        g.gameObject.SetActive(false);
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
}
