using System.IO;
using UnityEngine;
using UnityEditor;
using Random = System.Random;

public static partial class TreeBuilder
{
    // Separate models so the planting never changes the street trees in other districts.
    public enum RouteForm { Shade, Bloom, Sapling, Understory }

    public static GameObject RouteTree(RouteForm form, bool rebuild = false)
    {
        var sp = form switch
        {
            RouteForm.Sapling => new Species
            {
                Prefab = "Tree_CampusSapling", Seed = 152, ForkHeight = 2.7f, TrunkRadius = .108f,
                CrownCenter = new(0,5.85f,0), CrownRadius = new(3.1f,2.32f,2.84f),
                MainBranches = 5, Clumps = 16, ClumpRadius = .94f, Cards = 245, CardSize = .98f, Lean = .34f,
                LeafTint = new(1.44f,1.32f,.97f), BarkTint = new(1.66f,1.57f,1.52f)
            },
            RouteForm.Understory => new Species
            {
                Prefab = "Tree_CampusUnderstory", Seed = 84, ForkHeight = .48f, TrunkRadius = .097f,
                CrownCenter = new(0,2.05f,0), CrownRadius = new(2.54f,1.95f,2.42f),
                MainBranches = 4, Clumps = 13, ClumpRadius = 1.23f, Cards = 220, CardSize = 1.42f, Lean = .28f,
                LeafTint = new(1.11f,1.12f,.83f)
            },
            RouteForm.Bloom => new Species
            {
                Prefab = "Tree_CampusBloom", Seed = 71, ForkHeight = 2.35f, TrunkRadius = .135f,
                CrownCenter = new(0,4.6f,0), CrownRadius = new(2.95f,1.9f,2.7f),
                MainBranches = 6, Clumps = 19, ClumpRadius = 1.05f, Cards = 345, CardSize = 1.14f, Lean = .34f
            },
            _ => new Species
            {
                Prefab = "Tree_CampusShade", Seed = 427, ForkHeight = 3.45f, TrunkRadius = .19f,
                CrownCenter = new(0,6.6f,0), CrownRadius = new(4.05f,2.35f,3.7f),
                MainBranches = 7, Clumps = 24, ClumpRadius = 1.32f, Cards = 446, CardSize = 1.44f, Lean = .46f,
                LeafTint = new(.93f,1.01f,.82f), BarkTint = new(1.16f,1.11f,1.09f)
            }
        };
        var path = "Assets/Prefabs/" + sp.Prefab + ".prefab";
        var existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (existing && !rebuild) return existing;
        sp.Grove = true;

        var (bark, leaves) = Materials(sp);
        if (form == RouteForm.Bloom) leaves.SetTexture("_BaseMap", FloweringTwigs());
        var meshes = Meshes(sp);
        AssetDatabase.SaveAssetIfDirty(meshes[0]);
        AssetDatabase.SaveAssetIfDirty(leaves);
        AssetDatabase.SaveAssetIfDirty(bark);
        UpdatePrefab(sp, meshes, bark, leaves);
        return AssetDatabase.LoadAssetAtPath<GameObject>(path);
    }

    // Pink sprays on two of four leaf clusters. Anchor the blossoms on existing leaves so they
    // share branch movement, alpha coverage, shadow casting and distance fade with the canopy.
    static Texture2D FloweringTwigs()
    {
        const string path = TexDir + "/CampusBloom.png";
        var random = new Random(139);
        var pixels = new Color[Atlas * Atlas];
        for (int cell = 0; cell < 4; cell++)
        {
            int x = cell % 2 * CellPx, y = cell / 2 * CellPx;
            DrawCluster(pixels, x, y, random);
            if (cell % 2 == 0) continue;
            for (int i = 0; i < 5; i++)
            {
                int u = 0, v = 0;
                for (int tries = 0; tries < 100; tries++)
                {
                    u = random.Next(70, CellPx-70);
                    v = random.Next(148, CellPx-60);
                    if (pixels[(y+v)*Atlas+x+u].a > .8f) break;
                }
                for (int j = 0; j < 3; j++)
                {
                    var p = new Vector2(u + random.Next(-23,24), v + random.Next(-19,20));
                    var tint = Color.Lerp(new(.74f,.08f,.37f), new(1f,.52f,.73f), (float)random.NextDouble());
                    for (int k = 0; k < 5; k++)
                        DrawLeaf(pixels, x,y,p, k*72+random.Next(-10,10), random.Next(12,23), 14, tint, random);
                }
            }
        }
        Dilate(pixels, Atlas);
        var texture = new Texture2D(Atlas, Atlas, TextureFormat.RGBA32, false);
        texture.SetPixels(pixels);
        texture.Apply();
        File.WriteAllBytes(path, texture.EncodeToPNG());
        Object.DestroyImmediate(texture);
        AssetDatabase.ImportAsset(path);
        Import(path, normal:false, leaves:true);
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }
}
