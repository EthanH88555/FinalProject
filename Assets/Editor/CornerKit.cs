using System.Collections.Generic;
using UnityEngine;

// A rounded street corner (2026/12/9): two kerb lines meet at K; E1 / E2 run along them away from the junction and the
// sidewalks lie between them (the "wedge"). The kerb follows a circle of radius R tangent to both lines, between the
// tangent points T1 / T2, L = R / tan(θ/2) from K. Works at any angle (the streets meeting Daxue Rd are 70° / 110°).
// Everything here is plain 2-D geometry in one plane (world x–z, or a street's own frame); the builders turn the
// polygons into their own meshes.
public sealed class CornerKit
{
    public readonly Vector2 K, E1, E2, N1, N2;   // N1: off line 1 into the wedge (towards E2); N2 likewise
    public readonly float R;

    public CornerKit(Vector2 k, Vector2 e1, Vector2 e2, float r)
    {
        K = k; E1 = e1.normalized; E2 = e2.normalized; R = r;
        N1 = new Vector2(-E1.y, E1.x); if (Vector2.Dot(N1, E2) < 0f) N1 = -N1;
        N2 = new Vector2(-E2.y, E2.x); if (Vector2.Dot(N2, E1) < 0f) N2 = -N2;
    }

    public float Theta => Mathf.Acos(Mathf.Clamp(Vector2.Dot(E1, E2), -1f, 1f));
    public float L => R / Mathf.Tan(Theta / 2f);
    public Vector2 T1 => K + E1 * L;
    public Vector2 T2 => K + E2 * L;
    public Vector2 O => T1 + N1 * R;

    // coordinates of p: along each line from K, and how far beyond it (into the wedge)
    public float S1(Vector2 p) => Vector2.Dot(p - K, E1);
    public float S2(Vector2 p) => Vector2.Dot(p - K, E2);
    public float Beyond1(Vector2 p) => Vector2.Dot(p - K, N1);
    public float Beyond2(Vector2 p) => Vector2.Dot(p - K, N2);

    /// <summary>Points round the circle at radius r from the T1 side to the T2 side (segs + 1 points).</summary>
    public List<Vector2> Arc(float r, int segs, float from = 0f, float to = 1f)
    {
        var o = O;
        float a0 = Mathf.Atan2(-N1.y, -N1.x), a1 = Mathf.Atan2(-N2.y, -N2.x);
        float d = Mathf.DeltaAngle(a0 * Mathf.Rad2Deg, a1 * Mathf.Rad2Deg) * Mathf.Deg2Rad;
        var pts = new List<Vector2>(segs + 1);
        for (int i = 0; i <= segs; i++)
        {
            float a = a0 + d * Mathf.Lerp(from, to, i / (float)segs);
            pts.Add(o + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r);
        }
        return pts;
    }

    public int Segments(int perQuarter = 24) => Mathf.Max(4, Mathf.CeilToInt(perQuarter * (Mathf.PI - Theta) / (Mathf.PI / 2f)));

    /// <summary>The band between radii r0 and r1 as convex quads (kerb, gutter, tactile paving).</summary>
    public List<List<Vector2>> Band(float r0, float r1, float from = 0f, float to = 1f)
    {
        int segs = Mathf.Max(2, Mathf.CeilToInt(Segments() * Mathf.Abs(to - from)));
        var a = Arc(r0, segs, from, to); var b = Arc(r1, segs, from, to);
        var quads = new List<List<Vector2>>();
        for (int i = 0; i < segs; i++) quads.Add(new List<Vector2> { a[i], b[i], b[i + 1], a[i + 1] });
        return quads;
    }

    /// <summary>The road surface that fills the old square corner: the arc at radius r and the corner where the lines
    /// r - R off both kerb lines (on the road side) meet, so a gutter laid along the kerbs is covered too (star-shaped from
    /// that corner).</summary>
    public List<Vector2> Wedge(float r)
    {
        float g = r - R;
        // apex a: dot(a - K, N1) = -g and dot(a - K, N2) = -g
        float det = N1.x * N2.y - N1.y * N2.x;
        var apex = Mathf.Abs(det) < 1e-5f || g <= 0f ? K : K + new Vector2((-g * N2.y + g * N1.y) / det, (-N1.x * g + N2.x * g) / det);
        var p = new List<Vector2> { apex };
        p.AddRange(Arc(r, Segments()));
        return p;
    }

    /// <summary>The sidewalk inside the arc (radius r), as convex pieces: each half of the sector (split on the
    /// bisector) cut off where it would run past the sidewalks' outer edges (out = how far a sidewalk reaches beyond its
    /// kerb line; 0 where a street has none, e.g. asphalt out to the shop fronts).</summary>
    public List<List<Vector2>> Sidewalk(float r, float out1, float out2)
    {
        // a big arc on an obtuse corner comes out nearly as far as the sidewalk's outer edge: keep 2.5 m of sidewalk
        // behind it there
        float sinHalf = Mathf.Sin(Theta / 2f), keep = (R / sinHalf - R + 2.5f) * sinHalf;
        int segs = Segments() / 2;
        var halves = new List<List<Vector2>>();
        var a = new List<Vector2> { O }; a.AddRange(Arc(r, segs, 0f, .5f)); halves.Add(a);
        var b = new List<Vector2> { O }; b.AddRange(Arc(r, segs, .5f, 1f)); halves.Add(b);
        // every bit of either sidewalk that the arc took over lies within that sidewalk's reach of its own kerb line
        var pieces = new List<List<Vector2>>();
        foreach (var h in halves)
            foreach (var (n, o) in new[] { (N1, out1), (N2, out2) })
                if (o > 0f)
                {
                    var p = ClipBelow(h, n, Vector2.Dot(K, n) + Mathf.Max(o, keep));
                    if (p.Count >= 3) pieces.Add(p);
                }
        return pieces;
    }

    /// <summary>Is p on the road (the margin keeps clear of the kerb, or of a gutter laid along the arc)?</summary>
    public bool OnRoad(Vector2 p, float margin)
    {
        if (Beyond1(p) <= 0f || Beyond2(p) <= 0f) return true;      // on one of the streets
        if (S1(p) > L || S2(p) > L) return false;                     // beyond the arc: along a straight kerb
        return (p - O).magnitude >= R + margin;
    }

    /// <summary>How far a crosswalk stripe (width w, centre line from start along dir) can run before it leaves the road.</summary>
    public float StripeLength(Vector2 start, Vector2 dir, float w, float max, float margin)
    {
        dir = dir.normalized;
        var side = new Vector2(-dir.y, dir.x) * (w / 2f);
        float len = 0f;
        for (float l = .05f; l <= max + 1e-4f; l += .05f)
        {
            var e = start + dir * l;
            if (!OnRoad(e + side, margin) || !OnRoad(e - side, margin) || !OnRoad(e, margin)) break;
            len = l;
        }
        return len;
    }

    // keeps the part of a convex polygon where dot(p, n) <= c
    public static List<Vector2> ClipBelow(List<Vector2> poly, Vector2 n, float c)
    {
        var res = new List<Vector2>();
        for (int i = 0; i < poly.Count; i++)
        {
            Vector2 a = poly[i], b = poly[(i + 1) % poly.Count];
            float da = Vector2.Dot(a, n) - c, db = Vector2.Dot(b, n) - c;
            if (da <= 0f) res.Add(a);
            if ((da < 0f && db > 0f) || (da > 0f && db < 0f)) res.Add(a + (b - a) * (da / (da - db)));
        }
        return res;
    }

    /// <summary>A rectangle as a polygon: from start along dir for len, w wide.</summary>
    public static List<Vector2> Stripe(Vector2 start, Vector2 dir, float len, float w)
    {
        dir = dir.normalized;
        var side = new Vector2(-dir.y, dir.x) * (w / 2f);
        var end = start + dir * len;
        return new List<Vector2> { start - side, end - side, end + side, start + side };
    }
}
