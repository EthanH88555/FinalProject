using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using TMPro;
using UnityEngine.TextCore.LowLevel;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// Tools → 校園 → 重建資工館外牆（含場景材質） / 只重建資工館外牆 Prefab
///
/// The outside walls of 工學院一館 (資工館; Ting's model Assets/EngineeringBuilding/CCU_Engneering_Building1.fbx, in the
/// main scene at engBuilding/CCU_Engneering_Building1), redone from the 2025/8 Google Street View screenshots in
/// Reference/ (2026/12/14 16:25–16:26: the corner at the crossroads, the long side along the road, the entrance):
/// dark red-brown face brick (small 二丁掛 tiles in running bond, drawn here in code), every window framed by a grey
/// concrete hood on top and a grey sill and apron below, dark glass in dark aluminium frames (panes and a transom), white
/// air conditioners (the model's own window units recoloured and given a fan grille, plus split units standing on some
/// sills and window units in the top of others) and white downpipes down some of the piers.
///
/// The model file itself is not changed. The building in the scene draws and collides with a copy of its mesh
/// (BuildingMeshPath) in which the road-side entrance of the long wing is moved west (see EntranceFrom). Its windows
/// are found in its brick faces on every run (rasterised per facade, the enclosed gaps are the openings), so a new
/// version of the model gets matching details. The details are one mesh in Assets/Prefabs/CsieFacade.prefab, placed as
/// a child of the building (it follows the model when it moves); the dark glass is a pane 3 cm in front of the model's
/// own in each window (the model's glass material also draws its roof). The prefab also holds the entrance's sign
/// (電機工程學系, TextMeshPro) and a side door's stair tower with its colliders (2026/12/14, after the Street View
/// screenshots of 16:26 and 17:34–17:35). The building's renderer in the scene gets CSIE-only materials for its brick
/// and air-conditioner slots; the shared materials it had are used by the other buildings and stay as they are.
/// </summary>
public static partial class CsieFacadeBuilder
{
    const string ScenePath = "Assets/Scenes/FirstPerson_CCU_Gate.unity";
    const string ModelPath = "Assets/EngineeringBuilding/CCU_Engneering_Building1.fbx";
    const string BuildingName = "CCU_Engneering_Building1";
    const string PrefabPath = "Assets/Prefabs/CsieFacade.prefab";
    const string MeshPath = "Assets/Road/Meshes/CsieFacade_Meshes.asset";
    const string MatDir = "Assets/Materials/Campus";
    const string TexDir = "Assets/Materials/Campus/Textures";
    const string InstanceName = "CsieFacade";
    const string BuildingMeshPath = "Assets/Road/Meshes/CsieBuilding.asset";
    const string SignFontSource = "Assets/Fonts/kaiu.ttf";
    const string SignFontPath = "Assets/Fonts/kaiu-CampusSigns SDF.asset";   // its own atlas: kaiu SDF (資工館) stays as it is

    // ── the road-side entrance moved west (2026/12/14, after the aerial view: 電機工程學系's door is further west, by
    // the lab block standing out towards the road) ──
    // In the model's frame (x along the long wing, its road face at z 0 facing −z) the entrance — the two-storey porch
    // with its pillars and red grilles, its steps, the hall through the building behind it (穿堂) and the crown over it
    // on the roof — and the window bay either side of it lie between the pier centres x 22.5 and 49.5 (bays of 4.5 m,
    // pier centres at 4.5k; nothing but the whole-length slabs, the glass core, the roof and its parapets crosses a pier
    // centre). That stretch moves EntranceShift along the wing and the bays it moves over take its place on the other
    // side; the roof's own things (solar panels, their stands, the stair house: above RoofTop, between the parapets)
    // stay where they are.
    const float EntranceFrom = 22.5f, EntranceTo = 49.5f, EntranceShift = -9f;
    const float RoofTop = 17.95f, RoofKeepFrom = 2.2f, RoofKeepTo = 18.4f;

    // ── the entrance's sign (Street View 2025/8): between the porch's pillars (model x 32.63–39.38 before the move), in
    // front of the lower red grille (0.7 m behind the wall's face): a beige band with a dark brown plaque and the
    // department's name in gold, a red-framed notice board under it ──
    const float PorchU0 = 32.63f, PorchU1 = 39.38f, GrilleIn = .7f;
    const string SignText = "電機工程學系";

    // ── the side door (Street View 2010/11, 17:34–17:35): a brick stair tower standing TowerOut out of the road face
    // over the window column of the bay x 58.5–63 (its windows covered), up past the parapet, a recessed door at the
    // ground floor up four steps, a small canopy over it and a narrow stair window at every landing ──
    const float SideDoorU = 60.75f, TowerHalf = 2.05f, TowerOut = .6f, TowerTop = 19.6f, Coping = .12f;
    const float DoorHalf = .9f, DoorTop = 3f, DoorIn = .5f, GroundFloor = .72f;
    const int SideSteps = 4;
    const float StepTread = .3f, StepHalf = 1.2f;
    static readonly float[] Landings = { 5.4f, 9f, 12.6f, 16.2f };   // half way between the floors 3.6 m apart

    // the model's material slots, by the name of the FBX's own material, of the shared material the scene had put in
    // the slot, or of the CSIE material already there; brick and air conditioners get CSIE-only materials, the glass
    // is only read (to tell outside walls from inside ones)
    static readonly string[] BrickSlots = { "Mat_Brick_Red", "Mat_Brick_Brown", "North_Connection_Brick", "Entrance_Warm_Pink_Brick 1", "CsieBrick" };
    static readonly string[] GlassSlots = { "Mat_Window_Dark", "Mat_Glass" };
    static readonly string[] AcSlots = { "Mat_AC_Unit", "Mat_White", "CsieAcCasing" };   // the window air conditioners
    enum Role { Other, Brick, Glass, Ac }

    // ── finding the windows ──
    const float Cell = .05f;                        // raster cell on a facade (m)
    const float MinFacadeArea = 40f;                // brick planes smaller than this are piers, reveals, porch sides
    const float GlassBehindMin = .2f, GlassBehindMax = .6f;   // an outside face has glass this far behind it (model: 0.43)
    const float WinMinW = .8f, WinMaxW = 6f, WinMinH = 1.2f, WinMaxH = 3.2f;
    const float Snap = .06f;                        // window edges snap to the brick's own vertices this close

    // ── the details; d is out from the brick face (negative: into the opening; the model's glass is 0.43 m in) ──
    // hood: over the model's 0.3 m head in the top of the opening, 6 cm onto the brick above, 0.2 m out
    // (its underside 1 cm below the model's head, so the two never share a plane)
    const float HoodDown = .31f, HoodUp = .06f, HoodIn = .10f, HoodOut = .20f, HoodSide = .05f;
    // sill: a slab across the bottom of the opening and a shallower apron under it on the brick
    const float SillUp = .07f, SillDown = .03f, SillIn = .20f, SillOut = .15f, SillSide = .08f;
    const float ApronDown = .30f, ApronOut = .07f;
    // aluminium frame in front of the glass (the model's centre mullion is 8 cm wide, d -0.43 … -0.33: covered)
    const float FrameBack = -.43f, FrameFront = -.31f, FrameBar = .06f, MullionW = .07f, CentreMullionW = .1f;
    const float PaneW = .9f, TransomBelowTop = .45f;
    const float PaneOut = .03f, CurtainShare = .3f;   // the pane: 3 cm in front of the model's glass; some show curtains
    // extra air conditioners: split units on the sill, window units in the top of the opening
    const float SplitW = .78f, SplitH = .55f, SplitIn = -.14f, SplitOut = .14f, SplitShare = .28f;
    const float WinAcW = .6f, WinAcH = .42f, WinAcIn = -.30f, WinAcOut = .06f, WinAcShare = .18f, GroundAcShare = .2f;
    const float AcInset = .12f;
    // downpipes on every third pier between window columns
    const float PipeW = .09f, ClampEvery = 3.6f;
    const int PipeEvery = 3;

    const int SubTrim = 0, SubFrame = 1, SubAcCasing = 2, SubAcFront = 3, SubPipe = 4, SubGlass = 5, SubCurtain = 6,
              SubBrick = 7, SubBand = 8, SubPlaque = 9, SubBoard = 10, SubPaper = 11, SubPoster = 12, SubRose = 13, SubEnamel = 14, SubCrownGlass = 15, SubCount = 16;

    [MenuItem("Tools/校園/重建資工館外牆（含場景材質）")]
    static void Menu()
    {
        try
        {
            if (!EditorUtility.DisplayDialog("資工館外牆", "會重建 CsieFacade Prefab，並修改、儲存主場景（資工館的磚、玻璃、冷氣材質，以及放在資工館底下的外牆細部）。\n修改場景前請先跟組員說一聲。要繼續嗎？", "繼續", "取消")) return;
            Debug.Log(Build(true));
        }
        catch (Exception e) { EditorUtility.DisplayDialog("資工館外牆", e.Message, "OK"); throw; }
    }

    [MenuItem("Tools/校園/只重建資工館外牆 Prefab")]
    static void PrefabMenu()
    {
        try { Debug.Log(BuildPrefabOnly()); }
        catch (Exception e) { EditorUtility.DisplayDialog("資工館外牆", e.Message, "OK"); throw; }
    }

    /// <summary>Rebuilds the prefab, then gives the scene's building the CSIE materials and the prefab as a child;
    /// saves the scene if save.</summary>
    public static string Build(bool save)
    {
        string report = BuildPrefabOnly();
        var scene = EditorSceneManager.GetActiveScene();
        if (scene.path != ScenePath) throw new Exception("請先開啟主場景 FirstPerson_CCU_Gate。");
        var building = FindBuilding(scene) ?? throw new Exception("場景裡找不到 engBuilding/" + BuildingName + "。");
        var mr = building.GetComponent<MeshRenderer>();

        var mats = mr.sharedMaterials;
        var source = (PrefabUtility.GetCorrespondingObjectFromSource(mr) as MeshRenderer)?.sharedMaterials;
        int swapped = 0;
        for (int i = 0; i < mats.Length; i++)
        {
            var csie = CsieMaterial(RoleOf(source != null && i < source.Length && source[i] ? source[i] : mats[i]));
            if (csie && mats[i] != csie) { mats[i] = csie; swapped++; }
        }
        if (swapped > 0)
        {
            Undo.RecordObject(mr, "資工館外牆材質");
            mr.sharedMaterials = mats;
            PrefabUtility.RecordPrefabInstancePropertyModifications(mr);
        }

        // the copy of the model's mesh with the entrance moved
        bool moved = false;
        var filter = building.GetComponent<MeshFilter>();
        var copy = AssetDatabase.LoadAssetAtPath<Mesh>(BuildingMeshPath) ?? throw new Exception("找不到 " + BuildingMeshPath);
        if (filter.sharedMesh != copy)
        {
            Undo.RecordObject(filter, "資工館入口位置");
            filter.sharedMesh = copy;
            PrefabUtility.RecordPrefabInstancePropertyModifications(filter);
            moved = true;
        }

        // the model is imported without colliders: the rider rode through the walls. A MeshCollider on its own mesh,
        // as the other engineering buildings have in the scene (the details on the walls stand out 0.2 m at most)
        bool collider = false;
        var shape = filter.sharedMesh;
        var mc = building.GetComponent<MeshCollider>();
        if (!mc) { mc = Undo.AddComponent<MeshCollider>(building.gameObject); collider = true; }
        if (mc.sharedMesh != shape || mc.convex)
        {
            Undo.RecordObject(mc, "資工館碰撞");
            mc.sharedMesh = shape;
            mc.convex = false;
            collider = true;
        }

        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        var old = building.transform.Find(InstanceName);
        bool placed = false;
        if (!old || PrefabUtility.GetCorrespondingObjectFromSource(old.gameObject) != prefab)
        {
            if (old) Undo.DestroyObjectImmediate(old.gameObject);
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, building.transform);
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = Quaternion.identity;
            inst.transform.localScale = Vector3.one;
            GameObjectUtility.SetStaticEditorFlags(inst, GameObjectUtility.GetStaticEditorFlags(building.gameObject));
            Undo.RegisterCreatedObjectUndo(inst, "資工館外牆細部");
            placed = true;
        }
        EditorSceneManager.MarkSceneDirty(scene);
        if (save && !EditorSceneManager.SaveScene(scene)) throw new Exception("場景存檔失敗");
        return report + $" 場景：換了 {swapped} 個材質欄位，" + (placed ? "放上" : "沿用") + $" {BuildingName}/{InstanceName}" +
               (moved ? $"，建築改用入口西移的網格（{BuildingMeshPath}）" : "") +
               (collider ? "，加上／更新建築的 MeshCollider。" : "。");
    }

    /// <summary>Rebuilds the textures, materials, mesh and prefab only (the scene is not touched; an instance already
    /// in it updates with the prefab).</summary>
    public static string BuildPrefabOnly() => BuildPrefabOnly(false);

    /// <summary>Refresh the existing mesh assets while preserving prefab instances, materials and font atlases.</summary>
    public static string BuildGeometryOnly() => BuildPrefabOnly(true);

    static string BuildPrefabOnly(bool geometryOnly)
    {
        if (Application.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode) throw new Exception("請先離開 Play 模式再執行。");
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath) ?? throw new Exception("找不到 " + ModelPath);
        var mr = model.GetComponentInChildren<MeshRenderer>() ?? throw new Exception(ModelPath + " 裡沒有 MeshRenderer");
        var source = mr.GetComponent<MeshFilter>()?.sharedMesh ?? throw new Exception(ModelPath + " 裡沒有網格");
        var roles = mr.sharedMaterials.Select(RoleOf).ToArray();
        if (!roles.Contains(Role.Brick)) throw new Exception(ModelPath + " 沒有磚牆材質（" + string.Join("、", BrickSlots.Take(4)) + "）");
        var toRoot = model.transform.worldToLocalMatrix * mr.transform.localToWorldMatrix;
        var mesh = StoreBuildingMesh(MoveEntrance(source, toRoot, out int cutTris));

        brickUv = BrickUvPerMetre(mesh, roles, toRoot);
        if (!geometryOnly) MakeMaterials(brickUv);
        var facades = FindFacades(mesh, roles, toRoot, out int passages);
        if (facades.Count == 0 || facades.Sum(f => f.windows.Count) == 0) throw new Exception("在模型的磚牆上找不到窗戶");
        // the long wing's road face: the side door's tower and the entrance's sign stand on it
        var road = facades.FirstOrDefault(f => f.axis == 2 && f.sign < 0 && f.u0 < SideDoorU - TowerHalf && f.u1 > SideDoorU + TowerHalf && Mathf.Abs(f.pos) < .05f)
                   ?? throw new Exception("找不到長翼面向道路的外牆（側門的位置）");
        int covered = road.windows.RemoveAll(w => w.u1 > SideDoorU - TowerHalf && w.u0 < SideDoorU + TowerHalf);

        var mb = new MeshBuilder(SubCount);
        int splits = 0, winAcs = 0, grilles = 0, pipes = 0, windowCount = 0;
        FrontEntrance(mb, mesh, roles, toRoot);
        SideDoor(mb, road);
        EntranceSign(mb, road);
        for (int fi = 0; fi < facades.Count; fi++)
        {
            var f = facades[fi];
            for (int wi = 0; wi < f.windows.Count; wi++)
            {
                var w = f.windows[wi];
                if (f.axis == 0 && f.sign > 0 && Mathf.Abs(f.pos-90f) < .05f &&
                    w.u0 > 19 && w.u1 < 38 && w.v0 < 7) continue; // behind the new gallery
                windowCount++;
                WindowTrim(mb, f, w);
                WindowFrame(mb, f, w, Hash(fi * 31 + 5, wi * 3 + 1) < CurtainShare);
                foreach (var ac in w.modelAcs) { AcFront(mb, f, ac.u0, ac.u1, ac.v0, ac.v1, ac.d + .004f); grilles++; }
                var kind = ExtraAc(mb, f, w, fi, wi);
                if (kind == 1) splits++; else if (kind == 2) winAcs++;
            }
            pipes += Downpipes(mb, f);
        }

        // the mesh asset is updated in place (not deleted and made again), so the prefab and its instances keep
        // pointing at it
        string meshName = System.IO.Path.GetFileNameWithoutExtension(MeshPath);   // as the file: no import warning
        var built = mb.ToMesh(meshName);
        int verts = built.vertexCount;
        var detail = AssetDatabase.LoadAssetAtPath<Mesh>(MeshPath);
        if (detail)
        {
            // through the Mesh API (CopySerialized leaves the editor drawing the old buffers)
            detail.Clear();
            detail.indexFormat = built.indexFormat;
            detail.SetVertices(built.vertices); detail.SetNormals(built.normals);
            detail.SetTangents(built.tangents); detail.SetUVs(0, built.uv);
            detail.subMeshCount = built.subMeshCount;
            for (int i = 0; i < built.subMeshCount; i++) detail.SetTriangles(built.GetTriangles(i), i);
            detail.RecalculateBounds();
            detail.name = meshName;
            EditorUtility.SetDirty(detail);
            Object.DestroyImmediate(built);
        }
        else { detail = built; AssetDatabase.CreateAsset(detail, MeshPath); }
        AssetDatabase.SaveAssets();

        if (geometryOnly) return $"資工館外牆網格已更新，{verts} 頂點。";

        // built in a preview scene, so a prefab-only rebuild leaves the open scene untouched
        var preview = EditorSceneManager.NewPreviewScene();
        var root = EditorUtility.CreateGameObjectWithHideFlags(InstanceName, HideFlags.None);
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, preview);
        try
        {
            root.AddComponent<MeshFilter>().sharedMesh = detail;
            var r = root.AddComponent<MeshRenderer>();
            r.sharedMaterials = new[] { mTrim, mFrame, mAcCasing, mAcFront, mPipe, mGlass, mCurtain, mBrick, mBand, mPlaque, mBoard, mPaper, mPoster, mRose, mEnamel, mCrownGlass };
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            SignText3D(root.transform, road);
            SideDoorColliders(root.transform, road);
            FrontColumns(root.transform);
            FrontLetters(root.transform);
            HallLetters(root.transform);
            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath, out bool ok);
            if (!ok) throw new Exception("Prefab 存檔失敗：" + PrefabPath);
        }
        finally { EditorSceneManager.ClosePreviewScene(preview); }
        // the saved file is often byte-identical to the last one; reimport so the loaded prefab resolves its mesh again
        AssetDatabase.ImportAsset(PrefabPath, ImportAssetOptions.ForceUpdate);
        return $"資工館外牆：入口段（模型 x {EntranceFrom}～{EntranceTo}）移動 {EntranceShift} m（切開 {cutTris} 個跨界三角形，{BuildingMeshPath}）；" +
               $"{facades.Count} 面外牆、{windowCount} 扇窗（雨遮＋窗台＋窗框），" +
               $"模型冷氣加風扇格柵 {grilles} 台、加分離式冷氣 {splits} 台、窗型冷氣 {winAcs} 台、落水管 {pipes} 支；" +
               $"側門樓梯間蓋住 {covered} 扇窗；招牌「{SignText}」；" +
               $"網格 {verts} 個頂點（{PrefabPath}）；略過沒有玻璃的開口（穿堂）{passages} 個。";
    }

    static Transform FindBuilding(UnityEngine.SceneManagement.Scene scene) =>
        scene.GetRootGameObjects().Where(g => g.name == "engBuilding")
             .SelectMany(g => g.GetComponentsInChildren<Transform>(true))
             .FirstOrDefault(t => t.name == BuildingName && t.GetComponent<MeshRenderer>());

    static Role RoleOf(Material m)
    {
        if (!m) return Role.Other;
        if (BrickSlots.Contains(m.name)) return Role.Brick;
        if (GlassSlots.Contains(m.name)) return Role.Glass;
        if (AcSlots.Contains(m.name)) return Role.Ac;
        return Role.Other;
    }

    static Material CsieMaterial(Role r) => r switch
    {
        Role.Brick => mBrick ? mBrick : AssetDatabase.LoadAssetAtPath<Material>($"{MatDir}/CsieBrick.mat"),
        Role.Ac => mAcCasing ? mAcCasing : AssetDatabase.LoadAssetAtPath<Material>($"{MatDir}/CsieAcCasing.mat"),
        _ => null,
    };

    // ───────────────────────── moving the entrance ─────────────────────────

    // a vertex of the mesh with everything it carries; p is in the model's root frame (for the cuts)
    struct Vert
    {
        public Vector3 p, pos, n; public Vector4 t; public Vector2 uv;
        public static Vert Lerp(Vert a, Vert b, float k) => new()
        {
            p = Vector3.Lerp(a.p, b.p, k), pos = Vector3.Lerp(a.pos, b.pos, k), n = Vector3.Lerp(a.n, b.n, k).normalized,
            t = new Vector4(Mathf.Lerp(a.t.x, b.t.x, k), Mathf.Lerp(a.t.y, b.t.y, k), Mathf.Lerp(a.t.z, b.t.z, k), a.t.w),
            uv = Vector2.Lerp(a.uv, b.uv, k),
        };
    }

    // A copy of the model's mesh with the stretch EntranceFrom…EntranceTo moved EntranceShift along x and the stretch it
    // moves over moved the other way by its width: the triangles crossing a cut are clipped there (each part moves with
    // its own stretch), every other one moves whole; the roof's own things stay. cut: how many triangles were clipped.
    static Mesh MoveEntrance(Mesh src, Matrix4x4 toRoot, out int cut)
    {
        float width = EntranceTo - EntranceFrom;
        // the cuts and what moves between them: x < c[0] and x ≥ c[2] stay, [c0, c1) moves shift[0], [c1, c2) shift[1]
        var c = EntranceShift < 0f
            ? new[] { EntranceFrom + EntranceShift, EntranceFrom, EntranceTo }
            : new[] { EntranceFrom, EntranceTo, EntranceTo + EntranceShift };
        var shift = EntranceShift < 0f ? new[] { width, EntranceShift } : new[] { EntranceShift, -width };
        var fromRoot = toRoot.inverse;
        Vector3 Move(int slot) => slot == 1 || slot == 2 ? fromRoot.MultiplyVector(new Vector3(shift[slot - 1], 0f, 0f)) : Vector3.zero;
        int Slot(float x) => x < c[0] ? 0 : x < c[1] ? 1 : x < c[2] ? 2 : 3;

        var sv = src.vertices; var sn = src.normals; var st = src.tangents; var suv = src.uv;
        Vert In(int i) => new()
        {
            p = toRoot.MultiplyPoint3x4(sv[i]), pos = sv[i], n = i < sn.Length ? sn[i] : Vector3.up,
            t = i < st.Length ? st[i] : new Vector4(1f, 0f, 0f, 1f), uv = i < suv.Length ? suv[i] : Vector2.zero,
        };
        var verts = Enumerable.Range(0, sv.Length).Select(In).ToArray();

        var ov = new List<Vector3>(); var on = new List<Vector3>(); var ot = new List<Vector4>(); var ouv = new List<Vector2>();
        var shared = new Dictionary<(int, int), int>();
        int Add(Vert x, int slot)
        {
            ov.Add(x.pos + Move(slot)); on.Add(x.n); ot.Add(x.t); ouv.Add(x.uv);
            return ov.Count - 1;
        }
        int Copy(int i, int slot)
        {
            int s = slot == 3 ? 0 : slot;   // both sides that stay share their vertices
            if (!shared.TryGetValue((i, s), out int k)) shared[(i, s)] = k = Add(verts[i], s);
            return k;
        }

        cut = 0;
        const float eps = 1e-4f;
        var tris = new List<int>[src.subMeshCount];
        for (int sm = 0; sm < src.subMeshCount; sm++)
        {
            var t = src.GetTriangles(sm);
            var o = tris[sm] = new List<int>(t.Length);
            for (int i = 0; i < t.Length; i += 3)
            {
                Vert a = verts[t[i]], b = verts[t[i + 1]], d = verts[t[i + 2]];
                float x0 = Mathf.Min(a.p.x, Mathf.Min(b.p.x, d.p.x)), x1 = Mathf.Max(a.p.x, Mathf.Max(b.p.x, d.p.x));
                float y0 = Mathf.Min(a.p.y, Mathf.Min(b.p.y, d.p.y));
                float z0 = Mathf.Min(a.p.z, Mathf.Min(b.p.z, d.p.z)), z1 = Mathf.Max(a.p.z, Mathf.Max(b.p.z, d.p.z));
                // Electrical Engineering bay in the original FBX, before its westward shift.
                // Remove only the three backing tiles and the sealed diamond over the eaves.
                if (x0 > 31.6f && x1 < 40.4f && z0 > -.7f && z1 < 2.11f &&
                    (sm == 8 || (y0 >= 17.99f && (sm == 0 || sm == 1 || sm == 6)))) continue;
                // East portico of Building 1. Only remove the old grille, gable and
                // sign backings in this bay. Recess the glass and its collision together.
                if (x0 > 87 && z0 > 23.7f && z1 < 33.3f)
                {
                    if (sm == 6 || sm == 8 || (sm == 0 && y0 >= 17.99f && (x0 < 88.04f || x0 > 90.39f))
                        || (sm == 1 && x0 > 90.3f && y0 > 18)) continue;
                    if (sm == 1 && x0 > 88.86f && x1 < 88.98f && y0 < 7.21f)
                    {
                        var recess = fromRoot.MultiplyVector(Vector3.left * (LobbyDepth+.06f));
                        a.pos += recess; b.pos += recess; d.pos += recess;
                        o.Add(Add(a, 0)); o.Add(Add(b, 0)); o.Add(Add(d, 0));
                        continue;
                    }
                    // Low plinth under the removed grille.
                    if (sm == 0 && x0 > 89 && x1 < 89.48f && z0 > 25.1f && z1 < 31.9f && y0 < 1) continue;
                }
                bool roofThing = y0 >= RoofTop && z0 >= RoofKeepFrom && z1 <= RoofKeepTo;
                int lo = Slot(x0 + eps), hi = Slot(x1 - eps);
                if (x1 - x0 < 2f * eps) lo = hi = Slot((x0 + x1) / 2f);
                if (roofThing) lo = hi = 0;
                if (lo == hi)
                {
                    o.Add(Copy(t[i], lo)); o.Add(Copy(t[i + 1], lo)); o.Add(Copy(t[i + 2], lo));
                    continue;
                }
                // clipped at the cuts: each part a fan of new vertices
                cut++;
                for (int slot = lo; slot <= hi; slot++)
                {
                    var poly = new List<Vert> { a, b, d };
                    if (slot > 0) poly = Clip(poly, c[slot - 1], true);
                    if (slot < 3) poly = Clip(poly, c[slot], false);
                    if (poly.Count < 3) continue;
                    int first = Add(poly[0], slot);
                    var ids = new List<int> { first };
                    for (int k = 1; k < poly.Count; k++) ids.Add(Add(poly[k], slot));
                    for (int k = 1; k + 1 < ids.Count; k++) { o.Add(ids[0]); o.Add(ids[k]); o.Add(ids[k + 1]); }
                }
            }
        }

        var m = new Mesh { name = Path.GetFileNameWithoutExtension(BuildingMeshPath) };
        m.indexFormat = ov.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
        m.SetVertices(ov); m.SetNormals(on); m.SetTangents(ot); m.SetUVs(0, ouv);
        m.subMeshCount = tris.Length;
        for (int sm = 0; sm < tris.Length; sm++) m.SetTriangles(tris[sm], sm);
        m.RecalculateBounds();
        return m;
    }

    // the part of a convex polygon on one side of the plane x = at (keepAbove: x ≥ at), its order kept
    static List<Vert> Clip(List<Vert> poly, float at, bool keepAbove)
    {
        var res = new List<Vert>();
        for (int i = 0; i < poly.Count; i++)
        {
            Vert p = poly[i], q = poly[(i + 1) % poly.Count];
            bool pin = keepAbove ? p.p.x >= at : p.p.x <= at, qin = keepAbove ? q.p.x >= at : q.p.x <= at;
            if (pin) res.Add(p);
            if (pin != qin) res.Add(Vert.Lerp(p, q, (at - p.p.x) / (q.p.x - p.p.x)));
        }
        return res;
    }

    // the mesh asset updated in place (the scene's building keeps pointing at it); returns the asset
    static Mesh StoreBuildingMesh(Mesh built)
    {
        var asset = AssetDatabase.LoadAssetAtPath<Mesh>(BuildingMeshPath);
        if (!asset)
        {
            AssetDatabase.CreateAsset(built, BuildingMeshPath);
            return built;
        }
        asset.Clear();
        asset.indexFormat = built.indexFormat;
        asset.SetVertices(built.vertices); asset.SetNormals(built.normals);
        asset.SetTangents(built.tangents); asset.SetUVs(0, built.uv);
        asset.subMeshCount = built.subMeshCount;
        for (int i = 0; i < built.subMeshCount; i++) asset.SetTriangles(built.GetTriangles(i), i);
        asset.RecalculateBounds();
        asset.name = built.name;
        EditorUtility.SetDirty(asset);
        Object.DestroyImmediate(built);
        return asset;
    }

    // ───────────────────────── finding the facades and their windows ─────────────────────────

    sealed class Window
    {
        public float u0, u1, v0, v1;
        public int acSide;   // which end the model's air conditioner stands at: -1 the low-u end, +1 the high-u end, 0 none
        public readonly List<(float u0, float u1, float v0, float v1, float d)> modelAcs = new();
        public bool Ground;
    }

    sealed class Facade
    {
        public int axis, sign;   // faces along ±x (axis 0, u runs along z) or ±z (axis 2, u runs along x)
        public float pos, area, glassIn;   // glassIn: how far behind the brick face the model's glass is
        public float u0 = float.MaxValue, u1 = float.MinValue, v0 = float.MaxValue, v1 = float.MinValue;
        public readonly List<Vector3> tris = new();
        public readonly List<Window> windows = new();
        public bool[] solid; public float gu0, gv0; public int gw, gh;   // the raster (true: brick or base)

        public Vector3 N => axis == 0 ? new Vector3(sign, 0f, 0f) : new Vector3(0f, 0f, sign);
        // +1 if u grows to the right of someone looking at this face from outside
        public float RightSign => Vector3.Dot(Vector3.Cross(N, Vector3.up), axis == 0 ? Vector3.forward : Vector3.right);
        public Vector3 P(float u, float v, float d) => axis == 0 ? new Vector3(pos + sign * d, v, u) : new Vector3(u, v, pos + sign * d);
        public float U(Vector3 p) => axis == 0 ? p.z : p.x;
        public float D(Vector3 p) => sign * ((axis == 0 ? p.x : p.z) - pos);
        public bool SolidAt(float u, float v)
        {
            int i = Mathf.FloorToInt((u - gu0) / Cell), j = Mathf.FloorToInt((v - gv0) / Cell);
            return i >= 0 && j >= 0 && i < gw && j < gh && solid[j * gw + i];
        }
    }

    // a flat triangle facing along an axis: which axis, which way, and the plane's coordinate; false if it's slanted
    static bool AxisFace(Vector3 a, Vector3 b, Vector3 c, out int axis, out int sign, out float pos)
    {
        var n = Vector3.Cross(b - a, c - a);
        axis = sign = 0; pos = 0f;
        if (n.sqrMagnitude < 1e-12f) return false;
        n.Normalize();
        if (Mathf.Abs(n.x) > .98f) { axis = 0; sign = n.x > 0f ? 1 : -1; pos = (a.x + b.x + c.x) / 3f; return true; }
        if (Mathf.Abs(n.z) > .98f) { axis = 2; sign = n.z > 0f ? 1 : -1; pos = (a.z + b.z + c.z) / 3f; return true; }
        return false;
    }

    static List<Facade> FindFacades(Mesh mesh, Role[] roles, Matrix4x4 toRoot, out int passages)
    {
        passages = 0;
        var v = mesh.vertices.Select(p => toRoot.MultiplyPoint3x4(p)).ToArray();
        var planes = new Dictionary<(int, int, int), Facade>();
        var glass = new List<(int axis, int sign, float pos, Bounds b)>();
        var acFaces = new List<(int axis, int sign, float pos, Vector3 a, Vector3 b, Vector3 c)>();
        for (int s = 0; s < mesh.subMeshCount && s < roles.Length; s++)
        {
            if (roles[s] == Role.Other) continue;
            var t = mesh.GetTriangles(s);
            for (int i = 0; i < t.Length; i += 3)
            {
                Vector3 a = v[t[i]], b = v[t[i + 1]], c = v[t[i + 2]];
                if (!AxisFace(a, b, c, out int axis, out int sign, out float pos)) continue;
                if (roles[s] == Role.Glass)
                {
                    var bb = new Bounds(a, Vector3.zero); bb.Encapsulate(b); bb.Encapsulate(c);
                    glass.Add((axis, sign, pos, bb));
                }
                else if (roles[s] == Role.Ac) acFaces.Add((axis, sign, pos, a, b, c));
                else
                {
                    var key = (axis, sign, Mathf.RoundToInt(pos * 100f));
                    if (!planes.TryGetValue(key, out var f)) planes[key] = f = new Facade { axis = axis, sign = sign, pos = pos };
                    f.tris.Add(a); f.tris.Add(b); f.tris.Add(c);
                    f.area += Vector3.Cross(b - a, c - a).magnitude / 2f;
                    foreach (var p in new[] { a, b, c })
                    {
                        float u = f.U(p);
                        f.u0 = Mathf.Min(f.u0, u); f.u1 = Mathf.Max(f.u1, u);
                        f.v0 = Mathf.Min(f.v0, p.y); f.v1 = Mathf.Max(f.v1, p.y);
                    }
                }
            }
        }

        var result = new List<Facade>();
        foreach (var f in planes.Values.Where(f => f.area >= MinFacadeArea)
                     .OrderBy(f => f.axis).ThenBy(f => f.sign).ThenBy(f => f.pos))
        {
            // an outside face has the building's glass behind its openings, facing the same way (the wall's inner face
            // has the same openings, but no glass behind them)
            var behind = glass.Where(g => g.axis == f.axis && g.sign == f.sign && f.sign * (f.pos - g.pos) >= GlassBehindMin
                                          && f.sign * (f.pos - g.pos) <= GlassBehindMax).ToList();
            if (behind.Count == 0) continue;
            FindWindows(f);
            // glass behind the opening: at its middle or a quarter in from either side (the model's own mullions)
            bool Glazed(Window w) => new[] { .5f, .25f, .75f }.Any(k => behind.Any(g =>
            {
                float uc = Mathf.Lerp(w.u0, w.u1, k), vc = (w.v0 + w.v1) / 2f;
                float gu0 = f.axis == 0 ? g.b.min.z : g.b.min.x, gu1 = f.axis == 0 ? g.b.max.z : g.b.max.x;
                return uc > gu0 && uc < gu1 && vc > g.b.min.y && vc < g.b.max.y;
            }));
            int glazed = f.windows.Count(Glazed);
            if (f.windows.Count == 0 || glazed * 2 < f.windows.Count) continue;
            // an opening of an outside wall with no glass is no window: the model's through passages (穿堂) open there,
            // and a pane over one was ridden through as if through glass
            passages += f.windows.RemoveAll(w => !Glazed(w));
            f.glassIn = behind.Min(g => f.sign * (f.pos - g.pos));
            // the model's air conditioners: their fronts face the same way, just inside the opening
            foreach (var ac in acFaces.Where(x => x.axis == f.axis && x.sign == f.sign))
            {
                float d = f.D(ac.a);
                if (d < -.1f || d > .05f) continue;
                float au0 = Mathf.Min(f.U(ac.a), Mathf.Min(f.U(ac.b), f.U(ac.c))), au1 = Mathf.Max(f.U(ac.a), Mathf.Max(f.U(ac.b), f.U(ac.c)));
                float av0 = Mathf.Min(ac.a.y, Mathf.Min(ac.b.y, ac.c.y)), av1 = Mathf.Max(ac.a.y, Mathf.Max(ac.b.y, ac.c.y));
                var w = f.windows.FirstOrDefault(x => au0 > x.u0 - .02f && au1 < x.u1 + .02f && av0 > x.v0 - .02f && av1 < x.v1 + .02f);
                if (w == null || w.modelAcs.Any(o => Mathf.Abs(o.u0 - au0) < .01f && Mathf.Abs(o.v0 - av0) < .01f)) continue;
                w.modelAcs.Add((au0, au1, av0, av1, d));
                w.acSide = (au0 + au1) / 2f < (w.u0 + w.u1) / 2f ? -1 : 1;
            }
            result.Add(f);
        }
        return result;
    }

    // Rasterises the facade's brick (and counts the strip under it, the base, as wall); the empty regions the outside
    // can't reach are the openings; the window-shaped ones are kept, their edges snapped to the brick's own vertices.
    static void FindWindows(Facade f)
    {
        f.gu0 = f.u0 - .2f; f.gv0 = 0f;
        f.gw = Mathf.CeilToInt((f.u1 + .2f - f.gu0) / Cell);
        f.gh = Mathf.CeilToInt((f.v1 + .2f - f.gv0) / Cell);
        int W = f.gw, H = f.gh;
        var solid = f.solid = new bool[W * H];
        for (int j = 0; j < H; j++)
            if (f.gv0 + (j + .5f) * Cell < f.v0)
                for (int i = 1; i < W - 1; i++) solid[j * W + i] = true;
        var us = new List<float>(); var vs = new List<float>();
        for (int k = 0; k < f.tris.Count; k += 3)
        {
            Vector2 a = new(f.U(f.tris[k]), f.tris[k].y), b = new(f.U(f.tris[k + 1]), f.tris[k + 1].y), c = new(f.U(f.tris[k + 2]), f.tris[k + 2].y);
            us.Add(a.x); us.Add(b.x); us.Add(c.x); vs.Add(a.y); vs.Add(b.y); vs.Add(c.y);
            int i0 = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(a.x, Mathf.Min(b.x, c.x)) - f.gu0) / Cell));
            int i1 = Mathf.Min(W - 1, Mathf.CeilToInt((Mathf.Max(a.x, Mathf.Max(b.x, c.x)) - f.gu0) / Cell));
            int j0 = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(a.y, Mathf.Min(b.y, c.y)) - f.gv0) / Cell));
            int j1 = Mathf.Min(H - 1, Mathf.CeilToInt((Mathf.Max(a.y, Mathf.Max(b.y, c.y)) - f.gv0) / Cell));
            for (int j = j0; j <= j1; j++)
                for (int i = i0; i <= i1; i++)
                {
                    var p = new Vector2(f.gu0 + (i + .5f) * Cell, f.gv0 + (j + .5f) * Cell);
                    float e0 = Edge(a, b, p), e1 = Edge(b, c, p), e2 = Edge(c, a, p);
                    if ((e0 >= -1e-5f && e1 >= -1e-5f && e2 >= -1e-5f) || (e0 <= 1e-5f && e1 <= 1e-5f && e2 <= 1e-5f)) solid[j * W + i] = true;
                }
        }

        // flood the outside from the border; what's left empty are openings
        var mark = new int[W * H];   // 0 unvisited, -1 outside, k > 0 opening k
        var queue = new Queue<int>();
        void Seed(int idx, int label) { if (!solid[idx] && mark[idx] == 0) { mark[idx] = label; queue.Enqueue(idx); } }
        void Flood(int label)
        {
            while (queue.Count > 0)
            {
                int idx = queue.Dequeue(), i = idx % W, j = idx / W;
                if (i > 0) Seed(idx - 1, label);
                if (i < W - 1) Seed(idx + 1, label);
                if (j > 0) Seed(idx - W, label);
                if (j < H - 1) Seed(idx + W, label);
            }
        }
        for (int i = 0; i < W; i++) { Seed(i, -1); Seed((H - 1) * W + i, -1); }
        for (int j = 0; j < H; j++) { Seed(j * W, -1); Seed(j * W + W - 1, -1); }
        Flood(-1);

        us.Sort(); vs.Sort();
        int label = 0;
        for (int idx = 0; idx < W * H; idx++)
        {
            if (solid[idx] || mark[idx] != 0) continue;
            label++;
            Seed(idx, label);
            int count = 0, mi = W, ma = -1, mj = H, mx = -1;
            while (queue.Count > 0)
            {
                int q = queue.Dequeue(), i = q % W, j = q / W;
                count++; mi = Mathf.Min(mi, i); ma = Mathf.Max(ma, i); mj = Mathf.Min(mj, j); mx = Mathf.Max(mx, j);
                if (i > 0) Seed(q - 1, label);
                if (i < W - 1) Seed(q + 1, label);
                if (j > 0) Seed(q - W, label);
                if (j < H - 1) Seed(q + W, label);
            }
            float w = (ma - mi + 1) * Cell, h = (mx - mj + 1) * Cell;
            if (count < .92f * (ma - mi + 1) * (mx - mj + 1)) continue;   // not a rectangle
            if (w < WinMinW || w > WinMaxW || h < WinMinH || h > WinMaxH) continue;
            var win = new Window
            {
                u0 = SnapTo(us, f.gu0 + mi * Cell), u1 = SnapTo(us, f.gu0 + (ma + 1) * Cell),
                v0 = SnapTo(vs, f.gv0 + mj * Cell), v1 = SnapTo(vs, f.gv0 + (mx + 1) * Cell),
            };
            win.Ground = win.v0 < f.v0 + .05f;
            f.windows.Add(win);
        }
        f.windows.Sort((a, b) => a.v0 != b.v0 ? a.v0.CompareTo(b.v0) : a.u0.CompareTo(b.u0));
    }

    static float Edge(Vector2 a, Vector2 b, Vector2 p) => (b.x - a.x) * (p.y - a.y) - (b.y - a.y) * (p.x - a.x);

    static float SnapTo(List<float> sorted, float x)
    {
        int k = sorted.BinarySearch(x);
        if (k < 0) k = ~k;
        float best = x, bd = Snap;
        for (int i = Mathf.Max(0, k - 1); i <= Mathf.Min(sorted.Count - 1, k); i++)
            if (Mathf.Abs(sorted[i] - x) < bd) { bd = Mathf.Abs(sorted[i] - x); best = sorted[i]; }
        return best;
    }

    // the model's brick UVs are a box projection: how many UV units per metre
    static float BrickUvPerMetre(Mesh mesh, Role[] roles, Matrix4x4 toRoot)
    {
        var v = mesh.vertices; var uv = mesh.uv;
        if (uv.Length != v.Length) return .25f;
        var ratios = new List<float>();
        for (int s = 0; s < mesh.subMeshCount && s < roles.Length && ratios.Count < 400; s++)
        {
            if (roles[s] != Role.Brick) continue;
            var t = mesh.GetTriangles(s);
            for (int i = 0; i < t.Length && ratios.Count < 400; i += 3)
            {
                float dp = (toRoot.MultiplyPoint3x4(v[t[i + 1]]) - toRoot.MultiplyPoint3x4(v[t[i]])).magnitude;
                if (dp > .2f) ratios.Add((uv[t[i + 1]] - uv[t[i]]).magnitude / dp);
            }
        }
        if (ratios.Count == 0) return .25f;
        ratios.Sort();
        return Mathf.Max(.01f, ratios[ratios.Count / 2]);
    }

    // ───────────────────────── the details ─────────────────────────

    // a box from (u0, v0, d0) to (u1, v1, d1) in the facade's frame
    static void Box(MeshBuilder mb, int sub, Facade f, float u0, float u1, float v0, float v1, float d0, float d1, bool front = true)
    {
        Vector3 p = f.P(u0, v0, d0), q = f.P(u1, v1, d1);
        mb.Box(sub, Vector3.Min(p, q), Vector3.Max(p, q), front ? (Vector3?)null : f.N);
    }

    // a bar seen only from outside: front and both sides (no back, top or bottom)
    static void Bar(MeshBuilder mb, int sub, Facade f, float u0, float u1, float v0, float v1, float d0, float d1, bool vertical)
    {
        Vector3 p = f.P(u0, v0, d0), q = f.P(u1, v1, d1);
        Vector3 min = Vector3.Min(p, q), max = Vector3.Max(p, q);
        var along = f.axis == 0 ? Vector3.forward : Vector3.right;
        var keep = vertical ? new[] { f.N, along, -along } : new[] { f.N, Vector3.up, Vector3.down };
        mb.Box(sub, min, max, null, keep);
    }

    static void WindowTrim(MeshBuilder mb, Facade f, Window w)
    {
        Box(mb, SubTrim, f, w.u0 - HoodSide, w.u1 + HoodSide, w.v1 - HoodDown, w.v1 + HoodUp, -HoodIn, HoodOut);
        Box(mb, SubTrim, f, w.u0 - SillSide, w.u1 + SillSide, w.v0 - SillDown, w.v0 + SillUp, -SillIn, SillOut);
        Box(mb, SubTrim, f, w.u0 - HoodSide, w.u1 + HoodSide, w.v0 - ApronDown, w.v0 - SillDown, -.02f, ApronOut);
    }

    static void WindowFrame(MeshBuilder mb, Facade f, Window w, bool curtain)
    {
        float g0 = w.v0 + SillUp, g1 = w.v1 - HoodDown;   // the glass seen between sill and hood
        if (g1 - g0 < .4f) return;
        float W = w.u1 - w.u0, pane = PaneOut - f.glassIn;
        mb.Quad(curtain ? SubCurtain : SubGlass, f.P(w.u0, w.v0, pane), f.P(w.u1, w.v0, pane), f.P(w.u1, g1 + .01f, pane), f.P(w.u0, g1 + .01f, pane), f.N);
        Bar(mb, SubFrame, f, w.u0, w.u0 + FrameBar, g0, g1, FrameBack, FrameFront, true);
        Bar(mb, SubFrame, f, w.u1 - FrameBar, w.u1, g0, g1, FrameBack, FrameFront, true);
        Bar(mb, SubFrame, f, w.u0 + FrameBar, w.u1 - FrameBar, g0, g0 + FrameBar, FrameBack, FrameFront, false);
        Bar(mb, SubFrame, f, w.u0 + FrameBar, w.u1 - FrameBar, g1 - FrameBar, g1, FrameBack, FrameFront, false);
        if (g1 - g0 > 1.2f)
            Bar(mb, SubFrame, f, w.u0 + FrameBar, w.u1 - FrameBar, g1 - TransomBelowTop - FrameBar, g1 - TransomBelowTop, FrameBack, FrameFront, false);
        int panes = Mathf.Max(2, Mathf.RoundToInt(W / PaneW));
        for (int k = 1; k < panes; k++)
        {
            float uc = w.u0 + W * k / panes;
            float half = (Mathf.Abs(uc - (w.u0 + w.u1) / 2f) < .05f ? CentreMullionW : MullionW) / 2f;
            Bar(mb, SubFrame, f, uc - half, uc + half, g0 + FrameBar, g1 - FrameBar, FrameBack, FrameFront, true);
        }
    }

    // the fan-grille face of an air conditioner (texture left to right as seen from outside)
    static void AcFront(MeshBuilder mb, Facade f, float u0, float u1, float v0, float v1, float d)
    {
        bool rightIsUp = f.RightSign > 0f;
        float ul = rightIsUp ? u0 : u1, ur = rightIsUp ? u1 : u0;
        mb.Quad(SubAcFront, f.P(ul, v0, d), f.P(ur, v0, d), f.P(ur, v1, d), f.P(ul, v1, d), f.N,
                new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1));
    }

    static void AcUnit(MeshBuilder mb, Facade f, float u0, float u1, float v0, float v1, float d0, float d1)
    {
        Box(mb, SubAcCasing, f, u0, u1, v0, v1, d0, d1, front: false);
        AcFront(mb, f, u0, u1, v0, v1, d1);
    }

    // 1: a split unit on the sill, 2: a window unit in the top of the opening, 0: none
    static int ExtraAc(MeshBuilder mb, Facade f, Window w, int fi, int wi)
    {
        float r = Hash(fi * 131 + 7, wi), r2 = Hash(wi * 17 + 3, fi);
        int side = w.acSide != 0 ? -w.acSide : (r2 < .5f ? -1 : 1);   // away from the model's own unit
        float g1 = w.v1 - HoodDown;
        if (!w.Ground && r < SplitShare)
        {
            float a = side < 0 ? w.u0 + AcInset : w.u1 - AcInset - SplitW;
            AcUnit(mb, f, a, a + SplitW, w.v0 + SillUp, w.v0 + SillUp + SplitH, SplitIn, SplitOut);
            return 1;
        }
        if (r < (w.Ground ? GroundAcShare : SplitShare + WinAcShare))
        {
            float a = side < 0 ? w.u0 + AcInset : w.u1 - AcInset - WinAcW;
            AcUnit(mb, f, a, a + WinAcW, g1 - WinAcH - .02f, g1 - .02f, WinAcIn, WinAcOut);
            return 2;
        }
        return 0;
    }

    // a downpipe down every third pier between window columns, where the pier runs unbroken from the base to above
    // the top windows; it stops 0.1 m under the pier's top
    static int Downpipes(MeshBuilder mb, Facade f)
    {
        var cols = f.windows.Select(w => (w.u0, w.u1)).GroupBy(c => Mathf.RoundToInt(c.u0 * 20f))
                    .Select(g => g.First()).OrderBy(c => c.u0).ToList();
        float need = f.windows.Max(w => w.v1) + HoodUp + .1f;
        int n = 0, pier = 0;
        for (int k = 0; k + 1 < cols.Count; k++)
        {
            float gap = cols[k + 1].u0 - cols[k].u1;
            if (gap < .5f || gap > 2.5f) continue;
            if (pier++ % PipeEvery != 1) continue;
            float uc = (cols[k].u1 + cols[k + 1].u0) / 2f, top = f.v0;
            while (top < f.v1 + Cell && f.SolidAt(uc, top + Cell / 2f)) top += Cell;
            if (top < need) continue;
            top -= .1f;
            Box(mb, SubPipe, f, uc - PipeW / 2f, uc + PipeW / 2f, .12f, top, 0f, PipeW + .02f);
            for (float y = 1.6f; y < top - .3f; y += ClampEvery)
                Box(mb, SubPipe, f, uc - PipeW, uc + PipeW, y, y + .05f, 0f, PipeW + .04f);
            n++;
        }
        return n;
    }

    static float Hash(int a, int b) { uint h = (uint)(a * 374761393 + b * 668265263); h = (h ^ (h >> 13)) * 1274126177u; return (h ^ (h >> 16)) / (float)uint.MaxValue; }

    // ───────────────────────── materials and textures ─────────────────────────

    // Door, tower and steps use the same dimensions for the visible geometry and the collision shapes.
    static void TowerParts(Action<int,float,float,float,float,float,float> add)
    {
        add(SubBrick, -TowerHalf, -DoorHalf, 0, DoorTop, 0, TowerOut);
        add(SubBrick, DoorHalf, TowerHalf, 0, DoorTop, 0, TowerOut);
        add(SubBrick, -TowerHalf, TowerHalf, DoorTop, TowerTop - Coping, 0, TowerOut);
        add(SubTrim, -TowerHalf, TowerHalf, TowerTop - Coping, TowerTop, 0, TowerOut);
        add(SubGlass, -DoorHalf, DoorHalf, GroundFloor, DoorTop, 0, TowerOut - DoorIn);
        add(SubTrim, -DoorHalf, DoorHalf, 0, GroundFloor, 0, TowerOut);
        for (int i = 0; i < SideSteps; i++)
        {
            float d = TowerOut + i * StepTread;
            add(SubTrim, -StepHalf, StepHalf, 0, GroundFloor * (SideSteps-i) / SideSteps, d, d + StepTread);
        }
    }

    static void SideDoorColliders(Transform root, Facade f)
    {
        var go = new GameObject("SideDoor");
        go.transform.SetParent(root, false);
        go.transform.localPosition = f.P(SideDoorU, 0, 0);
        TowerParts((sub, a,b,y,h,d,e) =>
        {
            var box = go.AddComponent<BoxCollider>();
            box.center = new Vector3((a+b)/2, (y+h)/2, -(d+e)/2);
            box.size = new Vector3(b-a, h-y, e-d);
        });
    }

    static void SideDoor(MeshBuilder mb, Facade f)
    {
        void Part(int sub, float a, float b, float y, float h, float d, float e) =>
            Box(mb, sub, f, SideDoorU+a, SideDoorU+b, y, h, d, e);
        TowerParts(Part);
        const float face = TowerOut - DoorIn;
        foreach (float x in new[] { -DoorHalf+.04f, 0, DoorHalf-.04f })
            Part(SubFrame,x-.04f,x+.04f,GroundFloor,DoorTop,face,face+.055f);
        foreach (float y in new[] { GroundFloor, 2.55f, DoorTop-.08f })
            Part(SubFrame,-DoorHalf,DoorHalf,y,y+.08f,face,face+.06f);
        foreach (float x in new[] { -.115f, .115f })
            Part(SubPipe,x-.016f,x+.016f,1.51f,1.89f,face+.01f,face+.095f);
        Part(SubTrim,-1.29f,1.29f,DoorTop,DoorTop+.13f,TowerOut,TowerOut+1.07f);
        Part(SubFrame,-1.3f,1.3f,DoorTop+.13f,DoorTop+.18f,TowerOut,TowerOut+1.08f);
        foreach (float y in Landings)
        {
            Part(SubFrame,-.52f,.52f,y-.76f,y+.76f,TowerOut,TowerOut+.04f);
            Part(SubGlass,-.46f,.46f,y-.70f,y+.70f,TowerOut+.04f,TowerOut+.05f);
            Part(SubFrame,-.46f,.46f,y+.19f,y+.24f,TowerOut+.05f,TowerOut+.07f);
            Part(SubTrim,-.58f,.58f,y-.84f,y-.76f,TowerOut,TowerOut+.14f);
        }
    }

    const float SignCentre = (PorchU0 + PorchU1) / 2 + EntranceShift;
    static void EntranceSign(MeshBuilder mb, Facade f)
    {
        const float back = -GrilleIn + .01f;
        Box(mb,SubBand,f,PorchU0+EntranceShift,PorchU1+EntranceShift,1.95f,2.45f,back,back+.06f);
        void Panel(int sub, float a, float b, float y, float h, float depth) =>
            Box(mb,sub,f,SignCentre+a,SignCentre+b,y,h,back+.06f,back+depth);
        Panel(SubPlaque,-1.32f,1.32f,1.985f,2.415f,.115f);
        Panel(SubBoard,-2.48f,2.48f,.95f,1.9f,.09f);
        Panel(SubPaper,-2.41f,-.03f,1.02f,1.83f,.10f);
        Panel(SubPoster,.03f,2.41f,1.02f,1.83f,.10f);
        for (int i=0;i<5;i++)
        {
            float x=.16f+i*.45f;
            Panel(SubPaper,x,x+.31f,1.34f,1.74f,.106f);
            Panel(SubTrim,x-2.48f,x-2.16f,1.14f,1.62f,.106f);
        }
    }

    static TMP_FontAsset SignFont()
    {
        var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(SignFontPath);
        if (font && (SignText+HallName).All(c => font.HasCharacter(c))) return font;
        var source = AssetDatabase.LoadAssetAtPath<Font>(SignFontSource);
        if (!source) throw new Exception("找不到 " + SignFontSource);
        bool create = !font;
        if (create) font = TMP_FontAsset.CreateFontAsset(source,64,6,GlyphRenderMode.SDFAA,512,512,AtlasPopulationMode.Dynamic,false);
        font.atlasPopulationMode = AtlasPopulationMode.Dynamic;
        try
        {
            if (!font.TryAddCharacters(SignText+HallName,out string missing)) throw new Exception("電機系招牌缺字 " + missing);
        }
        finally { font.atlasPopulationMode = AtlasPopulationMode.Static; }
        if (create)
        {
            font.name = Path.GetFileNameWithoutExtension(SignFontPath);
            AssetDatabase.CreateAsset(font,SignFontPath);
            font.atlasTextures[0].name = font.name + " Atlas";
            font.material.name = font.name + " Material";
            AssetDatabase.AddObjectToAsset(font.atlasTextures[0],font);
            AssetDatabase.AddObjectToAsset(font.material,font);
        }
        EditorUtility.SetDirty(font.atlasTextures[0]);
        EditorUtility.SetDirty(font);
        AssetDatabase.SaveAssetIfDirty(font);
        return font;
    }

    static void SignText3D(Transform root, Facade f)
    {
        var go = new GameObject(SignText,typeof(RectTransform));
        go.transform.SetParent(root,false);
        var text = go.AddComponent<TextMeshPro>();
        text.font = SignFont();
        text.text = SignText;
        text.fontSize = 3.5f;
        text.characterSpacing = 7;
        text.color = new Color(1,.84f,.36f);
        text.alignment = TextAlignmentOptions.Center;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.rectTransform.sizeDelta = new Vector2(2.6f,.43f);
        text.rectTransform.localPosition = f.P(SignCentre,2.2f,-GrilleIn+.135f);
        text.ForceMeshUpdate(true);
    }

    static float brickUv;
    static Material mBand, mPlaque, mBoard, mPaper, mPoster;
    static Material mBrick, mGlass, mCurtain, mAcCasing, mAcFront, mTrim, mFrame, mPipe;

    // the brick texture covers BrickTile × BrickTile metres: 8 tiles of 0.24 m across, 28 courses of 0.0686 m up
    const float BrickTile = 1.92f;

    static void MakeMaterials(float uvPerMetre)
    {
        if (!AssetDatabase.IsValidFolder(MatDir)) AssetDatabase.CreateFolder("Assets/Materials", "Campus");
        if (!AssetDatabase.IsValidFolder(TexDir)) AssetDatabase.CreateFolder(MatDir, "Textures");
        var brick = Texture("CsieBrick", 1024, DrawBrick);
        var acFace = Texture("CsieAcFront", 256, DrawAcFront);
        float tile = 1f / (uvPerMetre * BrickTile);
        mEnamel = Mat("CsieEnamel",new Color(.14f,.18f,.24f),.26f);
        mRose = Mat("CsieFrontTile", Color.white, .18f, Texture("CsieFrontTile", 512, DrawFrontTile), 0f, new Vector2(tile, tile));
        mBrick = Mat("CsieBrick", Color.white, .12f, brick, 0f, new Vector2(tile, tile));
        // no environment reflection: the sky box would light every pane up (nothing occludes it), the photos' panes
        // are dark; the sun's highlight stays
        mGlass = Mat("CsieGlass", new Color(.15f, .19f, .2f), .8f);
        mCurtain = Mat("CsieGlass_Curtain", new Color(.5f, .47f, .4f), .6f);   // beige curtains behind the glass
        foreach (var g in new[] { mGlass, mCurtain })
        {
            g.SetFloat("_EnvironmentReflections", 0f);
            g.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
        }
        // Sky-reflective blue-slate glass for the top diamond crown skylight (keeps environment reflections on).
        mCrownGlass = Mat("CsieCrownGlass", new Color(.14f, .28f, .42f), .94f, null, .18f);
        mCrownGlass.SetFloat("_EnvironmentReflections", 1f);
        mCrownGlass.DisableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
        mAcCasing = Mat("CsieAcCasing", new Color(.86f, .86f, .83f), .35f);
        mAcFront = Mat("CsieAcFront", Color.white, .3f, acFace);
        mTrim = Mat("CsieTrim", new Color(.6f, .6f, .58f), .12f);
        mFrame = Mat("CsieFrame", new Color(.27f, .27f, .28f), .45f, null, .3f);
        mBand = Mat("CsieBand", new Color(.84f,.78f,.66f),.15f);
        mPlaque = Mat("CsiePlaque", new Color(.21f,.12f,.08f),.32f);
        mBoard = Mat("CsieBoard", new Color(.63f,.105f,.08f),.28f);
        mPaper = Mat("CsiePaper", new Color(.96f,.95f,.9f),.12f);
        mPoster = Mat("CsiePoster", new Color(.12f,.32f,.61f),.18f);
        mPipe = Mat("CsiePipe", new Color(.84f, .84f, .82f), .3f);
        AssetDatabase.SaveAssets();
    }

    static Material Mat(string name, Color c, float smooth, Texture2D tex = null, float metal = 0f, Vector2? tiling = null)
    {
        string path = $"{MatDir}/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m)
        {
            m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(m, path);
        }
        m.SetColor("_BaseColor", c);
        m.SetTexture("_BaseMap", tex);
        m.SetTextureScale("_BaseMap", tiling ?? Vector2.one);
        m.SetFloat("_Smoothness", smooth);
        m.SetFloat("_Metallic", metal);
        m.enableInstancing = true;
        EditorUtility.SetDirty(m);
        return m;
    }

    static Texture2D Texture(string name, int size, Func<int, int, int, Color> draw)
    {
        string path = $"{TexDir}/{name}.png";
        var tex = new Texture2D(size, size, TextureFormat.RGB24, false);
        var px = new Color[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                px[y * size + x] = draw(x, y, size);
        tex.SetPixels(px);
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path);
        var imp = (TextureImporter)AssetImporter.GetAtPath(path);
        imp.wrapMode = TextureWrapMode.Repeat;
        imp.mipmapEnabled = true;
        imp.anisoLevel = 4;
        imp.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    // dark red-brown 二丁掛 face brick (the photos): 0.23 × 0.06 m tiles with ~9 mm joints in running bond, each tile a
    // little different (some darker, some with a purplish cast, as weathered in the photos), grey-brown joints
    static Color DrawBrick(int x, int y, int size)
    {
        float m = size / BrickTile;   // pixels per metre
        float course = BrickTile / 28f * m, len = BrickTile / 8f * m, joint = .009f * m;
        int row = Mathf.FloorToInt(y / course);
        float off = row % 2 == 0 ? 0f : len / 2f;
        float xs = (x + off) % size;
        int col = Mathf.FloorToInt(xs / len);
        float fy = y - row * course, fx = xs - col * len;
        float n = Hash(x * 3 + 1, y * 5 + 2) - .5f;
        if (fy < joint || fx < joint) return new Color(.42f + .03f * n, .38f + .03f * n, .36f + .03f * n);
        int id = col * 41 + row * 7;
        float v = Hash(id, 11) - .5f, kind = Hash(id, 29);
        Color c = new(.45f, .3f, .27f);
        if (kind < .18f) c = new Color(.37f, .25f, .23f);        // dark
        else if (kind < .32f) c = new Color(.43f, .29f, .3f);    // purplish
        else if (kind < .44f) c = new Color(.5f, .35f, .3f);     // lighter
        float edge = Mathf.Min(Mathf.Min(fx - joint, len - fx), Mathf.Min(fy - joint, course - fy));
        float shade = edge < 1.5f ? .93f : 1f;                    // a slightly darker rim at the joint
        return new Color((c.r + .05f * v + .025f * n) * shade, (c.g + .035f * v + .02f * n) * shade, (c.b + .03f * v + .02f * n) * shade);
    }

    // an air conditioner's front: off-white casing, a round fan grille on the left, louvres on the right
    static Color DrawAcFront(int x, int y, int size)
    {
        float u = (x + .5f) / size, v = (y + .5f) / size;
        var casing = new Color(.9f, .9f, .87f);
        if (u < .025f || u > .975f || v < .03f || v > .97f) return casing * .82f;
        var c = new Vector2(.3f, .5f);
        float r = Vector2.Distance(new Vector2(u, v * .72f + .14f), new Vector2(c.x, c.y * .72f + .14f));
        float R = .23f;
        if (r < R)
        {
            if (r < .05f) return new Color(.55f, .55f, .53f);                   // hub
            float ring = Mathf.Repeat(r * 70f, 1f);
            var dir = new Vector2(u - c.x, (v - c.y) * .72f);
            float ang = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
            bool spoke = Mathf.Abs(Mathf.DeltaAngle(ang, 45f)) < 3f || Mathf.Abs(Mathf.DeltaAngle(ang, 135f)) < 3f
                      || Mathf.Abs(Mathf.DeltaAngle(ang, 225f)) < 3f || Mathf.Abs(Mathf.DeltaAngle(ang, 315f)) < 3f;
            if (spoke || ring < .35f) return new Color(.72f, .72f, .7f);
            return new Color(.18f, .18f, .19f);
        }
        if (r < R + .02f) return casing * .78f;
        if (u > .6f && u < .94f && v > .14f && v < .86f)
            return Mathf.Repeat(v * 22f, 1f) < .45f ? casing * .7f : casing * .93f;     // louvres
        return casing;
    }

    // ───────────────────────── mesh building ─────────────────────────

    sealed class MeshBuilder
    {
        readonly List<Vector3> v = new(), n = new();
        readonly List<Vector2> uv = new();
        readonly List<int>[] t;
        public MeshBuilder(int subs) { t = new List<int>[subs]; for (int i = 0; i < subs; i++) t[i] = new List<int>(); }

        public Mesh ToMesh(string name)
        {
            var m = new Mesh { name = name, indexFormat = v.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
            m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv);
            m.subMeshCount = t.Length;
            for (int i = 0; i < t.Length; i++) m.SetTriangles(t[i], i);
            m.RecalculateBounds();
            m.RecalculateTangents();
            return m;
        }

        public void TileFace(Vector3 a, Vector3 b, Vector3 c)
        {
            foreach (var p in new[] { a, b, c })
            {
                t[SubRose].Add(v.Count);
                v.Add(p + Vector3.right * .014f);
                n.Add(Vector3.right);
                uv.Add(new Vector2(p.z, p.y) * brickUv);
            }
        }

        // a quad a b c d (in order round it) facing `normal`
        public void Quad(int sub, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal, Vector2 ua = default, Vector2 ub = default, Vector2 uc = default, Vector2 ud = default)
        {
            int k = v.Count;
            v.Add(a); v.Add(b); v.Add(c); v.Add(d);
            for (int i = 0; i < 4; i++) n.Add(normal);
            if (sub == SubBrick || sub == SubRose)
            {
                Vector2 Map(Vector3 p) => new Vector2(normal.x != 0 ? p.z : p.x, normal.y != 0 ? p.z : p.y) * brickUv;
                ua = Map(a); ub = Map(b); uc = Map(c); ud = Map(d);
            }
            uv.Add(ua); uv.Add(ub); uv.Add(uc); uv.Add(ud);
            var tt = t[sub];
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), normal) >= 0f) { tt.Add(k); tt.Add(k + 1); tt.Add(k + 2); tt.Add(k); tt.Add(k + 2); tt.Add(k + 3); }
            else { tt.Add(k); tt.Add(k + 2); tt.Add(k + 1); tt.Add(k); tt.Add(k + 3); tt.Add(k + 2); }
        }

        // an axis-aligned box; `skip` leaves out the face facing that way, `only` keeps just the faces listed
        public void Box(int sub, Vector3 lo, Vector3 hi, Vector3? skip = null, Vector3[] only = null)
        {
            bool Want(Vector3 dir) => (skip == null || Vector3.Dot(dir, skip.Value) < .5f) && (only == null || only.Any(o => Vector3.Dot(o, dir) > .5f));
            if (Want(Vector3.right)) Quad(sub, new(hi.x, lo.y, lo.z), new(hi.x, hi.y, lo.z), new(hi.x, hi.y, hi.z), new(hi.x, lo.y, hi.z), Vector3.right);
            if (Want(Vector3.left)) Quad(sub, new(lo.x, lo.y, lo.z), new(lo.x, lo.y, hi.z), new(lo.x, hi.y, hi.z), new(lo.x, hi.y, lo.z), Vector3.left);
            if (Want(Vector3.up)) Quad(sub, new(lo.x, hi.y, lo.z), new(lo.x, hi.y, hi.z), new(hi.x, hi.y, hi.z), new(hi.x, hi.y, lo.z), Vector3.up);
            if (Want(Vector3.down)) Quad(sub, new(lo.x, lo.y, lo.z), new(hi.x, lo.y, lo.z), new(hi.x, lo.y, hi.z), new(lo.x, lo.y, hi.z), Vector3.down);
            if (Want(Vector3.forward)) Quad(sub, new(lo.x, lo.y, hi.z), new(hi.x, lo.y, hi.z), new(hi.x, hi.y, hi.z), new(lo.x, hi.y, hi.z), Vector3.forward);
            if (Want(Vector3.back)) Quad(sub, new(lo.x, lo.y, lo.z), new(lo.x, hi.y, lo.z), new(hi.x, hi.y, lo.z), new(hi.x, lo.y, lo.z), Vector3.back);
        }
    }
}
