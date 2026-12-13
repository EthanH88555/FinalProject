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

// ShennongShopsBuilder, part: mesh builder, buildings, text, facade parts, shop rows, mid-rise, forecourt. Moved unchanged from ShennongShopsBuilder.cs.
public static partial class ShennongShopsBuilder
{
    // ───────────────────────── mesh builder ─────────────────────────

    sealed class MB
    {
        readonly List<Vector3> v = new();
        readonly List<Vector3> n = new();
        readonly List<(Material m, List<int> t)> subs = new();
        Matrix4x4 M = Matrix4x4.identity;
        readonly Stack<Matrix4x4> stack = new();

        public Matrix4x4 Current => M;
        public void Push(Matrix4x4 m) { stack.Push(M); M = M * m; }
        public void Pop() => M = stack.Pop();

        List<int> T(Material m)
        {
            foreach (var s in subs) if (s.m == m) return s.t;
            var l = new List<int>();
            subs.Add((m, l));
            return l;
        }

        // a quad seen from its front has its corners clockwise: a bottom-left, b top-left, c top-right, d bottom-right
        public void Quad(Material m, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            a = M.MultiplyPoint3x4(a); b = M.MultiplyPoint3x4(b); c = M.MultiplyPoint3x4(c); d = M.MultiplyPoint3x4(d);
            var nn = Vector3.Cross(b - a, c - a);
            if (nn.sqrMagnitude < 1e-12f) nn = Vector3.Cross(c - a, d - a);
            nn.Normalize();
            int i = v.Count;
            v.Add(a); v.Add(b); v.Add(c); v.Add(d);
            n.Add(nn); n.Add(nn); n.Add(nn); n.Add(nn);
            var t = T(m);
            t.Add(i); t.Add(i + 1); t.Add(i + 2); t.Add(i); t.Add(i + 2); t.Add(i + 3);
        }

        public void Tri(Material m, Vector3 a, Vector3 b, Vector3 c)
        {
            a = M.MultiplyPoint3x4(a); b = M.MultiplyPoint3x4(b); c = M.MultiplyPoint3x4(c);
            var nn = Vector3.Cross(b - a, c - a).normalized;
            int i = v.Count;
            v.Add(a); v.Add(b); v.Add(c);
            n.Add(nn); n.Add(nn); n.Add(nn);
            var t = T(m);
            t.Add(i); t.Add(i + 1); t.Add(i + 2);
        }

        public void TriFacing(Material m, Vector3 a, Vector3 b, Vector3 c, Vector3 dir)
        {
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), dir) >= 0f) Tri(m, a, b, c); else Tri(m, a, c, b);
        }

        public void QuadFacing(Material m, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 dir)
        {
            var nn = Vector3.Cross(b - a, c - a);
            if (nn.sqrMagnitude < 1e-12f) nn = Vector3.Cross(c - a, d - a);
            if (Vector3.Dot(nn, dir) >= 0f) Quad(m, a, b, c, d); else Quad(m, d, c, b, a);
        }

        public void Quad2(Material m, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            Quad(m, a, b, c, d);
            Quad(m, d, c, b, a);
        }

        public void Box(Material m, float x0, float y0, float z0, float x1, float y1, float z1, bool bottom = true)
        {
            if (x1 < x0) (x0, x1) = (x1, x0);
            if (y1 < y0) (y0, y1) = (y1, y0);
            if (z1 < z0) (z0, z1) = (z1, z0);
            Quad(m, new(x0, y0, z0), new(x0, y1, z0), new(x1, y1, z0), new(x1, y0, z0));
            Quad(m, new(x1, y0, z1), new(x1, y1, z1), new(x0, y1, z1), new(x0, y0, z1));
            Quad(m, new(x0, y0, z1), new(x0, y1, z1), new(x0, y1, z0), new(x0, y0, z0));
            Quad(m, new(x1, y0, z0), new(x1, y1, z0), new(x1, y1, z1), new(x1, y0, z1));
            Quad(m, new(x0, y1, z0), new(x0, y1, z1), new(x1, y1, z1), new(x1, y1, z0));
            if (bottom) Quad(m, new(x0, y0, z1), new(x0, y0, z0), new(x1, y0, z0), new(x1, y0, z1));
        }

        // A corrugated sheet: the profile (a triangle wave) runs along u, the ridges along w; it faces 'up'.
        public void Corrugated(Material m, Vector3 o, Vector3 u, float uLen, Vector3 w, float wLen, Vector3 up,
                               float pitch = .2f, float depth = .035f, bool underside = false)
        {
            u.Normalize(); w.Normalize(); up.Normalize();
            int cnt = Mathf.Max(2, Mathf.RoundToInt(uLen / (pitch * .5f)));
            float step = uLen / cnt;
            for (int i = 0; i < cnt; i++)
            {
                var p0 = o + u * (i * step) + up * ((i % 2) * depth);
                var p1 = o + u * ((i + 1) * step) + up * (((i + 1) % 2) * depth);
                QuadFacing(m, p0, p0 + w * wLen, p1 + w * wLen, p1, up);
            }
            if (underside)
                QuadFacing(m, o, o + w * wLen, o + w * wLen + u * uLen, o + u * uLen, -up);
        }

        // Wall face in the plane z = zf facing -z: the rectangle [x0,x1]×[ys,yt] minus the upper half disc (cx, ys, r).
        public void ArchSpandrel(Material m, float x0, float x1, float ys, float yt, float cx, float r, float zf, int seg = 14)
        {
            if (cx - r > x0) Quad(m, new(x0, ys, zf), new(x0, yt, zf), new(cx - r, yt, zf), new(cx - r, ys, zf));
            if (x1 > cx + r) Quad(m, new(cx + r, ys, zf), new(cx + r, yt, zf), new(x1, yt, zf), new(x1, ys, zf));
            for (int i = 0; i < seg; i++)
            {
                float a0 = Mathf.PI * (1f - (float)i / seg), a1 = Mathf.PI * (1f - (float)(i + 1) / seg);
                var A0 = new Vector3(cx + r * Mathf.Cos(a0), ys + r * Mathf.Sin(a0), zf);
                var A1 = new Vector3(cx + r * Mathf.Cos(a1), ys + r * Mathf.Sin(a1), zf);
                Quad(m, A0, new(A0.x, yt, zf), new(A1.x, yt, zf), A1);
            }
        }

        // The arch's underside through the wall (z0..z1), facing the arch centre.
        public void Intrados(Material m, float cx, float ys, float r, float z0, float z1, int seg = 14)
        {
            for (int i = 0; i < seg; i++)
            {
                float a0 = Mathf.PI * (1f - (float)i / seg), a1 = Mathf.PI * (1f - (float)(i + 1) / seg);
                var A0 = new Vector3(cx + r * Mathf.Cos(a0), ys + r * Mathf.Sin(a0), 0f);
                var A1 = new Vector3(cx + r * Mathf.Cos(a1), ys + r * Mathf.Sin(a1), 0f);
                var mid = (A0 + A1) * .5f;
                QuadFacing(m, A0 + Vector3.forward * z0, A0 + Vector3.forward * z1, A1 + Vector3.forward * z1, A1 + Vector3.forward * z0,
                    new Vector3(cx, ys, 0f) - mid);
            }
        }

        // A moulding round an arch: the band between r and r + t, standing p proud of the wall plane zf.
        public void ArchRing(Material m, float cx, float ys, float r, float t, float zf, float p, int seg = 14)
        {
            float zp = zf - p;
            for (int i = 0; i < seg; i++)
            {
                float a0 = Mathf.PI * (1f - (float)i / seg), a1 = Mathf.PI * (1f - (float)(i + 1) / seg);
                Vector3 P(float a, float rad, float z) => new(cx + rad * Mathf.Cos(a), ys + rad * Mathf.Sin(a), z);
                QuadFacing(m, P(a0, r, zp), P(a0, r + t, zp), P(a1, r + t, zp), P(a1, r, zp), Vector3.back);
                var outward = P((a0 + a1) * .5f, 1f, 0f) - new Vector3(cx, ys, 0f);
                QuadFacing(m, P(a0, r + t, zp), P(a0, r + t, zf), P(a1, r + t, zf), P(a1, r + t, zp), outward);
                QuadFacing(m, P(a0, r, zp), P(a0, r, zf), P(a1, r, zf), P(a1, r, zp), -outward);
            }
        }

        // Half disc (cx, ys, r) in the plane z = zf, facing -z (an arched window's glass).
        public void HalfDisc(Material m, float cx, float ys, float r, float zf, int seg = 14)
        {
            var c = new Vector3(cx, ys, zf);
            for (int i = 0; i < seg; i++)
            {
                float a0 = Mathf.PI * (1f - (float)i / seg), a1 = Mathf.PI * (1f - (float)(i + 1) / seg);
                TriFacing(m, c, new(cx + r * Mathf.Cos(a0), ys + r * Mathf.Sin(a0), zf), new(cx + r * Mathf.Cos(a1), ys + r * Mathf.Sin(a1), zf), Vector3.back);
            }
        }

        public int VertexCount => v.Count;

        // When set, ToMesh adds UVs in world metres (+ offset), planar per face: tops (x, z), faces along x (x, y),
        // faces along z (z, y) — the way CCU_Gate_Additions maps its textured paving, so the same material tiles alike.
        public bool WorldUV;
        public Vector2 UVOffset;

        public Mesh ToMesh(string name, out Material[] materials)
        {
            var mesh = new Mesh { name = name };
            if (v.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(v);
            mesh.SetNormals(n);
            if (WorldUV)
            {
                var uv = new List<Vector2>(v.Count);
                for (int i = 0; i < v.Count; i++)
                {
                    Vector3 p = v[i], a = new(Mathf.Abs(n[i].x), Mathf.Abs(n[i].y), Mathf.Abs(n[i].z));
                    if (a.y >= a.x && a.y >= a.z) uv.Add(new Vector2(p.x, p.z) + UVOffset);
                    else if (a.x > a.z) uv.Add(new Vector2(p.z + UVOffset.y, p.y));
                    else uv.Add(new Vector2(p.x + UVOffset.x, p.y));
                }
                mesh.SetUVs(0, uv);
            }
            mesh.subMeshCount = subs.Count;
            for (int i = 0; i < subs.Count; i++) mesh.SetTriangles(subs[i].t, i);
            mesh.RecalculateBounds();
            materials = subs.Select(s => s.m).ToArray();
            return mesh;
        }
    }

    // ───────────────────────── buildings ─────────────────────────

    // A building in its own frame: local x runs along the street (0..L, left to right as seen from the road),
    // local z goes away from the street (front wall at z = 0, facing the road), y up.
    sealed class Bld
    {
        public GameObject Go;
        public readonly MB Mb = new();
        public float L, D;
        public Transform T => Go.transform;
    }

    // side -1: west of Shennong Rd (front faces +x), +1: east (front faces -x). The building covers zA..zB.
    static Bld NewBuilding(Transform parent, string name, int side, float xFront, float zA, float zB, float depth)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        if (side < 0)
        {
            go.transform.localPosition = new Vector3(-xFront, 0f, zA);
            go.transform.localRotation = Quaternion.Euler(0f, -90f, 0f);
        }
        else
        {
            go.transform.localPosition = new Vector3(xFront, 0f, zB);
            go.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
        }
        return new Bld { Go = go, L = zB - zA, D = depth };
    }

    // Along the origin's east side street (神農一街, x 10.5 .. 100): side +1 north of it (front faces -z, local x = +x),
    // -1 south (front faces +z, local x = -x). The building covers xA..xB with its front at |z| = zFront.
    const float SideFront = 7.6f;     // building fronts along that street
    const float SideWalkEdge = 7.25f; // front edge of the shops' concrete apron (the street has no sidewalk)

    static Bld NewBuildingX(Transform parent, string name, int side, float xA, float xB, float depth, float zFront = SideFront)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        if (side > 0) go.transform.localPosition = new Vector3(xA, 0f, zFront);
        else
        {
            go.transform.localPosition = new Vector3(xB, 0f, -zFront);
            go.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
        }
        return new Bld { Go = go, L = xB - xA, D = depth };
    }

    static void Finish(Bld b, Vector3 colMin, Vector3 colMax)
    {
        var mesh = b.Mb.ToMesh(b.Go.name, out var mats);
        meshes.Add(mesh);
        b.Go.AddComponent<MeshFilter>().sharedMesh = mesh;
        b.Go.AddComponent<MeshRenderer>().sharedMaterials = mats;
        var col = b.Go.AddComponent<BoxCollider>();
        col.center = (colMin + colMax) * .5f;
        col.size = colMax - colMin;
    }

    static void Finish(Bld b, float height) => Finish(b, Vector3.zero, new Vector3(b.L, height, b.D));

    // Frames for the four outer faces of a building, so windows can be drawn the same way on each:
    // facade x runs left to right as seen from outside, facade -z points out of the building.
    static Matrix4x4 Face(int f, float L, float D) => f switch
    {
        0 => Matrix4x4.identity,                                                                     // front (street)
        1 => Matrix4x4.TRS(new Vector3(0f, 0f, D), Quaternion.Euler(0f, 90f, 0f), Vector3.one),      // left end (x = 0)
        2 => Matrix4x4.TRS(new Vector3(L, 0f, 0f), Quaternion.Euler(0f, -90f, 0f), Vector3.one),     // right end (x = L)
        _ => Matrix4x4.TRS(new Vector3(L, 0f, D), Quaternion.Euler(0f, 180f, 0f), Vector3.one),      // back
    };

    static float FaceWidth(int f, float L, float D) => f == 1 || f == 2 ? D : L;

    // ───────────────────────── text ─────────────────────────

    static TextMeshPro Text(Bld b, string s, Vector3 pos, Vector2 size, Color col, Matrix4x4? frame = null, bool vertical = false, float maxSize = 40f)
    {
        var f = frame ?? Matrix4x4.identity;
        var go = new GameObject("招牌_" + s.Replace("\n", " "));
        go.transform.SetParent(b.T, false);
        go.transform.localPosition = f.MultiplyPoint3x4(pos);
        go.transform.localRotation = Quaternion.LookRotation(f.MultiplyVector(Vector3.forward), f.MultiplyVector(Vector3.up));
        var t = go.AddComponent<TextMeshPro>();
        t.font = font;
        t.text = vertical ? string.Join("\n", s.ToCharArray()) : s;
        t.color = col;
        t.alignment = TextAlignmentOptions.Center;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.enableAutoSizing = true;
        t.fontSizeMin = .2f;
        t.fontSizeMax = maxSize;
        t.lineSpacing = vertical ? -28f : 0f;
        t.rectTransform.sizeDelta = size;
        t.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
        t.ForceMeshUpdate();
        return t;
    }

    // A sign board standing out of facade plane z = 0 (frame = which face), with its text.
    static void Board(Bld b, Material m, string s, Color col, float x0, float y0, float x1, float y1, float z0 = -.12f,
                      Matrix4x4? frame = null, bool vertical = false, float pad = .12f, float maxSize = 40f)
    {
        var f = frame ?? Matrix4x4.identity;
        b.Mb.Push(f);
        b.Mb.Box(m, x0, y0, z0, x1, y1, 0f);
        b.Mb.Pop();
        if (!string.IsNullOrEmpty(s))
            Text(b, s, new Vector3((x0 + x1) * .5f, (y0 + y1) * .5f, z0 - .012f), new Vector2(x1 - x0 - 2 * pad, y1 - y0 - 2 * pad), col, f, vertical, maxSize);
    }

    // ───────────────────────── facade parts ─────────────────────────

    static void Window(MB mb, float x, float y, float w, float h, int cols = 2, Material frame = null, bool sill = true, bool arched = false, Material pane = null)
    {
        frame ??= trim;
        pane ??= glass;
        const float ft = .07f, fz = -.06f;
        float top = arched ? y + h - w * .5f : y + h;     // arched: h is the total height including the half circle
        mb.Quad(pane, new(x, y, -.012f), new(x, top, -.012f), new(x + w, top, -.012f), new(x + w, y, -.012f));
        mb.Box(frame, x - ft, y - ft, fz, x + w + ft, y, 0f);
        mb.Box(frame, x - ft, y, fz, x, top, 0f);
        mb.Box(frame, x + w, y, fz, x + w + ft, top, 0f);
        if (arched)
        {
            mb.HalfDisc(pane, x + w * .5f, top, w * .5f, -.012f);
            mb.ArchRing(frame, x + w * .5f, top, w * .5f, ft + .05f, 0f, -fz);
            mb.Box(frame, x, top - .03f, fz * .7f, x + w, top + .03f, 0f);
        }
        else mb.Box(frame, x - ft, top, fz, x + w + ft, top + ft, 0f);
        for (int i = 1; i < cols; i++)
        {
            float mx = x + w * i / cols;
            mb.Box(frame, mx - .025f, y, fz * .6f, mx + .025f, top, 0f);
        }
        if (sill) mb.Box(frame, x - .12f, y - ft - .06f, -.14f, x + w + .12f, y - ft, 0f);
    }

    // Window bars (security grille) in front of a window, common on Taiwanese houses.
    static void Grille(MB mb, float x, float y, float w, float h)
    {
        for (float gx = x + .15f; gx < x + w - .05f; gx += .15f) mb.Box(railing, gx - .012f, y, -.14f, gx + .012f, y + h, -.11f);
        for (int i = 0; i <= 3; i++) { float gy = y + h * i / 3f; mb.Box(railing, x, gy - .015f, -.15f, x + w, gy + .015f, -.10f); }
    }

    static void Railing(MB mb, float x0, float x1, float y, float z, float h = 1.05f, float post = .12f, float gap = .14f, Material m = null)
    {
        m ??= railing;
        mb.Box(m, x0, y + h - .06f, z - .04f, x1, y + h, z + .04f);
        mb.Box(m, x0, y + .1f, z - .02f, x1, y + .14f, z + .02f);
        for (float px = x0; px <= x1 + .001f; px += gap) mb.Box(m, px - post * .15f, y, z - .015f, px + post * .15f, y + h - .06f, z + .015f);
    }

    static void ShutterDoor(MB mb, float x0, float x1, float y0, float y1, float z = .15f, Material m = null)
    {
        m ??= shutter;
        mb.Corrugated(m, new Vector3(x0, y0, z), Vector3.up, y1 - y0, Vector3.right, x1 - x0, Vector3.back, .1f, .02f);
        mb.Box(steel, x0 - .04f, y0, z - .05f, x0, y1, z + .05f);
        mb.Box(steel, x1, y0, z - .05f, x1 + .04f, y1, z + .05f);
        mb.Box(m, x0, y1 - .28f, z - .12f, x1, y1, z + .05f);    // roller housing
    }

    static void GlassFront(MB mb, float x0, float x1, float y0, float y1, float z = .2f, float mull = 1.3f, Material pane = null)
    {
        mb.Quad(pane ?? glass, new(x0, y0, z), new(x0, y1, z), new(x1, y1, z), new(x1, y0, z));
        int n = Mathf.Max(1, Mathf.RoundToInt((x1 - x0) / mull));
        for (int i = 0; i <= n; i++)
        {
            float mx = Mathf.Lerp(x0, x1, (float)i / n);
            mb.Box(steel, mx - .04f, y0, z - .06f, mx + .04f, y1, z);
        }
        mb.Box(steel, x0, y0, z - .06f, x1, y0 + .12f, z);
        mb.Box(steel, x0, y1 - .08f, z - .06f, x1, y1, z);
        mb.Box(steel, x0, y0 + 2.1f, z - .05f, x1, y0 + 2.16f, z);
    }

    // An open shop front: a dark recess with a stainless counter at the front.
    static void OpenFront(MB mb, float x0, float x1, float y0, float y1, float depth = 3.2f, bool counterTop = true)
    {
        mb.Quad(interior, new(x0, y0, depth), new(x0, y1, depth), new(x1, y1, depth), new(x1, y0, depth));
        mb.QuadFacing(interior, new(x0, y1, 0f), new(x0, y1, depth), new(x1, y1, depth), new(x1, y1, 0f), Vector3.down);
        mb.QuadFacing(interior, new(x0, y0, 0f), new(x0, y1, 0f), new(x0, y1, depth), new(x0, y0, depth), Vector3.right);
        mb.QuadFacing(interior, new(x1, y0, 0f), new(x1, y1, 0f), new(x1, y1, depth), new(x1, y0, depth), Vector3.left);
        if (counterTop)
        {
            float cw = Mathf.Min(x1 - x0 - .9f, 2.6f);
            mb.Box(counter, x0 + .25f, y0, .25f, x0 + .25f + cw, y0 + .9f, .85f);
            mb.Box(steel, x0 + .25f, y0 + .9f, .2f, x0 + .25f + cw, y0 + .95f, .9f);
            mb.Box(counter, x0 + .4f, y0 + .95f, .4f, x0 + .25f + cw - .2f, y0 + 1.45f, .7f);    // glass case / hot plate
        }
        // shelves at the back wall
        for (int i = 0; i < 3; i++) mb.Box(counter, x0 + .3f, y0 + .9f + i * .5f, depth - .45f, x1 - .3f, y0 + .94f + i * .5f, depth);
    }

    static void FlatAwning(MB mb, float x0, float x1, float yTop, float depth, float drop, Material a, Material b = null, float stripe = .45f, float valance = .22f)
    {
        b ??= a;
        int n = b == a ? 1 : Mathf.Max(1, Mathf.RoundToInt((x1 - x0) / stripe));
        float yBot = yTop - drop;
        for (int i = 0; i < n; i++)
        {
            float s0 = Mathf.Lerp(x0, x1, (float)i / n), s1 = Mathf.Lerp(x0, x1, (float)(i + 1) / n);
            var m = i % 2 == 0 ? a : b;
            mb.QuadFacing(m, new(s0, yTop, 0f), new(s0, yBot, -depth), new(s1, yBot, -depth), new(s1, yTop, 0f), Vector3.up);
            mb.QuadFacing(m, new(s0, yTop - .03f, 0f), new(s0, yBot - .03f, -depth), new(s1, yBot - .03f, -depth), new(s1, yTop - .03f, 0f), Vector3.down);
            mb.QuadFacing(m, new(s0, yBot, -depth), new(s0, yBot - valance, -depth), new(s1, yBot - valance, -depth), new(s1, yBot, -depth), Vector3.back);
            mb.QuadFacing(m, new(s0, yBot, -depth + .01f), new(s0, yBot - valance, -depth + .01f), new(s1, yBot - valance, -depth + .01f), new(s1, yBot, -depth + .01f), Vector3.forward);
        }
        // side cheeks
        foreach (float sx in new[] { x0, x1 })
            mb.TriFacing(a, new(sx, yTop, 0f), new(sx, yBot, -depth), new(sx, yBot - valance, -depth), sx == x0 ? Vector3.left : Vector3.right);
        // supports
        mb.Box(steel, x0 + .05f, yBot - .02f, -depth + .05f, x0 + .1f, yTop, -.02f);
        mb.Box(steel, x1 - .1f, yBot - .02f, -depth + .05f, x1 - .05f, yTop, -.02f);
    }

    // Scalloped edge (hanging half-rounds) along x at height y, plane z.
    static void Scallops(MB mb, Material m, float x0, float x1, float y, float z, float w = .45f, float h = .18f)
    {
        int n = Mathf.Max(1, Mathf.RoundToInt((x1 - x0) / w));
        float sw = (x1 - x0) / n;
        for (int i = 0; i < n; i++)
        {
            float a = x0 + i * sw;
            for (int k = 0; k < 4; k++)
            {
                float t0 = k / 4f, t1 = (k + 1) / 4f;
                float y0 = y - h * Mathf.Sin(Mathf.PI * t0), y1 = y - h * Mathf.Sin(Mathf.PI * t1);
                mb.Quad2(m, new(a + sw * t0, y0, z), new(a + sw * t0, y, z), new(a + sw * t1, y, z), new(a + sw * t1, y1, z));
            }
        }
    }

    static void Plant(MB mb, float x, float z, float s = 1f, Material pot = null)
    {
        pot ??= concrete;
        mb.Box(pot, x - .25f * s, Walk, z - .25f * s, x + .25f * s, Walk + .45f * s, z + .25f * s);
        float h = Walk + .45f * s;
        mb.Push(Matrix4x4.TRS(new Vector3(x, h + .35f * s, z), Quaternion.Euler(35f, 45f, 20f), Vector3.one * s));
        mb.Box(leaf, -.33f, -.33f, -.33f, .33f, .33f, .33f);
        mb.Pop();
        mb.Push(Matrix4x4.TRS(new Vector3(x + .1f * s, h + .7f * s, z - .05f), Quaternion.Euler(10f, 20f, 40f), Vector3.one * s));
        mb.Box(leaf, -.22f, -.22f, -.22f, .22f, .22f, .22f);
        mb.Pop();
    }

    static float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);

    // ───────────────────────── one-storey shop rows ─────────────────────────

    enum Front { Open, Shutter, Glass, HalfShutter }
    enum Roof { Gable, Flat, Lean }
    enum Awn { None, Flat, Striped }

    sealed class Seg
    {
        public float W;
        public Front Front = Front.Open;
        public Material Wall;
        public Awn Awning = Awn.None;
        public Material AwnA, AwnB;
        public float AwnDepth = 2f;
        public string Sign; public Material SignMat; public Color SignCol = Color.white;
        public bool RoofSign;          // billboard standing on the roof instead of a fascia board
        public float RoofSignH = 1.8f;
        public string Vertical; public Material VertMat; public Color VertCol = Color.white;
        public int Plants;
        public Material ShutterMat;    // shutter colour (default: galvanised grey)
        public float SignW;            // roof sign narrower than the unit, centred (0: full width)
        public Action<Bld, float, float> Extra;   // more details for this unit, drawn in the row's frame between x0 and x1
    }

    // One continuous one-storey building made of shop units side by side.
    static Bld Row(Transform parent, string name, int side, float xFront, float zA, float depth, float eave, Roof roof,
                   Material roofMat, Material shell, params Seg[] segs)
        => RowBody(NewBuilding(parent, name, side, xFront, zA, zA + segs.Sum(s => s.W), depth), depth, eave, roof, roofMat, shell, segs);

    // The same along the origin's east side street (神農一街): side +1 north of it, -1 south; it covers xA .. xA + Σ W.
    // The units run left to right as seen from the street: north side west → east, south side east → west.
    static Bld RowX(Transform parent, string name, int side, float xA, float depth, float eave, Roof roof,
                    Material roofMat, Material shell, params Seg[] segs)
        => RowBody(NewBuildingX(parent, name, side, xA, xA + segs.Sum(s => s.W), depth), depth, eave, roof, roofMat, shell, segs);

    static Bld RowBody(Bld b, float depth, float eave, Roof roof, Material roofMat, Material shell, Seg[] segs)
    {
        float L = b.L;
        var mb = b.Mb;
        const float pil = .25f, head = 2.8f;

        // shell: back and end walls
        mb.Box(shell, 0f, 0f, depth - .25f, L, eave, depth);
        mb.Box(shell, 0f, 0f, .25f, .25f, eave, depth - .25f);
        mb.Box(shell, L - .25f, 0f, .25f, L, eave, depth - .25f);

        float x = 0f;
        foreach (var s in segs)
        {
            var wall = s.Wall ?? shell;
            float x0 = x, x1 = x + s.W, o0 = x0 + pil, o1 = x1 - pil;
            mb.Box(wall, x0, 0f, 0f, o0, eave, .3f);
            mb.Box(wall, o1, 0f, 0f, x1, eave, .3f);
            mb.Box(wall, o0, head, 0f, o1, eave, .3f);
            switch (s.Front)
            {
                case Front.Open: OpenFront(mb, o0, o1, Walk, head); break;
                case Front.Shutter: ShutterDoor(mb, o0, o1, Walk, head, .15f, s.ShutterMat); break;
                case Front.Glass: GlassFront(mb, o0, o1, Walk, head); break;
                case Front.HalfShutter:
                    float mid = (o0 + o1) * .5f;
                    ShutterDoor(mb, o0, mid, Walk, head, .15f, s.ShutterMat);
                    OpenFront(mb, mid, o1, Walk, head);
                    break;
            }
            if (s.Awning != Awn.None)
                FlatAwning(mb, x0 + .1f, x1 - .1f, head + .05f, s.AwnDepth, .45f, s.AwnA ?? awnGreen, s.Awning == Awn.Striped ? s.AwnB ?? awnWhite : null);
            if (!string.IsNullOrEmpty(s.Sign) || s.SignMat != null)
            {
                if (s.RoofSign)
                {
                    float y0 = eave + .25f, y1 = y0 + s.RoofSignH;
                    float sx0 = s.SignW > 0f ? (x0 + x1 - s.SignW) * .5f : x0 + .15f, sx1 = s.SignW > 0f ? sx0 + s.SignW : x1 - .15f;
                    Board(b, s.SignMat ?? signWhite, s.Sign, s.SignCol, sx0, y0, sx1, y1, -.2f, pad: .2f);
                    mb.Box(steel, sx0 + .45f, eave, .1f, sx0 + .55f, y0 + .2f, .6f);
                    mb.Box(steel, sx1 - .55f, eave, .1f, sx1 - .45f, y0 + .2f, .6f);
                }
                else Board(b, s.SignMat ?? signWhite, s.Sign, s.SignCol, x0 + .3f, head + .3f, x1 - .3f, eave - .08f, -.16f, pad: .1f);
            }
            if (!string.IsNullOrEmpty(s.Vertical))
                Board(b, s.VertMat ?? signRed, s.Vertical, s.VertCol, x1 - .95f, .9f, x1 - .3f, head - .1f, -.1f, vertical: true, pad: .06f);
            for (int i = 0; i < s.Plants; i++) Plant(mb, x0 + .6f + i * .8f, R(-1.6f, -.9f), R(.8f, 1.1f));
            s.Extra?.Invoke(b, x0, x1);
            x = x1;
        }

        float ov = .45f;
        switch (roof)
        {
            case Roof.Flat:
                mb.Box(concrete, 0f, eave - .12f, 0f, L, eave, depth);
                mb.Box(shell, 0f, eave, depth - .2f, L, eave + .45f, depth);
                mb.Box(shell, 0f, eave, 0f, .2f, eave + .45f, depth);
                mb.Box(shell, L - .2f, eave, 0f, L, eave + .45f, depth);
                x = 0f;
                foreach (var s in segs) { mb.Box(s.Wall ?? shell, x, eave, 0f, x + s.W, eave + .45f, .2f); x += s.W; }
                break;
            case Roof.Gable:
            {
                float half = depth * .5f, rise = half * .28f;
                float yR = eave + rise, yE = eave - ov * .28f;
                mb.Corrugated(roofMat, new Vector3(-.3f, yE, -ov), Vector3.right, L + .6f, new Vector3(0f, yR - yE, half + ov), new Vector3(0f, yR - yE, half + ov).magnitude,
                    new Vector3(0f, half + ov, -(yR - yE)), .22f, .035f, true);
                mb.Corrugated(roofMat, new Vector3(-.3f, yE, depth + ov), Vector3.right, L + .6f, new Vector3(0f, yR - yE, -(half + ov)), new Vector3(0f, yR - yE, half + ov).magnitude,
                    new Vector3(0f, half + ov, yR - yE), .22f, .035f, true);
                mb.Box(roofMat, -.3f, yR - .02f, half - .2f, L + .3f, yR + .1f, half + .2f);
                mb.TriFacing(shell, new(0f, eave, 0f), new(0f, yR, half), new(0f, eave, depth), Vector3.left);
                mb.TriFacing(shell, new(L, eave, 0f), new(L, yR, half), new(L, eave, depth), Vector3.right);
                mb.Box(shell, -.3f, yE - .2f, -ov - .02f, L + .3f, yE + .02f, -ov + .03f);      // fascia board
                break;
            }
            case Roof.Lean:
            {
                float yF = eave + .5f, yB = eave - .2f;
                mb.Corrugated(roofMat, new Vector3(-.3f, yF, -ov), Vector3.right, L + .6f, new Vector3(0f, yB - yF, depth + 2 * ov), new Vector3(0f, yB - yF, depth + 2 * ov).magnitude,
                    new Vector3(0f, depth + 2 * ov, yF - yB), .22f, .035f, true);
                x = 0f;
                foreach (var s in segs) { mb.Box(s.Wall ?? shell, x, eave, 0f, x + s.W, yF, .3f); x += s.W; }
                mb.Box(shell, 0f, eave, .3f, .25f, yF, depth);
                mb.Box(shell, L - .25f, eave, .3f, L, yF, depth);
                break;
            }
        }
        Finish(b, eave);
        return b;
    }

    // ───────────────────────── mid-rise with a store on the ground floor ─────────────────────────

    sealed class MidRise
    {
        public int Floors = 5;
        public float GroundH = 4.2f, FloorH = 3.1f;
        public Material Wall, Accent, Frame, Loggia;
        public string Store, StoreSub; public Material Band, StripeA, StripeB; public Color StoreCol = Color.white;
        public int CornerEnd;               // 1: the x = 0 end faces a side street, 2: the x = L end
        public float BaseH;                 // raised ground floor on a stone base (with steps)
        public bool HipRoof;
        public int Bays = 5;
        public bool Strips;                 // vertical accent strips between bays
        public bool Grilles;
    }

    static Bld BuildMidRise(Transform parent, string name, int side, float xFront, float zA, float zB, float depth, MidRise p)
    {
        var b = NewBuilding(parent, name, side, xFront, zA, zB, depth);
        var mb = b.Mb;
        float L = b.L, D = depth, g = p.GroundH, top = g + (p.Floors - 1) * p.FloorH;
        float floor0 = Walk + p.BaseH;

        // ground floor: glass store front, recessed .6 m, wrapping round the corner end
        if (p.BaseH > 0f)
        {
            mb.Box(stone, -.1f, 0f, -.1f, L + .1f, floor0, D);
            for (int i = 0; i < 3; i++)
            {
                float sh = floor0 * (i + 1) / 4f;
                mb.Box(stone, L * .35f, 0f, -1.4f + i * .4f, L * .65f, sh, -.1f);
            }
        }
        mb.Box(p.Wall, 0f, 0f, D - .3f, L, g, D);
        mb.Box(p.Wall, 0f, 0f, 0f, .6f, g, D);
        mb.Box(p.Wall, L - .6f, 0f, 0f, L, g, D);
        GlassFront(mb, .6f, L - .6f, floor0, g - 1.05f, .6f, 1.6f);
        mb.Quad(interior, new(.6f, g - 1.05f, .6f), new(.6f, g - .9f, .6f), new(L - .6f, g - .9f, .6f), new(L - .6f, g - 1.05f, .6f));
        if (p.CornerEnd != 0)
        {
            var f = Face(p.CornerEnd, L, D);
            mb.Push(f);
            GlassFront(mb, .8f, D - 2.5f, floor0, g - 1.05f, -.02f, 1.6f);
            mb.Pop();
        }
        // store band (fascia with two stripes) across the front and round the corner
        void StoreBand(int face)
        {
            float w = FaceWidth(face, L, D);
            var f = Face(face, L, D);
            mb.Push(f);
            mb.Box(p.Band, -.15f, g - 1.05f, -.35f, w + .15f, g - .05f, 0f);
            mb.Box(p.StripeA, -.15f, g - .45f, -.37f, w + .15f, g - .3f, -.35f);
            mb.Box(p.StripeB, -.15f, g - .3f, -.37f, w + .15f, g - .17f, -.35f);
            mb.Box(p.Frame ?? trim, -.2f, g - .05f, -.5f, w + .2f, g + .12f, 0f);       // slab edge / canopy
            mb.Pop();
            if (!string.IsNullOrEmpty(p.Store))
                Text(b, p.Store, new Vector3(w * .5f, g - .8f, -.37f), new Vector2(Mathf.Min(w - 1f, 7f), .42f), p.StoreCol, f);
        }
        StoreBand(0);
        if (p.CornerEnd != 0) StoreBand(p.CornerEnd);
        if (!string.IsNullOrEmpty(p.StoreSub))
        {
            // a pole sign beside the store, like the convenience stores in the photos
            float px = p.CornerEnd == 1 ? -1.4f : L + 1.4f;
            mb.Box(steel, px - .1f, 0f, -1.5f, px + .1f, 6.2f, -1.3f);
            mb.Box(p.Band, px - .9f, 6.2f, -1.55f, px + .9f, 7.6f, -1.25f);
            mb.Box(p.StripeA, px - .9f, 6.05f, -1.57f, px + .9f, 6.2f, -1.23f);
            Text(b, p.StoreSub, new Vector3(px, 7.15f, -1.565f), new Vector2(1.5f, .6f), p.StoreCol);
            Text(b, p.Store, new Vector3(px, 6.55f, -1.565f), new Vector2(1.6f, .4f), p.StoreCol);
        }

        // upper floors: solid mass + windows / loggias on every face
        mb.Box(p.Wall, 0f, g, 0f, L, top, D);
        for (int face = 0; face < 4; face++)
        {
            float w = FaceWidth(face, L, D);
            int bays = face == 0 ? p.Bays : Mathf.Max(1, Mathf.RoundToInt(w / 4.2f));
            float bw = w / bays;
            mb.Push(Face(face, L, D));
            for (int fl = 1; fl < p.Floors; fl++)
            {
                float y = g + (fl - 1) * p.FloorH;
                mb.Box(p.Frame ?? trim, -.02f, y - .08f, -.08f, w + .02f, y + .08f, 0f);
                for (int i = 0; i < bays; i++)
                {
                    float bx = i * bw;
                    bool loggia = face == 0 && p.Loggia != null && i % 2 == 1;
                    if (loggia)
                    {
                        float lx0 = bx + .35f, lx1 = bx + bw - .35f;
                        mb.Quad(p.Loggia, new(lx0, y + .1f, -.01f), new(lx0, y + p.FloorH - .35f, -.01f), new(lx1, y + p.FloorH - .35f, -.01f), new(lx1, y + .1f, -.01f));
                        mb.Box(p.Wall, lx0, y + .1f, -.35f, lx1, y + .2f, 0f);
                        Railing(mb, lx0, lx1, y + .2f, -.3f, 1f, .12f, .12f);
                    }
                    else
                    {
                        float ww = Mathf.Min(bw * .58f, 2.2f);
                        Window(mb, bx + (bw - ww) * .5f, y + .9f, ww, 1.45f, 2, p.Frame);
                        if (p.Grilles) Grille(mb, bx + (bw - ww) * .5f, y + .9f, ww, 1.45f);
                    }
                }
            }
            if (p.Strips && p.Accent != null)
                for (int i = 0; i <= bays; i++)
                {
                    float sx = Mathf.Clamp(i * bw, .3f, w - .3f);
                    mb.Box(p.Accent, sx - .3f, g, -.12f, sx + .3f, top + (p.HipRoof ? 0f : .9f), 0f);
                }
            mb.Pop();
        }

        if (p.HipRoof)
        {
            // steep tiled mansard round the top (visible from the street, like on the photo) with a flat roof inside
            float ov = .6f, inset = 1.3f, hgt = 2.4f;
            mb.Box(p.Frame ?? trim, -ov, top, -ov, L + ov, top + .35f, D + ov);
            float y0 = top + .35f, y1 = y0 + hgt;
            Vector3 A = new(-ov, y0, -ov), B = new(L + ov, y0, -ov), Cc = new(L + ov, y0, D + ov), Dd = new(-ov, y0, D + ov);
            Vector3 a = new(inset, y1, inset), bb = new(L - inset, y1, inset), c = new(L - inset, y1, D - inset), d = new(inset, y1, D - inset);
            mb.QuadFacing(roofTile, A, a, bb, B, new Vector3(0f, 1f, -1f));
            mb.QuadFacing(roofTile, B, bb, c, Cc, new Vector3(1f, 1f, 0f));
            mb.QuadFacing(roofTile, Cc, c, d, Dd, new Vector3(0f, 1f, 1f));
            mb.QuadFacing(roofTile, Dd, d, a, A, new Vector3(-1f, 1f, 0f));
            mb.QuadFacing(concrete, a, d, c, bb, Vector3.up);
            mb.Box(trim, inset - .1f, y1 - .05f, inset - .1f, L - inset + .1f, y1 + .12f, D - inset + .1f);
            // dormer like the one on the photo
            float dx = L * .45f, dz = (inset + ov) * .5f;
            mb.Box(p.Wall, dx, y0, dz - .2f, dx + 1.4f, y0 + 1.5f, inset + .5f);
            mb.Push(Matrix4x4.Translate(new Vector3(0f, 0f, dz - .2f)));
            Window(mb, dx + .35f, y0 + .4f, .7f, .8f, 1, p.Frame, false);
            mb.Pop();
            mb.QuadFacing(roofTile, new(dx - .2f, y0 + 1.4f, dz - .4f), new(dx + .7f, y0 + 2f, dz - .4f), new(dx + .7f, y0 + 2f, inset + .6f), new(dx - .2f, y0 + 1.4f, inset + .6f), new Vector3(-1f, 1f, 0f));
            mb.QuadFacing(roofTile, new(dx + .7f, y0 + 2f, dz - .4f), new(dx + 1.6f, y0 + 1.4f, dz - .4f), new(dx + 1.6f, y0 + 1.4f, inset + .6f), new(dx + .7f, y0 + 2f, inset + .6f), new Vector3(1f, 1f, 0f));
        }
        else
        {
            // parapet with a rail and a stair house on the roof
            mb.Box(p.Wall, 0f, top, 0f, L, top + .9f, .25f);
            mb.Box(p.Wall, 0f, top, D - .25f, L, top + .9f, D);
            mb.Box(p.Wall, 0f, top, 0f, .25f, top + .9f, D);
            mb.Box(p.Wall, L - .25f, top, 0f, L, top + .9f, D);
            mb.Box(concrete, 0f, top - .05f, 0f, L, top + .05f, D);
            Railing(mb, .1f, L - .1f, top + .9f, .12f, .8f, .1f, 1.2f);
            mb.Box(p.Wall, L * .6f, top, D * .45f, L * .6f + 3.2f, top + 2.8f, D * .45f + 4f);
            mb.Box(p.Frame ?? trim, L * .6f - .2f, top + 2.8f, D * .45f - .2f, L * .6f + 3.4f, top + 3f, D * .45f + 4.2f);
            mb.Box(steel, L * .25f, top, D * .6f, L * .25f + 1.2f, top + 1.6f, D * .6f + 1.2f);        // water tank stand
            mb.Box(railing, L * .25f + .1f, top + 1.6f, D * .6f + .1f, L * .25f + 1.1f, top + 2.5f, D * .6f + 1.1f);
        }
        Finish(b, new Vector3(0f, 0f, 0f), new Vector3(L, top, D));
        return b;
    }

    // forecourt slab between the sidewalk and the buildings (same height as the sidewalk)
    static Bld Forecourt(Transform parent, int side, float zA, float zB, float xOut, Material m = null, string name = "Forecourt")
    {
        var b = NewBuilding(parent, name, side, WalkEdge, zA, zB, xOut - WalkEdge);
        b.Mb.Box(m ?? concrete, 0f, 0f, 0f, b.L, Walk, b.D);
        Finish(b, Walk);
        return b;
    }
}
