using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;
using Random = System.Random;

// TreeBuilder, part: mesh data, skeleton growth and geometry. Moved unchanged from TreeBuilder.cs.
public static partial class TreeBuilder
{
    // ───────────────────────── meshes ─────────────────────────

    class Crown
    {
        public Vector3 C, R;
        public float Ellip(Vector3 p) { var d = p - C; return Mathf.Sqrt(Sq(d.x / R.x) + Sq(d.y / R.y) + Sq(d.z / R.z)); }
        public Vector3 Normal(Vector3 p)
        {
            var d = p - C;
            var n = new Vector3(d.x / (R.x * R.x), d.y / (R.y * R.y), d.z / (R.z * R.z));
            return n.sqrMagnitude < 1e-8f ? Vector3.up : n.normalized;
        }
        // where the ray from the centre in direction d leaves the crown
        public Vector3 Surface(Vector3 d)
        {
            d.Normalize();
            return C + d / Mathf.Sqrt(Sq(d.x / R.x) + Sq(d.y / R.y) + Sq(d.z / R.z));
        }
        public Vector3 Inside(Vector3 p, float max) { float e = Ellip(p); return e > max ? C + (p - C) * (max / e) : p; }
    }

    class Limb
    {
        public readonly List<Vector3> P = new();
        public readonly List<float> Rad = new();
        public int Level;            // 0 trunk, 1 main branch, 2 side branch, 3 twig
        public float Phase;
    }

    class Clump { public Vector3 C; public float R; }

    class Tree
    {
        public Crown Crown;
        public readonly List<Limb> Limbs = new();
        public readonly List<Clump> Clumps = new();
    }

    class MeshData
    {
        public readonly List<Vector3> V = new(), N = new();
        public readonly List<Vector2> UV = new();
        public readonly List<Color> C = new();
        public readonly List<int> Bark = new(), Leaves = new();
    }

    static Mesh[] Meshes(Species sp)
    {
        var tree = Grow(sp, new Random(sp.Seed));
        var lods = new Mesh[3];
        //                         sides trunk/branch/side/twig    cards  card size  core size  core detail
        // close up only cards (a solid inner crown shows as smeared balls from underneath); further away a darker
        // solid inner crown keeps the tree from going see-through with fewer, bigger cards
        lods[0] = Build(sp, tree, 0, new[] { 12, 7, 5, 4 }, 1f, 1f, 0f, 1, new Random(sp.Seed + 1));
        lods[1] = Build(sp, tree, 1, new[] { 7, 5, 4, 0 }, .34f, 1.6f, .55f, sp.Grove ? 0 : 1, new Random(sp.Seed + 2));
        lods[2] = Build(sp, tree, 2, new[] { 5, 4, 0, 0 }, .1f, 2.7f, .78f, sp.Grove ? 0 : 1, new Random(sp.Seed + 3));
        return lods;
    }

    static Mesh Build(Species sp, Tree tree, int lod, int[] sides, float cardShare, float cardScale, float coreScale, int coreDetail, Random rng)
    {
        var m = new MeshData();
        var cr = tree.Crown;
        foreach (var limb in tree.Limbs)
        {
            int s = sides[limb.Level];
            if (s == 0) continue;
            var pts = limb.P;
            var rad = limb.Rad;
            if (lod > 0 && pts.Count > 6)   // fewer rings further away
            {
                var p2 = new List<Vector3>(); var r2 = new List<float>();
                for (int i = 0; i < pts.Count; i += lod == 1 ? 2 : 3) { p2.Add(pts[i]); r2.Add(rad[i]); }
                if (p2[^1] != pts[^1]) { p2.Add(pts[^1]); r2.Add(rad[^1]); }
                pts = p2; rad = r2;
            }
            Tube(m, cr, pts, rad, s, limb.Level == 0 ? 2f : 1f, limb.Level == 0, limb.Level, limb.Phase);
        }

        // leaf cards, spread over the clumps by their surface
        float area = 0f;
        foreach (var c in tree.Clumps) area += c.R * c.R;
        int total = Mathf.Max(18, Mathf.RoundToInt(sp.Cards * cardShare));
        foreach (var c in tree.Clumps)
        {
            int n = Mathf.Max(1, Mathf.RoundToInt(total * c.R * c.R / area));
            for (int k = 0; k < n; k++) Card(m, cr, c, sp.CardSize * cardScale, rng);
            if (coreScale > 0f) Core(m, cr, c, coreScale, coreDetail, rng);
        }

        var mesh = new Mesh { name = $"{sp.Prefab}_LOD{lod}" };
        mesh.SetVertices(m.V);
        mesh.SetNormals(m.N);
        mesh.SetUVs(0, m.UV);
        mesh.SetColors(m.C);
        mesh.subMeshCount = 2;
        mesh.SetTriangles(m.Bark, 0);
        mesh.SetTriangles(m.Leaves, 1);
        mesh.RecalculateTangents();
        mesh.RecalculateBounds();
        // room for the crown's per-tree stretch / lean / bumps and the wind (done in the shader)
        var b = mesh.bounds;
        b.Expand(new Vector3(2.4f, 1.6f, 2.4f));
        mesh.bounds = b;
        return SaveMesh(mesh);
    }

    static Mesh SaveMesh(Mesh mesh)
    {
        var existing = AssetDatabase.LoadAllAssetsAtPath(MeshPath);
        if (existing.Length == 0)
        {
            AssetDatabase.CreateAsset(mesh, MeshPath);
            return mesh;
        }
        foreach (var o in existing)
            if (o is Mesh old && old.name == mesh.name)
            {
                // fill the old mesh in place: the prefab keeps pointing at it
                old.Clear();
                old.SetVertices(mesh.vertices);
                old.SetNormals(mesh.normals);
                old.SetTangents(mesh.tangents);
                old.SetUVs(0, mesh.uv);
                old.SetColors(mesh.colors);
                old.subMeshCount = 2;
                old.SetTriangles(mesh.GetTriangles(0), 0);
                old.SetTriangles(mesh.GetTriangles(1), 1);
                old.bounds = mesh.bounds;
                EditorUtility.SetDirty(old);
                Object.DestroyImmediate(mesh);
                return old;
            }
        AssetDatabase.AddObjectToAsset(mesh, MeshPath);
        return mesh;
    }

    // ── growing the skeleton ──

    static Tree Grow(Species sp, Random rng)
    {
        float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
        var cr = new Crown { C = sp.CrownCenter, R = sp.CrownRadius };
        var tree = new Tree { Crown = cr };

        // trunk: from just under the ground up into the crown, a gentle bend and lean, thinning past the fork
        var trunk = new Limb { Level = 0, Phase = R(0f, 6.28f) };
        float top = cr.C.y + cr.R.y * .45f;
        var lean = new Vector3(R(-1f, 1f), 0f, R(-1f, 1f)).normalized * sp.Lean;
        float ph1 = R(0f, 6.28f), ph2 = R(0f, 6.28f);
        const int rings = 26;
        for (int i = 0; i <= rings; i++)
        {
            float t = Mathf.Pow(i / (float)rings, 1.35f);   // closer rings at the foot (root flare)
            float y = Mathf.Lerp(-.15f, top, t);
            float k = Mathf.Clamp01(y / top);
            var off = lean * k * k + new Vector3(Mathf.Sin(y * 1.3f + ph1), 0f, Mathf.Cos(y * 1.1f + ph2)) * .06f * k;
            trunk.P.Add(new Vector3(off.x, y, off.z));
            trunk.Rad.Add(TrunkRadius(sp, y, top));
        }
        tree.Limbs.Add(trunk);
        // the leader's top carries a clump
        tree.Clumps.Add(new Clump { C = cr.Inside(trunk.P[^1] + Vector3.up * .3f, .8f), R = sp.ClumpRadius * R(1f, 1.2f) });

        // main branches: golden-angle spiral up the fork, rising and then spreading to the crown's outer part
        int B = sp.MainBranches;
        float az0 = R(0f, 360f);
        var mains = new List<(Limb limb, float az, float elev)>();
        for (int b = 0; b < B; b++)
        {
            float h = sp.ForkHeight + b / (float)B * (top - sp.ForkHeight) * .5f + R(-.12f, .12f);
            var s = OnLimb(trunk, h);
            float az = az0 + b * 137.5f + R(-18f, 18f);
            float elev = R(-.05f, .45f) + b / (float)B * .35f;
            var dir = new Vector3(Mathf.Cos(az * Mathf.Deg2Rad), elev, Mathf.Sin(az * Mathf.Deg2Rad));
            var e = cr.C + (cr.Surface(dir) - cr.C) * R(.62f, .8f);
            float r0 = TrunkRadius(sp, h, top) * R(.55f, .68f);
            var limb = Curve(s, e, r0, .022f, 11, 1, R(0f, 6.28f), .55f, rng);
            tree.Limbs.Add(limb);
            tree.Clumps.Add(new Clump { C = e, R = sp.ClumpRadius * R(1f, 1.25f) });
            mains.Add((limb, az, elev));
        }

        // side branches off each main branch, fanning out to their own part of the crown
        foreach (var (limb, az, elev) in mains)
        {
            int n = 2 + rng.Next(2);
            for (int k = 0; k < n; k++)
            {
                float t = R(.3f, .75f);
                var s = Along(limb, t, out float rAt);
                float a2 = az + (k % 2 == 0 ? 1 : -1) * R(28f, 60f);
                var dir = new Vector3(Mathf.Cos(a2 * Mathf.Deg2Rad), elev + R(-.35f, .4f), Mathf.Sin(a2 * Mathf.Deg2Rad));
                var e = cr.C + (cr.Surface(dir) - cr.C) * R(.68f, .86f);
                var side = Curve(s, e, rAt * R(.55f, .7f), .015f, 8, 2, R(0f, 6.28f), .3f, rng);
                tree.Limbs.Add(side);
                tree.Clumps.Add(new Clump { C = e, R = sp.ClumpRadius * R(.85f, 1.1f) });
            }
        }

        // fill the gaps in the crown with more clumps, each on a twig from the nearest branch
        int guard = 0;
        while (tree.Clumps.Count < sp.Clumps && guard++ < 400)
        {
            var dir = new Vector3(R(-1f, 1f), R(-.55f, 1f), R(-1f, 1f));
            if (dir.sqrMagnitude < .05f) continue;
            var p = cr.C + (cr.Surface(dir) - cr.C) * R(.55f, .8f);
            bool close = false;
            foreach (var c in tree.Clumps) if ((c.C - p).magnitude < 1.05f) { close = true; break; }
            if (close) continue;
            tree.Clumps.Add(new Clump { C = p, R = sp.ClumpRadius * R(.8f, 1.05f) });
            var (from, rFrom) = Nearest(tree, p);
            tree.Limbs.Add(Curve(from, p, Mathf.Min(rFrom * .7f, .035f), .01f, 5, 3, R(0f, 6.28f), .15f, rng));
        }
        return tree;
    }

    static float TrunkRadius(Species sp, float y, float top)
    {
        float r = sp.TrunkRadius * (1.1f - .1f * Mathf.Clamp01(y / sp.ForkHeight));
        if (y > sp.ForkHeight) r *= Mathf.Lerp(1f, .18f, Mathf.InverseLerp(sp.ForkHeight, top, y));   // the leader thins out
        return r;
    }

    // point of a limb at height h (the trunk goes up)
    static Vector3 OnLimb(Limb l, float h)
    {
        for (int i = 1; i < l.P.Count; i++)
            if (l.P[i].y >= h) return Vector3.Lerp(l.P[i - 1], l.P[i], Mathf.InverseLerp(l.P[i - 1].y, l.P[i].y, h));
        return l.P[^1];
    }

    static Vector3 Along(Limb l, float t, out float radius)
    {
        float f = t * (l.P.Count - 1);
        int i = Mathf.Min((int)f, l.P.Count - 2);
        float u = f - i;
        radius = Mathf.Lerp(l.Rad[i], l.Rad[i + 1], u);
        return Vector3.Lerp(l.P[i], l.P[i + 1], u);
    }

    static (Vector3 p, float r) Nearest(Tree tree, Vector3 to)
    {
        var best = tree.Limbs[0].P[^1];
        float bestR = tree.Limbs[0].Rad[^1], bestD = float.MaxValue;
        foreach (var l in tree.Limbs)
        {
            if (l.Level == 0 || l.Level == 3) continue;
            for (int i = 0; i < l.P.Count; i++)
            {
                if (l.Rad[i] < .02f) continue;
                float d = (l.P[i] - to).sqrMagnitude;
                if (d < bestD) { bestD = d; best = l.P[i]; bestR = l.Rad[i]; }
            }
        }
        return (best, bestR);
    }

    // a branch from s to e: first up, then out (control point raised), with a small wobble; radius r0 → r1
    static Limb Curve(Vector3 s, Vector3 e, float r0, float r1, int segs, int level, float phase, float rise, Random rng)
    {
        float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
        var l = new Limb { Level = level, Phase = phase };
        var d = e - s;
        float len = d.magnitude;
        var flat = new Vector3(d.x, 0f, d.z).normalized;
        var c = s + (Vector3.up * rise + flat * (1f - rise)).normalized * len * .45f;
        var side = Vector3.Cross(d.normalized, Vector3.up);
        if (side.sqrMagnitude < .01f) side = Vector3.right;
        side.Normalize();
        float wob = R(.04f, .1f) * len * .15f;
        for (int i = 0; i <= segs; i++)
        {
            float t = i / (float)segs;
            var p = (1 - t) * (1 - t) * s + 2 * (1 - t) * t * c + t * t * e;
            p += side * Mathf.Sin(t * Mathf.PI * 2f + phase) * wob * Mathf.Sin(t * Mathf.PI);
            l.P.Add(p);
            l.Rad.Add(Mathf.Lerp(r0, r1, Mathf.Pow(t, .8f)));
        }
        return l;
    }

    // ── geometry ──

    static void Tube(MeshData m, Crown cr, List<Vector3> P, List<float> rad, int sides, float uRepeat, bool flare, int level, float phase)
    {
        int n = P.Count;
        int start = m.V.Count;
        var t0 = (P[1] - P[0]).normalized;
        var nrm = Vector3.Cross(t0, Mathf.Abs(t0.y) < .9f ? Vector3.up : Vector3.right).normalized;
        var prevT = t0;
        float tile = 2f * Mathf.PI * Mathf.Max(rad[0], .05f) / uRepeat;   // metres of bark per texture tile
        float v = 0f;
        for (int i = 0; i < n; i++)
        {
            var t = i == 0 ? P[1] - P[0] : i == n - 1 ? P[n - 1] - P[n - 2] : P[i + 1] - P[i - 1];
            t.Normalize();
            if (i > 0)
            {
                nrm = (Quaternion.FromToRotation(prevT, t) * nrm).normalized;   // parallel transport: no twisting
                v += (P[i] - P[i - 1]).magnitude / tile;
            }
            prevT = t;
            var bin = Vector3.Cross(t, nrm);
            for (int j = 0; j <= sides; j++)
            {
                float a = j / (float)sides * Mathf.PI * 2f;
                var dir = Mathf.Cos(a) * nrm + Mathf.Sin(a) * bin;
                float r = rad[i];
                if (flare)
                {
                    float f = Mathf.Exp(-Mathf.Max(P[i].y, 0f) / .22f);    // root flare: buttresses at the foot
                    float lobe = Mathf.Pow(Mathf.Max(0f, Mathf.Cos(5f * a + phase)), 2f);
                    r *= 1f + f * (.45f + .55f * lobe);
                }
                r *= 1f + .05f * Mathf.Sin(a * 3f + P[i].y * 2.3f + phase);   // not perfectly round
                var p = P[i] + dir * r;
                m.V.Add(p);
                m.N.Add(dir);
                m.UV.Add(new Vector2(j / (float)sides * uRepeat, v));
                m.C.Add(BarkColor(cr, p, level, i / (float)(n - 1), phase));
            }
        }
        for (int i = 0; i < n - 1; i++)
            for (int j = 0; j < sides; j++)
            {
                int a = start + i * (sides + 1) + j, b = a + sides + 1;
                m.Bark.Add(a); m.Bark.Add(a + 1); m.Bark.Add(b);
                m.Bark.Add(a + 1); m.Bark.Add(b + 1); m.Bark.Add(b);
            }
    }

    static Color BarkColor(Crown cr, Vector3 p, int level, float along, float phase)
    {
        float e = cr.Ellip(p);
        float ao = e < 1.05f ? Mathf.Lerp(.32f, .85f, Mathf.InverseLerp(.2f, 1.05f, e)) : .85f;   // in the crown's shade
        ao *= Mathf.Lerp(.55f, 1f, Mathf.Clamp01((p.y + .1f) / .7f));                              // at the ground
        float flex = level == 0 ? 0f : Mathf.Lerp(level == 1 ? 0f : .15f, .35f, along);
        return new Color(ao, flex, Mathf.Repeat(phase / 6.2832f, 1f), 0f);
    }

    // one leaf-cluster card: twig end (bottom middle of the texture cell) towards the clump's middle, leaves outwards
    static void Card(MeshData m, Crown cr, Clump c, float size, Random rng)
    {
        float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
        var u = RandomUnit(rng);
        var outward = cr.Normal(c.C);
        if (Vector3.Dot(u, outward) < -.15f && rng.NextDouble() < .45) u = Vector3.Reflect(u, outward);   // fewer on the trunk side
        float d = c.R * (.25f + .75f * Mathf.Sqrt((float)rng.NextDouble()));
        var p = cr.Inside(c.C + new Vector3(u.x, u.y * .8f, u.z) * d, 1.03f);
        float floor = cr.C.y - cr.R.y * .9f;
        if (p.y < floor) p.y = floor + R(0f, .25f);

        var nEnv = cr.Normal(p);
        var cn = (nEnv * .55f + RandomUnit(rng) * .65f + Vector3.up * .12f).normalized;
        var up = nEnv - Vector3.Dot(nEnv, cn) * cn;
        if (up.sqrMagnitude < .01f) up = Vector3.Cross(cn, Vector3.right);
        up = Quaternion.AngleAxis(R(-40f, 40f), cn) * up.normalized;
        var right = Vector3.Cross(cn, up).normalized;
        size *= R(.8f, 1.2f);

        int cell = rng.Next(4);
        bool flip = rng.Next(2) == 1;
        float inset = 3f / 1024f;
        var o = new Vector2(cell % 2 * .5f, cell / 2 * .5f);
        float u0 = o.x + inset, u1 = o.x + .5f - inset, v0 = o.y + inset, v1 = o.y + .5f - inset;
        if (flip) (u0, u1) = (u1, u0);
        float phase = (float)rng.NextDouble();

        int start = m.V.Count;
        var corners = new[] { (-.5f, 0f), (.5f, 0f), (.5f, 1f), (-.5f, 1f) };
        var uvs = new[] { new Vector2(u0, v0), new Vector2(u1, v0), new Vector2(u1, v1), new Vector2(u0, v1) };
        var basePt = p - up * size * .45f;   // the twig end sits a little inside
        for (int k = 0; k < 4; k++)
        {
            var q = basePt + right * corners[k].Item1 * size + up * corners[k].Item2 * size;
            q += cn * (corners[k].Item2 * corners[k].Item2 * .12f * size);   // cards curl outwards a little at the top
            m.V.Add(q);
            m.N.Add(LeafNormal(cr, c, q));
            m.UV.Add(uvs[k]);
            m.C.Add(new Color(LeafAO(cr, q), LeafFlex(cr, q), phase, 1f));
        }
        m.Leaves.Add(start); m.Leaves.Add(start + 1); m.Leaves.Add(start + 2);
        m.Leaves.Add(start); m.Leaves.Add(start + 2); m.Leaves.Add(start + 3);
    }

    // the solid inner crown of a clump: a dented ball, darker, so you can't see the sky through the middle of the tree
    static void Core(MeshData m, Crown cr, Clump c, float scale, int detail, Random rng)
    {
        var (verts, tris) = Icosphere(detail);
        var axes = new[] { RandomUnit(rng), RandomUnit(rng), RandomUnit(rng) };
        var phases = new[] { (float)rng.NextDouble() * 6.28f, (float)rng.NextDouble() * 6.28f, (float)rng.NextDouble() * 6.28f };
        int start = m.V.Count;
        float phase = (float)rng.NextDouble();
        int cell = rng.Next(4);
        var o = new Vector2(cell % 2 * .5f, cell / 2 * .5f);
        foreach (var d in verts)
        {
            float bump = .55f * Mathf.Sin(Vector3.Dot(d, axes[0]) * 3f + phases[0]) + .3f * Mathf.Sin(Vector3.Dot(d, axes[1]) * 5f + phases[1])
                       + .15f * Mathf.Sin(Vector3.Dot(d, axes[2]) * 7f + phases[2]);
            var p = c.C + new Vector3(d.x, d.y * .85f, d.z) * c.R * scale * (1f + .22f * bump);
            p = cr.Inside(p, .97f);
            m.V.Add(p);
            m.N.Add(LeafNormal(cr, c, p));
            m.UV.Add(o + new Vector2(.25f + d.x * .06f, .3f + d.z * .06f));
            m.C.Add(new Color(LeafAO(cr, p) * .65f, LeafFlex(cr, p) * .5f, phase, 0f));
        }
        foreach (var t in tris) m.Leaves.Add(start + t);
    }

    // the crown's rounded shape, a bit of the clump's: soft light over the whole crown like a real tree
    static Vector3 LeafNormal(Crown cr, Clump c, Vector3 p)
    {
        var toP = p - c.C;
        var nc = toP.sqrMagnitude > 1e-6f ? toP.normalized : Vector3.up;
        return (cr.Normal(p) * .72f + nc * .28f + Vector3.up * .06f).normalized;
    }

    static float LeafAO(Crown cr, Vector3 p)
    {
        float e = cr.Ellip(p);
        float outer = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.15f, 1f, e));
        float h = Mathf.InverseLerp(cr.C.y - cr.R.y, cr.C.y + cr.R.y, p.y);
        float facing = cr.Normal(p).y * .5f + .5f;
        return Mathf.Clamp01(Mathf.Lerp(.2f, 1f, outer) * Mathf.Lerp(.58f, 1f, h) * Mathf.Lerp(.8f, 1f, facing));
    }

    static float LeafFlex(Crown cr, Vector3 p)
    {
        float r = new Vector2(p.x - cr.C.x, p.z - cr.C.z).magnitude / Mathf.Max(cr.R.x, cr.R.z);
        return Mathf.Clamp01(.4f + .6f * r);
    }

    static (List<Vector3> verts, List<int> tris) Icosphere(int detail)
    {
        float t = (1f + Mathf.Sqrt(5f)) / 2f;
        var v = new List<Vector3>
        {
            new(-1, t, 0), new(1, t, 0), new(-1, -t, 0), new(1, -t, 0),
            new(0, -1, t), new(0, 1, t), new(0, -1, -t), new(0, 1, -t),
            new(t, 0, -1), new(t, 0, 1), new(-t, 0, -1), new(-t, 0, 1),
        };
        for (int i = 0; i < v.Count; i++) v[i] = v[i].normalized;
        var f = new List<int>
        {
            0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
            3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
        };
        for (int s = 0; s < detail; s++)
        {
            var cache = new Dictionary<long, int>();
            int Mid(int a, int b)
            {
                long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                if (cache.TryGetValue(key, out int i)) return i;
                v.Add(((v[a] + v[b]) / 2f).normalized);
                cache[key] = v.Count - 1;
                return v.Count - 1;
            }
            var f2 = new List<int>();
            for (int i = 0; i < f.Count; i += 3)
            {
                int a = f[i], b = f[i + 1], c = f[i + 2];
                int ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
                f2.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
            }
            f = f2;
        }
        return (v, f);
    }

    static Vector3 RandomUnit(Random rng)
    {
        while (true)
        {
            var p = new Vector3((float)rng.NextDouble() * 2f - 1f, (float)rng.NextDouble() * 2f - 1f, (float)rng.NextDouble() * 2f - 1f);
            float m = p.sqrMagnitude;
            if (m > .01f && m <= 1f) return p / Mathf.Sqrt(m);
        }
    }

    static float Sq(float x) => x * x;
}
