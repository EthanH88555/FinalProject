using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// A small mesh builder for the editor generators (vehicles, people, the rider's arms): flat faces and boxes, and smooth
/// shapes (tapered tubes, lofts through rings of points, rounded boxes / superellipsoids, surfaces of revolution).
/// Every part gets one UV (a cell of a small colour texture), so a colour atlas or a plain material colours it.
/// One submesh per material.
/// </summary>
public class ProcMesh
{
    protected readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>();
    protected readonly List<Vector2> uv = new List<Vector2>();
    protected readonly List<Material> mats = new List<Material>();
    protected readonly List<List<int>> tris = new List<List<int>>();
    public Vector3 Pivot;   // subtracted from every vertex

    /// <summary>Detail level for the round shapes made next (1 = full; less for a distant LOD copy).</summary>
    public static float Detail = 1f;
    public static int D(int k, int min) => Mathf.Max(min, Mathf.RoundToInt(k * Detail));

    public int VertexCount => v.Count;
    public Material[] Materials => mats.ToArray();
    public int IndexOf(Material m) => mats.IndexOf(m);

    protected List<int> T(Material m)
    {
        int k = mats.IndexOf(m);
        if (k < 0) { mats.Add(m); tris.Add(new List<int>()); k = mats.Count - 1; }
        return tris[k];
    }

    public Mesh CreateMesh(string name)
    {
        var mesh = new Mesh { name = name };
        if (v.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, uv);
        mesh.subMeshCount = tris.Count;
        for (int i = 0; i < tris.Count; i++) mesh.SetTriangles(tris[i], i);
        mesh.RecalculateBounds();
        mesh.RecalculateTangents();
        return mesh;
    }

    // ───────────────────────── flat shapes ─────────────────────────

    // a flat polygon (convex, any winding) facing `outward`
    public void Face(Material m, Vector2 uvc, Vector3 outward, params Vector3[] p)
    {
        var t = T(m);
        Vector3 nn = Vector3.Cross(p[1] - p[0], p[2] - p[0]);
        bool flip = Vector3.Dot(nn, outward) < 0f;
        int b = v.Count;
        foreach (var q in p) { v.Add(q - Pivot); n.Add(outward.normalized); uv.Add(uvc); }
        for (int i = 1; i + 1 < p.Length; i++)
        {
            if (flip) { t.Add(b); t.Add(b + i + 1); t.Add(b + i); }
            else { t.Add(b); t.Add(b + i); t.Add(b + i + 1); }
        }
    }

    public void Box(Material m, Vector2 uvc, Vector3 c, Vector3 size, Quaternion? rot = null)
    {
        var r = rot ?? Quaternion.identity;
        Vector3 h = size / 2f;
        Vector3 P(float x, float y, float z) => c + r * new Vector3(x * h.x, y * h.y, z * h.z);
        Face(m, uvc, r * Vector3.right, P(1, -1, -1), P(1, 1, -1), P(1, 1, 1), P(1, -1, 1));
        Face(m, uvc, r * Vector3.left, P(-1, -1, -1), P(-1, -1, 1), P(-1, 1, 1), P(-1, 1, -1));
        Face(m, uvc, r * Vector3.up, P(-1, 1, -1), P(-1, 1, 1), P(1, 1, 1), P(1, 1, -1));
        Face(m, uvc, r * Vector3.down, P(-1, -1, -1), P(1, -1, -1), P(1, -1, 1), P(-1, -1, 1));
        Face(m, uvc, r * Vector3.forward, P(-1, -1, 1), P(1, -1, 1), P(1, 1, 1), P(-1, 1, 1));
        Face(m, uvc, r * Vector3.back, P(-1, -1, -1), P(-1, 1, -1), P(1, 1, -1), P(1, -1, -1));
    }

    // a box from a to b, w wide and h thick
    public void Beam(Material m, Vector2 uvc, Vector3 a, Vector3 b, float w, float h)
    {
        Vector3 d = b - a;
        var up = Mathf.Abs(Vector3.Dot(d.normalized, Vector3.up)) > .95f ? Vector3.forward : Vector3.up;
        Box(m, uvc, (a + b) / 2f, new Vector3(w, h, d.magnitude), Quaternion.LookRotation(d, up));
    }

    // a convex side profile (z, y) extruded across x0 … x1
    public void Prism(Material m, Vector2 uvc, Vector2[] prof, float x0, float x1)
    {
        Vector2 cen = Vector2.zero; foreach (var q in prof) cen += q; cen /= prof.Length;
        Face(m, uvc, Vector3.left, prof.Select(q => new Vector3(x0, q.y, q.x)).ToArray());
        Face(m, uvc, Vector3.right, prof.Select(q => new Vector3(x1, q.y, q.x)).ToArray());
        for (int i = 0; i < prof.Length; i++)
        {
            Vector2 a = prof[i], b = prof[(i + 1) % prof.Length];
            Vector2 e = b - a, o = new Vector2(e.y, -e.x);
            if (Vector2.Dot(o, (a + b) / 2f - cen) < 0f) o = -o;
            Face(m, uvc, new Vector3(0f, o.y, o.x), new Vector3(x0, a.y, a.x), new Vector3(x0, b.y, b.x), new Vector3(x1, b.y, b.x), new Vector3(x1, a.y, a.x));
        }
    }

    // ───────────────────────── smooth shapes ─────────────────────────

    // add a quad (a, b, c, d in order round it) so that it faces along the vertex normals
    void Quad(List<int> t, int a, int b, int c, int d)
    {
        Vector3 fn = Vector3.Cross(v[b] - v[a], v[c] - v[a]);
        if (fn.sqrMagnitude < 1e-14f) fn = Vector3.Cross(v[c] - v[a], v[d] - v[a]);
        Vector3 vn = n[a] + n[b] + n[c] + n[d];
        if (Vector3.Dot(fn, vn) >= 0f) { t.Add(a); t.Add(b); t.Add(c); t.Add(a); t.Add(c); t.Add(d); }
        else { t.Add(a); t.Add(c); t.Add(b); t.Add(a); t.Add(d); t.Add(c); }
    }

    static Vector3 Centroid(Vector3[] r) { Vector3 c = Vector3.zero; foreach (var p in r) c += p; return c / r.Length; }

    /// <summary>A smooth surface through rings of points (closed loops, each the same count). Normals point away from each
    /// ring's centre. The open ends can be closed with flat caps.</summary>
    public void Loft(Material m, Vector2 uvc, IList<Vector3[]> rings, bool capStart = true, bool capEnd = true)
    {
        var t = T(m);
        int rc = rings.Count, k = rings[0].Length;
        int b = v.Count;
        for (int j = 0; j < rc; j++)
        {
            var r = rings[j];
            var prev = rings[Mathf.Max(0, j - 1)];
            var next = rings[Mathf.Min(rc - 1, j + 1)];
            Vector3 c = Centroid(r);
            for (int i = 0; i < k; i++)
            {
                Vector3 along = next[i] - prev[i];
                Vector3 around = r[(i + 1) % k] - r[(i - 1 + k) % k];
                Vector3 nn = Vector3.Cross(around, along);
                Vector3 radial = r[i] - c;
                if (nn.sqrMagnitude < 1e-12f || radial.sqrMagnitude < 1e-10f)
                    nn = radial.sqrMagnitude > 1e-10f ? radial : (j == 0 ? -along : along);   // a tip: point along the loft
                else if (Vector3.Dot(nn, radial) < 0f) nn = -nn;
                v.Add(r[i] - Pivot); n.Add(nn.normalized); uv.Add(uvc);
            }
        }
        for (int j = 0; j + 1 < rc; j++)
            for (int i = 0; i < k; i++)
            {
                int a = b + j * k + i, a1 = b + j * k + (i + 1) % k;
                Quad(t, a, a1, a1 + k, a + k);
            }
        if (capStart) Cap(m, uvc, rings[0], Centroid(rings[0]) - Centroid(rings[Mathf.Min(1, rc - 1)]));
        if (capEnd) Cap(m, uvc, rings[rc - 1], Centroid(rings[rc - 1]) - Centroid(rings[Mathf.Max(0, rc - 2)]));
    }

    void Cap(Material m, Vector2 uvc, Vector3[] ring, Vector3 outward)
    {
        if (outward.sqrMagnitude < 1e-10f) return;
        Vector3 c = Centroid(ring);
        float size = 0f; foreach (var p in ring) size = Mathf.Max(size, (p - c).sqrMagnitude);
        if (size < 1e-8f) return;
        var poly = new Vector3[ring.Length + 1];
        poly[0] = c; for (int i = 0; i < ring.Length; i++) poly[i + 1] = ring[i];
        // a fan round the centre (rings may be slightly concave)
        var t = T(m);
        int b = v.Count;
        foreach (var q in poly) { v.Add(q - Pivot); n.Add(outward.normalized); uv.Add(uvc); }
        for (int i = 0; i < ring.Length; i++)
        {
            int p0 = b + 1 + i, p1 = b + 1 + (i + 1) % ring.Length;
            Vector3 fn = Vector3.Cross(v[p0] - v[b], v[p1] - v[b]);
            if (Vector3.Dot(fn, outward) >= 0f) { t.Add(b); t.Add(p0); t.Add(p1); }
            else { t.Add(b); t.Add(p1); t.Add(p0); }
        }
    }

    // a ring of k points round `axis` through c, radius r (an ellipse: rx across the side vector, ry across up)
    public static Vector3[] Circle(Vector3 c, Vector3 axis, float rx, float ry, int k, float roll = 0f)
    {
        axis.Normalize();
        Vector3 side = Vector3.Cross(Mathf.Abs(axis.y) > .9f ? Vector3.forward : Vector3.up, axis).normalized;
        Vector3 up = Vector3.Cross(axis, side);
        var r = new Vector3[k];
        for (int i = 0; i < k; i++)
        {
            float a = roll + i * Mathf.PI * 2f / k;
            r[i] = c + side * (Mathf.Cos(a) * rx) + up * (Mathf.Sin(a) * ry);
        }
        return r;
    }

    /// <summary>A tapered round tube from a (radius ra) to b (radius rb); the ends are closed with half balls if round.</summary>
    public void Tube(Material m, Vector2 uvc, Vector3 a, Vector3 b, float ra, float rb, int k = 8, bool roundA = false, bool roundB = false)
    {
        Vector3 ax = b - a;
        if (ax.sqrMagnitude < 1e-10f) return;
        int kk = D(k, 4);
        Loft(m, uvc, new[] { Circle(a, ax, ra, ra, kk), Circle(b, ax, rb, rb, kk) }, !roundA, !roundB);
        if (roundA) Ball(m, uvc, a, Vector3.one * ra, k, Mathf.Max(4, k / 2));
        if (roundB) Ball(m, uvc, b, Vector3.one * rb, k, Mathf.Max(4, k / 2));
    }

    /// <summary>A tube through several points with a radius at each (a limb, a curved bar).</summary>
    public void Path(Material m, Vector2 uvc, IList<Vector3> pts, IList<float> radii, int k = 8, bool caps = true)
    {
        k = D(k, 4);
        var rings = new List<Vector3[]>();
        for (int i = 0; i < pts.Count; i++)
        {
            Vector3 dir = (pts[Mathf.Min(i + 1, pts.Count - 1)] - pts[Mathf.Max(i - 1, 0)]);
            rings.Add(Circle(pts[i], dir, radii[i], radii[i], k));
        }
        // keep the rings from twisting: re-seed each ring's start from the previous one
        for (int i = 1; i < rings.Count; i++)
        {
            Vector3 c = pts[i];
            Vector3 dir = (pts[Mathf.Min(i + 1, pts.Count - 1)] - pts[Mathf.Max(i - 1, 0)]).normalized;
            Vector3 prevStart = (rings[i - 1][0] - pts[i - 1]);
            Vector3 side = Vector3.ProjectOnPlane(prevStart, dir).normalized;
            if (side.sqrMagnitude < 1e-6f) continue;
            Vector3 up = Vector3.Cross(dir, side);
            for (int q = 0; q < k; q++)
            {
                float a = q * Mathf.PI * 2f / k;
                // same handedness as Circle: up = axis × side
                rings[i][q] = c + side * (Mathf.Cos(a) * radii[i]) + up * (Mathf.Sin(a) * radii[i]);
            }
        }
        Loft(m, uvc, rings, caps, caps);
    }

    /// <summary>An ellipsoid (radii along x, y, z), optionally turned.</summary>
    public void Ball(Material m, Vector2 uvc, Vector3 c, Vector3 radii, int lon = 10, int lat = 7, Quaternion? rot = null)
        => SuperBall(m, uvc, c, radii, 1f, 1f, rot, lon, lat);

    /// <summary>
    /// A superellipsoid: half sizes `half`, roundness e1 top to bottom and e2 round the middle (1 = an ellipsoid,
    /// .2–.4 = a box with rounded edges, 2 = pinched). Turned by rot.
    /// </summary>
    public void SuperBall(Material m, Vector2 uvc, Vector3 c, Vector3 half, float e1, float e2, Quaternion? rot = null, int lon = 14, int lat = 9)
    {
        var r = rot ?? Quaternion.identity;
        var t = T(m);
        int b = v.Count;
        // small parts (a lamp, a handle) don't need as many segments as a body
        float big = Mathf.Max(half.x, Mathf.Max(half.y, half.z));
        int lonFit = D(Mathf.Clamp(Mathf.RoundToInt(5f + big * 35f), 5, lon), 5);
        lat = Mathf.Max(3, Mathf.RoundToInt(lat * lonFit / (float)lon));
        lon = lonFit;
        static float Cs(float w, float e) { float cw = Mathf.Cos(w); return Mathf.Sign(cw) * Mathf.Pow(Mathf.Abs(cw), e); }
        static float Sn(float w, float e) { float sw = Mathf.Sin(w); return Mathf.Sign(sw) * Mathf.Pow(Mathf.Abs(sw), e); }
        Vector3 P(float la, float lo) => new Vector3(half.x * Cs(la, e1) * Cs(lo, e2), half.y * Sn(la, e1), half.z * Cs(la, e1) * Sn(lo, e2));
        for (int j = 0; j <= lat; j++)
        {
            float la = -Mathf.PI / 2f + Mathf.PI * j / lat;
            for (int i = 0; i <= lon; i++)
            {
                float lo = -Mathf.PI + Mathf.PI * 2f * i / lon;
                Vector3 p = P(la, lo);
                // normal from the implicit surface's gradient (exact for e = 1; close enough otherwise)
                Vector3 g = Grad(p, half, e1, e2);
                if (g.sqrMagnitude < 1e-12f) g = p;
                v.Add(c + r * p - Pivot); n.Add((r * g).normalized); uv.Add(uvc);
            }
        }
        for (int j = 0; j < lat; j++)
            for (int i = 0; i < lon; i++)
            {
                int a = b + j * (lon + 1) + i, a2 = a + lon + 1;
                Quad(t, a, a + 1, a2 + 1, a2);
            }
    }

    // gradient of F = (|x/a|^(2/e2) + |z/c|^(2/e2))^(e2/e1) + |y/b|^(2/e1)
    static Vector3 Grad(Vector3 p, Vector3 h, float e1, float e2)
    {
        float ax = Mathf.Abs(p.x / h.x), ay = Mathf.Abs(p.y / h.y), az = Mathf.Abs(p.z / h.z);
        float q2 = 2f / e2, q1 = 2f / e1;
        float s = Mathf.Pow(ax, q2) + Mathf.Pow(az, q2);
        float outer = s > 1e-9f ? (e2 / e1) * Mathf.Pow(s, e2 / e1 - 1f) : 0f;
        float gx = outer * q2 * Mathf.Pow(ax, q2 - 1f) / h.x * Mathf.Sign(p.x);
        float gz = outer * q2 * Mathf.Pow(az, q2 - 1f) / h.z * Mathf.Sign(p.z);
        float gy = q1 * Mathf.Pow(ay, q1 - 1f) / h.y * Mathf.Sign(p.y);
        if (float.IsNaN(gx) || float.IsInfinity(gx)) gx = 0f;
        if (float.IsNaN(gy) || float.IsInfinity(gy)) gy = 0f;
        if (float.IsNaN(gz) || float.IsInfinity(gz)) gz = 0f;
        return new Vector3(gx, gy, gz);
    }

    /// <summary>
    /// A surface of revolution round the x axis through c: profile points (radius, x offset), in order along the
    /// outline; closed = the outline is a loop (a tyre), else an open strip (a dish, a lens). Normals point away
    /// from the outline's inside (its centre for a loop; towards -x... +x for `facing` on an open one).
    /// </summary>
    public void Revolve(Material m, Vector2 uvc, Vector3 c, IList<Vector2> prof, bool closed, int k = 16, float facing = 1f)
    {
        k = D(k, 6);
        var t = T(m);
        int pc = prof.Count, b = v.Count;
        Vector2 cen = Vector2.zero; foreach (var q in prof) cen += q; cen /= pc;
        for (int j = 0; j < pc; j++)
        {
            Vector2 p = prof[j];
            Vector2 prev = prof[closed ? (j - 1 + pc) % pc : Mathf.Max(0, j - 1)];
            Vector2 next = prof[closed ? (j + 1) % pc : Mathf.Min(pc - 1, j + 1)];
            Vector2 tan = next - prev;
            Vector2 nrm = new Vector2(tan.y, -tan.x).normalized;   // (radius, x)
            if (closed) { if (Vector2.Dot(nrm, p - cen) < 0f) nrm = -nrm; }
            else if (nrm.y * facing < 0f || (Mathf.Abs(nrm.y) < 1e-4f && nrm.x < 0f)) nrm = -nrm;
            for (int i = 0; i < k; i++)
            {
                float a = i * Mathf.PI * 2f / k;
                float cy = Mathf.Cos(a), sz = Mathf.Sin(a);
                v.Add(c + new Vector3(p.y, cy * p.x, sz * p.x) - Pivot);
                n.Add(new Vector3(nrm.y, cy * nrm.x, sz * nrm.x).normalized);
                uv.Add(uvc);
            }
        }
        int rows = closed ? pc : pc - 1;
        for (int j = 0; j < rows; j++)
            for (int i = 0; i < k; i++)
            {
                int j1 = (j + 1) % pc;
                int a = b + j * k + i, a1 = b + j * k + (i + 1) % k, d = b + j1 * k + i, d1 = b + j1 * k + (i + 1) % k;
                Quad(t, a, a1, d1, d);
            }
    }

    // ───────────────────────── rings for lofts ─────────────────────────

    static float SPow(float x, float e) => Mathf.Sign(x) * Mathf.Pow(Mathf.Abs(x), e);

    /// <summary>A rounded-box ring across the z axis (a car body's cross-section): half width hw, from y0 up to y1,
    /// roundness e (2 = an ellipse, 4–6 = a box with round corners); the top narrows by `tuck` (tumblehome).</summary>
    public static Vector3[] BodyRing(float z, float hw, float y0, float y1, float e, int k, float tuck = 0f, float x0 = 0f)
    {
        var r = new Vector3[k];
        float cy = (y0 + y1) / 2f, hh = Mathf.Max(1e-4f, (y1 - y0) / 2f);
        for (int i = 0; i < k; i++)
        {
            float a = i * Mathf.PI * 2f / k;
            float x = hw * SPow(Mathf.Cos(a), 2f / e), y = hh * SPow(Mathf.Sin(a), 2f / e);
            x *= 1f - tuck * Mathf.Max(0f, y / hh);
            r[i] = new Vector3(x0 + x, cy + y, z);
        }
        return r;
    }

    /// <summary>A rounded ring across the y axis (a torso's cross-section at height y): half width hw (x), half depth
    /// hd (z), centre z offset zc, roundness e.</summary>
    public static Vector3[] WaistRing(float y, float hw, float hd, float e, int k, float zc = 0f, float x0 = 0f)
    {
        var r = new Vector3[k];
        for (int i = 0; i < k; i++)
        {
            float a = i * Mathf.PI * 2f / k;
            r[i] = new Vector3(x0 + hw * SPow(Mathf.Cos(a), 2f / e), y, zc + hd * SPow(Mathf.Sin(a), 2f / e));
        }
        return r;
    }

    /// <summary>A smooth curve through keys (x, value) (Catmull-Rom, clamped at the ends).</summary>
    public static float Curve(float x, params Vector2[] keys)
    {
        if (x <= keys[0].x) return keys[0].y;
        int last = keys.Length - 1;
        if (x >= keys[last].x) return keys[last].y;
        int i = 0;
        while (i < last - 1 && x > keys[i + 1].x) i++;
        Vector2 p0 = keys[Mathf.Max(0, i - 1)], p1 = keys[i], p2 = keys[i + 1], p3 = keys[Mathf.Min(last, i + 2)];
        float t = (x - p1.x) / Mathf.Max(1e-5f, p2.x - p1.x);
        float m1 = (p2.y - p0.y) / Mathf.Max(1e-5f, p2.x - p0.x) * (p2.x - p1.x);
        float m2 = (p3.y - p1.y) / Mathf.Max(1e-5f, p3.x - p1.x) * (p2.x - p1.x);
        if (i == 0) m1 = p2.y - p1.y;
        if (i + 1 == last) m2 = p2.y - p1.y;
        float t2 = t * t, t3 = t2 * t;
        return (2f * t3 - 3f * t2 + 1f) * p1.y + (t3 - 2f * t2 + t) * m1 + (-2f * t3 + 3f * t2) * p2.y + (t3 - t2) * m2;
    }
}
