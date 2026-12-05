using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TextCore.LowLevel;
using Object = UnityEngine.Object;

/// <summary>
/// 神農路兩側的店家與建築，依 Reference/ 資料夾的街景照片製作。
/// 選單：Tools → 神農路 → 建立路邊店家
///
/// 全部用模型做出來，不用照片貼圖：鐵皮屋頂的波浪、鐵捲門的橫紋、拱廊的拱門、窗框、欄杆都是網格；
/// 材質只有純色（Assets/Materials/Shops）。招牌的字用 TextMeshPro，字型是開源的 Noto Sans TC
/// （只留招牌用到的字，Assets/Fonts）。店名都是虛構的。
///
/// 位置（照片小地圖上的定位點換算成 z；|x| 從神農路中線算，人行道外緣 16.5）：
///   西側 B（公園路北）→ 原點：轉角 7 樓 7-ELEVEN 大樓＋一層樓店面（照片寬度縮成 0.85 倍） z -60 ~ -8
///   西側 原點（神農一街/二街）→ 校門十字路口：一長排一層樓小吃街（鐵皮屋頂），北端小公園  z 8 ~ 69
///   西側 校門十字路口 → 大學路：廣場公園＋停車場（依空拍圖；只重建這區：Tools → 神農路 → 重建大學路口西南角廣場與停車場） z 93 ~ 大學路
///   東側 B → 原點：轉角 5 樓全家便利商店大樓＋一層樓店面（照片寬度縮成 0.85 倍）          z -60 ~ -8
///   東側 原點 → 校門十字路口：果汁店、滷味、帳棚、雞排、鹽水雞、素食、條紋小亭        z 8 ~ 51
///   東側 校門十字路口 → 大學路：空地（還沒有照片）
///   西側 公園路南（C）往北：4 層紅磚拱廊大樓                                       z -179 ~ -113
///   東側 公園旁：兩層樓小吃店＋後面的 6 樓大樓、鳳梨田                              z -123 ~ -176
///   C–S 之間：西側 6 樓公寓＋空地；東側轉角塔樓、食凡捲餅、空地
///   三興路（S）東北角：萊爾富（轉角一層店面，6 層斜屋頂大樓退在空地後方）；東南角：草地
///
/// 產生的東西放在 Assets/Prefabs/ShennongShops.prefab（網格在 Assets/Road/Meshes/ShennongShops_Meshes.asset），
/// 場景裡只放一個實例。重新執行會重建這個 Prefab，Prefab 裡的手動修改會被蓋掉；
/// 想微調位置的話，調整場景裡實例底下的物件（會變成 Prefab 覆寫），或改這支腳本再重新執行。
/// </summary>
public static class ShennongShopsBuilder
{
    const string ScenePath = "Assets/Scenes/FirstPerson_CCU_Gate.unity";
    const string PrefabPath = "Assets/Prefabs/ShennongShops.prefab";
    const string MeshPath = "Assets/Road/Meshes/ShennongShops_Meshes.asset";
    const string MatDir = "Assets/Materials/Shops";
    const string FontFile = "Assets/Fonts/NotoSansTC-Bold-Shops.otf";
    const string FontAssetPath = "Assets/Fonts/NotoSansTC-Bold-Shops SDF.asset";
    const string InstanceName = "ShennongShops";
    const float Walk = .15f;        // sidewalk / forecourt height
    const float WalkEdge = 16.5f;   // outer edge of the sidewalk (|x|)

    static readonly List<Mesh> meshes = new();
    static TMP_FontAsset font;
    static GameObject treePf, benchPf;
    static System.Random rng;

    // ───────────────────────── materials (plain colours, no textures) ─────────────────────────

    static Material wallWhite, wallCream, beigeTile, greyTile, darkTile, brick, trim, concrete, stone,
        roofGrey, roofGreen, roofBlue, roofRust, roofTile, glass, interior, shutter, steel, counter, railing,
        awnGreen, awnRed, awnYellow, awnWhite, awnBlack, awnBlue, awnGrey,
        signRed, signGreen, signWhite, signBlue, signYellow, signNavy, signOrange, signTeal, signPurple, signLime,
        taupeTile, mauveTile, navyTile, granite,
        lightGranite, stoneVeneer, frosted, panelPink, panelMint, panelSky, panelGreen,
        famGreen, famBlue, famAwning, paleTaupe, s711Orange, s711Green, s711Red, slateGrey, winTeal, storeGlass,
        hlRed, hlPink, quoin, billBeige, brownTrim,
        tarpGreen, curtainPink, leaf, soilBrown, wood, blueWall, teal, grassLot;

    static Material Mat(string name, Color c, float smooth = .12f, float metal = 0f)
    {
        string path = $"{MatDir}/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m)
        {
            m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(m, path);
        }
        m.SetColor("_BaseColor", c);
        m.SetFloat("_Smoothness", smooth);
        m.SetFloat("_Metallic", metal);
        EditorUtility.SetDirty(m);
        return m;
    }

    static Color C(int hex) => new Color(((hex >> 16) & 255) / 255f, ((hex >> 8) & 255) / 255f, (hex & 255) / 255f);

    static void LoadAssets()
    {
        if (!AssetDatabase.IsValidFolder(MatDir)) AssetDatabase.CreateFolder("Assets/Materials", "Shops");
        wallWhite = Mat("Shop_WallWhite", C(0xE9E8E2));
        wallCream = Mat("Shop_WallCream", C(0xE2D7BD));
        beigeTile = Mat("Shop_BeigeTile", C(0xD3C2A3), .2f);
        greyTile = Mat("Shop_GreyTile", C(0xA9AAA8), .2f);
        darkTile = Mat("Shop_DarkTile", C(0x4B4D50), .2f);
        brick = Mat("Shop_Brick", C(0xA9573D));
        trim = Mat("Shop_Trim", C(0xE6E0D0));
        concrete = Mat("Shop_Concrete", C(0x9C9C97));
        stone = Mat("Shop_Stone", C(0x8E8B84));
        roofGrey = Mat("Shop_RoofGrey", C(0x7D8A92), .35f, .3f);
        roofGreen = Mat("Shop_RoofGreen", C(0x6F9283), .35f, .3f);
        roofBlue = Mat("Shop_RoofBlue", C(0x2F78B5), .35f, .3f);
        roofRust = Mat("Shop_RoofRust", C(0x8C6A55), .2f, .2f);
        roofTile = Mat("Shop_RoofTile", C(0x2E3640), .25f);
        glass = Mat("Shop_Glass", C(0x2F4149), .9f);
        interior = Mat("Shop_Interior", C(0x2A2826));
        shutter = Mat("Shop_Shutter", C(0xB9BCBC), .45f, .4f);
        steel = Mat("Shop_Steel", C(0x3B3E42), .4f, .5f);
        counter = Mat("Shop_Counter", C(0xD9DADB), .6f, .6f);
        railing = Mat("Shop_Railing", C(0xE4E4E0), .3f);
        awnGreen = Mat("Shop_AwningGreen", C(0x2A8A5E));
        awnRed = Mat("Shop_AwningRed", C(0xC23A2E));
        awnYellow = Mat("Shop_AwningYellow", C(0xF0C93A));
        awnWhite = Mat("Shop_AwningWhite", C(0xF1F0EA));
        awnBlack = Mat("Shop_AwningBlack", C(0x1E1E1E));
        awnBlue = Mat("Shop_AwningBlue", C(0x2E6FB7));
        awnGrey = Mat("Shop_AwningGrey", C(0x8E9496));
        signRed = Mat("Shop_SignRed", C(0xC8201B));
        signGreen = Mat("Shop_SignGreen", C(0x1F7A55));
        signWhite = Mat("Shop_SignWhite", C(0xF7F6F0));
        signBlue = Mat("Shop_SignBlue", C(0x1D4FA0));
        signYellow = Mat("Shop_SignYellow", C(0xF5D33F));
        signNavy = Mat("Shop_SignNavy", C(0x1B2A55));
        signOrange = Mat("Shop_SignOrange", C(0xE9822B));
        signTeal = Mat("Shop_SignTeal", C(0x1E9A9A));
        signPurple = Mat("Shop_SignPurple", C(0x6B3FA0));
        signLime = Mat("Shop_SignLime", C(0xB9D45A));
        tarpGreen = Mat("Shop_TarpGreen", C(0x3E9A5A), .25f);
        curtainPink = Mat("Shop_CurtainPink", C(0xD39A8C));
        leaf = Mat("Shop_Leaf", C(0x3F6B2C));
        soilBrown = Mat("Shop_Soil", C(0x8A6A4A));
        wood = Mat("Shop_Wood", C(0x7A5536));
        blueWall = Mat("Shop_BlueWall", C(0x2457A6));
        teal = Mat("Shop_BalconyGlass", C(0x6FB8B0), .8f);
        grassLot = Mat("Shop_WeedLot", C(0x7E8F4E));
        taupeTile = Mat("Shop_TaupeTile", C(0xCDB9AC), .2f);    // 全家便利商店大樓: pinkish beige tiles
        mauveTile = Mat("Shop_MauveTile", C(0x8C716D), .2f);    //   its greyish mauve pilasters
        navyTile = Mat("Shop_NavyTile", C(0x2C3240), .3f);      //   dark tiles round the store
        granite = Mat("Shop_Granite", C(0xB4B1AA), .25f);       //   steps and a pier
        lightGranite = Mat("Shop_LightGranite", C(0xC9C8C3), .25f); // 7-ELEVEN大樓: light grey stone cladding
        stoneVeneer = Mat("Shop_StoneVeneer", C(0xA8A296), .1f);    //   stacked-stone panels between the windows
        frosted = Mat("Shop_FrostedGlass", C(0xD3E5E1), .55f);      //   frosted shop windows
        panelPink = Mat("Shop_PanelPink", C(0xE7BCC4), .6f);        //   coloured glass balcony panels
        panelMint = Mat("Shop_PanelMint", C(0xB5E0CF), .6f);
        panelSky = Mat("Shop_PanelSky", C(0x9FCDE8), .6f);
        panelGreen = Mat("Shop_PanelGreen", C(0x9FD08A), .6f);
        slateGrey = Mat("Shop_SlateGrey", C(0x62676B), .2f);        //   dark pilasters and fins
        winTeal = Mat("Shop_WindowTeal", C(0x9CCFD3), .85f);        //   pale blue-green window glass
        storeGlass = Mat("Shop_StoreGlass", C(0x9DAEB3), .85f);     // convenience stores: glass with the lit shop behind
        hlRed = Mat("Shop_HiLifeRed", C(0xE60023));                 // 萊爾富: the heart, step edges
        hlPink = Mat("Shop_HiLifePink", C(0xE8799A));               //   fascia stripe
        quoin = Mat("Shop_QuoinBrown", C(0x5B4A40), .2f);           //   dark corner stones on the tower
        billBeige = Mat("Shop_BillboardBeige", C(0xE6DCC3));        // 食凡捲餅: billboard
        brownTrim = Mat("Shop_BrownTrim", C(0x6B4E36));             //   its line drawings and frame
        s711Orange = Mat("Shop_711Orange", C(0xF0782A));            //   7-ELEVEN fascia stripes and mark
        s711Green = Mat("Shop_711Green", C(0x00805E));
        s711Red = Mat("Shop_711Red", C(0xE0262B));
        famGreen = Mat("Shop_FamilyGreen", C(0x1E9B5A));            // 全家: fascia stripe, sign
        famBlue = Mat("Shop_FamilyBlue", C(0x1F67B1));
        famAwning = Mat("Shop_FamilyAwning", C(0x3FA9A3));
        paleTaupe = Mat("Shop_PaleTaupe", C(0xD8D0C6), .2f);        //   the paler side street face

        LoadW4Materials();
        treePf = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Tree.prefab");
        benchPf = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/StoneBench.prefab");
    }

    // ───────────────────────── font ─────────────────────────

    // The font asset stays dynamic while the shops are built (TMP adds every glyph the signs use),
    // then it is switched to static so the build only carries those glyphs.
    static void LoadFont()
    {
        var src = AssetDatabase.LoadAssetAtPath<Font>(FontFile) ?? throw new Exception("找不到字型 " + FontFile);
        font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontAssetPath);
        if (!font)
        {
            font = TMP_FontAsset.CreateFontAsset(src, 56, 6, GlyphRenderMode.SDFAA, 1024, 1024, AtlasPopulationMode.Dynamic, false);
            font.name = "NotoSansTC-Bold-Shops SDF";
            AssetDatabase.CreateAsset(font, FontAssetPath);
            font.atlasTextures[0].name = font.name + " Atlas";
            AssetDatabase.AddObjectToAsset(font.atlasTextures[0], font);
            font.material.name = font.name + " Material";
            AssetDatabase.AddObjectToAsset(font.material, font);
        }
        font.atlasPopulationMode = AtlasPopulationMode.Dynamic;
        font.ClearFontAssetData(false);
    }

    static void FreezeFont()
    {
        font.atlasPopulationMode = AtlasPopulationMode.Static;
        EditorUtility.SetDirty(font);
        if (font.atlasTextures.Length > 0) EditorUtility.SetDirty(font.atlasTextures[0]);
    }

    // ───────────────────────── entry ─────────────────────────

    [MenuItem("Tools/神農路/建立路邊店家")]
    static void Menu()
    {
        try { Debug.Log(Build()); }
        catch (Exception e) { EditorUtility.DisplayDialog("神農路店家", e.Message, "OK"); throw; }
    }

    // Rebuilds only the W4 group (park, plaza, grove, car park) inside the existing prefab; nothing else in it changes.
    [MenuItem("Tools/神農路/重建大學路口西南角廣場與停車場")]
    static void W4Menu()
    {
        try
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new Exception("請先離開 Play 模式再執行。");
            LoadAssets();
            rng = new System.Random(20261130);
            meshes.Clear();
            const string name = "W4_校門路口到大學路_西側廣場";
            var root = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                var old = root.transform.Find(name) ?? throw new Exception(PrefabPath + " 裡找不到 " + name + "，請先執行「建立路邊店家」。");
                int index = old.GetSiblingIndex();
                var oldMeshes = old.GetComponentsInChildren<MeshFilter>(true).Select(f => f.sharedMesh)
                    .Where(m => m && AssetDatabase.GetAssetPath(m) == MeshPath).Distinct().ToList();
                Object.DestroyImmediate(old.gameObject);
                var g = Group(name, root.transform);
                g.SetSiblingIndex(index);
                BuildWestGatePlaza(g);
                var container = AssetDatabase.LoadMainAssetAtPath(MeshPath);
                foreach (var m in oldMeshes) if (m != container) Object.DestroyImmediate(m, true);
                foreach (var m in meshes) AssetDatabase.AddObjectToAsset(m, container);
                AssetDatabase.SaveAssets();
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath, out bool ok);
                if (!ok) throw new Exception("Prefab 存檔失敗：" + PrefabPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
            Debug.Log($"大學路口西南角廣場與停車場完成：{meshes.Count} 個網格（{PrefabPath} → {name}）");
            meshes.Clear();
        }
        catch (Exception e) { EditorUtility.DisplayDialog("西南角廣場與停車場", e.Message, "OK"); throw; }
    }

    [MenuItem("Tools/神農路/重建全家便利商店大樓")]
    static void FamilyMartMenu() => RebuildOneBuilding("E1_B到原點_東側", FamilyMartName, BuildFamilyMart);

    [MenuItem("Tools/神農路/重建7-ELEVEN大樓")]
    static void SevenElevenMenu() => RebuildOneBuilding("W1_B到原點_西側", SevenElevenName, BuildSevenEleven);

    [MenuItem("Tools/神農路/重建萊爾富大樓")]
    static void HiLifeMenu() => RebuildOneBuilding("S_三興路路口", HiLifeName, BuildHiLife);

    // Rebuilds one building in place (same parent, same sibling index) and swaps its mesh in the mesh asset;
    // the rest of the prefab is untouched. The builder must not draw random numbers.
    static void RebuildOneBuilding(string group, string name, Func<Transform, Bld> build)
    {
        try
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new Exception("請先離開 Play 模式再執行。");
            LoadAssets();
            // use the shop font as it is: LoadFont() would clear its atlas down to this building's glyphs
            // (only the full rebuild fills it with every sign's characters and freezes it)
            font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontAssetPath) ?? throw new Exception("找不到 " + FontAssetPath + "，請先執行「建立路邊店家」。");
            meshes.Clear();
            var root = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                var g = root.transform.Find(group) ?? throw new Exception(PrefabPath + " 裡找不到 " + group + "，請先執行「建立路邊店家」。");
                var old = g.Find(name) ?? throw new Exception(group + " 裡找不到 " + name);
                int index = old.GetSiblingIndex();
                var oldMeshes = old.GetComponentsInChildren<MeshFilter>(true).Select(f => f.sharedMesh)
                    .Where(m => m && AssetDatabase.GetAssetPath(m) == MeshPath).Distinct().ToList();
                Object.DestroyImmediate(old.gameObject);
                build(g).T.SetSiblingIndex(index);
                var container = AssetDatabase.LoadMainAssetAtPath(MeshPath);
                foreach (var m in oldMeshes) if (m != container) Object.DestroyImmediate(m, true);
                foreach (var m in meshes) AssetDatabase.AddObjectToAsset(m, container);
                AssetDatabase.SaveAssets();
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath, out bool ok);
                if (!ok) throw new Exception("Prefab 存檔失敗：" + PrefabPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
            Debug.Log($"{name} 重建完成（{PrefabPath} → {group}）");
            meshes.Clear();
        }
        catch (Exception e) { EditorUtility.DisplayDialog(name, e.Message, "OK"); throw; }
    }

    public static string Build()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new Exception("請先離開 Play 模式再執行。");
        var scene = EditorSceneManager.GetActiveScene();
        if (scene.path != ScenePath) throw new Exception("請先打開 " + ScenePath + " 再執行。");
        LoadAssets();
        LoadFont();
        rng = new System.Random(20261130);
        meshes.Clear();

        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("建立神農路店家");
        int group = Undo.GetCurrentGroup();
        var old = scene.GetRootGameObjects().FirstOrDefault(g => g.name == InstanceName);
        if (old) Undo.DestroyObjectImmediate(old);

        var root = new GameObject(InstanceName);
        try
        {
            BuildWestBToOrigin(Group("W1_B到原點_西側", root.transform));
            BuildWestOriginToGate(Group("W2_原點到校門路口_西側", root.transform));
            BuildWestGatePlaza(Group("W4_校門路口到大學路_西側廣場", root.transform));
            BuildEastBToOrigin(Group("E1_B到原點_東側", root.transform));
            BuildEastOriginToGate(Group("E2_原點到校門路口_東側", root.transform));
            BuildArcade(Group("W3_拱廊大樓_公園路南以北_西側", root.transform));
            BuildParkEast(Group("E5_公園旁小吃與鳳梨田_東側", root.transform));
            BuildCToS(Group("CS_公園路南到三興路", root.transform));
            BuildSanxingCorner(Group("S_三興路路口", root.transform));
            FreezeFont();
            SavePrefab(root);
        }
        finally { Object.DestroyImmediate(root); }

        var inst = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath), scene);
        Undo.RegisterCreatedObjectUndo(inst, "建立神農路店家");
        Undo.CollapseUndoOperations(group);
        EditorSceneManager.MarkSceneDirty(scene);
        AssetDatabase.SaveAssets();
        return $"神農路店家完成：{meshes.Count} 個網格，Prefab {PrefabPath}";
    }

    static Transform Group(string name, Transform parent)
    {
        var g = new GameObject(name);
        g.transform.SetParent(parent, false);
        return g.transform;
    }

    static void SavePrefab(GameObject root)
    {
        var existing = AssetDatabase.LoadAllAssetsAtPath(MeshPath).OfType<Mesh>().ToList();
        Object container = AssetDatabase.LoadMainAssetAtPath(MeshPath);
        if (container == null)
        {
            var holder = new Mesh { name = "ShennongShops_Meshes" };
            AssetDatabase.CreateAsset(holder, MeshPath);
            container = holder;
        }
        foreach (var m in existing) if (m != container) Object.DestroyImmediate(m, true);
        foreach (var m in meshes) AssetDatabase.AddObjectToAsset(m, container);
        AssetDatabase.SaveAssets();
        PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
    }

    // ───────────────────────── mesh builder ─────────────────────────

    sealed class MB
    {
        readonly List<Vector3> v = new();
        readonly List<Vector3> n = new();
        readonly List<(Material m, List<int> t)> subs = new();
        Matrix4x4 M = Matrix4x4.identity;
        readonly Stack<Matrix4x4> stack = new();

        public Matrix4x4 Current => M;
        public void Push(Matrix4x4 m) { stack.Push(M); M = M * m; }
        public void Pop() => M = stack.Pop();

        List<int> T(Material m)
        {
            foreach (var s in subs) if (s.m == m) return s.t;
            var l = new List<int>();
            subs.Add((m, l));
            return l;
        }

        // a quad seen from its front has its corners clockwise: a bottom-left, b top-left, c top-right, d bottom-right
        public void Quad(Material m, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            a = M.MultiplyPoint3x4(a); b = M.MultiplyPoint3x4(b); c = M.MultiplyPoint3x4(c); d = M.MultiplyPoint3x4(d);
            var nn = Vector3.Cross(b - a, c - a);
            if (nn.sqrMagnitude < 1e-12f) nn = Vector3.Cross(c - a, d - a);
            nn.Normalize();
            int i = v.Count;
            v.Add(a); v.Add(b); v.Add(c); v.Add(d);
            n.Add(nn); n.Add(nn); n.Add(nn); n.Add(nn);
            var t = T(m);
            t.Add(i); t.Add(i + 1); t.Add(i + 2); t.Add(i); t.Add(i + 2); t.Add(i + 3);
        }

        public void Tri(Material m, Vector3 a, Vector3 b, Vector3 c)
        {
            a = M.MultiplyPoint3x4(a); b = M.MultiplyPoint3x4(b); c = M.MultiplyPoint3x4(c);
            var nn = Vector3.Cross(b - a, c - a).normalized;
            int i = v.Count;
            v.Add(a); v.Add(b); v.Add(c);
            n.Add(nn); n.Add(nn); n.Add(nn);
            var t = T(m);
            t.Add(i); t.Add(i + 1); t.Add(i + 2);
        }

        public void TriFacing(Material m, Vector3 a, Vector3 b, Vector3 c, Vector3 dir)
        {
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), dir) >= 0f) Tri(m, a, b, c); else Tri(m, a, c, b);
        }

        public void QuadFacing(Material m, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 dir)
        {
            var nn = Vector3.Cross(b - a, c - a);
            if (nn.sqrMagnitude < 1e-12f) nn = Vector3.Cross(c - a, d - a);
            if (Vector3.Dot(nn, dir) >= 0f) Quad(m, a, b, c, d); else Quad(m, d, c, b, a);
        }

        public void Quad2(Material m, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            Quad(m, a, b, c, d);
            Quad(m, d, c, b, a);
        }

        public void Box(Material m, float x0, float y0, float z0, float x1, float y1, float z1, bool bottom = true)
        {
            if (x1 < x0) (x0, x1) = (x1, x0);
            if (y1 < y0) (y0, y1) = (y1, y0);
            if (z1 < z0) (z0, z1) = (z1, z0);
            Quad(m, new(x0, y0, z0), new(x0, y1, z0), new(x1, y1, z0), new(x1, y0, z0));
            Quad(m, new(x1, y0, z1), new(x1, y1, z1), new(x0, y1, z1), new(x0, y0, z1));
            Quad(m, new(x0, y0, z1), new(x0, y1, z1), new(x0, y1, z0), new(x0, y0, z0));
            Quad(m, new(x1, y0, z0), new(x1, y1, z0), new(x1, y1, z1), new(x1, y0, z1));
            Quad(m, new(x0, y1, z0), new(x0, y1, z1), new(x1, y1, z1), new(x1, y1, z0));
            if (bottom) Quad(m, new(x0, y0, z1), new(x0, y0, z0), new(x1, y0, z0), new(x1, y0, z1));
        }

        // A corrugated sheet: the profile (a triangle wave) runs along u, the ridges along w; it faces 'up'.
        public void Corrugated(Material m, Vector3 o, Vector3 u, float uLen, Vector3 w, float wLen, Vector3 up,
                               float pitch = .2f, float depth = .035f, bool underside = false)
        {
            u.Normalize(); w.Normalize(); up.Normalize();
            int cnt = Mathf.Max(2, Mathf.RoundToInt(uLen / (pitch * .5f)));
            float step = uLen / cnt;
            for (int i = 0; i < cnt; i++)
            {
                var p0 = o + u * (i * step) + up * ((i % 2) * depth);
                var p1 = o + u * ((i + 1) * step) + up * (((i + 1) % 2) * depth);
                QuadFacing(m, p0, p0 + w * wLen, p1 + w * wLen, p1, up);
            }
            if (underside)
                QuadFacing(m, o, o + w * wLen, o + w * wLen + u * uLen, o + u * uLen, -up);
        }

        // Wall face in the plane z = zf facing -z: the rectangle [x0,x1]×[ys,yt] minus the upper half disc (cx, ys, r).
        public void ArchSpandrel(Material m, float x0, float x1, float ys, float yt, float cx, float r, float zf, int seg = 14)
        {
            if (cx - r > x0) Quad(m, new(x0, ys, zf), new(x0, yt, zf), new(cx - r, yt, zf), new(cx - r, ys, zf));
            if (x1 > cx + r) Quad(m, new(cx + r, ys, zf), new(cx + r, yt, zf), new(x1, yt, zf), new(x1, ys, zf));
            for (int i = 0; i < seg; i++)
            {
                float a0 = Mathf.PI * (1f - (float)i / seg), a1 = Mathf.PI * (1f - (float)(i + 1) / seg);
                var A0 = new Vector3(cx + r * Mathf.Cos(a0), ys + r * Mathf.Sin(a0), zf);
                var A1 = new Vector3(cx + r * Mathf.Cos(a1), ys + r * Mathf.Sin(a1), zf);
                Quad(m, A0, new(A0.x, yt, zf), new(A1.x, yt, zf), A1);
            }
        }

        // The arch's underside through the wall (z0..z1), facing the arch centre.
        public void Intrados(Material m, float cx, float ys, float r, float z0, float z1, int seg = 14)
        {
            for (int i = 0; i < seg; i++)
            {
                float a0 = Mathf.PI * (1f - (float)i / seg), a1 = Mathf.PI * (1f - (float)(i + 1) / seg);
                var A0 = new Vector3(cx + r * Mathf.Cos(a0), ys + r * Mathf.Sin(a0), 0f);
                var A1 = new Vector3(cx + r * Mathf.Cos(a1), ys + r * Mathf.Sin(a1), 0f);
                var mid = (A0 + A1) * .5f;
                QuadFacing(m, A0 + Vector3.forward * z0, A0 + Vector3.forward * z1, A1 + Vector3.forward * z1, A1 + Vector3.forward * z0,
                    new Vector3(cx, ys, 0f) - mid);
            }
        }

        // A moulding round an arch: the band between r and r + t, standing p proud of the wall plane zf.
        public void ArchRing(Material m, float cx, float ys, float r, float t, float zf, float p, int seg = 14)
        {
            float zp = zf - p;
            for (int i = 0; i < seg; i++)
            {
                float a0 = Mathf.PI * (1f - (float)i / seg), a1 = Mathf.PI * (1f - (float)(i + 1) / seg);
                Vector3 P(float a, float rad, float z) => new(cx + rad * Mathf.Cos(a), ys + rad * Mathf.Sin(a), z);
                QuadFacing(m, P(a0, r, zp), P(a0, r + t, zp), P(a1, r + t, zp), P(a1, r, zp), Vector3.back);
                var outward = P((a0 + a1) * .5f, 1f, 0f) - new Vector3(cx, ys, 0f);
                QuadFacing(m, P(a0, r + t, zp), P(a0, r + t, zf), P(a1, r + t, zf), P(a1, r + t, zp), outward);
                QuadFacing(m, P(a0, r, zp), P(a0, r, zf), P(a1, r, zf), P(a1, r, zp), -outward);
            }
        }

        // Half disc (cx, ys, r) in the plane z = zf, facing -z (an arched window's glass).
        public void HalfDisc(Material m, float cx, float ys, float r, float zf, int seg = 14)
        {
            var c = new Vector3(cx, ys, zf);
            for (int i = 0; i < seg; i++)
            {
                float a0 = Mathf.PI * (1f - (float)i / seg), a1 = Mathf.PI * (1f - (float)(i + 1) / seg);
                TriFacing(m, c, new(cx + r * Mathf.Cos(a0), ys + r * Mathf.Sin(a0), zf), new(cx + r * Mathf.Cos(a1), ys + r * Mathf.Sin(a1), zf), Vector3.back);
            }
        }

        public int VertexCount => v.Count;

        // When set, ToMesh adds UVs in world metres (+ offset), planar per face: tops (x, z), faces along x (x, y),
        // faces along z (z, y) — the way CCU_Gate_Additions maps its textured paving, so the same material tiles alike.
        public bool WorldUV;
        public Vector2 UVOffset;

        public Mesh ToMesh(string name, out Material[] materials)
        {
            var mesh = new Mesh { name = name };
            if (v.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(v);
            mesh.SetNormals(n);
            if (WorldUV)
            {
                var uv = new List<Vector2>(v.Count);
                for (int i = 0; i < v.Count; i++)
                {
                    Vector3 p = v[i], a = new(Mathf.Abs(n[i].x), Mathf.Abs(n[i].y), Mathf.Abs(n[i].z));
                    if (a.y >= a.x && a.y >= a.z) uv.Add(new Vector2(p.x, p.z) + UVOffset);
                    else if (a.x > a.z) uv.Add(new Vector2(p.z + UVOffset.y, p.y));
                    else uv.Add(new Vector2(p.x + UVOffset.x, p.y));
                }
                mesh.SetUVs(0, uv);
            }
            mesh.subMeshCount = subs.Count;
            for (int i = 0; i < subs.Count; i++) mesh.SetTriangles(subs[i].t, i);
            mesh.RecalculateBounds();
            materials = subs.Select(s => s.m).ToArray();
            return mesh;
        }
    }

    // ───────────────────────── buildings ─────────────────────────

    // A building in its own frame: local x runs along the street (0..L, left to right as seen from the road),
    // local z goes away from the street (front wall at z = 0, facing the road), y up.
    sealed class Bld
    {
        public GameObject Go;
        public readonly MB Mb = new();
        public float L, D;
        public Transform T => Go.transform;
    }

    // side -1: west of Shennong Rd (front faces +x), +1: east (front faces -x). The building covers zA..zB.
    static Bld NewBuilding(Transform parent, string name, int side, float xFront, float zA, float zB, float depth)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        if (side < 0)
        {
            go.transform.localPosition = new Vector3(-xFront, 0f, zA);
            go.transform.localRotation = Quaternion.Euler(0f, -90f, 0f);
        }
        else
        {
            go.transform.localPosition = new Vector3(xFront, 0f, zB);
            go.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
        }
        return new Bld { Go = go, L = zB - zA, D = depth };
    }

    static void Finish(Bld b, Vector3 colMin, Vector3 colMax)
    {
        var mesh = b.Mb.ToMesh(b.Go.name, out var mats);
        meshes.Add(mesh);
        b.Go.AddComponent<MeshFilter>().sharedMesh = mesh;
        b.Go.AddComponent<MeshRenderer>().sharedMaterials = mats;
        var col = b.Go.AddComponent<BoxCollider>();
        col.center = (colMin + colMax) * .5f;
        col.size = colMax - colMin;
    }

    static void Finish(Bld b, float height) => Finish(b, Vector3.zero, new Vector3(b.L, height, b.D));

    // Frames for the four outer faces of a building, so windows can be drawn the same way on each:
    // facade x runs left to right as seen from outside, facade -z points out of the building.
    static Matrix4x4 Face(int f, float L, float D) => f switch
    {
        0 => Matrix4x4.identity,                                                                     // front (street)
        1 => Matrix4x4.TRS(new Vector3(0f, 0f, D), Quaternion.Euler(0f, 90f, 0f), Vector3.one),      // left end (x = 0)
        2 => Matrix4x4.TRS(new Vector3(L, 0f, 0f), Quaternion.Euler(0f, -90f, 0f), Vector3.one),     // right end (x = L)
        _ => Matrix4x4.TRS(new Vector3(L, 0f, D), Quaternion.Euler(0f, 180f, 0f), Vector3.one),      // back
    };

    static float FaceWidth(int f, float L, float D) => f == 1 || f == 2 ? D : L;

    // ───────────────────────── text ─────────────────────────

    static TextMeshPro Text(Bld b, string s, Vector3 pos, Vector2 size, Color col, Matrix4x4? frame = null, bool vertical = false, float maxSize = 40f)
    {
        var f = frame ?? Matrix4x4.identity;
        var go = new GameObject("招牌_" + s.Replace("\n", " "));
        go.transform.SetParent(b.T, false);
        go.transform.localPosition = f.MultiplyPoint3x4(pos);
        go.transform.localRotation = Quaternion.LookRotation(f.MultiplyVector(Vector3.forward), f.MultiplyVector(Vector3.up));
        var t = go.AddComponent<TextMeshPro>();
        t.font = font;
        t.text = vertical ? string.Join("\n", s.ToCharArray()) : s;
        t.color = col;
        t.alignment = TextAlignmentOptions.Center;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.enableAutoSizing = true;
        t.fontSizeMin = .2f;
        t.fontSizeMax = maxSize;
        t.lineSpacing = vertical ? -28f : 0f;
        t.rectTransform.sizeDelta = size;
        t.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
        t.ForceMeshUpdate();
        return t;
    }

    // A sign board standing out of facade plane z = 0 (frame = which face), with its text.
    static void Board(Bld b, Material m, string s, Color col, float x0, float y0, float x1, float y1, float z0 = -.12f,
                      Matrix4x4? frame = null, bool vertical = false, float pad = .12f, float maxSize = 40f)
    {
        var f = frame ?? Matrix4x4.identity;
        b.Mb.Push(f);
        b.Mb.Box(m, x0, y0, z0, x1, y1, 0f);
        b.Mb.Pop();
        if (!string.IsNullOrEmpty(s))
            Text(b, s, new Vector3((x0 + x1) * .5f, (y0 + y1) * .5f, z0 - .012f), new Vector2(x1 - x0 - 2 * pad, y1 - y0 - 2 * pad), col, f, vertical, maxSize);
    }

    // ───────────────────────── facade parts ─────────────────────────

    static void Window(MB mb, float x, float y, float w, float h, int cols = 2, Material frame = null, bool sill = true, bool arched = false, Material pane = null)
    {
        frame ??= trim;
        pane ??= glass;
        const float ft = .07f, fz = -.06f;
        float top = arched ? y + h - w * .5f : y + h;     // arched: h is the total height including the half circle
        mb.Quad(pane, new(x, y, -.012f), new(x, top, -.012f), new(x + w, top, -.012f), new(x + w, y, -.012f));
        mb.Box(frame, x - ft, y - ft, fz, x + w + ft, y, 0f);
        mb.Box(frame, x - ft, y, fz, x, top, 0f);
        mb.Box(frame, x + w, y, fz, x + w + ft, top, 0f);
        if (arched)
        {
            mb.HalfDisc(pane, x + w * .5f, top, w * .5f, -.012f);
            mb.ArchRing(frame, x + w * .5f, top, w * .5f, ft + .05f, 0f, -fz);
            mb.Box(frame, x, top - .03f, fz * .7f, x + w, top + .03f, 0f);
        }
        else mb.Box(frame, x - ft, top, fz, x + w + ft, top + ft, 0f);
        for (int i = 1; i < cols; i++)
        {
            float mx = x + w * i / cols;
            mb.Box(frame, mx - .025f, y, fz * .6f, mx + .025f, top, 0f);
        }
        if (sill) mb.Box(frame, x - .12f, y - ft - .06f, -.14f, x + w + .12f, y - ft, 0f);
    }

    // Window bars (security grille) in front of a window, common on Taiwanese houses.
    static void Grille(MB mb, float x, float y, float w, float h)
    {
        for (float gx = x + .15f; gx < x + w - .05f; gx += .15f) mb.Box(railing, gx - .012f, y, -.14f, gx + .012f, y + h, -.11f);
        for (int i = 0; i <= 3; i++) { float gy = y + h * i / 3f; mb.Box(railing, x, gy - .015f, -.15f, x + w, gy + .015f, -.10f); }
    }

    static void Railing(MB mb, float x0, float x1, float y, float z, float h = 1.05f, float post = .12f, float gap = .14f, Material m = null)
    {
        m ??= railing;
        mb.Box(m, x0, y + h - .06f, z - .04f, x1, y + h, z + .04f);
        mb.Box(m, x0, y + .1f, z - .02f, x1, y + .14f, z + .02f);
        for (float px = x0; px <= x1 + .001f; px += gap) mb.Box(m, px - post * .15f, y, z - .015f, px + post * .15f, y + h - .06f, z + .015f);
    }

    static void ShutterDoor(MB mb, float x0, float x1, float y0, float y1, float z = .15f)
    {
        mb.Corrugated(shutter, new Vector3(x0, y0, z), Vector3.up, y1 - y0, Vector3.right, x1 - x0, Vector3.back, .1f, .02f);
        mb.Box(steel, x0 - .04f, y0, z - .05f, x0, y1, z + .05f);
        mb.Box(steel, x1, y0, z - .05f, x1 + .04f, y1, z + .05f);
        mb.Box(shutter, x0, y1 - .28f, z - .12f, x1, y1, z + .05f);    // roller housing
    }

    static void GlassFront(MB mb, float x0, float x1, float y0, float y1, float z = .2f, float mull = 1.3f, Material pane = null)
    {
        mb.Quad(pane ?? glass, new(x0, y0, z), new(x0, y1, z), new(x1, y1, z), new(x1, y0, z));
        int n = Mathf.Max(1, Mathf.RoundToInt((x1 - x0) / mull));
        for (int i = 0; i <= n; i++)
        {
            float mx = Mathf.Lerp(x0, x1, (float)i / n);
            mb.Box(steel, mx - .04f, y0, z - .06f, mx + .04f, y1, z);
        }
        mb.Box(steel, x0, y0, z - .06f, x1, y0 + .12f, z);
        mb.Box(steel, x0, y1 - .08f, z - .06f, x1, y1, z);
        mb.Box(steel, x0, y0 + 2.1f, z - .05f, x1, y0 + 2.16f, z);
    }

    // An open shop front: a dark recess with a stainless counter at the front.
    static void OpenFront(MB mb, float x0, float x1, float y0, float y1, float depth = 3.2f, bool counterTop = true)
    {
        mb.Quad(interior, new(x0, y0, depth), new(x0, y1, depth), new(x1, y1, depth), new(x1, y0, depth));
        mb.QuadFacing(interior, new(x0, y1, 0f), new(x0, y1, depth), new(x1, y1, depth), new(x1, y1, 0f), Vector3.down);
        mb.QuadFacing(interior, new(x0, y0, 0f), new(x0, y1, 0f), new(x0, y1, depth), new(x0, y0, depth), Vector3.right);
        mb.QuadFacing(interior, new(x1, y0, 0f), new(x1, y1, 0f), new(x1, y1, depth), new(x1, y0, depth), Vector3.left);
        if (counterTop)
        {
            float cw = Mathf.Min(x1 - x0 - .9f, 2.6f);
            mb.Box(counter, x0 + .25f, y0, .25f, x0 + .25f + cw, y0 + .9f, .85f);
            mb.Box(steel, x0 + .25f, y0 + .9f, .2f, x0 + .25f + cw, y0 + .95f, .9f);
            mb.Box(counter, x0 + .4f, y0 + .95f, .4f, x0 + .25f + cw - .2f, y0 + 1.45f, .7f);    // glass case / hot plate
        }
        // shelves at the back wall
        for (int i = 0; i < 3; i++) mb.Box(counter, x0 + .3f, y0 + .9f + i * .5f, depth - .45f, x1 - .3f, y0 + .94f + i * .5f, depth);
    }

    static void FlatAwning(MB mb, float x0, float x1, float yTop, float depth, float drop, Material a, Material b = null, float stripe = .45f, float valance = .22f)
    {
        b ??= a;
        int n = b == a ? 1 : Mathf.Max(1, Mathf.RoundToInt((x1 - x0) / stripe));
        float yBot = yTop - drop;
        for (int i = 0; i < n; i++)
        {
            float s0 = Mathf.Lerp(x0, x1, (float)i / n), s1 = Mathf.Lerp(x0, x1, (float)(i + 1) / n);
            var m = i % 2 == 0 ? a : b;
            mb.QuadFacing(m, new(s0, yTop, 0f), new(s0, yBot, -depth), new(s1, yBot, -depth), new(s1, yTop, 0f), Vector3.up);
            mb.QuadFacing(m, new(s0, yTop - .03f, 0f), new(s0, yBot - .03f, -depth), new(s1, yBot - .03f, -depth), new(s1, yTop - .03f, 0f), Vector3.down);
            mb.QuadFacing(m, new(s0, yBot, -depth), new(s0, yBot - valance, -depth), new(s1, yBot - valance, -depth), new(s1, yBot, -depth), Vector3.back);
            mb.QuadFacing(m, new(s0, yBot, -depth + .01f), new(s0, yBot - valance, -depth + .01f), new(s1, yBot - valance, -depth + .01f), new(s1, yBot, -depth + .01f), Vector3.forward);
        }
        // side cheeks
        foreach (float sx in new[] { x0, x1 })
            mb.TriFacing(a, new(sx, yTop, 0f), new(sx, yBot, -depth), new(sx, yBot - valance, -depth), sx == x0 ? Vector3.left : Vector3.right);
        // supports
        mb.Box(steel, x0 + .05f, yBot - .02f, -depth + .05f, x0 + .1f, yTop, -.02f);
        mb.Box(steel, x1 - .1f, yBot - .02f, -depth + .05f, x1 - .05f, yTop, -.02f);
    }

    // Scalloped edge (hanging half-rounds) along x at height y, plane z.
    static void Scallops(MB mb, Material m, float x0, float x1, float y, float z, float w = .45f, float h = .18f)
    {
        int n = Mathf.Max(1, Mathf.RoundToInt((x1 - x0) / w));
        float sw = (x1 - x0) / n;
        for (int i = 0; i < n; i++)
        {
            float a = x0 + i * sw;
            for (int k = 0; k < 4; k++)
            {
                float t0 = k / 4f, t1 = (k + 1) / 4f;
                float y0 = y - h * Mathf.Sin(Mathf.PI * t0), y1 = y - h * Mathf.Sin(Mathf.PI * t1);
                mb.Quad2(m, new(a + sw * t0, y0, z), new(a + sw * t0, y, z), new(a + sw * t1, y, z), new(a + sw * t1, y1, z));
            }
        }
    }

    static void Plant(MB mb, float x, float z, float s = 1f, Material pot = null)
    {
        pot ??= concrete;
        mb.Box(pot, x - .25f * s, Walk, z - .25f * s, x + .25f * s, Walk + .45f * s, z + .25f * s);
        float h = Walk + .45f * s;
        mb.Push(Matrix4x4.TRS(new Vector3(x, h + .35f * s, z), Quaternion.Euler(35f, 45f, 20f), Vector3.one * s));
        mb.Box(leaf, -.33f, -.33f, -.33f, .33f, .33f, .33f);
        mb.Pop();
        mb.Push(Matrix4x4.TRS(new Vector3(x + .1f * s, h + .7f * s, z - .05f), Quaternion.Euler(10f, 20f, 40f), Vector3.one * s));
        mb.Box(leaf, -.22f, -.22f, -.22f, .22f, .22f, .22f);
        mb.Pop();
    }

    static float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);

    // ───────────────────────── one-storey shop rows ─────────────────────────

    enum Front { Open, Shutter, Glass, HalfShutter }
    enum Roof { Gable, Flat, Lean }
    enum Awn { None, Flat, Striped }

    sealed class Seg
    {
        public float W;
        public Front Front = Front.Open;
        public Material Wall;
        public Awn Awning = Awn.None;
        public Material AwnA, AwnB;
        public float AwnDepth = 2f;
        public string Sign; public Material SignMat; public Color SignCol = Color.white;
        public bool RoofSign;          // billboard standing on the roof instead of a fascia board
        public float RoofSignH = 1.8f;
        public string Vertical; public Material VertMat; public Color VertCol = Color.white;
        public int Plants;
    }

    // One continuous one-storey building made of shop units side by side.
    static Bld Row(Transform parent, string name, int side, float xFront, float zA, float depth, float eave, Roof roof,
                   Material roofMat, Material shell, params Seg[] segs)
    {
        float L = segs.Sum(s => s.W);
        var b = NewBuilding(parent, name, side, xFront, zA, zA + L, depth);
        var mb = b.Mb;
        const float pil = .25f, head = 2.8f;

        // shell: back and end walls
        mb.Box(shell, 0f, 0f, depth - .25f, L, eave, depth);
        mb.Box(shell, 0f, 0f, .25f, .25f, eave, depth - .25f);
        mb.Box(shell, L - .25f, 0f, .25f, L, eave, depth - .25f);

        float x = 0f;
        foreach (var s in segs)
        {
            var wall = s.Wall ?? shell;
            float x0 = x, x1 = x + s.W, o0 = x0 + pil, o1 = x1 - pil;
            mb.Box(wall, x0, 0f, 0f, o0, eave, .3f);
            mb.Box(wall, o1, 0f, 0f, x1, eave, .3f);
            mb.Box(wall, o0, head, 0f, o1, eave, .3f);
            switch (s.Front)
            {
                case Front.Open: OpenFront(mb, o0, o1, Walk, head); break;
                case Front.Shutter: ShutterDoor(mb, o0, o1, Walk, head); break;
                case Front.Glass: GlassFront(mb, o0, o1, Walk, head); break;
                case Front.HalfShutter:
                    float mid = (o0 + o1) * .5f;
                    ShutterDoor(mb, o0, mid, Walk, head);
                    OpenFront(mb, mid, o1, Walk, head);
                    break;
            }
            if (s.Awning != Awn.None)
                FlatAwning(mb, x0 + .1f, x1 - .1f, head + .05f, s.AwnDepth, .45f, s.AwnA ?? awnGreen, s.Awning == Awn.Striped ? s.AwnB ?? awnWhite : null);
            if (!string.IsNullOrEmpty(s.Sign) || s.SignMat != null)
            {
                if (s.RoofSign)
                {
                    float y0 = eave + .25f, y1 = y0 + s.RoofSignH;
                    Board(b, s.SignMat ?? signWhite, s.Sign, s.SignCol, x0 + .15f, y0, x1 - .15f, y1, -.2f, pad: .2f);
                    mb.Box(steel, x0 + .6f, eave, .1f, x0 + .7f, y0 + .2f, .6f);
                    mb.Box(steel, x1 - .7f, eave, .1f, x1 - .6f, y0 + .2f, .6f);
                }
                else Board(b, s.SignMat ?? signWhite, s.Sign, s.SignCol, x0 + .3f, head + .3f, x1 - .3f, eave - .08f, -.16f, pad: .1f);
            }
            if (!string.IsNullOrEmpty(s.Vertical))
                Board(b, s.VertMat ?? signRed, s.Vertical, s.VertCol, x1 - .95f, .9f, x1 - .3f, head - .1f, -.1f, vertical: true, pad: .06f);
            for (int i = 0; i < s.Plants; i++) Plant(mb, x0 + .6f + i * .8f, R(-1.6f, -.9f), R(.8f, 1.1f));
            x = x1;
        }

        float ov = .45f;
        switch (roof)
        {
            case Roof.Flat:
                mb.Box(concrete, 0f, eave - .12f, 0f, L, eave, depth);
                mb.Box(shell, 0f, eave, depth - .2f, L, eave + .45f, depth);
                mb.Box(shell, 0f, eave, 0f, .2f, eave + .45f, depth);
                mb.Box(shell, L - .2f, eave, 0f, L, eave + .45f, depth);
                x = 0f;
                foreach (var s in segs) { mb.Box(s.Wall ?? shell, x, eave, 0f, x + s.W, eave + .45f, .2f); x += s.W; }
                break;
            case Roof.Gable:
            {
                float half = depth * .5f, rise = half * .28f;
                float yR = eave + rise, yE = eave - ov * .28f;
                mb.Corrugated(roofMat, new Vector3(-.3f, yE, -ov), Vector3.right, L + .6f, new Vector3(0f, yR - yE, half + ov), new Vector3(0f, yR - yE, half + ov).magnitude,
                    new Vector3(0f, half + ov, -(yR - yE)), .22f, .035f, true);
                mb.Corrugated(roofMat, new Vector3(-.3f, yE, depth + ov), Vector3.right, L + .6f, new Vector3(0f, yR - yE, -(half + ov)), new Vector3(0f, yR - yE, half + ov).magnitude,
                    new Vector3(0f, half + ov, yR - yE), .22f, .035f, true);
                mb.Box(roofMat, -.3f, yR - .02f, half - .2f, L + .3f, yR + .1f, half + .2f);
                mb.TriFacing(shell, new(0f, eave, 0f), new(0f, yR, half), new(0f, eave, depth), Vector3.left);
                mb.TriFacing(shell, new(L, eave, 0f), new(L, yR, half), new(L, eave, depth), Vector3.right);
                mb.Box(shell, -.3f, yE - .2f, -ov - .02f, L + .3f, yE + .02f, -ov + .03f);      // fascia board
                break;
            }
            case Roof.Lean:
            {
                float yF = eave + .5f, yB = eave - .2f;
                mb.Corrugated(roofMat, new Vector3(-.3f, yF, -ov), Vector3.right, L + .6f, new Vector3(0f, yB - yF, depth + 2 * ov), new Vector3(0f, yB - yF, depth + 2 * ov).magnitude,
                    new Vector3(0f, depth + 2 * ov, yF - yB), .22f, .035f, true);
                x = 0f;
                foreach (var s in segs) { mb.Box(s.Wall ?? shell, x, eave, 0f, x + s.W, yF, .3f); x += s.W; }
                mb.Box(shell, 0f, eave, .3f, .25f, yF, depth);
                mb.Box(shell, L - .25f, eave, .3f, L, yF, depth);
                break;
            }
        }
        Finish(b, eave);
        return b;
    }

    // ───────────────────────── mid-rise with a store on the ground floor ─────────────────────────

    sealed class MidRise
    {
        public int Floors = 5;
        public float GroundH = 4.2f, FloorH = 3.1f;
        public Material Wall, Accent, Frame, Loggia;
        public string Store, StoreSub; public Material Band, StripeA, StripeB; public Color StoreCol = Color.white;
        public int CornerEnd;               // 1: the x = 0 end faces a side street, 2: the x = L end
        public float BaseH;                 // raised ground floor on a stone base (with steps)
        public bool HipRoof;
        public int Bays = 5;
        public bool Strips;                 // vertical accent strips between bays
        public bool Grilles;
    }

    static Bld BuildMidRise(Transform parent, string name, int side, float xFront, float zA, float zB, float depth, MidRise p)
    {
        var b = NewBuilding(parent, name, side, xFront, zA, zB, depth);
        var mb = b.Mb;
        float L = b.L, D = depth, g = p.GroundH, top = g + (p.Floors - 1) * p.FloorH;
        float floor0 = Walk + p.BaseH;

        // ground floor: glass store front, recessed .6 m, wrapping round the corner end
        if (p.BaseH > 0f)
        {
            mb.Box(stone, -.1f, 0f, -.1f, L + .1f, floor0, D);
            for (int i = 0; i < 3; i++)
            {
                float sh = floor0 * (i + 1) / 4f;
                mb.Box(stone, L * .35f, 0f, -1.4f + i * .4f, L * .65f, sh, -.1f);
            }
        }
        mb.Box(p.Wall, 0f, 0f, D - .3f, L, g, D);
        mb.Box(p.Wall, 0f, 0f, 0f, .6f, g, D);
        mb.Box(p.Wall, L - .6f, 0f, 0f, L, g, D);
        GlassFront(mb, .6f, L - .6f, floor0, g - 1.05f, .6f, 1.6f);
        mb.Quad(interior, new(.6f, g - 1.05f, .6f), new(.6f, g - .9f, .6f), new(L - .6f, g - .9f, .6f), new(L - .6f, g - 1.05f, .6f));
        if (p.CornerEnd != 0)
        {
            var f = Face(p.CornerEnd, L, D);
            mb.Push(f);
            GlassFront(mb, .8f, D - 2.5f, floor0, g - 1.05f, -.02f, 1.6f);
            mb.Pop();
        }
        // store band (fascia with two stripes) across the front and round the corner
        void StoreBand(int face)
        {
            float w = FaceWidth(face, L, D);
            var f = Face(face, L, D);
            mb.Push(f);
            mb.Box(p.Band, -.15f, g - 1.05f, -.35f, w + .15f, g - .05f, 0f);
            mb.Box(p.StripeA, -.15f, g - .45f, -.37f, w + .15f, g - .3f, -.35f);
            mb.Box(p.StripeB, -.15f, g - .3f, -.37f, w + .15f, g - .17f, -.35f);
            mb.Box(p.Frame ?? trim, -.2f, g - .05f, -.5f, w + .2f, g + .12f, 0f);       // slab edge / canopy
            mb.Pop();
            if (!string.IsNullOrEmpty(p.Store))
                Text(b, p.Store, new Vector3(w * .5f, g - .8f, -.37f), new Vector2(Mathf.Min(w - 1f, 7f), .42f), p.StoreCol, f);
        }
        StoreBand(0);
        if (p.CornerEnd != 0) StoreBand(p.CornerEnd);
        if (!string.IsNullOrEmpty(p.StoreSub))
        {
            // a pole sign beside the store, like the convenience stores in the photos
            float px = p.CornerEnd == 1 ? -1.4f : L + 1.4f;
            mb.Box(steel, px - .1f, 0f, -1.5f, px + .1f, 6.2f, -1.3f);
            mb.Box(p.Band, px - .9f, 6.2f, -1.55f, px + .9f, 7.6f, -1.25f);
            mb.Box(p.StripeA, px - .9f, 6.05f, -1.57f, px + .9f, 6.2f, -1.23f);
            Text(b, p.StoreSub, new Vector3(px, 7.15f, -1.565f), new Vector2(1.5f, .6f), p.StoreCol);
            Text(b, p.Store, new Vector3(px, 6.55f, -1.565f), new Vector2(1.6f, .4f), p.StoreCol);
        }

        // upper floors: solid mass + windows / loggias on every face
        mb.Box(p.Wall, 0f, g, 0f, L, top, D);
        for (int face = 0; face < 4; face++)
        {
            float w = FaceWidth(face, L, D);
            int bays = face == 0 ? p.Bays : Mathf.Max(1, Mathf.RoundToInt(w / 4.2f));
            float bw = w / bays;
            mb.Push(Face(face, L, D));
            for (int fl = 1; fl < p.Floors; fl++)
            {
                float y = g + (fl - 1) * p.FloorH;
                mb.Box(p.Frame ?? trim, -.02f, y - .08f, -.08f, w + .02f, y + .08f, 0f);
                for (int i = 0; i < bays; i++)
                {
                    float bx = i * bw;
                    bool loggia = face == 0 && p.Loggia != null && i % 2 == 1;
                    if (loggia)
                    {
                        float lx0 = bx + .35f, lx1 = bx + bw - .35f;
                        mb.Quad(p.Loggia, new(lx0, y + .1f, -.01f), new(lx0, y + p.FloorH - .35f, -.01f), new(lx1, y + p.FloorH - .35f, -.01f), new(lx1, y + .1f, -.01f));
                        mb.Box(p.Wall, lx0, y + .1f, -.35f, lx1, y + .2f, 0f);
                        Railing(mb, lx0, lx1, y + .2f, -.3f, 1f, .12f, .12f);
                    }
                    else
                    {
                        float ww = Mathf.Min(bw * .58f, 2.2f);
                        Window(mb, bx + (bw - ww) * .5f, y + .9f, ww, 1.45f, 2, p.Frame);
                        if (p.Grilles) Grille(mb, bx + (bw - ww) * .5f, y + .9f, ww, 1.45f);
                    }
                }
            }
            if (p.Strips && p.Accent != null)
                for (int i = 0; i <= bays; i++)
                {
                    float sx = Mathf.Clamp(i * bw, .3f, w - .3f);
                    mb.Box(p.Accent, sx - .3f, g, -.12f, sx + .3f, top + (p.HipRoof ? 0f : .9f), 0f);
                }
            mb.Pop();
        }

        if (p.HipRoof)
        {
            // steep tiled mansard round the top (visible from the street, like on the photo) with a flat roof inside
            float ov = .6f, inset = 1.3f, hgt = 2.4f;
            mb.Box(p.Frame ?? trim, -ov, top, -ov, L + ov, top + .35f, D + ov);
            float y0 = top + .35f, y1 = y0 + hgt;
            Vector3 A = new(-ov, y0, -ov), B = new(L + ov, y0, -ov), Cc = new(L + ov, y0, D + ov), Dd = new(-ov, y0, D + ov);
            Vector3 a = new(inset, y1, inset), bb = new(L - inset, y1, inset), c = new(L - inset, y1, D - inset), d = new(inset, y1, D - inset);
            mb.QuadFacing(roofTile, A, a, bb, B, new Vector3(0f, 1f, -1f));
            mb.QuadFacing(roofTile, B, bb, c, Cc, new Vector3(1f, 1f, 0f));
            mb.QuadFacing(roofTile, Cc, c, d, Dd, new Vector3(0f, 1f, 1f));
            mb.QuadFacing(roofTile, Dd, d, a, A, new Vector3(-1f, 1f, 0f));
            mb.QuadFacing(concrete, a, d, c, bb, Vector3.up);
            mb.Box(trim, inset - .1f, y1 - .05f, inset - .1f, L - inset + .1f, y1 + .12f, D - inset + .1f);
            // dormer like the one on the photo
            float dx = L * .45f, dz = (inset + ov) * .5f;
            mb.Box(p.Wall, dx, y0, dz - .2f, dx + 1.4f, y0 + 1.5f, inset + .5f);
            mb.Push(Matrix4x4.Translate(new Vector3(0f, 0f, dz - .2f)));
            Window(mb, dx + .35f, y0 + .4f, .7f, .8f, 1, p.Frame, false);
            mb.Pop();
            mb.QuadFacing(roofTile, new(dx - .2f, y0 + 1.4f, dz - .4f), new(dx + .7f, y0 + 2f, dz - .4f), new(dx + .7f, y0 + 2f, inset + .6f), new(dx - .2f, y0 + 1.4f, inset + .6f), new Vector3(-1f, 1f, 0f));
            mb.QuadFacing(roofTile, new(dx + .7f, y0 + 2f, dz - .4f), new(dx + 1.6f, y0 + 1.4f, dz - .4f), new(dx + 1.6f, y0 + 1.4f, inset + .6f), new(dx + .7f, y0 + 2f, inset + .6f), new Vector3(1f, 1f, 0f));
        }
        else
        {
            // parapet with a rail and a stair house on the roof
            mb.Box(p.Wall, 0f, top, 0f, L, top + .9f, .25f);
            mb.Box(p.Wall, 0f, top, D - .25f, L, top + .9f, D);
            mb.Box(p.Wall, 0f, top, 0f, .25f, top + .9f, D);
            mb.Box(p.Wall, L - .25f, top, 0f, L, top + .9f, D);
            mb.Box(concrete, 0f, top - .05f, 0f, L, top + .05f, D);
            Railing(mb, .1f, L - .1f, top + .9f, .12f, .8f, .1f, 1.2f);
            mb.Box(p.Wall, L * .6f, top, D * .45f, L * .6f + 3.2f, top + 2.8f, D * .45f + 4f);
            mb.Box(p.Frame ?? trim, L * .6f - .2f, top + 2.8f, D * .45f - .2f, L * .6f + 3.4f, top + 3f, D * .45f + 4.2f);
            mb.Box(steel, L * .25f, top, D * .6f, L * .25f + 1.2f, top + 1.6f, D * .6f + 1.2f);        // water tank stand
            mb.Box(railing, L * .25f + .1f, top + 1.6f, D * .6f + .1f, L * .25f + 1.1f, top + 2.5f, D * .6f + 1.1f);
        }
        Finish(b, new Vector3(0f, 0f, 0f), new Vector3(L, top, D));
        return b;
    }

    // forecourt slab between the sidewalk and the buildings (same height as the sidewalk)
    static void Forecourt(Transform parent, int side, float zA, float zB, float xOut, Material m = null, string name = "Forecourt")
    {
        var b = NewBuilding(parent, name, side, WalkEdge, zA, zB, xOut - WalkEdge);
        b.Mb.Box(m ?? concrete, 0f, 0f, 0f, b.L, Walk, b.D);
        Finish(b, Walk);
    }

    // ───────────────────────── W1: west, B (Park Rd North) → origin ─────────────────────────
    // The row stands one block south of the soy-milk row (across the origin's side street from it). The block B → origin
    // is only 60 m long, so the shop widths from the photos are scaled by ~0.85 to fit between the two side streets.

    static void BuildWestBToOrigin(Transform g)
    {
        const int W = -1;
        Forecourt(g, W, -60.4f, -7.6f, 40f);
        BuildSevenEleven(g);
        Row(g, "綠蔭咖啡", W, 22f, -44.5f, 9f, 3.8f, Roof.Lean, roofBlue, wallWhite,
            new Seg { W = 6.8f, Front = Front.Open, Wall = wallWhite, Sign = "綠蔭咖啡", SignMat = signWhite, SignCol = C(0x2A8A5E), Plants = 7,
                      Awning = Awn.Flat, AwnA = awnBlue, AwnDepth = 2.6f });
        Row(g, "早晨食堂", W, 21f, -37.7f, 10f, 4.2f, Roof.Flat, null, blueWall,
            new Seg { W = 6.8f, Front = Front.Glass, Wall = blueWall, Sign = "早晨食堂 Morning", SignMat = signNavy, SignCol = Color.white,
                      Vertical = "早午餐", VertMat = signWhite, VertCol = C(0x1D4FA0) });
        Row(g, "清茶坊", W, 21f, -30.9f, 9f, 3.9f, Roof.Flat, null, wallCream,
            new Seg { W = 5.1f, Front = Front.Open, Wall = wallCream, Sign = "清茶坊", SignMat = signWhite, SignCol = C(0x1F7A55), RoofSign = true, RoofSignH = 1.6f,
                      Awning = Awn.Flat, AwnA = awnBlack, AwnDepth = 1.6f });
        Row(g, "小白文具", W, 21f, -25.8f, 9f, 3.8f, Roof.Flat, null, wallWhite,
            new Seg { W = 4.2f, Front = Front.Glass, Wall = wallWhite, Sign = "小白文具", SignMat = signWhite, SignCol = C(0x333333),
                      Awning = Awn.Flat, AwnA = awnGrey, AwnDepth = 1f });
        Row(g, "原葉茶舖", W, 21f, -21.6f, 9f, 3.9f, Roof.Flat, null, wallWhite,
            new Seg { W = 6.8f, Front = Front.Open, Wall = wallWhite, Sign = "原葉茶舖", SignMat = signGreen, SignCol = Color.white, RoofSign = true, RoofSignH = 2.2f,
                      Awning = Awn.Striped, AwnA = awnWhite, AwnB = awnGrey, AwnDepth = 2f, Plants = 1 });
        Row(g, "阿米小吃", W, 21f, -14.8f, 9f, 4.1f, Roof.Flat, null, wallWhite,
            new Seg { W = 6.5f, Front = Front.Shutter, Wall = wallWhite, Sign = "阿米小吃", SignMat = awnGrey, SignCol = Color.white, RoofSign = true, RoofSignH = 1.6f,
                      Vertical = "米粉湯", VertMat = signGreen, VertCol = Color.white });
    }

    // The corner 7-ELEVEN at B (west side), after its street-view photo: a 7-storey block in light grey stone. The front
    // above the store is two identical modules between stone piers, each: a window bay in stacked-stone cladding, a dark
    // pilaster, two recessed balconies (coloured glass over the slab, pale blue glass railing) either side of a cluster of
    // dark fins, a dark pilaster, another stone window bay; a dark band runs under each module. The store: frosted windows
    // with a skyline decal on a stone plinth, the door on the right under a thin canopy, up steps with yellow nosings; the
    // white fascia with orange / green / red stripes and the 7-ELEVEN mark in the middle; a square sign on arms out from
    // the side wall and a tall box sign out from the front at the corner.
    // Local frame (NewBuilding, west side): x along the street, 0 = the corner on the B side street (south), L = north end;
    // z into the building, front at z = 0. Draws no random numbers.
    const string SevenElevenName = "7-ELEVEN大樓";

    // The 7-ELEVEN mark, h tall, centred on the origin of frame f in its z = 0 plane, facing -z.
    static void SevenMark(Bld b, Matrix4x4 f, float h)
    {
        var mb = b.Mb;
        mb.Push(f);
        const float z = -.006f;
        // the 7: an orange bar, a slanted stem (orange above the lettering, red below)
        mb.Quad(s711Orange, new(-.38f * h, .3f * h, z), new(-.38f * h, .5f * h, z), new(.38f * h, .5f * h, z), new(.38f * h, .3f * h, z));
        float XR(float y) => (.38f - (.3f - y) / .8f * .5f) * h;
        void Stem(Material m, float ya, float yb) =>
            mb.Quad(m, new(XR(ya) - .26f * h, ya * h, z), new(XR(yb) - .26f * h, yb * h, z), new(XR(yb), yb * h, z), new(XR(ya), ya * h, z));
        Stem(s711Orange, .1f, .3f);
        Stem(s711Red, -.5f, -.14f);
        mb.Pop();
        Text(b, "ELEVEn", new Vector3(0f, -.02f * h, -.012f), new Vector2(.95f * h, .22f * h), C(0x00805E), f);
    }

    static Bld BuildSevenEleven(Transform parent)
    {
        var b = NewBuilding(parent, SevenElevenName, -1, 18f, -59.7f, -44.5f, 15f);
        var mb = b.Mb;
        float L = b.L, D = b.D;
        const int floors = 7;
        const float baseH = .45f, glassTop = 3.45f, bandB = 3.6f, bandT = 4.55f, g = 5f, fh = 3f;
        float top = g + (floors - 1) * fh, f0 = Walk + baseH;
        const float door0 = 9.8f, door1 = 12.4f;          // the door; a glass panel follows up to 13.9

        // ── plinth, entrance steps with yellow nosings ──
        mb.Box(lightGranite, 0f, 0f, 0f, L, f0, D);
        for (int i = 0; i < 3; i++)
        {
            float y = Walk + baseH * (i + 1) / 3f, z0 = -1.2f + i * .4f;
            mb.Box(lightGranite, door0 - .3f, 0f, z0, L, y, 0f);
            mb.Box(signYellow, door0 - .3f, y - .004f, z0 - .004f, L, y + .006f, z0 + .07f);
        }

        // ── ground floor ──
        void Frosted(float x0, float x1, int panels, bool decal)
        {
            mb.Quad(frosted, new(x0, f0, .15f), new(x0, glassTop, .15f), new(x1, glassTop, .15f), new(x1, f0, .15f));
            for (int i = 0; i <= panels; i++)
            {
                float mx = Mathf.Lerp(x0, x1, (float)i / panels);
                mb.Box(railing, mx - .05f, f0, .08f, mx + .05f, glassTop, .15f);
            }
            mb.Box(railing, x0, f0, .08f, x1, f0 + .08f, .15f);
            mb.Box(railing, x0, glassTop - .08f, .08f, x1, glassTop, .15f);
            if (!decal) return;
            // white line drawing of cups and buildings along the bottom of the glass, "Take a break" under it
            const float lw = .03f, zd = .145f;
            void H(float ax, float bx, float y) => mb.Quad(signWhite, new(ax, y - lw, zd), new(ax, y + lw, zd), new(bx, y + lw, zd), new(bx, y - lw, zd));
            void V(float x, float ay, float by) => mb.Quad(signWhite, new(x - lw, ay, zd), new(x - lw, by, zd), new(x + lw, by, zd), new(x + lw, ay, zd));
            float baseY = f0 + .55f;
            H(x0 + .1f, x1 - .1f, baseY);
            float[] hs = { .25f, .45f, .15f, .6f, .35f, .2f, .5f, .3f, .4f, .15f, .55f, .3f };
            float prev = 0f;
            int k = 0;
            for (float x = x0 + .25f; x + .45f <= x1 - .2f; x += .45f, k++)
            {
                float hh = hs[k % hs.Length];
                V(x, baseY + Mathf.Min(prev, hh), baseY + Mathf.Max(prev, hh));
                H(x, x + .45f, baseY + hh);
                prev = hh;
            }
            int n = panels / 2;
            for (int i = 0; i < n; i++)
            {
                float cx = Mathf.Lerp(x0, x1, (i * 2 + 1f) / (n * 2));
                Text(b, "Take a break", new Vector3(cx, f0 + .3f, .14f), new Vector2(1.4f, .16f), Color.white);
            }
        }
        mb.Box(lightGranite, 0f, f0, -.06f, 1.3f, bandB, .3f);                          // corner pier with a notice case
        mb.Box(signWhite, .25f, f0 + .7f, -.08f, 1.05f, f0 + 2.2f, -.06f);
        Frosted(1.3f, 8.9f, 4, true);
        mb.Box(lightGranite, 1.3f, glassTop, 0f, 8.9f, bandB, .3f);
        mb.Box(lightGranite, 8.9f, f0, -.06f, door0, bandB, .3f);
        mb.Box(signWhite, 9.05f, f0 + .7f, -.08f, 9.65f, f0 + 2.2f, -.06f);
        GlassFront(mb, door0, door1, f0, 3.3f, .25f, 1.3f, storeGlass);
        GlassFront(mb, door1, 13.9f, f0, 3.3f, .25f, 1.5f, storeGlass);
        mb.Box(signNavy, door1 + .1f, f0 + .1f, .17f, 13.8f, f0 + 1.1f, .19f);       // coffee poster behind the glass
        Text(b, "CITY PRIMA", new Vector3((door1 + 13.8f) * .5f, f0 + .78f, .165f), new Vector2(1.2f, .2f), C(0xF2C230));
        Text(b, "精品咖啡", new Vector3((door1 + 13.8f) * .5f, f0 + .45f, .165f), new Vector2(1f, .22f), Color.white);
        mb.Box(lightGranite, door0, 3.3f, 0f, 13.9f, bandB, .3f);
        mb.Box(lightGranite, 13.9f, f0, -.06f, L, bandB, .3f);
        mb.Box(railing, door0 - .8f, 3.38f, -1.3f, L + .2f, 3.48f, 0f);              // thin canopy over the door
        mb.Box(steel, door0 - .8f, 3.34f, -1.32f, L + .2f, 3.38f, -1.25f);
        mb.Box(lightGranite, 0f, f0, D - .3f, L, g, D);                               // back wall
        mb.Box(lightGranite, L - .3f, f0, 0f, L, g, D);                               // north end
        // corner side (face 1: facade x = 0 at the back, D at the front corner): pier, glass with a mural, wall, shutter
        mb.Push(Face(1, L, D));
        mb.Box(lightGranite, D - 1.3f, f0, -.06f, D, g, .3f);
        Frosted(D - 7.5f, D - 1.3f, 4, false);
        foreach (var (x0, x1, y1, m) in new[] { (D - 7.3f, D - 6f, 2.6f, panelGreen), (D - 6.1f, D - 4.9f, 3.2f, panelMint), (D - 4.3f, D - 2.9f, 2.2f, panelGreen), (D - 3f, D - 1.5f, 2.9f, leaf) })
            mb.Quad(m, new(x0, f0 + .1f, .14f), new(x0, y1, .14f), new(x1, y1, .14f), new(x1, f0 + .1f, .14f));
        mb.Box(lightGranite, D - 7.5f, glassTop, 0f, D - 1.3f, g, .3f);
        mb.Box(lightGranite, 0f, f0, 0f, D - 7.5f, g, .3f);
        ShutterDoor(mb, 1f, 3.6f, Walk, 3f, -.02f);
        mb.Pop();

        // ── fascia: white, orange / green / red stripes, the mark on a raised panel in the middle; grey cap ──
        const float fx0 = -.05f, logo0 = 7.4f, logo1 = 9.2f, fz = -.3f;
        float fx1 = L - .5f;
        mb.Box(signWhite, fx0, bandB, fz, fx1, bandT, 0f);
        mb.Box(railing, fx0 - .02f, bandT, fz - .05f, fx1, bandT + .06f, 0f);
        var stripes = new[] { (s711Red, .13f, .24f), (s711Green, .34f, .54f), (s711Orange, .64f, .75f) };
        foreach (var (m, s0, s1) in stripes)
        {
            foreach (var (x0, x1) in new[] { (fx0, logo0), (logo1, fx1) })
                mb.Quad(m, new(x0, bandB + s0, fz - .006f), new(x0, bandB + s1, fz - .006f), new(x1, bandB + s1, fz - .006f), new(x1, bandB + s0, fz - .006f));
            mb.QuadFacing(m, new(fx0 - .006f, bandB + s0, fz), new(fx0 - .006f, bandB + s1, fz), new(fx0 - .006f, bandB + s1, 0f), new(fx0 - .006f, bandB + s0, 0f), Vector3.left);
        }
        foreach (float sx in new[] { 2.4f, 4.9f, 11.2f, 13.1f })                       // panel joints
            mb.Quad(trim, new(sx - .015f, bandB, fz - .008f), new(sx - .015f, bandT, fz - .008f), new(sx + .015f, bandT, fz - .008f), new(sx + .015f, bandB, fz - .008f));
        mb.Box(signWhite, logo0, bandB + .02f, fz - .08f, logo1, bandT - .02f, fz);
        SevenMark(b, Matrix4x4.Translate(new Vector3((logo0 + logo1) * .5f, (bandB + bandT) * .5f, fz - .08f)), .8f);

        // ── upper floors ──
        mb.Box(lightGranite, 0f, g, 0f, L, top, D);
        var panels = new[] { panelGreen, panelPink, panelSky, panelMint, panelPink, panelGreen, panelMint, panelSky };
        foreach (float m0 in new[] { .9f, 8.4f })                                       // the two modules, 6.1 m wide
        {
            mb.Box(slateGrey, m0, g - .28f, -.08f, m0 + 6.1f, g + .02f, 0f);
            var bays = new (char t, float x0, float x1)[]
            {
                ('W', 0f, 1.7f), ('P', 1.7f, 1.9f), ('B', 1.9f, 2.9f), ('F', 2.9f, 3.6f), ('B', 3.6f, 4.6f), ('P', 4.6f, 4.8f), ('W', 4.8f, 6.1f),
            };
            int bi = m0 > 1f ? 2 : 0;
            foreach (var (t, a0, a1) in bays)
            {
                float x0 = m0 + a0, x1 = m0 + a1;
                switch (t)
                {
                    case 'P':
                        mb.Box(slateGrey, x0, g - .28f, -.12f, x1, top + .6f, 0f);
                        break;
                    case 'F':
                        for (int i = 0; i < 4; i++) { float fx = x0 + .06f + i * .17f; mb.Box(slateGrey, fx, g - .28f, -.5f, fx + .08f, top + .6f, 0f); }
                        break;
                    case 'W':
                        mb.Box(stoneVeneer, x0, g + .02f, -.06f, x1, top, 0f);
                        for (float gy = g + .27f; gy < top; gy += .25f)
                            mb.Quad(stone, new(x0, gy, -.062f), new(x0, gy + .02f, -.062f), new(x1, gy + .02f, -.062f), new(x1, gy, -.062f));
                        for (int fl = 1; fl < floors; fl++)
                        {
                            float y = g + (fl - 1) * fh, ww = Mathf.Min(x1 - x0 - .3f, 1.5f);
                            mb.Push(Matrix4x4.Translate(new Vector3(0f, 0f, -.06f)));
                            Window(mb, x0 + (x1 - x0 - ww) * .5f, y + .85f, ww, 1.55f, 2, railing, true, false, winTeal);
                            mb.Pop();
                        }
                        break;
                    default:                                                           // recessed balcony
                        bi++;
                        for (int fl = 1; fl < floors; fl++)
                        {
                            float y = g + (fl - 1) * fh;
                            mb.Quad(concrete, new(x0, y, -.005f), new(x0, y + fh, -.005f), new(x1, y + fh, -.005f), new(x1, y, -.005f));
                            mb.Quad(glass, new(x0 + .1f, y + .1f, -.01f), new(x0 + .1f, y + 2.3f, -.01f), new(x1 - .1f, y + 2.3f, -.01f), new(x1 - .1f, y + .1f, -.01f));
                            if ((fl + bi) % 3 != 0) mb.Box(railing, x0 + .1f, y + fh - .85f, -.35f, x0 + .85f, y + fh - .3f, -.05f);   // air conditioner
                            if (fl == 1) continue;                                     // the first floor's balcony is open in the photo
                            mb.Box(lightGranite, x0, y - .08f, -.45f, x1, y + .04f, 0f);                                         // slab edge
                            mb.Box(panels[(fl * 3 + bi) % panels.Length], x0 + .03f, y - .8f, -.46f, x1 - .03f, y - .1f, -.42f); // coloured glass
                            mb.Box(winTeal, x0 + .03f, y + .06f, -.44f, x1 - .03f, y + .95f, -.41f);                              // glass railing
                            mb.Box(railing, x0, y + .95f, -.45f, x1, y + 1f, -.4f);
                        }
                        break;
                }
            }
        }
        // corner side: a wide stone pier at the front corner, then window bays in stone between dark pilaster pairs
        mb.Push(Face(1, L, D));
        for (int i = 0; i < 4; i++)
        {
            float bx = .2f + i * 3.15f;
            mb.Box(slateGrey, bx, g - .28f, -.1f, bx + .2f, top + .6f, 0f);
            mb.Box(stoneVeneer, bx + .2f, g, -.05f, bx + 2.5f, top, 0f);
            mb.Box(slateGrey, bx + 2.5f, g - .28f, -.1f, bx + 2.7f, top + .6f, 0f);
            for (int fl = 1; fl < floors; fl++)
            {
                mb.Push(Matrix4x4.Translate(new Vector3(0f, 0f, -.05f)));
                Window(mb, bx + .6f, g + (fl - 1) * fh + .85f, 1.5f, 1.55f, 2, railing, true, false, winTeal);
                mb.Pop();
            }
        }
        mb.Pop();
        // north end (above the next shop) and back: plain windows
        foreach (int face in new[] { 2, 3 })
        {
            float w = FaceWidth(face, L, D);
            int n = Mathf.Max(1, Mathf.RoundToInt(w / 3.4f));
            float bw = w / n;
            mb.Push(Face(face, L, D));
            for (int fl = 1; fl < floors; fl++)
                for (int i = 0; i < n; i++) Window(mb, i * bw + (bw - 1.4f) * .5f, g + (fl - 1) * fh + .85f, 1.4f, 1.5f, 2, railing, true, false, winTeal);
            mb.Pop();
        }

        // ── signs: a square one on two arms out from the side wall, a tall box sign out from the front at the corner ──
        {
            var side = Face(1, L, D);
            mb.Push(side);
            float sx0 = D - .75f, sx1 = D - .45f;
            const float sz0 = -1.05f, sz1 = -2.45f, sy0 = 5.8f, sy1 = 7.2f;
            mb.Box(s711Green, sx0, sy0, sz1, sx1, sy1, sz0);
            mb.Box(signWhite, sx0 - .01f, sy0 + .1f, sz1 + .1f, sx1 + .01f, sy1 - .1f, sz0 - .1f);
            foreach (float by in new[] { sy0 + .35f, sy1 - .35f })
                mb.Box(awnBlack, sx0 + .1f, by - .05f, sz0, sx1 - .1f, by + .05f, 0f);
            mb.Pop();
            float yc = (sy0 + sy1) * .5f, zc = (sz0 + sz1) * .5f;
            SevenMark(b, side * Matrix4x4.TRS(new Vector3(sx0 - .011f, yc, zc), Quaternion.Euler(0f, 90f, 0f), Vector3.one), 1.05f);
            SevenMark(b, side * Matrix4x4.TRS(new Vector3(sx1 + .011f, yc, zc), Quaternion.Euler(0f, -90f, 0f), Vector3.one), 1.05f);
        }
        {
            const float tx0 = .15f, tx1 = .45f, tz0 = -.35f, tz1 = -1.55f, ty0 = 7.8f, ty1 = 11.4f;
            mb.Box(s711Green, tx0, ty0, tz1, tx1, ty1, tz0);
            mb.Box(signWhite, tx0 - .01f, ty0 + .1f, tz1 + .1f, tx1 + .01f, ty1 - .1f, tz0 - .1f);
            foreach (float by in new[] { ty0 + .4f, ty1 - .4f })
                mb.Box(awnBlack, tx0 + .1f, by - .05f, tz0, tx1 - .1f, by + .05f, 0f);
            float zc = (tz0 + tz1) * .5f;
            // the mark turned on its side, as on the photo; a green stripe under it
            SevenMark(b, Matrix4x4.TRS(new Vector3(tx0 - .011f, ty1 - 1.05f, zc), Quaternion.Euler(0f, 90f, 90f), Vector3.one), .95f);
            SevenMark(b, Matrix4x4.TRS(new Vector3(tx1 + .011f, ty1 - 1.05f, zc), Quaternion.Euler(0f, -90f, -90f), Vector3.one), .95f);
            mb.Box(s711Green, tx0 - .015f, ty0 + .9f, tz1 + .1f, tx1 + .015f, ty0 + 1.02f, tz0 - .1f);
        }

        // ── roof: parapet with a rail, stair house, water tank ──
        mb.Box(lightGranite, 0f, top, 0f, L, top + .9f, .25f);
        mb.Box(lightGranite, 0f, top, D - .25f, L, top + .9f, D);
        mb.Box(lightGranite, 0f, top, 0f, .25f, top + .9f, D);
        mb.Box(lightGranite, L - .25f, top, 0f, L, top + .9f, D);
        mb.Box(concrete, 0f, top - .05f, 0f, L, top + .05f, D);
        Railing(mb, .1f, L - .1f, top + .9f, .12f, .8f, .1f, 1.2f);
        mb.Box(lightGranite, L * .55f, top, D * .45f, L * .55f + 3.2f, top + 2.8f, D * .45f + 4f);
        mb.Box(trim, L * .55f - .2f, top + 2.8f, D * .45f - .2f, L * .55f + 3.4f, top + 3f, D * .45f + 4.2f);
        mb.Box(steel, L * .25f, top, D * .6f, L * .25f + 1.2f, top + 1.6f, D * .6f + 1.2f);
        mb.Box(railing, L * .25f + .1f, top + 1.6f, D * .6f + .1f, L * .25f + 1.1f, top + 2.5f, D * .6f + 1.1f);

        Finish(b, Vector3.zero, new Vector3(L, top, D));
        var steps = b.Go.AddComponent<BoxCollider>();
        steps.center = new Vector3((door0 - .3f + L) * .5f, f0 * .5f, -.6f);
        steps.size = new Vector3(L - door0 + .3f, f0, 1.2f);
        return b;
    }

    // ───────────────────────── W2: west, origin → gate junction ─────────────────────────
    // Street view, going south: out of the roundabout, across Daxue Rd → the big plaza (W4) → over the gate junction's
    // crosswalk → a small park → the soy-milk shop at the north end of this row.
    // The row was first laid out one block further north (gate junction → Daxue Rd); Dz moves it here unchanged.

    static void BuildWestOriginToGate(Transform g)
    {
        const int W = -1;
        const float Dz = -85.9f;
        Forecourt(g, W, 93.8f + Dz, 143.2f + Dz, 32f);
        // one long shed with a grey corrugated roof; every unit has its own awning or sign
        Row(g, "大學口小吃街", W, 21f, 94.2f + Dz, 9.5f, 4f, Roof.Gable, roofGrey, wallCream,
            new Seg { W = 6.3f, Front = Front.Open, Wall = wallCream, Awning = Awn.Flat, AwnA = awnGreen, AwnDepth = 2.2f, Sign = "綠蓬小吃", SignMat = signGreen, SignCol = Color.white },
            new Seg { W = 5.6f, Front = Front.HalfShutter, Wall = wallCream, Sign = "紅記麵食", SignMat = signRed, SignCol = Color.white, Vertical = "水餃", VertMat = signWhite, VertCol = C(0xC8201B) },
            new Seg { W = 6.4f, Front = Front.Open, Wall = wallCream, Awning = Awn.Striped, AwnA = awnRed, AwnB = awnWhite, AwnDepth = 2f, Sign = "晨光早餐", SignMat = signGreen, SignCol = Color.white },
            new Seg { W = 5.6f, Front = Front.Shutter, Wall = wallCream, Sign = "七妹の店", SignMat = signRed, SignCol = C(0xFFE9A0) },
            new Seg { W = 6.0f, Front = Front.Shutter, Wall = wallCream, Sign = "蜀香園簡餐", SignMat = signRed, SignCol = C(0xFFE9A0), Awning = Awn.Flat, AwnA = awnWhite, AwnDepth = 1.2f },
            new Seg { W = 5.6f, Front = Front.Shutter, Wall = wallCream, Sign = "宏昇影印輸出", SignMat = signGreen, SignCol = Color.white },
            new Seg { W = 5.0f, Front = Front.Open, Wall = wallCream, Sign = "金董小吃", SignMat = signYellow, SignCol = C(0xC8201B), Awning = Awn.Flat, AwnA = awnRed, AwnDepth = 1.4f },
            new Seg { W = 8.5f, Front = Front.Glass, Wall = wallWhite, Sign = "陳家豆漿", SignMat = signWhite, SignCol = C(0xC8201B), RoofSign = true, RoofSignH = 1.3f,
                      Vertical = "燒餅油條", VertMat = signWhite, VertCol = C(0xC8201B) });

        // the soy-milk shop's long white canopy over its forecourt, like on the photo
        var canopy = NewBuilding(g, "陳家豆漿_雨棚", W, 21f, 134.9f + Dz, 143f + Dz, 3.2f);
        canopy.Mb.Corrugated(awnWhite, new Vector3(-.2f, 3.25f, 0f), Vector3.right, canopy.L + .4f, new Vector3(0f, -.35f, -3.2f), 3.22f, Vector3.up, .2f, .03f, true);
        for (float px = .3f; px < canopy.L; px += 3.9f) canopy.Mb.Box(steel, px - .05f, Walk, -3.05f, px + .05f, 2.9f, -2.95f);
        canopy.Mb.Box(steel, -.2f, 2.85f, -3.1f, canopy.L + .2f, 2.95f, -2.95f);
        Finish(canopy, Vector3.zero, Vector3.zero);
        Object.DestroyImmediate(canopy.Go.GetComponent<BoxCollider>());

        // round sign on a lattice tower over 金董小吃 (seen from far down the road on the photos)
        var tower = NewBuilding(g, "金董小吃_圓招牌", W, 24f, 128f + Dz, 131f + Dz, 3f);
        var mb = tower.Mb;
        for (int i = 0; i < 4; i++)
        {
            float cx = i % 2 == 0 ? .3f : 1.3f, cz = i < 2 ? .3f : 1.3f;
            mb.Box(steel, cx - .05f, 3.4f, cz - .05f, cx + .05f, 9.5f, cz + .05f);
        }
        for (float y = 4f; y < 9.5f; y += .9f) { mb.Box(steel, .3f, y, .27f, 1.3f, y + .05f, .33f); mb.Box(steel, .3f, y, 1.27f, 1.3f, y + .05f, 1.33f); }
        mb.Push(Matrix4x4.TRS(new Vector3(.8f, 8.8f, .8f), Quaternion.identity, Vector3.one));
        int sg = 20;
        for (int i = 0; i < sg; i++)
        {
            float a0 = Mathf.PI * 2f * i / sg, a1 = Mathf.PI * 2f * (i + 1) / sg;
            Vector3 P(float a, float z) => new(Mathf.Cos(a) * 1.3f, Mathf.Sin(a) * 1.3f, z);
            mb.TriFacing(signRed, new(0f, 0f, -.2f), P(a0, -.2f), P(a1, -.2f), Vector3.back);
            mb.TriFacing(signRed, new(0f, 0f, .2f), P(a0, .2f), P(a1, .2f), Vector3.forward);
            mb.QuadFacing(signWhite, P(a0, -.2f), P(a0, .2f), P(a1, .2f), P(a1, -.2f), P((a0 + a1) * .5f, 0f));
        }
        mb.Pop();
        Text(tower, "金董", new Vector3(.8f, 9.15f, .58f), new Vector2(1.7f, .7f), Color.white);
        Text(tower, "小吃", new Vector3(.8f, 8.4f, .58f), new Vector2(1.5f, .6f), C(0xFFE9A0));
        Finish(tower, Vector3.zero, Vector3.zero);
        Object.DestroyImmediate(tower.Go.GetComponent<BoxCollider>());

        // small park between the soy-milk shop and the gate junction (trees, stone benches; on the street-view photos
        // it lies right next to the shop, with no road in between)
        var park = NewBuilding(g, "豆漿店旁小公園", W, WalkEdge, 143.2f + Dz, 69.4f, 18f);
        park.Mb.Box(concrete, 0f, 0f, 0f, park.L, Walk, park.D);
        Finish(park, Walk);
        if (treePf)
            foreach (var (tx, tz) in new[] { (-20f, 61f), (-26.5f, 64f), (-32.5f, 60.5f), (-21f, 67.5f), (-31f, 67.5f) })
                Place(treePf, g, new Vector3(tx, Walk, tz), R(0f, 360f), R(1f, 1.2f));
        if (benchPf)
        {
            Place(benchPf, g, new Vector3(-23.5f, Walk, 59.2f), 90f, 1f);
            Place(benchPf, g, new Vector3(-26.5f, Walk, 68f), 90f, 1f);
        }
    }

    // ───────────────────────── W4: west, gate junction → Daxue Rd: 廣場公園 and the car park ─────────────────────────
    // After the Google Maps aerial (scale bar 10 m), measured from Shennong's west sidewalk (x -16.5), the gate cross
    // street's north sidewalk (z 93.3) and Daxue Rd's south sidewalk (20° off square). The whole block west of Shennong:
    //   NE corner: paved plaza with a round paved circle (x -38 .. -16.5, z 120 .. Daxue Rd), Youbike side
    //   north: the park (廣場公園) — lawn and trees up to Daxue Rd, a dirt path across it, a hedge along its south edge
    //   middle: a dirt strip between the hedge and the car park wall
    //   south-west: walled car park (x -104.7 .. -50.3, z 93.3 .. 123.2): asphalt aisles, stall rows, gravel at the back
    //   south-east: a grove of trees between the car park and Shennong Rd
    // The car park is one-way (arrows on the aerial): in at the south-west corner up the west aisle, east along the
    // north aisle, out down the east aisle. The gate area's cross street only reached x -65, so this block carries it on
    // west to the west aisle (x -97), the way it runs on the aerial; the exit is a ramp over its north sidewalk.
    // West of x -110 (more park, farm plots, Yunong Rd) and the cross street's last few metres to the lane at x -106 are
    // built by DistrictRoadsBuilder.

    const float W4West = -110f;                                    // west edge of what is built
    const float LotW = -104.7f, LotE = -50.3f, LotS = 93.3f, LotN = 123.2f;
    const float HedgeS = 130.4f, HedgeN = 131.3f;
    static readonly Vector2 Circle = new(-28.6f, 129.8f);         // the round paved circle in the plaza
    const float CircleR = 6.8f;

    static Material parkLawn, parkSoil, plazaPaving, lotGravel, hedge, lotAsphalt, lineWhite, lineYellow, crossSlabs, crossCurb;

    static void BuildWestGatePlaza(Transform g)
    {
        // keep the random numbers the later groups draw the same as before this block was rebuilt (it used to draw 84)
        for (int i = 0; i < 84; i++) rng.NextDouble();
        var saved = rng;
        rng = new System.Random(2026120);
        try { BuildW4(g); }
        finally { rng = saved; }
    }

    static void LoadW4Materials()
    {
        parkLawn = Mat("Shop_ParkLawn", C(0x7A8A4C));
        parkSoil = Mat("Shop_ParkSoil", C(0x9C7F5E));
        plazaPaving = Mat("Shop_PlazaPaving", C(0xB79C8C), .15f);
        lotGravel = Mat("Shop_LotGravel", C(0xA79C88));
        hedge = Mat("Shop_Hedge", C(0x2F5427), .1f);
        lotAsphalt = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Asphalt.mat") ?? throw new Exception("找不到 Assets/Materials/Asphalt.mat");
        lineWhite = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/LineWhite.mat") ?? throw new Exception("找不到 Assets/Materials/LineWhite.mat");
        lineYellow = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/LineYellow.mat") ?? throw new Exception("找不到 Assets/Materials/LineYellow.mat");
        crossCurb = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Curb.mat") ?? throw new Exception("找不到 Assets/Materials/Curb.mat");
        // the same slabs as the cross street's sidewalks in CCU_Gate_Additions
        const string slabs = "Assets/CCU_Gate_Additions/EntranceRefit/Materials/Gray_Stone_Slabs.mat";
        crossSlabs = AssetDatabase.LoadAssetAtPath<Material>(slabs) ?? throw new Exception("找不到 " + slabs);
    }

    // Daxue Rd's south sidewalk, outer edge (kerb face through (0, 150), kerb .25 + sidewalk 4 m, see ShennongRoadBuilder)
    static float DaxueBack(float x)
    {
        float sin = Mathf.Sin(20f * Mathf.Deg2Rad), cos = Mathf.Cos(20f * Mathf.Deg2Rad);
        return 150f + (-4.25f - x * sin) / cos - .02f;
    }

    // one flat piece of ground as its own object (so the minimap can tell lawn from paving): a convex polygon in x–z,
    // from y 0 up to y1, with a mesh collider
    static Vector2 groundUVOffset;   // world-UV offset for Ground (see MB.WorldUV)

    static GameObject Ground(Transform g, string name, Material m, float y1, params Vector2[] poly)
    {
        var mb = new MB { WorldUV = true, UVOffset = groundUVOffset };
        Vector3 P(Vector2 p, float y) => new(p.x, y, p.y);
        for (int i = 1; i + 1 < poly.Length; i++) mb.TriFacing(m, P(poly[0], y1), P(poly[i], y1), P(poly[i + 1], y1), Vector3.up);
        var c = poly.Aggregate(Vector2.zero, (a, b) => a + b) / poly.Length;
        for (int i = 0; i < poly.Length; i++)
        {
            Vector2 a = poly[i], b = poly[(i + 1) % poly.Length], mid = (a + b) * .5f - c;
            mb.QuadFacing(m, P(a, 0f), P(a, y1), P(b, y1), P(b, 0f), new Vector3(mid.x, 0f, mid.y));
        }
        return Solid(g, name, mb);
    }

    static GameObject GroundRect(Transform g, string name, Material m, float x0, float x1, float z0, float z1, float y1 = Walk) =>
        Ground(g, name, m, y1, new Vector2(x0, z0), new Vector2(x1, z0), new Vector2(x1, z1), new Vector2(x0, z1));

    static GameObject Solid(Transform g, string name, MB mb, bool collider = true)
    {
        var go = new GameObject(name);
        go.transform.SetParent(g, false);
        var mesh = mb.ToMesh(name, out var mats);
        meshes.Add(mesh);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterials = mats;
        if (collider) go.AddComponent<MeshCollider>().sharedMesh = mesh;
        return go;
    }

    // a flat painted strip from a to b lying just on top of the ground
    static void Paint(MB mb, Material m, Vector2 a, Vector2 b, float w, float y = Walk + .006f)
    {
        var d = (b - a).normalized;
        var n = new Vector2(-d.y, d.x) * (w * .5f);
        Vector3 P(Vector2 p) => new(p.x, y, p.y);
        mb.QuadFacing(m, P(a - n), P(a + n), P(b + n), P(b - n), Vector3.up);
    }

    static void BuildW4(Transform g)
    {
        float nW = DaxueBack(W4West);

        // ── ground ──
        // plaza (NE corner): paving from z 120 up to Daxue Rd
        Ground(g, "廣場鋪面", plazaPaving, Walk,
            new Vector2(-16.5f, 120f), new Vector2(-38f, 120f), new Vector2(-38f, 152f), new Vector2(-33f, DaxueBack(-33f)), new Vector2(-16.5f, DaxueBack(-16.5f)));
        // park: lawn north of the hedge, up to Daxue Rd
        Ground(g, "公園草地", parkLawn, Walk,
            new Vector2(W4West, HedgeN), new Vector2(-38f, HedgeN), new Vector2(-38f, 152f), new Vector2(-33f, DaxueBack(-33f)), new Vector2(W4West, nW));
        // grove: south-east, between the car park and Shennong Rd, and on north to the hedge beside the plaza
        GroundRect(g, "樹林草地", parkLawn, LotE, -16.5f, LotS, 120f);
        GroundRect(g, "樹林草地", parkLawn, LotE, -38f, 120f, HedgeN);
        // dirt strip between the hedge and the car park, and the strip west of the car park
        GroundRect(g, "泥土路", parkSoil, W4West, LotE, LotN, HedgeN);
        GroundRect(g, "泥土路", parkSoil, W4West, LotW, LotS, LotN);

        // ── the round paved circle in the plaza, benches around it ──
        {
            var mb = new MB();
            var c = new Vector3(Circle.x, Walk + .008f, Circle.y);
            const int seg = 40;
            for (int i = 0; i < seg; i++)
            {
                float a0 = Mathf.PI * 2f * i / seg, a1 = Mathf.PI * 2f * (i + 1) / seg;
                Vector3 P(float a, float r) => c + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
                mb.QuadFacing(stone, P(a0, CircleR - 1.2f), P(a0, CircleR), P(a1, CircleR), P(a1, CircleR - 1.2f), Vector3.up);
                mb.QuadFacing(stone, P(a0, 1.6f), P(a0, 2.2f), P(a1, 2.2f), P(a1, 1.6f), Vector3.up);
                mb.TriFacing(concrete, c + Vector3.down * .002f, P(a0, CircleR - 1.2f) + Vector3.down * .002f, P(a1, CircleR - 1.2f) + Vector3.down * .002f, Vector3.up);
            }
            Solid(g, "圓形廣場", mb, false);
            if (benchPf)
                foreach (var (dx, dz, yaw) in new[] { (0f, -8.2f, 0f), (0f, 8.2f, 0f), (-8.2f, 0f, 90f), (8.2f, 0f, 90f) })
                    Place(benchPf, g, new Vector3(Circle.x + dx, Walk, Circle.y + dz), yaw, 1f);
        }

        // ── dirt path across the park (light trodden line on the aerial), from the plaza to the west edge ──
        {
            var mb = new MB();
            Paint(mb, parkSoil, new(-38f, 141f), new(-66f, 146.5f), 1.6f);
            Paint(mb, parkSoil, new(-66f, 146.5f), new(W4West + .5f, 138f), 1.6f);
            Solid(g, "公園步道", mb, false);
        }

        // ── hedge along the park's south edge ──
        {
            var mb = new MB();
            mb.Box(hedge, W4West, Walk, HedgeS, -42f, Walk + 1.1f, HedgeN);
            var go = Solid(g, "綠籬", mb, false);
            var bc = go.AddComponent<BoxCollider>();
            bc.center = new Vector3((W4West - 42f) * .5f, Walk + .55f, (HedgeS + HedgeN) * .5f);
            bc.size = new Vector3(-42f - W4West, 1.1f, HedgeN - HedgeS);
        }

        BuildW4CrossStreet(g);
        BuildW4CarPark(g);
        BuildW4Trees(g);
    }

    // The gate junction's cross street (CCU_Gate_Additions/Garden_Paving_And_New_Signal_Junction) stops at x -65; on the
    // aerial it runs on west to the car park's west aisle. Same cross-section: asphalt z 74.5 .. 88.5 (centre 81.5),
    // kerbs z 73.7 .. 73.9 and 89.1 .. 89.3 (0.16 high), 4 m slab sidewalks, yellow 4/6 m centre dashes.
    // Here the asphalt runs kerb to kerb (73.9 .. 89.1); the gate area left a 0.6 m strip of bare ground between its
    // asphalt and kerbs, which is filled along its length too (x 13 .. 65 on both sides of Shennong Rd).
    const float CrossW = -97f;                                     // west end: the car park's west aisle, x -97 .. -91
    const float CrossS = 73.9f, CrossN = 89.1f, CrossKerb = .2f, CrossKerbH = .16f, CrossWalk = 4f, CrossRoadY = .022f;

    static void BuildW4CrossStreet(Transform g)
    {
        var st = new GameObject("橫向道路延伸").transform;
        st.SetParent(g, false);
        const float joinX = -65f, entryE = -91f;
        // the gate area's paving UVs are in its own frame, 34.5 m north of world z: match them so the slabs line up
        groundUVOffset = new Vector2(0f, 34.5f);
        try { BuildCrossStreetPieces(st, joinX, entryE); }
        finally { groundUVOffset = Vector2.zero; }
    }

    static void BuildCrossStreetPieces(Transform st, float joinX, float entryE)
    {

        GroundRect(st, "橫向道路_柏油", lotAsphalt, CrossW, joinX, CrossS, CrossN, CrossRoadY);
        foreach (float side in new[] { -1f, 1f })
        {
            float x0 = side < 0 ? -65f : 13f, x1 = side < 0 ? -13f : 65f;
            GroundRect(st, "橫向道路_補縫", lotAsphalt, x0, x1, CrossS, 74.5f, CrossRoadY);
            GroundRect(st, "橫向道路_補縫", lotAsphalt, x0, x1, 88.5f, CrossN, CrossRoadY);
        }

        // sidewalks and kerbs; the north side stops at the car park entrance (x -97 .. -91)
        GroundRect(st, "橫向道路_人行道", crossSlabs, entryE, joinX, CrossN + CrossKerb, CrossN + CrossKerb + CrossWalk);
        GroundRect(st, "橫向道路_人行道", crossSlabs, CrossW, joinX, CrossS - CrossKerb - CrossWalk, CrossS - CrossKerb);
        GroundRect(st, "橫向道路_路緣石", crossCurb, entryE, joinX, CrossN, CrossN + CrossKerb, CrossKerbH);
        GroundRect(st, "橫向道路_路緣石", crossCurb, CrossW, joinX, CrossS - CrossKerb, CrossS, CrossKerbH);
        // (no kerb across the west end: the street carries on to the lane west of the car park, see DistrictRoadsBuilder)

        // entrance: asphalt rising from the street (y .022 at the kerb line) to the car park (y .15 at z 93.3)
        {
            var mb = new MB { WorldUV = true, UVOffset = groundUVOffset };
            float zA = CrossN, zB = LotS;
            Vector3 a0 = new(CrossW, CrossRoadY, zA), a1 = new(entryE, CrossRoadY, zA), b0 = new(CrossW, Walk, zB), b1 = new(entryE, Walk, zB);
            mb.QuadFacing(lotAsphalt, a0, b0, b1, a1, Vector3.up);
            mb.QuadFacing(lotAsphalt, a0, new Vector3(CrossW, 0f, zA), new Vector3(CrossW, 0f, zB), b0, Vector3.left);
            mb.QuadFacing(lotAsphalt, a1, b1, new Vector3(entryE, 0f, zB), new Vector3(entryE, 0f, zA), Vector3.right);
            Solid(st, "停車場入口", mb);
        }

        // yellow centre dashes carried on from the gate area's (centres at x ±20.5, ±30.5 … ±60.5), short of the entrance
        {
            var mb = new MB();
            for (float x = -70.5f; x - 2f >= CrossW + 12f; x -= 10f)
                Paint(mb, lineYellow, new(x + 2f, 81.5f), new(x - 2f, 81.5f), .12f, .046f);
            Solid(st, "橫向道路_中線", mb, false);
        }
    }

    static void BuildW4CarPark(Transform g)
    {
        var lot = new GameObject("停車場").transform;
        lot.SetParent(g, false);
        const float wallT = .2f, wallH = .9f;
        const float aisleW = -97f, aisleE = -56f;          // west aisle x -97 .. -91, east aisle x -56 .. LotE
        const float gravelS = 118.5f;                       // gravel at the back, z 118.5 .. LotN

        // surfaces: asphalt for the aisles and stalls, gravel along the back and the west side (light on the aerial)
        GroundRect(lot, "停車場_柏油", lotAsphalt, aisleW, LotE, LotS, gravelS);
        GroundRect(lot, "停車場_碎石", lotGravel, LotW + wallT, LotE, gravelS, LotN - wallT);
        GroundRect(lot, "停車場_碎石", lotGravel, LotW + wallT, aisleW, LotS + wallT, gravelS);

        // stall lines (white, 0.1 m): stalls 2.5 m wide, 5 m deep
        var mb = new MB();
        float y = Walk + .006f;
        void Line(float x0, float z0, float x1, float z1) => Paint(mb, lineWhite, new(x0, z0), new(x1, z1), .1f, y);
        // double row facing the north aisle (z 108 .. 113) and the middle aisle (z 103 .. 108)
        const float rowW = -91f, rowE = -63.5f;
        for (float x = rowW; x <= rowE + .01f; x += 2.5f) Line(x, 103f, x, 113f);
        Line(rowW, 108f, rowE, 108f);
        // single row along the south wall, facing the middle aisle (z 93.5 .. 98)
        for (float x = rowW; x <= rowE + .01f; x += 2.5f) Line(x, LotS + wallT, x, 98f);
        // a row along the east aisle, facing east (x -61 .. -56), z 98 .. 113
        for (float z = 98f; z <= 113.01f; z += 2.5f) Line(-61f, z, aisleE, z);
        Line(-61f, 98f, -61f, 113f);
        Solid(lot, "停車格線", mb, false);

        // low walls: west, north, and along the south between the entrance (west aisle) and the exit (east aisle)
        const float entryE = -91f;
        var wm = new MB();
        wm.Box(concrete, LotW, 0f, LotS, LotW + wallT, Walk + wallH, LotN);
        wm.Box(concrete, LotW, 0f, LotN - wallT, LotE, Walk + wallH, LotN);
        wm.Box(concrete, LotW, 0f, LotS, aisleW, Walk + wallH, LotS + wallT);
        wm.Box(concrete, entryE, 0f, LotS, aisleE, Walk + wallH, LotS + wallT);
        var walls = Solid(lot, "圍牆", wm, false);
        foreach (var (c0, c1) in new[]
                 {
                     (new Vector3(LotW, Walk, LotS), new Vector3(LotW + wallT, Walk + wallH, LotN)),
                     (new Vector3(LotW, Walk, LotN - wallT), new Vector3(LotE, Walk + wallH, LotN)),
                     (new Vector3(LotW, Walk, LotS), new Vector3(aisleW, Walk + wallH, LotS + wallT)),
                     (new Vector3(entryE, Walk, LotS), new Vector3(aisleE, Walk + wallH, LotS + wallT)),
                 })
        {
            var bc = walls.AddComponent<BoxCollider>();
            bc.center = (c0 + c1) * .5f;
            bc.size = c1 - c0;
        }

        // exit ramp from the east aisle down over the sidewalk and kerb to the cross street (asphalt z .. 89.1, y .022)
        var rm = new MB();
        Vector3 a0 = new(aisleE, .02f, 87.6f), a1 = new(LotE, .02f, 87.6f), b0 = new(aisleE, .165f, 89.35f), b1 = new(LotE, .165f, 89.35f);
        rm.QuadFacing(concrete, a0, b0, b1, a1, Vector3.up);
        rm.QuadFacing(concrete, b0, b1, new Vector3(LotE, 0f, 89.35f), new Vector3(aisleE, 0f, 89.35f), Vector3.forward);
        rm.TriFacing(concrete, a0, b0, new Vector3(aisleE, 0f, 89.35f), Vector3.left);
        rm.TriFacing(concrete, a1, b1, new Vector3(LotE, 0f, 89.35f), Vector3.right);
        Solid(lot, "停車場出口坡道", rm);
    }

    // trees after the aerial: dense along Daxue Rd and in the park's west end, a big clump west of the plaza,
    // the grove south-east of the car park, a few scattered over the open lawn
    static void BuildW4Trees(Transform g)
    {
        if (!treePf) return;
        var placed = new List<Vector2>();
        bool Clear(Vector2 p, float gap)
        {
            if ((p - Circle).magnitude < CircleR + 2.5f) return false;                  // the round circle and its benches
            if (p.x > -38.5f && p.y > 119f) return false;                                // the plaza paving
            if (p.y > DaxueBack(p.x) - 1.2f || p.x < W4West + 1f || p.x > -17.5f) return false;
            if (p.y > HedgeS - 1.2f && p.y < HedgeN + 1.2f) return false;              // the hedge
            if (p.y > LotN - .5f && p.y < HedgeS && p.x < LotE) return false;           // the dirt strip
            if (p.x < LotE + 1f && p.y < LotN + .5f) return false;                       // the car park
            if (p.y < LotS + 1.2f) return false;
            return placed.All(q => (q - p).magnitude >= gap);
        }
        void Zone(float x0, float x1, float z0, float z1, float step, float keep, Func<Vector2, bool> inside = null)
        {
            for (float z = z0; z <= z1; z += step)
                for (float x = x0; x <= x1; x += step)
                {
                    var p = new Vector2(x + R(-.35f, .35f) * step, z + R(-.35f, .35f) * step);
                    if (rng.NextDouble() > keep || (inside != null && !inside(p)) || !Clear(p, step * .7f)) continue;
                    placed.Add(p);
                    Place(treePf, g, new Vector3(p.x, Walk, p.y), R(0f, 360f), R(.95f, 1.35f));
                }
        }
        Zone(W4West, -38f, 150f, 192f, 5f, .9f, p => p.y > DaxueBack(p.x) - 9f);       // band along Daxue Rd
        Zone(W4West, -90f, 132f, 192f, 5f, .85f);                                        // the park's west end
        Zone(-62f, -38f, 120f, 158f, 5f, .9f);                                           // clump west of the plaza
        Zone(LotE, -18f, LotS, 119f, 5.5f, .85f);                                        // the grove
        Zone(-90f, -62f, 132f, 175f, 11f, .55f);                                         // scattered over the lawn
    }

    static void Place(GameObject pf, Transform parent, Vector3 pos, float yaw, float scale)
    {
        var go = (GameObject)PrefabUtility.InstantiatePrefab(pf, parent);
        go.transform.localPosition = pos;
        go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
        go.transform.localScale = Vector3.one * scale;
    }

    // ───────────────────────── E1: east, B (Park Rd North) → origin ─────────────────────────
    // Like the west side, this row stands one block south of the photos' first guess. B → origin is only 60 m long,
    // so the shop widths are scaled by ~0.85 to fit between the two side streets.

    static void BuildEastBToOrigin(Transform g)
    {
        const int E = 1;
        Forecourt(g, E, -60.4f, -7.6f, 40f);
        BuildFamilyMart(g);
        Row(g, "曉晨早午餐_極品麵館_丼丼屋", E, 21f, -46.2f, 9f, 4f, Roof.Gable, roofGrey, wallWhite,
            new Seg { W = 5.1f, Front = Front.Glass, Wall = wallWhite, Sign = "丼丼屋", SignMat = signNavy, SignCol = Color.white, Awning = Awn.Flat, AwnA = awnBlue, AwnDepth = 1.6f },
            new Seg { W = 5.9f, Front = Front.Open, Wall = signRed, Sign = "極品麵館", SignMat = signRed, SignCol = Color.white, RoofSign = true, RoofSignH = 1.5f, Awning = Awn.Flat, AwnA = awnRed, AwnDepth = 2.2f, Plants = 3 },
            new Seg { W = 5.1f, Front = Front.Open, Wall = wallWhite, Sign = "曉晨早午餐", SignMat = signRed, SignCol = C(0xFFE9A0), Awning = Awn.Flat, AwnA = awnRed, AwnDepth = 2f });
        Row(g, "味香早餐_健康鍋燒", E, 21f, -29.3f, 10f, 4.5f, Roof.Gable, roofGrey, greyTile,
            new Seg { W = 5.9f, Front = Front.Shutter, Wall = wallWhite, Sign = "小館便當", SignMat = signWhite, SignCol = C(0x1D4FA0) },
            new Seg { W = 5.9f, Front = Front.Glass, Wall = wallWhite, Sign = "健康鍋燒", SignMat = signWhite, SignCol = C(0x1F7A55), Awning = Awn.Flat, AwnA = awnGreen, AwnDepth = 1.4f },
            new Seg { W = 5.8f, Front = Front.Open, Wall = wallWhite, Sign = "味香早餐", SignMat = signYellow, SignCol = C(0xC8201B), Awning = Awn.Flat, AwnA = awnRed, AwnDepth = 2f,
                      Vertical = "早午餐", VertMat = signRed, VertCol = Color.white });
        Row(g, "空店面", E, 21f, -11.7f, 9f, 3.8f, Roof.Lean, roofRust, wallWhite,
            new Seg { W = 3.4f, Front = Front.Shutter, Wall = wallWhite });
    }

    // The corner FamilyMart at B (east side), after its street-view photo: a 5-storey block in pinkish beige tiles with
    // greyish mauve pilasters; on the front a louvred loggia and two recessed balconies (white ledges), a slim window, then
    // plain tiles to the corner; the side street face is paler, with recessed windows, louvres and air conditioners.
    // The store: dark tiles on a raised floor, granite steps along the front and round the corner, the deep white fascia
    // (green top stripe, thin blue line) rounding the corner, a teal awning over the door, a square sign on the side wall.
    // Local frame (NewBuilding): x along the street, 0 = north end (next to 曉晨早午餐), L = the corner on the B side
    // street; z into the building, front at z = 0. Draws no random numbers (the full rebuild's sequence stays the same).
    const string FamilyMartName = "全家便利商店大樓";

    static Bld BuildFamilyMart(Transform parent)
    {
        var b = NewBuilding(parent, FamilyMartName, 1, 18f, -59.7f, -46.2f, 14f);
        var mb = b.Mb;
        float L = b.L, D = b.D;
        const int floors = 5;
        const float baseH = .5f, glassTop = 3.45f, bandB = 3.6f, g = 5.15f, fh = 3.1f;
        float top = g + (floors - 1) * fh, f0 = Walk + baseH;
        var blueCol = C(0x1F67B1);

        // ── raised floor and granite steps (three along the front, wrapping the corner) ──
        mb.Box(granite, 0f, 0f, 0f, L, f0, D);
        for (int i = 0; i < 3; i++)
        {
            float y = Walk + baseH * (i + 1) / 3f;
            mb.Box(granite, 0f, 0f, -1.2f + i * .4f, L, y, 0f);
            mb.Box(granite, L, 0f, -1.2f + i * .4f, L + .66f - i * .22f, y, 4f);
        }

        // ── ground floor: dark tile piers, the glass front by the door, one big window, a granite pier at the north end ──
        void Pier(Material m, float x0, float x1, float z0 = 0f) => mb.Box(m, x0, f0, z0, x1, bandB, .3f);
        Pier(navyTile, 0f, .3f);
        Pier(granite, .3f, 1.25f, -.06f);
        Pier(navyTile, 1.25f, 1.55f);
        Pier(navyTile, 8.45f, 9.5f);
        Pier(navyTile, 12.65f, L);
        foreach (var (x0, x1, mull) in new[] { (1.55f, 8.45f, 1.4f), (9.5f, 12.65f, 3.2f) })
        {
            GlassFront(mb, x0, x1, f0, glassTop, .25f, mull, storeGlass);
            mb.Box(navyTile, x0, glassTop, 0f, x1, bandB, .3f);
        }
        mb.Box(steel, 8.62f, f0 + .85f, -.05f, 9.33f, f0 + 2.1f, 0f);                   // poster case on the pier
        mb.Box(signWhite, 8.67f, f0 + .9f, -.06f, 9.28f, f0 + 2.05f, -.05f);
        mb.Box(navyTile, 0f, f0, D - .3f, L, g, D);                                    // back wall
        mb.Box(navyTile, 0f, f0, 0f, .3f, g, D);                                       // north end (against the next shop)
        // corner side: a pier, a window, then wall to the back
        mb.Push(Face(2, L, D));
        mb.Box(navyTile, 0f, f0, 0f, 1.2f, bandB, .3f);
        GlassFront(mb, 1.2f, 4.2f, f0, glassTop, .25f, 1.5f, storeGlass);
        mb.Box(navyTile, 1.2f, glassTop, 0f, 4.2f, bandB, .3f);
        mb.Box(navyTile, 4.2f, f0, 0f, D, g, .3f);
        mb.Pop();

        // teal awning over the door, "FamilyMart" on its valance
        const float awnTop = bandB - .05f, awnDepth = 1.3f, awnDrop = .5f, awnVal = .32f;
        FlatAwning(mb, 1.9f, 8.85f, awnTop, awnDepth, awnDrop, famAwning, null, .45f, awnVal);
        Text(b, "FamilyMart", new Vector3(5.4f, awnTop - awnDrop - awnVal * .5f, -awnDepth - .015f), new Vector2(3.4f, .24f), Color.white);

        // ── the fascia: white lip, thin blue line, white board, green stripe, grey cap; round at the corner ──
        const float r = .6f;
        void Layer(Material m, float y0, float y1, float rr)
        {
            mb.Box(m, 0f, y0, -rr, L, y1, 0f);
            mb.Box(m, L, y0, 0f, L + rr, y1, D - .4f);
            const int seg = 8;
            for (int k = 0; k < seg; k++)
            {
                float a0 = Mathf.Lerp(-90f, 0f, (float)k / seg) * Mathf.Deg2Rad, a1 = Mathf.Lerp(-90f, 0f, (float)(k + 1) / seg) * Mathf.Deg2Rad;
                Vector3 P(float a, float y) => new(L + Mathf.Cos(a) * rr, y, Mathf.Sin(a) * rr);
                mb.TriFacing(m, new Vector3(L, y1, 0f), P(a0, y1), P(a1, y1), Vector3.up);
                mb.TriFacing(m, new Vector3(L, y0, 0f), P(a0, y0), P(a1, y0), Vector3.down);
                mb.QuadFacing(m, P(a0, y0), P(a0, y1), P(a1, y1), P(a1, y0), P((a0 + a1) * .5f, 0f) - new Vector3(L, 0f, 0f));
            }
        }
        Layer(signWhite, bandB, bandB + .14f, r);
        Layer(famBlue, bandB + .14f, bandB + .21f, r + .005f);
        Layer(signWhite, bandB + .21f, g - .38f, r);
        Layer(famGreen, g - .38f, g - .08f, r + .005f);
        Layer(trim, g - .08f, g, r + .04f);
        Text(b, "全家 FamilyMart", new Vector3(5.05f, (bandB + .21f + g - .38f) * .5f, -r - .012f), new Vector2(4.4f, .66f), blueCol, null, false, 80f);

        // ── square sign out from the side wall, 2 m behind the corner, readable from Shennong Rd both ways ──
        {
            var side = Face(2, L, D);
            mb.Push(side);
            const float sx0 = 1.9f, sx1 = 2.2f, sz0 = -1.95f, sz1 = -.65f, sy0 = 5.4f, sy1 = 6.75f;
            mb.Box(signWhite, sx0, sy0, sz0, sx1, sy0 + .08f, sz1);
            mb.Box(famBlue, sx0, sy0 + .08f, sz0, sx1, sy0 + .18f, sz1);
            mb.Box(signWhite, sx0, sy0 + .18f, sz0, sx1, sy1 - .52f, sz1);
            mb.Box(famGreen, sx0, sy1 - .52f, sz0, sx1, sy1, sz1);
            foreach (float by in new[] { sy0 + .3f, sy0 + .8f })
                mb.Box(steel, (sx0 + sx1) * .5f - .03f, by - .03f, sz1, (sx0 + sx1) * .5f + .03f, by + .03f, 0f);
            mb.Pop();
            float ty = (sy0 + .18f + sy1 - .52f) * .5f, tz = (sz0 + sz1) * .5f;
            Text(b, "FamilyMart", Vector3.zero, new Vector2(1.15f, .3f), blueCol, side * Matrix4x4.TRS(new Vector3(sx0 - .012f, ty, tz), Quaternion.Euler(0f, 90f, 0f), Vector3.one));
            Text(b, "FamilyMart", Vector3.zero, new Vector2(1.15f, .3f), blueCol, side * Matrix4x4.TRS(new Vector3(sx1 + .012f, ty, tz), Quaternion.Euler(0f, -90f, 0f), Vector3.one));
        }

        // ── upper floors ──
        mb.Box(taupeTile, 0f, g, 0f, L, top, D);
        mb.Push(Face(2, L, D));                                                          // the paler side street face
        mb.Quad(paleTaupe, new(1f, g, -.01f), new(1f, top, -.01f), new(D, top, -.01f), new(D, g, -.01f));
        mb.Pop();
        for (int fl = 1; fl < floors; fl++)
        {
            float y = g + (fl - 1) * fh, open0 = y + 1.12f, open1 = y + fh - .45f;
            // front: louvred loggia and a balcony behind one white ledge, a second balcony, a slim window
            foreach (var (x0, x1) in new[] { (.85f, 2.75f), (3.5f, 4.85f) })
            {
                mb.Quad(concrete, new(x0, open0, -.01f), new(x0, open1, -.01f), new(x1, open1, -.01f), new(x1, open0, -.01f));
                mb.Quad(glass, new(x0 + .15f, open0, -.015f), new(x0 + .15f, open1 - .15f, -.015f), new(x1 - .15f, open1 - .15f, -.015f), new(x1 - .15f, open0, -.015f));
                mb.Box(signWhite, x0 - .04f, y + 1f, -.14f, x1 + .04f, open0, 0f);
            }
            for (float sx = .93f; sx < 1.7f; sx += .15f) mb.Box(shutter, sx - .03f, open0, -.12f, sx + .03f, open1, -.04f);
            Window(mb, 5.7f, y + 1.05f, .5f, 1.6f, 1, steel, true, false);
            // side street face: recessed windows, louvres on one side, an air conditioner below some
            mb.Push(Face(2, L, D));
            for (int i = 0; i < 4; i++)
            {
                float wx = 2.2f + i * 3f;
                mb.Quad(concrete, new(wx, y + .9f, -.02f), new(wx, y + 2.5f, -.02f), new(wx + 1.5f, y + 2.5f, -.02f), new(wx + 1.5f, y + .9f, -.02f));
                mb.Quad(glass, new(wx + .75f, y + .95f, -.025f), new(wx + .75f, y + 2.4f, -.025f), new(wx + 1.4f, y + 2.4f, -.025f), new(wx + 1.4f, y + .95f, -.025f));
                mb.Box(trim, wx - .1f, y + .8f, -.12f, wx + 1.6f, y + .9f, 0f);
                for (float sx = wx + .08f; sx < wx + .7f; sx += .15f) mb.Box(shutter, sx - .03f, y + .9f, -.1f, sx + .03f, y + 2.5f, -.03f);
                if ((i + fl) % 2 == 0) mb.Box(railing, wx + .75f, y + .25f, -.4f, wx + 1.45f, y + .78f, 0f);
            }
            mb.Pop();
            // north end (above the next shop) and back: plain windows
            foreach (int face in new[] { 1, 3 })
            {
                float w = FaceWidth(face, L, D);
                int n = Mathf.Max(1, Mathf.RoundToInt(w / 3.4f));
                float bw = w / n;
                mb.Push(Face(face, L, D));
                for (int i = 0; i < n; i++) Window(mb, i * bw + (bw - 1.4f) * .5f, y + .9f, 1.4f, 1.4f, 2, trim);
                mb.Pop();
            }
        }
        // mauve pilasters on the front, up through the parapet; the corner one wraps onto the side street face
        foreach (var (x0, x1) in new[] { (0f, .85f), (2.75f, 3.5f), (8.65f, 9.35f), (12.6f, L) })
            mb.Box(mauveTile, x0, g, -.12f, x1, top + .9f, 0f);
        mb.Box(mauveTile, L - .12f, g, 0f, L + .12f, top + .9f, 1f);

        // ── roof: parapet with small caps along the side street, stair house, water tank ──
        mb.Box(taupeTile, 0f, top, 0f, L, top + .9f, .25f);
        mb.Box(taupeTile, 0f, top, D - .25f, L, top + .9f, D);
        mb.Box(taupeTile, 0f, top, 0f, .25f, top + .9f, D);
        mb.Box(paleTaupe, L - .25f, top, 0f, L, top + .9f, D);
        mb.Box(concrete, 0f, top - .05f, 0f, L, top + .05f, D);
        mb.Push(Face(2, L, D));
        for (float cx = 2.95f; cx < D - .5f; cx += 3f) mb.Box(trim, cx - .25f, top + .45f, -.3f, cx + .25f, top + 1.05f, 0f);
        mb.Pop();
        mb.Box(taupeTile, L * .4f, top, D * .45f, L * .4f + 3.2f, top + 2.8f, D * .45f + 4f);
        mb.Box(trim, L * .4f - .2f, top + 2.8f, D * .45f - .2f, L * .4f + 3.4f, top + 3f, D * .45f + 4.2f);
        mb.Box(steel, L * .2f, top, D * .6f, L * .2f + 1.2f, top + 1.6f, D * .6f + 1.2f);
        mb.Box(railing, L * .2f + .1f, top + 1.6f, D * .6f + .1f, L * .2f + 1.1f, top + 2.5f, D * .6f + 1.1f);

        Finish(b, Vector3.zero, new Vector3(L, top, D));
        // the steps get their own colliders (the building's box starts at the front wall)
        var steps = b.Go.AddComponent<BoxCollider>();
        steps.center = new Vector3(L * .5f, f0 * .5f, -.6f);
        steps.size = new Vector3(L, f0, 1.2f);
        var sideSteps = b.Go.AddComponent<BoxCollider>();
        sideSteps.center = new Vector3(L + .33f, f0 * .5f, 1.4f);
        sideSteps.size = new Vector3(.66f, f0, 5.2f);
        return b;
    }

    // ───────────────────────── E2: east, origin → gate junction ─────────────────────────
    // First laid out one block further north (gate junction → Daxue Rd); Dz moves it here unchanged, starting at the
    // origin's corner. The striped kiosk that stood on the Daxue Rd corner now ends the row ~18 m short of the gate junction.

    static void BuildEastOriginToGate(Transform g)
    {
        const int E = 1;
        const float Dz = -86.2f;
        Forecourt(g, E, 93.8f + Dz, 137.6f + Dz, 32f);
        Row(g, "巧手果汁", E, 20.5f, 93.8f + Dz, 8f, 3.8f, Roof.Lean, roofGrey, wallWhite,
            new Seg { W = 4.5f, Front = Front.Open, Wall = wallWhite, Sign = "巧手果汁", SignMat = signGreen, SignCol = Color.white, RoofSign = true, RoofSignH = 1.6f });
        Row(g, "十里香滷味", E, 20.5f, 98.3f + Dz, 8f, 3.9f, Roof.Lean, roofGreen, wallWhite,
            new Seg { W = 7f, Front = Front.Open, Wall = signRed, Sign = "十里香滷味", SignMat = signRed, SignCol = Color.white,
                      Awning = Awn.Striped, AwnA = awnYellow, AwnB = awnWhite, AwnDepth = 2.4f, Vertical = "滷味", VertMat = signYellow, VertCol = C(0xC8201B) });

        // green tarp tent with a scalloped awning (阿仔滷味)
        {
            var b = NewBuilding(g, "阿仔滷味_帳棚", E, 20.5f, 105.3f + Dz, 113.8f + Dz, 7f);
            var mb = b.Mb; float L = b.L;
            mb.Box(tarpGreen, 0f, 0f, .2f, L, 2.6f, .25f);                     // tarp walls (rolled down)
            mb.Box(tarpGreen, 0f, 0f, 6.75f, L, 2.6f, 7f);
            mb.Box(tarpGreen, 0f, 0f, .25f, .05f, 2.6f, 6.75f);
            mb.Box(tarpGreen, L - .05f, 0f, .25f, L, 2.6f, 6.75f);
            for (int i = 1; i < 4; i++) mb.Box(awnGreen, L * i / 4f - .03f, 0f, .15f, L * i / 4f + .03f, 2.6f, .2f);  // seams
            mb.QuadFacing(tarpGreen, new(-.2f, 2.6f, -.6f), new(-.2f, 3.6f, 3.5f), new(L + .2f, 3.6f, 3.5f), new(L + .2f, 2.6f, -.6f), new Vector3(0f, 1f, -.25f));
            mb.QuadFacing(tarpGreen, new(-.2f, 2.6f, 7.4f), new(-.2f, 3.6f, 3.5f), new(L + .2f, 3.6f, 3.5f), new(L + .2f, 2.6f, 7.4f), new Vector3(0f, 1f, .25f));
            mb.QuadFacing(tarpGreen, new(-.2f, 2.58f, -.6f), new(-.2f, 3.58f, 3.5f), new(L + .2f, 3.58f, 3.5f), new(L + .2f, 2.58f, -.6f), Vector3.down);
            mb.TriFacing(tarpGreen, new(0f, 2.6f, .2f), new(0f, 3.55f, 3.5f), new(0f, 2.6f, 6.8f), Vector3.left);
            mb.TriFacing(tarpGreen, new(L, 2.6f, .2f), new(L, 3.55f, 3.5f), new(L, 2.6f, 6.8f), Vector3.right);
            Scallops(mb, awnGreen, -.2f, L + .2f, 2.6f, -.6f);
            Board(b, signRed, "阿仔滷味 滿60送10", C(0xFFE9A0), .4f, 2f, L - .4f, 2.55f, -.1f);
            Finish(b, 3.5f);
        }
        Row(g, "大學雞排", E, 20.5f, 113.8f + Dz, 8f, 3.8f, Roof.Lean, roofGreen, wallWhite,
            new Seg { W = 5.2f, Front = Front.Open, Wall = wallWhite, Sign = "大學雞排", SignMat = signNavy, SignCol = Color.white,
                      Awning = Awn.Flat, AwnA = awnGreen, AwnDepth = 2.2f });

        // big shed with pink curtains drawn (老王鹽水雞), rusty roof
        {
            var b = NewBuilding(g, "老王鹽水雞_棚子", E, 20.5f, 119f + Dz, 127f + Dz, 9f);
            var mb = b.Mb; float L = b.L;
            for (float px = 0f; px <= L + .01f; px += L / 3f) mb.Box(steel, px - .06f, 0f, -.06f, px + .06f, 3.2f, .06f);
            int folds = Mathf.RoundToInt(L / .35f);
            for (int i = 0; i < folds; i++)      // curtain folds
            {
                float a = L * i / folds, c = L * (i + 1) / folds, z = i % 2 == 0 ? .25f : .4f, z2 = i % 2 == 0 ? .4f : .25f;
                mb.QuadFacing(curtainPink, new(a, Walk, z), new(a, 2.95f, z), new(c, 2.95f, z2), new(c, Walk, z2), Vector3.back);
            }
            mb.Box(wallWhite, 0f, 0f, 8.7f, L, 3.2f, 9f);
            mb.Box(wallWhite, 0f, 0f, .4f, .1f, 3.2f, 8.7f);
            mb.Box(wallWhite, L - .1f, 0f, .4f, L, 3.2f, 8.7f);
            mb.Corrugated(roofRust, new Vector3(-.3f, 3.6f, -.8f), Vector3.right, L + .6f, new Vector3(0f, -.6f, 10.2f), 10.22f, new Vector3(0f, 10.2f, .6f), .22f, .035f, true);
            mb.Box(steel, -.3f, 2.95f, -.85f, L + .3f, 3.6f, -.75f);
            Board(b, signWhite, "老王鹽水雞", C(0xC8201B), L * .3f, 2.2f, L * .7f, 2.85f, -.05f);
            Finish(b, 3.2f);
        }

        // open shed with a yellow-green sign (靜好園素食) and the striped kiosk at the corner
        Row(g, "靜好園素食", E, 20.5f, 127f + Dz, 8f, 3.8f, Roof.Lean, roofGrey, wallWhite,
            new Seg { W = 6.3f, Front = Front.Open, Wall = wallWhite, Sign = "靜好園素食", SignMat = signLime, SignCol = C(0xC8201B),
                      Awning = Awn.Flat, AwnA = awnGreen, AwnDepth = 1.4f, Plants = 2 });
        {
            var b = NewBuilding(g, "條紋小亭", E, 17.4f, 133.8f + Dz, 137.2f + Dz, 2.6f);
            var mb = b.Mb; float L = b.L;
            mb.Box(wallWhite, 0f, 0f, .3f, L, 2.4f, 2.6f);
            mb.Box(counter, .3f, Walk, .1f, L - .3f, 1.05f, .3f);
            mb.Quad(interior, new(.3f, 1.05f, .31f), new(.3f, 2.2f, .31f), new(L - .3f, 2.2f, .31f), new(L - .3f, 1.05f, .31f));
            // barrel awning with black and yellow stripes running front to back
            int seg = 10, n = Mathf.RoundToInt(L / .38f);
            for (int i = 0; i < n; i++)
            {
                float a0 = -.3f + (L + .6f) * i / n, a1 = -.3f + (L + .6f) * (i + 1) / n;
                var m = i % 2 == 0 ? awnBlack : awnYellow;
                for (int k = 0; k < seg; k++)
                {
                    float t0 = Mathf.PI * k / seg, t1 = Mathf.PI * (k + 1) / seg;
                    Vector3 P(float x, float t) => new(x, 2.45f + .75f * Mathf.Sin(t), 1.1f - 1.5f * Mathf.Cos(t));
                    mb.QuadFacing(m, P(a0, t0), P(a0, t1), P(a1, t1), P(a1, t0), P(0f, (t0 + t1) * .5f) - new Vector3(0f, 2.45f, 1.1f));
                    mb.QuadFacing(m, P(a0, t0) + Vector3.down * .03f, P(a0, t1) + Vector3.down * .03f, P(a1, t1) + Vector3.down * .03f, P(a1, t0) + Vector3.down * .03f,
                        -(P(0f, (t0 + t1) * .5f) - new Vector3(0f, 2.45f, 1.1f)));
                }
            }
            Board(b, signWhite, "條紋茶飲", C(0x1E1E1E), .3f, 1.25f, L - .3f, 1.75f, .28f);
            Finish(b, 2.4f);
        }
    }

    // ───────────────────────── W3: arcade block north of Park Rd South (C) ─────────────────────────

    static void BuildArcade(Transform g)
    {
        const int W = -1;
        const float xFront = 20f, z0 = -178.8f, bay = 4.4f;
        const int bays = 15;
        float zEnd = z0 + bays * bay;
        Forecourt(g, W, z0 - .4f, zEnd + .4f, 36f);
        var b = NewBuilding(g, "紅磚拱廊大樓", W, xFront, z0, zEnd, 15f);
        var mb = b.Mb; float L = b.L, D = b.D;
        const float g1 = 5f, fh = 3.25f, arcadeD = 3f, wallT = .5f;
        float top = g1 + 3 * fh, r = 1.75f, spring = 2.75f;

        // ground floor: arches along the front, an arcade behind them, shop fronts at the back of the arcade
        for (int i = 0; i < bays; i++)
        {
            float x0 = i * bay, x1 = x0 + bay, cx = (x0 + x1) * .5f;
            mb.Box(brick, x0, 0f, 0f, cx - r, spring, wallT);
            mb.Box(brick, cx + r, 0f, 0f, x1, spring, wallT);
            mb.Box(trim, x0 - .02f, 0f, -.04f, cx - r, .45f, wallT);                    // pier plinths
            mb.Box(trim, cx + r, 0f, -.04f, x1 + .02f, .45f, wallT);
            mb.Box(trim, cx - r - .12f, spring - .2f, -.08f, cx - r + .02f, spring, wallT);  // imposts
            mb.Box(trim, cx + r - .02f, spring - .2f, -.08f, cx + r + .12f, spring, wallT);
            mb.ArchSpandrel(brick, x0, x1, spring, g1, cx, r, 0f);
            mb.Intrados(trim, cx, spring, r, 0f, wallT);
            mb.ArchRing(trim, cx, spring, r, .22f, 0f, .07f);
            mb.Box(trim, cx - .16f, spring + r - .05f, -.12f, cx + .16f, spring + r + .35f, 0f);   // keystone
            // inner sides of the piers
            mb.QuadFacing(brick, new(cx - r, 0f, 0f), new(cx - r, spring, 0f), new(cx - r, spring, wallT), new(cx - r, 0f, wallT), Vector3.right);
            mb.QuadFacing(brick, new(cx + r, 0f, 0f), new(cx + r, spring, 0f), new(cx + r, spring, wallT), new(cx + r, 0f, wallT), Vector3.left);
            mb.Push(Matrix4x4.TRS(new Vector3(0f, 0f, wallT), Quaternion.identity, new Vector3(1f, 1f, -1f)));
            mb.ArchSpandrel(brick, x0, x1, spring, g1 - .4f, cx, r, 0f);                // back face of the arch wall (mirrored: faces the arcade)
            mb.Pop();
            // shop front at the back of the arcade
            float sx0 = x0 + .15f, sx1 = x1 - .15f, sz = wallT + arcadeD;
            mb.Box(trim, x0, 0f, sz, x0 + .15f, g1 - .4f, sz + .3f);
            int kind = (i * 7 + 3) % 5;
            mb.Push(Matrix4x4.Translate(new Vector3(0f, 0f, sz)));
            if (kind == 0 || kind == 3) ShutterDoor(mb, sx0, sx1, Walk, 3.4f, 0f);
            else if (kind == 1) GlassFront(mb, sx0, sx1, Walk, 3.4f, 0f);
            else OpenFront(mb, sx0, sx1, Walk, 3.4f, 4f);
            mb.Box(wallCream, sx0, 3.4f, 0f, sx1, g1 - .4f, .3f);
            mb.Pop();
        }
        mb.Box(trim, L - .15f, 0f, wallT + arcadeD, L, g1 - .4f, wallT + arcadeD + .3f);
        mb.QuadFacing(wallCream, new(0f, g1 - .4f, wallT), new(0f, g1 - .4f, wallT + arcadeD), new(L, g1 - .4f, wallT + arcadeD), new(L, g1 - .4f, wallT), Vector3.down);
        // closed ends of the arcade
        mb.Box(brick, 0f, 0f, wallT, .3f, g1, D);
        mb.Box(brick, L - .3f, 0f, wallT, L, g1, D);
        mb.Box(brick, 0f, 0f, D - .3f, L, g1, D);

        // upper floors: brick panels between paired white pilasters, a window per bay, arched on the top floor
        mb.Box(brick, 0f, g1, 0f, L, top, D);
        mb.Box(trim, -.1f, g1 - .1f, -.3f, L + .1f, g1 + .3f, 0f);                     // first-floor cornice
        for (int fl = 0; fl < 3; fl++)
        {
            float y = g1 + fl * fh;
            mb.Box(trim, 0f, y + fh - .12f, -.12f, L, y + fh + .05f, 0f);
            for (int i = 0; i < bays; i++)
            {
                float cx = i * bay + bay * .5f, ww = 1.5f;
                Window(mb, cx - ww * .5f, y + .85f, ww, fl == 2 ? 2.05f : 1.6f, 2, trim, true, fl == 2);
            }
        }
        for (int i = 0; i <= bays; i++)
        {
            float px = Mathf.Clamp(i * bay, .35f, L - .35f);
            mb.Box(trim, px - .35f, g1 + .3f, -.2f, px - .08f, top, 0f);
            mb.Box(trim, px + .08f, g1 + .3f, -.2f, px + .35f, top, 0f);
            mb.Box(trim, px - .42f, g1 + .3f, -.26f, px + .42f, g1 + .7f, 0f);        // pilaster bases
        }
        // cornice and balustrade on the roof edge
        mb.Box(trim, -.2f, top, -.45f, L + .2f, top + .45f, D);
        float by = top + .45f;
        for (int i = 0; i <= bays; i++)
        {
            float px = Mathf.Clamp(i * bay, .3f, L - .3f);
            mb.Box(trim, px - .3f, by, -.4f, px + .3f, by + 1.25f, .2f);
            mb.Box(trim, px - .36f, by + 1.25f, -.46f, px + .36f, by + 1.4f, .26f);
        }
        mb.Box(trim, 0f, by + .95f, -.32f, L, by + 1.08f, .12f);
        mb.Box(trim, 0f, by, -.32f, L, by + .14f, .12f);
        for (int i = 0; i < bays; i++)
            for (float px = i * bay + .55f; px < (i + 1) * bay - .4f; px += .32f)
            {
                mb.Box(trim, px - .07f, by + .14f, -.2f, px + .07f, by + .95f, 0f);
                mb.Box(trim, px - .1f, by + .4f, -.23f, px + .1f, by + .65f, .03f);
            }
        // the two short ends: brick with a column of windows
        foreach (int face in new[] { 1, 2 })
        {
            mb.Push(Face(face, L, D));
            for (int fl = 0; fl < 3; fl++)
                for (int k = 0; k < 3; k++)
                    Window(mb, 2.4f + k * 4.2f, g1 + fl * fh + .85f, 1.3f, fl == 2 ? 1.95f : 1.5f, 2, trim, true, fl == 2);
            mb.Box(trim, -.05f, g1 - .1f, -.3f, D + .05f, g1 + .3f, 0f);
            mb.Pop();
        }
        // rooftop pavilions with dark tiled hip roofs at both ends
        foreach (float px in new[] { 2.5f, L - 8.5f })
        {
            float ph = 3.2f, py = top;
            mb.Box(brick, px, py, 2.5f, px + 6f, py + ph, 8.5f);
            mb.Push(Matrix4x4.Translate(new Vector3(0f, 0f, 2.5f)));
            Window(mb, px + 1f, py + .9f, 1.2f, 1.4f, 2, trim);
            Window(mb, px + 3.8f, py + .9f, 1.2f, 1.4f, 2, trim);
            mb.Pop();
            float ov = .6f, y0 = py + ph;
            mb.Box(trim, px - ov, y0, 2.5f - ov, px + 6f + ov, y0 + .25f, 8.5f + ov);
            Vector3 A = new(px - ov, y0 + .25f, 2.5f - ov), B = new(px + 6f + ov, y0 + .25f, 2.5f - ov), Cc = new(px + 6f + ov, y0 + .25f, 8.5f + ov), Dd = new(px - ov, y0 + .25f, 8.5f + ov);
            var apex = new Vector3(px + 3f, y0 + 2.4f, 5.5f);
            mb.TriFacing(roofTile, A, apex, B, Vector3.back + Vector3.up);
            mb.TriFacing(roofTile, B, apex, Cc, Vector3.right + Vector3.up);
            mb.TriFacing(roofTile, Cc, apex, Dd, Vector3.forward + Vector3.up);
            mb.TriFacing(roofTile, Dd, apex, A, Vector3.left + Vector3.up);
        }
        mb.Box(concrete, 0f, top + .4f, 0f, L, top + .46f, D);

        // signs: a few small green boards on the spandrels and a big red one, like on the photos
        Board(b, signRed, "168鹽水雞", Color.white, 13.4f, 3.1f, 17f, 4.95f, -.15f, pad: .15f);
        Board(b, signYellow, "四方水餃", C(0xC8201B), 31.1f, 3.6f, 33.9f, 4.4f, -.12f);
        Board(b, signWhite, "阿嬤牛肉麵", C(0xC8201B), 44.3f, 3.6f, 47.3f, 4.4f, -.12f);
        Board(b, signGreen, "中正牙醫", Color.white, 52.4f, 3.6f, 55.3f, 4.4f, -.12f);
        for (int i = 1; i < bays; i += 3)
            Board(b, signGreen, "美食", Color.white, i * bay + .9f, g1 + .45f, i * bay + 2.1f, g1 + .9f, -.25f);
        Finish(b, Vector3.zero, new Vector3(L, top, D));

        // trees and planters in the forecourt
        if (treePf)
            for (int i = 1; i < bays; i += 2)
                Place(treePf, g, new Vector3(-18.2f, Walk, z0 + i * bay + R(-.6f, .6f)), R(0f, 360f), R(.9f, 1.15f));
        var pots = NewBuilding(g, "拱廊盆栽", W, WalkEdge, z0, zEnd, 3.5f);
        for (int i = 0; i < bays; i++)
            if (i % 2 == 0) Plant(pots.Mb, i * bay + R(1f, 3.4f), R(1.2f, 2.6f), R(.9f, 1.3f));
        Finish(pots, Vector3.zero, Vector3.zero);
        Object.DestroyImmediate(pots.Go.GetComponent<BoxCollider>());
    }

    // ───────────────────────── E5: east, beside the park ─────────────────────────

    static void BuildParkEast(Transform g)
    {
        const int E = 1;
        Forecourt(g, E, -132f, -122.4f, 28f);
        // two-storey eatery (艾姐小館) with a slim six-storey block behind it
        var b = NewBuilding(g, "艾姐小館", E, 18.5f, -131f, -123f, 9f);
        var mb = b.Mb; float L = b.L, D = b.D;
        mb.Box(beigeTile, 0f, 0f, .3f, L, 6.6f, D);
        mb.Box(beigeTile, 0f, 0f, 0f, .4f, 3.4f, .3f);
        mb.Box(beigeTile, L - .4f, 0f, 0f, L, 3.4f, .3f);
        mb.Box(beigeTile, 3.6f, 0f, 0f, 4.2f, 3.4f, .3f);
        ShutterDoor(mb, .4f, 3.6f, Walk, 2.9f, .2f);
        GlassFront(mb, 4.2f, L - .4f, Walk, 2.9f, .2f);
        mb.Box(beigeTile, 0f, 2.9f, 0f, L, 3.4f, .3f);
        mb.Box(darkTile, -.3f, 3.35f, -.9f, L + .3f, 3.55f, .3f);                     // eave between the floors
        mb.Box(beigeTile, 0f, 3.55f, 0f, L, 6.6f, .3f);
        Window(mb, 1.6f, 4.4f, .7f, 1.4f, 1, darkTile);
        Window(mb, 3.6f, 4.4f, .7f, 1.4f, 1, darkTile);
        mb.Box(darkTile, -.2f, 6.6f, -.4f, L + .2f, 6.9f, D + .2f);
        Board(b, signWhite, "艾姐小館", C(0x1F7A55), .6f, 2.95f, 3.4f, 3.3f, -.1f);
        Board(b, signWhite, "艾姐小館", C(0x1F7A55), 4.5f, 2.95f, L - .6f, 3.3f, -.1f);
        Board(b, signWhite, "艾姐", C(0x1F7A55), 5.6f, 4.3f, 6.9f, 5.6f, -.15f, pad: .1f);
        Finish(b, 6.9f);

        var tall = NewBuilding(g, "後方六樓大樓", E, 27.6f, -131.5f, -123.5f, 9f);
        var t = tall.Mb; float tl = tall.L;
        float th = 6f * 3.2f;
        t.Box(beigeTile, 0f, 0f, 0f, tl, th, 9f);
        for (int f = 0; f < 4; f++)
        {
            t.Push(Face(f, tl, 9f));
            float w = FaceWidth(f, tl, 9f);
            for (int fl = 2; fl < 6; fl++)
            {
                float y = fl * 3.2f;
                Window(t, w * .2f, y + .8f, 1f, 1.6f, 1, darkTile);
                if (f == 0)
                {
                    t.Quad(interior, new(w * .55f, y + .2f, -.01f), new(w * .55f, y + 2.8f, -.01f), new(w * .9f, y + 2.8f, -.01f), new(w * .9f, y + 2.8f - 2.6f, -.01f));
                    t.Box(teal, w * .55f, y + .2f, -.3f, w * .9f, y + 1.2f, -.25f);
                }
            }
            t.Box(darkTile, w * .48f, 6.4f, -.15f, w * .52f, th, 0f);
            t.Pop();
        }
        t.Box(beigeTile, 0f, th, 0f, tl, th + 1f, .2f);
        Railing(t, 0f, tl, th, .1f, 1f);
        Finish(tall, th);

        // pineapple field south of the eatery: soil with rows of spiky mounds
        var field = NewBuilding(g, "鳳梨田", E, 17.2f, -176f, -134f, 26f);
        var fm = field.Mb;
        fm.Box(soilBrown, 0f, 0f, 0f, field.L, .05f, field.D);
        for (float rz = .8f; rz < field.D - .5f; rz += 1.1f)
        {
            fm.QuadFacing(leaf, new(.5f, .05f, rz - .35f), new(.5f, .55f, rz), new(field.L - .5f, .55f, rz), new(field.L - .5f, .05f, rz - .35f), Vector3.back + Vector3.up);
            fm.QuadFacing(leaf, new(.5f, .05f, rz + .35f), new(.5f, .55f, rz), new(field.L - .5f, .55f, rz), new(field.L - .5f, .05f, rz + .35f), Vector3.forward + Vector3.up);
            for (float sx = .7f; sx < field.L - .6f; sx += .9f)   // spiky tufts on top of the rows
            {
                float h = R(.75f, .95f), jx = sx + R(-.1f, .1f);
                fm.TriFacing(leaf, new(jx - .25f, .5f, rz), new(jx, h, rz + R(-.1f, .1f)), new(jx + .25f, .5f, rz), Vector3.back);
                fm.TriFacing(leaf, new(jx - .25f, .5f, rz), new(jx, h, rz + R(-.1f, .1f)), new(jx + .25f, .5f, rz), Vector3.forward);
            }
        }
        Finish(field, Vector3.zero, Vector3.zero);
        Object.DestroyImmediate(field.Go.GetComponent<BoxCollider>());
    }

    // ───────────────────────── C–S: between Park Rd South and Sanxing Rd ─────────────────────────

    static void BuildCToS(Transform g)
    {
        // east: the narrow corner tower house with a fenced yard, then the wrap shop (the Hi-Life on the Sanxing Rd corner is in BuildSanxingCorner)
        {
            var b = NewBuilding(g, "轉角塔樓", 1, 18.6f, -207.5f, -202f, 7f);
            var mb = b.Mb; float L = b.L, D = b.D;
            float fh = 3.1f, top = 4 * fh;
            mb.Box(greyTile, 0f, 0f, 0f, L, top, D);
            ShutterDoor(mb, 1.2f, L - .8f, Walk, 2.7f, -.02f);
            for (int fl = 1; fl < 4; fl++)
            {
                float y = fl * fh;
                mb.Box(trim, -.25f, y - .1f, -.25f, L + .25f, y + .12f, D + .25f);       // floor bands round the tower
                Window(mb, L * .5f - .7f, y + .8f, 1.4f, 1.5f, 3, trim);
                Grille(mb, L * .5f - .7f, y + .8f, 1.4f, 1.5f);
                for (int f = 1; f < 3; f++)
                {
                    mb.Push(Face(f, L, D));
                    Window(mb, D * .5f - .6f, y + .8f, 1.2f, 1.4f, 2, trim);
                    mb.Pop();
                }
                mb.Box(stone, -.2f, y, -.2f, .25f, y + fh, .25f);                     // corner piers
                mb.Box(stone, L - .25f, y, -.2f, L + .2f, y + fh, .25f);
            }
            // set-back top floor with a sloping pergola roof
            mb.Box(greyTile, .6f, top, 1f, L - .6f, top + 2.6f, D - .5f);
            mb.Box(trim, -.2f, top, -.2f, L + .2f, top + .25f, D + .2f);
            Railing(mb, 0f, L, top + .25f, .1f, .9f);
            mb.QuadFacing(steel, new(-.4f, top + 2.6f, -.8f), new(-.4f, top + 3.4f, D * .6f), new(L + .4f, top + 3.4f, D * .6f), new(L + .4f, top + 2.6f, -.8f), Vector3.up);
            mb.QuadFacing(steel, new(-.4f, top + 2.58f, -.8f), new(-.4f, top + 3.38f, D * .6f), new(L + .4f, top + 3.38f, D * .6f), new(L + .4f, top + 2.58f, -.8f), Vector3.down);
            mb.Box(greyTile, L * .3f, top + 2.6f, D * .55f, L * .7f, top + 4.2f, D * .75f);   // little lookout on top
            // low wall + railing fence round the corner yard
            mb.Box(stone, -1.6f, 0f, -1.9f, L + .2f, .7f, -1.6f);
            mb.Box(stone, -1.9f, 0f, -1.9f, -1.6f, .7f, D);
            Railing(mb, -1.6f, L + .2f, .7f, -1.75f, .9f, .1f, .12f);
            mb.Push(Face(1, L, D));
            Railing(mb, 0f, D + 1.75f, .7f, 1.75f, .9f, .1f, .12f);
            mb.Pop();
            Finish(b, top + 2.6f);
        }
        {
            // 食凡捲餅 (Chivien's), after its street-view photo: a one-storey shop with a rolling shutter half down over glass
            // doors, under a big beige billboard that also wraps the north side (where the name sits in a framed square)
            var b = NewBuilding(g, "食凡捲餅", 1, 18.4f, -214.5f, -207.9f, 8f);
            var mb = b.Mb; float L = b.L, D = b.D;
            var brown = C(0x5A3E2B);
            mb.Box(wallWhite, 0f, 0f, .3f, L, 3.4f, D);
            mb.Box(wallWhite, 0f, 0f, 0f, .5f, 3.4f, .3f);
            mb.Box(wallWhite, L - .5f, 0f, 0f, L, 3.4f, .3f);
            GlassFront(mb, .5f, L - .5f, Walk, 3f, .25f, 1.4f, storeGlass);
            ShutterDoor(mb, .5f, L - .5f, 1.9f, 3f, .15f);                                  // shutter half down
            mb.Box(wallWhite, .5f, 3f, 0f, L - .5f, 3.4f, .3f);
            Board(b, signWhite, "", Color.white, .1f, 1.2f, .45f, 2.6f, -.08f);            // small hanging sign
            Text(b, "食凡", new Vector3(.275f, 1.9f, -.09f), new Vector2(.28f, 1.1f), brown, null, true);
            // billboard: front and north side
            mb.Box(billBeige, -.15f, 3.4f, -.2f, L + .1f, 6.6f, 0f);
            mb.Box(brownTrim, -.15f, 3.4f, -.22f, L + .1f, 3.5f, -.2f);
            mb.Push(Face(1, L, D));
            mb.Box(billBeige, 1f, 3.4f, -.2f, D + .15f, 6.6f, 0f);
            mb.Box(brownTrim, D - 3.6f, 4.2f, -.22f, D - 1.4f, 6.2f, -.2f);                 // framed square with the name
            mb.Box(billBeige, D - 3.5f, 4.3f, -.24f, D - 1.5f, 6.1f, -.22f);
            mb.Pop();
            Text(b, "食凡\n捲餅", new Vector3(D - 2.5f, 5.2f, -.25f), new Vector2(1.8f, 1.7f), brown, Face(1, L, D));
            Text(b, "食凡捲餅", new Vector3(L * .62f, 5.9f, -.21f), new Vector2(L * .55f, .65f), brown);
            Text(b, "Chivien's", new Vector3(L * .62f, 5.3f, -.21f), new Vector2(L * .4f, .4f), brown);
            // line-drawn food on the billboard, kept to a few simple brown outlines
            foreach (var (cx, cy, rr) in new[] { (.9f, 4.4f, .35f), (1.9f, 5.3f, .3f), (2.6f, 4.2f, .28f), (4.3f, 4.25f, .32f), (5.6f, 4.4f, .3f) })
                for (int k = 0; k < 12; k++)
                {
                    float a0 = Mathf.PI * 2f * k / 12, a1 = Mathf.PI * 2f * (k + 1) / 12;
                    Vector3 P(float a, float rad) => new(cx + Mathf.Cos(a) * rad, cy + Mathf.Sin(a) * rad, -.205f);
                    mb.Quad(brownTrim, P(a0, rr - .035f), P(a0, rr), P(a1, rr), P(a1, rr - .035f));
                }
            Finish(b, 3.4f);
        }
        // west: six-storey apartment block with a glass sunroom on the ground floor, and a bare lot north of it
        {
            var b = NewBuilding(g, "六樓公寓", -1, 21f, -231.8f, -217.8f, 13f);
            var mb = b.Mb; float L = b.L, D = b.D;
            float g1 = 3.6f, fh = 3f, top = g1 + 5 * fh;
            mb.Box(wallWhite, 0f, 0f, 0f, L, top, D);
            mb.Box(wallWhite, 0f, top, 0f, L, top + 1f, D * .4f);
            for (int fl = 0; fl < 5; fl++)
            {
                float y = g1 + fl * fh;
                for (int k = 0; k < 3; k++)
                {
                    float bx = .8f + k * 4.4f;
                    mb.Box(darkTile, bx, y + .2f, -.25f, bx + 3.6f, y + fh - .1f, 0f);       // dark frame round each pair of windows
                    mb.Push(Matrix4x4.Translate(new Vector3(0f, 0f, -.25f)));
                    Window(mb, bx + .3f, y + .7f, 1.4f, 1.6f, 1, steel, false);
                    Window(mb, bx + 1.9f, y + .7f, 1.4f, 1.6f, 1, steel, false);
                    mb.Pop();
                    if (k == 1) mb.Box(wallWhite, bx + 2.4f, y + .3f, -.75f, bx + 3.3f, y + .9f, -.25f);   // air conditioner
                }
                mb.Box(greyTile, 0f, y - .1f, -.3f, L, y + .1f, 0f);
            }
            // sunroom
            float sx0 = 2f, sx1 = L - 2f, sd = 3.5f;
            mb.Box(wallWhite, sx0, 0f, -sd, sx1, .8f, 0f);
            mb.Quad(glass, new(sx0, .8f, -sd - .01f), new(sx0, 2.6f, -sd - .01f), new(sx1, 2.6f, -sd - .01f), new(sx1, .8f, -sd - .01f));
            for (float mx = sx0; mx <= sx1 + .01f; mx += (sx1 - sx0) / 8f) mb.Box(railing, mx - .04f, .8f, -sd - .06f, mx + .04f, 2.6f, -sd + .02f);
            mb.Box(railing, sx0, 2.55f, -sd - .06f, sx1, 2.65f, 0f);
            mb.QuadFacing(roofGreen, new(sx0 - .2f, 2.65f, -sd - .2f), new(sx0 - .2f, 3.5f, -sd * .5f), new(sx1 + .2f, 3.5f, -sd * .5f), new(sx1 + .2f, 2.65f, -sd - .2f), Vector3.up + Vector3.back);
            mb.QuadFacing(roofGreen, new(sx0 - .2f, 3.5f, -sd * .5f), new(sx0 - .2f, 2.65f, 0f), new(sx1 + .2f, 2.65f, 0f), new(sx1 + .2f, 3.5f, -sd * .5f), Vector3.up + Vector3.forward);
            mb.TriFacing(glass, new(sx0, 2.65f, -sd), new(sx0, 3.45f, -sd * .5f), new(sx0, 2.65f, 0f), Vector3.left);
            mb.TriFacing(glass, new(sx1, 2.65f, -sd), new(sx1, 3.45f, -sd * .5f), new(sx1, 2.65f, 0f), Vector3.right);
            mb.Quad(glass, new(sx0, .8f, -sd), new(sx0, 2.6f, -sd), new(sx0, 2.6f, 0f), new(sx0, .8f, 0f));
            mb.QuadFacing(glass, new(sx1, .8f, -sd), new(sx1, 2.6f, -sd), new(sx1, 2.6f, 0f), new(sx1, .8f, 0f), Vector3.right);
            // a white wall along the forecourt
            mb.Box(wallWhite, -1f, 0f, -4.3f, L + .5f, 1.1f, -4.1f);
            Finish(b, Vector3.zero, new Vector3(L, top, D));
        }
        Forecourt(g, -1, -232.2f, -217.4f, 25.6f, concrete, "Forecourt_公寓");
        var lot = NewBuilding(g, "空地_西", -1, WalkEdge, -217.4f, -200.2f, 22f);
        lot.Mb.Box(soilBrown, 0f, 0f, 0f, lot.L, .03f, lot.D);
        for (int i = 0; i < 14; i++)
        {
            float wx = R(.5f, lot.L - .5f), wz = R(4f, lot.D - .5f), s = R(.4f, 1f);
            lot.Mb.Push(Matrix4x4.TRS(new Vector3(wx, .2f * s, wz), Quaternion.Euler(R(-10f, 10f), R(0f, 90f), 45f), Vector3.one * s));
            lot.Mb.Box(leaf, -.4f, -.4f, -.4f, .4f, .4f, .4f);
            lot.Mb.Pop();
        }
        Finish(lot, Vector3.zero, Vector3.zero);
        Object.DestroyImmediate(lot.Go.GetComponent<BoxCollider>());
    }

    // ───────────────────────── S: Sanxing Rd junction ─────────────────────────
    // North-east corner, after the street-view photos: south of 食凡捲餅 a weedy lot, then the Hi-Life (萊爾富) on the
    // corner, its six-storey tower standing back behind the lot. South-east corner: a weedy lot.

    static void WeedLot(Transform g, string name, float zA, float zB, float depth, int n)
    {
        var lot = NewBuilding(g, name, 1, WalkEdge, zA, zB, depth);
        lot.Mb.Box(grassLot, 0f, 0f, 0f, lot.L, .04f, lot.D);
        for (int i = 0; i < n; i++)
        {
            float wx = R(.5f, lot.L - .5f), wz = R(1f, lot.D - 1f), s = R(.5f, 1.3f);
            lot.Mb.Push(Matrix4x4.TRS(new Vector3(wx, .25f * s, wz), Quaternion.Euler(R(-10f, 10f), R(0f, 90f), 45f), Vector3.one * s));
            lot.Mb.Box(leaf, -.4f, -.4f, -.4f, .4f, .4f, .4f);
            lot.Mb.Pop();
        }
        Finish(lot, Vector3.zero, Vector3.zero);
        Object.DestroyImmediate(lot.Go.GetComponent<BoxCollider>());
    }

    static void BuildSanxingCorner(Transform g)
    {
        Forecourt(g, 1, -231.7f, -225.2f, 18.2f);
        WeedLot(g, "空地_萊爾富北側", -225.2f, -214.6f, 8.5f, 18);
        BuildHiLife(g);
        WeedLot(g, "空地_東南角", -266f, -249.3f, 22f, 26);
    }

    // The Hi-Life heart, s wide, centred on (cx, cy) in the plane z (facing -z), "Hi-Life" across it.
    static void HiLifeHeart(Bld b, Matrix4x4 f, float cx, float cy, float z, float s)
    {
        var mb = b.Mb;
        mb.Push(f);
        foreach (float ox in new[] { -.25f, .25f })
        {
            const int seg = 16;
            var c = new Vector3(cx + ox * s, cy + .1f * s, z);
            for (int i = 0; i < seg; i++)
            {
                float a0 = Mathf.PI * 2f * i / seg, a1 = Mathf.PI * 2f * (i + 1) / seg;
                mb.TriFacing(hlRed, c, c + new Vector3(Mathf.Cos(a0), Mathf.Sin(a0)) * .27f * s, c + new Vector3(Mathf.Cos(a1), Mathf.Sin(a1)) * .27f * s, Vector3.back);
            }
        }
        mb.TriFacing(hlRed, new(cx - .51f * s, cy + .02f * s, z), new(cx + .51f * s, cy + .02f * s, z), new(cx, cy - .55f * s, z), Vector3.back);
        mb.Pop();
        Text(b, "Hi-Life", new Vector3(cx, cy + .04f * s, z - .006f), new Vector2(.75f * s, .22f * s), Color.white, f);
    }

    // The Hi-Life on the north-east corner of Sanxing Rd, after its street-view photos. The store is a one-storey strip
    // along Sanxing Rd (6 m on Shennong Rd, 20 m on Sanxing Rd) on a stacked-stone base, its rounded fascia (white, pink
    // stripe, thin blue line) wrapping the corner, the heart logo on the Sanxing Rd side; the door is on Sanxing Rd near
    // the corner, up three steps with red edges. The six-storey tower (beige tiles, dark brown quoins, white window cages
    // on the Sanxing Rd face, hipped roof with wide eaves and a roof house) stands 7 m back from Shennong Rd, behind the
    // weedy lot, and runs 10 m further north than the store. Pole signs: one in the lot north of the store, one on the
    // Sanxing Rd pavement. Local frame (NewBuilding): x along Shennong Rd, 0 = the store's north end, L = the corner;
    // z away from Shennong Rd (z 0 = the store front). Draws no random numbers.
    const string HiLifeName = "萊爾富大樓";

    static Bld BuildHiLife(Transform parent)
    {
        var b = NewBuilding(parent, HiLifeName, 1, 18f, -231.2f, -225.2f, 20f);
        var mb = b.Mb;
        float L = b.L, D = b.D;
        const float baseH = .45f, glassTop = 3.15f, bandB = 3.3f, bandT = 4.3f, podium = 4.45f, fh = 3.1f;
        const int towerFloors = 5;                         // above the store
        float f0 = Walk + baseH, top = podium + towerFloors * fh;
        float tx0 = L - 16f, tx1 = L - 1.5f, tz0 = 7f, tz1 = 20.5f;   // tower footprint
        float TW = tx1 - tx0, TD = tz1 - tz0;
        var blue = C(0x1D4FA0);

        // ── store ──
        mb.Box(stoneVeneer, 0f, 0f, 0f, L, f0, D);
        void Base(float x0, float x1) // a stacked-stone base under a window
        {
            mb.Box(stoneVeneer, x0, 0f, -.05f, x1, 1.25f, .3f);
            for (float gy = .2f; gy < 1.2f; gy += .17f) mb.Quad(stone, new(x0, gy, -.052f), new(x0, gy + .02f, -.052f), new(x1, gy + .02f, -.052f), new(x1, gy, -.052f));
            mb.Box(trim, x0 - .03f, 1.25f, -.12f, x1 + .03f, 1.33f, .3f);
            GlassFront(mb, x0, x1, 1.33f, glassTop, .2f, 1.4f, storeGlass);
            mb.Box(wallWhite, x0, glassTop, 0f, x1, bandB, .3f);
        }
        void Pier(float x0, float x1) => mb.Box(wallWhite, x0, f0, -.04f, x1, bandB, .3f);
        // Shennong Rd face: a window over the stone base, a stone corner pier
        Pier(0f, .4f); Base(.4f, L - .8f);
        mb.Box(stoneVeneer, L - .8f, 0f, -.08f, L, bandB, .3f);
        mb.Box(wallWhite, 0f, f0, 0f, .3f, podium, tz0 + .2f);                              // north end, facing the lot
        mb.Box(wallWhite, tx1, f0, D - .3f, L, podium, D);                                   // back end
        // Sanxing Rd face (face 2: facade x = 0 at the corner, D at the back)
        mb.Push(Face(2, L, D));
        mb.Box(stoneVeneer, 0f, 0f, -.08f, .8f, bandB, .3f);
        GlassFront(mb, .8f, 4f, f0, glassTop, .25f, 1.6f, storeGlass);                     // the door
        mb.Box(wallWhite, .8f, glassTop, 0f, 4f, bandB, .3f);
        mb.Box(signWhite, 3.1f, f0 + .5f, .17f, 3.85f, f0 + 2f, .19f);                       // posters on the glass
        mb.Box(hlRed, 1f, f0 + 2.1f, .17f, 2.2f, f0 + 2.5f, .19f);
        for (int i = 0; i < 3; i++)
        {
            float y = Walk + baseH * (i + 1) / 3f, z0 = -1.3f + i * .43f;
            mb.Box(granite, .5f, 0f, z0, 4.3f, y, 0f);
            mb.Box(hlRed, .5f, y - .07f, z0 - .004f, 4.3f, y - .03f, z0);                       // red edge strips
        }
        mb.Box(steel, 4.2f, f0, -1.25f, 4.26f, f0 + .9f, -1.19f);                           // handrail
        mb.Box(steel, 4.2f, f0 + .85f, -1.25f, 4.26f, f0 + .9f, 0f);
        Pier(4f, 4.4f); Base(4.4f, 9f); Pier(9f, 9.4f); Base(9.4f, 14f); Pier(14f, 14.4f);
        GlassFront(mb, 14.4f, 17f, f0, glassTop, .2f, 1.3f, storeGlass);
        mb.Box(wallWhite, 14.4f, glassTop, 0f, 17f, bandB, .3f);
        mb.Box(wallWhite, 17f, f0, -.04f, D, bandB, .3f);
        mb.Box(stoneVeneer, 4.7f, 0f, -.9f, 7.6f, .7f, -.05f);                              // planter
        for (int i = 0; i < 4; i++) mb.Box(leaf, 4.9f + i * .65f, .7f, -.8f, 5.4f + i * .65f, 1.25f - (i % 2) * .2f, -.2f);
        mb.Pop();
        mb.Box(concrete, 0f, bandB, 0f, L, podium - .02f, D);                               // store roof

        // fascia round the corner: white, thin blue line, white, pink stripe, white; white cap
        const float r = .55f;
        void Layer(Material m, float y0, float y1, float rr)
        {
            mb.Box(m, 0f, y0, -rr, L, y1, 0f);
            mb.Box(m, L, y0, 0f, L + rr, y1, D - .3f);
            const int seg = 8;
            for (int k = 0; k < seg; k++)
            {
                float a0 = Mathf.Lerp(-90f, 0f, (float)k / seg) * Mathf.Deg2Rad, a1 = Mathf.Lerp(-90f, 0f, (float)(k + 1) / seg) * Mathf.Deg2Rad;
                Vector3 P(float a, float y) => new(L + Mathf.Cos(a) * rr, y, Mathf.Sin(a) * rr);
                mb.TriFacing(m, new Vector3(L, y1, 0f), P(a0, y1), P(a1, y1), Vector3.up);
                mb.TriFacing(m, new Vector3(L, y0, 0f), P(a0, y0), P(a1, y0), Vector3.down);
                mb.QuadFacing(m, P(a0, y0), P(a0, y1), P(a1, y1), P(a1, y0), P((a0 + a1) * .5f, 0f) - new Vector3(L, 0f, 0f));
            }
        }
        Layer(signWhite, bandB, bandB + .2f, r);
        Layer(signBlue, bandB + .2f, bandB + .27f, r + .005f);
        Layer(signWhite, bandB + .27f, bandB + .37f, r);
        Layer(hlPink, bandB + .37f, bandB + .68f, r + .005f);
        Layer(signWhite, bandB + .68f, bandT, r);
        Layer(trim, bandT, podium, r + .05f);
        {
            var side = Face(2, L, D);
            mb.Push(side);
            mb.Box(signWhite, 5f, bandB - .1f, -r - .08f, 6.2f, bandT + .05f, -r);
            mb.Pop();
            HiLifeHeart(b, side, 5.6f, bandT - .38f, -r - .09f, .75f);
            Text(b, "萊爾富", new Vector3(5.6f, bandB + .12f, -r - .095f), new Vector2(1f, .22f), C(0xE60023), side);
        }

        // ── tower ──
        mb.Box(beigeTile, tx0, 0f, tz0, tx1, top, tz1);
        mb.Box(trim, tx0 - .05f, podium - .05f, tz0 - .1f, 0f, podium + .12f, tz1);          // ledge over the ground floor
        var west = Matrix4x4.Translate(new Vector3(tx0, 0f, tz0));
        var south = Matrix4x4.TRS(new Vector3(tx1, 0f, tz0), Quaternion.Euler(0f, -90f, 0f), Vector3.one);
        var north = Matrix4x4.TRS(new Vector3(tx0, 0f, tz1), Quaternion.Euler(0f, 90f, 0f), Vector3.one);
        var back = Matrix4x4.TRS(new Vector3(tx1, 0f, tz1), Quaternion.Euler(0f, 180f, 0f), Vector3.one);
        for (int fl = 0; fl < towerFloors; fl++)
        {
            float y = podium + fl * fh;
            // west face (over the lot): narrow and wide windows in pairs
            mb.Push(west);
            for (int i = 0; i < 4; i++)
            {
                float x = .9f + i * 3.6f;
                Window(mb, x, y + .85f, .6f, 1.5f, 1, trim);
                Window(mb, x + 1.1f, y + .85f, 1.8f, 1.5f, 2, trim);
            }
            mb.Pop();
            // Sanxing Rd face: white window cages, small windows and air conditioners between them
            mb.Push(south);
            for (int i = 0; i < 4; i++)
            {
                float cx = 1f + i * 3.2f;
                Window(mb, cx, y + .8f, 1.6f, 1.5f, 2, trim, false);
                mb.Box(railing, cx - .1f, y + .65f, -.55f, cx + 1.7f, y + .75f, 0f);         // cage floor
                mb.Box(railing, cx - .1f, y + 2.4f, -.55f, cx + 1.7f, y + 2.48f, 0f);        // cage top
                for (float gx = cx - .1f; gx <= cx + 1.71f; gx += .15f) mb.Box(railing, gx - .015f, y + .75f, -.56f, gx + .015f, y + 2.4f, -.53f);
                if (i < 3)
                {
                    Window(mb, cx + 2.1f, y + 1.7f, .6f, .6f, 1, trim, false);
                    mb.Box(railing, cx + 2f, y + .9f, -.45f, cx + 2.8f, y + 1.45f, 0f);       // air conditioner
                }
            }
            mb.Pop();
            foreach (var (fr, w) in new[] { (north, TD), (back, TW) })
            {
                mb.Push(fr);
                int n = Mathf.Max(1, Mathf.RoundToInt(w / 3.4f));
                for (int i = 0; i < n; i++) Window(mb, i * w / n + (w / n - 1.3f) * .5f, y + .85f, 1.3f, 1.4f, 2, trim);
                mb.Pop();
            }
        }
        // ground floor of the tower facing the lot: a plain wall with a door
        mb.Push(west);
        mb.Box(stoneVeneer, 0f, 0f, -.05f, -tx0, 1f, 0f);                                // stone base along the lot
        mb.Quad(steel, new(3f, Walk, -.06f), new(3f, 2.3f, -.06f), new(4.2f, 2.3f, -.06f), new(4.2f, Walk, -.06f));
        mb.Pop();
        // dark brown quoins up the three visible corners
        foreach (var (cx, cz, sx, sz) in new[] { (tx0, tz0, 1f, 1f), (tx1, tz0, -1f, 1f), (tx1, tz1, -1f, -1f) })
            for (int k = 0; k * .55f + podium < top - .1f; k++)
            {
                float y0 = podium + .15f + k * .55f, a = k % 2 == 0 ? .55f : .3f, c2 = k % 2 == 0 ? .3f : .55f;
                mb.Box(quoin, cx - (sx < 0 ? a : 0f), y0, cz - .04f * sz, cx + (sx > 0 ? a : 0f), y0 + .45f, cz);   // on the face along x
                mb.Box(quoin, cx - .04f * sx, y0, cz + (sz > 0 ? 0f : -c2), cx, y0 + .45f, cz + (sz > 0 ? c2 : 0f));  // on the face along z
            }

        // hipped roof with wide eaves, and a small roof house with its own hipped roof
        void Hip(float x0, float z0, float x1, float z1, float y, float ov, float rise, float inset)
        {
            mb.Box(trim, x0 - ov, y, z0 - ov, x1 + ov, y + .3f, z1 + ov);
            float y0 = y + .3f, y1 = y0 + rise;
            Vector3 A = new(x0 - ov, y0, z0 - ov), B = new(x1 + ov, y0, z0 - ov), Cc = new(x1 + ov, y0, z1 + ov), Dd = new(x0 - ov, y0, z1 + ov);
            Vector3 a = new(x0 + inset, y1, z0 + inset), bb = new(x1 - inset, y1, z0 + inset), c = new(x1 - inset, y1, z1 - inset), d = new(x0 + inset, y1, z1 - inset);
            mb.QuadFacing(roofTile, A, a, bb, B, new Vector3(0f, 1f, -1f));
            mb.QuadFacing(roofTile, B, bb, c, Cc, new Vector3(1f, 1f, 0f));
            mb.QuadFacing(roofTile, Cc, c, d, Dd, new Vector3(0f, 1f, 1f));
            mb.QuadFacing(roofTile, Dd, d, a, A, new Vector3(-1f, 1f, 0f));
            mb.QuadFacing(roofTile, a, d, c, bb, Vector3.up);
        }
        Hip(tx0, tz0, tx1, tz1, top, .9f, 2.2f, 4f);
        float hx = tx0 + 2f, hz = tz0 + 2.5f;
        mb.Box(beigeTile, hx, top + 1f, hz, hx + 3.2f, top + 3.8f, hz + 3f);
        mb.Push(Matrix4x4.Translate(new Vector3(0f, 0f, hz)));
        Window(mb, hx + 1f, top + 2.3f, 1.1f, 1f, 2, trim, false);
        mb.Pop();
        Hip(hx, hz, hx + 3.2f, hz + 3f, top + 3.8f, .45f, .8f, 1.2f);

        // ── pole signs ──
        void PoleSign(Matrix4x4 at)
        {
            mb.Push(at);
            mb.Box(steel, -.12f, 0f, -.12f, .12f, 5.4f, .12f);
            mb.Box(signBlue, -.7f, 5.4f, -.18f, .7f, 7.9f, .18f);
            mb.Pop();
            foreach (var side in new[] { at, at * Matrix4x4.Rotate(Quaternion.Euler(0f, 180f, 0f)) })
            {
                mb.Push(side);
                mb.Box(signWhite, -.6f, 6.8f, -.19f, .6f, 7.8f, -.18f);
                mb.Box(signWhite, -.6f, 5.5f, -.19f, .6f, 5.95f, -.18f);
                mb.Pop();
                HiLifeHeart(b, side, 0f, 7.3f, -.195f, .85f);
                Text(b, "萊爾富", new Vector3(0f, 6.38f, -.19f), new Vector2(1.15f, .48f), Color.white, side);
                Text(b, "ATM", new Vector3(0f, 5.72f, -.196f), new Vector2(.8f, .3f), blue, side);
            }
        }
        var poleN = new Vector3(-1.6f, 0f, 3f);                                              // in the lot, north of the store
        var poleS = Face(2, L, D).MultiplyPoint3x4(new Vector3(9.2f, 0f, -3.2f));            // on the Sanxing Rd pavement
        PoleSign(Matrix4x4.TRS(poleN, Quaternion.Euler(0f, 60f, 0f), Vector3.one));
        PoleSign(Matrix4x4.TRS(poleS, Quaternion.Euler(0f, -40f, 0f), Vector3.one));
        // braces from the north sign back to the tower, like on the photo
        mb.Push(Matrix4x4.TRS(poleN + new Vector3(0f, 5.6f, 0f), Quaternion.LookRotation(new Vector3(0f, -1.2f, tz0 - poleN.z)), Vector3.one));
        mb.Box(steel, -.04f, -.04f, 0f, .04f, .04f, new Vector3(0f, -1.2f, tz0 - poleN.z).magnitude);
        mb.Pop();

        Finish(b, Vector3.zero, new Vector3(L, podium, D));
        var tower = b.Go.AddComponent<BoxCollider>();
        tower.center = new Vector3((tx0 + tx1) * .5f, top * .5f, (tz0 + tz1) * .5f);
        tower.size = new Vector3(TW, top, TD);
        var steps = b.Go.AddComponent<BoxCollider>();
        steps.center = new Vector3(L + .65f, f0 * .5f, 2.4f);
        steps.size = new Vector3(1.3f, f0, 3.8f);
        foreach (var px in new[] { poleN, poleS })
        {
            var pole = b.Go.AddComponent<BoxCollider>();
            pole.center = px + new Vector3(0f, 2.7f, 0f);
            pole.size = new Vector3(.25f, 5.4f, .25f);
        }
        return b;
    }
}
