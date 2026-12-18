using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// The markings of the engineering area's roads (Ting's engBuilding model, east of the campus crossroad: the south road
/// on from the crossroad's east arm, the east road past 工學院一館 / 資工館 between its planted strips, and the plain west,
/// middle and north roads), after the 2010 Street View photos of the campus roads (Reference/, screenshots of 2026/12/13
/// 23:07–23:15), the same kind as the crossroad's arms:
///  - a yellow line along every kerb (0.25 m off it, round the corners into the side roads) and round every planted strip;
///  - yellow centre lines: dashed (4 m / 6 m) between the strips, double where there are none (the bend, by the T junction
///    with the west road); on the side roads dashed, double for the last 12 m before a junction;
///  - zebra crossings in the gaps between the strips (half way, or both sides of a junction) and across the side roads'
///    mouths, a stop line before each in the lanes coming to it; on the roads with strips 慢 in the car lane 10 m
///    before the stop line, as in the photos (the white X first painted before the stop lines was taken out again,
///    2026/12/14);
///  - between 資工館 and 工學院二館 (the gap in the strips at z 368–386, EngParkingGaps) a zebra at each end of the gap
///    (as in the photos of 2026/12/13 23:52) and two car bays along each kerb between them (2026/12/14, as asked);
///  - car bays along the kerb by the 資工館 pavements (CsieWalks, in EngineeringParking).
///
/// Everything is laid out in engBuilding's own frame (x across the east road, z along it; the model's kerbs read from
/// its asphalt mesh 平面.002, its strips from its 圓柱體, both from the scene every time) and painted through its
/// transform, so the paint follows the model if it is moved. The roads' centre lines and the side roads' crossings are
/// constants measured from the model of 2026/12/13: a new version of the model with other roads needs them updated.
/// </summary>
public static partial class CampusAvenueBuilder
{
    const string EngAsphaltName = "平面.002";
    const float EngLineGap = .25f, EngLineWidth = .12f;     // the yellow line along a kerb: this far off it, this wide

    // a road of the model, in its frame: o + d·s along it, n·t across (n = left of d); half its width; the car lanes'
    // middles at |t| = laneC (traffic keeps right: going +d it is on −n)
    sealed class ERoad
    {
        public Vector2 o, d;
        public float half, laneC;
        public bool strips;                                   // planted strips: 慢 before its crossings
        public Vector2 N => new(-d.y, d.x);
        public Vector2 P(float s, float t) => o + d * s + N * t;
    }

    static readonly ERoad EngEast = new() { o = new(121.05f, 0f), d = new(0f, 1f), half = 9f, laneC = 2.27f, strips = true };
    static readonly ERoad EngSouth = new()
    {
        o = new(29.9f, 5.99f), d = new(Mathf.Cos(30f * Mathf.Deg2Rad), Mathf.Sin(30f * Mathf.Deg2Rad)), half = 9f, laneC = 2.27f, strips = true,
    };
    static readonly ERoad EngWest = new() { o = new(0f, 0f), d = new(0f, 1f), half = 7.5f, laneC = 3.75f };
    static readonly ERoad EngMiddle = new() { o = new(0f, 179.5f), d = new(1f, 0f), half = 7.5f, laneC = 3.75f };
    static readonly ERoad EngNorth = new() { o = new(0f, 294.5f), d = new(1f, 0f), half = 7.5f, laneC = 3.75f };
    // where the side roads meet the east road (its z): its gaps there are junctions, crossed on both sides
    static readonly float[] EngEastJunctions = { 179.5f, 294.5f };
    // Mid-block crossing by the west flight of the electrical engineering entrance.
    static readonly (ERoad road, float s0, float s1)[] EngMidCrossings = { (EngNorth, 31.5f, 34.5f) };

    // gaps in the east road's strips with parking (a z inside the gap): the one between 資工館's north end and
    // 工學院二館 (z 368–386). As in the Street View photos (2026/12/13 23:52) a zebra at each end of the gap, by the
    // strips' tips; between them EngGapBays car bays along each kerb, parallel to it, sharing the span (asked for
    // 2026/12/14 in place of the 4 perpendicular bays a side painted first).
    static readonly float[] EngParkingGaps = { 377f };
    const int EngGapBays = 2;
    const float EngGapBayWidth = 2.5f, EngGapBayEnds = .2f;  // from the kerb; kept off the zebras
    // the side roads' crossings: zebra from s0 to s1, the stop line on the side the traffic comes from (fromLow = going +d)
    static readonly (ERoad road, float s0, float s1, bool fromLow)[] EngSideCrossings =
    {
        (EngWest, 15f, 18f, false),           // the west road's mouth on the south road (T junction)
        (EngMiddle, 24f, 27f, false),         // the middle road's mouths: on the west road, on the east road
        (EngMiddle, 103.5f, 106.5f, true),
        (EngNorth, 103.5f, 106.5f, true),     // the north road's mouths on the east road, west and east of it
        (EngNorth, 135.6f, 138.6f, false),
    };
    // the T junction of the south road and the west road (no centre line in it), x0, z0, x1, z1
    static readonly UnityEngine.Rect EngTJunction = UnityEngine.Rect.MinMaxRect(-13f, -9.5f, 15f, 9.5f);

    // centre lines: points with the radius of the bend at each (0 = none). The route's road: from the end of the
    // crossroad's east arm (the model's edge) along the south road, round the bend into the east road and up it.
    static readonly (Vector2 p, float r)[] EngMainLine =
    {
        (new(-17.5f, 0f), 0f), (new(19.5f, 0f), 30f), (new(121.05f, 58.6f), 20f), (new(121.05f, 461.5f), 0f),
    };
    static readonly (Vector2 p, float r)[][] EngSideLines =
    {
        new[] { (new Vector2(0f, 14.4f), 0f), (new Vector2(0f, 165f), 0f) },                          // west road (south)
        new[] { (new Vector2(5f, 193f), 0f), (new Vector2(5f, 294.5f), 10f), (new Vector2(107f, 294.5f), 0f) }, // west → north
        new[] { (new Vector2(23f, 179.5f), 0f), (new Vector2(107f, 179.5f), 0f) },                    // middle road
        new[] { (new Vector2(135f, 294.5f), 0f), (new Vector2(189.5f, 294.5f), 0f) },                 // north road (east)
    };

    sealed class ECrossing { public ERoad road; public float s0, s1; public bool fromLow, fromHigh; }

    // ───────────────────────── painting ─────────────────────────

    static void EngineeringMarkings(Transform root)
    {
        var scene = EditorSceneManager.GetActiveScene();
        var eng = EngRoot(scene);
        var asphalt = eng ? eng.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(f => f.name == EngAsphaltName) : null;
        if (!eng || !asphalt || !asphalt.sharedMesh)
        {
            Debug.LogWarning($"工學院道路標線：場景裡找不到 {EngRootName} 的 {EngAsphaltName}，保留原本的標線。");
            return;
        }
        var group = Child(root, "工學院道路標線");
        var pm = new PM();
        float roadY = eng.position.y + .012f;
        Vector3 W(Vector2 l) { var w = eng.TransformPoint(new Vector3(l.x, 0f, l.y)); return new Vector3(w.x, roadY, w.z); }
        void Paint(Material m, params Vector2[] local) => pm.Poly(m, local.Select(W).ToList());
        void Box(Material m, ERoad r, float s0, float s1, float t0, float t1) =>
            Paint(m, r.P(s0, t0), r.P(s1, t0), r.P(s1, t1), r.P(s0, t1));

        // the strips in the model's frame (centre, direction, half length, radius)
        var strips = EngStrips(eng).Select(s =>
        {
            var c = eng.InverseTransformPoint(new Vector3(s.c.x, s.y0, s.c.y));
            var d = eng.InverseTransformDirection(new Vector3(s.d.x, 0f, s.d.y));
            return (c: new Vector2(c.x, c.z), d: new Vector2(d.x, d.z).normalized, half: s.half, r: s.r);
        }).ToList();
        // the strips along road r: (s of the centre, t of the centre, half length, radius)
        List<(float s, float t, float half, float r)> Along(ERoad r) => strips
            .Where(x => Mathf.Abs(Vector2.Dot(x.d, r.d)) > .95f)
            .Select(x => (s: Vector2.Dot(x.c - r.o, r.d), t: Vector2.Dot(x.c - r.o, r.N), x.half, x.r))
            .Where(x => Mathf.Abs(x.t) < r.half).ToList();
        // the parts of road r's width a strip takes at s (with a margin), as t intervals
        List<(float, float)> Taken(ERoad r, float s, float margin) => Along(r).Select(x =>
        {
            float e = Mathf.Abs(s - x.s) - (x.half - x.r), rr = x.r + margin;
            float hw = e <= 0f ? rr : e < rr ? Mathf.Sqrt(rr * rr - e * e) : -1f;
            return (x.t - hw, x.t + hw);
        }).Where(i => i.Item2 > i.Item1).ToList();

        // ── crossings ──
        var crossings = new List<ECrossing>();
        var parkingSpans = new List<(ERoad road, float s0, float s1)>();
        foreach (var r in new[] { EngEast, EngSouth })
        {
            var runs = Along(r).Select(x => (x.s - x.half, x.s + x.half)).OrderBy(x => x.Item1).ToList();
            var merged = new List<(float lo, float hi)>();
            foreach (var (lo, hi) in runs)
                if (merged.Count > 0 && lo <= merged[^1].hi + .5f) merged[^1] = (merged[^1].lo, Mathf.Max(merged[^1].hi, hi));
                else merged.Add((lo, hi));
            for (int i = 0; i + 1 < merged.Count; i++)
            {
                float g0 = merged[i].hi, g1 = merged[i + 1].lo;
                bool junction = r == EngEast && EngEastJunctions.Any(z => z > g0 && z < g1);
                bool parking = r == EngEast && EngParkingGaps.Any(z => z > g0 && z < g1);
                if (junction || parking)
                {
                    crossings.Add(new ECrossing { road = r, s0 = g0 + .6f, s1 = g0 + 3.6f, fromLow = true });
                    crossings.Add(new ECrossing { road = r, s0 = g1 - 3.6f, s1 = g1 - .6f, fromHigh = true });
                    if (parking) parkingSpans.Add((r, g0 + 3.6f, g1 - 3.6f));
                }
                else
                {
                    float mid = (g0 + g1) / 2f;
                    crossings.Add(new ECrossing { road = r, s0 = mid - 1.5f, s1 = mid + 1.5f, fromLow = true, fromHigh = true });
                }
            }
        }
        foreach (var (road, s0, s1, fromLow) in EngSideCrossings)
            crossings.Add(new ECrossing { road = road, s0 = s0, s1 = s1, fromLow = fromLow, fromHigh = !fromLow });

        foreach (var (road, s0, s1) in EngMidCrossings)
            crossings.Add(new ECrossing { road = road, s0 = s0, s1 = s1, fromLow = true, fromHigh = true });

        var slowSpots = new List<(Vector2 p, Vector2 dir)>();
        foreach (var c in crossings)
        {
            var r = c.road;
            // zebra: 0.45 m bars every 0.85 m across the whole road, along it from s0 to s1
            int bars = Mathf.FloorToInt((2f * r.half - .6f) / .85f) + 1;
            float first = -(bars - 1) * .85f / 2f;
            var taken = Taken(r, (c.s0 + c.s1) / 2f, .1f).Concat(Taken(r, c.s0, .1f)).Concat(Taken(r, c.s1, .1f)).ToList();
            for (int i = 0; i < bars; i++)
            {
                float t = first + i * .85f;
                if (taken.Any(x => t + .225f > x.Item1 && t - .225f < x.Item2)) continue;
                Box(white, r, c.s0, c.s1, t - .225f, t + .225f);
            }
            foreach (int way in new[] { 1, -1 })
            {
                if (way > 0 ? !c.fromLow : !c.fromHigh) continue;
                // going +d (way 1) keeps to −n; the stop line 0.5 m before the zebra, across that half (round the strips)
                float edge = way > 0 ? c.s0 : c.s1, side = -way;
                float l0 = edge - way * .9f, l1 = edge - way * .5f;
                var lo = side < 0 ? -(r.half - .3f) : .15f;
                var hi = side < 0 ? -.15f : r.half - .3f;
                foreach (var (t0, t1) in Subtract(lo, hi, Taken(r, (l0 + l1) / 2f, .45f).Concat(Taken(r, l0, .45f)).Concat(Taken(r, l1, .45f))))
                    Box(white, r, l0, l1, t0, t1);
                // 慢 in the car lane before it, on the roads with strips
                if (r.strips) slowSpots.Add((r.P(edge - way * (.9f + 9.5f), side * r.laneC), r.d * way));
            }
        }

        // ── car bays along both kerbs between a parking gap's zebras, like the ones by the 資工館 pavements: a line
        // along the road side, one across at every bay's end (0.1 m lines), the bays sharing the span ──
        foreach (var (r, s0, s1) in parkingSpans)
        {
            float first = s0 + EngGapBayEnds, last = s1 - EngGapBayEnds, bay = (last - first) / EngGapBays;
            foreach (float side in new[] { -1f, 1f })
            {
                float kerb = side * (r.half - .15f), front = side * (r.half - EngGapBayWidth);
                for (int i = 0; i <= EngGapBays; i++)
                {
                    float s = first + i * bay;
                    Box(white, r, s - LotLine / 2f, s + LotLine / 2f, front, kerb);
                }
                Box(white, r, first - LotLine / 2f, last + LotLine / 2f, front - side * LotLine / 2f, front + side * LotLine / 2f);
            }
        }

        // where the yellow lines stop: across each zebra (kerb lines) / from stop line to stop line (centre lines);
        // the kerb lines also along the bays
        var edgeGaps = crossings.Select(c => Quad(c.road, c.s0 - .15f, c.s1 + .15f, c.road.half + 3f)).ToList();
        edgeGaps.AddRange(parkingSpans.Select(p => Quad(p.road, p.s0 - .2f, p.s1 + .2f, p.road.half + 3f)));

        // ── the car bays along the 資工館 pavements (CsieWalks): a line along the road side, one across at every bay's
        // end; no yellow kerb line along them ──
        var carRows = CsieCarBayRows();
        foreach (var (p, q, road, width, count) in carRows)
        {
            var bay = (q - p) / count;
            var along = bay.normalized * (LotLine / 2f);
            Vector2 K(Vector2 at, float t) => at + road * t;
            Paint(white, K(p - along, width - LotLine / 2f), K(q + along, width - LotLine / 2f), K(q + along, width + LotLine / 2f), K(p - along, width + LotLine / 2f));
            for (int i = 0; i <= count; i++)
            {
                var c = p + bay * i;
                Paint(white, K(c - along, .15f), K(c + along, .15f), K(c + along, width), K(c - along, width));
            }
            var ends = (q - p).normalized * .2f;
            edgeGaps.Add(new List<Vector2> { K(p - ends, -1f), K(q + ends, -1f), K(q + ends, width), K(p - ends, width) });
        }
        // Clip both families of 45-degree stripes to the loading rectangle in kerb coordinates.
        foreach (var walk in CsieWalks)
        {
            if (walk.loading is not { } span) continue;
            float length = span.hi - span.lo, width = walk.bayWidth;
            Vector2 origin = walk.At(span.lo), axis = (walk.At(span.hi)-origin).normalized;
            Vector2 At(float x, float y) => origin + axis*x - walk.inward*y;
            edgeGaps.Add(new List<Vector2> { At(0,-1), At(length,-1), At(length,width), At(0,width) });
            void Stripe(float x0, float y0, float x1, float y1) =>
                Paint(yellow,At(x0,y0),At(x1,y0),At(x1,y1),At(x0,y1));
            const float line = .1f;
            Stripe(0,0,length,line);
            Stripe(0,width-line,length,width);
            Stripe(0,line,line,width-line);
            Stripe(length-line,line,length,width-line);
            const float pitch = 1.5f;
            for (float x = -pitch; x < length; x += pitch)
            {
                float lo = Mathf.Max(0,-x), hi = Mathf.Min(width,length-x);
                if (hi-lo < line) continue;
                float inset = line * .707107f;
                foreach (bool mirror in new[] { false, true })
                {
                    Vector2 P(float y, float dx) => At(Mathf.Clamp(x+y+dx,0,length),mirror ? width-y : y);
                    Paint(yellow,P(lo,-inset),P(lo,inset),P(hi,inset),P(hi,-inset));
                }
            }
        }
        var centreGaps = crossings.Select(c => Quad(c.road, c.s0 - 1f, c.s1 + 1f, c.road.half + 2f)).ToList();
        centreGaps.Add(new List<Vector2>
        {
            new(EngTJunction.xMin, EngTJunction.yMin), new(EngTJunction.xMax, EngTJunction.yMin),
            new(EngTJunction.xMax, EngTJunction.yMax), new(EngTJunction.xMin, EngTJunction.yMax),
        });
        foreach (var c in crossings.Where(c => c.road == EngEast && c.fromLow && !c.fromHigh))
        {
            var other = crossings.FirstOrDefault(o => o.road == EngEast && o.fromHigh && !o.fromLow && o.s0 > c.s1 && o.s0 - c.s1 < 25f);
            if (other != null) centreGaps.Add(Quad(EngEast, c.s1, other.s0, EngEast.half + 2f));
        }
        edgeGaps.Add(new List<Vector2> { new(LotDriveX0 - .3f, 299f), new(LotDriveX1 + .3f, 299f), new(LotDriveX1 + .3f, 303f), new(LotDriveX0 - .3f, 303f) });

        // ── the yellow line along every kerb (the asphalt's outline, but not along the model's edge) ──
        foreach (var loop in EngKerbLoops(eng, asphalt))
        {
            int count = loop.pts.Count;
            var normals = new Vector2[count];
            for (int k = 0; k < count; k++)
            {
                var e = (loop.pts[(k + 1) % count] - loop.pts[k]).normalized;
                normals[k] = new Vector2(-e.y, e.x) * loop.side;
            }
            Vector2 Miter(int k)
            {
                var a = normals[(k - 1 + count) % count];
                var b = normals[k];
                var m = (a + b).normalized;
                return m / Mathf.Max(.35f, Vector2.Dot(m, b));
            }
            for (int k = 0; k < count; k++)
            {
                if (loop.edge[k]) continue;
                Vector2 p = loop.pts[k], q = loop.pts[(k + 1) % count], mp = Miter(k), mq = Miter((k + 1) % count);
                int pieces = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(p, q) / .5f));
                int run = -1;
                for (int i = 0; i <= pieces; i++)
                {
                    bool on = i < pieces && !InAny(Vector2.Lerp(p, q, (i + .5f) / pieces) + normals[k] * .3f, edgeGaps);
                    if (on && run < 0) run = i;
                    if (!on && run >= 0)
                    {
                        float f0 = (float)run / pieces, f1 = (float)i / pieces;
                        Vector2 A(float f, float off) => Vector2.Lerp(p + mp * off, q + mq * off, f);
                        Paint(yellow, A(f0, EngLineGap), A(f1, EngLineGap), A(f1, EngLineGap + EngLineWidth), A(f0, EngLineGap + EngLineWidth));
                        run = -1;
                    }
                }
            }
        }

        // ── the yellow line round every planted strip ──
        foreach (var s in EngStrips(eng))
        {
            var ring0 = EngOutline(s, s.r + IsleLineGap);
            var ring1 = EngOutline(s, s.r + IsleLineGap + IsleLineWidth);
            float y = s.y0 + .012f;
            for (int k = 0; k < ring0.Count; k++)
            {
                int k1 = (k + 1) % ring0.Count;
                pm.Poly(yellow, new List<Vector3>
                {
                    new(ring0[k].x, y, ring0[k].y), new(ring0[k1].x, y, ring0[k1].y), new(ring1[k1].x, y, ring1[k1].y), new(ring1[k].x, y, ring1[k].y),
                });
            }
        }

        // ── centre lines ──
        bool BetweenStrips(Vector2 p, Vector2 dir) => strips.Any(x =>
            Mathf.Abs(Vector2.Dot(x.d, dir)) > .95f && Mathf.Abs(Vector2.Dot(p - x.c, x.d)) <= x.half + .5f &&
            Mathf.Abs(Vector2.Dot(p - x.c, new Vector2(-x.d.y, x.d.x))) < 6.5f);
        CentreLine(EngPath(EngMainLine), (p, t, s, len) => BetweenStrips(p, t), centreGaps, Paint);
        foreach (var line in EngSideLines)
            CentreLine(EngPath(line), (p, t, s, len) => s > 12f && s < len - 12f, centreGaps, Paint);

        var mesh = pm.ToMesh("EngineeringMarkings", out var materials);
        var go = SetMesh(group, "標線", "EngineeringMarkings", mesh, materials, collider: false);
        go.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;

        // 慢, upright for the drivers coming to the crossing
        var slowGroup = Child(group, "慢");
        for (int i = slowGroup.childCount - 1; i >= 0; i--) Object.DestroyImmediate(slowGroup.GetChild(i).gameObject);
        for (int i = 0; i < slowSpots.Count; i++)
        {
            var (p, dir) = slowSpots[i];
            var w = eng.TransformDirection(new Vector3(dir.x, 0f, dir.y));
            RoadSlowText(slowGroup, $"慢_{i + 1:D2}", W(p) + Vector3.up * .004f, Mathf.Atan2(w.x, w.z) * Mathf.Rad2Deg);
        }
    }

    // a box on road r from s0 to s1 along it, ±halfWidth across, as a polygon in the model's frame
    static List<Vector2> Quad(ERoad r, float s0, float s1, float halfWidth) =>
        new() { r.P(s0, -halfWidth), r.P(s1, -halfWidth), r.P(s1, halfWidth), r.P(s0, halfWidth) };

    static bool InAny(Vector2 p, List<List<Vector2>> polys) => polys.Any(poly => InConvex(p, poly));

    static bool InConvex(Vector2 p, List<Vector2> poly)
    {
        float sign = 0f;
        for (int i = 0; i < poly.Count; i++)
        {
            Vector2 a = poly[i], b = poly[(i + 1) % poly.Count];
            float cross = (b.x - a.x) * (p.y - a.y) - (b.y - a.y) * (p.x - a.x);
            if (Mathf.Abs(cross) < 1e-6f) continue;
            if (sign == 0f) sign = Mathf.Sign(cross);
            else if (Mathf.Sign(cross) != sign) return false;
        }
        return true;
    }

    // A centre line along a path: double yellow, or (where dashed(p, tangent, s, length) says) a dashed yellow line,
    // 4 m painted / 6 m gap; nothing in the gaps.
    static void CentreLine(List<(Vector2 p, Vector2 t, float s)> path, System.Func<Vector2, Vector2, float, float, bool> dashed,
                           List<List<Vector2>> gaps, System.Action<Material, Vector2[]> paint)
    {
        float length = path[^1].s;
        // the style of each piece between two points: 0 none, 1 dashed, 2 double
        var style = new int[path.Count - 1];
        for (int i = 0; i + 1 < path.Count; i++)
        {
            var mid = (path[i].p + path[i + 1].p) / 2f;
            float s = (path[i].s + path[i + 1].s) / 2f;
            style[i] = InAny(mid, gaps) ? 0 : dashed(mid, path[i].t, s, length) ? 1 : 2;
        }
        void Band(int i0, int i1, float o0, float o1)
        {
            // straight stretches in one piece
            int a = i0;
            while (a < i1)
            {
                int b = a + 1;
                while (b < i1 && Vector2.Dot(path[b].t, path[a].t) > .99995f) b++;
                Vector2 na = new(-path[a].t.y, path[a].t.x), nb = new(-path[b].t.y, path[b].t.x);
                paint(yellow, new[] { path[a].p + na * o0, path[b].p + nb * o0, path[b].p + nb * o1, path[a].p + na * o1 });
                a = b;
            }
        }
        int start = 0;
        for (int i = 1; i <= style.Length; i++)
        {
            if (i < style.Length && style[i] == style[start]) continue;
            // a run of one style: pieces start..i−1, points start..i
            if (style[start] == 2)
                foreach (int h in new[] { -1, 1 }) Band(start, i, h * .08f, h * .23f);
            else if (style[start] == 1)
            {
                float s0 = path[start].s, s1 = path[i].s;
                int k = start;
                for (float d = s0 + 1f; d + DashLen <= s1 - 1f + .01f; d += DashStep)
                {
                    while (k < i && path[k].s < d - .01f) k++;
                    int e = k;
                    while (e < i && path[e].s < d + DashLen - .01f) e++;
                    if (e > k) Band(k, e, -.075f, .075f);
                }
            }
            start = i;
        }
    }

    // a path through points with round bends (radius r at a point), as points 0.5 m apart (straights: their two ends,
    // split every 0.5 m so the dashes can start anywhere) with the direction there and the distance from the start
    // Follow the same centreline and tangents as the painted south and east roads.
    // Leave space for the front of a vehicle at the north edge of the model.
    internal static List<Vector3> EngineeringInboundLane()
    {
        var eng = EngRoot(EditorSceneManager.GetActiveScene());
        if (!eng) throw new System.InvalidOperationException("找不到 engBuilding，無法建立工學院車道");
        var points = new List<Vector3>();
        foreach (var (p, tangent, _) in EngPath(EngMainLine))
        {
            if (p.y > EngMainLine[^1].p.y - 4f) break;
            var lane = p + new Vector2(tangent.y, -tangent.x) * EngEast.laneC;
            var point = eng.TransformPoint(lane.x, 0, lane.y);
            if (points.Count == 0 || (point - points[^1]).sqrMagnitude >= 2.25f)
                points.Add(point);
        }
        return points;
    }

    // Additional two-way lanes across the engineering area: the southbound half of the main east/south road
    // (mirroring EngineeringInboundLane, with planted dividers and slow lane) plus both directions on the north
    // (past the CSIE side door), middle and west roads.
    internal static List<(string name, List<Vector3> pts, bool hasStrips)> EngineeringExtraLanes()
    {
        var eng = EngRoot(EditorSceneManager.GetActiveScene());
        if (!eng) return new List<(string, List<Vector3>, bool)>();
        List<Vector3> Sample((Vector2 p, float r)[] line, float offset, bool reverse, float trimStart = 0f, float trimEnd = 0f)
        {
            var raw = EngPath(line);
            float total = raw[^1].s;
            var pts = new List<Vector3>();
            int start = reverse ? raw.Count - 1 : 0;
            int end = reverse ? -1 : raw.Count;
            int step = reverse ? -1 : 1;
            for (int i = start; i != end; i += step)
            {
                var (p, tangent, s) = raw[i];
                if (s < trimStart || s > total - trimEnd) continue;
                var dir = reverse ? -tangent : tangent;
                var right = new Vector2(dir.y, -dir.x);
                var world = eng.TransformPoint(p.x + right.x * offset, 0f, p.y + right.y * offset);
                if (pts.Count == 0 || (world - pts[^1]).sqrMagnitude >= 2.25f) pts.Add(world);
            }
            return pts;
        }
        var result = new List<(string, List<Vector3>, bool)>
        {
            // Southbound opposite half of the main road (east road -> bend -> south road back toward the crossroad).
            ("工學院_東路南下", Sample(EngMainLine, EngEast.laneC, true, 2f, 4f), true),
            // North road past the CSIE side door (offset 3.25 m clears the yellow loading bay at z 299.5–302).
            ("工學院_北路西行", Sample(EngSideLines[1], 3.25f, true, 4f, 4f), false),
            ("工學院_北路東行", Sample(EngSideLines[1], 3.25f, false, 4f, 4f), false),
            // North road east of the east road.
            ("工學院_北東路東行", Sample(EngSideLines[3], 3.5f, false, 2f, 4f), false),
            ("工學院_北東路西行", Sample(EngSideLines[3], 3.5f, true, 2f, 4f), false),
            // Middle road connecting west and east roads.
            ("工學院_中路東行", Sample(EngSideLines[2], 3.5f, false, 2f, 2f), false),
            ("工學院_中路西行", Sample(EngSideLines[2], 3.5f, true, 2f, 2f), false),
            // West road (south half).
            ("工學院_西路北上", Sample(EngSideLines[0], 3.5f, false, 4f, 2f), false),
            ("工學院_西路南下", Sample(EngSideLines[0], 3.5f, true, 4f, 2f), false),
        };
        return result;
    }

    static List<(Vector2 p, Vector2 t, float s)> EngPath((Vector2 p, float r)[] corners)
    {
        var pieces = new List<Vector2>();   // points along the path, bends sampled
        pieces.Add(corners[0].p);
        for (int i = 1; i + 1 < corners.Length; i++)
        {
            var (p, r) = corners[i];
            Vector2 din = (p - corners[i - 1].p).normalized, dout = (corners[i + 1].p - p).normalized;
            float turn = Vector2.SignedAngle(din, dout) * Mathf.Deg2Rad;
            if (r <= 0f || Mathf.Abs(turn) < 1e-3f) { pieces.Add(p); continue; }
            float tangent = r * Mathf.Tan(Mathf.Abs(turn) / 2f);
            var a = p - din * tangent;
            var left = new Vector2(-din.y, din.x) * Mathf.Sign(turn);
            var centre = a + left * r;
            int steps = Mathf.Max(2, Mathf.CeilToInt(Mathf.Abs(turn) * r / .5f));
            for (int k = 0; k <= steps; k++)
            {
                float ang = turn * k / steps;
                var from = a - centre;
                pieces.Add(centre + new Vector2(from.x * Mathf.Cos(ang) - from.y * Mathf.Sin(ang), from.x * Mathf.Sin(ang) + from.y * Mathf.Cos(ang)));
            }
        }
        pieces.Add(corners[^1].p);
        var path = new List<(Vector2 p, Vector2 t, float s)>();
        float s = 0f;
        for (int i = 0; i + 1 < pieces.Count; i++)
        {
            Vector2 a = pieces[i], b = pieces[i + 1];
            float len = Vector2.Distance(a, b);
            if (len < 1e-4f) continue;
            var t = (b - a) / len;
            int n = Mathf.Max(1, Mathf.CeilToInt(len / .5f));
            for (int k = 0; k < n; k++) path.Add((Vector2.Lerp(a, b, (float)k / n), t, s + len * k / n));
            s += len;
        }
        path.Add((pieces[^1], path[^1].t, s));
        return path;
    }

    // The outline loops of the model's asphalt (its kerbs), in the model's frame, each with the side the asphalt is on
    // (+1 = left of the way round) and which of its pieces run along the model's edge (no kerb there).
    static List<(List<Vector2> pts, float side, bool[] edge)> EngKerbLoops(Transform eng, MeshFilter asphalt)
    {
        var mesh = asphalt.sharedMesh;
        var verts = mesh.vertices.Select(p => eng.InverseTransformPoint(asphalt.transform.TransformPoint(p))).Select(p => new Vector2(p.x, p.z)).ToArray();
        var tris = mesh.triangles;
        // weld by position
        var ids = new Dictionary<(int, int), int>();
        var pos = new List<Vector2>();
        var id = new int[verts.Length];
        for (int i = 0; i < verts.Length; i++)
        {
            var key = (Mathf.RoundToInt(verts[i].x * 50f), Mathf.RoundToInt(verts[i].y * 50f));
            if (!ids.TryGetValue(key, out int j)) { j = pos.Count; ids[key] = j; pos.Add(verts[i]); }
            id[i] = j;
        }
        var count = new Dictionary<(int, int), int>();
        var directed = new Dictionary<(int, int), (int, int)>();
        for (int i = 0; i < tris.Length; i += 3)
            for (int e = 0; e < 3; e++)
            {
                int a = id[tris[i + e]], b = id[tris[i + (e + 1) % 3]];
                if (a == b) continue;
                var key = (Mathf.Min(a, b), Mathf.Max(a, b));
                count[key] = count.TryGetValue(key, out int c) ? c + 1 : 1;
                directed[key] = (a, b);
            }
        // boundary edges, followed in the triangles' own direction (so the asphalt is on the same side all round)
        var next = new Dictionary<int, int>();
        foreach (var kv in count.Where(kv => kv.Value == 1)) { var (a, b) = directed[kv.Key]; next[a] = b; }
        float minX = pos.Min(p => p.x), maxX = pos.Max(p => p.x), maxZ = pos.Max(p => p.y);
        bool OnEdge(Vector2 p, Vector2 q) =>
            (Mathf.Abs(p.x - minX) < .1f && Mathf.Abs(q.x - minX) < .1f) || (Mathf.Abs(p.x - maxX) < .1f && Mathf.Abs(q.x - maxX) < .1f) ||
            (Mathf.Abs(p.y - maxZ) < .1f && Mathf.Abs(q.y - maxZ) < .1f);
        bool InAsphalt(Vector2 p)
        {
            for (int i = 0; i < tris.Length; i += 3)
            {
                Vector2 a = verts[tris[i]], b = verts[tris[i + 1]], c = verts[tris[i + 2]];
                float d1 = (b.x - a.x) * (p.y - a.y) - (b.y - a.y) * (p.x - a.x);
                float d2 = (c.x - b.x) * (p.y - b.y) - (c.y - b.y) * (p.x - b.x);
                float d3 = (a.x - c.x) * (p.y - c.y) - (a.y - c.y) * (p.x - c.x);
                if ((d1 >= 0f && d2 >= 0f && d3 >= 0f) || (d1 <= 0f && d2 <= 0f && d3 <= 0f)) return true;
            }
            return false;
        }
        var loops = new List<(List<Vector2>, float, bool[])>();
        var seen = new HashSet<int>();
        foreach (int start in next.Keys.ToList())
        {
            if (seen.Contains(start)) continue;
            var pts = new List<Vector2>();
            int cur = start;
            while (!seen.Contains(cur) && next.ContainsKey(cur))
            {
                seen.Add(cur);
                if (pts.Count == 0 || Vector2.Distance(pts[^1], pos[cur]) > .02f) pts.Add(pos[cur]);
                cur = next[cur];
            }
            if (pts.Count > 1 && Vector2.Distance(pts[0], pts[^1]) < .02f) pts.RemoveAt(pts.Count - 1);
            if (pts.Count < 3) continue;
            // which side the asphalt is on: most of the pieces' left sides, tested
            int left = 0, right = 0;
            for (int k = 0; k < pts.Count; k++)
            {
                Vector2 p = pts[k], q = pts[(k + 1) % pts.Count];
                var e = (q - p).normalized;
                var mid = (p + q) / 2f;
                var n = new Vector2(-e.y, e.x) * .3f;
                if (InAsphalt(mid + n)) left++;
                else if (InAsphalt(mid - n)) right++;
            }
            var edge = new bool[pts.Count];
            for (int k = 0; k < pts.Count; k++) edge[k] = OnEdge(pts[k], pts[(k + 1) % pts.Count]);
            loops.Add((pts, left >= right ? 1f : -1f, edge));
        }
        return loops;
    }

    // 慢 written on the road at p (world), upright for drivers heading `yaw` (degrees from north); 1.8 m wide, 3 m long
    static void RoadSlowText(Transform parent, string name, Vector3 p, float yaw)
    {
        var go = Child(parent, name).gameObject;
        if (!go.TryGetComponent<TextMeshPro>(out var text)) text = go.AddComponent<TextMeshPro>();
        go.transform.SetPositionAndRotation(p, Quaternion.Euler(90f, yaw, 0f));
        go.transform.localScale = new Vector3(1f, 1.67f, 1f);
        text.font = font;
        text.text = "慢";
        text.color = new Color(.95f, .95f, .93f);
        text.alignment = TextAlignmentOptions.Center;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.rectTransform.sizeDelta = new Vector2(2.4f, 1.8f);
        text.enableAutoSizing = true;
        text.fontSizeMin = 1f;
        text.fontSizeMax = 60f;
        text.ForceMeshUpdate();
        go.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
    }

    // flat polygons in world space, one triangle list per material, facing up
    sealed class PM
    {
        readonly List<Vector3> v = new();
        readonly List<Vector2> uv = new();
        readonly List<(Material m, List<int> t)> subs = new();

        public void Poly(Material material, IList<Vector3> pts)
        {
            if (pts.Count < 3) return;
            var tri = subs.FirstOrDefault(x => x.m == material).t;
            if (tri == null) { tri = new List<int>(); subs.Add((material, tri)); }
            int first = v.Count;
            foreach (var p in pts) { v.Add(p); uv.Add(new Vector2(p.x, p.z)); }
            for (int i = 1; i + 1 < pts.Count; i++)
            {
                int a = first, b = first + i, c = first + i + 1;
                if (Vector3.Cross(v[b] - v[a], v[c] - v[a]).y < 0f) (b, c) = (c, b);
                tri.AddRange(new[] { a, b, c });
            }
        }

        public Mesh ToMesh(string name, out Material[] materials)
        {
            var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(v);
            mesh.SetUVs(0, uv);
            mesh.SetNormals(Enumerable.Repeat(Vector3.up, v.Count).ToList());
            mesh.subMeshCount = subs.Count;
            for (int i = 0; i < subs.Count; i++) mesh.SetTriangles(subs[i].t, i);
            mesh.RecalculateBounds();
            materials = subs.Select(x => x.m).ToArray();
            return mesh;
        }
    }
}
