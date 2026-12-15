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
    static IEnumerable<(float u0, float u1)> IsleRuns(int side) => new[] { (IsleNear, MidCw - MidIsleGap), (MidCw + MidIsleGap, side < 0 ? WestLimit - 5f : IsleFar) };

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
        var paint = new MB();
        var group = Child(root, "校內支線分隔島");
        var markers = Child(group, "警示標記");
        var markerMesh = StoreMesh("CampusArmIslandMarker", MarkerMesh());
        var markerMats = MarkerMaterials();
        int markerCount = 0;

        foreach (int s in new[] { -1, 1 })
        {
            var rng = new System.Random(s > 0 ? 7321 : 1913);
            var shrubs = new Solid(4);
            foreach (int side in new[] { -1, 1 })
                foreach (var (u0, u1) in IsleRuns(s))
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

                    // a yellow line painted on the road round the island, 0.3 m off its kerb (as in the photos)
                    var ring0 = Stadium(u0, u1, cm, r + IsleLineGap, out _).Select(p => Arm(s, p.x, p.y)).ToList();
                    var ring1 = Stadium(u0, u1, cm, r + IsleLineGap + IsleLineWidth, out _).Select(p => Arm(s, p.x, p.y)).ToList();
                    for (int k = 0; k < ring0.Count; k++)
                    {
                        int k1 = (k + 1) % ring0.Count;
                        paint.Flat(yellow, new List<Vector2> { ring0[k], ring0[k1], ring1[k1], ring1[k] });
                    }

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

                    // the bed inside the kerb: creeping daisy from kerb to kerb, dotted with small yellow flowers
                    // (PlantBed), the same end centres as the kerb's inner ring
                    var a0 = Arm(s, u0, cm);
                    var a1 = Arm(s, u1, cm);
                    Vector2 w0 = World(a0.x, a0.y), w1 = World(a1.x, a1.y);
                    PlantBed(shrubs, (w0 + w1) / 2f, (w1 - w0).normalized, (u1 - u0) / 2f - IsleRim, r - IsleRim,
                             Point(a0.x, a0.y, IsleH - .03f).y, FlowerBed, rng);
                }
            var mesh = shrubs.ToMesh(s < 0 ? "CampusArmShrubs_W" : "CampusArmShrubs_E");
            SetMesh(group, s < 0 ? "植栽_西側支線" : "植栽_東側支線", mesh.name, mesh, BedMaterials(), collider: false);
        }
        SetMesh(group, "分隔島", "CampusArmIslands", isles, collider: true);
        SetMesh(group, "黃線", "CampusArmIsleLines", paint);
    }

    // the yellow line round every island: this far off the kerb, this wide
    const float IsleLineGap = .3f, IsleLineWidth = .12f;

    // the island-end marker's materials: white, yellow, black (MarkerMesh)
    static Material[] MarkerMaterials() => new[]
    {
        CampusMat("CampusMarker_White", new Color(.9f, .9f, .88f)), RefugeIsland.Yellow(), RefugeIsland.Black(),
    };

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
        public readonly List<Vector2> uv = new();
        public readonly List<int>[] t;
        public Solid(int materials) => t = Enumerable.Range(0, materials).Select(_ => new List<int>()).ToArray();

        // a triangle facing `outward`
        public void Tri(int sub, int a, int b, int c, Vector3 outward)
        {
            if (Vector3.Dot(Vector3.Cross(v[b] - v[a], v[c] - v[a]), outward) < 0f) (b, c) = (c, b);
            t[sub].AddRange(new[] { a, b, c });
        }

        public int Add(Vector3 p, Vector3 normal) => Add(p, normal, Vector2.zero);
        public int Add(Vector3 p, Vector3 normal, Vector2 texcoord) { v.Add(p); n.Add(normal); uv.Add(texcoord); return v.Count - 1; }

        public Mesh ToMesh(string name)
        {
            var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(v);
            mesh.SetNormals(n);
            mesh.SetUVs(0, uv);
            mesh.subMeshCount = t.Length;
            for (int i = 0; i < t.Length; i++) mesh.SetTriangles(t[i], i);
            mesh.RecalculateBounds();
            return mesh;
        }
    }

    // The marker at the islands' ends, as in the photos, in its own frame (z = along the road, both faces the same): a
    // black diamond board (0.46 m tip to tip) with nine round yellow reflectors, on a post painted in black and white
    // bands, a round yellow reflector at its foot. Materials: white, yellow, black (MarkerMaterials).
    static Mesh MarkerMesh()
    {
        var m = new Solid(3);
        const int sides = 8;
        const float pr = .035f, top = 1.05f, cy = .8f, half = .23f, face = .03f, band = .13f;
        const float dot = .04f, dotStep = .1f / 1.41421356f, foot = .13f, footR = .05f;
        for (int i = 0; i < sides; i++)
        {
            float a0 = i * Mathf.PI * 2f / sides, a1 = (i + 1) * Mathf.PI * 2f / sides;
            Vector3 d0 = new(Mathf.Cos(a0), 0f, Mathf.Sin(a0)), d1 = new(Mathf.Cos(a1), 0f, Mathf.Sin(a1));
            // the post in bands from the ground up: black, white, black, ...
            for (int k = 0; k * band < top; k++)
            {
                float y0 = k * band, y1 = Mathf.Min(top, (k + 1) * band);
                int sub = k % 2 == 0 ? 2 : 0;
                int p0 = m.Add(d0 * pr + Vector3.up * y0, d0), p1 = m.Add(d1 * pr + Vector3.up * y0, d1),
                    p2 = m.Add(d1 * pr + Vector3.up * y1, d1), p3 = m.Add(d0 * pr + Vector3.up * y1, d0);
                m.Tri(sub, p0, p1, p2, d0 + d1); m.Tri(sub, p0, p2, p3, d0 + d1);
            }
            int c = m.Add(Vector3.up * top, Vector3.up), q0 = m.Add(d0 * pr + Vector3.up * top, Vector3.up), q1 = m.Add(d1 * pr + Vector3.up * top, Vector3.up);
            m.Tri(2, c, q0, q1, Vector3.up);
        }
        void Diamond(int sub, float x, float y, float r, float z)
        {
            var nz = new Vector3(0f, 0f, Mathf.Sign(z));
            int a = m.Add(new Vector3(x, y + r, z), nz), b = m.Add(new Vector3(x + r, y, z), nz),
                c = m.Add(new Vector3(x, y - r, z), nz), d = m.Add(new Vector3(x - r, y, z), nz);
            m.Tri(sub, a, b, c, nz); m.Tri(sub, a, c, d, nz);
        }
        void Disc(int sub, float x, float y, float r, float z)
        {
            var nz = new Vector3(0f, 0f, Mathf.Sign(z));
            int centre = m.Add(new Vector3(x, y, z), nz);
            for (int k = 0; k < 10; k++)
            {
                float t0 = k * Mathf.PI / 5f, t1 = (k + 1) * Mathf.PI / 5f;
                int e0 = m.Add(new Vector3(x + r * Mathf.Cos(t0), y + r * Mathf.Sin(t0), z), nz);
                int e1 = m.Add(new Vector3(x + r * Mathf.Cos(t1), y + r * Mathf.Sin(t1), z), nz);
                m.Tri(sub, centre, e0, e1, nz);
            }
        }
        foreach (float z in new[] { face, -face })
        {
            Diamond(2, 0f, cy, half, z);
            // nine reflectors on a grid turned 45° with the board
            for (int i = -1; i <= 1; i++)
                for (int j = -1; j <= 1; j++)
                    Disc(1, (i - j) * dotStep, cy + (i + j) * dotStep, dot, z + Mathf.Sign(z) * .002f);
            Disc(1, 0f, foot, footR, Mathf.Sign(z) * (pr + .004f));
        }
        // the board's thin edges, so it doesn't vanish seen side on
        var e = new[] { new Vector2(0f, half), new Vector2(half, 0f), new Vector2(0f, -half), new Vector2(-half, 0f) };
        for (int i = 0; i < 4; i++)
        {
            Vector2 p = e[i], q = e[(i + 1) % 4];
            var outward = new Vector3((p.x + q.x) / 2f, (p.y + q.y) / 2f, 0f).normalized;
            int a = m.Add(new Vector3(p.x, cy + p.y, face), outward), b = m.Add(new Vector3(q.x, cy + q.y, face), outward),
                c = m.Add(new Vector3(q.x, cy + q.y, -face), outward), d = m.Add(new Vector3(p.x, cy + p.y, -face), outward);
            m.Tri(2, a, b, c, outward); m.Tri(2, a, c, d, outward);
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
}
