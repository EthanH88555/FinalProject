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
        public bool Grove;               // smaller inner clumps and earlier LOD swaps for mass planting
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
            float bias = sp.Grove ? 1.7f : 1f;
            lg.SetLODs(new[]
            {
                new LOD(.12f * bias, new[] { renderers[0] }),
                new LOD(.04f * bias, new[] { renderers[1] }),
                new LOD(sp.Grove ? .025f : .0085f, new[] { renderers[2] }),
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

}
