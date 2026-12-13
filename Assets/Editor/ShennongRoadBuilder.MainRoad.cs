using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

// ShennongRoadBuilder, part: cutting the original road, the main road south, the gate connection and corners, segments, parking bays, strips. Moved unchanged from ShennongRoadBuilder.cs.
public static partial class ShennongRoadBuilder
{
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
    // Since 2026/12/10 the gate junction's corners are rounded (BuildGateCorners): the strips stop where the arcs begin.
    static void BuildGateConnection(Transform g)
    {
        float end = GateZ - GateKerbV - GateCornerR;
        foreach (int s in new[] { -1, 1 })
        {
            Box("Gutter", g, s * 9.75f, s * 10.25f, 0f, .02f, NorthClip, end, gutter);
            Box("Curb_Road", g, s * 10.25f, s * 10.5f, 0f, .16f, NorthClip, end, curb);
            Slab("Sidewalk_Inner", g, s * 10.5f, s * 12.75f, 0f, .15f, NorthClip, end, sidewalk);
            Slab("Walkway", g, s * 12.75f, s * 15f, 0f, .15f, NorthClip, end, sidewalk);
            Slab("StorefrontBand", g, s * 15f, s * 16.5f, 0f, .15f, NorthClip, end, storefront);
        }
        BuildGateCorners(g, -1);
    }

    // ── the gate junction's rounded corners (2026/12/10) ──
    // The gate area's cross street (centre z 81.5, kerb faces at |z - 81.5| = 7.6, 4 m sidewalks of the gate area's own
    // paving from |x| 16.5 out) meets Shennong Rd here. Like C: the kerb turns on an arc of GateCornerR, the old square
    // corner becomes asphalt, the corner's sidewalk (Shennong's tiles, the red storefront band in the outer 1.5 m) fills
    // the arc, and the crosswalk across the cross street gets the stripes that now fit (the gate area's own: 0.9 m bars
    // every 1.8 m, x 11.5–14.5). No tactile paving: the gate junction never had any. The gate area's sidewalk and kerb
    // of the cross street (scene objects) are shortened to start at |x| 16.5 by RoundGateCorners.
    const float GateZ = 116f + GateShift;   // 81.5
    const float GateKerbV = 7.6f;           // |z - GateZ| of the cross street's kerb faces (z 73.9 / 89.1)
    const float GateCornerR = 6f;           // as big as Shennong's 6.25 m sidewalk allows, like B, C, S and the origin

    static void BuildGateCorners(Transform parent, int n)
    {
        var g = Group("RoundCorners", parent);
        float R = GateCornerR, kv = GateKerbV, cu = KerbX + R, cv = kv + R, quarter = Mathf.PI / 2f;
        foreach (int s in new[] { -1, 1 })
        {
            Vector2 W(float u, float v) => new Vector2(s * u, GateZ + n * v);
            Vector2 Arc(float r, float phi) => new Vector2(cu - r * Mathf.Cos(phi), cv - r * Mathf.Sin(phi));
            List<Vector2> ToWorld(IEnumerable<Vector2> poly)
            {
                var w = poly.Select(p => W(p.x, p.y)).ToList();
                if (s * n < 0) w.Reverse();   // mirrored once: keep the winding
                return w;
            }

            ArcBand("Curb_Corner", g, W, Arc, R - .25f, R, 0f, quarter, 0f, .16f, curb, true);
            Box("Curb_Cross", g, s * cu, s * 16.5f, 0f, .16f, GateZ + n * kv, GateZ + n * (kv + .2f), curb);
            ArcBand("Gutter_Corner", g, W, Arc, R, R + .5f, 0f, quarter, 0f, .022f, gutter, true);
            // asphalt where the square corner was, fanned from the old corner point, and the strip between the cross
            // street's asphalt (|z - Z| 7) and its kerb that the old corner left open at x 10.25–13
            float phiS = Mathf.Asin(R / (R + .5f));
            var wedge = new List<Vector2> { new Vector2(9.75f, kv) };
            for (int i = 0; i <= ArcSegments; i++) wedge.Add(Arc(R + .5f, phiS * (1f - i / (float)ArcSegments)));
            Prism("Asphalt_Corner", g, ToWorld(wedge), 0f, .02f, asphalt);
            Prism("Asphalt_Corner", g, ToWorld(Rect(9.75f, 16.5f, 6.95f, kv)), 0f, .02f, asphalt);
            // the sidewalk inside the arc
            var walk = new List<Vector2>();
            for (int i = 0; i <= ArcSegments; i++) walk.Add(Arc(R - .25f, quarter * i / ArcSegments));
            walk.Add(new Vector2(16.5f, kv + .2f));
            walk.Add(new Vector2(16.5f, cv));
            Prism("Sidewalk_Corner", g, ToWorld(Clip(walk, -1f, 0f, -15f)), 0f, .15f, sidewalk);
            Prism("StorefrontBand_Corner", g, ToWorld(Clip(walk, 1f, 0f, 15f)), 0f, .15f, storefront);

            // stripes that now fit on the road, clear of the gutter along the arc
            bool OnRoad(float u, float v)
            {
                if (v < kv || u < KerbX) return true;
                if (u > cu || v > cv) return false;
                return new Vector2(cu - u, cv - v).magnitude >= R + .65f;
            }
            void Stripe(float u0, float u1, float v0, float v1)
            {
                var a = W(u0, v0); var b = W(u1, v1);
                Box("Crosswalk_Bar_Corner", g, a.x, b.x, .025f, .035f, a.y, b.y, white, false);
            }
            // across the cross street: bars along x (11.5 → 14.5), 0.9 m wide, centred on z 75.5 + 1.8 k; the ones
            // that were left out at the old square corners
            for (int k = -4; k <= 12; k++)
            {
                float vc = n * (75.5f + 1.8f * k - GateZ);
                if (vc < 6.5f) continue;
                float len = 0f;
                for (float l = .05f; l <= 3f + 1e-4f; l += .05f)
                {
                    float u = 11.5f + l;
                    if (!OnRoad(u, vc - .45f) || !OnRoad(u, vc + .45f)) break;
                    len = l;
                }
                if (len >= 1f) Stripe(11.5f, 11.5f + len, vc - .45f, vc + .45f);
            }
            // across Shennong Rd: bars along z (|z - Z| 8 → 11), 1.2 m wide, centred on x 2.7 + 2.8 k
            for (float uc = 2.7f + 2.8f * 3; uc - .6f < cu; uc += 2.8f)
            {
                float len = 0f;
                for (float l = .05f; l <= 3f + 1e-4f; l += .05f)
                {
                    float v = 8f + l;
                    if (!OnRoad(uc - .6f, v) || !OnRoad(uc + .6f, v)) break;
                    len = l;
                }
                if (len >= 1f) Stripe(uc - .6f, uc + .6f, 8f, 8f + len);
            }
        }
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
}
