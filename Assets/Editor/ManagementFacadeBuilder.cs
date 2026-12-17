using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;
using Name = CampusHallNamesBuilder.Name;

/// <summary>
/// Tools → 校園 → 只重建管理學院正背面 Prefab / 放上管理學院正背面（不存場景）
///
/// The two entrances of 管理學院 (Ting's model engBuilding/CCU_Management_Bldg, from engBuilding.fbx), redone on
/// 2026/12/18 after a photo of the real front entrance (~/Downloads/379706129.jpg, not kept in Reference/): a great
/// open frame of tall plain grey square columns and red-brick beams trimmed in grey, the columns topped by stepped
/// capitals, a small dark square on the beams over every column, thin grey tie beams between the rows and, across the
/// middle bay under the beam, a grey band with 管理學院 in gold and "College of Management" under it.
///
/// The model's front (its −x side, towards the road) already has the frame's lower storey: two rows of six columns on a
/// podium and brick beams on top with short cross beams between the rows. Added there: the capitals, the tie beams, the
/// band with the names, the dark squares, and the frame's upper storey (the columns go on up as pilasters to a second
/// pair of brick beams with a grey cornice and cross beams, level with the wings' parapets), so the frame stands as tall
/// as the building as in the photo. The back (+x, towards the other road) is a block bridging the wings over a
/// two-storey colonnade; it gets the same capitals, dark squares and named band, so both entrances read alike.
///
/// One mesh (Assets/Road/Meshes/ManagementFacade_Meshes.asset; the building's own light and grey concrete and brick, at
/// the brick's UV scale, and a matte dark grey) and the names (TextMeshPro, see CampusHallNamesBuilder) in
/// Assets/Prefabs/ManagementFacade.prefab, a child of the building (local transform zero). Everything added is above
/// head height (lowest: the back band at 6 m), so it has no colliders. The model is not changed.
/// </summary>
public static class ManagementFacadeBuilder
{
    const string ScenePath = "Assets/Scenes/FirstPerson_CCU_Gate.unity";
    const string MaterialDir = "Assets/EngineeringBuilding";
    const string BuildingRoot = "engBuilding", BuildingName = "CCU_Management_Bldg";
    const string PrefabPath = "Assets/Prefabs/ManagementFacade.prefab";
    const string MeshPath = "Assets/Road/Meshes/ManagementFacade_Meshes.asset";
    const string InstanceName = "ManagementFacade";

    const int SubLight = 0, SubGrey = 1, SubBrick = 2, SubDark = 3, SubCount = 4;
    // the model's own materials for the first three; the dark squares get a matte one of their own (the model's dark
    // Mat_Metal_Gate is metallic and shines pale in the sun)
    static readonly string[] SubMaterials = { "Mat_Mg_Concrete_Light", "Mat_Concrete_Grey", "Entrance_Warm_Pink_Brick 1" };
    const string OrnamentPath = "Assets/Materials/Campus/ManagementOrnament.mat";
    // the model's brick: 0.2632 of the texture per metre along a wall, 0.25 up it
    const float BrickU = .2632f, BrickV = .25f;

    // ── the front, measured on the 2026/12/18 model (its frame: x towards the building, the front faces −x) ──
    // columns 1.08 m square in two rows, the end ones 1.22 m (and the front end ones run into the wings at z ±21.7)
    static readonly (float x0, float x1)[] FrontRows = { (5.44f, 6.52f), (11.52f, 12.60f) };
    static readonly (float z0, float z1)[] FrontCols =
        { (-21.84f, -20.62f), (-14.80f, -13.70f), (-5.76f, -4.68f), (4.68f, 5.76f), (13.70f, 14.80f), (20.62f, 21.84f) };
    const float FrontWing = 21.7f;                      // the wings' faces either side of the frame
    const float BeamBottom = 11.2f, BeamTop = 13.22f;   // the model's brick beams over the rows, x 5.28–6.70 and 11.36–12.78
    static readonly (float x0, float x1)[] BeamRows = { (5.28f, 6.70f), (11.36f, 12.78f) };
    // the model's cross beams between the rows, 0.76 wide, every 4.37 m
    static readonly float[] CrossBeams = { -17.48f, -13.11f, -8.74f, -4.37f, 0f, 4.37f, 8.74f, 13.11f, 17.48f };
    // the upper storey added on top
    const float UpperBeamBottom = 16.9f, UpperBeamTop = 18.4f, CorniceTop = 18.75f, Cornice = .15f, UpperCrossBottom = 17.4f;
    // capitals: a collar then a block, standing out 0.08 and 0.25 from the column, up to the beam
    const float FrontCollar = 9.75f, FrontCapital = 10f;
    const float TieBottom = 9.5f, TieWidth = .5f;
    // the band across the middle bay, between the columns' faces, and its names
    const float FrontBandFace = 5.5f, FrontBandBack = 6.3f, FrontBandBottom = 9f;

    // ── the back (the colonnade's columns, 0.94 m, x 85.22–86.16, 0.6 m up to the block's underside at 7.8 m) ──
    const float BackColX0 = 85.22f, BackColX1 = 86.16f, BackTop = 7.8f, BackBlockFace = 86.45f;
    static readonly (float z0, float z1)[] BackCols =
        { (-19.94f, -19.00f), (-12.16f, -11.22f), (-4.36f, -3.44f), (3.42f, 4.36f), (11.22f, 12.14f), (19.00f, 19.94f) };
    const float BackCollar = 6.45f, BackCapital = 6.7f;
    const float BackBandFace = 86.2f, BackBandBack = 85.5f, BackBandBottom = 6f;

    const float Dark = .55f;   // the dark squares' side

    static readonly Color Cream = new Color(1f, .96f, .84f);
    static Name[] Names => new[]
    {
        new Name("管理學院", FrontBandFace, 10.5f, 0f, 12f, true, -1, 70),
        new Name("College of Management", FrontBandFace, 9.5f, 0f, 5f, true, -1, 4, Cream, true),
        new Name("管理學院", BackBandFace, 7.15f, -.04f, 9.5f, true, 1, 70),
        new Name("College of Management", BackBandFace, 6.38f, -.04f, 3.8f, true, 1, 4, Cream, true),
    };

    [MenuItem("Tools/校園/只重建管理學院正背面 Prefab")]
    static void PrefabMenu()
    {
        try { Debug.Log(BuildPrefabOnly()); }
        catch (Exception e) { EditorUtility.DisplayDialog("管理學院正背面", e.Message, "OK"); throw; }
    }

    [MenuItem("Tools/校園/放上管理學院正背面（不存場景）")]
    static void PlaceMenu()
    {
        try { Debug.Log(Place()); }
        catch (Exception e) { EditorUtility.DisplayDialog("管理學院正背面", e.Message, "OK"); throw; }
    }

    public static string BuildPrefabOnly()
    {
        var mb = new MeshBuilder();
        int boxes = Front(mb) + Back(mb);

        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(MeshPath);
        bool create = !mesh;
        if (create) mesh = new Mesh { name = "ManagementFacade" };
        mb.Fill(mesh);
        if (create) AssetDatabase.CreateAsset(mesh, MeshPath);
        else EditorUtility.SetDirty(mesh);
        AssetDatabase.SaveAssetIfDirty(mesh);

        var materials = Materials();
        var font = CampusHallNamesBuilder.Font(string.Concat(Names.Where(n => !n.Latin).Select(n => n.Text)));
        var root = new GameObject(InstanceName);
        try
        {
            root.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = root.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = materials;
            foreach (var name in Names)
                foreach (bool shadow in new[] { true, false })
                    CampusHallNamesBuilder.Letters(root.transform, font, name, shadow);
            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath, out bool saved);
            if (!saved) throw new Exception("存不了 " + PrefabPath);
        }
        finally { Object.DestroyImmediate(root); }
        return $"管理學院正背面：{boxes} 個方塊、{mesh.vertexCount} 個頂點（{MeshPath}），館名 {Names.Length} 行，Prefab {PrefabPath}。";
    }

    static int Front(MeshBuilder mb)
    {
        int n = mb.Count;
        foreach (var (x0, x1) in FrontRows)
            foreach (var (z0, z1) in FrontCols)
            {
                // capitals, kept out of the wings
                mb.Box(x0 - .08f, x1 + .08f, FrontCollar, FrontCapital, Clip(z0 - .08f), Clip(z1 + .08f), SubLight);
                mb.Box(x0 - .25f, x1 + .25f, FrontCapital, BeamBottom, Clip(z0 - .25f), Clip(z1 + .25f), SubLight);
                // the column carried on up to the upper beams
                mb.Box(x0, x1, BeamTop, UpperBeamBottom, z0, z1, SubLight);
            }
        foreach (var (z0, z1) in FrontCols)
        {
            float z = (z0 + z1) / 2;
            // tie beams between the rows, under the capitals
            mb.Box(FrontRows[0].x1, FrontRows[1].x0, TieBottom, FrontCollar, z - TieWidth / 2, z + TieWidth / 2, SubLight);
            // dark squares on the front of both beams over the column
            foreach (float y in new[] { (BeamBottom + 12.9f) / 2, (UpperBeamBottom + UpperBeamTop) / 2 })
                mb.Box(BeamRows[0].x0 - .03f, BeamRows[0].x0, y - Dark / 2, y + Dark / 2, z - Dark / 2, z + Dark / 2, SubDark);
        }
        // the upper beams: brick, a light underside, a grey cornice standing out all round
        foreach (var (x0, x1) in BeamRows)
        {
            mb.Box(x0, x1, UpperBeamBottom, UpperBeamTop, -FrontWing, FrontWing, SubBrick, SubGrey, SubLight);
            mb.Box(x0 - Cornice, x1 + Cornice, UpperBeamTop, CorniceTop, -FrontWing, FrontWing, SubGrey);
        }
        foreach (float z in CrossBeams)
            mb.Box(BeamRows[0].x1, BeamRows[1].x0, UpperCrossBottom, UpperBeamTop, z - .38f, z + .38f, SubBrick, SubGrey, SubLight);
        // the band across the middle bay
        mb.Box(FrontBandFace, FrontBandBack, FrontBandBottom, BeamBottom, FrontCols[2].z1, FrontCols[3].z0, SubGrey);
        return mb.Count - n;
    }

    static int Back(MeshBuilder mb)
    {
        int n = mb.Count;
        foreach (var (z0, z1) in BackCols)
        {
            mb.Box(BackColX0 - .08f, BackColX1 + .08f, BackCollar, BackCapital, z0 - .08f, z1 + .08f, SubLight);
            mb.Box(BackColX0 - .25f, BackColX1 + .25f, BackCapital, BackTop, z0 - .25f, z1 + .25f, SubLight);
            float z = (z0 + z1) / 2, y = BackTop + .25f;
            mb.Box(BackBlockFace, BackBlockFace + .03f, y - .2f, y + .2f, z - .2f, z + .2f, SubDark);
        }
        mb.Box(BackBandBack, BackBandFace, BackBandBottom, BackTop, BackCols[2].z1, BackCols[3].z0, SubGrey);
        return mb.Count - n;
    }

    static float Clip(float z) => Mathf.Clamp(z, -FrontWing, FrontWing);

    // the scene's building draws with these (Assets/EngineeringBuilding/*.mat, set on its renderer in the scene in place
    // of the FBX's own Mat_Mgmt_* materials)
    static Material[] Materials() => SubMaterials.Select(name =>
        AssetDatabase.LoadAssetAtPath<Material>($"{MaterialDir}/{name}.mat") ?? throw new Exception($"找不到 {MaterialDir}/{name}.mat"))
        .Append(Ornament()).ToArray();

    static Material Ornament()
    {
        var mat = AssetDatabase.LoadAssetAtPath<Material>(OrnamentPath);
        if (!mat)
        {
            mat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "ManagementOrnament" };
            AssetDatabase.CreateAsset(mat, OrnamentPath);
        }
        mat.SetColor("_BaseColor", new Color(.16f, .17f, .19f));
        mat.SetFloat("_Metallic", 0f);
        mat.SetFloat("_Smoothness", .15f);
        mat.SetFloat("_EnvironmentReflections", 0f);
        mat.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
        EditorUtility.SetDirty(mat);
        AssetDatabase.SaveAssetIfDirty(mat);
        return mat;
    }

    /// <summary>Rebuilds the prefab and puts it under the scene's building if it is not there yet. Marks the scene dirty
    /// and does not save it: saving the main scene is for whoever has told the group.</summary>
    public static string Place()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new Exception("請先退出播放模式。");
        string report = BuildPrefabOnly();
        var scene = EditorSceneManager.GetActiveScene();
        if (scene.path != ScenePath) throw new Exception("請先開啟主場景 FirstPerson_CCU_Gate。");
        var building = scene.GetRootGameObjects().Where(g => g.name == BuildingRoot)
                            .Select(g => g.transform.Find(BuildingName)).FirstOrDefault(t => t)
                       ?? throw new Exception($"場景裡找不到 {BuildingRoot}/{BuildingName}。");
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        var old = building.Find(InstanceName);
        string where = $"{BuildingRoot}/{BuildingName}/{InstanceName}";
        if (old && PrefabUtility.GetCorrespondingObjectFromSource(old.gameObject) == prefab) return report + $" 沿用 {where}。";
        if (old) Undo.DestroyObjectImmediate(old.gameObject);
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, building);
        inst.transform.localPosition = Vector3.zero;
        inst.transform.localRotation = Quaternion.identity;
        inst.transform.localScale = Vector3.one;
        GameObjectUtility.SetStaticEditorFlags(inst, GameObjectUtility.GetStaticEditorFlags(building.gameObject));
        Undo.RegisterCreatedObjectUndo(inst, "管理學院正背面");
        EditorSceneManager.MarkSceneDirty(scene);
        return report + $" 放上 {where}（場景未存檔）。";
    }

    /// <summary>Axis-aligned boxes in the building's frame, each face with its own submesh: the sides one, the top and
    /// the bottom their own if given. UVs follow the model's brick scale on every face.</summary>
    class MeshBuilder
    {
        readonly List<Vector3> verts = new List<Vector3>();
        readonly List<Vector3> normals = new List<Vector3>();
        readonly List<Vector2> uvs = new List<Vector2>();
        readonly List<int>[] tris = Enumerable.Range(0, SubCount).Select(_ => new List<int>()).ToArray();
        public int Count { get; private set; }

        public void Box(float x0, float x1, float y0, float y1, float z0, float z1, int side, int top = -1, int bottom = -1)
        {
            if (x1 <= x0 || y1 <= y0 || z1 <= z0) return;
            Count++;
            if (top < 0) top = side;
            if (bottom < 0) bottom = side;
            Quad(side, Vector3.left, new Vector3(x0, y0, z1), new Vector3(x0, y0, z0), new Vector3(x0, y1, z0), new Vector3(x0, y1, z1));
            Quad(side, Vector3.right, new Vector3(x1, y0, z0), new Vector3(x1, y0, z1), new Vector3(x1, y1, z1), new Vector3(x1, y1, z0));
            Quad(side, Vector3.back, new Vector3(x0, y0, z0), new Vector3(x1, y0, z0), new Vector3(x1, y1, z0), new Vector3(x0, y1, z0));
            Quad(side, Vector3.forward, new Vector3(x1, y0, z1), new Vector3(x0, y0, z1), new Vector3(x0, y1, z1), new Vector3(x1, y1, z1));
            Quad(top, Vector3.up, new Vector3(x0, y1, z0), new Vector3(x1, y1, z0), new Vector3(x1, y1, z1), new Vector3(x0, y1, z1));
            Quad(bottom, Vector3.down, new Vector3(x0, y0, z1), new Vector3(x1, y0, z1), new Vector3(x1, y0, z0), new Vector3(x0, y0, z0));
        }

        // a, b, c, d go round the face; the triangles a-c-b and a-d-c wind clockwise seen along −n, so they face along n
        void Quad(int sub, Vector3 n, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            int i = verts.Count;
            foreach (var p in new[] { a, b, c, d })
            {
                verts.Add(p);
                normals.Add(n);
                uvs.Add(n.y != 0 ? new Vector2(p.x * BrickU, p.z * BrickV)
                      : n.x != 0 ? new Vector2(p.z * BrickU, p.y * BrickV)
                      : new Vector2(p.x * BrickU, p.y * BrickV));
            }
            tris[sub].AddRange(new[] { i, i + 2, i + 1, i, i + 3, i + 2 });
        }

        public void Fill(Mesh mesh)
        {
            mesh.Clear();
            mesh.indexFormat = verts.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.SetVertices(verts);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.subMeshCount = SubCount;
            for (int s = 0; s < SubCount; s++) mesh.SetTriangles(tris[s], s);
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
        }
    }
}
