using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;
using Random = System.Random;

// TreeBuilder, part: leaf atlas and bark textures. Moved unchanged from TreeBuilder.cs.
public static partial class TreeBuilder
{
    // ───────────────────────── textures ─────────────────────────
    // Leaf atlas: 2 x 2 cells of 512 px, each a cut twig with ~60 leaves (glossy dark-green ovate leaves with a pointed
    // tip, like 樟樹; the young ones at the shoot tips lighter). A cell covers a ~1 m card: leaves ~13 cm.

    const int Atlas = 1024, CellPx = 512;

    static Texture2D LeafAtlas(Random rng)
    {
        var px = new Color[Atlas * Atlas];
        for (int cell = 0; cell < 4; cell++) DrawCluster(px, cell % 2 * CellPx, cell / 2 * CellPx, rng);
        Dilate(px, Atlas);
        var tex = new Texture2D(Atlas, Atlas, TextureFormat.RGBA32, false);
        tex.SetPixels(px);
        tex.Apply();
        return tex;
    }

    static void DrawCluster(Color[] px, int ox, int oy, Random rng)
    {
        float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
        var stem = new Color(.30f, .26f, .17f);
        var shoots = new List<(Vector2 a, Vector2 b, float w)>();
        var basePt = new Vector2(CellPx * .5f + R(-15f, 15f), 4f);
        float ang = 90f + R(-10f, 10f);
        var tip = basePt + Dir(ang) * CellPx * R(.8f, .88f);
        shoots.Add((basePt, tip, 5f));
        int sides = 4 + rng.Next(2);
        for (int i = 0; i < sides; i++)
        {
            float t = Mathf.Lerp(.22f, .78f, (i + .5f) / sides) + R(-.04f, .04f);
            int side = i % 2 == 0 ? 1 : -1;
            var s = Vector2.Lerp(basePt, tip, t);
            float a2 = ang + side * R(32f, 58f);
            float len = CellPx * R(.28f, .4f) * (1f - t * .35f);
            var e = s + Dir(a2) * len;
            e.x = Mathf.Clamp(e.x, 55f, CellPx - 55f);
            e.y = Mathf.Clamp(e.y, 55f, CellPx - 45f);
            shoots.Add((s, e, 3f));
        }
        foreach (var (a, b, w) in shoots) DrawLine(px, ox, oy, a, b, w, stem);

        // leaves along every shoot, alternating sides, base to tip; a fan of young leaves at each tip
        foreach (var (a, b, _) in shoots)
        {
            var d = b - a;
            float len = d.magnitude;
            float sa = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
            int side = rng.Next(2) == 0 ? 1 : -1;
            for (float s = R(14f, 24f); s < len - 10f; s += R(17f, 25f))
            {
                var at = a + d * (s / len);
                float L = R(56f, 78f) * (1f - .2f * s / len);
                Leaf(px, ox, oy, at, sa, side * R(38f, 68f), L, R(.4f, .48f), LeafColour(rng, s / len > .75f), rng);
                side = -side;
            }
            for (int k = 0; k < 3; k++)
                Leaf(px, ox, oy, b, sa, (k - 1) * R(22f, 34f), R(44f, 62f), .44f, LeafColour(rng, true), rng);
        }
    }

    // a leaf off a shoot (direction sa) at angle off to it, kept whole inside the cell: else the other side, else shorter
    static void Leaf(Color[] px, int ox, int oy, Vector2 at, float sa, float off, float len, float widthRatio, Color col, Random rng)
    {
        const float M = 6f;
        bool Fits(float ang, float l)
        {
            var d = Dir(ang);
            var n = new Vector2(-d.y, d.x) * l * widthRatio * .5f;
            foreach (var q in new[] { at + d * l, at + d * l * .4f + n, at + d * l * .4f - n })
                if (q.x < M || q.y < M || q.x > CellPx - M || q.y > CellPx - M) return false;
            return true;
        }
        float a = sa + off;
        if (!Fits(a, len))
        {
            if (Fits(sa - off, len)) a = sa - off;
            else
            {
                while (len > 24f && !Fits(a, len)) len *= .85f;
                if (!Fits(a, len)) return;
            }
        }
        DrawLeaf(px, ox, oy, at, a, len, len * widthRatio, col, rng);
    }

    static Color LeafColour(Random rng, bool young)
    {
        float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
        float h = R(.215f, .29f), s = R(.52f, .72f), v = R(.30f, .48f);
        if (young && rng.NextDouble() < .55) { h -= .035f; s += .06f; v += .12f; }
        return Color.HSVToRGB(h, Mathf.Clamp01(s), Mathf.Clamp01(v));
    }

    static Vector2 Dir(float deg) => new(Mathf.Cos(deg * Mathf.Deg2Rad), Mathf.Sin(deg * Mathf.Deg2Rad));

    static void DrawLine(Color[] px, int ox, int oy, Vector2 a, Vector2 b, float w, Color col)
    {
        int x0 = Mathf.FloorToInt(Mathf.Min(a.x, b.x) - w - 1), x1 = Mathf.CeilToInt(Mathf.Max(a.x, b.x) + w + 1);
        int y0 = Mathf.FloorToInt(Mathf.Min(a.y, b.y) - w - 1), y1 = Mathf.CeilToInt(Mathf.Max(a.y, b.y) + w + 1);
        var ab = b - a;
        float l2 = Mathf.Max(ab.sqrMagnitude, 1e-4f);
        for (int y = Mathf.Max(y0, 0); y <= Mathf.Min(y1, CellPx - 1); y++)
            for (int x = Mathf.Max(x0, 0); x <= Mathf.Min(x1, CellPx - 1); x++)
            {
                var p = new Vector2(x + .5f, y + .5f);
                float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / l2);
                float half = w * .5f * Mathf.Lerp(1f, .45f, t);   // thinner towards the tip
                float dist = (p - (a + ab * t)).magnitude;
                float cov = Mathf.Clamp01(half - dist + .5f);
                if (cov > 0f) Over(px, ox + x, oy + y, col, cov);
            }
    }

    // one leaf: ovate, widest a third of the way up, pointed tip; lighter midrib, the two halves shaded differently
    // (folded along the midrib), darker edge; a soft shadow on what's underneath
    static void DrawLeaf(Color[] px, int ox, int oy, Vector2 b, float angDeg, float len, float wid, Color col, Random rng)
    {
        var d = Dir(angDeg);
        var n = new Vector2(-d.y, d.x);
        float lit = .9f + (float)rng.NextDouble() * .2f;
        var shadowOff = new Vector2(3f, -4f);
        float r = len + 2f;
        int x0 = Mathf.FloorToInt(b.x - r), x1 = Mathf.CeilToInt(b.x + r), y0 = Mathf.FloorToInt(b.y - r), y1 = Mathf.CeilToInt(b.y + r);
        for (int pass = 0; pass < 2; pass++)
            for (int y = Mathf.Max(y0 - 5, 0); y <= Mathf.Min(y1 + 5, CellPx - 1); y++)
                for (int x = Mathf.Max(x0 - 5, 0); x <= Mathf.Min(x1 + 5, CellPx - 1); x++)
                {
                    var p = new Vector2(x + .5f, y + .5f) - (pass == 0 ? shadowOff : Vector2.zero) - b;
                    float s = Vector2.Dot(p, d) / len, t = Vector2.Dot(p, n);
                    if (s < 0f || s > 1f) continue;
                    float sc = s;
                    float half = wid * .5f * Mathf.Pow(Mathf.Max(0f, Mathf.Sin(Mathf.PI * Mathf.Pow(sc, .72f))), .9f);
                    float cov = Mathf.Clamp01(half - Mathf.Abs(t) + .5f);
                    if (cov <= 0f) continue;
                    int i = (oy + y) * Atlas + ox + x;
                    if (pass == 0)
                    {
                        // shadow onto leaves already drawn
                        if (px[i].a > 0f) { var c0 = px[i]; c0.r *= 1f - .3f * cov; c0.g *= 1f - .3f * cov; c0.b *= 1f - .3f * cov; px[i] = c0; }
                        continue;
                    }
                    float edge = half > .5f ? Mathf.Abs(t) / half : 1f;
                    float shade = lit * (t > 0f ? 1.07f : .9f) * (.86f + .14f * Mathf.Sqrt(sc)) * (edge > .8f ? .9f : 1f);
                    var c = col * shade;
                    if (Mathf.Abs(t) < 1.1f && sc < .93f) c = Color.Lerp(c, new Color(.62f, .68f, .42f) * (col.g * 1.5f + .2f), .35f);   // midrib
                    // side veins
                    float vein = Mathf.Abs(Mathf.Repeat(sc * 7f - Mathf.Abs(t) / Mathf.Max(half, 1f) * 1.3f, 1f) - .5f);
                    if (vein < .06f && edge < .85f && sc > .08f) c *= 1.06f;
                    c.a = 1f;
                    Over(px, ox + x, oy + y, c, cov);
                }
    }

    static void Over(Color[] px, int x, int y, Color c, float cov)
    {
        int i = y * Atlas + x;
        var dst = px[i];
        float a = cov + dst.a * (1f - cov);
        if (a <= 0f) return;
        var rgb = ((Vector4)c * cov + (Vector4)dst * dst.a * (1f - cov)) / a;
        px[i] = new Color(rgb.x, rgb.y, rgb.z, a);
    }

    // colour into the see-through parts (alpha stays 0), so the edges don't go dark when mipmapped
    static void Dilate(Color[] px, int size)
    {
        var filled = new bool[px.Length];
        for (int i = 0; i < px.Length; i++) filled[i] = px[i].a > .02f;
        var next = new Color[px.Length];
        for (int it = 0; it < 24; it++)
        {
            bool any = false;
            Array.Copy(px, next, px.Length);
            var nf = (bool[])filled.Clone();
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    int i = y * size + x;
                    if (filled[i]) continue;
                    Vector4 sum = Vector4.zero; int n = 0;
                    for (int dy = -1; dy <= 1; dy++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            int xx = x + dx, yy = y + dy;
                            if (xx < 0 || yy < 0 || xx >= size || yy >= size) continue;
                            int j = yy * size + xx;
                            if (!filled[j]) continue;
                            sum += (Vector4)px[j]; n++;
                        }
                    if (n == 0) continue;
                    var c = sum / n;
                    next[i] = new Color(c.x, c.y, c.z, px[i].a);
                    nf[i] = true; any = true;
                }
            Array.Copy(next, px, px.Length);
            filled = nf;
            if (!any) break;
        }
        // whatever is left: the average leaf colour
        Vector4 avg = Vector4.zero; int cnt = 0;
        for (int i = 0; i < px.Length; i++) if (px[i].a > .5f) { avg += (Vector4)px[i]; cnt++; }
        avg /= Mathf.Max(cnt, 1);
        for (int i = 0; i < px.Length; i++) if (!filled[i]) px[i] = new Color(avg.x, avg.y, avg.z, 0f);
    }

    // Bark: grey-brown, long plates split by deep cracks running up the trunk (a stretched cell pattern), lichen
    // patches; a normal map from the same height field. Tiles in both directions.
    static (Texture2D albedo, Texture2D normal) BarkTextures(Random rng)
    {
        const int S = 512;
        const int cx = 9, cy = 2;
        var pts = new Vector2[cx * cy];
        for (int j = 0; j < cy; j++)
            for (int i = 0; i < cx; i++)
                pts[j * cx + i] = new Vector2(i + .15f + (float)rng.NextDouble() * .7f, j + .15f + (float)rng.NextDouble() * .7f);
        var lattice = new float[64 * 64];
        for (int i = 0; i < lattice.Length; i++) lattice[i] = (float)rng.NextDouble();

        var h = new float[S * S];
        var lichen = new float[S * S];
        var tone = new float[S * S];
        for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                var p = new Vector2(x / (float)S * cx, y / (float)S * cy);
                // wobble the cracks
                p.x += (Fbm(lattice, x / (float)S, y / (float)S, 4, 2, 3) - .5f) * .5f;
                float f1 = 9f, f2 = 9f;
                int gx = Mathf.FloorToInt(p.x), gy = Mathf.FloorToInt(p.y);
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int ix = gx + dx, iy = gy + dy;
                        int wx = ((ix % cx) + cx) % cx, wy = ((iy % cy) + cy) % cy;
                        var q = pts[wy * cx + wx] + new Vector2(ix - wx, iy - wy);
                        var dd = p - q;
                        dd.y *= .4f;
                        float dist = dd.magnitude;
                        if (dist < f1) { f2 = f1; f1 = dist; }
                        else if (dist < f2) f2 = dist;
                    }
                float u = x / (float)S, v = y / (float)S;
                // crack width varies along its length
                float width = .1f + .12f * Fbm(lattice, u, v, 6, 4, 2);
                float crack = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((f2 - f1) / width));
                // long fibres up the plates
                float fibre = Fbm(lattice, u, v, 64, 4, 3);
                float fine = Fbm(lattice, u, v, 24, 8, 3);
                float plate = Fbm(lattice, u, v, 8, 3, 2);
                h[y * S + x] = crack * (.55f + .25f * plate + .3f * fibre) + fine * .08f;
                lichen[y * S + x] = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.58f, .72f, Fbm(lattice, x / (float)S, y / (float)S, 3, 2, 3))) * crack;
                tone[y * S + x] = fine;
            }

        var albedo = new Texture2D(S, S, TextureFormat.RGBA32, false);
        var normal = new Texture2D(S, S, TextureFormat.RGBA32, false);
        var ca = new Color[S * S];
        var cn = new Color[S * S];
        var dark = new Color(.2f, .17f, .145f);
        var light = new Color(.56f, .51f, .45f);
        var lichenCol = new Color(.52f, .55f, .44f);
        for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                int i = y * S + x;
                var c = Color.Lerp(dark, light, Mathf.Clamp01(h[i] * 1.1f - .05f)) * (.85f + .3f * tone[i]);
                c = Color.Lerp(c, lichenCol * (.85f + .3f * tone[i]), lichen[i] * .35f);
                c.a = 1f;
                ca[i] = c;
                float hx = h[y * S + (x + 1) % S] - h[y * S + (x + S - 1) % S];
                float hy = h[((y + 1) % S) * S + x] - h[((y + S - 1) % S) * S + x];
                var nn = new Vector3(-hx * 5f, -hy * 5f, 1f).normalized;
                cn[i] = new Color(nn.x * .5f + .5f, nn.y * .5f + .5f, nn.z * .5f + .5f, 1f);
            }
        albedo.SetPixels(ca); albedo.Apply();
        normal.SetPixels(cn); normal.Apply();
        return (albedo, normal);
    }

    // tileable value-noise fbm on [0,1)², periods px × py at the first octave
    static float Fbm(float[] lattice, float u, float v, int px, int py, int octaves)
    {
        float sum = 0f, amp = .5f, norm = 0f;
        for (int o = 0; o < octaves; o++)
        {
            sum += amp * Value(lattice, u * px, v * py, px, py);
            norm += amp;
            amp *= .5f; px *= 2; py *= 2;
        }
        return sum / norm;
    }

    static float Value(float[] lattice, float x, float y, int px, int py)
    {
        int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
        float fx = x - x0, fy = y - y0;
        fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
        float L(int i, int j) => lattice[(((j % py) + py) % py % 64) * 64 + (((i % px) + px) % px % 64)];
        return Mathf.Lerp(Mathf.Lerp(L(x0, y0), L(x0 + 1, y0), fx), Mathf.Lerp(L(x0, y0 + 1), L(x0 + 1, y0 + 1), fx), fy);
    }
}
