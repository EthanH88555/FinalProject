using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

// DistrictRoadsBuilder, part: Daxue Rd carried on to Yunong Rd and Funong Rd, the bends of Shengxue Rd / Shengxue 1st St. Moved unchanged from DistrictRoadsBuilder.cs.
public static partial class DistrictRoadsBuilder
{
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
        float Near(Road r, int side) => CrossingEdge(r, side);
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
                if (r.Local)
                {
                    // The original crossing covers the 8 m travel lanes. Continue
                    // the same stripe grid over the apron to a landing at each end.
                    float top = DaxueTop(r);
                    float x = r.C + side*r.AsphaltHw;
                    float outside = x + side*2.4f;
                    float kerb = x + side*k;
                    mb.Prism(curb, RectPoly(Mathf.Min(x,kerb),Mathf.Max(x,kerb),top-4.75f,c.T2.y),0,KerbH);
                    mb.Prism(sidewalk, RectPoly(Mathf.Min(kerb,outside),Mathf.Max(kerb,outside),top-4.75f,c.T2.y),0,WalkH);
                    int first = Mathf.FloorToInt((r.Hw-.6f)/.85f)+1;
                    for (int i=first; i*.85f+.225f < r.AsphaltHw; i++)
                    {
                        float centre = r.C + side*i*.85f;
                        paint.Prism(white,RectPoly(centre-.225f,centre+.225f,top-4,top),PaintY0,PaintY1);
                    }
                }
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
        BuildWestSignals(g, mouths);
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
}
