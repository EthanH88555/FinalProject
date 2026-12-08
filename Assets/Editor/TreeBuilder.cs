using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;
using Random = System.Random;

/// <summary>
/// Tools → 樹木 → 重新產生樹木模型
///
/// The street tree Assets/Prefabs/Tree.prefab (every road, shop and district builder places it) as a real-looking
/// broadleaf evergreen like the 樟樹 on Taiwanese streets: a trunk with root flare and bark, branches and twigs, and a
/// crown of leaf-cluster cards (alpha cut-out) around a darker solid inner crown, in three LODs with cross-fade.
///
/// Only the inside of Tree.prefab is replaced; its root keeps its id, so every tree already placed (in the scene and
/// inside the ShennongRoad / ShennongShops / DistrictRoads prefabs) changes with it and keeps its position, size and
/// on/off state. The builders don't have to be run again.
///
/// Each tree still looks different: Assets/Trees/Shaders (Foliage / Bark) stretch, lean and dent the crown, tint the
/// leaves from the tree's position, and move it in the wind out of step with its neighbours.
/// The leaf and bark textures are drawn here (no photos). Meshes: Assets/Trees/TreeMeshes.asset,
/// textures Assets/Trees/Textures, materials Assets/Materials/Trees.
/// </summary>
public static partial class TreeBuilder
{
    const string TexDir = "Assets/Trees/Textures";
    const string MeshPath = "Assets/Trees/TreeMeshes.asset";
    const string MatDir = "Assets/Materials/Trees";
    const string LeafAtlasPath = TexDir + "/LeafAtlas.png";
    const string BarkPath = TexDir + "/Bark.png";
    const string BarkNormalPath = TexDir + "/Bark_Normal.png";
    const float Cutoff = .45f;

    public class Species
    {
        public string Prefab;            // Assets/Prefabs/<Prefab>.prefab
        public int Seed;
        public float ForkHeight;         // where the trunk splits into the main branches
        public float TrunkRadius;        // at breast height
        public Vector3 CrownCenter, CrownRadius;
        public int MainBranches;
        public int Clumps;               // leaf masses (the branch ends + fill)
        public float ClumpRadius;
        public int Cards;                // leaf cards at LOD0
        public float CardSize;           // m
        public float Lean;               // m, the trunk top off the foot
        public Color LeafTint = Color.white;
        public Color BarkTint = Color.white;
    }

    // The old Tree.prefab was 5.4 m tall with a 3.5 m crown; the new one is a little bigger (7 m, 5 m crown, clear of
    // a rider's head: lowest leaves ~2.9 m). It stands on the sidewalks at |x| 11.6, on medians and in parks.
    public static readonly Species Street = new()
    {
        Prefab = "Tree", Seed = 11, ForkHeight = 2.35f, TrunkRadius = .16f,
        CrownCenter = new Vector3(0f, 4.85f, 0f), CrownRadius = new Vector3(2.5f, 2.0f, 2.4f),
        MainBranches = 5, Clumps = 17, ClumpRadius = 1.0f, Cards = 340, CardSize = 1.05f, Lean = .18f,
    };

    [MenuItem("Tools/樹木/重新產生樹木模型")]
    static void Menu()
    {
        try
        {
            var msg = Build();
            Debug.Log(msg);
            EditorUtility.DisplayDialog("樹木", msg, "OK");
        }
        catch (Exception e) { EditorUtility.DisplayDialog("樹木", e.Message, "OK"); throw; }
    }

    public static string Build()
    {
        if (Application.isPlaying) throw new Exception("請先離開 Play 模式再執行（Play 模式中的修改都會消失）。");
        Directory.CreateDirectory(TexDir);
        Directory.CreateDirectory(MatDir);

        // textures
        File.WriteAllBytes(LeafAtlasPath, LeafAtlas(new Random(5)).EncodeToPNG());
        var (bark, barkN) = BarkTextures(new Random(9));
        File.WriteAllBytes(BarkPath, bark.EncodeToPNG());
        File.WriteAllBytes(BarkNormalPath, barkN.EncodeToPNG());
        AssetDatabase.Refresh();
        Import(LeafAtlasPath, normal: false, leaves: true);
        Import(BarkPath, normal: false, leaves: false);
        Import(BarkNormalPath, normal: true, leaves: false);

        var sp = Street;
        var (barkMat, leafMat) = Materials(sp);
        var lods = Meshes(sp);
        UpdatePrefab(sp, lods, barkMat, leafMat);
        AssetDatabase.SaveAssets();

        int verts0 = lods[0].vertexCount, verts1 = lods[1].vertexCount, verts2 = lods[2].vertexCount;
        return $"樹木：已更新 Assets/Prefabs/{sp.Prefab}.prefab（LOD0 {verts0}、LOD1 {verts1}、LOD2 {verts2} 個頂點），" +
               "場景與道路 Prefab 裡的樹會一起更新，不用重新執行道路產生器。之後若要換掉校園的舊樹：Tools → 樹木 → 換掉校園的舊樹。";
    }

    // ───────────────────────── materials ─────────────────────────

    static (Material bark, Material leaves) Materials(Species sp)
    {
        var leaves = Mat($"{MatDir}/{sp.Prefab}_Leaves.mat", "FinalProject/Foliage");
        leaves.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(LeafAtlasPath));
        leaves.SetColor("_BaseColor", sp.LeafTint);
        leaves.SetFloat("_Cutoff", Cutoff);
        leaves.SetVector("_CrownCenter", sp.CrownCenter);
        leaves.SetVector("_CrownRadius", sp.CrownRadius);
        leaves.enableInstancing = true;

        var bark = Mat($"{MatDir}/{sp.Prefab}_Bark.mat", "FinalProject/Bark");
        bark.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(BarkPath));
        bark.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(BarkNormalPath));
        bark.SetColor("_BaseColor", sp.BarkTint);
        bark.SetVector("_CrownCenter", sp.CrownCenter);
        bark.SetVector("_CrownRadius", sp.CrownRadius);
        bark.enableInstancing = true;
        EditorUtility.SetDirty(leaves);
        EditorUtility.SetDirty(bark);
        return (bark, leaves);
    }

    // keeps the material (and what the team tuned on it in the Inspector) if it is already there
    static Material Mat(string path, string shaderName)
    {
        var shader = Shader.Find(shaderName) ?? throw new Exception($"找不到 shader {shaderName}（Assets/Trees/Shaders）。");
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            m = new Material(shader);
            AssetDatabase.CreateAsset(m, path);
        }
        else if (m.shader != shader) m.shader = shader;
        return m;
    }

    static void Import(string path, bool normal, bool leaves)
    {
        var ti = (TextureImporter)AssetImporter.GetAtPath(path);
        ti.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
        ti.sRGBTexture = !normal;
        ti.mipmapEnabled = true;
        ti.anisoLevel = 4;
        ti.filterMode = FilterMode.Trilinear;
        ti.maxTextureSize = leaves ? 1024 : 512;
        ti.textureCompression = TextureImporterCompression.Compressed;
        if (leaves)
        {
            ti.alphaSource = TextureImporterAlphaSource.FromInput;
            ti.alphaIsTransparency = true;
            ti.mipMapsPreserveCoverage = true;   // the leaves don't thin out in the distance
            ti.alphaTestReferenceValue = Cutoff;
            ti.wrapMode = TextureWrapMode.Clamp;
        }
        else ti.wrapMode = TextureWrapMode.Repeat;
        ti.SaveAndReimport();
    }

    // ───────────────────────── prefab ─────────────────────────

    static void UpdatePrefab(Species sp, Mesh[] lods, Material bark, Material leaves)
    {
        string path = $"Assets/Prefabs/{sp.Prefab}.prefab";
        bool exists = File.Exists(path);
        var root = exists ? PrefabUtility.LoadPrefabContents(path) : new GameObject(sp.Prefab);
        try
        {
            // the old model (trunk cylinder + canopy balls) or an earlier run's: nothing outside overrides these children
            for (int i = root.transform.childCount - 1; i >= 0; i--) Object.DestroyImmediate(root.transform.GetChild(i).gameObject);

            var renderers = new Renderer[lods.Length];
            for (int i = 0; i < lods.Length; i++)
            {
                var go = new GameObject("LOD" + i);
                go.transform.SetParent(root.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = lods[i];
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterials = new[] { bark, leaves };
                mr.shadowCastingMode = i == 2 ? ShadowCastingMode.Off : ShadowCastingMode.On;   // far away: no shadow
                mr.receiveShadows = true;
                mr.lightProbeUsage = LightProbeUsage.BlendProbes;
                mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
                mr.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
                renderers[i] = mr;
            }

            if (!root.TryGetComponent(out LODGroup lg)) lg = root.AddComponent<LODGroup>();
            lg.fadeMode = LODFadeMode.CrossFade;
            lg.animateCrossFading = true;
            // tree ~8 m: LOD0 to ~45 m, LOD1 to ~140 m, LOD2 to ~650 m (at LOD bias 1, field of view 72°)
            lg.SetLODs(new[]
            {
                new LOD(.12f, new[] { renderers[0] }),
                new LOD(.04f, new[] { renderers[1] }),
                new LOD(.0085f, new[] { renderers[2] }),
            });
            lg.RecalculateBounds();

            // you bump into the trunk, not the leaves (like the old CapsuleCollider on Trunk)
            var col = new GameObject("Trunk_Collider");
            col.transform.SetParent(root.transform, false);
            var cap = col.AddComponent<CapsuleCollider>();
            cap.direction = 1;
            cap.radius = sp.TrunkRadius + .04f;
            cap.height = sp.ForkHeight + .6f;
            cap.center = new Vector3(0f, cap.height / 2f, 0f);

            PrefabUtility.SaveAsPrefabAsset(root, path);
        }
        finally
        {
            if (exists) PrefabUtility.UnloadPrefabContents(root);
            else Object.DestroyImmediate(root);
        }
    }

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
        lods[1] = Build(sp, tree, 1, new[] { 7, 5, 4, 0 }, .34f, 1.6f, .55f, 1, new Random(sp.Seed + 2));
        lods[2] = Build(sp, tree, 2, new[] { 5, 4, 0, 0 }, .1f, 2.7f, .78f, 1, new Random(sp.Seed + 3));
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
