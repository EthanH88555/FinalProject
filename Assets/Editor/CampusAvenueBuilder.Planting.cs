using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// The planting on the island beds, after the 2010 Street View photos of the campus roads (Reference/, screenshots of
/// 2026/12/13 23:07–23:15): a low, mounded ground cover of small glossy leaves (creeping daisy), packed from kerb to kerb
/// and spilling a little over it, dotted all over with small yellow flowers, thicker in some patches than others.
///
/// One bed is a mound over the whole bed (the dark inside of the planting), covered with small cards of leaf clusters
/// (alpha cut-out, both faces) that break up its outline, and flower cards on top. The leaf and flower pictures are drawn
/// by the code (Assets/Materials/Campus/Textures, made once when missing: no photos). The engineering roads' beds use
/// the same mound, taller and without flowers (their green shrubs).
/// </summary>
public static partial class CampusAvenueBuilder
{
    const string PlantTexDir = "Assets/Materials/Campus/Textures";
    const string LeafTexPath = PlantTexDir + "/PlantLeaves.png";
    const string FlowerTexPath = PlantTexDir + "/PlantFlower.png";

    // sub-meshes of a planted bed (see BedMaterials)
    const int BedInner = 0, BedLeafA = 1, BedLeafB = 2, BedFlower = 3;

    struct BedStyle
    {
        public float height;          // the mound's usual height (m)
        public float cards;           // leaf cards per m² of bed
        public float cardSize;        // a leaf card's side (m)
        public float flowers;         // flowers per m² of bed, on average (patchy)
        public float lumps;           // how much the height wanders along the bed (0–1)
    }

    static readonly BedStyle FlowerBed = new() { height = .4f, cards = 60f, cardSize = .3f, flowers = 170f, lumps = .3f };
    static readonly BedStyle ShrubBed = new() { height = .72f, cards = 30f, cardSize = .42f, flowers = 0f, lumps = .5f };

    static Material[] bedMaterials;

    // inside of the planting, two leaf tints, flowers
    static Material[] BedMaterials()
    {
        if (bedMaterials != null && bedMaterials[0]) return bedMaterials;
        var leaves = PlantTexture(LeafTexPath, DrawLeaves, 512);
        var flower = PlantTexture(FlowerTexPath, DrawFlower, 128);
        return bedMaterials = new[]
        {
            CampusMat("CampusPlant_Inner", new Color(.1f, .2f, .05f)),
            CutoutMat("CampusPlant_Leaves", leaves, Color.white, .32f),
            CutoutMat("CampusPlant_LeavesLight", leaves, new Color(1.2f, 1.18f, .82f), .28f),
            CutoutMat("CampusPlant_Flower", flower, Color.white, .12f),
        };
    }

    // A planted stadium-shaped bed (world xz): centre c, direction d along it, half its length (tip to centre), its half
    // width, soil height. Into m (sub-meshes as BedMaterials).
    static void PlantBed(Solid m, Vector2 c, Vector2 d, float half, float radius, float soilY, BedStyle style, System.Random rng)
    {
        var n = new Vector2(-d.y, d.x);
        float sx = R(rng, 0f, 500f), sy = R(rng, 0f, 500f);
        float straight = Mathf.Max(0f, half - radius);
        float Width(float u)
        {
            float e = Mathf.Abs(u) - straight;
            return e <= 0f ? radius : Mathf.Sqrt(Mathf.Max(0f, radius * radius - e * e));
        }
        // height above the soil at u along, v across (−1..1 of the local half width)
        float Height(float u, float v)
        {
            float tip = Mathf.SmoothStep(0f, 1f, (half - Mathf.Abs(u)) / .9f);
            float wander = 1f + style.lumps * (Mathf.PerlinNoise(u * .45f + sx, sy) - .5f) * 2f
                             + .18f * (Mathf.PerlinNoise(u * 1.9f + sx, sy + 7f) - .5f);
            float profile = Mathf.Pow(Mathf.Max(0f, 1f - Mathf.Pow(Mathf.Abs(v), 2.3f)), .42f);
            float bumps = .09f * style.height * (Mathf.PerlinNoise(u * 3.3f + sx, v * 2.1f + sy) - .5f);
            return Mathf.Max(0f, (style.height * wander * Mathf.Lerp(.5f, 1f, tip) + bumps) * profile);
        }
        Vector3 At(float u, float v)
        {
            var p = c + d * u + n * (v * Width(u));
            return new Vector3(p.x, soilY + Height(u, v), p.y);
        }
        Vector3 NormalAt(float u, float v)
        {
            const float e = .06f;
            float w = Mathf.Max(Width(u), .05f);
            var du = At(u + e, v) - At(u - e, v);
            var dv = At(u, Mathf.Clamp(v + e / w, -1f, 1f)) - At(u, Mathf.Clamp(v - e / w, -1f, 1f));
            var nrm = Vector3.Cross(dv, du).normalized;
            if (nrm.y < 0f) nrm = -nrm;
            return Vector3.Normalize(nrm + Vector3.up * .25f);
        }

        // the mound: a grid along the bed, 9 points across, its edges down on the soil
        int rows = Mathf.Max(2, Mathf.CeilToInt(2f * half / .3f)), cols = 9;
        int first = m.v.Count;
        for (int i = 0; i <= rows; i++)
        {
            float u = -half + 2f * half * i / rows;
            for (int j = 0; j < cols; j++)
            {
                float v = -1f + 2f * j / (cols - 1);
                m.Add(At(u, v), NormalAt(u, v));
            }
        }
        for (int i = 0; i < rows; i++)
            for (int j = 0; j + 1 < cols; j++)
            {
                int a = first + i * cols + j, b = a + 1, cc = a + cols, dd = cc + 1;
                m.Tri(BedInner, a, b, dd, Vector3.up);
                m.Tri(BedInner, a, dd, cc, Vector3.up);
            }

        float area = 4f * radius * straight + Mathf.PI * radius * radius;
        // a point on the mound: more of them towards the edges, where its sides are steep
        (float u, float v) Spot(float edge)
        {
            float u = R(rng, -half + .05f, half - .05f);
            float r = (float)rng.NextDouble();
            float v = (rng.NextDouble() < .5 ? -1f : 1f) * Mathf.Pow(r, .65f) * edge;
            return (u, v);
        }

        // leaf cards
        int cards = Mathf.RoundToInt(area * style.cards);
        for (int k = 0; k < cards; k++)
        {
            var (u, v) = Spot(1.04f);
            var nrm = NormalAt(u, Mathf.Clamp(v, -1f, 1f));
            float size = style.cardSize * R(rng, .75f, 1.25f);
            var centre = At(u, Mathf.Clamp(v, -1f, 1f)) + nrm * R(rng, 0f, .05f);
            if (Mathf.Abs(v) > 1f) centre += new Vector3(n.x, 0f, n.y) * (v - Mathf.Sign(v)) * Width(u);
            var facing = (nrm + Random3(rng) * .75f + Vector3.up * .2f).normalized;
            Card(m, rng.NextDouble() < .62 ? BedLeafA : BedLeafB, centre, facing, size, rng,
                 Vector3.Normalize(nrm * .65f + Vector3.up * .35f));
        }

        // flowers: patchy, on the top and the upper sides, standing a little out of the leaves
        if (style.flowers <= 0f) return;
        int flowers = Mathf.RoundToInt(area * style.flowers);
        for (int k = 0; k < flowers; k++)
        {
            var (u, v) = Spot(.94f);
            float patch = Mathf.PerlinNoise(u * .7f + sy, v * .8f + sx);
            if (rng.NextDouble() > Mathf.Clamp01(.25f + 1.3f * patch * patch)) continue;
            var nrm = NormalAt(u, v);
            var centre = At(u, v) + nrm * R(rng, .07f, .12f);
            var facing = (Vector3.up * .7f + nrm * .4f + Random3(rng) * .3f).normalized;
            Card(m, BedFlower, centre, facing, R(rng, .07f, .1f), rng, facing);
        }
    }

    // a square card centred on c facing `facing`, turned at random about it; normal = the lighting normal of all corners
    static void Card(Solid m, int sub, Vector3 c, Vector3 facing, float size, System.Random rng, Vector3 normal)
    {
        var t = Vector3.Cross(facing, Mathf.Abs(facing.y) > .9f ? Vector3.right : Vector3.up).normalized;
        var b = Vector3.Cross(facing, t);
        float angle = R(rng, 0f, Mathf.PI * 2f);
        var x = (t * Mathf.Cos(angle) + b * Mathf.Sin(angle)) * size * .5f;
        var y = Vector3.Cross(facing, x);
        int p0 = m.Add(c - x - y, normal, new Vector2(0f, 0f)), p1 = m.Add(c + x - y, normal, new Vector2(1f, 0f)),
            p2 = m.Add(c + x + y, normal, new Vector2(1f, 1f)), p3 = m.Add(c - x + y, normal, new Vector2(0f, 1f));
        m.Tri(sub, p0, p1, p2, facing);
        m.Tri(sub, p0, p2, p3, facing);
    }

    static Vector3 Random3(System.Random rng) =>
        new Vector3((float)rng.NextDouble() * 2f - 1f, (float)rng.NextDouble() * 2f - 1f, (float)rng.NextDouble() * 2f - 1f);

    // ───────────────────────── materials and pictures ─────────────────────────

    // a lit, two-sided, alpha cut-out material in Assets/Materials/Campus (made once; later edits in the Inspector are kept)
    static Material CutoutMat(string name, Texture2D texture, Color color, float smoothness)
    {
        string path = $"Assets/Materials/Campus/{name}.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat) return mat;
        mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        mat.SetTexture("_BaseMap", texture);
        mat.SetColor("_BaseColor", color);
        mat.SetFloat("_Smoothness", smoothness);
        mat.SetFloat("_AlphaClip", 1f);
        mat.SetFloat("_Cutoff", .5f);
        mat.EnableKeyword("_ALPHATEST_ON");
        mat.SetFloat("_Cull", (float)CullMode.Off);
        mat.SetOverrideTag("RenderType", "TransparentCutout");
        mat.renderQueue = (int)RenderQueue.AlphaTest;
        mat.doubleSidedGI = true;
        mat.enableInstancing = true;
        AssetDatabase.CreateAsset(mat, path);
        return mat;
    }

    // the picture at path, drawn (and imported for cut-out use) when it isn't there yet
    static Texture2D PlantTexture(string path, System.Func<int, Color32[]> draw, int size)
    {
        var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        if (texture) return texture;
        Directory.CreateDirectory(PlantTexDir);
        var t = new Texture2D(size, size, TextureFormat.RGBA32, false);
        t.SetPixels32(draw(size));
        File.WriteAllBytes(path, t.EncodeToPNG());
        Object.DestroyImmediate(t);
        AssetDatabase.ImportAsset(path);
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.textureType = TextureImporterType.Default;
        importer.alphaSource = TextureImporterAlphaSource.FromInput;
        importer.alphaIsTransparency = true;
        importer.mipmapEnabled = true;
        importer.mipMapsPreserveCoverage = true;
        importer.alphaTestReferenceValue = .5f;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.maxTextureSize = size;
        importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    // a cluster of small, glossy, pointed oval leaves with toothed edges, spreading from the middle
    static Color32[] DrawLeaves(int size)
    {
        var rng = new System.Random(5150);
        var px = new Color32[size * size];
        var fill = new Color32(26, 58, 14, 0);
        for (int i = 0; i < px.Length; i++) px[i] = fill;
        float mid = size / 2f;
        for (int k = 0; k < 46; k++)
        {
            float dist = Mathf.Sqrt((float)rng.NextDouble()) * size * .3f, around = R(rng, 0f, Mathf.PI * 2f);
            var start = new Vector2(mid + Mathf.Cos(around) * dist * .6f, mid + Mathf.Sin(around) * dist * .6f);
            float heading = around + R(rng, -.9f, .9f);
            var dir = new Vector2(Mathf.Cos(heading), Mathf.Sin(heading));
            var side = new Vector2(-dir.y, dir.x);
            float length = R(rng, .15f, .22f) * size, width = length * R(rng, .34f, .44f);
            double tone = rng.NextDouble();
            var baseColor = tone < .18 ? new Color(.42f, .58f, .15f)
                : Color.Lerp(new Color(.13f, .3f, .06f), new Color(.28f, .47f, .11f), (float)rng.NextDouble());
            int x0 = Mathf.Max(0, (int)(start.x - length - 2)), x1 = Mathf.Min(size - 1, (int)(start.x + length + 2));
            int y0 = Mathf.Max(0, (int)(start.y - length - 2)), y1 = Mathf.Min(size - 1, (int)(start.y + length + 2));
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    var q = new Vector2(x + .5f, y + .5f) - start;
                    float a = Vector2.Dot(q, dir) / length, b = Vector2.Dot(q, side) / width;
                    if (a < 0f || a > 1f) continue;
                    float hw = .5f * Mathf.Pow(Mathf.Sin(Mathf.PI * Mathf.Pow(a, .8f)), .8f) * (1f - .06f * Mathf.Abs(Mathf.Sin(a * 38f)));
                    float across = Mathf.Abs(b) / Mathf.Max(hw, 1e-3f);
                    if (across > 1f) continue;
                    float light = .78f + .2f * (b > 0f ? 1f : -.3f) * (1f - across) + .16f * a;
                    if (Mathf.Abs(b) < .045f && a > .05f && a < .9f) light += .22f;           // the midrib
                    if (across > .82f) light *= .72f;                                         // the edge, darker
                    var col = baseColor * light;
                    px[y * size + x] = new Color32((byte)(Mathf.Clamp01(col.r) * 255), (byte)(Mathf.Clamp01(col.g) * 255),
                                                   (byte)(Mathf.Clamp01(col.b) * 255), 255);
                }
        }
        return px;
    }

    // a small yellow daisy: ten rays with toothed tips round a golden-brown middle
    static Color32[] DrawFlower(int size)
    {
        var px = new Color32[size * size];
        var fill = new Color32(230, 170, 20, 0);
        float mid = size / 2f, outer = size * .47f, disc = size * .12f;
        const int rays = 10;
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                var q = new Vector2(x + .5f - mid, y + .5f - mid);
                float r = q.magnitude, angle = Mathf.Atan2(q.y, q.x);
                Color col = default;
                bool inside = false;
                if (r < disc)
                {
                    inside = true;
                    float dots = Mathf.Sin(q.x * 1.9f) * Mathf.Sin(q.y * 1.9f);
                    col = Color.Lerp(new Color(.82f, .52f, .05f), new Color(.55f, .32f, .03f), Mathf.Clamp01(dots * .8f + .2f));
                }
                else if (r < outer)
                {
                    float sector = angle / (Mathf.PI * 2f) * rays;
                    float f = sector - Mathf.Floor(sector) - .5f;                            // −0.5..0.5 across a ray
                    float t = (r - disc) / (outer - disc);
                    float hw = .36f * Mathf.Sin(Mathf.PI * Mathf.Min(1f, .25f + t * .9f));
                    float notch = t > .85f ? .12f * Mathf.Abs(Mathf.Sin((f + .5f) * Mathf.PI * 3f)) : 0f;
                    if (Mathf.Abs(f) < hw - notch)
                    {
                        inside = true;
                        col = Color.Lerp(new Color(.97f, .62f, .04f), new Color(1f, .83f, .12f), Mathf.Clamp01(t * 1.6f));
                        col *= .9f + .1f * (1f - Mathf.Abs(f) / hw);
                    }
                }
                px[y * size + x] = inside
                    ? new Color32((byte)(Mathf.Clamp01(col.r) * 255), (byte)(Mathf.Clamp01(col.g) * 255), (byte)(Mathf.Clamp01(col.b) * 255), 255)
                    : fill;
            }
        return px;
    }
}
