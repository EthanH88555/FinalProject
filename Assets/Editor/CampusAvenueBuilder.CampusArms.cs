using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// The campus crossroad's east and west arms, laid out after the 2010 Street View photos of the campus roads
/// (Reference/Screenshot 2026-12-13 at 02.57.44 … 03.00.18): a two-way carriageway in the middle (one 4 m car lane
/// each way, yellow centre line), a planted divider on each side of it (low kerb, green shrubs with yellow flowers, the
/// ends painted in yellow and black bands, a yellow diamond marker on a post at every end) and a slow lane outside it
/// for bicycles and scooters (3.5 m, a yellow no-parking line along the kerb). By the crossroad and at a crosswalk half
/// way along each arm the dividers stop, with yellow-and-black speed humps across the whole road and 慢 written in the
/// car lane before them, as in the photos.
///
/// Across the arm: c = a − XC (+ = the arm's north half), |c| 0–4 car lane, 4–5.5 divider, 5.5–9 slow lane. Along it:
/// u = |b| from the avenue's centre line. The asphalt is the CCU_Gate_Additions mesh (West_ / East_Campus_Crossroad,
/// at y 0.02); nothing of it is changed. TrafficBuilder's campus lanes use the car lanes (c ±2) and move bicycles
/// into the slow lanes (keep ArmCarLaneC / ArmSlowLaneC in step with TrafficBuilder's ArmLaneA / ArmBikeShift).
/// </summary>
public static partial class CampusAvenueBuilder
{
    const float ArmIsle0 = 4f, ArmIsle1 = 5.5f;                 // |c| of the dividers
    const float ArmCarLaneC = 2f, ArmSlowLaneC = 7.25f;         // |c| of the lanes' middles
    const float IsleH = .2f, IsleRim = .15f, IsleBand = .5f;   // kerb height, its top's width, a nose band's length
    const int IsleBands = 4;                                    // painted bands at each end
    const float IsleNear = 23.5f, IsleFar = 110f;               // u of the dividers' ends
    const float MidCw = 64f, MidCwHalf = 1.5f, MidIsleGap = 5.4f;   // the crosswalk half way; dividers stop 5.4 m off it
    const float HumpDepth = 1.2f, HumpRamp = .3f, HumpH = .04f, HumpStripe = .3f;
    const float ArmHumps0 = 20.9f;                              // the hump by the crossroad (behind the stop line)
    const float MidHumpOut = MidCwHalf + 1.1f + HumpDepth;      // the crosswalk's humps reach u = MidCw ± this
    const float ArmSolidNear = 38.5f, ArmSolidMid = 14f;        // double yellow: up to here, and ± this off the crosswalk
    static readonly float[] ArmBikeOut = { 27f, 73f };          // bicycle symbols (arrow start, u), away from the avenue
    static readonly float[] ArmBikeIn = { 104f, 56f };          // and towards it

    // the divider pieces of one arm: (u0, u1) between the tips
    static IEnumerable<(float u0, float u1)> IsleRuns() => new[] { (IsleNear, MidCw - MidIsleGap), (MidCw + MidIsleGap, IsleFar) };

    // a point on the arm s (-1 west, +1 east) in the avenue frame (a, b)
    static Vector2 Arm(int s, float u, float c) => new Vector2(XC + c, s * u);

    // a bicycle with its arrow in the slow lane, travelling t (+1 towards +b) from u0
    static void ArmBikeSymbol(MB mb, int s, float u0, int t) =>
        BikeSymbol(mb, new Vector2(XC - t * ArmSlowLaneC, s * u0), new Vector2(0f, t));

    // ───────────────────────── dividers ─────────────────────────

    static void ArmIslands(Transform root)
    {
        var kerb = LoadMaterial("Assets/Materials/Curb.mat");
        var soil = LoadMaterial("Assets/Materials/Campus/CampusBed_Soil.mat");
        Material yellowBand = RefugeIsland.Yellow(), blackBand = RefugeIsland.Black();
        var isles = new MB();
        var group = Child(root, "校內支線分隔島");
        var markers = Child(group, "警示標記");
        var markerMesh = StoreMesh("CampusArmIslandMarker", MarkerMesh());
        var markerMats = new[]
        {
            LoadMaterial("Assets/CCU_Gate_Additions/EntranceRefit/Materials/Lamp_Silver.mat"), yellowBand, blackBand,
        };
        int markerCount = 0;

        foreach (int s in new[] { -1, 1 })
        {
            var rng = new System.Random(s > 0 ? 7321 : 1913);
            var shrubs = new Solid(3);
            foreach (int side in new[] { -1, 1 })
                foreach (var (u0, u1) in IsleRuns())
                {
                    float cm = side * (ArmIsle0 + ArmIsle1) / 2f, r = (ArmIsle1 - ArmIsle0) / 2f;
                    var outer = Stadium(u0, u1, cm, r, out var us);
                    var inner = Stadium(u0, u1, cm, r - IsleRim, out _);
                    var o = outer.Select(p => Arm(s, p.x, p.y)).ToList();
                    var i = inner.Select(p => Arm(s, p.x, p.y)).ToList();
                    bool front = MB.SignedArea(o) > 0f;
                    for (int k = 0; k < o.Count; k++)
                    {
                        int k1 = (k + 1) % o.Count;
                        // yellow and black bands, 0.5 m each from the tip, on the kerb's side and top near each end
                        float d = Mathf.Min((us[k] + us[k1]) / 2f - u0, u1 - (us[k] + us[k1]) / 2f);
                        var m = d < IsleBand * IsleBands ? ((int)(d / IsleBand) % 2 == 0 ? yellowBand : blackBand) : kerb;
                        isles.WallPiece(m, o[k], o[k1], 0f, IsleH, front);
                        isles.Flat(m, new List<Vector2> { o[k], o[k1], i[k1], i[k] }, IsleH);
                        isles.WallPiece(kerb, i[k], i[k1], IsleH - .03f, IsleH, !front);
                    }
                    isles.Flat(soil, i, IsleH - .03f);

                    // a diamond marker just in from each tip, facing along the arm
                    foreach (float u in new[] { u0 + .55f, u1 - .55f })
                    {
                        var go = Child(markers, $"警示標記_{(s < 0 ? "西" : "東")}_{++markerCount:D2}").gameObject;
                        var p = Arm(s, u, cm);
                        go.transform.SetPositionAndRotation(Point(p.x, p.y, IsleH),
                            Quaternion.LookRotation(new Vector3(Cos, 0f, -Sin)));
                        go.transform.localScale = Vector3.one;
                        if (!go.TryGetComponent<MeshFilter>(out var mf)) mf = go.AddComponent<MeshFilter>();
                        if (!go.TryGetComponent<MeshRenderer>(out var mr)) mr = go.AddComponent<MeshRenderer>();
                        if (!go.TryGetComponent<BoxCollider>(out var bc)) bc = go.AddComponent<BoxCollider>();
                        mf.sharedMesh = markerMesh;
                        mr.sharedMaterials = markerMats;
                        bc.center = new Vector3(0f, .55f, 0f);
                        bc.size = new Vector3(.48f, 1.1f, .12f);
                        go.isStatic = true;
                    }

                    // low shrubs packed along the middle of the divider, clear of the painted ends: mostly green and
                    // covered in small yellow flowers as in the photos, now and then a run of golden-leaved ones
                    int run = 0; bool gold = false;
                    for (float u = u0 + 1.3f + R(rng, 0f, .2f); u < u1 - 1.3f; u += R(rng, .42f, .56f))
                    {
                        if (run-- <= 0) { gold = !gold && rng.NextDouble() < .3; run = gold ? (int)R(rng, 3f, 6f) : (int)R(rng, 8f, 20f); }
                        float br = R(rng, .34f, .46f), h = R(rng, .34f, .5f);
                        var p = Arm(s, u, cm + R(rng, -.08f, .08f));
                        Bush(shrubs, gold ? 1 : 0, Point(p.x, p.y, IsleH - .03f), br, h, rng, gold ? 0 : (int)R(rng, 16f, 24f), 2);
                    }
                }
            var mesh = shrubs.ToMesh(s < 0 ? "CampusArmShrubs_W" : "CampusArmShrubs_E");
            SetMesh(group, s < 0 ? "植栽_西側支線" : "植栽_東側支線", mesh.name, mesh, new[]
            {
                CampusMat("CampusHedge_IsleGreen", new Color(.2f, .36f, .1f)),
                LoadMaterial("Assets/Materials/Campus/CampusHedge_Golden.mat"),
                CampusMat("CampusHedge_YellowFlower", new Color(.96f, .76f, .1f)),
            }, collider: false);
        }
        SetMesh(group, "分隔島", "CampusArmIslands", isles, collider: true);
    }

    static float R(System.Random rng, float lo, float hi) => lo + (float)rng.NextDouble() * (hi - lo);

    // A stadium (both ends round) from tip u0 to tip u1, centred on c = cm, radius r, as (u, c) points going round.
    // Points on the straight sides at every band edge near the tips, so the painted bands meet the plain kerb there;
    // us = each point's u. The same number of points for any r, so two of them line up (the kerb top's ring).
    static List<Vector2> Stadium(float u0, float u1, float cm, float r, out List<float> us)
    {
        const int arc = 12;
        float r0 = (ArmIsle1 - ArmIsle0) / 2f;   // the outer radius: the ends' centres stay put for the inner ring
        var pts = new List<Vector2>();
        var sides = new List<float>();
        for (int k = 1; k <= IsleBands; k++) sides.Add(u0 + k * IsleBand);
        for (int k = IsleBands; k >= 1; k--) sides.Add(u1 - k * IsleBand);
        sides = sides.Where(u => u > u0 + r0 + .01f && u < u1 - r0 - .01f).ToList();
        for (int k = 0; k <= arc; k++)
        {
            float t = Mathf.PI / 2f + Mathf.PI * k / arc;                 // round the u0 end: +c side → tip → −c side
            pts.Add(new Vector2(u0 + r0 + r * Mathf.Cos(t), cm + r * Mathf.Sin(t)));
        }
        foreach (float u in sides) pts.Add(new Vector2(u, cm - r));
        for (int k = 0; k <= arc; k++)
        {
            float t = -Mathf.PI / 2f + Mathf.PI * k / arc;                // round the u1 end: −c side → tip → +c side
            pts.Add(new Vector2(u1 - r0 + r * Mathf.Cos(t), cm + r * Mathf.Sin(t)));
        }
        for (int k = sides.Count - 1; k >= 0; k--) pts.Add(new Vector2(sides[k], cm + r));
        us = pts.Select(p => p.x).ToList();
        return pts;
    }

    // ───────────────────────── speed humps ─────────────────────────

    // 4 cm humps, 1.2 m deep, across the whole road (|c| < 8.75): rising over 0.3 m, painted in 0.3 m yellow and black
    // diagonal stripes. Visual only (no collider), so the bike just rolls through them.
    static void ArmHumps(Transform root)
    {
        var black = RefugeIsland.Black();
        var mb = new MB();
        foreach (int s in new[] { -1, 1 })
            foreach (float h0 in new[] { ArmHumps0, MidCw - MidHumpOut, MidCw + MidHumpOut - HumpDepth })
            {
                float h1 = h0 + HumpDepth, c0 = -XHw + .25f, c1 = XHw - .25f;
                float Height(Vector2 ab) => .012f + HumpH * Mathf.Clamp01(Mathf.Min(Mathf.Abs(ab.y) - h0, h1 - Mathf.Abs(ab.y)) / HumpRamp);
                var bands = new[] { (h0, h0 + HumpRamp), (h0 + HumpRamp, h1 - HumpRamp), (h1 - HumpRamp, h1) };
                int k0 = Mathf.FloorToInt((c0 - HumpDepth) / HumpStripe) - 1, k1 = Mathf.CeilToInt(c1 / HumpStripe) + 1;
                for (int k = k0; k <= k1; k++)
                {
                    float c = k * HumpStripe;
                    var stripe = new List<Vector2>
                    {
                        new(h0, c), new(h0, c + HumpStripe), new(h1, c + HumpStripe + HumpDepth), new(h1, c + HumpDepth),
                    };
                    stripe = Clip(Clip(stripe, new Vector2(0f, 1f), c0), new Vector2(0f, -1f), -c1);
                    foreach (var (b0, b1) in bands)
                    {
                        var piece = Clip(Clip(stripe, new Vector2(1f, 0f), b0), new Vector2(-1f, 0f), -b1);
                        if (piece.Count < 3) continue;
                        mb.Flat((k & 1) == 0 ? yellow : black, piece.Select(p => Arm(s, p.x, p.y)).ToList(), Height);
                    }
                }
            }
        SetMesh(Child(root, "校內支線分隔島"), "減速丘", "CampusArmHumps", mb);
    }

    // the part of a convex polygon where n·p ≥ k
    static List<Vector2> Clip(List<Vector2> poly, Vector2 n, float k)
    {
        var res = new List<Vector2>();
        for (int i = 0; i < poly.Count; i++)
        {
            Vector2 p = poly[i], q = poly[(i + 1) % poly.Count];
            float dp = Vector2.Dot(n, p) - k, dq = Vector2.Dot(n, q) - k;
            if (dp >= 0f) res.Add(p);
            if ((dp >= 0f) != (dq >= 0f)) res.Add(Vector2.Lerp(p, q, dp / (dp - dq)));
        }
        return res;
    }

    // ───────────────────────── 慢 ─────────────────────────

    // 慢 in the car lane 7 m before each hump, upright for the drivers coming to it; 1.8 m wide, stretched to 3 m
    static void ArmSlowText(Transform root)
    {
        var group = Child(Child(root, "校內支線分隔島"), "慢");
        foreach (int s in new[] { -1, 1 })
        {
            // (u, direction of travel along b): away from the avenue before the crosswalk; towards it before the
            // crosswalk and before the hump by the crossroad
            var spots = new[] { (MidCw - MidHumpOut - 7f, s), (MidCw + MidHumpOut + 7f, -s), (ArmHumps0 + HumpDepth + 7f, -s) };
            for (int i = 0; i < spots.Length; i++)
            {
                var (u, t) = spots[i];
                var go = Child(group, $"慢_{(s < 0 ? "西" : "東")}_{i + 1}").gameObject;
                if (!go.TryGetComponent<TextMeshPro>(out var text)) text = go.AddComponent<TextMeshPro>();
                var p = Arm(s, u, -t * ArmCarLaneC);
                go.transform.SetPositionAndRotation(Point(p.x, p.y, .016f), Quaternion.Euler(90f, t > 0 ? 110f : 290f, 0f));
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
        }
    }

    // ───────────────────────── meshes ─────────────────────────

    // vertices, normals and one triangle list per material, in world space
    sealed class Solid
    {
        public readonly List<Vector3> v = new(), n = new();
        public readonly List<int>[] t;
        public Solid(int materials) => t = Enumerable.Range(0, materials).Select(_ => new List<int>()).ToArray();

        // a triangle facing `outward`
        public void Tri(int sub, int a, int b, int c, Vector3 outward)
        {
            if (Vector3.Dot(Vector3.Cross(v[b] - v[a], v[c] - v[a]), outward) < 0f) (b, c) = (c, b);
            t[sub].AddRange(new[] { a, b, c });
        }

        public int Add(Vector3 p, Vector3 normal) { v.Add(p); n.Add(normal); return v.Count - 1; }

        public Mesh ToMesh(string name)
        {
            var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(v);
            mesh.SetNormals(n);
            mesh.SetUVs(0, new Vector2[v.Count]);
            mesh.subMeshCount = t.Length;
            for (int i = 0; i < t.Length; i++) mesh.SetTriangles(t[i], i);
            mesh.RecalculateBounds();
            return mesh;
        }
    }

    // The yellow diamond on a post at the dividers' ends, in its own frame (z = along the arm, both faces the same):
    // a 1.05 m silver post, a 0.46 m yellow diamond with four black dots. Materials: post, yellow, black.
    static Mesh MarkerMesh()
    {
        var m = new Solid(3);
        const int sides = 8;
        const float pr = .035f, top = 1.05f, cy = .8f, half = .23f, face = .045f, dot = .045f, dotOff = .1f;
        for (int i = 0; i < sides; i++)
        {
            float a0 = i * Mathf.PI * 2f / sides, a1 = (i + 1) * Mathf.PI * 2f / sides;
            Vector3 d0 = new(Mathf.Cos(a0), 0f, Mathf.Sin(a0)), d1 = new(Mathf.Cos(a1), 0f, Mathf.Sin(a1));
            int p0 = m.Add(d0 * pr, d0), p1 = m.Add(d1 * pr, d1), p2 = m.Add(d1 * pr + Vector3.up * top, d1), p3 = m.Add(d0 * pr + Vector3.up * top, d0);
            m.Tri(0, p0, p1, p2, d0 + d1); m.Tri(0, p0, p2, p3, d0 + d1);
            int c = m.Add(Vector3.up * top, Vector3.up), q0 = m.Add(d0 * pr + Vector3.up * top, Vector3.up), q1 = m.Add(d1 * pr + Vector3.up * top, Vector3.up);
            m.Tri(0, c, q0, q1, Vector3.up);
        }
        void Diamond(int sub, float x, float y, float r, float z)
        {
            var nz = new Vector3(0f, 0f, Mathf.Sign(z));
            int a = m.Add(new Vector3(x, y + r, z), nz), b = m.Add(new Vector3(x + r, y, z), nz),
                c = m.Add(new Vector3(x, y - r, z), nz), d = m.Add(new Vector3(x - r, y, z), nz);
            m.Tri(sub, a, b, c, nz); m.Tri(sub, a, c, d, nz);
        }
        foreach (float z in new[] { face, -face })
        {
            Diamond(1, 0f, cy, half, z);
            foreach (var (x, y) in new[] { (dotOff, 0f), (-dotOff, 0f), (0f, dotOff), (0f, -dotOff) })
                Diamond(2, x, cy + y, dot, z + Mathf.Sign(z) * .002f);
        }
        // the board's thin edges, so it doesn't vanish seen side on
        var e = new[] { new Vector2(0f, half), new Vector2(half, 0f), new Vector2(0f, -half), new Vector2(-half, 0f) };
        for (int i = 0; i < 4; i++)
        {
            Vector2 p = e[i], q = e[(i + 1) % 4];
            var outward = new Vector3((p.x + q.x) / 2f, (p.y + q.y) / 2f, 0f).normalized;
            int a = m.Add(new Vector3(p.x, cy + p.y, face), outward), b = m.Add(new Vector3(q.x, cy + q.y, face), outward),
                c = m.Add(new Vector3(q.x, cy + q.y, -face), outward), d = m.Add(new Vector3(p.x, cy + p.y, -face), outward);
            m.Tri(1, a, b, c, outward); m.Tri(1, a, c, d, outward);
        }
        return m.ToMesh("CampusArmIslandMarker");
    }

    // a plain lit colour in Assets/Materials/Campus (made once; later edits in the Inspector are kept)
    static Material CampusMat(string name, Color color)
    {
        string path = $"Assets/Materials/Campus/{name}.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat) return mat;
        mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        mat.SetColor("_BaseColor", color);
        mat.SetFloat("_Smoothness", .18f);
        mat.enableInstancing = true;
        AssetDatabase.CreateAsset(mat, path);
        return mat;
    }

    static Vector3[] icoV; static int[] icoT;

    // a lumpy dome of leaves (an icosphere squashed onto the soil), with small yellow flowers on its upper half
    // (the same shrub as CampusFrontageBuilder's planting beds)
    static void Bush(Solid m, int sub, Vector3 foot, float r, float h, System.Random rng, int flowers, int flowerSub)
    {
        if (icoV == null) Icosphere(out icoV, out icoT);
        int k = m.v.Count;
        float seed = (float)rng.NextDouble() * 100f;
        foreach (var d in icoV)
        {
            float lump = 1f + .16f * Mathf.Sin(d.x * 5.1f + seed) * Mathf.Cos(d.z * 4.3f + seed * .7f) + .1f * Mathf.Sin(d.y * 7f + seed)
                         + .12f * ((float)rng.NextDouble() - .5f);
            float y = d.y < -.3f ? -.3f : d.y;
            m.Add(foot + new Vector3(d.x * r * lump, (y + .3f) / 1.3f * h, d.z * r * lump), new Vector3(d.x, Mathf.Max(d.y, .1f) + .3f, d.z).normalized);
        }
        foreach (int t in icoT) m.t[sub].Add(k + t);
        for (int f = 0; f < flowers; f++)
        {
            float az = (float)rng.NextDouble() * Mathf.PI * 2f, el = .25f + (float)rng.NextDouble() * 1.1f;
            var dir = new Vector3(Mathf.Cos(az) * Mathf.Cos(el), Mathf.Sin(el), Mathf.Sin(az) * Mathf.Cos(el));
            var p = foot + new Vector3(dir.x * r * 1.03f, (dir.y + .3f) / 1.3f * h * 1.03f, dir.z * r * 1.03f);
            Octa(m, flowerSub, p, .036f + (float)rng.NextDouble() * .022f);
        }
    }

    static void Octa(Solid m, int sub, Vector3 c, float s)
    {
        var axes = new[] { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
        int k = m.v.Count;
        foreach (var a in axes) m.Add(c + a * s, a);
        int[] faces = { 0, 2, 4, 2, 1, 4, 1, 3, 4, 3, 0, 4, 2, 0, 5, 1, 2, 5, 3, 1, 5, 0, 3, 5 };
        for (int i = 0; i < faces.Length; i += 3)
            m.Tri(sub, k + faces[i], k + faces[i + 1], k + faces[i + 2],
                m.v[k + faces[i]] + m.v[k + faces[i + 1]] + m.v[k + faces[i + 2]] - 3f * c);
    }

    static void Icosphere(out Vector3[] v, out int[] t)
    {
        float p = (1f + Mathf.Sqrt(5f)) / 2f;
        var vs = new List<Vector3>
        {
            new(-1, p, 0), new(1, p, 0), new(-1, -p, 0), new(1, -p, 0), new(0, -1, p), new(0, 1, p),
            new(0, -1, -p), new(0, 1, -p), new(p, 0, -1), new(p, 0, 1), new(-p, 0, -1), new(-p, 0, 1),
        };
        for (int i = 0; i < vs.Count; i++) vs[i] = vs[i].normalized;
        int[] f =
        {
            0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
            3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
        };
        var mid = new Dictionary<long, int>();
        int Mid(int a, int b)
        {
            long key = Mathf.Min(a, b) * 1000L + Mathf.Max(a, b);
            if (mid.TryGetValue(key, out int m)) return m;
            vs.Add(((vs[a] + vs[b]) / 2f).normalized);
            return mid[key] = vs.Count - 1;
        }
        var tris = new List<int>();
        for (int i = 0; i < f.Length; i += 3)
        {
            int a = f[i], b = f[i + 1], c = f[i + 2], ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
            tris.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
        }
        v = vs.ToArray();
        for (int i = 0; i < tris.Count; i += 3)
        {
            var nrm = Vector3.Cross(v[tris[i + 1]] - v[tris[i]], v[tris[i + 2]] - v[tris[i]]);
            if (Vector3.Dot(nrm, v[tris[i]]) < 0f) (tris[i + 1], tris[i + 2]) = (tris[i + 2], tris[i + 1]);
        }
        t = tris.ToArray();
    }
}
